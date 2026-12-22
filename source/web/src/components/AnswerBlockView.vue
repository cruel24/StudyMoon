<template>
  <NodeViewWrapper class="answer-block" :class="{ open: visible }" data-answer-block>
    <div class="ans-head">
      <span class="ans-grip" data-drag-handle title="拖动"><GripVertical :size="14" /></span>
      <span class="ans-tag"><KeyRound :size="13" /> {{ node.attrs.label || '答案与解析' }}</span>
      <span class="ans-hint">{{ state.ui.mode === 'review' ? '先独立作答，再核对答案' : '隐藏答案可用于自我检测' }}</span>
      <button class="ans-toggle" @mousedown.prevent.stop @click.stop="toggle">
        <component :is="visible ? Eye : EyeOff" :size="13" /><span>{{ visible ? '收起' : '展开答案' }}</span>
      </button>
    </div>
    <div v-show="visible" class="ans-body"><NodeViewContent /></div>
    <div v-if="!visible" class="ans-mask" @click="expand">
      <div class="ans-mask-orb"><EyeOff :size="17" /></div>
      <span>{{ state.ui.mode === 'review' ? '点击查看参考答案与解析' : '答案已收起 · 点击展开' }}</span>
    </div>
  </NodeViewWrapper>
</template>

<script setup>
import { computed, ref, watch } from 'vue'
import { NodeViewWrapper, NodeViewContent } from '@tiptap/vue-3'
import { GripVertical, KeyRound, Eye, EyeOff } from 'lucide-vue-next'
import { state } from '../store.js'

const props = defineProps(['node', 'editor', 'getPos', 'updateAttributes', 'deleteNode', 'selected'])
// V10.3.1-M：参考答案默认收起，点击按钮或遮罩后展开；进入/切换复盘模式时同样重新收起
const manual = ref(false)
const revealed = ref(false)
watch(() => state.ui.mode, () => { revealed.value = false; manual.value = false })
const visible = computed(() => manual.value && !(state.ui.mode === 'review' && !revealed.value))
function expand() {
  if (state.ui.mode === 'review') { revealed.value = true; manual.value = true }
  else manual.value = true
}
function toggle() {
  if (state.ui.mode === 'review') { revealed.value = !revealed.value; manual.value = true }
  else manual.value = !manual.value
}
</script>

<style scoped>
.answer-block { position: relative; margin: 12px 0 4px; border-radius: 12px; border: 1px dashed var(--line-strong); background: var(--field); overflow: hidden; }
.ans-head { display: flex; align-items: center; gap: 8px; padding: 7px 10px 7px 5px; min-height: 34px; }
.ans-grip { color: var(--faint); cursor: grab; display: inline-flex; padding: 2px; border-radius: 5px; opacity: .55; }
.ans-grip:hover { opacity: 1; color: var(--accent); }
.ans-tag { display: inline-flex; align-items: center; gap: 5px; font-size: 12px; font-weight: 700; color: var(--mint); padding: 3px 8px; border-radius: 7px; background: var(--mint-soft); flex-shrink: 0; }
.ans-hint { font-size: 11px; color: var(--faint); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ans-toggle { margin-left: auto; display: inline-flex; align-items: center; gap: 4px; height: 25px; padding: 0 8px; border-radius: 7px; font-size: 11.5px; color: var(--muted); flex-shrink: 0; }
.ans-toggle:hover { background: var(--accent-soft); color: var(--accent); }
.ans-body { padding: 2px 16px 12px 30px; font-size: 14.5px; line-height: 1.78; color: var(--text-2); }
.ans-body :deep(p) { margin: 6px 0; }
.ans-body :deep(strong) { color: var(--text); }
.ans-mask { display: flex; align-items: center; justify-content: center; gap: 8px; padding: 14px 12px 16px; color: var(--accent); font-size: 12.5px; font-weight: 600; cursor: pointer; border-top: 1px dashed var(--line); transition: background var(--t-fast); }
.ans-mask:hover { background: var(--accent-softer); }
.ans-mask-orb { width: 28px; height: 28px; border-radius: 9px; background: var(--accent-soft); display: inline-flex; align-items: center; justify-content: center; }
</style>