<template>
  <NodeViewWrapper class="hw-block" contenteditable="false" data-handwriting-block>
    <div class="hw-head">
      <span class="hw-grip" data-drag-handle title="拖动"><GripVertical :size="14" /></span>
      <span class="hw-icon"><PenTool :size="14" /></span>
      <span class="hw-title"><MathText :text="node.attrs.title || '手写推导'" :break-lines="false" /></span>
      <span class="hw-count">{{ pages.length }} 页 · 笔迹可再次编辑</span>
      <div class="hw-actions">
        <button class="btn sm" @mousedown.prevent.stop @click.stop="edit"><SquarePen :size="13" />打开画板</button>
        <button class="btn sm danger-ghost" title="删除手写块" @mousedown.prevent.stop @click.stop="deleteNode"><Trash2 :size="13" /></button>
      </div>
    </div>
    <div class="hw-pages" :class="{ masked: hidden }">
      <div v-for="(p, i) in pages" :key="p.id || i" class="hw-page" @dblclick="edit">
        <CanvasPreview :page="p" />
        <span class="hw-page-no">P{{ i + 1 }}</span>
      </div>
      <div v-if="!pages.length" class="hw-empty">还没有手写内容，点击“打开画板”开始书写</div>
      <Transition name="fade">
        <div v-if="hidden" class="hw-mask" @click="revealed = true">
          <EyeOff :size="18" />
          <span>复习模式 · 点击查看手写推导</span>
        </div>
      </Transition>
    </div>
  </NodeViewWrapper>
</template>

<script setup>
import { computed, ref, watch } from 'vue'
import { NodeViewWrapper } from '@tiptap/vue-3'
import { GripVertical, PenTool, SquarePen, Trash2, EyeOff } from 'lucide-vue-next'
import CanvasPreview from './CanvasPreview.vue'
import MathText from './MathText.vue'
import { openCanvas, state } from '../store.js'

const props = defineProps(['node', 'editor', 'getPos', 'updateAttributes', 'deleteNode', 'selected'])
const pages = computed(() => props.node.attrs.pages || [])
const revealed = ref(false)
const hidden = computed(() => state.ui.mode === 'review' && !revealed.value && pages.value.length > 0)
watch(() => state.ui.mode, m => { if (m !== 'review') revealed.value = false })

function edit() {
  const copy = JSON.parse(JSON.stringify(pages.value || []))
  openCanvas({
    pages: copy,
    mode: copy.some(p => p.bg) ? 'annotation' : 'handwriting',
    title: props.node.attrs.title || '手写推导',
    onSave: (newPages, title) => {
      return props.updateAttributes({ pages: newPages, title })
    }
  })
}
</script>

<style scoped>
.hw-block { position: relative; margin: 14px 0; padding: 10px 12px 12px; border-radius: 14px; background: var(--field); border: 1px solid var(--line); }
.hw-head { display: flex; align-items: center; gap: 7px; margin-bottom: 9px; }
.hw-grip { color: var(--faint); cursor: grab; display: inline-flex; padding: 2px; border-radius: 5px; opacity: .7; }
.hw-grip:hover { opacity: 1; color: var(--accent); background: var(--accent-soft); }
.hw-icon { color: var(--accent); display: inline-flex; }
.hw-title { font-size: 12.5px; font-weight: 700; color: var(--text); }
.hw-count { font-size: 11px; color: var(--faint); }
.hw-actions { margin-left: auto; display: flex; gap: 5px; }
.danger-ghost:hover { color: var(--danger); background: var(--pink-soft); border-color: transparent; }
.hw-pages { display: grid; grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); gap: 9px; position: relative; }
.hw-page { position: relative; cursor: zoom-in; }
.hw-page-no { position: absolute; right: 7px; bottom: 7px; font-size: 10px; padding: 1px 6px; border-radius: 5px; background: rgba(10, 12, 22, .66); color: var(--muted); backdrop-filter: blur(4px); }
.hw-empty { grid-column: 1 / -1; padding: 20px; text-align: center; color: var(--faint); font-size: 12px; border: 1px dashed var(--line-strong); border-radius: 10px; }
.hw-pages.masked .hw-page { filter: blur(9px); pointer-events: none; user-select: none; }
.hw-mask { position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 6px; border-radius: 10px; background: color-mix(in srgb, var(--bg) 55%, transparent); color: var(--accent); font-size: 12.5px; font-weight: 600; cursor: pointer; backdrop-filter: blur(2px); z-index: 2; }
</style>
