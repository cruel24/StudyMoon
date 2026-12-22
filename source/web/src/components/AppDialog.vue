<template>
  <Teleport to="body">
    <Transition name="dialog">
      <div v-if="state.dialog.open" class="ad-mask" data-testid="app-dialog" @pointerdown.self="cancel">
        <div ref="panelRef" class="ad-panel" :class="{ danger: state.dialog.danger, prompt: state.dialog.kind === 'prompt' }" role="alertdialog" aria-modal="true" :aria-label="state.dialog.title">
          <div class="ad-ico" :class="{ danger: state.dialog.danger }">
            <component :is="icon" :size="20" />
          </div>
          <div class="ad-main">
            <h3>{{ state.dialog.title }}</h3>
            <p v-if="state.dialog.message" class="ad-msg">{{ state.dialog.message }}</p>
            <p v-if="state.dialog.detail" class="ad-detail">{{ state.dialog.detail }}</p>
            <template v-if="state.dialog.kind === 'prompt'">
              <label v-if="state.dialog.inputLabel" class="ad-label">{{ state.dialog.inputLabel }}</label>
              <input ref="inputRef" v-model="state.dialog.value" class="field ad-input" type="text" :placeholder="state.dialog.placeholder" :maxlength="state.dialog.maxlength" spellcheck="false" autocomplete="off" @keydown.stop />
            </template>
          </div>
          <div class="ad-actions">
            <button ref="cancelBtn" type="button" class="ad-btn" data-testid="dialog-cancel" @click="cancel">{{ state.dialog.cancelText }}</button>
            <button ref="confirmBtn" type="button" class="ad-btn" :class="state.dialog.danger ? 'ad-danger' : 'ad-primary'" data-testid="dialog-confirm" @click="ok">{{ state.dialog.confirmText }}</button>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import { AlertTriangle, HelpCircle, PencilLine, Trash2 } from 'lucide-vue-next'
import { state, closeDialog } from '../store.js'

const panelRef = ref(null)
const inputRef = ref(null)
const cancelBtn = ref(null)
const confirmBtn = ref(null)
let lastActive = null

const icon = computed(() => {
  const d = state.dialog
  if (d.kind === 'prompt') return PencilLine
  if (d.danger) return Trash2
  return AlertTriangle
})

function ok() {
  if (!state.dialog.open) return
  closeDialog(true)
}
function cancel() {
  if (!state.dialog.open) return
  closeDialog(false)
}

function onWinKey(e) {
  if (!state.dialog.open) return
  if (e.isComposing) return
  if (e.key === 'Escape') {
    e.preventDefault(); e.stopImmediatePropagation(); cancel()
  } else if (e.key === 'Enter') {
    // 按钮上的 Enter 交给按钮自身触发，避免重复；输入框与背景上的 Enter 统一确认
    const tag = e.target && e.target.tagName ? e.target.tagName.toLowerCase() : ''
    if (tag === 'button') return
    e.preventDefault(); e.stopImmediatePropagation(); ok()
  } else if (e.key === 'Tab') {
    // 焦点只在弹窗内循环，避免 Tab 跑到被遮罩的页面上
    const list = [cancelBtn.value, confirmBtn.value].filter(Boolean)
    if (state.dialog.kind === 'prompt' && inputRef.value) list.unshift(inputRef.value)
    if (!list.length) return
    e.preventDefault(); e.stopImmediatePropagation()
    const idx = list.indexOf(document.activeElement)
    const next = e.shiftKey ? (idx <= 0 ? list.length - 1 : idx - 1) : (idx < 0 || idx >= list.length - 1 ? 0 : idx + 1)
    list[next].focus()
  }
}

watch(() => state.dialog.open, (v) => {
  if (v) {
    lastActive = document.activeElement
    nextTick(() => {
      if (!state.dialog.open) return
      if (state.dialog.kind === 'prompt' && inputRef.value) {
        inputRef.value.focus()
        try { inputRef.value.select() } catch (e) {}
      } else if (state.dialog.danger && cancelBtn.value) cancelBtn.value.focus()
      else if (confirmBtn.value) confirmBtn.value.focus()
    })
  } else {
    const el = lastActive
    lastActive = null
    if (el && typeof el.focus === 'function') { try { el.focus() } catch (e) {} }
  }
})

onMounted(() => window.addEventListener('keydown', onWinKey, true))
onBeforeUnmount(() => window.removeEventListener('keydown', onWinKey, true))
</script>

<style scoped>
.ad-mask { position: fixed; inset: 0; z-index: 780; display: flex; align-items: center; justify-content: center; padding: 22px; background: rgba(6, 8, 16, .64); backdrop-filter: blur(8px); }
.ad-panel { width: min(470px, 100%); display: grid; grid-template-columns: 42px 1fr; grid-template-areas: "ico main" "actions actions"; gap: 12px 13px; padding: 20px 20px 16px; border-radius: 18px; background: var(--card); border: 1px solid var(--line-strong); box-shadow: var(--shadow-lg); color: var(--text); }
.ad-panel.danger { border-color: color-mix(in srgb, var(--danger) 38%, var(--line-strong)); }
.ad-ico { grid-area: ico; width: 42px; height: 42px; border-radius: 13px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); flex-shrink: 0; }
.ad-ico.danger { background: var(--pink-soft); color: var(--danger); }
.ad-main { grid-area: main; min-width: 0; padding-top: 1px; }
.ad-main h3 { margin: 0 0 6px; font-size: 15.5px; font-weight: 800; line-height: 1.4; letter-spacing: -.01em; }
.ad-msg { margin: 0; font-size: 12.5px; line-height: 1.72; color: var(--text-2, var(--muted)); word-break: break-word; }
.ad-detail { margin: 8px 0 0; padding: 8px 10px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); font-size: 11.5px; line-height: 1.65; color: var(--muted); word-break: break-word; }
.ad-panel.danger .ad-detail { background: color-mix(in srgb, var(--danger) 7%, var(--field)); border-color: color-mix(in srgb, var(--danger) 20%, var(--line)); }
.ad-label { display: block; margin: 12px 0 6px; font-size: 11.5px; font-weight: 650; color: var(--muted); }
.ad-input { width: 100%; height: 38px; font-size: 13px; }
.ad-actions { grid-area: actions; display: flex; justify-content: flex-end; gap: 8px; margin-top: 4px; }
.ad-btn { height: 34px; min-width: 78px; padding: 0 15px; border-radius: 10px; font-size: 12.5px; font-weight: 700; color: var(--text-2, var(--text)); background: var(--field); border: 1px solid var(--line); transition: all 150ms var(--ease); }
.ad-btn:hover { background: var(--card-hover); border-color: var(--line-strong); color: var(--text); }
.ad-btn:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }
.ad-primary { background: linear-gradient(135deg, var(--accent), color-mix(in srgb, var(--accent) 78%, #6b5cff)); border-color: transparent; color: var(--accent-ink, #14141f); box-shadow: 0 6px 18px color-mix(in srgb, var(--accent) 26%, transparent); }
.ad-primary:hover { background: linear-gradient(135deg, var(--accent), color-mix(in srgb, var(--accent) 78%, #6b5cff)); border-color: transparent; color: var(--accent-ink, #14141f); filter: brightness(1.05); }
.ad-danger { background: var(--danger); border-color: transparent; color: #1d1015; box-shadow: 0 6px 18px color-mix(in srgb, var(--danger) 24%, transparent); }
.ad-danger:hover { background: var(--danger); border-color: transparent; color: #1d1015; filter: brightness(1.06); }
.dialog-enter-active, .dialog-leave-active { transition: opacity 170ms var(--ease); }
.dialog-enter-active .ad-panel, .dialog-leave-active .ad-panel { transition: transform 190ms var(--ease), opacity 170ms var(--ease); }
.dialog-enter-from, .dialog-leave-to { opacity: 0; }
.dialog-enter-from .ad-panel, .dialog-leave-to .ad-panel { opacity: 0; transform: translateY(10px) scale(.97); }
@media (max-width: 520px) { .ad-mask { padding: 14px; } .ad-panel { grid-template-columns: 36px 1fr; padding: 16px; } .ad-ico { width: 36px; height: 36px; border-radius: 11px; } .ad-actions { flex-wrap: wrap; } }
</style>