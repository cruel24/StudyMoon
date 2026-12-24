<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="state.onboarding.tour" class="ft-root" data-testid="feature-tour">
        <div class="ft-blocker" @pointerdown.prevent="noop"></div>
        <div v-if="rect" class="ft-spot" :style="spotStyle"></div>
        <div v-else class="ft-dim"></div>
        <div ref="cardRef" class="ft-card" :style="cardStyle" role="dialog" aria-modal="true" :aria-label="stepInfo.title">
          <div class="ft-top">
            <span class="ft-badge"><Sparkles :size="12" /> 界面导览 · {{ idx + 1 }} / {{ STEPS.length }}</span>
            <button class="ft-x" data-testid="tour-skip" title="跳过导览 (Esc)" @click="skip"><X :size="14" /></button>
          </div>
          <h3 data-testid="tour-title">{{ stepInfo.title }}</h3>
          <p data-testid="tour-desc">{{ stepInfo.desc }}</p>
          <div class="ft-dots">
            <button v-for="(s, i) in STEPS" :key="s.id" class="ft-dot" :class="{ on: i === idx, done: i < idx }" :title="s.title" @click="jump(i)"></button>
          </div>
          <div class="ft-actions">
            <button class="ft-btn ghost" data-testid="tour-skip-btn" @click="skip">跳过</button>
            <span class="ft-spacer"></span>
            <button class="ft-btn" data-testid="tour-prev" :disabled="idx === 0" @click="prev"><ArrowLeft :size="12" />上一步</button>
            <button class="ft-btn primary" data-testid="tour-next" @click="next">
              {{ idx === STEPS.length - 1 ? '完成' : '下一步' }}<ArrowRight v-if="idx !== STEPS.length - 1" :size="12" /><Check v-else :size="12" />
            </button>
          </div>
          <div class="ft-hint">← / → 切换 · Esc 跳过</div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import { Sparkles, X, ArrowLeft, ArrowRight, Check } from 'lucide-vue-next'
import { state, updateUi, finishFeatureTour } from '../store.js'

const cardRef = ref(null)
const rect = ref(null)
const cardPos = ref({ left: 24, top: 24 })
let measureTimer = 0
let bound = false

const STEPS = [
  {
    id: 'sidebar', selector: '[data-tour="sidebar"]', title: '左侧知识库',
    desc: '新建笔记、快速截图（Alt+Q）、我的收藏、今日复习、错题本、收集箱和全部笔记都在这里；全部笔记列表可以滚动到最后一条。底部可以切换主题或打开设置。',
    prepare: () => { if (state.ui.leftCollapsed) updateUi({ leftCollapsed: false }) }
  },
  {
    id: 'capture', selector: '[data-tour="topbar-capture"]', title: '一键截图收题',
    desc: '点击「截图」或按 Alt+Q 框选题目。识别后的内容先收进后台队列，不弹窗、不打断当前屏幕；AI 会按设定周期整理核心知识点、关联知识、易错提醒、自测和错题。'
  },
  {
    id: 'ai', selector: '[data-tour="topbar-ai"]', title: '星月助手',
    desc: '右侧 AI 助手会使用你在引导里选择的 DeepSeek（或自定义接口）完成总结、解释、原题解析、同类题和追问；返回的公式、化学式与上下标会自动渲染。'
  },
  {
    id: 'editor', selector: '[data-tour="editor-toolbar"]', title: '编辑工具栏与公式',
    desc: '正文直接输入 $...$、\\(...\\)、\\ce{...} 或 x^2、H_2O 就会自动渲染；工具栏可插入公式、知识卡片、手写画板，也可以一键「AI 整理」当前笔记。'
  },
  {
    id: 'canvas', selector: '[data-tour="editor-canvas"]', title: '更顺手的手写画板',
    desc: '点击画笔按钮打开画板：压感笔迹、书写稳定、默认局部橡皮、橡皮大小预览圈、双指缩放/平移、空格或右键拖动画布、滚轮缩放，还有套索移动缩放与手写识别。'
  },
  {
    id: 'time', selector: '[data-testid="nav-time"]', title: '学习时间可视化',
    desc: '左侧「学习时间」把每天的学习时长汇总成目标环、分类占比、7/14/30 天堆叠趋势和 24 小时节律；悬停柱状图可以看当天明细，也能在历史里补记一段学习时间。',
    prepare: () => { if (state.ui.leftCollapsed) updateUi({ leftCollapsed: false }) }
  },
  {
    id: 'mini-study', selector: '[data-testid="topbar-study-mini"]', title: '学习小窗',
    desc: '顶部计时按钮打开可拖动学习小窗：折叠后是 296×76 的计时胶囊，展开能看 6 分类、7 日趋势、学习明细和补记入口；位置会自动记住，写题时也不挡视线。'
  },
  {
    id: 'board-mini', selector: '[data-testid="topbar-board-mini"]', title: '画板小窗',
    desc: '顶部画板按钮打开悬浮小窗：拖动标题栏移动、右下角缩放，迷你工具条可换笔/橡皮/形状和颜色；双击标题栏或点「放大」回到全屏，独立小窗保存时会自动记成一篇新笔记。'
  },
  {
    id: 'mistakes', selector: '[data-testid="nav-mistakes"]', title: '错题本与图片批注',
    desc: '错题本里的原题图片可以点击打开灯箱，缩略图悬停出现「小窗批注 / 全屏批注」；批注保存回这道错题，原图始终保留。收集箱与学习卡片也支持同样的图片预览和批注联动。',
    prepare: () => { if (state.ui.leftCollapsed) updateUi({ leftCollapsed: false }) }
  },
  {
    id: 'statusbar', selector: '[data-tour="statusbar"]', title: '学习状态与归档进度',
    desc: '下方状态栏显示自动保存、本地存储、学习检测、今日学习时间、AI 定时归档队列状态和当前生效的 AI 模型。点「AI 定时归档」可快速打开周期设置。'
  },
  {
    id: 'settings', selector: '[data-tour="settings-btn"]', title: '随时调整设置',
    desc: 'AI API、外部识别引擎（已自动配置好，也可在「模型内核」里修改）、快捷键、数据备份都在设置里；「关于 V10」还能重新观看新手引导和界面导览。',
    prepare: () => { if (state.ui.leftCollapsed) updateUi({ leftCollapsed: false }) }
  }
]

const idx = computed(() => Math.max(0, Math.min(STEPS.length - 1, Number(state.onboarding.tourStep) || 0)))
const stepInfo = computed(() => STEPS[idx.value] || STEPS[0])

const spotStyle = computed(() => {
  const r = rect.value
  if (!r) return {}
  const pad = 6
  return {
    left: Math.max(0, r.x - pad) + 'px', top: Math.max(0, r.y - pad) + 'px',
    width: Math.min(window.innerWidth, r.w + pad * 2) + 'px', height: Math.min(window.innerHeight, r.h + pad * 2) + 'px'
  }
})
const cardStyle = computed(() => ({ left: cardPos.value.left + 'px', top: cardPos.value.top + 'px' }))

function clamp(v, a, b) { return Math.max(a, Math.min(b, v)) }
function noop() {}

function positionCard() {
  const card = cardRef.value
  const vw = window.innerWidth, vh = window.innerHeight
  const cw = card ? card.offsetWidth : 360, ch = card ? card.offsetHeight : 196
  const margin = 12, gap = 16
  const r = rect.value
  if (!r) { cardPos.value = { left: Math.round((vw - cw) / 2), top: Math.round((vh - ch) / 2) }; return }
  let left, top
  if (r.x + r.w + gap + cw <= vw - margin) {
    left = r.x + r.w + gap
    top = clamp(r.y + Math.min(60, Math.max(0, r.h / 2 - ch / 2)), margin, vh - ch - margin)
  } else if (r.x - gap - cw >= margin) {
    left = r.x - gap - cw
    top = clamp(r.y + Math.min(60, Math.max(0, r.h / 2 - ch / 2)), margin, vh - ch - margin)
  } else if (r.y + r.h + gap + ch <= vh - margin) {
    left = clamp(r.x + r.w / 2 - cw / 2, margin, vw - cw - margin)
    top = r.y + r.h + gap
  } else {
    left = clamp(r.x + r.w / 2 - cw / 2, margin, vw - cw - margin)
    top = Math.max(margin, r.y - gap - ch)
  }
  cardPos.value = { left: Math.round(left), top: Math.round(top) }
}

function measure() {
  if (!state.onboarding.tour) return
  const step = stepInfo.value
  const el = document.querySelector(step.selector)
  const vw = window.innerWidth, vh = window.innerHeight
  let next = null
  if (el) {
    try { el.scrollIntoView({ block: 'nearest', inline: 'nearest' }) } catch (e) {}
    const b = el.getBoundingClientRect()
    if (b.width > 8 && b.height > 8 && b.right > 0 && b.bottom > 0 && b.left < vw && b.top < vh) {
      next = { x: b.left, y: b.top, w: b.width, h: b.height }
    }
  }
  rect.value = next
  nextTick(() => positionCard())
}

function scheduleMeasure(delay = 60) {
  if (!state.onboarding.tour) return
  if (measureTimer) clearTimeout(measureTimer)
  measureTimer = setTimeout(() => { measureTimer = 0; measure() }, delay)
}

function prepareStep(step) {
  if (step && typeof step.prepare === 'function') step.prepare()
}

function go(i) {
  const n = clamp(i, 0, STEPS.length - 1)
  state.onboarding.tourStep = n
}
function next() {
  if (idx.value >= STEPS.length - 1) { finish(); return }
  go(idx.value + 1)
}
function prev() { if (idx.value > 0) go(idx.value - 1) }
function jump(i) { if (i !== idx.value) go(i) }
async function finish() { await finishFeatureTour() }
function skip() { finish() }

function onKey(e) {
  if (!state.onboarding.tour) return
  if (e.isComposing) return
  if (e.key === 'Escape') { e.preventDefault(); e.stopImmediatePropagation(); skip() }
  else if (e.key === 'ArrowRight') { e.preventDefault(); next() }
  else if (e.key === 'ArrowLeft') { e.preventDefault(); prev() }
}
function bindWindow() {
  if (bound) return
  bound = true
  window.addEventListener('resize', onResize)
  window.addEventListener('scroll', onScroll, true)
  window.addEventListener('keydown', onKey, true)
}
function unbindWindow() {
  if (!bound) return
  bound = false
  window.removeEventListener('resize', onResize)
  window.removeEventListener('scroll', onScroll, true)
  window.removeEventListener('keydown', onKey, true)
  if (measureTimer) { clearTimeout(measureTimer); measureTimer = 0 }
}
function onResize() { scheduleMeasure(40) }
function onScroll() { scheduleMeasure(40) }

watch(() => state.onboarding.tour, (on) => {
  if (on) {
    bindWindow()
    prepareStep(stepInfo.value)
    nextTick(() => scheduleMeasure(90))
  } else {
    unbindWindow()
    cardRef.value = null
  }
})
watch(() => state.onboarding.tourStep, () => {
  if (!state.onboarding.tour) return
  prepareStep(stepInfo.value)
  nextTick(() => scheduleMeasure(90))
})
onMounted(() => { if (state.onboarding.tour) { bindWindow(); prepareStep(stepInfo.value); nextTick(() => scheduleMeasure(90)) } })
onBeforeUnmount(unbindWindow)
</script>

<style scoped>
.ft-root { position: fixed; inset: 0; z-index: 760; pointer-events: none; }
.ft-blocker { position: fixed; inset: 0; z-index: 0; pointer-events: auto; cursor: default; }
.ft-dim { position: fixed; inset: 0; z-index: 1; background: rgba(5, 8, 16, .72); pointer-events: none; animation: ftFade .2s ease; }
.ft-spot { position: fixed; z-index: 2; border-radius: 12px; border: 1.5px solid #b4a1ff; box-shadow: 0 0 0 9999px rgba(5, 8, 16, .72), 0 0 0 4px rgba(180, 161, 255, .2), 0 0 30px rgba(180, 161, 255, .32); pointer-events: none; transition: left .22s var(--ease), top .22s var(--ease), width .22s var(--ease), height .22s var(--ease); animation: ftFade .2s ease; }
.ft-card { position: fixed; z-index: 3; width: 360px; max-width: calc(100vw - 24px); padding: 13px 15px 11px; border-radius: 16px; background: linear-gradient(160deg, #1b1e32 0%, #121522 100%); border: 1px solid rgba(180, 161, 255, .32); box-shadow: 0 22px 66px rgba(0, 0, 0, .58), 0 0 0 1px rgba(255, 255, 255, .04) inset; color: #edecf8; pointer-events: auto; transition: left .2s var(--ease), top .2s var(--ease); }
.ft-top { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 5px; }
.ft-badge { display: inline-flex; align-items: center; gap: 5px; font-size: 10.5px; font-weight: 700; color: #c9bcff; background: rgba(180, 161, 255, .12); border: 1px solid rgba(180, 161, 255, .22); padding: 2px 8px; border-radius: 99px; }
.ft-x { width: 24px; height: 24px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; color: #8e93ae; }
.ft-x:hover { background: rgba(255, 255, 255, .09); color: #fff; }
.ft-card h3 { margin: 2px 0 5px; font-size: 15px; font-weight: 800; color: #f4f3fd; letter-spacing: .01em; }
.ft-card p { margin: 0 0 9px; font-size: 11.5px; line-height: 1.72; color: #a9adc9; }
.ft-dots { display: flex; align-items: center; gap: 4px; margin-bottom: 9px; }
.ft-dot { width: 6px; height: 6px; border-radius: 50%; background: rgba(255, 255, 255, .16); transition: all .18s; }
.ft-dot.done { background: rgba(102, 217, 183, .6); }
.ft-dot.on { width: 16px; border-radius: 99px; background: #b4a1ff; }
.ft-actions { display: flex; align-items: center; gap: 6px; }
.ft-spacer { flex: 1; }
.ft-btn { display: inline-flex; align-items: center; justify-content: center; gap: 4px; height: 29px; padding: 0 10px; border-radius: 8px; font-size: 11px; font-weight: 650; color: #c4c3dc; background: rgba(255, 255, 255, .055); border: 1px solid rgba(255, 255, 255, .11); transition: all .15s; }
.ft-btn:hover:not(:disabled) { background: rgba(255, 255, 255, .1); color: #fff; }
.ft-btn:disabled { opacity: .35; }
.ft-btn.ghost { background: transparent; border-color: transparent; color: #8c91ad; }
.ft-btn.ghost:hover { background: rgba(255, 255, 255, .07); color: #dcdaf0; }
.ft-btn.primary { color: #14141f; background: linear-gradient(135deg, #b4a1ff, #7fdcc2); border-color: transparent; font-weight: 750; }
.ft-btn.primary:hover:not(:disabled) { color: #14141f; filter: brightness(1.06); }
.ft-hint { margin-top: 7px; text-align: right; font-size: 9.5px; color: #70758f; }
@keyframes ftFade { from { opacity: .4; } to { opacity: 1; } }
@media (max-width: 560px) {
  .ft-card { width: calc(100vw - 24px); padding: 12px 13px 10px; }
  .ft-card h3 { font-size: 14px; }
}
</style>
