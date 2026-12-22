<template>
  <Teleport to="body">
    <div class="toast-host" role="status" aria-live="polite" aria-atomic="false">
      <TransitionGroup name="toast">
        <div v-for="t in state.toasts" :key="t.id" class="toast" :class="'tone-' + t.tone" @mouseenter="pauseToast(t.id)" @mouseleave="resumeToast(t.id)" @focusin="pauseToast(t.id)" @focusout="resumeToast(t.id)">
          <span class="toast-ico">
            <CheckCircle2 v-if="t.tone === 'success'" :size="16" />
            <AlertTriangle v-else-if="t.tone === 'error'" :size="16" />
            <Info v-else :size="16" />
          </span>
          <span class="toast-msg">{{ t.message }}</span>
          <button v-if="t.actionLabel" class="toast-action" :aria-label="t.actionLabel" @click="runAction(t)">{{ t.actionLabel }}</button>
          <button class="toast-x" aria-label="关闭提示" @click="dismissToast(t.id)"><X :size="13" /></button>
        </div>
      </TransitionGroup>
    </div>
  </Teleport>
</template>

<script setup>
import { CheckCircle2, AlertTriangle, Info, X } from 'lucide-vue-next'
import { state, dismissToast, pauseToast, resumeToast } from '../store.js'

async function runAction(t) {
  dismissToast(t.id)
  if (typeof t.action === 'function') {
    try { await t.action() } catch (e) { console.error('toast action failed', e) }
  }
}
</script>

<style scoped>
.toast-host { position: fixed; left: 50%; bottom: 46px; transform: translateX(-50%); z-index: 500; display: flex; flex-direction: column; align-items: center; gap: 8px; pointer-events: none; }
.toast { pointer-events: auto; display: flex; align-items: center; gap: 8px; max-width: min(560px, 86vw); padding: 8px 9px 8px 12px; border-radius: 12px; background: color-mix(in srgb, var(--card) 92%, transparent); border: 1px solid var(--line-strong); box-shadow: var(--shadow-lg); backdrop-filter: blur(18px); font-size: 12.5px; color: var(--text); }
.toast-ico { display: inline-flex; color: var(--accent); flex-shrink: 0; }
.tone-success .toast-ico { color: var(--mint); }
.tone-error .toast-ico { color: var(--danger); }
.toast-msg { line-height: 1.45; }
.toast-action { flex-shrink: 0; height: 24px; padding: 0 8px; border-radius: 7px; background: var(--accent-soft); color: var(--accent); font-size: 11.5px; font-weight: 700; }
.toast-action:hover { background: var(--accent); color: var(--accent-ink); }
.toast-x { width: 22px; height: 22px; display: inline-flex; align-items: center; justify-content: center; border-radius: 6px; color: var(--faint); flex-shrink: 0; }
.toast-x:hover { background: var(--field); color: var(--text); }
.toast-enter-active, .toast-leave-active { transition: all 180ms var(--ease); }
.toast-enter-from, .toast-leave-to { opacity: 0; transform: translateY(10px) scale(.96); }
</style>