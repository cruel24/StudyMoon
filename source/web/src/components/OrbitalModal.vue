<template>
  <Teleport to="body">
    <Transition name="modal">
      <div v-if="modal" class="modal-mask" @mousedown.self="closeOrbitalModal">
        <div ref="panelRef" class="modal orbital-modal" role="dialog" aria-modal="true" aria-label="轨道排布图" @keydown.esc="closeOrbitalModal" @keydown.ctrl.enter.prevent="save">
          <div class="modal-head">
            <div>
              <h3><Atom :size="17" /> 轨道排布图</h3>
              <div class="sub">选择亚层与电子数，自动按洪特规则排布并标注自旋方向</div>
            </div>
            <button class="icon-btn" @click="closeOrbitalModal"><X :size="17" /></button>
          </div>
          <div class="om-body">
            <div class="om-row">
              <span class="om-label">主量子数 n</span>
              <div class="om-picks">
                <button v-for="x in [1,2,3,4,5,6,7]" :key="x" :class="{ active: n === x }" @click="setN(x)">{{ x }}</button>
              </div>
            </div>
            <div class="om-row">
              <span class="om-label">亚层</span>
              <div class="om-picks">
                <button v-for="x in ['s','p','d','f']" :key="x" :class="{ active: l === x }" @click="setL(x)">{{ x }}</button>
              </div>
            </div>
            <div class="om-row">
              <span class="om-label">电子数 <b>{{ electrons }}</b><i>/ {{ maxE }}</i></span>
              <div class="om-slider">
                <button class="step" :disabled="electrons <= 0" @click="electrons = Math.max(0, electrons - 1)"><Minus :size="14" /></button>
                <input type="range" min="0" :max="maxE" step="1" :value="electrons" @input="electrons = Number($event.target.value)" />
                <button class="step" :disabled="electrons >= maxE" @click="electrons = Math.min(maxE, electrons + 1)"><Plus :size="14" /></button>
              </div>
            </div>
            <div class="om-quick">
              <button @click="electrons = 0">全空</button>
              <button @click="electrons = boxCount">{{ boxCount }} 个单电子（洪特最大自旋）</button>
              <button @click="electrons = maxE">全充满</button>
              <button @click="electrons = boxCount * 2 - 1">缺一个全满</button>
            </div>
            <div class="om-preview">
              <div class="om-preview-head">
                <span class="om-title">{{ subshell }}<sup>{{ supText }}</sup></span>
                <span class="om-desc">{{ desc }}</span>
              </div>
              <div class="om-boxes">
                <div v-for="(box, i) in boxes" :key="i" class="om-box" :class="{ full: box.length === 2 }">
                  <span v-for="(a, j) in box" :key="j" class="om-arrow" :class="a">{{ a === 'up' ? '↑' : '↓' }}</span>
                  <span v-if="!box.length" class="om-empty">·</span>
                </div>
              </div>
              <div class="om-preview-legend">
                <span><i class="up"></i>自旋向上</span><span><i class="down"></i>自旋向下</span>
                <span class="om-formula">最多容纳 2 × {{ boxCount }} = {{ maxE }} 个电子</span>
              </div>
            </div>
          </div>
          <div class="modal-foot">
            <span class="foot-note">插入后可在卡片中点击 + / − 直接调整电子数</span>
            <button class="btn" @click="closeOrbitalModal">取消</button>
            <button class="btn primary" @click="save"><Check :size="14" /> 插入轨道图</button>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { computed, ref, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import { Atom, X, Minus, Plus, Check } from 'lucide-vue-next'
import { state, closeOrbitalModal } from '../store.js'

const panelRef = ref(null)
let lastActive = null
const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'
function focusableIn(el) { return [...(el ? el.querySelectorAll(FOCUSABLE) : [])].filter(x => x.offsetParent !== null) }

const COUNTS = { s: 1, p: 3, d: 5, f: 7 }
const SUP = { 0: '⁰', 1: '¹', 2: '²', 3: '³', 4: '⁴', 5: '⁵', 6: '⁶', 7: '⁷', 8: '⁸', 9: '⁹', 10: '¹⁰', 11: '¹¹', 12: '¹²', 13: '¹³', 14: '¹⁴' }
const modal = computed(() => state.modals.orbital)
const n = ref(3)
const l = ref('d')
const electrons = ref(8)

watch(modal, (m) => {
  if (!m) return
  const match = /^(\d)([spdf])$/.exec(String(m.subshell || '3d'))
  n.value = match ? Number(match[1]) : 3
  l.value = match ? match[2] : 'd'
  const max = (COUNTS[l.value] || 3) * 2
  electrons.value = Math.max(0, Math.min(max, Number(m.electrons) || 0))
})
watch(modal, (m) => {
  if (m) { lastActive = document.activeElement }
  else { const el = lastActive; lastActive = null; if (el && typeof el.focus === 'function') { try { el.focus() } catch (e) {} } }
})
watch(l, () => { if (electrons.value > maxE.value) electrons.value = maxE.value })
// 窗口级 Esc 监听：面板本身不可聚焦，仅靠面板 @keydown.esc 在焦点落在外部按钮时收不到事件
function onKey(e) {
  if (!modal.value) return
  if (e.isComposing) return
  if (e.key === 'Escape') { e.preventDefault(); e.stopImmediatePropagation(); closeOrbitalModal() }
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
const subshell = computed(() => n.value + l.value)
const boxCount = computed(() => COUNTS[l.value] || 3)
const maxE = computed(() => boxCount.value * 2)
const supText = computed(() => SUP[electrons.value] || String(electrons.value))
const boxes = computed(() => {
  const out = Array.from({ length: boxCount.value }, () => [])
  let left = electrons.value
  for (let i = 0; i < boxCount.value && left > 0; i++) { out[i].push('up'); left-- }
  for (let i = 0; i < boxCount.value && left > 0; i++) { out[i].push('down'); left-- }
  return out
})
const desc = computed(() => {
  if (electrons.value === 0) return '全空'
  const pairs = boxes.value.filter(b => b.length === 2).length
  const singles = boxes.value.filter(b => b.length === 1).length
  if (singles === 0) return `全充满 · ${pairs} 对成对电子`
  if (electrons.value === boxCount.value) return `半充满 · ${singles} 个未成对电子`
  return `${singles} 个未成对电子 · ${pairs} 对成对电子`
})
function setN(x) { n.value = x }
function setL(x) { l.value = x }
function save() {
  const cb = modal.value && modal.value.onSave
  const val = { subshell: subshell.value, electrons: electrons.value }
  closeOrbitalModal(); if (cb) cb(val)
}
</script>

<style scoped>
.orbital-modal { width: min(620px, 94vw); }
.orbital-modal h3 { display: flex; align-items: center; gap: 7px; }
.orbital-modal h3 :deep(svg) { color: var(--accent); }
.om-body { padding: 16px 22px 6px; }
.om-row { display: flex; align-items: center; gap: 12px; margin-bottom: 11px; }
.om-label { width: 108px; flex-shrink: 0; font-size: 12.5px; color: var(--muted); }
.om-label b { color: var(--accent); font-size: 14px; margin-left: 3px; }
.om-label i { font-style: normal; color: var(--faint); font-size: 11px; margin-left: 3px; }
.om-picks { display: flex; gap: 4px; flex-wrap: wrap; }
.om-picks button { width: 36px; height: 30px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); font-size: 13px; font-weight: 600; color: var(--text-2); transition: all var(--t-fast); font-family: 'Cambria Math', 'Times New Roman', serif; }
.om-picks button:hover { border-color: var(--line-strong); color: var(--accent); }
.om-picks button.active { background: var(--accent); color: var(--accent-ink); border-color: transparent; box-shadow: 0 4px 12px rgba(146, 124, 255, .25); }
.om-slider { flex: 1; display: flex; align-items: center; gap: 8px; }
.om-slider input[type="range"] { flex: 1; accent-color: var(--accent); height: 4px; }
.step { width: 28px; height: 28px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); display: inline-flex; align-items: center; justify-content: center; color: var(--text-2); flex-shrink: 0; }
.step:hover:not(:disabled) { color: var(--accent); border-color: var(--line-strong); background: var(--accent-soft); }
.step:disabled { opacity: .35; }
.om-quick { display: flex; flex-wrap: wrap; gap: 5px; margin: 0 0 13px 120px; }
.om-quick button { height: 25px; padding: 0 8px; border-radius: 7px; background: var(--accent-softer); border: 1px solid var(--line); font-size: 11px; color: var(--muted); }
.om-quick button:hover { color: var(--accent); border-color: var(--line-strong); }
.om-preview { padding: 14px 16px 11px; border-radius: 14px; background: var(--field); border: 1px solid var(--line); }
.om-preview-head { display: flex; align-items: baseline; gap: 10px; margin-bottom: 13px; }
.om-title { font-family: 'Cambria Math', 'Times New Roman', serif; font-size: 25px; font-weight: 700; color: var(--text); }
.om-title sup { font-size: 13px; color: var(--accent); margin-left: 2px; }
.om-desc { font-size: 13px; color: var(--mint); }
.om-boxes { display: flex; gap: 10px; flex-wrap: wrap; justify-content: center; padding: 6px 0 10px; }
.om-box { width: 58px; height: 48px; border-radius: 10px; background: linear-gradient(180deg, var(--card), var(--card-2)); border: 1px solid var(--line-strong); display: flex; align-items: center; justify-content: center; gap: 2px; }
.om-box.full { border-color: color-mix(in srgb, var(--accent) 55%, var(--line-strong)); }
.om-arrow { font-size: 27px; font-weight: 700; line-height: 1; font-family: 'Cambria Math', 'Times New Roman', serif; }
.om-arrow.up { color: var(--accent); }
.om-arrow.down { color: var(--mint); }
.om-empty { font-size: 22px; color: var(--faint); opacity: .45; }
.om-preview-legend { display: flex; align-items: center; gap: 14px; justify-content: center; font-size: 11px; color: var(--faint); flex-wrap: wrap; }
.om-preview-legend span { display: inline-flex; align-items: center; gap: 4px; }
.om-preview-legend i { display: inline-block; width: 2px; height: 11px; background: var(--accent); border-radius: 2px; }
.om-preview-legend i.down { background: var(--mint); }
.om-formula { margin-left: 6px; color: var(--muted); }
.foot-note { margin-right: auto; font-size: 11px; color: var(--faint); }
</style>