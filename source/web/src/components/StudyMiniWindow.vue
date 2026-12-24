<template>
  <Teleport to="body">
    <Transition name="smw-pop">
      <div v-if="state.ui.miniStudyOpen" class="smw" :class="{ collapsed, dragging }" :style="rootStyle" data-testid="study-mini-window" @pointerdown.stop>
        <!-- 折叠态：V8 经典迷你计时条（293×80 思路）+ 实时状态/一键展开 -->
        <template v-if="collapsed">
          <div class="smw-pill smw-drag" title="按住拖动 · 双击展开" @pointerdown="startDrag" @dblclick="setCollapsed(false)">
            <span class="smw-orb"><Moon :size="17" /></span>
            <div class="smw-pill-main">
              <b class="smw-pill-clock" data-testid="smw-clock">{{ fmtClock(model.today.total) }}</b>
              <span class="smw-pill-state"><i :class="liveTone"></i>{{ liveText }}</span>
            </div>
            <div class="smw-pill-actions smw-nodrag">
              <button title="AI 解题、用量与余额" @click="ask">AI</button>
              <button title="展开学习小窗"  data-testid="smw-expand" @click="setCollapsed(false)"><ChevronUp :size="15" /></button>
              <button title="关闭学习小窗" data-testid="smw-close" @click="closeStudyMini"><X :size="14" /></button>
            </div>
          </div>
        </template>

        <!-- 展开态：比 V8 更完整的迷你学习面板 -->
        <template v-else>
          <header class="smw-head smw-drag" @pointerdown="startDrag" @dblclick="setCollapsed(true)">
            <span class="smw-orb"><Moon :size="16" /></span>
            <div class="smw-title"><b>星月学习小窗</b><small>拖动移动 · 双击标题栏折叠</small></div>
            <div class="smw-head-actions smw-nodrag">
              <button title="AI 解题、用量与余额" @click="ask">AI</button>
              <button title="折叠成迷你计时条"  data-testid="smw-collapse" @click="setCollapsed(true)"><Minus :size="15" /></button>
              <button title="关闭" data-testid="smw-close" @click="closeStudyMini"><X :size="14" /></button>
            </div>
          </header>

          <div class="smw-body">
            <div class="smw-hero">
              <div class="smw-hero-top">
                <span class="smw-live" :class="liveTone"><i></i>{{ liveText }}</span>
                <span class="smw-goal-pct">目标 {{ goalPct }}%</span>
              </div>
              <div class="smw-clock" data-testid="smw-clock">{{ fmtClock(model.today.total) }}</div>
              <div class="smw-clock-sub">今日学习 <span v-if="state.study.totalSeconds">· 累计 {{ fmtDuration(state.study.totalSeconds, { compact: true }) }}</span></div>
              <div class="smw-goal"><i :style="{ width: goalPct + '%', background: goalPct >= 100 ? 'var(--mint)' : 'var(--accent)' }"></i></div>
              <div class="smw-goal-meta"><span>每日目标 {{ goalMin }} 分钟</span><span>{{ goalHint }}</span></div>
            </div>

            <div class="smw-cats" data-testid="smw-cats">
              <div v-for="g in groupRows" :key="g.key" class="smw-cat" :class="{ zero: !g.sec }">
                <div class="smw-cat-top"><i :style="{ background: g.color }"></i><span>{{ g.label }}</span><b>{{ g.sec ? fmtDuration(g.sec, { compact: true }) : '—' }}</b></div>
                <div class="smw-cat-bar"><i :style="{ width: g.pct + '%', background: g.color }"></i></div>
              </div>
            </div>

            <div class="smw-week">
              <div class="smw-sec-head"><b>近 7 天</b><span>{{ weekSub }}</span></div>
              <div class="smw-spark" data-testid="smw-spark">
                <div v-for="d in weekDays" :key="d.date" class="smw-spark-col" :title="`${d.date} · ${d.total ? fmtDuration(d.total, { compact: true }) : '无记录'}`">
                  <div class="smw-spark-bar">
                    <i v-for="seg in d.segs" :key="seg.key" :style="{ height: seg.h + '%', background: seg.color }"></i>
                  </div>
                  <span :class="{ today: d.date === model.todayStr }">{{ d.label }}</span>
                </div>
              </div>
            </div>

            <div class="smw-detail" data-testid="smw-detail">
              <div class="smw-sec-head"><b>今日学习构成</b><span>{{ detailTotalText }}</span></div>
              <div v-if="detailRows.some(r => r.sec > 0)" class="smw-detail-list">
                <span v-for="r in detailRows" :key="r.key" :title="r.label + ' ' + fmtDuration(r.sec, { compact: true })"><i :style="{ background: r.color }"></i>{{ r.label }} <b>{{ fmtDuration(r.sec, { compact: true }) }}</b></span>
              </div>
              <div v-else class="smw-empty">打开 WPS、PDF 或星月整理时会自动累计学习明细。</div>
            </div>

            <div class="smw-actions">
              <button class="smw-btn primary" data-testid="smw-makeup" :disabled="makingUp" @click="makeup"><Plus :size="13" />{{ makingUp ? '补记中…' : '补记 5 分钟' }}</button>
              <button class="smw-btn" data-testid="smw-open-board" @click="openBoardMini"><PenTool :size="13" />画板小窗</button>
              <button class="smw-btn" data-testid="smw-open-time" @click="openTime"><Activity :size="13" />时间统计</button>
              <button class="smw-btn" title="学习检测设置" @click="openSettings"><Settings2 :size="13" /></button>
            </div>
          </div>
        </template>
        <span v-if="!collapsed" class="smw-resize smw-nodrag" title="拖拽调整大小（仅宽度）" @pointerdown="startResize"></span>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, reactive, computed, onMounted, onBeforeUnmount, nextTick, watch } from 'vue'
import { Moon, ChevronUp, Minus, Plus, X, PenTool, Activity, Settings2 } from 'lucide-vue-next'
import { state, updateUi, closeStudyMini, studyMakeup, openCanvasMini, toast } from '../store.js'
import {
  TIME_GROUPS, STUDY_DETAILS, buildStudyModel, continuousRange, fmtClock, fmtDuration, fmtPct, weekLabel, shortDate
} from '../lib/studyTime.js'

function ask() { window.dispatchEvent(new CustomEvent('studymoon-ask', { detail: { source: '学习小窗' } })) }
const POS_KEY = 'studymoon_v10_study_mini'
const collapsed = computed(() => !!state.ui.miniStudyCollapsed)
const pos = reactive({ x: 0, y: 0, w: 372 })
const dragging = ref(false)
const makingUp = ref(false)
const dragState = { sx: 0, sy: 0, ox: 0, oy: 0, mode: 'move', ow: 0 }

const model = computed(() => buildStudyModel(state.study, new Date()))
const goalMin = computed(() => Math.max(15, Math.min(720, Number(state.settings.studyGoalMin) || 120)))
const goalPct = computed(() => Math.min(100, Math.round(model.value.today.total / Math.max(1, goalMin.value * 60) * 100)))
const goalHint = computed(() => {
  const left = goalMin.value * 60 - model.value.today.total
  return left <= 0 ? `已达成 · 超出 ${fmtDuration(-left, { compact: true })}` : `还差 ${fmtDuration(left, { compact: true })}`
})
const groupRows = computed(() => TIME_GROUPS.map(g => {
  const sec = model.value.today.groups[g.key] || 0
  return { ...g, sec, pct: model.value.today.total ? Math.max(sec > 0 ? 3 : 0, Math.round(sec / model.value.today.total * 100)) : 0 }
}))
const detailRows = computed(() => STUDY_DETAILS.map(g => ({ ...g, sec: model.value.today.detail[g.key] || 0 })))
const detailTotalText = computed(() => {
  const sec = detailRows.value.reduce((s, r) => s + r.sec, 0)
  return sec ? fmtDuration(sec, { compact: true }) + ' · ' + fmtPct(sec, model.value.today.total) : '暂无明细'
})
const weekDays = computed(() => {
  const rows = continuousRange(model.value, 7, new Date())
  const max = Math.max(...rows.map(r => r.total), 1)
  return rows.map(d => ({
    date: d.date, total: d.total, label: weekLabel(d.date).replace('周', ''),
    segs: TIME_GROUPS.map(g => ({ key: g.key, color: g.color, sec: d.groups[g.key] || 0 })).filter(x => x.sec > 0).map(x => ({ ...x, h: Math.max(4, Math.round(x.sec / max * 100)) }))
  }))
})
const weekSub = computed(() => {
  const total = weekDays.value.reduce((s, d) => s + d.total, 0)
  if (!total) return '暂无记录'
  const avg = Math.round(total / 7)
  return `日均 ${fmtDuration(avg, { compact: true })}`
})
const liveTone = computed(() => {
  const st = state.study.detectState || ''
  if (st === 'active') return 'on'
  if (st === 'observing' || st === 'remind') return 'warm'
  if (st === 'confirm' || String(st).startsWith('paused')) return 'pause'
  return ''
})
const liveText = computed(() => {
  const st = state.study.detectState || ''
  const cat = ({ studymoon: '星月整理', wps: 'WPS 做题', pdf: 'PDF 阅读', chatgpt: 'AI 问答', web_study: '学习网页', other: '其他学习' })[state.study.currentCategory] || ''
  if (st === 'active') return '学习中' + (cat ? ' · ' + cat : '')
  if (st === 'observing' || st === 'remind') return '观察中'
  if (st === 'confirm') return '已暂停待确认'
  if (st === 'paused-chat') return '聊天场景 · 不计时'
  if (st === 'paused-browse') return '网页浏览 · 不计时'
  if (st === 'paused-work') return '工作办公 · 不计时'
  if (st === 'paused-entertainment') return '娱乐场景 · 不计时'
  if (String(st).startsWith('paused')) return '非学习场景'
  return '学习检测待命'
})

const rootStyle = computed(() => {
  if (collapsed.value) return { left: pos.x + 'px', top: pos.y + 'px', width: '296px' }
  const maxW = Math.max(300, Math.min(520, window.innerWidth - 16))
  const w = Math.max(320, Math.min(maxW, pos.w || 372))
  return { left: pos.x + 'px', top: pos.y + 'px', width: w + 'px' }
})

function loadPos() {
  try {
    const saved = JSON.parse(localStorage.getItem(POS_KEY) || 'null')
    if (saved && Number.isFinite(saved.x) && Number.isFinite(saved.y)) { pos.x = saved.x; pos.y = saved.y; pos.w = Math.max(320, Math.min(520, Number(saved.w) || 372)); return }
  } catch (e) {}
  pos.x = Math.max(12, window.innerWidth - 372 - 26)
  pos.y = 78
}
function savePos() { try { localStorage.setItem(POS_KEY, JSON.stringify({ x: pos.x, y: pos.y, w: pos.w })) } catch (e) {} }
function clampPos() {
  const w = collapsed.value ? 296 : pos.w
  const h = collapsed.value ? 82 : 520
  const minX = 6, maxX = Math.max(minX, window.innerWidth - w - 6)
  const minY = 6, maxY = Math.max(minY, window.innerHeight - Math.min(h, window.innerHeight - 12) - 6)
  pos.x = Math.max(minX, Math.min(pos.x, maxX))
  pos.y = Math.max(minY, Math.min(pos.y, maxY))
}
function setCollapsed(v) {
  updateUi({ miniStudyCollapsed: !!v })
  if (!state.ui.miniStudyOpen) updateUi({ miniStudyOpen: true })
  nextTick(clampPos)
}
function startDrag(e) {
  if (e.button !== undefined && e.button !== 0) return
  if (e.target.closest && e.target.closest('.smw-nodrag')) return
  e.preventDefault()
  dragging.value = true
  dragState.mode = 'move'; dragState.sx = e.clientX; dragState.sy = e.clientY; dragState.ox = pos.x; dragState.oy = pos.y
  window.addEventListener('pointermove', onDragMove)
  window.addEventListener('pointerup', endDrag)
}
function startResize(e) {
  e.preventDefault(); e.stopPropagation()
  dragging.value = true
  dragState.mode = 'resize'; dragState.sx = e.clientX; dragState.ow = pos.w
  window.addEventListener('pointermove', onDragMove)
  window.addEventListener('pointerup', endDrag)
}
function onDragMove(e) {
  if (!dragging.value) return
  if (dragState.mode === 'resize') {
    pos.w = Math.max(320, Math.min(520, dragState.ow + (e.clientX - dragState.sx)))
  } else {
    pos.x = dragState.ox + (e.clientX - dragState.sx)
    pos.y = dragState.oy + (e.clientY - dragState.sy)
  }
  clampPos()
}
function endDrag() {
  if (!dragging.value) return
  dragging.value = false
  savePos()
  window.removeEventListener('pointermove', onDragMove)
  window.removeEventListener('pointerup', endDrag)
}
async function makeup() {
  if (makingUp.value) return
  makingUp.value = true
  try { await studyMakeup(300, '') } finally { makingUp.value = false }
}
function openBoardMini() { openCanvasMini({ title: '画板小窗', mode: 'handwriting', origin: 'mini-study' }) }
function openTime() { state.nav.view = 'time' }
function openSettings() { state.settingsTab = 'study'; state.modals.settings = true }

function onResize() { clampPos() }
onMounted(() => { loadPos(); clampPos(); window.addEventListener('resize', onResize) })
onBeforeUnmount(() => { window.removeEventListener('resize', onResize); endDrag() })
watch(collapsed, () => nextTick(clampPos))
</script>

<style scoped>
.smw { position: fixed; z-index: 360; border-radius: 18px; background: color-mix(in srgb, var(--card) 94%, var(--bg-deep)); border: 1px solid var(--line-strong); box-shadow: 0 22px 60px rgba(0, 0, 0, .48), 0 0 0 1px rgba(255, 255, 255, .03) inset; color: var(--text); user-select: none; overflow: hidden; }
.smw.dragging { cursor: grabbing; transition: none !important; }
.smw-pop-enter-active, .smw-pop-leave-active { transition: opacity 180ms var(--ease), transform 220ms var(--ease); }
.smw-pop-enter-from, .smw-pop-leave-to { opacity: 0; transform: translateY(10px) scale(.96); }
.smw-drag { cursor: grab; touch-action: none; }
.smw-orb { width: 30px; height: 30px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center; background: linear-gradient(135deg, var(--accent), color-mix(in srgb, var(--accent) 55%, var(--mint))); color: var(--accent-ink); flex-shrink: 0; box-shadow: 0 5px 14px color-mix(in srgb, var(--accent) 32%, transparent); }

/* 折叠态 */
.smw.collapsed { border-radius: 16px; }
.smw-pill { height: 76px; display: flex; align-items: center; gap: 10px; padding: 0 10px 0 12px; background: linear-gradient(135deg, color-mix(in srgb, var(--accent) 13%, var(--card)), var(--card) 70%); }
.smw-pill-main { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
.smw-pill-clock { font-family: var(--mono); font-size: 21px; font-weight: 800; line-height: 1.1; letter-spacing: .02em; font-variant-numeric: tabular-nums; }
.smw-pill-state { display: inline-flex; align-items: center; gap: 5px; font-size: 10.5px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.smw-pill-state i, .smw-live i { width: 6px; height: 6px; border-radius: 50%; background: var(--faint); flex-shrink: 0; }
.smw-pill-state i.on, .smw-live.on i { background: var(--mint); box-shadow: 0 0 0 3px var(--mint-soft); animation: pulse 1.8s ease-in-out infinite; }
.smw-pill-state i.warm, .smw-live.warm i { background: var(--amber); }
.smw-pill-state i.pause, .smw-live.pause i { background: var(--pink); }
.smw-pill-actions { display: flex; align-items: center; gap: 2px; flex-shrink: 0; }
.smw-pill-actions button, .smw-head-actions button { width: 27px; height: 27px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted); transition: all 150ms; }
.smw-pill-actions button:hover, .smw-head-actions button:hover { background: var(--accent-soft); color: var(--text); }

/* 展开态 */
.smw-head { display: flex; align-items: center; gap: 9px; padding: 10px 10px 9px 12px; border-bottom: 1px solid var(--line); background: var(--side); }
.smw-title { flex: 1; min-width: 0; display: flex; flex-direction: column; line-height: 1.25; }
.smw-title b { font-size: 13px; font-weight: 750; }
.smw-title small { font-size: 9.5px; color: var(--faint); }
.smw-head-actions { display: flex; gap: 2px; }
.smw-body { padding: 12px 14px 13px; display: flex; flex-direction: column; gap: 11px; max-height: calc(100vh - 110px); overflow-y: auto; }
.smw-hero { padding: 11px 13px 10px; border-radius: 14px; background: linear-gradient(135deg, color-mix(in srgb, var(--accent) 12%, var(--field)), var(--field) 72%); border: 1px solid var(--line); }
.smw-hero-top { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 3px; }
.smw-live { display: inline-flex; align-items: center; gap: 5px; font-size: 10.5px; color: var(--muted); }
.smw-live.on { color: var(--mint); }
.smw-live.pause { color: var(--pink); }
.smw-goal-pct { font-size: 10.5px; font-weight: 700; color: var(--accent); font-family: var(--mono); }
.smw-clock { font-family: var(--mono); font-size: 35px; font-weight: 800; line-height: 1.08; letter-spacing: .025em; font-variant-numeric: tabular-nums; }
.smw-clock-sub { font-size: 11px; color: var(--muted); margin: 2px 0 8px; }
.smw-goal { height: 6px; border-radius: 99px; background: color-mix(in srgb, var(--line-strong) 70%, transparent); overflow: hidden; }
.smw-goal i { display: block; height: 100%; border-radius: 99px; transition: width 500ms var(--ease); }
.smw-goal-meta { display: flex; justify-content: space-between; gap: 8px; margin-top: 5px; font-size: 10px; color: var(--faint); }
.smw-cats { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; }
.smw-cat { padding: 7px 8px 6px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); }
.smw-cat.zero { opacity: .62; }
.smw-cat-top { display: flex; align-items: center; gap: 5px; font-size: 11px; color: var(--text-2); margin-bottom: 5px; }
.smw-cat-top i { width: 7px; height: 7px; border-radius: 50%; flex-shrink: 0; }
.smw-cat-top span { flex: 1; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.smw-cat-top b { font-size: 10.5px; font-family: var(--mono); font-weight: 650; color: var(--text); white-space: nowrap; }
.smw-cat-bar { height: 4px; border-radius: 99px; background: var(--field-2); overflow: hidden; }
.smw-cat-bar i { display: block; height: 100%; border-radius: 99px; transition: width 400ms var(--ease); }
.smw-week, .smw-detail { padding-top: 9px; border-top: 1px solid var(--line); }
.smw-sec-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 6px; }
.smw-sec-head b { font-size: 11.5px; font-weight: 700; color: var(--text-2); }
.smw-sec-head span { font-size: 10px; color: var(--faint); }
.smw-spark { display: grid; grid-template-columns: repeat(7, 1fr); gap: 5px; height: 64px; }
.smw-spark-col { display: flex; flex-direction: column; align-items: center; gap: 3px; min-width: 0; }
.smw-spark-bar { flex: 1; width: 100%; max-width: 22px; display: flex; flex-direction: column-reverse; justify-content: flex-start; border-radius: 5px; overflow: hidden; background: var(--field); padding: 0; }
.smw-spark-bar i { display: block; width: 100%; min-height: 2px; }
.smw-spark-col span { font-size: 9.5px; color: var(--faint); }
.smw-spark-col span.today { color: var(--accent); font-weight: 750; }
.smw-detail-list { display: flex; flex-wrap: wrap; gap: 5px 9px; }
.smw-detail-list span { display: inline-flex; align-items: center; gap: 4px; font-size: 10px; color: var(--muted); }
.smw-detail-list i { width: 6px; height: 6px; border-radius: 2px; }
.smw-detail-list b { color: var(--text-2); font-weight: 650; font-family: var(--mono); font-size: 9.5px; }
.smw-empty { font-size: 10.5px; color: var(--faint); line-height: 1.55; }
.smw-actions { display: flex; gap: 6px; padding-top: 2px; }
.smw-btn { flex: 1; height: 31px; padding: 0 8px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; gap: 4px; font-size: 11px; font-weight: 650; color: var(--text-2); background: var(--field); border: 1px solid var(--line); transition: all 150ms; white-space: nowrap; }
.smw-btn:hover { background: var(--card-hover); border-color: var(--line-strong); color: var(--text); }
.smw-btn.primary { background: linear-gradient(135deg, var(--accent), var(--accent-2)); color: var(--accent-ink); border-color: transparent; }
.smw-btn:disabled { opacity: .6; }
.smw-btn[title] { flex: 0 0 32px; }
.smw-resize { position: absolute; right: 0; bottom: 0; width: 16px; height: 16px; cursor: nwse-resize; opacity: .45; background: linear-gradient(135deg, transparent 50%, var(--line-strong) 50%, var(--line-strong) 62%, transparent 62%, transparent 76%, var(--line-strong) 76%, var(--line-strong) 88%, transparent 88%); border-bottom-right-radius: 16px; }
.smw-resize:hover { opacity: .9; }
</style>
