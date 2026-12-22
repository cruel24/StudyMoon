<template>
  <div ref="wrap" class="canvas-preview" :style="{ aspectRatio: `${page.w || 1200} / ${page.h || 560}` }">
    <canvas ref="cv"></canvas>
  </div>
</template>

<script setup>
import { ref, watch, onMounted, onBeforeUnmount, nextTick } from 'vue'
import { renderPageToCanvas, loadImage } from '../lib/canvasEngine.js'
import { assetUrl } from '../lib/bridge.js'

const props = defineProps({ page: { type: Object, required: true } })
const wrap = ref(null)
const cv = ref(null)
let ro = null
let bgImg = null
let raf = 0

async function render() {
  await nextTick()
  if (!cv.value) return
  try {
    if (props.page.bg) {
      bgImg = await loadImage(assetUrl(props.page.bg))
    } else bgImg = null
  } catch (e) { bgImg = null }
  renderPageToCanvas(cv.value, props.page, { bgImage: bgImg, width: cv.value.clientWidth || 520 })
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