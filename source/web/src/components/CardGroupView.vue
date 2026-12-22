<template>
  <NodeViewWrapper class="card-group" :class="{ collapsed: !!node.attrs.collapsed, selected }" :style="{ '--cg-accent': accent }">
    <div class="cg-head" contenteditable="false" @mousedown.stop>
      <span class="cg-grip" data-drag-handle title="拖动整组"><GripVertical :size="15" /></span>
      <input class="cg-title" :value="node.attrs.title || '选项卡组合'" placeholder="组合名称" title="点击重命名组合" @change="onRename" @keydown.enter="imeBlur($event)" />
      <span class="cg-count">{{ count }} 张</span>
      <div class="cg-actions">
        <button class="cg-btn" title="整组上移" @click="moveGroup(-1)"><ChevronUp :size="14" /></button>
        <button class="cg-btn" title="整组下移" @click="moveGroup(1)"><ChevronDown :size="14" /></button>
        <button class="cg-btn" :title="node.attrs.collapsed ? '展开组合' : '折叠组合'" @click="toggleCollapse">
          <ChevronDown v-if="node.attrs.collapsed" :size="15" />
          <ChevronUp v-else :size="15" />
        </button>
        <button class="cg-btn danger" title="拆分组合：组内卡片恢复为独立选项卡" @click="ungroup"><Ungroup :size="14" /><span>拆分组合</span></button>
      </div>
    </div>
    <NodeViewContent class="cg-body" />
  </NodeViewWrapper>
</template>

<script setup>
import { computed, provide, watch, onMounted } from 'vue'
import { NodeViewWrapper, NodeViewContent } from '@tiptap/vue-3'
import { GripVertical, ChevronUp, ChevronDown, Ungroup } from 'lucide-vue-next'
import { ungroupInEditor, moveGroupInEditor } from '../lib/cardOps.js'
import { imeBlur } from '../lib/ime.js'
import { toast } from '../store.js'

const props = defineProps({ node: { type: Object, required: true }, editor: { type: Object, required: true }, getPos: { type: Function, default: null }, selected: { type: Boolean, default: false }, updateAttributes: { type: Function, required: true } })

const count = computed(() => Number(props.node.childCount) || 0)
const accent = computed(() => {
  const first = props.node.firstChild
  const kind = first && first.attrs ? first.attrs.kind : 'core'
  const map = { question: '#8fcaff', core: '#b4a1ff', related: '#74e6cb', pitfall: '#ffd18b', quiz: '#ffadbb' }
  return map[kind] || '#b4a1ff'
})

provide('cardGroupCtx', {
  inGroup: true,
  gid: () => props.node.attrs.gid || '',
  moveGroup: (dir) => moveGroupInEditor(props.editor, props.node.attrs.gid, dir),
  ungroup: () => ungroupInEditor(props.editor, props.node.attrs.gid)
})

function onRename(e) {
  props.updateAttributes({ title: (e.target.value || '').trim() || '选项卡组合' })
}
function toggleCollapse() {
  props.updateAttributes({ collapsed: !props.node.attrs.collapsed })
}
function moveGroup(dir) {
  if (!moveGroupInEditor(props.editor, props.node.attrs.gid, dir)) toast(dir < 0 ? '已到最上方' : '已到最下方')
}
function ungroup() {
  if (ungroupInEditor(props.editor, props.node.attrs.gid)) toast('已拆分组合，组内选项卡恢复独立')
}
onMounted(() => {
  if (!props.node.attrs.gid) props.updateAttributes({ gid: 'cg_' + Date.now().toString(36) + Math.random().toString(36).slice(2, 6) })
})
watch(() => props.node.attrs.gid, (gid) => {
  if (!gid) props.updateAttributes({ gid: 'cg_' + Date.now().toString(36) + Math.random().toString(36).slice(2, 6) })
})
</script>

<style scoped>
.card-group { position: relative; margin: 4px 0 16px; padding: 8px 10px 4px 14px; border-radius: 16px; border: 1.5px dashed color-mix(in srgb, var(--cg-accent, var(--accent)) 48%, var(--line-strong)); background: color-mix(in srgb, var(--cg-accent, var(--accent)) 5%, transparent); transition: border-color var(--t-fast), background-color var(--t-fast); }
.card-group:hover { border-color: color-mix(in srgb, var(--cg-accent, var(--accent)) 72%, var(--line-strong)); }
.card-group.selected { box-shadow: 0 0 0 2px var(--accent-soft); }
.cg-head { display: flex; align-items: center; gap: 6px; padding: 2px 2px 8px; user-select: none; }
.cg-grip { display: inline-flex; align-items: center; color: var(--faint); cursor: grab; padding: 2px; border-radius: 5px; }
.cg-grip:hover { color: var(--text-2); background: var(--field); }
.cg-title { flex: 1; min-width: 40px; height: 26px; padding: 0 7px; border-radius: 7px; border: 1px solid transparent; background: transparent; color: var(--text); font-size: 12.5px; font-weight: 750; outline: none; }
.cg-title:hover { border-color: var(--line); background: var(--field); }
.cg-title:focus { border-color: var(--accent); background: var(--card); }
.cg-count { flex-shrink: 0; font-size: 10.5px; padding: 2px 7px; border-radius: 6px; background: var(--field); color: var(--muted); border: 1px solid var(--line); }
.cg-actions { display: inline-flex; align-items: center; gap: 3px; flex-shrink: 0; }
.cg-btn { display: inline-flex; align-items: center; gap: 3px; height: 26px; min-width: 26px; justify-content: center; padding: 0 6px; border-radius: 7px; color: var(--muted); font-size: 11px; font-weight: 650; transition: all var(--t-fast); }
.cg-btn:hover { background: var(--accent-soft); color: var(--text); }
.cg-btn.danger { color: #ff9a9a; }
.cg-btn.danger:hover { background: rgba(255, 107, 107, .14); color: #ff8a8a; }
.cg-body { display: flex; flex-direction: column; gap: 2px; }
.cg-body :deep(.study-card) { margin-bottom: 10px; }
.card-group.collapsed .cg-body { display: none; }
.card-group.collapsed { padding-bottom: 8px; }
@media (max-width: 860px) { .cg-btn.danger span { display: none; } }
</style>
