<template>
  <div ref="layerEl" class="note-ink-layer">
    <div v-if="visible" class="note-ink-overlay" :class="{ interactive: state.noteInk.active }">
      <canvas ref="canvasEl" class="ink-canvas"
              @pointerdown.prevent="onDown" @pointermove.prevent="onMove" @pointerup="onUp" @pointercancel="onUp" @pointerleave="onUp"></canvas>
    </div>
    <Teleport to="body">
      <div v-if="state.noteInk.active" class="ink-bar" :style="barStyle" @pointerdown.stop @mousedown.stop>
        <div class="ib-head">
          <span class="ib-badge">手绘</span>
          <span class="ib-hint">画在哪就存在哪：每一笔自动保存到当前笔记，下次打开仍在原位置；之后可随时用橡皮擦除或撤销</span>
          <span class="ib-state" :class="{ saving }">{{ saving ? '保存中…' : (dirty ? '即将自动保存' : '已自动保存') }}</span>
        </div>
        <div class="ib-row">
          <div class="ib-group">
            <button v-for="t in TOOLS" :key="t.id" class="ib-btn" :class="{ active: state.noteInk.tool === t.id }" :title="t.title" @click="pickTool(t.id)">
              <component :is="t.icon" :size="15" /><span>{{ t.label }}</span>
            </button>
          </div>
          <div class="ib-group colors">
            <button v-for="c in COLORS" :key="c" class="ib-color" :class="{ active: color === c }" :style="{ background: c }" :title="'颜色 ' + c" @click="color = c"></button>
          </div>
          <div class="ib-group size">
            <span>粗细</span>
            <input v-model.number="brushSize" type="range" min="1" max="9" step="0.5" />
            <i class="size-dot" :style="{ width: Math.min(18, brushSize * 1.6) + 'px', height: Math.min(18, brushSize * 1.6) + 'px', background: state.noteInk.tool === 'eraser' ? 'var(--muted)' : color }"></i>
          </div>
          <div class="ib-group">
            <button class="ib-btn" :disabled="!canUndo" title="撤销上一笔 / 撤销清空" @click="undo"><Undo2 :size="15" /><span>撤销</span></button>
            <button class="ib-btn" :disabled="!canUndo && !cleared" title="清空全部手绘" @click="clearAll"><Trash2 :size="15" /><span>清空</span></button>
            <button class="ib-btn primary" :disabled="saving" title="结束手绘（笔迹已自动保存）" @click="finishNow"><Check :size="15" /><span>完成</span></button>
          </div>
        </div>
      </div>
    </Teleport>
  </div>
</template>

<script setup>
import { ref, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import { Pencil, PenTool, Highlighter, Eraser, Undo2, Trash2, Check } from 'lucide-vue-next'
import { state, current, stopNoteInk, saveNoteInk, toast } from '../store.js'
import { assetUrl } from '../lib/bridge.js'
import { localStamp } from '../lib/time.js'

const TOOLS = [
  { id: 'pencil', label: '铅笔', icon: Pencil, title: '铅笔：细线书写' },
  { id: 'pen', label: '钢笔', icon: PenTool, title: '钢笔：清晰墨线' },
  { id: 'highlighter', label: '荧光笔', icon: Highlighter, title: '荧光笔：半透明标记' },
  { id: 'eraser', label: '橡皮', icon: Eraser, title: '橡皮：擦除墨迹，可擦掉下次打开后的已保存笔迹' }
]
const COLORS = ['#d94b64', '#2563eb', '#111827', '#16a34a', '#f59e0b', '#8b5cf6']

const layerEl = ref(null)
const canvasEl = ref(null)
const color = ref('#d94b64')
const brushSize = ref(3.2)
const strokes = ref([])
const legacyRel = ref('')
const legacySize = ref({ width: 0, height: 0 })
const cleared = ref(null)
const dirty = ref(false)
const saving = ref(false)
const barStyle = ref({ top: '104px', left: '50%', transform: 'translateX(-50%)' })
const loaded = ref(false)

const visible = computed(() => !!(state.noteInk.active || strokes.value.length || legacyRel.value))
const canUndo = computed(() => strokes.value.length > 0 || !!cleared.value)

let ctx = null
let cssW = 0
let cssH = 0
let pixelRatio = 1
let activeNoteId = ''
let drawing = false
let currentStroke = null
let lastPersistAt = 0
let persistTimer = null
let ro = null
let mainRo = null
let resizeTimer = null
let barTimer = null
let legacyImg = null
let legacyToken = 0
let pendingPersist = false
let unmounted = false
let loadedNoteId = ''
let inkVersion = 0
function touchDirty() { inkVersion++; dirty.value = true }

function cloneStrokes(list) {
  return JSON.parse(JSON.stringify(list || []))
}
function simplifyPoints(pts) {
  const out = []
  let last = null
  for (const p of pts || []) {
    if (!last || Math.hypot(p.x - last.x, p.y - last.y) >= 1.15) { out.push({ x: Math.round(p.x * 10) / 10, y: Math.round(p.y * 10) / 10 }); last = p }
  }
  if (pts && pts.length && (!out.length || out[out.length - 1].x !== last.x || out[out.length - 1].y !== last.y)) {
    const l = pts[pts.length - 1]; out.push({ x: Math.round(l.x * 10) / 10, y: Math.round(l.y * 10) / 10 })
  }
  return out.slice(0, 1600)
}

function hostEl() { return layerEl.value }

function styleOfStroke(s) {
  const tool = s.tool || 'pen'
  const base = Number(s.size) || 3.2
  if (tool === 'eraser') return { gco: 'destination-out', alpha: 1, lw: Math.max(9, base * 4.6), color: '#000' }
  if (tool === 'highlighter') return { gco: 'source-over', alpha: 0.26, lw: Math.max(10, base * 4.4), color: s.color || '#d94b64' }
  if (tool === 'pencil') return { gco: 'source-over', alpha: 0.86, lw: Math.max(0.9, base * 0.58), color: s.color || '#d94b64' }
  return { gco: 'source-over', alpha: 1, lw: Math.max(1.4, base), color: s.color || '#d94b64' }
}
function applyStrokeStyle(c, s) {
  const st = styleOfStroke(s)
  c.globalCompositeOperation = st.gco
  c.globalAlpha = st.alpha
  c.lineWidth = st.lw
  c.strokeStyle = st.color
  c.fillStyle = st.color
  c.lineCap = 'round'
  c.lineJoin = 'round'
  return st
}
function drawStroke(c, s) {
  if (!c || !s) return
  const pts = s.points || []
  if (!pts.length) return
  c.save()
  const st = applyStrokeStyle(c, s)
  if (pts.length === 1) {
    c.beginPath()
    c.arc(pts[0].x, pts[0].y, Math.max(0.4, st.lw / 2), 0, Math.PI * 2)
    c.fill()
    c.restore(); return
  }
  c.beginPath()
  c.moveTo(pts[0].x, pts[0].y)
  for (let i = 1; i < pts.length; i++) {
    const p0 = pts[i - 1], p1 = pts[i]
    const mx = (p0.x + p1.x) / 2, my = (p0.y + p1.y) / 2
    c.quadraticCurveTo(p0.x, p0.y, mx, my)
  }
  const last = pts[pts.length - 1]
  c.lineTo(last.x, last.y)
  c.stroke()
  c.restore()
}
function drawSegment(c, s, p0, p1) {
  c.save()
  applyStrokeStyle(c, s)
  const mx = (p0.x + p1.x) / 2, my = (p0.y + p1.y) / 2
  c.beginPath()
  c.moveTo(p0.x, p0.y)
  c.quadraticCurveTo(p0.x, p0.y, mx, my)
  c.lineTo(p1.x, p1.y)
  c.stroke()
  c.restore()
}

function bindCtx() {
  const canvas = canvasEl.value
  if (!canvas) { ctx = null; return }
  ctx = canvas.getContext('2d')
  if (ctx) ctx.setTransform(pixelRatio, 0, 0, pixelRatio, 0, 0)
}
function sizeCanvas() {
  const host = hostEl()
  const canvas = canvasEl.value
  if (!host || !canvas) return false
  const nextW = Math.max(160, host.clientWidth)
  const nextH = Math.max(200, host.clientHeight)
  const z = Number(state.ui.noteZoom) || 1
  const pr = Math.min(3, (window.devicePixelRatio || 1) * Math.max(1, z))
  const wantW = Math.max(1, Math.round(nextW * pr))
  const wantH = Math.max(1, Math.round(nextH * pr))
  if (nextW === cssW && nextH === cssH && pr === pixelRatio && canvas.width === wantW && canvas.height === wantH) return false
  cssW = nextW; cssH = nextH; pixelRatio = pr
  canvas.style.width = cssW + 'px'
  canvas.style.height = cssH + 'px'
  canvas.width = wantW
  canvas.height = wantH
  bindCtx()
  return true
}
function redraw() {
  const canvas = canvasEl.value
  if (!canvas || !ctx) return
  ctx.save()
  ctx.setTransform(1, 0, 0, 1, 0, 0)
  ctx.clearRect(0, 0, canvas.width, canvas.height)
  ctx.restore()
  ctx.setTransform(pixelRatio, 0, 0, pixelRatio, 0, 0)
  // 兼容旧版 PNG 墨迹：按保存时的页面宽度等比锚定在左上角，绝不随页面高度拉伸
  if (legacyImg) {
    try {
      const lw = legacySize.value.width || cssW
      const lh = legacySize.value.height || legacyImg.height || cssH
      const sc = cssW / Math.max(1, lw)
      const w = cssW
      const h = lh * sc
      ctx.save()
      ctx.globalCompositeOperation = 'source-over'
      ctx.globalAlpha = 1
      ctx.drawImage(legacyImg, 0, 0, w, h)
      ctx.restore()
    } catch (err) {}
  }
  for (const s of strokes.value) drawStroke(ctx, s)
  if (currentStroke) drawStroke(ctx, currentStroke)
}
function scheduleResize() {
  clearTimeout(resizeTimer)
  resizeTimer = setTimeout(() => {
    if (unmounted) return
    if (!visible.value) return
    nextTick(() => {
      if (canvasEl.value) {
        const changed = sizeCanvas()
        if (changed || true) redraw()
      }
    })
  }, 80)
}

function loadLegacyImage(rel) {
  const token = ++legacyToken
  legacyImg = null
  if (!rel) return
  const img = new Image()
  img.onload = () => {
    if (unmounted || token !== legacyToken) return
    legacyImg = img
    redraw()
  }
  img.onerror = () => { if (token === legacyToken) legacyImg = null }
  img.src = assetUrl(rel)
}

function applyInkFromNote(n) {
  const ink = n && n.ink ? n.ink : null
  cleared.value = null
  inkVersion++
  dirty.value = false
  legacyToken++
  legacyImg = null
  if (!ink) {
    strokes.value = []
    legacyRel.value = ''
    legacySize.value = { width: 0, height: 0 }
    return
  }
  if (Array.isArray(ink.strokes)) {
    strokes.value = cloneStrokes(ink.strokes)
    legacyRel.value = ink.rel || ''
    legacySize.value = { width: ink.legacyWidth || ink.width || 0, height: ink.legacyHeight || ink.height || 0 }
    if (legacyRel.value) loadLegacyImage(legacyRel.value)
  } else if (ink.rel) {
    // 旧版 V11.0 的整页 PNG 墨迹
    strokes.value = []
    legacyRel.value = ink.rel
    legacySize.value = { width: ink.width || 0, height: ink.height || 0 }
    loadLegacyImage(ink.rel)
  } else {
    strokes.value = []
    legacyRel.value = ''
    legacySize.value = { width: 0, height: 0 }
  }
}

async function loadCurrentNote(force = false) {
  const n = current.value
  if (!n) return
  if (!force && loadedNoteId === n.id && loaded.value) {
    activeNoteId = n.id
    return
  }
  activeNoteId = n.id
  loadedNoteId = n.id
  applyInkFromNote(n)
  loaded.value = true
  await nextTick()
  if (visible.value && canvasEl.value) {
    sizeCanvas()
    redraw()
  }
}

function pointOf(e) {
  const canvas = canvasEl.value
  if (!canvas) return { x: 0, y: 0 }
  const rect = canvas.getBoundingClientRect()
  const sx = cssW / Math.max(1, rect.width)
  const sy = cssH / Math.max(1, rect.height)
  return {
    x: Math.max(0, Math.min(cssW, (e.clientX - rect.left) * sx)),
    y: Math.max(0, Math.min(cssH, (e.clientY - rect.top) * sy))
  }
}
function pickTool(id) { state.noteInk.tool = id || 'pen' }
function onDown(e) {
  if (!state.noteInk.active || !ctx || !canvasEl.value) return
  if (e.pointerType === 'mouse' && e.button !== 0) return
  try { canvasEl.value.setPointerCapture && canvasEl.value.setPointerCapture(e.pointerId) } catch (err) {}
  cleared.value = null
  drawing = true
  const p = pointOf(e)
  currentStroke = {
    tool: state.noteInk.tool || 'pen',
    color: color.value,
    size: Number(brushSize.value) || 3.2,
    points: [p]
  }
  drawStroke(ctx, currentStroke)
}
function onMove(e) {
  if (!drawing || !ctx || !currentStroke) return
  const p = pointOf(e)
  const pts = currentStroke.points
  const prev = pts[pts.length - 1]
  if (Math.hypot(p.x - prev.x, p.y - prev.y) < 0.7) return
  drawSegment(ctx, currentStroke, prev, p)
  pts.push(p)
  touchDirty()
}
function onUp() {
  if (!drawing) return
  drawing = false
  if (currentStroke) {
    currentStroke.points = simplifyPoints(currentStroke.points)
    strokes.value.push(currentStroke)
    currentStroke = null
    touchDirty()
    schedulePersist(280)
  }
}
function undo() {
  if (drawing) return
  if (strokes.value.length) {
    strokes.value.pop()
    touchDirty()
    redraw()
    schedulePersist(200)
    return
  }
  if (cleared.value) {
    const snap = cleared.value
    cleared.value = null
    strokes.value = cloneStrokes(snap.strokes || [])
    legacyRel.value = snap.legacyRel || ''
    legacySize.value = snap.legacySize || { width: 0, height: 0 }
    if (legacyRel.value) loadLegacyImage(legacyRel.value)
    touchDirty()
    redraw()
    schedulePersist(180)
  }
}
function clearAll() {
  if (drawing) return
  if (!strokes.value.length && !legacyRel.value) return
  cleared.value = { strokes: cloneStrokes(strokes.value), legacyRel: legacyRel.value, legacySize: { ...legacySize.value } }
  strokes.value = []
  legacyRel.value = ''
  legacyToken++
  legacyImg = null
  touchDirty()
  redraw()
  schedulePersist(0)
}

function buildPayload() {
  let maxY = 0
  for (const s of strokes.value) {
    for (const p of (s.points || [])) { if (p.y > maxY) maxY = p.y }
  }
  if (legacyRel.value && legacySize.value.height) {
    const sc = cssW / Math.max(1, legacySize.value.width || cssW)
    maxY = Math.max(maxY, legacySize.value.height * sc)
  }
  const height = Math.max(720, Math.ceil(maxY + 90))
  return {
    version: 2,
    strokes: cloneStrokes(strokes.value),
    rel: legacyRel.value || '',
    legacyWidth: legacySize.value.width || 0,
    legacyHeight: legacySize.value.height || 0,
    width: Math.round(cssW || 920),
    height,
    at: localStamp()
  }
}
function schedulePersist(delay = 320) {
  clearTimeout(persistTimer)
  persistTimer = setTimeout(() => { persistTimer = null; persistNow() }, delay)
}
async function persistNow() {
  if (saving.value) { if (dirty.value) pendingPersist = true; return }
  const nid = activeNoteId
  if (!nid || !dirty.value) return
  clearTimeout(persistTimer); persistTimer = null
  const ver = inkVersion
  saving.value = true
  try {
    if (!strokes.value.length && !legacyRel.value) await saveNoteInk(nid, null)
    else await saveNoteInk(nid, buildPayload())
    if (inkVersion === ver) dirty.value = false
    lastPersistAt = Date.now()
  } catch (e) {
    toast('手绘自动保存失败：' + (e && e.message ? e.message : e), 'error')
  } finally {
    saving.value = false
    if (pendingPersist) { pendingPersist = false; schedulePersist(120) }
  }
}
async function finishNow() {
  clearTimeout(persistTimer); persistTimer = null
  const t0 = Date.now()
  while (saving.value && Date.now() - t0 < 4000) await new Promise(r => setTimeout(r, 40))
  try {
    if (dirty.value) await persistNow()
  } finally {
    stopNoteInk()
  }
}

function positionBar() {
  if (!state.noteInk.active) return
  const main = document.querySelector('.main-slot') || document.querySelector('.editor-pane')
  if (!main) return
  const r = main.getBoundingClientRect()
  const tb = document.querySelector('.ed-toolbar')
  const tbBottom = tb ? tb.getBoundingClientRect().bottom : r.top + 42
  const maxW = Math.max(300, Math.min(960, r.width - 28))
  const top = Math.max(r.top + 46, Math.min(window.innerHeight - 150, tbBottom + 8))
  barStyle.value = { position: 'fixed', top: top + 'px', left: (r.left + r.width / 2) + 'px', transform: 'translateX(-50%)', maxWidth: maxW + 'px' }
}
function queueBarPos() {
  clearTimeout(barTimer)
  barTimer = setTimeout(positionBar, 60)
}

watch(() => state.noteInk.active, async (on) => {
  if (on) {
    await loadCurrentNote(true)
    await nextTick()
    sizeCanvas()
    redraw()
    positionBar()
    requestAnimationFrame(positionBar)
  } else {
    if (drawing) onUp()
    clearTimeout(persistTimer); persistTimer = null
    if (dirty.value) await persistNow()
  }
}, { immediate: true })

watch(() => state.currentId, async (id, old) => {
  if (old && dirty.value && activeNoteId === old) {
    clearTimeout(persistTimer); persistTimer = null
    await persistNow()
  }
  loadedNoteId = ''
  await nextTick()
  await loadCurrentNote(true)
}, { flush: 'pre' })
watch(() => state.docRevision, async () => {
  if (!current.value || current.value.id !== activeNoteId) return
  applyInkFromNote(current.value)
  await nextTick()
  scheduleResize()
})
watch(() => [state.ui.rightOpen, state.ui.rightWidth, state.ui.leftCollapsed, state.ui.noteZoom], () => {
  if (!state.noteInk.active) return
  nextTick(queueBarPos)
  scheduleResize()
})
watch(() => state.ui.mode, () => { nextTick(() => { scheduleResize(); queueBarPos() }) })

function onInkKey(e) {
  if (!state.noteInk.active) return
  if (e.isComposing) return
  if (e.key === 'Escape') {
    e.preventDefault()
    if (e.stopImmediatePropagation) e.stopImmediatePropagation(); else e.stopPropagation()
    finishNow()
  }
}

onMounted(() => {
  window.addEventListener('keydown', onInkKey, true)
  window.addEventListener('resize', queueBarPos)
  const host = hostEl()
  if (host && typeof ResizeObserver !== 'undefined') {
    ro = new ResizeObserver(scheduleResize)
    ro.observe(host)
  }
  if (typeof ResizeObserver !== 'undefined') {
    const main = document.querySelector('.main-slot') || document.querySelector('.editor-pane')
    if (main) {
      mainRo = new ResizeObserver(() => { if (state.noteInk.active) queueBarPos() })
      mainRo.observe(main)
    }
  }
  loadCurrentNote(true)
})
onBeforeUnmount(() => {
  unmounted = true
  window.removeEventListener('keydown', onInkKey, true)
  window.removeEventListener('resize', queueBarPos)
  clearTimeout(persistTimer); clearTimeout(resizeTimer); clearTimeout(barTimer)
  if (ro) { try { ro.disconnect() } catch (e) {} ro = null }
  if (mainRo) { try { mainRo.disconnect() } catch (e) {} mainRo = null }
  if (dirty.value && activeNoteId) { try { persistNow() } catch (e) {} }
})
</script>

<style scoped>
.note-ink-layer { position: absolute; inset: 0; z-index: 16; pointer-events: none; }
.note-ink-overlay { position: absolute; inset: 0; pointer-events: none; }
.ink-canvas { position: absolute; inset: 0; width: 100%; height: 100%; pointer-events: none; cursor: default; border-radius: 4px; touch-action: none; }
.note-ink-overlay.interactive .ink-canvas { pointer-events: auto; cursor: crosshair; }
.ink-bar { position: fixed; z-index: 430; max-width: min(960px, calc(100vw - 28px)); background: var(--card); border: 1px solid var(--line-strong); border-radius: 14px; box-shadow: var(--shadow-lg); padding: 8px 10px 9px; display: flex; flex-direction: column; gap: 7px; }
.ib-head { display: flex; align-items: center; gap: 8px; font-size: 11.5px; color: var(--muted); }
.ib-badge { flex-shrink: 0; padding: 2px 7px; border-radius: 6px; background: linear-gradient(135deg, var(--accent), var(--accent-2)); color: var(--accent-ink); font-size: 10.5px; font-weight: 800; }
.ib-hint { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ib-state { flex-shrink: 0; font-size: 10px; padding: 2px 6px; border-radius: 6px; background: var(--mint-soft, rgba(99, 215, 168, .14)); color: var(--mint, #63d7a8); font-weight: 700; }
.ib-state.saving { background: var(--amber-soft); color: var(--amber); }
.ib-row { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.ib-group { display: inline-flex; align-items: center; gap: 4px; padding: 3px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); }
.ib-btn { display: inline-flex; align-items: center; gap: 4px; height: 28px; padding: 0 8px; border-radius: 7px; color: var(--muted); font-size: 11.5px; transition: all var(--t-fast); }
.ib-btn:hover:not(:disabled) { background: var(--accent-soft); color: var(--text); }
.ib-btn.active { background: var(--accent); color: var(--accent-ink); font-weight: 700; }
.ib-btn.primary { background: linear-gradient(135deg, var(--accent), var(--accent-2)); color: var(--accent-ink); font-weight: 700; padding: 0 10px; }
.ib-btn.primary:hover:not(:disabled) { filter: brightness(1.06); color: var(--accent-ink); }
.ib-btn:disabled { opacity: .4; cursor: not-allowed; }
.ib-color { width: 18px; height: 18px; border-radius: 50%; border: 2px solid transparent; box-shadow: 0 0 0 1px var(--line-strong); transition: transform 100ms; }
.ib-color:hover { transform: scale(1.12); }
.ib-color.active { border-color: var(--card); box-shadow: 0 0 0 2px var(--accent); }
.ib-group.size { padding: 0 8px; height: 36px; gap: 6px; font-size: 11px; color: var(--muted); }
.ib-group.size input { width: 72px; accent-color: var(--accent); }
.size-dot { display: inline-block; border-radius: 50%; flex-shrink: 0; opacity: .85; }
@media (max-width: 780px) { .ib-hint { display: none; } }
</style>