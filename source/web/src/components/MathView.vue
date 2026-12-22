<template>
  <NodeViewWrapper
    :as="isBlock ? 'div' : 'span'"
    class="math-node"
    :class="[isBlock ? 'math-block' : 'math-inline', { selected: selected }]"
    :data-math-block="isBlock ? '' : undefined"
    :data-math-inline="!isBlock ? '' : undefined"
    :data-latex="node.attrs.latex"
    contenteditable="false"
  >
    <span v-if="isBlock" class="math-grip" data-drag-handle title="拖动公式"><GripVertical :size="14" /></span>
    <span class="math-render" v-html="html"></span>
    <span v-if="isBlock" class="math-actions">
      <button title="编辑公式" @mousedown.prevent.stop @click.stop="edit"><Edit3 :size="13" /></button>
      <button title="删除公式" @mousedown.prevent.stop @click.stop="deleteNode"><Trash2 :size="13" /></button>
    </span>
  </NodeViewWrapper>
</template>

<script setup>
import { computed } from 'vue'
import { NodeViewWrapper } from '@tiptap/vue-3'
import { GripVertical, Edit3, Trash2 } from 'lucide-vue-next'
import { renderTex } from '../lib/tex.js'
import { openFormulaModal } from '../store.js'

const props = defineProps(['node', 'editor', 'getPos', 'updateAttributes', 'deleteNode', 'selected'])
const isBlock = computed(() => props.node.type.name === 'mathBlock')
const html = computed(() => renderTex(props.node.attrs.latex || '', isBlock.value))

function edit() {
  openFormulaModal({
    latex: props.node.attrs.latex || '', display: isBlock.value,
    onSave: (val) => {
      const clean = (val || '').trim()
      if (clean) props.updateAttributes({ latex: clean })
      else props.deleteNode()
    }
  })
}
</script>

<style scoped>
.math-node { position: relative; }
.math-inline { display: inline-block; padding: 0 2px; border-radius: 4px; cursor: pointer; vertical-align: baseline; }
.math-inline:hover { background: var(--accent-soft); }
.math-inline :deep(.katex) { font-size: 1.02em; }
.math-block { display: block; margin: 12px 0; padding: 16px 18px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); text-align: center; overflow-x: auto; transition: border-color var(--t-fast), background var(--t-fast); }
.math-block:hover { border-color: var(--line-strong); background: var(--card-2); }
.math-block.selected { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }
.math-render { cursor: pointer; display: inline-block; max-width: 100%; }
.math-block .math-render { cursor: pointer; }
.math-grip { position: absolute; left: 6px; top: 50%; transform: translateY(-50%); color: var(--faint); cursor: grab; opacity: 0; transition: opacity var(--t-fast); display: inline-flex; padding: 3px; border-radius: 5px; }
.math-block:hover .math-grip { opacity: 1; }
.math-grip:hover { color: var(--accent); background: var(--accent-soft); }
.math-actions { position: absolute; right: 8px; top: 8px; display: flex; gap: 3px; opacity: 0; transition: opacity var(--t-fast); }
.math-block:hover .math-actions { opacity: 1; }
.math-actions button { width: 25px; height: 25px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted); background: var(--card); border: 1px solid var(--line); }
.math-actions button:hover { color: var(--accent); border-color: var(--line-strong); }
</style>