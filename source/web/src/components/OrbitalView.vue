<template>
  <NodeViewWrapper class="orbital-block" contenteditable="false" data-orbital-block>
    <span class="math-grip" data-drag-handle title="拖动轨道图"><GripVertical :size="14" /></span>
    <div class="orb-head">
      <span class="orb-title"><Atom :size="14" /> 轨道排布</span>
      <span class="orb-name">{{ n }}{{ l }}<sup>{{ electronText }}</sup></span>
      <span class="orb-note">按洪特规则自动排布 · 双击可切换亚层</span>
      <div class="orb-step">
        <button title="减少一个电子" @mousedown.prevent.stop @click.stop="step(-1)">−</button>
        <button title="增加一个电子" @mousedown.prevent.stop @click.stop="step(1)">+</button>
      </div>
    </div>
    <div class="orb-row" @dblclick="openPicker">
      <div v-for="(box, i) in boxes" :key="i" class="orb-box" :class="{ full: box.length === 2 }">
        <span v-for="(ar, j) in box" :key="j" class="arrow" :class="ar === 'up' ? 'up' : 'down'">{{ ar === 'up' ? '↑' : '↓' }}</span>
        <span v-if="!box.length" class="empty-mark">·</span>
      </div>
      <div class="orb-legend">
        <span><i class="lg up"></i>自旋向上</span>
        <span><i class="lg down"></i>自旋向下</span>
      </div>
    </div>
  </NodeViewWrapper>
</template>

<script setup>
import { computed } from 'vue'
import { NodeViewWrapper } from '@tiptap/vue-3'
import { GripVertical, Atom } from 'lucide-vue-next'
import { openOrbitalModal, state } from '../store.js'

const props = defineProps(['node', 'editor', 'getPos', 'updateAttributes', 'deleteNode', 'selected'])
const SUP = { 0: '⁰', 1: '¹', 2: '²', 3: '³', 4: '⁴', 5: '⁵', 6: '⁶', 7: '⁷', 8: '⁸', 9: '⁹', 10: '¹⁰', 14: '¹⁴' }
const COUNTS = { s: 1, p: 3, d: 5, f: 7 }
const parsed = computed(() => {
  const raw = String(props.node.attrs.subshell || '3d').trim().toLowerCase()
  const m = /^(\d)([spdf])$/.exec(raw)
  return m ? { n: m[1], l: m[2] } : { n: '3', l: 'd' }
})
const n = computed(() => parsed.value.n)
const l = computed(() => parsed.value.l)
const count = computed(() => COUNTS[l.value] || 3)
const maxE = computed(() => count.value * 2)
const electrons = computed(() => Math.max(0, Math.min(maxE.value, Number(props.node.attrs.electrons) || 0)))
const electronText = computed(() => SUP[electrons.value] || String(electrons.value))
const boxes = computed(() => {
  const out = Array.from({ length: count.value }, () => [])
  let left = electrons.value
  for (let i = 0; i < count.value && left > 0; i++) { out[i].push('up'); left-- }
  for (let i = 0; i < count.value && left > 0; i++) { out[i].push('down'); left-- }
  return out
})
function step(d) {
  const next = electrons.value + d
  if (next < 0 || next > maxE.value) return
  props.updateAttributes({ electrons: next })
}
function openPicker() {
  openOrbitalModal((val) => { if (val && val.subshell) props.updateAttributes(val) })
  if (state.modals.orbital) { state.modals.orbital.subshell = n.value + l.value; state.modals.orbital.electrons = electrons.value }
}
</script>

<style scoped>
.orbital-block { position: relative; margin: 12px 0; padding: 14px 16px 14px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); }
.math-grip { position: absolute; left: 5px; top: 12px; color: var(--faint); cursor: grab; opacity: 0; transition: opacity var(--t-fast); display: inline-flex; padding: 2px; border-radius: 5px; }
.orbital-block:hover .math-grip { opacity: 1; }
.orb-head { display: flex; align-items: center; gap: 8px; margin-bottom: 11px; flex-wrap: wrap; }
.orb-title { display: inline-flex; align-items: center; gap: 5px; font-size: 11.5px; font-weight: 700; color: var(--muted); letter-spacing: .04em; }
.orb-title :deep(svg) { color: var(--accent); }
.orb-name { font-size: 15px; font-weight: 700; color: var(--text); font-family: 'Cambria Math', 'Times New Roman', serif; }
.orb-name sup { font-size: 10px; color: var(--accent); margin-left: 1px; }
.orb-note { font-size: 11px; color: var(--faint); }
.orb-step { margin-left: auto; display: inline-flex; gap: 4px; }
.orb-step button { width: 24px; height: 24px; border-radius: 7px; background: var(--card); border: 1px solid var(--line); color: var(--muted); font-size: 15px; line-height: 1; display: inline-flex; align-items: center; justify-content: center; transition: all var(--t-fast); }
.orb-step button:hover { color: var(--accent); border-color: var(--line-strong); background: var(--accent-soft); }
.orb-row { display: flex; align-items: center; gap: 9px; flex-wrap: wrap; padding-left: 8px; }
.orb-box { position: relative; width: 46px; height: 40px; border-radius: 8px; background: linear-gradient(180deg, var(--card), var(--card-2)); border: 1px solid var(--line-strong); display: flex; align-items: center; justify-content: center; gap: 1px; box-shadow: inset 0 1px 0 rgba(255, 255, 255, .04); transition: transform var(--t-fast), border-color var(--t-fast); }
.orb-box:hover { transform: translateY(-1px); border-color: var(--accent); }
.orb-box.full { border-color: color-mix(in srgb, var(--accent) 45%, var(--line-strong)); }
.arrow { font-size: 22px; font-weight: 700; line-height: 1; font-family: 'Cambria Math', 'Times New Roman', serif; }
.arrow.up { color: var(--accent); }
.arrow.down { color: var(--mint); }
.empty-mark { color: var(--faint); opacity: .4; font-size: 20px; line-height: 1; }
.orb-legend { margin-left: auto; display: flex; gap: 12px; font-size: 10.5px; color: var(--faint); }
.orb-legend span { display: inline-flex; align-items: center; gap: 4px; }
.lg { display: inline-block; width: 2px; height: 11px; border-radius: 2px; position: relative; }
.lg::after { content: ''; position: absolute; top: -2px; left: -3px; border: 3.5px solid transparent; }
.lg.up { background: var(--accent); }
.lg.up::after { border-bottom-color: var(--accent); }
.lg.down { background: var(--mint); }
.lg.down::after { top: auto; bottom: -2px; border-top-color: var(--mint); }
</style>