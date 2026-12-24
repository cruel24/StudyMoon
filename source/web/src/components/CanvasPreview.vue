<template>
  <div ref="wrap" class="canvas-preview" :style="{ aspectRatio: `${page.w || 1200} / ${page.h || 560}` }">
    <canvas ref="cv"></canvas>
  </div>
</template>

<script setup>
import { ref, watch, onMounted, onBeforeUnmount, nextTick } from 'vue'
import { renderPageToCanvas, loadImage, photoPaths } from '../lib/canvasEngine.js'
import { assetUrl } from '../lib/bridge.js'

const props = defineProps({ page: { type: Object, required: true } })
const wrap = ref(null)
const cv = ref(null)
let ro = null
let generation = 0
let lastBg = ''
const imageCache = new Map()
function getImage(path) {
  if (!path) return null
  if (!imageCache.has(path)) imageCache.set(path, loadImage(assetUrl(path)).catch(() => null))
  return imageCache.get(path)
}
let raf = 0

async function render() {
  const id = ++generation
  await nextTick()
  if (!cv.value) return
  const paths = photoPaths(props.page)
  for (const path of imageCache.keys()) if (path !== props.page.bg && !paths.includes(path)) imageCache.delete(path)
  if (lastBg && lastBg !== props.page.bg) imageCache.delete(lastBg)
  lastBg = props.page.bg || ''
  const bgImg = await getImage(props.page.bg)
  const photos = new Map(await Promise.all(paths.map(async rel => [rel, await getImage(rel)])))
  if (!cv.value || id !== generation) return
  renderPageToCanvas(cv.value, props.page, { bgImage: bgImg, photos, width: cv.value.clientWidth || 520 })
}

function schedule() {
  if (raf) cancelAnimationFrame(raf)
  raf = requestAnimationFrame(() => { raf = 0; render() })
}

watch(() => props.page, schedule, { deep: true })
onMounted(() => {
  schedule()
  if (window.ResizeObserver && wrap.value) { ro = new ResizeObserver(schedule); ro.observe(wrap.value) }
})
onBeforeUnmount(() => { if (ro) ro.disconnect(); if (raf) cancelAnimationFrame(raf) })
</script>

<style scoped>
.canvas-preview { width: 100%; border-radius: 10px; overflow: hidden; background: #121827; border: 1px solid var(--line); line-height: 0; }
.canvas-preview canvas { width: 100%; height: 100%; display: block; }
</style>
