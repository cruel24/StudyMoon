// V11.0 资料库：PDF.js 懒加载、原始字节分块读取、页面渲染与题图裁切
// V11.5-W2：文档/字节/整页渲染缓存改为条目数 + 估算字节双上限的 LRU，并按文档修订指纹失效
import { call, assetUrl } from './bridge.js'

let pdfjsPromise = null
const canvasRenderState = new WeakMap()

// ---------- 通用 LRU 缓存 ----------
// 条目数与估算字节数任一超限即从最久未用条目开始淘汰；命中时刷新访问顺序。
export function createLruCache({ maxEntries = 4, maxBytes = 64 * 1024 * 1024, estimate = () => 1 } = {}) {
  const map = new Map()
  function evict() {
    let total = 0
    for (const e of map.values()) total += e.bytes
    while ((map.size > maxEntries || total > maxBytes) && map.size) {
      const oldest = map.keys().next().value
      const e = map.get(oldest)
      total -= e.bytes
      if (e.onEvict) { try { e.onEvict() } catch (err) {} }
      map.delete(oldest)
    }
  }
  return {
    get(key) {
      if (!map.has(key)) return undefined
      const e = map.get(key)
      map.delete(key); map.set(key, e)
      return e.data
    },
    set(key, data, bytes, onEvict) {
      map.delete(key)
      map.set(key, { data, bytes: Math.max(0, bytes || estimate(data)), last: Date.now(), onEvict: onEvict || null })
      evict()
    },
    has(key) { return map.has(key) },
    delete(key) { if (map.has(key)) { const e = map.get(key); if (e.onEvict) { try { e.onEvict() } catch (err) {} } map.delete(key) } },
    clear() { map.clear() },
    get size() { return map.size }
  }
}

const MAX_DOC_ENTRIES = 4
const MAX_DOC_BYTES = 64 * 1024 * 1024
const MAX_PAGE_ENTRIES = 12
const MAX_PAGE_BYTES = 96 * 1024 * 1024

const bytesCache = createLruCache({ maxEntries: MAX_DOC_ENTRIES, maxBytes: MAX_DOC_BYTES, estimate: u8 => (u8 && u8.length) || 0 })
const docCache = createLruCache({ maxEntries: MAX_DOC_ENTRIES, maxBytes: MAX_DOC_BYTES, estimate: pdf => ((pdf && pdf.numPages) || 1) * 8192 })
// 整页渲染位图缓存：同一文档同一页同一倍率的多次题图裁切复用同一张整页 canvas
const pageCache = createLruCache({ maxEntries: MAX_PAGE_ENTRIES, maxBytes: MAX_PAGE_BYTES, estimate: c => (c && c.width && c.height) ? c.width * c.height * 4 : 0 })
const pendingPages = new Map()

function docKey(docMeta) {
  const id = (docMeta && docMeta.id) || ''
  const size = (docMeta && docMeta.size) || 0
  // 带上修订时间戳/版本号，文档被替换后指纹变化即自动失效，避免命中陈旧缓存
  const rev = (docMeta && (docMeta.updatedAt || docMeta.modifiedAt || docMeta.rev || '')) || ''
  return `${id}:${size}:${rev}`
}

// 整页渲染缓存键：同一文档、同一页、同一倍率才复用整页位图
export function pageCacheKey(docMeta, n, scale) {
  return `${docKey(docMeta)}:p${n}:s${scale}`
}

export function base64ToBytes(b64) {
  const bin = atob(b64 || '')
  const out = new Uint8Array(bin.length)
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i)
  return out
}

export function bytesToBase64(u8) {
  let s = ''
  const step = 0x8000
  for (let i = 0; i < u8.length; i += step) s += String.fromCharCode.apply(null, u8.subarray(i, i + step))
  return btoa(s)
}

export async function loadPdfjs() {
  if (!pdfjsPromise) {
    pdfjsPromise = (async () => {
      const pdfjsLib = await import('pdfjs-dist')
      // worker 使用 public 目录下的 .js 副本：WebView2 虚拟主机对 Windows 未注册的 .mjs 可能返回 octet-stream，导致模块 worker 被拒
      pdfjsLib.GlobalWorkerOptions.workerSrc = (import.meta.env.BASE_URL || '/app/') + 'pdf.worker.min.js'
      // V12.0.0：pdfjs-dist 6.x 的 CCITT/JBIG2 扫描图（大量老题库 PDF 的真实格式）走 WASM 解码，
      // 必须提供 wasmUrl，否则扫描页整页渲染为空白（只剩矢量页眉页脚，OCR 只能识别到页眉）。
      pdfjsLib.GlobalWorkerOptions.wasmUrl = (import.meta.env.BASE_URL || '/app/') + 'wasm/'
      return pdfjsLib
    })().catch((e) => { pdfjsPromise = null; throw e })
  }
  return pdfjsPromise
}

export async function readDocBytes(docMeta, onProgress) {
  if (!docMeta || !docMeta.id) throw new Error('缺少文档信息')
  const key = docKey(docMeta)
  const cached = bytesCache.get(key)
  if (cached) return cached
  const parts = []
  let offset = 0
  let total = Number(docMeta.size) || 0
  for (let guard = 0; guard < 400; guard++) {
    const res = await call('docReadChunk', { id: docMeta.id, ext: docMeta.ext || '', offset, size: 4 * 1024 * 1024 }, 60000)
    if (!res || res.ok === false) throw new Error((res && res.error) || '读取原始文档失败')
    const chunk = base64ToBytes(res.base64)
    if (chunk.length) parts.push(chunk)
    offset = Number(res.next || offset + chunk.length)
    total = Number(res.total || total)
    if (onProgress) { try { onProgress(offset, total) } catch (e) {} }
    if (res.eof || !chunk.length) break
  }
  let len = 0
  for (const p of parts) len += p.length
  const out = new Uint8Array(len)
  let at = 0
  for (const p of parts) { out.set(p, at); at += p.length }
  bytesCache.set(key, out, out.length)
  return out
}

export async function getPdfDocument(docMeta, onProgress) {
  const key = docKey(docMeta)
  const cached = docCache.get(key)
  if (cached) return cached
  const bytes = await readDocBytes(docMeta, onProgress)
  const pdfjsLib = await loadPdfjs()
  // pdf.js 会把传入的 buffer 转移给 worker，这里复制一份避免缓存被 detach
  const copy = bytes.slice()
  const base = import.meta.env.BASE_URL || '/app/'
  const loadingTask = pdfjsLib.getDocument({ data: copy, useWorkerFetch: true, isEvalSupported: false, disableFontFace: false, wasmUrl: base + 'wasm/' })
  const pdf = await loadingTask.promise
  docCache.set(key, pdf, (pdf.numPages || 1) * 8192, () => { try { if (typeof pdf.destroy === 'function') pdf.destroy() } catch (e) {} })
  return pdf
}

// 关闭/切换文档时主动释放对应缓存（宿主侧文档卸载时调用；不调用也有 LRU 兜底）
export function releasePdfDoc(docMeta) {
  const key = docKey(docMeta)
  docCache.delete(key)
  bytesCache.delete(key)
  for (const k of pendingPages.keys()) if (k.startsWith(key + ':')) pendingPages.delete(k)
}

export async function renderPdfPage(docMeta, pageNum, canvas, scale = 1.5) {
  if (!canvas) return null
  const pdf = await getPdfDocument(docMeta)
  const n = Math.max(1, Math.min(pdf.numPages, Math.round(Number(pageNum) || 1)))
  const page = await pdf.getPage(n)
  const viewport = page.getViewport({ scale })
  // V11.3.4：同一 canvas 的多次渲染（翻页/缩放/跳题并发触发）先取消旧任务并等待结束，避免 pdf.js 报
  // “Cannot use the same canvas during multiple render() operations”。
  while (true) {
    const cur = canvasRenderState.get(canvas)
    if (!cur) break
    try { if (cur.task && typeof cur.task.cancel === 'function') cur.task.cancel() } catch (e) {}
    try { if (cur.promise) await cur.promise } catch (e) {}
  }
  const entry = { task: null, promise: null }
  canvasRenderState.set(canvas, entry)
  try {
    canvas.width = Math.max(1, Math.floor(viewport.width))
    canvas.height = Math.max(1, Math.floor(viewport.height))
    const ctx = canvas.getContext('2d', { alpha: false })
    ctx.fillStyle = '#ffffff'
    ctx.fillRect(0, 0, canvas.width, canvas.height)
    const task = page.render({ canvasContext: ctx, canvas, viewport })
    entry.task = task
    entry.promise = task.promise.catch((err) => {
      if (err && (err.name === 'RenderingCancelledException' || /cancel/i.test(String(err.message || '')))) return null
      throw err
    })
    await entry.promise
    return { page: n, width: canvas.width, height: canvas.height, baseWidth: viewport.width / scale, baseHeight: viewport.height / scale }
  } finally {
    if (canvasRenderState.get(canvas) === entry) canvasRenderState.delete(canvas)
  }
}

export async function renderPdfRegion(docMeta, pageNum, rect, scale = 2, padOverride = null, mime = 'image/jpeg', quality = 0.86) {
  const pdf = await getPdfDocument(docMeta)
  const n = Math.max(1, Math.min(pdf.numPages, Math.round(Number(pageNum) || 1)))
  const pKey = pageCacheKey(docMeta, n, scale)
  let full = pageCache.get(pKey)
  if (!full) {
    // 同一页同一倍率并发裁切时共享一次渲染，避免重复 rasterize 整页
    if (!pendingPages.has(pKey)) {
      pendingPages.set(pKey, (async () => {
        const page = await pdf.getPage(n)
        const viewport = page.getViewport({ scale })
        const cv = document.createElement('canvas')
        cv.width = Math.max(1, Math.floor(viewport.width))
        cv.height = Math.max(1, Math.floor(viewport.height))
        const ctx = cv.getContext('2d', { alpha: false })
        ctx.fillStyle = '#ffffff'
        ctx.fillRect(0, 0, cv.width, cv.height)
        await page.render({ canvasContext: ctx, canvas: cv, viewport }).promise
        pageCache.set(pKey, { canvas: cv, width: cv.width, height: cv.height }, cv.width * cv.height * 4)
      })().catch(() => {}).finally(() => pendingPages.delete(pKey)))
    }
    await pendingPages.get(pKey)
    full = pageCache.get(pKey)
  }
  if (!full) throw new Error('页面渲染失败')
  const baseW = full.width / scale
  const baseH = full.height / scale
  const r = rect || { x: 0, y: 0, w: baseW, h: baseH }
  // V11.3.5：题图紧贴上方选项行，裁图默认不加 10pt 外扩，避免把上一行文字一起裁进去
  const pad = padOverride == null ? 10 : Math.max(0, Number(padOverride) || 0)
  const sx = Math.max(0, Math.floor((r.x - pad) * scale))
  const sy = Math.max(0, Math.floor((r.y - pad) * scale))
  const ex = Math.min(full.width, Math.ceil((r.x + r.w + pad) * scale))
  const ey = Math.min(full.height, Math.ceil((r.y + r.h + pad) * scale))
  const w = Math.max(1, ex - sx)
  const h = Math.max(1, ey - sy)
  const crop = document.createElement('canvas')
  crop.width = w
  crop.height = h
  const cctx = crop.getContext('2d', { alpha: false })
  cctx.fillStyle = '#ffffff'
  cctx.fillRect(0, 0, w, h)
  cctx.drawImage(full.canvas, sx, sy, w, h, 0, 0, w, h)
  // 限制题图最大边，避免超过 saveDataUrl 体积限制
  const maxSide = 1800
  let out = crop
  if (Math.max(w, h) > maxSide) {
    const k = maxSide / Math.max(w, h)
    const c2 = document.createElement('canvas')
    c2.width = Math.max(1, Math.round(w * k))
    c2.height = Math.max(1, Math.round(h * k))
    const ctx2 = c2.getContext('2d', { alpha: false })
    ctx2.fillStyle = '#ffffff'
    ctx2.fillRect(0, 0, c2.width, c2.height)
    ctx2.drawImage(crop, 0, 0, c2.width, c2.height)
    out = c2
  }
  return out.toDataURL(mime, quality)
}

export function pageImageUrl(rel) { return rel ? assetUrl(rel) : '' }
