<template>
  <Teleport to="body">
    <Transition name="modal">
      <div v-if="modal" class="modal-mask" @mousedown.self="closeFormulaModal">
        <div ref="panelRef" class="modal formula-modal" role="dialog" aria-modal="true" aria-label="公式编辑" @keydown.esc="closeFormulaModal" @keydown.ctrl.enter.prevent="save">
          <div class="modal-head">
            <div>
              <h3><Sigma :size="17" /> {{ modal.title }}</h3>
              <div class="sub">支持 LaTeX 数学公式与 mhchem 化学式（\ce{...}、\pu{...}），输入时实时预览</div>
            </div>
            <button class="icon-btn" @click="closeFormulaModal"><X :size="17" /></button>
          </div>

          <div class="fm-body">
            <div class="fm-left">
              <div class="fm-mode-row">
                <div class="fm-mode">
                  <button :class="{ active: !modal.display }" @click="setDisplay(false)"><TextCursorInput :size="13" /> 行内公式</button>
                  <button :class="{ active: modal.display }" @click="setDisplay(true)"><SquareFunction :size="13" /> 独立公式块</button>
                </div>
                <span class="fm-hint">Ctrl + Enter 插入</span>
              </div>
              <textarea ref="inputEl" v-model="draft" class="fm-input" rows="4" spellcheck="false" placeholder="例如：\ce{[Ni(CN)4]^{2-}}  或  E = E^{\ominus} - \frac{RT}{nF}\ln Q" @input="syncPreview"></textarea>

              <div class="fm-symbols">
                <button v-for="s in SYMBOLS" :key="s.t" :title="s.name" @mousedown.prevent @click="insert(s.t)">{{ s.label }}</button>
              </div>

              <div class="fm-tpl-title"><Sparkles :size="12" /> 化学与结构常用模板</div>
              <div class="fm-tpls">
                <button v-for="t in FORMULA_TEMPLATES" :key="t.label" class="fm-tpl" :class="{ active: draft === t.tex }" @click="pick(t)">
                  <span class="tpl-label">{{ t.label }}</span>
                  <span class="tpl-hint">{{ t.hint }}</span>
                </button>
              </div>
            </div>

            <div class="fm-right">
              <div class="fm-preview-label"><Eye :size="13" /> 实时预览</div>
              <div class="fm-preview" v-html="previewHtml"></div>
              <div v-if="!draft.trim()" class="fm-preview-empty">在左侧输入公式，或点击一个模板开始</div>
              <div class="fm-tip">
                <b>常见写法</b>
                <span><code>\ce{H2SO4}</code> 化学式</span>
                <span><code>\ce{SO4^2-}</code> 离子</span>
                <span><code>\ce{->}</code> 反应箭头</span>
                <span><code>\ce{&lt;=&gt;}</code> 可逆反应</span>
              </div>
            </div>
          </div>

          <div class="modal-foot">
            <span class="foot-note">插入后仍可随时点击公式再次编辑</span>
            <button class="btn" @click="closeFormulaModal">取消</button>
            <button class="btn primary" :disabled="!draft.trim()" @click="save"><Check :size="14" /> 插入{{ modal.display ? '公式块' : '公式' }}</button>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import { Sigma, X, TextCursorInput, SquareFunction, Sparkles, Eye, Check } from 'lucide-vue-next'
import { state, closeFormulaModal } from '../store.js'
import { renderTex, FORMULA_TEMPLATES } from '../lib/tex.js'

const panelRef = ref(null)
let lastActive = null
const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'
function focusableIn(el) { return [...(el ? el.querySelectorAll(FOCUSABLE) : [])].filter(x => x.offsetParent !== null) }

const modal = computed(() => state.modals.formula)
const draft = ref('')
const inputEl = ref(null)
const previewHtml = ref('')

const SYMBOLS = [
  { label: 'xⁿ', t: '^{}', name: '上标' }, { label: 'xₙ', t: '_{}', name: '下标' },
  { label: 'a/b', t: '\\frac{}{}', name: '分式' }, { label: '√', t: '\\sqrt{}', name: '根号' },
  { label: '⇌', t: '\\rightleftharpoons ', name: '可逆箭头' }, { label: '→', t: '\\rightarrow ', name: '箭头' },
  { label: 'Δ', t: '\\Delta ', name: 'Δ' }, { label: '°', t: '^{\\circ}', name: '度' },
  { label: '·', t: '\\cdot ', name: '点乘' }, { label: '∂', t: '\\partial ', name: '偏导' },
  { label: '∫', t: '\\int ', name: '积分' }, { label: '∑', t: '\\sum ', name: '求和' },
  { label: 'α', t: '\\alpha ', name: 'alpha' }, { label: 'β', t: '\\beta ', name: 'beta' },
  { label: 'γ', t: '\\gamma ', name: 'gamma' }, { label: 'θ', t: '\\theta ', name: 'theta' },
  { label: 'λ', t: '\\lambda ', name: 'lambda' }, { label: 'π', t: '\\pi ', name: 'pi' },
  { label: 'σ', t: '\\sigma ', name: 'sigma' }, { label: '\\ce', t: '\\ce{}', name: 'mhchem 化学式' }
]

watch(modal, async (m) => {
  draft.value = m ? (m.latex || '') : ''
  syncPreview()
  if (m) { await nextTick(); if (inputEl.value) { inputEl.value.focus(); inputEl.value.setSelectionRange(draft.value.length, draft.value.length) } }
})
watch(modal, (m) => {
  if (m) { lastActive = document.activeElement }
  else { const el = lastActive; lastActive = null; if (el && typeof el.focus === 'function') { try { el.focus() } catch (e) {} } }
})
// 窗口级 Esc 监听：面板本身不可聚焦，仅靠面板 @keydown.esc 在焦点落在外部按钮时收不到事件
function onKey(e) {
  if (!modal.value) return
  if (e.isComposing) return
  if (e.key === 'Escape') { e.preventDefault(); e.stopImmediatePropagation(); closeFormulaModal() }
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
function syncPreview() { previewHtml.value = renderTex(draft.value || '', true) }
function insert(text) {
  const el = inputEl.value
  if (!el) { draft.value += text; syncPreview(); return }
  const s = el.selectionStart ?? draft.value.length, e = el.selectionEnd ?? s
  let ins = text
  let caret = s + text.length
  if (text.includes('{}')) { const idx = text.indexOf('{}'); caret = s + idx + 1 }
  draft.value = draft.value.slice(0, s) + ins + draft.value.slice(e)
  nextTick(() => { el.focus(); el.setSelectionRange(caret, caret); syncPreview() })
}
function pick(t) { draft.value = t.tex; syncPreview(); if (inputEl.value) inputEl.value.focus() }
function setDisplay(v) { if (state.modals.formula) state.modals.formula.display = v }
function save() {
  const m = state.modals.formula; if (!m) return
  const val = draft.value.trim(); if (!val) return
  const cb = m.onSave; closeFormulaModal(); if (cb) cb(val)
}
</script>

<style scoped>
.formula-modal { width: min(860px, 94vw); }
.formula-modal h3 { display: flex; align-items: center; gap: 7px; }
.formula-modal h3 :deep(svg) { color: var(--accent); }
.fm-body { display: grid; grid-template-columns: 1.08fr .92fr; gap: 16px; padding: 16px 20px 6px; }
.fm-left { min-width: 0; }
.fm-mode-row { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 9px; }
.fm-mode { display: inline-flex; padding: 3px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); gap: 2px; }
.fm-mode button { display: inline-flex; align-items: center; gap: 5px; height: 26px; padding: 0 10px; border-radius: 7px; font-size: 12px; color: var(--muted); }
.fm-mode button.active { background: var(--card); color: var(--accent); font-weight: 600; box-shadow: 0 2px 8px rgba(0, 0, 0, .16); }
.fm-hint { font-size: 10.5px; color: var(--faint); }
.fm-input { width: 100%; min-height: 108px; resize: vertical; background: var(--field); border: 1px solid var(--line-strong); border-radius: 12px; padding: 12px 13px; font-family: 'Cascadia Code', 'JetBrains Mono', Consolas, monospace; font-size: 13px; line-height: 1.7; color: var(--text); outline: none; transition: border-color var(--t-fast), box-shadow var(--t-fast); }
.fm-input:focus { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }
.fm-symbols { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 9px; }
.fm-symbols button { min-width: 30px; height: 26px; padding: 0 6px; border-radius: 7px; background: var(--field); border: 1px solid var(--line); font-size: 12px; color: var(--text-2); font-family: 'Cambria Math', Consolas, serif; transition: all var(--t-fast); }
.fm-symbols button:hover { border-color: var(--line-strong); color: var(--accent); background: var(--accent-soft); }
.fm-tpl-title { display: flex; align-items: center; gap: 5px; margin: 12px 0 6px; font-size: 11px; font-weight: 700; letter-spacing: .04em; color: var(--faint); }
.fm-tpl-title :deep(svg) { color: var(--accent); }
.fm-tpls { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 5px; max-height: 150px; overflow-y: auto; padding-right: 2px; }
.fm-tpl { display: flex; align-items: center; justify-content: space-between; gap: 6px; height: 30px; padding: 0 9px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); text-align: left; transition: all var(--t-fast); }
.fm-tpl:hover { border-color: var(--line-strong); background: var(--card); }
.fm-tpl.active { border-color: var(--accent); background: var(--accent-soft); }
.tpl-label { font-size: 12px; color: var(--text-2); font-weight: 600; white-space: nowrap; }
.tpl-hint { font-size: 10px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.fm-right { display: flex; flex-direction: column; min-width: 0; background: var(--field); border: 1px solid var(--line); border-radius: 14px; padding: 12px 14px; position: relative; }
.fm-preview-label { display: flex; align-items: center; gap: 5px; font-size: 11px; font-weight: 700; color: var(--faint); letter-spacing: .04em; margin-bottom: 6px; }
.fm-preview { flex: 1; min-height: 130px; max-height: 220px; overflow: auto; display: flex; align-items: center; justify-content: center; font-size: 19px; color: var(--text); padding: 8px 4px; }
.fm-preview :deep(.katex-display) { margin: 0; }
.fm-preview-empty { position: absolute; left: 0; right: 0; top: 50%; text-align: center; font-size: 12px; color: var(--faint); pointer-events: none; }
.fm-tip { display: flex; flex-wrap: wrap; gap: 4px 10px; padding-top: 9px; margin-top: 6px; border-top: 1px solid var(--line); font-size: 10.5px; color: var(--faint); }
.fm-tip b { color: var(--muted); }
.fm-tip code { font-family: 'Cascadia Code', Consolas, monospace; color: var(--accent); background: var(--accent-softer); padding: 1px 4px; border-radius: 4px; }
.foot-note { margin-right: auto; font-size: 11px; color: var(--faint); }
@media (max-width: 760px) {
  .fm-body { grid-template-columns: 1fr; }
  .fm-preview { min-height: 80px; }
}
</style>