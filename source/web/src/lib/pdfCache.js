// V11.0 资料库：PDF.js 懒加载、原始字节分块读取、页面渲染与题图裁切
import { call, assetUrl } from './bridge.js'

let pdfjsPromise = null
const docCache = new Map()
const bytesCache = new Map()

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
      return pdfjsLib
    })().catch((e) => { pdfjsPromise = null; throw e })
  }
  return pdfjsPromise
}

export async function readDocBytes(docMeta, onProgress) {
  if (!docMeta || !docMeta.id) throw new Error('缺少文档信息')
  const key = docMeta.id + ':' + (docMeta.size || 0)
  if (bytesCache.has(key)) return bytesCache.get(key)
  const parts = []
  let offset = 0
  let total = Number(docMeta.size) || 0
  for (let guard = 0; guard < 400; guard++) {
    const res = await call('docReadChunk', { id: docMeta.id, ext: docMeta.ext || '', offset, size: 2 * 1024 * 1024 }, 60000)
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
  bytesCache.set(key, out)
  return out
}

export async function getPdfDocument(docMeta, onProgress) {
  const key = docMeta.id + ':' + (docMeta.size || 0)
  if (docCache.has(key)) return docCache.get(key)
  const bytes = await readDocBytes(docMeta, onProgress)
  const pdfjsLib = await loadPdfjs()
  // pdf.js 会把传入的 buffer 转移给 worker，这里复制一份避免缓存被 detach
  const copy = bytes.slice()
  const loadingTask = pdfjsLib.getDocument({ data: copy, useWorkerFetch: false, isEvalSupported: false, disableFontFace: false })
  const pdf = await loadingTask.promise
  docCache.set(key, pdf)
  return pdf
}

export async function renderPdfPage(docMeta, pageNum, canvas, scale = 1.5) {
  if (!canvas) return null
  const pdf = await getPdfDocument(docMeta)
  const n = Math.max(1, Math.min(pdf.numPages, Math.round(Number(pageNum) || 1)))
  const page = await pdf.getPage(n)
  const viewport = page.getViewport({ scale })
  canvas.width = Math.max(1, Math.floor(viewport.width))
  canvas.height = Math.max(1, Math.floor(viewport.height))
  const ctx = canvas.getContext('2d', { alpha: false })
  ctx.fillStyle = '#ffffff'
  ctx.fillRect(0, 0, canvas.width, canvas.height)
  await page.render({ canvasContext: ctx, canvas, viewport }).promise
  return { page: n, width: canvas.width, height: canvas.height, baseWidth: viewport.width / scale, baseHeight: viewport.height / scale }
}

export async function renderPdfRegion(docMeta, pageNum, rect, scale = 2) {
  const pdf = await getPdfDocument(docMeta)
  const n = Math.max(1, Math.min(pdf.numPages, Math.round(Number(pageNum) || 1)))
  const page = await pdf.getPage(n)
  const viewport = page.getViewport({ scale })
  const full = document.createElement('canvas')
  full.width = Math.max(1, Math.floor(viewport.width))
  full.height = Math.max(1, Math.floor(viewport.height))
  const ctx = full.getContext('2d', { alpha: false })
  ctx.fillStyle = '#ffffff'
  ctx.fillRect(0, 0, full.width, full.height)
  await page.render({ canvasContext: ctx, canvas: full, viewport }).promise
  const baseW = viewport.width / scale
  const baseH = viewport.height / scale
  const r = rect || { x: 0, y: 0, w: baseW, h: baseH }
  const pad = 10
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
  cctx.drawImage(full, sx, sy, w, h, 0, 0, w, h)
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
  return out.toDataURL('image/jpeg', 0.86)
}

export function pageImageUrl(rel) { return rel ? assetUrl(rel) : '' }