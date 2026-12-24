<template>
  <Teleport to="body">
    <Transition name="modal">
      <div v-if="history" class="modal-mask" @mousedown.self="close">
        <div ref="panelRef" class="modal hist-modal" role="dialog" aria-modal="true" aria-label="历史版本" @keydown.esc="close">
          <div class="modal-head">
            <div>
              <h3><History :size="17" /> 历史版本</h3>
              <div class="sub">每次编辑停顿后自动生成快照，2 分钟内合并保存，最多保留约 40 个版本</div>
            </div>
            <button class="icon-btn" @click="close"><X :size="17" /></button>
          </div>
          <div class="hist-body">
            <div class="hist-list">
              <div class="hist-list-head"><span>版本记录</span><span>{{ versions.length }} 个</span></div>
              <div v-if="!versions.length" class="hist-empty"><History :size="20" /><span>还没有历史版本，继续编辑后会自动生成</span></div>
              <button v-for="(v, i) in versions" :key="v.id || i" class="hist-item" :class="{ active: selected && selected.id === v.id }" @click="pick(v)">
                <span class="hi-dot"></span>
                <span class="hi-main">
                  <span class="hi-time">{{ fmt(v.savedAt || v.createdAt) }}</span>
                  <span class="hi-sub">{{ v.wordCount ?? (v.preview || '').length }} 字{{ i === 0 ? ' · 最近保存' : '' }}</span>
                </span>
              </button>
            </div>
            <div class="hist-preview-wrap">
              <div class="hist-preview-head">
                <span v-if="selected">{{ fmt(selected.savedAt || selected.createdAt) }} · {{ selected.wordCount ?? 0 }} 字</span>
                <span v-else>选择左侧版本查看内容</span>
                <button v-if="selected" class="btn sm primary" @click="restore"><RotateCcw :size="13" />恢复此版本</button>
              </div>
              <div class="hist-preview">
                <div v-if="loadingDoc" class="hist-loading"><LoaderCircle :size="16" class="spin" /> 正在读取版本内容…</div>
                <div v-else-if="previewText" class="hist-preview-text" data-testid="history-preview"><MathText :text="previewText" /></div>
                <div v-else class="hist-empty small">这个版本没有可预览的正文</div>
              </div>
            </div>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import { History, X, RotateCcw, LoaderCircle } from 'lucide-vue-next'
import { state, restoreHistoryVersion, toast, confirmDialog } from '../store.js'
import { docToMarkdown } from '../lib/doc.js'
import { call } from '../lib/bridge.js'
import MathText from './MathText.vue'

const panelRef = ref(null)
let lastActive = null
const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'
function focusableIn(el) { return [...(el ? el.querySelectorAll(FOCUSABLE) : [])].filter(x => x.offsetParent !== null) }

const history = computed(() => state.modals.history)
const versions = computed(() => (history.value && Array.isArray(history.value.versions)) ? history.value.versions : [])
const selected = ref(null)
const previewText = ref('')
const loadingDoc = ref(false)
let pickSeq = 0

watch(history, (h) => {
  pickSeq++
  selected.value = null; previewText.value = ''; loadingDoc.value = false
  if (h && versions.value.length) pick(versions.value[0])
}, { immediate: true })

watch(history, (h) => {
  if (h) {
    lastActive = document.activeElement
    nextTick(() => { const list = focusableIn(panelRef.value); if (list.length) list[0].focus() })
  } else {
    const el = lastActive; lastActive = null
    if (el && typeof el.focus === 'function') { try { el.focus() } catch (e) {} }
  }
})

async function pick(v) {
  const seq = ++pickSeq
  selected.value = v
  previewText.value = v.preview || ''
  if (!v.id) { loadingDoc.value = false; return }
  loadingDoc.value = true
  try {
    const res = await call('getHistoryVersion', { versionId: v.id })
    if (seq !== pickSeq) return
    if (res && res.doc) previewText.value = docToMarkdown(res.doc).slice(0, 16000)
    else if (res && res.error) previewText.value = ''
  } catch (e) {
    if (seq === pickSeq) previewText.value = v.preview || ''
  } finally {
    if (seq === pickSeq) loadingDoc.value = false
  }
}
async function restore() {
  if (!selected.value) return
  const ok = await confirmDialog({ title: '恢复历史版本？', message: '恢复后当前内容会被该版本替换（并保存为最新版本）。', detail: '当前内容不会丢失，可在历史版本中再次找回。', confirmText: '恢复此版本' })
  if (!ok) return
  await restoreHistoryVersion(selected.value.id)
}
function close() { state.modals.history = false }
// 窗口级 Esc 监听：面板本身不可聚焦，仅靠面板 @keydown.esc 在焦点落在外部按钮时收不到事件
function onKey(e) {
  if (!history.value) return
  if (e.isComposing) return
  if (e.key === 'Escape') { e.preventDefault(); e.stopImmediatePropagation(); close() }
  else if (e.key === 'Tab') {
    const list = focusableIn(panelRef.value)
    if (!list.length) { e.preventDefault(); return }
    e.preventDefault()
    const idx = list.indexOf(document.activeElement)
    const next = e.shiftKey ? (idx <= 0 ? list.length - 1 : idx - 1) : (idx < 0 || idx === list.length - 1 ? 0 : idx + 1)
    list[next].focus()
  }
}
onMounted(() => window.addEventListener('keydown', onKey, true))
onBeforeUnmount(() => window.removeEventListener('keydown', onKey, true))
function fmt(s) {
  if (!s) return ''
  const d = new Date(String(s).replace(' ', 'T')); if (isNaN(d.getTime())) return String(s)
  const pad = n => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}`
}
</script>

<style scoped>
.hist-modal { width: min(880px, 94vw); }
.hist-modal h3 { display: flex; align-items: center; gap: 7px; }
.hist-modal h3 :deep(svg) { color: var(--accent); }
.hist-body { display: grid; grid-template-columns: 270px 1fr; height: 440px; overflow: hidden; }
.hist-list { border-right: 1px solid var(--line); overflow-y: auto; padding: 8px; }
.hist-list-head { display: flex; justify-content: space-between; padding: 5px 8px 8px; font-size: 11px; color: var(--faint); font-weight: 600; }
.hist-item { display: flex; align-items: center; gap: 9px; width: 100%; padding: 8px 9px; border-radius: 9px; text-align: left; transition: background var(--t-fast); }
.hist-item:hover { background: var(--accent-softer); }
.hist-item.active { background: var(--accent-soft); }
.hi-dot { width: 7px; height: 7px; border-radius: 50%; background: var(--line-strong); flex-shrink: 0; }
.hist-item.active .hi-dot { background: var(--accent); box-shadow: 0 0 0 3px var(--accent-softer); }
.hi-main { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
.hi-time { font-size: 12px; color: var(--text-2); font-variant-numeric: tabular-nums; }
.hist-item.active .hi-time { color: var(--text); font-weight: 600; }
.hi-sub { font-size: 10.5px; color: var(--faint); }
.hist-preview-wrap { display: flex; flex-direction: column; min-width: 0; overflow: hidden; }
.hist-preview-head { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 11px 14px; border-bottom: 1px solid var(--line); font-size: 11.5px; color: var(--muted); flex-shrink: 0; }
.hist-preview { flex: 1; overflow-y: auto; padding: 14px 18px; }
.hist-preview pre { margin: 0; white-space: pre-wrap; word-break: break-word; font-family: 'Microsoft YaHei UI', 'PingFang SC', sans-serif; font-size: 13px; line-height: 1.8; color: var(--text-2); }
.hist-empty { display: flex; flex-direction: column; align-items: center; gap: 8px; padding: 50px 16px; font-size: 12px; color: var(--faint); text-align: center; }
.hist-empty.small { padding: 40px 10px; }
.hist-loading { display: flex; align-items: center; gap: 6px; color: var(--faint); font-size: 12px; justify-content: center; padding: 40px 0; }
.spin { animation: spin .9s linear infinite; }
.hist-preview .hist-preview-text { white-space: pre-wrap; word-break: break-word; font-size: 13px; line-height: 1.8; color: var(--text-2); }
.hist-preview-text :deep(.mt-inline .katex) { font-size: 1.04em; }
</style>