<template>
  <NodeViewWrapper class="fold-block" :class="{ closed: !open }" data-fold-block>
    <div class="fold-head">
      <span class="fold-grip" data-drag-handle title="拖动"><GripVertical :size="14" /></span>
      <button class="fold-toggle" :title="open ? '收起' : '展开'" @mousedown.prevent.stop @click.stop="toggle">
        <ChevronRight :size="15" class="chev" :class="{ open }" />
      </button>
      <input class="fold-title" :value="titleDraft" maxlength="50" placeholder="折叠标题" spellcheck="false"
             @input="onTitleInput" @keydown.enter="imeBlur($event)" @keydown.stop @mousedown.stop @click.stop />
      <span class="fold-state">{{ open ? '已展开' : '已折叠' }}</span>
    </div>
    <div v-if="titleHasMath" class="fold-title-preview"><span>渲染预览</span><MathText :text="titleDraft" :break-lines="false" /></div>
    <div v-show="open" class="fold-body">
      <NodeViewContent />
    </div>
  </NodeViewWrapper>
</template>

<script setup>
import { computed, ref, watch } from 'vue'
import { NodeViewWrapper, NodeViewContent } from '@tiptap/vue-3'
import { GripVertical, ChevronRight } from 'lucide-vue-next'
import MathText from './MathText.vue'
import { containsMathSyntax } from '../lib/mathtext.js'
import { imeBlur } from '../lib/ime.js'

const props = defineProps(['node', 'editor', 'getPos', 'updateAttributes', 'deleteNode', 'selected'])
const open = computed(() => props.node.attrs.open !== false)
const titleDraft = ref(props.node.attrs.title || '')
const titleHasMath = computed(() => containsMathSyntax(titleDraft.value))
watch(() => props.node.attrs.title, v => { if (v !== titleDraft.value) titleDraft.value = v || '' })
function toggle() { props.updateAttributes({ open: !open.value }) }
function onTitleInput(e) { titleDraft.value = e.target.value; props.updateAttributes({ title: e.target.value }) }
</script>

<style scoped>
.fold-block { margin: 12px 0; border-radius: 12px; border: 1px solid var(--line); background: var(--field); overflow: hidden; transition: border-color var(--t-fast); }
.fold-block:hover { border-color: var(--line-strong); }
.fold-head { display: flex; align-items: center; gap: 6px; padding: 5px 10px 5px 5px; min-height: 36px; }
.fold-grip { color: var(--faint); cursor: grab; display: inline-flex; padding: 2px; border-radius: 5px; opacity: .5; }
.fold-grip:hover { opacity: 1; color: var(--accent); }
.fold-toggle { width: 25px; height: 25px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted); flex-shrink: 0; transition: all var(--t-fast); }
.fold-toggle:hover { background: var(--accent-soft); color: var(--accent); }
.chev { transition: transform var(--t) var(--ease); }
.chev.open { transform: rotate(90deg); }
.fold-title { flex: 1; min-width: 40px; height: 27px; padding: 0 6px; background: transparent; border: 1px solid transparent; border-radius: 7px; font-size: 13px; font-weight: 700; color: var(--text); outline: none; }
.fold-title:hover { background: var(--card); }
.fold-title:focus { background: var(--card); border-color: var(--line-strong); }
.fold-state { font-size: 10.5px; color: var(--faint); flex-shrink: 0; padding-right: 4px; }
.fold-body { padding: 0 16px 12px 36px; font-size: 14.5px; line-height: 1.78; color: var(--text-2); }
.fold-body :deep(p) { margin: 4px 0; }
.fold-title-preview { display: flex; align-items: baseline; gap: 6px; margin: -2px 10px 6px 36px; padding: 4px 8px; border-radius: 7px; background: var(--card); border: 1px dashed var(--line-strong); font-size: 12.5px; color: var(--text-2); overflow-x: auto; }
.fold-title-preview > span { flex-shrink: 0; font-size: 9px; font-weight: 700; color: var(--accent); padding: 1px 5px; border-radius: 5px; background: var(--accent-soft); }
</style>
