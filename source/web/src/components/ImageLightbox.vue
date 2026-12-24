<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="p" class="il-mask" data-testid="image-lightbox" @click.self="closeImagePreview" @wheel.prevent="onWheel">
        <div class="il-panel card" role="dialog" aria-modal="true" :aria-label="p.title">
          <header class="il-head">
            <div class="il-title"><ImageIcon :size="15" /><b>{{ p.title }}</b><span v-if="p.images.length > 1" class="il-count">{{ p.index + 1 }} / {{ p.images.length }}</span></div>
            <div class="il-head-actions">
              <button class="icon-btn sm" title="缩小" @click="zoomOut"><ZoomOut :size="14" /></button>
              <button class="icon-btn sm" title="当前缩放，点击复位" @click="zoom = 1">{{ Math.round(zoom * 100) }}%</button>
              <button class="icon-btn sm" title="放大" @click="zoomIn"><ZoomIn :size="14" /></button>
              <button class="icon-btn sm" title="关闭 (Esc)" @click="closeImagePreview"><X :size="15" /></button>
            </div>
          </header>

          <div class="il-stage" :class="{ zoomed: zoom > 1.02 }" @dblclick="zoom = zoom > 1.02 ? 1 : 1.7">
            <button v-if="p.images.length > 1" class="il-nav prev" title="上一张 (←)" @click="go(-1)"><ChevronLeft :size="20" /></button>
            <div class="il-media" :style="mediaStyle">
              <CanvasPreview v-if="cur.page" :page="cur.page" />
              <img v-else :src="assetUrl(cur.rel)" :alt="cur.caption || p.title" draggable="false" />
            </div>
            <button v-if="p.images.length > 1" class="il-nav next" title="下一张 (→)" @click="go(1)"><ChevronRight :size="20" /></button>
          </div>

          <footer class="il-foot">
            <div class="il-caption">
              <b>{{ cur.caption || p.caption || (cur.page ? '手写批注页' : '原图') }}</b>
              <small v-if="cur.page">来自画板批注 · 可继续编辑，原图不会被覆盖</small>
              <small v-else>双击图片或滚轮缩放 · 方向键切换 · Esc 关闭</small>
            </div>
            <div v-if="p.actions.length" class="il-actions">
              <button v-for="(a, i) in p.actions" :key="i" class="btn sm" :class="{ primary: a.primary }" @click="run(a)">
                <PenTool v-if="a.kind === 'annotate'" :size="13" /><Sparkles v-else-if="a.kind === 'ai'" :size="13" /><span>{{ a.label }}</span>
              </button>
            </div>
          </footer>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { computed, ref, watch, onMounted, onBeforeUnmount } from 'vue'
import { Image as ImageIcon, X, ZoomIn, ZoomOut, ChevronLeft, ChevronRight, PenTool, Sparkles } from 'lucide-vue-next'
import { state, closeImagePreview } from '../store.js'
import { assetUrl } from '../lib/bridge.js'
import CanvasPreview from './CanvasPreview.vue'

const p = computed(() => state.modals.imagePreview)
const zoom = ref(1)
const cur = computed(() => {
  const d = p.value
  if (!d || !d.images || !d.images.length) return {}
  return d.images[Math.max(0, Math.min(d.images.length - 1, d.index || 0))] || {}
})
const mediaStyle = computed(() => ({ transform: `scale(${zoom.value})` }))
watch(() => p.value && p.value.index, () => { zoom.value = 1 })
watch(p, v => { if (!v) zoom.value = 1 })

function zoomIn() { zoom.value = Math.min(3, Math.round((zoom.value + 0.2) * 10) / 10) }
function zoomOut() { zoom.value = Math.max(0.6, Math.round((zoom.value - 0.2) * 10) / 10) }
function onWheel(e) { if (!p.value) return; if (e.deltaY < 0) zoomIn(); else zoomOut() }
function go(d) {
  const dpl = p.value; if (!dpl) return
  dpl.index = (dpl.index + d + dpl.images.length) % dpl.images.length
}
function run(a) {
  const curVal = cur.value
  const idx = p.value ? p.value.index : 0
  closeImagePreview()
  try { if (a && typeof a.run === 'function') a.run(curVal, idx) } catch (e) { console.error(e) }
}
function onKey(e) {
  if (!p.value) return
  if (e.isComposing) return
  if (e.key === 'Escape') { e.preventDefault(); e.stopImmediatePropagation(); closeImagePreview() }
  else if (e.key === 'ArrowLeft') { e.preventDefault(); go(-1) }
  else if (e.key === 'ArrowRight') { e.preventDefault(); go(1) }
  else if (e.key === '+' || e.key === '=') { e.preventDefault(); zoomIn() }
  else if (e.key === '-') { e.preventDefault(); zoomOut() }
  else if (e.key === '0') { e.preventDefault(); zoom.value = 1 }
}
onMounted(() => window.addEventListener('keydown', onKey, true))
onBeforeUnmount(() => window.removeEventListener('keydown', onKey, true))
</script>

<style scoped>
.il-mask { position: fixed; inset: 0; z-index: 460; background: rgba(5, 6, 14, .8); backdrop-filter: blur(12px); display: flex; align-items: center; justify-content: center; padding: 24px; }
.il-panel { width: min(1080px, 96vw); height: min(86vh, 820px); display: flex; flex-direction: column; border-radius: 20px; overflow: hidden; background: var(--card); border: 1px solid var(--line-strong); box-shadow: var(--shadow-lg); }
.il-head { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 9px 12px 9px 16px; border-bottom: 1px solid var(--line); background: var(--side); flex-shrink: 0; }
.il-title { display: flex; align-items: center; gap: 8px; min-width: 0; font-size: 13px; }
.il-title svg { color: var(--accent); flex-shrink: 0; }
.il-title b { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; font-weight: 700; }
.il-count { font-size: 11px; color: var(--muted); background: var(--field); padding: 2px 7px; border-radius: 99px; font-family: var(--mono); }
.il-head-actions { display: flex; align-items: center; gap: 2px; flex-shrink: 0; font-size: 11px; }
.il-stage { flex: 1; min-height: 0; position: relative; display: flex; align-items: center; justify-content: center; overflow: auto; padding: 18px 52px; background:
  radial-gradient(600px 300px at 50% 0%, color-mix(in srgb, var(--accent) 10%, transparent), transparent 70%), var(--bg-deep); }
.il-media { max-width: 100%; max-height: 100%; display: flex; align-items: center; justify-content: center; transition: transform 180ms var(--ease); transform-origin: center center; }
.il-stage.zoomed { align-items: flex-start; justify-content: flex-start; }
.il-stage.zoomed .il-media { max-height: none; flex-shrink: 0; margin: auto; }
.il-media img { max-width: 100%; max-height: calc(86vh - 150px); object-fit: contain; border-radius: 8px; background: #fff; box-shadow: 0 18px 50px rgba(0, 0, 0, .4); user-select: none; }
.il-media :deep(.cvp-wrap), .il-media :deep(canvas) { max-width: 100%; max-height: calc(86vh - 150px); width: auto !important; height: auto !important; border-radius: 8px; box-shadow: 0 18px 50px rgba(0, 0, 0, .4); }
.il-nav { position: absolute; top: 50%; transform: translateY(-50%); width: 38px; height: 38px; border-radius: 50%; display: inline-flex; align-items: center; justify-content: center; background: var(--glass); border: 1px solid var(--line-strong); color: var(--text); backdrop-filter: blur(14px); z-index: 3; transition: all 150ms; }
.il-nav:hover { background: var(--accent-soft); color: var(--accent); transform: translateY(-50%) scale(1.06); }
.il-nav.prev { left: 10px; } .il-nav.next { right: 10px; }
.il-foot { display: flex; align-items: center; justify-content: space-between; gap: 14px; padding: 10px 16px 12px; border-top: 1px solid var(--line); background: var(--side); flex-shrink: 0; flex-wrap: wrap; }
.il-caption { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
.il-caption b { font-size: 12px; font-weight: 700; color: var(--text-2); }
.il-caption small { font-size: 10.5px; color: var(--faint); }
.il-actions { display: flex; gap: 7px; flex-wrap: wrap; }
@media (max-width: 640px) { .il-panel { height: 92vh; } .il-stage { padding: 12px 44px; } .il-foot { padding: 9px 11px; } }
</style>
