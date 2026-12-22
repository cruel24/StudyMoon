<template>
  <span class="math-text" v-html="html"></span>
</template>

<script setup>
import { computed } from 'vue'
import { renderReadableHtml } from '../lib/readableHtml.js'

const props = defineProps({
  text: { type: [String, Number], default: '' },
  breakLines: { type: Boolean, default: true }
})

// 统一走 lib/mathtext.js 的全局渲染器：与 AI 面板、搜索、标题预览保持完全一致的识别规则
const html = computed(() => renderReadableHtml(props.text, { breakLines: props.breakLines }))
</script>

<style scoped>
.math-text { display: inline; white-space: pre-wrap; word-break: break-word; }
.math-text :deep(.mt-inline) { display: inline; white-space: nowrap; padding: 0 1px; }
.math-text :deep(.mt-inline .katex) { font-size: 1.04em; }
.math-text :deep(.mt-display) { display: block; margin: 6px 0; overflow-x: auto; overflow-y: hidden; text-align: center; }
.math-text :deep(.mt-display .katex-display) { margin: 0; }
.math-text :deep(.mt-sup), .math-text :deep(.mt-sub) { font-size: 0.72em; line-height: 0; }
.math-text :deep(.tex-error) { color: var(--danger); font-family: Consolas, monospace; font-size: 0.92em; }
</style>
