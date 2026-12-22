<template>
  <div ref="tvScrollEl" class="tv-scroll" data-testid="time-view" @scroll.passive="onTvScroll">
    <div class="tv-wrap">
      <!-- 顶部主卡：今日计时 + 目标环 -->
      <section class="tv-hero card">
        <div class="tv-hero-main">
          <span class="tv-kicker"><Sparkles :size="12" /> 学习时间可视化 · V11.2</span>
          <h1>把每一段专注，变成看得见的成长</h1>
          <p>自动汇总 V8 计时记录与 V11.2 多维场景识别数据（进程 + 地址栏域名/路径/标题）：按天看构成、按分类看占比、按小时看节奏，并单独记录聊天/浏览/工作/娱乐等非学习停留；所有统计只在本机完成。</p>
          <div class="tv-live" :class="liveTone">
            <span class="tv-live-dot"></span>
            <b>{{ liveLabel }}</b>
            <span v-if="liveCategory" class="tv-live-cat">{{ liveCategory }}</span>
            <span class="tv-live-sep">·</span>
            <span>{{ sourceText }}</span>
          </div>
          <div class="tv-hero-actions">
            <button class="btn primary" data-testid="tv-open-mini" @click="openStudyMini(false)"><Timer :size="14" />打开学习小窗</button>
            <button class="btn" data-testid="tv-open-board-mini" @click="openBoardMini"><PenTool :size="14" />画板小窗</button>
            <button class="btn" data-testid="tv-makeup" @click="makeup"><Plus :size="14" />补记 5 分钟</button>
            <button class="btn ghost" @click="openStudySettings"><Settings2 :size="14" />学习检测设置</button>
          </div>
        </div>
        <div class="tv-today">
          <div class="tv-today-clock" data-testid="tv-today-clock">{{ fmtClock(model.today.total) }}</div>
          <div class="tv-today-label">今日学习时长 <span v-if="state.study.totalSeconds">· 累计 {{ fmtDuration(state.study.totalSeconds) }}</span></div>
          <div class="tv-goal-row">
            <div class="tv-goal-ring" :title="`今日目标 ${goalMin} 分钟`">
              <svg viewBox="0 0 120 120" aria-hidden="true">
                <circle cx="60" cy="60" r="50" class="tvg-bg" />
                <circle cx="60" cy="60" r="50" class="tvg-fg" :stroke-dasharray="`${goalDash} ${314.16 - goalDash}`" :class="{ done: goalPct >= 100 }" />
              </svg>
              <div class="tv-goal-center"><b>{{ goalPct }}%</b><small>每日目标</small></div>
            </div>
            <div class="tv-goal-side">
              <span class="tv-goal-title"><Target :size="13" /> 今日目标 {{ goalMin }} 分钟</span>
              <div class="tv-goal-ctrl">
                <button class="tv-mini-btn" data-testid="tv-goal-minus" title="目标减少 15 分钟" @click="changeGoal(-15)"><Minus :size="12" /></button>
                <span class="tv-goal-val">{{ goalMin }} min</span>
                <button class="tv-mini-btn" data-testid="tv-goal-plus" title="目标增加 15 分钟" @click="changeGoal(15)"><Plus :size="12" /></button>
                <button class="tv-mini-btn" title="恢复默认 120 分钟" @click="setGoal(120)"><RotateCcw :size="11" /></button>
              </div>
              <small class="tv-goal-hint">{{ goalHint }}</small>
            </div>
          </div>
        </div>
      </section>

      <!-- 区间 KPI -->
      <section class="tv-kpis" data-testid="tv-kpis">
        <div class="tv-kpi card">
          <span class="tv-kpi-ico purple"><Clock3 :size="16" /></span>
          <div><small>今日学习</small><b data-testid="tv-kpi-today">{{ fmtDuration(model.today.total, { compact: true }) }}</b><i>占今日目标的 {{ goalPct }}%</i></div>
        </div>
        <div class="tv-kpi card">
          <span class="tv-kpi-ico mint"><TrendingUp :size="16" /></span>
          <div><small>近 {{ slice }} 天日均</small><b>{{ fmtDuration(rangeStats.avgOverDays, { compact: true }) }}</b><i>{{ activeText }}</i></div>
        </div>
        <div class="tv-kpi card">
          <span class="tv-kpi-ico amber"><CalendarDays :size="16" /></span>
          <div><small>区间最高</small><b>{{ peak ? fmtDuration(peak.total, { compact: true }) : '—' }}</b><i>{{ peak ? shortDate(peak.date) + ' ' + weekLabel(peak.date) : '还没有记录' }}</i></div>
        </div>
        <div class="tv-kpi card">
          <span class="tv-kpi-ico pink"><Flame :size="16" /></span>
          <div><small>连续学习</small><b data-testid="tv-kpi-streak">{{ streak }} 天</b><i>{{ streakHint }}</i></div>
        </div>
      </section>

      <!-- 占比 + 趋势 -->
      <section class="tv-grid">
        <div class="tv-card card" data-testid="tv-donut-card">
          <div class="tv-card-head">
            <div><b>时间构成占比</b><small>{{ sliceLabel }} · 按{{ focusMode === 'groups' ? '使用分类' : '学习明细' }}汇总</small></div>
            <div class="tv-seg" data-testid="tv-mode-seg">
              <button data-testid="tv-mode-groups" :class="{ on: focusMode === 'groups' }" @click="focusMode = 'groups'">总览</button>
              <button data-testid="tv-mode-detail" :class="{ on: focusMode === 'detail' }" @click="focusMode = 'detail'">学习明细</button>
            </div>
          </div>
          <div class="tv-donut-wrap">
            <div class="tv-donut">
              <svg viewBox="0 0 140 140" role="img" aria-label="时间构成环形图">
                <circle cx="70" cy="70" r="52" class="tvd-bg" />
                <circle v-for="seg in donutSegments" :key="seg.key" cx="70" cy="70" r="52" class="tvd-seg" :stroke="seg.color"
                  :stroke-dasharray="`${Math.max(0, seg.arc - seg.gap)} ${CIRC - Math.max(0, seg.arc - seg.gap)}`" :stroke-dashoffset="seg.offset" />
              </svg>
              <div class="tvd-center">
                <b>{{ fmtDuration(focusStats.total, { compact: true }) }}</b>
                <small>{{ focusStats.total ? sliceLabel + '合计' : '暂无记录' }}</small>
              </div>
            </div>
            <div class="tv-legend" data-testid="tv-legend">
              <div v-for="row in legendRows" :key="row.key" class="tv-leg-row" :data-testid="'tv-leg-' + row.key">
                <span class="tv-leg-dot" :style="{ background: row.color }"></span>
                <span class="tv-leg-name">{{ row.label }}</span>
                <div class="tv-leg-bar"><i :style="{ width: (rangeStats.total ? Math.max(row.pct, row.sec > 0 ? 2 : 0) : 0) + '%', background: row.color }"></i></div>
                <span class="tv-leg-pct">{{ row.pctText }}</span>
                <b class="tv-leg-val">{{ fmtDuration(row.sec, { compact: true }) }}</b>
              </div>
              <div v-if="!focusStats.total" class="tv-empty-inline">这段时间还没有记录，保持学习检测开启即可自动累计。</div>
            </div>
          </div>
        </div>

        <div class="tv-card card tv-trend-card" data-testid="tv-trend-card">
          <div class="tv-card-head">
            <div><b>{{ focusMode === 'groups' ? '每日时间构成' : '每日学习构成' }}</b><small>{{ trendSub }}</small></div>
            <div class="tv-seg" data-testid="tv-range-seg">
              <button v-for="n in RANGES" :key="n" :data-testid="'tv-range-' + n" :class="{ on: slice === n }" @click="setSlice(n)">近 {{ n }} 天</button>
            </div>
          </div>
          <div ref="chartWrap" class="tv-chart-wrap" @mouseleave="hoverIdx = -1">
            <svg class="tv-chart" :viewBox="`0 0 ${CW} ${CH}`" preserveAspectRatio="xMidYMid meet" role="img" aria-label="每日堆叠柱状趋势图">
              <g class="tvc-grid">
                <line v-for="g in 4" :key="g" :x1="PAD_L" :x2="CW - PAD_R" :y1="gridY(g - 1)" :y2="gridY(g - 1)" />
              </g>
              <g class="tvc-ylabels">
                <text v-for="g in 4" :key="g" :x="PAD_L - 8" :y="gridY(g - 1) + 4" text-anchor="end">{{ yLabel(gridY(g - 1)) }}</text>
              </g>
              <g v-for="(col, i) in columns" :key="col.date" :data-testid="'tv-bar-' + col.date" class="tvc-col" :class="{ hot: hoverIdx === i, today: col.date === model.todayStr }">
                <rect :x="col.x" :y="10" :width="col.w" :height="plotH + 8" class="tvc-hit" @mouseenter="hoverIdx = i" @mousemove="hoverIdx = i" @click="hoverIdx = hoverIdx === i ? -1 : i" />
                <rect v-for="seg in col.segs" :key="seg.key" :x="col.x" :y="seg.y" :width="col.w" :height="seg.h" :rx="Math.min(3, seg.h / 2)" :fill="seg.color" />
                <text v-if="col.showLabel" :x="col.cx" :y="CH - 8" text-anchor="middle" class="tvc-xlabel" :class="{ on: col.date === model.todayStr || hoverIdx === i }">{{ col.label }}</text>
              </g>
              <text v-if="!rangeStats.total" :x="CW / 2" :y="plotH / 2 + 14" text-anchor="middle" class="tvc-empty">这段时间还没有记录</text>
            </svg>
            <div v-if="hoverCol" class="tv-tip card-glass" :style="tipStyle">
              <div class="tvt-head"><b>{{ hoverCol.date }} · {{ weekLabel(hoverCol.date) }}</b><span>{{ hoverCol.date === model.todayStr ? '今天' : '' }}</span></div>
              <div class="tvt-total">{{ hoverCol.total ? fmtDuration(hoverCol.total, { compact: true }) : '无记录' }}<small v-if="hoverCol.top"> · {{ hoverCol.top.label }} {{ hoverCol.top.pct }}%</small></div>
              <div v-if="hoverCol.total" class="tvt-list">
                <div v-for="s in hoverCol.items" :key="s.key"><i :style="{ background: s.color }"></i><span>{{ s.label }}</span><b>{{ fmtDuration(s.sec, { compact: true }) }}</b></div>
              </div>
            </div>
          </div>
          <div class="tv-trend-foot">
            <span v-for="g in activeMeta" :key="g.key"><i :style="{ background: g.color }"></i>{{ g.label }}</span>
          </div>
        </div>
      </section>

      <!-- 今日节律 + 学习明细 + 最近记录 -->
      <section class="tv-grid">
        <div class="tv-card card" data-testid="tv-hourly-card">
          <div class="tv-card-head">
            <div><b>今日 24 小时节律</b><small>{{ hourlySub }}</small></div>
            <span class="pill accent"><Activity :size="11" /> 分时热力</span>
          </div>
          <div class="tv-hourly">
            <div v-for="(sec, h) in model.today.hourly" :key="h" class="tv-hour-col" :title="`${String(h).padStart(2, '0')}:00 – ${String(h + 1).padStart(2, '0')}:00 · ${sec ? fmtDuration(sec, { compact: true }) : '无记录'}`">
              <div class="tv-hour-bar"><i :style="{ height: hourHeight(sec) + '%', opacity: sec ? 0.35 + 0.65 * (sec / hourMax) : 0.12 }"></i></div>
              <span class="tv-hour-label" :class="{ show: [0, 6, 12, 18, 23].includes(h) }">{{ [0, 6, 12, 18, 23].includes(h) ? h + '时' : '' }}</span>
            </div>
          </div>
          <div v-if="hourMax <= 0" class="tv-hour-empty">今天还没有分时计时数据。V9/V10 学习检测会按小时累计；V8 历史记录只包含每日总计。</div>
          <div v-else class="tv-hour-foot">
            <span>最专注时段：<b>{{ peakHourLabel }}</b></span>
            <span>今日已记录 {{ model.today.hourly.filter(x => x > 0).length }} 个时段</span>
          </div>
        </div>

        <div class="tv-card card" data-testid="tv-rank-card">
          <div class="tv-card-head">
            <div><b>学习明细排行</b><small>近 {{ slice }} 天 · 文档 / AI / PDF / 学习网页 / 星月整理</small></div>
            <button class="tv-link" @click="focusMode = 'detail'">查看环形占比 <ArrowRight :size="12" /></button>
          </div>
          <div class="tv-rank">
            <div v-for="(row, idx) in detailRank" :key="row.key" class="tv-rank-row">
              <span class="tv-rank-no">{{ idx + 1 }}</span>
              <div class="tv-rank-main">
                <div class="tv-rank-top"><b>{{ row.label }}</b><span>{{ fmtDuration(row.sec, { compact: true }) }} · {{ row.pctText }}</span></div>
                <div class="tv-rank-bar"><i :style="{ width: (detailStats.total ? Math.max(row.pct, row.sec > 0 ? 2 : 0) : 0) + '%', background: row.color }"></i></div>
              </div>
            </div>
          </div>
          <div class="tv-recent">
            <div class="tv-recent-title">最近 7 天记录</div>
            <div v-for="row in recentDays" :key="row.date" class="tv-recent-row">
              <span class="tv-recent-date">{{ shortDate(row.date) }} <small>{{ weekLabel(row.date) }}</small></span>
              <div class="tv-recent-bar">
                <i v-for="seg in row.segs" :key="seg.key" :style="{ width: (row.total ? seg.sec / row.total * 100 : 0) + '%', background: seg.color }"></i>
              </div>
              <b>{{ row.total ? fmtDuration(row.total, { compact: true }) : '—' }}</b>
            </div>
          </div>
        </div>
      </section>

      <section class="tv-context card" data-testid="tv-context-card">
        <div class="tv-card-head">
          <div><b>今日非学习场景停留</b><small>聊天 / 网页 / 工作 / 娱乐 / 其他 · 只记录停留，不计入学习时长</small></div>
          <span class="pill">不计入学习</span>
        </div>
        <div v-if="contextRows.length" class="tv-ctx-grid">
          <div v-for="c in contextRows" :key="c.key" class="tv-ctx-item">
            <div class="tv-ctx-top"><span><i :style="{ background: c.color }"></i>{{ c.label }}</span><b>{{ fmtContextSec(c.sec) }}</b></div>
            <div class="tv-ctx-bar"><i :style="{ width: c.pct + '%', background: c.color }"></i></div>
          </div>
        </div>
        <div v-else class="tv-empty-inline">今天还没有非学习场景停留记录。切到微信 / 浏览器 / 游戏等窗口后，这里会自动累计（不计入学习时长）。</div>
        <div v-if="contextRows.length" class="tv-ctx-foot">今日非学习停留合计 <b>{{ fmtContextSec(contextTotal) }}</b> · 当前识别：{{ state.study.currentScene || state.study.currentCategoryLabel || '待机' }}<span v-if="state.study.matchReason"> · {{ state.study.matchReason }}</span></div>
      </section>

      <div class="tv-foot card">
        <Info :size="13" />
        <span>数据来源：{{ sourceText }}。V8 的 CSV 只读汇总，不会改写原文件；V11.2 的每日、分时与非学习场景停留记录保存在本地 <code>study-v9.json</code>。在「学习小窗」中可随时折叠成迷你计时条。</span>
      </div>
    </div>
  </div>
</template>

<script setup>
import { ref, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import {
  Sparkles, Timer, PenTool, Plus, Minus, RotateCcw, Settings2, Clock3, TrendingUp, CalendarDays, Flame, Target,
  Activity, ArrowRight, Info
} from 'lucide-vue-next'
import { state, openStudyMini, openCanvasMini, studyMakeup, saveSettings } from '../store.js'
import { loadMemory, saveMemory } from '../lib/memory.js'
import {
  TIME_GROUPS, STUDY_DETAILS, CONTEXT_META, buildStudyModel, continuousRange, sumRange, streakDays, peakDay, activeSum,
  fmtClock, fmtDuration, fmtPct, weekLabel, shortDate, ymd
} from '../lib/studyTime.js'

const RANGES = [7, 14, 30]
const CIRC = 2 * Math.PI * 52
const CW = 720, CH = 248, PAD_L = 46, PAD_R = 16, PAD_T = 14, PAD_B = 30
const plotH = CH - PAD_T - PAD_B
const slice = ref(14)
const focusMode = ref('groups')
const hoverIdx = ref(-1)
const chartWrap = ref(null)
// V11.0.9：时间视图的区间 / 总览或明细模式 / 滚动位置记忆
const tvScrollEl = ref(null)
let tvScrollTimer = null
let tvMemReady = false
let tvScrollSaved = 0
function saveTvMemory() {
  if (!tvMemReady) return
  const scrollTop = tvScrollEl.value ? Math.max(0, Math.round(tvScrollEl.value.scrollTop)) : tvScrollSaved
  tvScrollSaved = scrollTop
  saveMemory('panel:time', { v: 1, slice: slice.value, focusMode: focusMode.value, scrollTop })
}
function onTvScroll() {
  if (!tvMemReady) return
  tvScrollSaved = tvScrollEl.value ? Math.max(0, Math.round(tvScrollEl.value.scrollTop)) : 0
  if (tvScrollTimer) clearTimeout(tvScrollTimer)
  tvScrollTimer = setTimeout(() => { tvScrollTimer = null; saveTvMemory() }, 160)
}
function flushTvMemory() {
  if (tvScrollTimer) { clearTimeout(tvScrollTimer); tvScrollTimer = null }
  saveTvMemory()
}
watch([slice, focusMode], () => saveTvMemory())
onMounted(() => {
  const saved = loadMemory('panel:time', null)
  if (saved && typeof saved === 'object') {
    if (RANGES.includes(Number(saved.slice))) slice.value = Number(saved.slice)
    if (saved.focusMode === 'groups' || saved.focusMode === 'detail') focusMode.value = saved.focusMode
    tvScrollSaved = Math.max(0, Number(saved.scrollTop) || 0)
  }
  nextTick(() => {
    if (tvScrollEl.value) tvScrollEl.value.scrollTop = tvScrollSaved
    tvMemReady = true
  })
  window.addEventListener('pagehide', flushTvMemory)
  window.addEventListener('blur', flushTvMemory)
})
onBeforeUnmount(() => {
  flushTvMemory()
  window.removeEventListener('pagehide', flushTvMemory)
  window.removeEventListener('blur', flushTvMemory)
})

const model = computed(() => buildStudyModel(state.study, new Date()))
const goalMin = computed(() => Math.max(15, Math.min(720, Number(state.settings.studyGoalMin) || 120)))
const goalSec = computed(() => goalMin.value * 60)
const goalPct = computed(() => Math.min(100, Math.round(model.value.today.total / Math.max(1, goalSec.value) * 100)))
const goalDash = computed(() => CIRC * (goalPct.value / 100) * (100 / 100))
const goalHint = computed(() => {
  const left = goalSec.value - model.value.today.total
  if (left <= 0) return `已超出目标 ${fmtDuration(-left, { compact: true })}，继续保持节奏`
  return `还差 ${fmtDuration(left, { compact: true })} 达成今日目标`
})
const sliceLabel = computed(() => `近 ${slice.value} 天`)
const rangeDays = computed(() => continuousRange(model.value, slice.value, new Date()))
const rangeStats = computed(() => activeSum(rangeDays.value))
const activeText = computed(() => rangeStats.value.activeDays ? `有记录 ${rangeStats.value.activeDays} 天 · 活跃日均 ${fmtDuration(rangeStats.value.avgActive, { compact: true })}` : '还没有记录')
const peak = computed(() => peakDay(rangeDays.value))
const streak = computed(() => streakDays(model.value, new Date()))
const streakHint = computed(() => streak.value > 0 ? '今天保持住，别断档' : '今天开始第一段专注吧')
const meta = computed(() => focusMode.value === 'detail' ? STUDY_DETAILS : TIME_GROUPS)
const activeMeta = computed(() => meta.value.filter(m => (rangeStats.value.totals[m.key] || 0) > 0))
const detailStats = computed(() => sumRange(rangeDays.value, 'detail'))
// 环形图/图例在「总览」时用 6 大分类合计，在「学习明细」时用 5 个学习明细合计
const focusStats = computed(() => focusMode.value === 'detail' ? detailStats.value : rangeStats.value)

const legendRows = computed(() => meta.value.map(g => {
  const sec = focusStats.value.totals[g.key] || 0
  return { ...g, sec, pct: focusStats.value.total ? sec / focusStats.value.total * 100 : 0, pctText: fmtPct(sec, focusStats.value.total) }
}))
const detailRank = computed(() => STUDY_DETAILS.map(g => {
  const sec = detailStats.value.totals[g.key] || 0
  return { ...g, sec, pct: detailStats.value.total ? sec / detailStats.value.total * 100 : 0, pctText: fmtPct(sec, detailStats.value.total) }
}).sort((a, b) => b.sec - a.sec))

const donutSegments = computed(() => {
  let acc = 0
  const total = focusStats.value.total
  return meta.value.map(g => {
    const sec = focusStats.value.totals[g.key] || 0
    const frac = total ? sec / total : 0
    const arc = frac * CIRC
    const gap = total && sec > 0 && frac < 1 ? Math.min(4, arc * 0.18) : 0
    const seg = { key: g.key, color: g.color, arc, gap, offset: -acc }
    acc += arc
    return seg
  })
})

function setSlice(n) { slice.value = n; hoverIdx.value = -1 }
function changeGoal(delta) { setGoal(goalMin.value + delta) }
async function setGoal(v) {
  const next = Math.max(15, Math.min(720, Math.round(v / 15) * 15))
  if (next === goalMin.value) return
  state.settings.studyGoalMin = next
  try { await saveSettings({ studyGoalMin: next }) } catch (e) {}
}
async function makeup() { await studyMakeup(300, '') }
function openStudySettings() { state.settingsTab = 'study'; state.modals.settings = true }
function openBoardMini() { openCanvasMini({ title: '画板小窗', mode: 'handwriting', origin: 'time' }) }

// 趋势图列
const chartMax = computed(() => {
  const maxRaw = Math.max(...rangeDays.value.map(d => Math.max(d.total || 0, d.groups.study || 0)), 0)
  return Math.max(maxRaw * 1.12, 60)
})
const columns = computed(() => {
  const n = rangeDays.value.length
  const plotW = CW - PAD_L - PAD_R
  const slot = plotW / Math.max(1, n)
  const bw = Math.max(4, Math.min(34, slot * (n <= 7 ? 0.52 : n <= 14 ? 0.58 : 0.62)))
  const maxTotal = chartMax.value
  return rangeDays.value.map((d, i) => {
    const cx = PAD_L + slot * (i + 0.5)
    let acc = 0
    const segs = []
    for (const g of meta.value) {
      const val = focusMode.value === 'detail' ? (d.detail[g.key] || 0) : (d.groups[g.key] || 0)
      if (val <= 0) continue
      // 明细模式下，未知的 study_other 已作为独立分类；总时长用明细合计
      const h = Math.max(1.5, val / maxTotal * plotH)
      segs.push({ key: g.key, color: g.color, sec: val, y: PAD_T + plotH - acc - h, h })
      acc += h
    }
    const labels = []
    if (n <= 7) labels.push(i)
    else if (n <= 14) labels.push(i, i === n - 1)
    else labels.push(i === 0, i === n - 1, i % 5 === 0)
    let label = shortDate(d.date)
    if (n <= 7) label = weekLabel(d.date).replace('周', '') + ' ' + shortDate(d.date)
    else if (d.date === model.value.todayStr) label = '今天'
    return { date: d.date, total: Math.max(d.total, segs.reduce((s, x) => s + x.sec, 0)), x: cx - bw / 2, cx, w: bw, segs, label, showLabel: labels.some(Boolean) }
  })
})
function gridY(i) { return PAD_T + plotH - (plotH * i) / 3 }
function yLabel(y) {
  const frac = (PAD_T + plotH - y) / plotH
  const sec = chartMax.value * frac
  if (sec <= 0) return '0'
  return fmtDuration(sec, { compact: true })
}
const hoverCol = computed(() => {
  if (hoverIdx.value < 0) return null
  const raw = rangeDays.value[hoverIdx.value]
  if (!raw) return null
  const items = activeMeta.value.map(g => ({ ...g, sec: focusMode.value === 'detail' ? (raw.detail[g.key] || 0) : (raw.groups[g.key] || 0) })).filter(x => x.sec > 0).sort((a, b) => b.sec - a.sec)
  const total = focusMode.value === 'detail' ? items.reduce((s, x) => s + x.sec, 0) : raw.total
  const top = items[0] ? { ...items[0], pct: Math.round(items[0].sec / Math.max(1, total) * 100) } : null
  return { ...raw, total, top, items }
})
const tipStyle = computed(() => {
  const i = hoverIdx.value
  const n = Math.max(1, rangeDays.value.length)
  const leftPct = (PAD_L + (CW - PAD_L - PAD_R) * ((i + 0.5) / n)) / CW * 100
  const rightSide = leftPct > 58
  return rightSide ? { right: `${Math.max(2, 100 - leftPct + 3)}%`, left: 'auto' } : { left: `${Math.max(2, leftPct + 3)}%`, right: 'auto' }
})
const trendSub = computed(() => {
  if (!rangeStats.value.total) return '暂无记录'
  const peakTxt = peak.value ? `${shortDate(peak.value.date)} 最高 ${fmtDuration(peak.value.total, { compact: true })}` : ''
  return `日均 ${fmtDuration(rangeStats.value.avgOverDays, { compact: true })} · ${peakTxt} · 悬停查看构成`
})

// 今日节律
const hourMax = computed(() => Math.max(...model.value.today.hourly, 0))
const hourPeak = computed(() => {
  let idx = 0
  model.value.today.hourly.forEach((v, i) => { if (v > (model.value.today.hourly[idx] || 0)) idx = i })
  return idx
})
const peakHourLabel = computed(() => `${String(hourPeak.value).padStart(2, '0')}:00 – ${String(hourPeak.value + 1).padStart(2, '0')}:00`)
const hourlySub = computed(() => hourMax.value > 0 ? `峰值 ${fmtDuration(hourMax.value, { compact: true })} · ${peakHourLabel.value}` : '按小时累计学习时长')
function hourHeight(sec) { return hourMax.value > 0 ? Math.max(4, Math.round(sec / hourMax.value * 100)) : 0 }

const recentDays = computed(() => rangeDays.value.slice(-7).reverse().map(d => ({
  date: d.date, total: d.total,
  segs: TIME_GROUPS.map(g => ({ key: g.key, color: g.color, sec: d.groups[g.key] || 0 })).filter(x => x.sec > 0)
})))

// 实时状态
const liveTone = computed(() => {
  const st = state.study.detectState || ''
  if (st === 'active') return 'on'
  if (st === 'observing' || st === 'remind') return 'warm'
  if (st === 'confirm' || String(st).startsWith('paused')) return 'pause'
  return ''
})
const liveLabel = computed(() => {
  const st = state.study.detectState || ''
  if (st === 'active') return '正在学习 · 自动计时中'
  if (st === 'observing' || st === 'remind') return '正在观察学习状态'
  if (st === 'confirm') return '计时已暂停，等待确认'
  if (st === 'paused-chat') return '当前为聊天沟通 · 不计时'
  if (st === 'paused-browse') return '当前为网页浏览 · 不计时'
  if (st === 'paused-work') return '当前为工作办公 · 不计时'
  if (st === 'paused-entertainment') return '当前为娱乐游戏 · 不计时'
  if (st === 'paused-chatgpt-disabled' || st === 'paused-web-disabled') return '对应学习场景开关未启用'
  if (st === 'paused-other' || String(st).startsWith('paused')) return '当前不在学习场景'
  if (state.study.detectState) return '学习检测运行中'
  return '学习检测待命'
})
const liveCategory = computed(() => {
  const cat = state.study.currentCategory
  if (state.study.currentScene && cat !== 'studymoon' && cat !== 'wps' && cat !== 'pdf') return state.study.currentScene + (state.study.currentHost ? ' · ' + state.study.currentHost : '')
  return ({ studymoon: '星月整理', wps: 'WPS 文档做题', pdf: 'PDF 阅读', chatgpt: 'AI 学习问答', web_study: '学习网页', chat: '聊天沟通', browse: '网页浏览', work: '工作办公', entertainment: '娱乐游戏', other: '其他应用' })[cat] || state.study.currentAppLabel || ''
})
const contextRows = computed(() => {
  const ctx = (model.value.today && model.value.today.context) || {}
  const rows = CONTEXT_META.map(c => ({ ...c, sec: Math.max(0, Number(ctx[c.key]) || 0) })).filter(c => c.sec > 0).sort((a, b) => b.sec - a.sec)
  const max = Math.max(1, ...rows.map(r => r.sec))
  return rows.map(c => ({ ...c, pct: Math.max(4, Math.round(c.sec / max * 100)) }))
})
const contextTotal = computed(() => contextRows.value.reduce((s, c) => s + c.sec, 0))
function fmtContextSec(sec) { const n = Math.round(Number(sec) || 0); return n < 60 ? n + ' 秒' : fmtDuration(n, { compact: true }) }
const sourceText = computed(() => state.study.source || 'V8 计时 + V9/V10 学习检测')
</script>

<style scoped>
.tv-scroll { height: 100%; overflow-y: auto; padding: 18px 22px 26px; background: transparent; }
.tv-wrap { max-width: 1280px; margin: 0 auto; display: flex; flex-direction: column; gap: 14px; }
.tv-hero { display: flex; align-items: stretch; justify-content: space-between; gap: 22px; padding: 22px 24px; border-radius: 22px; background:
  linear-gradient(135deg, color-mix(in srgb, var(--accent) 14%, var(--card)) 0%, var(--card) 46%, color-mix(in srgb, var(--mint) 8%, var(--card)) 100%); position: relative; overflow: hidden; }
.tv-hero::after { content: ''; position: absolute; width: 320px; height: 320px; border-radius: 50%; right: -90px; top: -130px; background: radial-gradient(circle, color-mix(in srgb, var(--accent) 22%, transparent), transparent 68%); pointer-events: none; }
.tv-hero-main { flex: 1; min-width: 0; display: flex; flex-direction: column; align-items: flex-start; gap: 8px; position: relative; z-index: 1; }
.tv-kicker { display: inline-flex; align-items: center; gap: 6px; padding: 4px 10px; border-radius: 999px; font-size: 11px; font-weight: 700; color: var(--accent); background: var(--accent-soft); }
.tv-hero h1 { margin: 2px 0 0; font-size: 23px; line-height: 1.25; letter-spacing: .005em; font-weight: 800; }
.tv-hero p { margin: 0; font-size: 12.5px; line-height: 1.7; color: var(--muted); max-width: 620px; }
.tv-live { display: inline-flex; align-items: center; gap: 6px; font-size: 11.5px; color: var(--muted); padding: 5px 10px; border-radius: 999px; background: var(--field); border: 1px solid var(--line); }
.tv-live b { color: var(--text-2); font-weight: 650; }
.tv-live-dot { width: 7px; height: 7px; border-radius: 50%; background: var(--faint); }
.tv-live.on .tv-live-dot { background: var(--mint); box-shadow: 0 0 0 4px var(--mint-soft); animation: pulse 1.8s ease-in-out infinite; }
.tv-live.on b { color: var(--mint); }
.tv-live.warm .tv-live-dot { background: var(--amber); box-shadow: 0 0 0 4px var(--amber-soft); }
.tv-live.pause .tv-live-dot { background: var(--pink); box-shadow: 0 0 0 4px var(--pink-soft); }
.tv-live-cat { color: var(--accent); font-weight: 650; }
.tv-live-sep { opacity: .5; }
.tv-hero-actions { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 6px; }
.tv-today { width: 330px; flex-shrink: 0; display: flex; flex-direction: column; justify-content: center; gap: 4px; padding: 4px 4px 4px 18px; border-left: 1px solid var(--line); position: relative; z-index: 1; }
.tv-today-clock { font-family: var(--mono); font-size: 38px; font-weight: 800; letter-spacing: .02em; line-height: 1.1; color: var(--text); font-variant-numeric: tabular-nums; }
.tv-today-label { font-size: 12px; color: var(--muted); margin-bottom: 8px; }
.tv-goal-row { display: flex; align-items: center; gap: 12px; }
.tv-goal-ring { width: 92px; height: 92px; position: relative; flex-shrink: 0; }
.tv-goal-ring svg { width: 100%; height: 100%; transform: rotate(-90deg); }
.tvg-bg { fill: none; stroke: var(--line); stroke-width: 9; }
.tvg-fg { fill: none; stroke: var(--accent); stroke-width: 9; stroke-linecap: round; transition: stroke-dasharray 500ms var(--ease), stroke 300ms; }
.tvg-fg.done { stroke: var(--mint); }
.tv-goal-center { position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; }
.tv-goal-center b { font-size: 18px; font-family: var(--mono); line-height: 1.1; }
.tv-goal-center small { font-size: 9.5px; color: var(--muted); margin-top: 2px; }
.tv-goal-side { display: flex; flex-direction: column; gap: 5px; min-width: 0; }
.tv-goal-title { display: inline-flex; align-items: center; gap: 5px; font-size: 12px; font-weight: 700; color: var(--text-2); }
.tv-goal-ctrl { display: flex; align-items: center; gap: 5px; }
.tv-mini-btn { width: 24px; height: 24px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; background: var(--field); border: 1px solid var(--line); color: var(--muted); transition: all 150ms; }
.tv-mini-btn:hover { color: var(--accent); border-color: var(--line-strong); background: var(--accent-soft); }
.tv-goal-val { font-size: 11px; font-family: var(--mono); color: var(--text-2); min-width: 54px; text-align: center; }
.tv-goal-hint { font-size: 10.5px; color: var(--muted); line-height: 1.4; }

.tv-kpis { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; }
.tv-kpi { display: flex; align-items: center; gap: 12px; padding: 14px 16px; border-radius: 16px; transition: transform 180ms var(--ease), border-color 180ms; }
.tv-kpi:hover { transform: translateY(-2px); border-color: var(--line-strong); }
.tv-kpi-ico { width: 38px; height: 38px; border-radius: 12px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; }
.tv-kpi-ico.purple { background: var(--accent-soft); color: var(--accent); }
.tv-kpi-ico.mint { background: var(--mint-soft); color: var(--mint); }
.tv-kpi-ico.amber { background: var(--amber-soft); color: var(--amber); }
.tv-kpi-ico.pink { background: var(--pink-soft); color: var(--pink); }
.tv-kpi > div { display: flex; flex-direction: column; gap: 1px; min-width: 0; }
.tv-kpi small { font-size: 11px; color: var(--muted); }
.tv-kpi b { font-size: 19px; font-weight: 800; letter-spacing: -.01em; line-height: 1.25; font-variant-numeric: tabular-nums; }
.tv-kpi i { font-style: normal; font-size: 10.5px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

.tv-grid { display: grid; grid-template-columns: minmax(0, .92fr) minmax(0, 1.08fr); gap: 14px; align-items: stretch; }
.tv-card { padding: 16px 18px 16px; border-radius: 18px; display: flex; flex-direction: column; min-width: 0; }
.tv-card-head { display: flex; align-items: flex-start; justify-content: space-between; gap: 10px; margin-bottom: 12px; }
.tv-card-head > div:first-child { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
.tv-card-head b { font-size: 14px; font-weight: 750; }
.tv-card-head small { font-size: 11px; color: var(--muted); line-height: 1.45; }
.tv-seg { display: inline-flex; background: var(--field); border: 1px solid var(--line); border-radius: 9px; padding: 2px; gap: 2px; flex-shrink: 0; }
.tv-seg button { padding: 4px 9px; border-radius: 7px; font-size: 11px; color: var(--muted); font-weight: 600; transition: all 150ms; white-space: nowrap; }
.tv-seg button:hover { color: var(--text); }
.tv-seg button.on { background: var(--accent-soft); color: var(--accent); box-shadow: inset 0 0 0 1px color-mix(in srgb, var(--accent) 24%, transparent); }

.tv-donut-wrap { display: flex; align-items: center; gap: 18px; flex: 1; }
.tv-donut { width: 184px; height: 184px; position: relative; flex-shrink: 0; }
.tv-donut svg { width: 100%; height: 100%; transform: rotate(-90deg); }
.tvd-bg { fill: none; stroke: var(--line); stroke-width: 17; }
.tvd-seg { fill: none; stroke-width: 17; stroke-linecap: butt; transition: stroke-dasharray 500ms var(--ease), stroke-dashoffset 500ms var(--ease); }
.tvd-center { position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; text-align: center; padding: 0 24px; }
.tvd-center b { font-size: 17px; font-weight: 800; line-height: 1.2; }
.tvd-center small { font-size: 10px; color: var(--muted); margin-top: 3px; }
.tv-legend { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 9px; }
.tv-leg-row { display: grid; grid-template-columns: 9px 62px minmax(30px, 1fr) 42px 68px; align-items: center; gap: 7px; font-size: 12px; }
.tv-leg-dot { width: 8px; height: 8px; border-radius: 50%; }
.tv-leg-name { color: var(--text-2); white-space: nowrap; }
.tv-leg-bar { height: 6px; border-radius: 99px; background: var(--field); overflow: hidden; }
.tv-leg-bar i { display: block; height: 100%; border-radius: 99px; transition: width 500ms var(--ease); }
.tv-leg-pct { text-align: right; color: var(--muted); font-size: 11px; font-variant-numeric: tabular-nums; }
.tv-leg-val { text-align: right; font-weight: 700; font-size: 11.5px; font-variant-numeric: tabular-nums; white-space: nowrap; }
.tv-empty-inline { font-size: 11.5px; color: var(--faint); line-height: 1.6; padding: 6px 0; }

.tv-trend-card { min-width: 0; }
.tv-chart-wrap { position: relative; width: 100%; flex: 1; min-height: 218px; }
.tv-chart { width: 100%; height: auto; display: block; overflow: visible; }
.tvc-grid line { stroke: var(--line); stroke-width: 1; stroke-dasharray: 3 5; }
.tvc-ylabels text { fill: var(--faint); font-size: 10px; font-family: var(--mono); }
.tvc-hit { fill: transparent; cursor: pointer; }
.tvc-col.hot .tvc-hit { fill: color-mix(in srgb, var(--accent) 7%, transparent); }
.tvc-col rect[rx] { transition: opacity 150ms; }
.tvc-col.hot rect[rx] { filter: brightness(1.12); }
.tvc-xlabel { fill: var(--faint); font-size: 10px; font-family: var(--font); }
.tvc-xlabel.on { fill: var(--accent); font-weight: 700; }
.tvc-empty { fill: var(--faint); font-size: 13px; }
.tv-tip { position: absolute; top: 8px; z-index: 5; width: 176px; padding: 9px 11px; border-radius: 12px; pointer-events: none; box-shadow: var(--shadow-md); background: color-mix(in srgb, var(--card) 92%, var(--bg-deep)); }
.tvt-head { display: flex; align-items: center; justify-content: space-between; gap: 6px; font-size: 11px; }
.tvt-head b { font-weight: 750; }
.tvt-head span { color: var(--accent); font-size: 10px; }
.tvt-total { font-size: 12px; font-weight: 750; margin: 3px 0 6px; color: var(--text); }
.tvt-total small { font-weight: 500; color: var(--muted); font-size: 10.5px; }
.tvt-list { display: flex; flex-direction: column; gap: 3px; border-top: 1px solid var(--line); padding-top: 5px; }
.tvt-list div { display: flex; align-items: center; gap: 5px; font-size: 10.5px; color: var(--muted); }
.tvt-list i { width: 6px; height: 6px; border-radius: 50%; flex-shrink: 0; }
.tvt-list b { margin-left: auto; color: var(--text-2); font-weight: 650; }
.tv-trend-foot { display: flex; flex-wrap: wrap; gap: 10px; padding-top: 8px; border-top: 1px solid var(--line); margin-top: 4px; font-size: 10.5px; color: var(--muted); }
.tv-trend-foot span { display: inline-flex; align-items: center; gap: 4px; }
.tv-trend-foot i { width: 7px; height: 7px; border-radius: 2px; }

.tv-hourly { display: flex; align-items: flex-end; gap: 4px; height: 116px; padding: 8px 2px 0; }
.tv-hour-col { flex: 1; min-width: 0; height: 100%; display: flex; flex-direction: column; align-items: center; gap: 4px; }
.tv-hour-bar { flex: 1; width: 100%; display: flex; align-items: flex-end; justify-content: center; }
.tv-hour-bar i { display: block; width: 100%; max-width: 16px; min-height: 3px; border-radius: 4px 4px 2px 2px; background: linear-gradient(180deg, var(--accent), color-mix(in srgb, var(--accent) 55%, var(--mint))); transition: height 450ms var(--ease), opacity 250ms; }
.tv-hour-col:hover .tv-hour-bar i { filter: brightness(1.18); }
.tv-hour-label { height: 14px; font-size: 9.5px; color: var(--faint); white-space: nowrap; font-family: var(--mono); }
.tv-hour-empty { font-size: 11.5px; color: var(--faint); line-height: 1.6; padding: 10px 0 2px; }
.tv-hour-foot { display: flex; justify-content: space-between; gap: 10px; flex-wrap: wrap; margin-top: 10px; padding-top: 9px; border-top: 1px solid var(--line); font-size: 11px; color: var(--muted); }
.tv-hour-foot b { color: var(--accent); font-weight: 700; }

.tv-rank { display: flex; flex-direction: column; gap: 9px; }
.tv-rank-row { display: flex; align-items: center; gap: 9px; }
.tv-rank-no { width: 19px; height: 19px; border-radius: 6px; display: inline-flex; align-items: center; justify-content: center; font-size: 10px; font-family: var(--mono); font-weight: 700; color: var(--muted); background: var(--field); flex-shrink: 0; }
.tv-rank-row:first-child .tv-rank-no { background: var(--accent-soft); color: var(--accent); }
.tv-rank-main { flex: 1; min-width: 0; }
.tv-rank-top { display: flex; justify-content: space-between; gap: 8px; font-size: 12px; margin-bottom: 4px; }
.tv-rank-top b { font-weight: 650; color: var(--text-2); }
.tv-rank-top span { color: var(--muted); font-size: 11px; font-variant-numeric: tabular-nums; white-space: nowrap; }
.tv-rank-bar { height: 5px; border-radius: 99px; background: var(--field); overflow: hidden; }
.tv-rank-bar i { display: block; height: 100%; border-radius: 99px; transition: width 450ms var(--ease); }
.tv-recent { margin-top: 14px; padding-top: 11px; border-top: 1px solid var(--line); }
.tv-recent-title { font-size: 11px; font-weight: 700; color: var(--muted); margin-bottom: 7px; letter-spacing: .02em; }
.tv-recent-row { display: grid; grid-template-columns: 68px 1fr 54px; align-items: center; gap: 9px; padding: 4px 0; font-size: 11.5px; }
.tv-recent-date { color: var(--text-2); font-variant-numeric: tabular-nums; }
.tv-recent-date small { color: var(--faint); font-size: 10px; margin-left: 2px; }
.tv-recent-bar { height: 6px; border-radius: 99px; background: var(--field); display: flex; overflow: hidden; gap: 1px; }
.tv-recent-bar i { display: block; height: 100%; min-width: 0; border-radius: 99px; }
.tv-recent-row b { text-align: right; font-size: 11px; color: var(--muted); font-variant-numeric: tabular-nums; font-weight: 650; }
.tv-link { display: inline-flex; align-items: center; gap: 4px; font-size: 11px; color: var(--accent); padding: 3px 7px; border-radius: 7px; white-space: nowrap; }
.tv-link:hover { background: var(--accent-soft); }
.tv-context { padding: 14px 16px; border-radius: 16px; }
.tv-ctx-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); gap: 10px 14px; margin-top: 8px; }
.tv-ctx-item { padding: 9px 11px; border-radius: 11px; background: var(--field); border: 1px solid var(--line); }
.tv-ctx-top { display: flex; justify-content: space-between; align-items: center; gap: 8px; font-size: 11.5px; margin-bottom: 6px; }
.tv-ctx-top span { display: inline-flex; align-items: center; gap: 6px; color: var(--text-2); font-weight: 600; }
.tv-ctx-top span i { width: 7px; height: 7px; border-radius: 50%; }
.tv-ctx-top b { color: var(--text); font-variant-numeric: tabular-nums; }
.tv-ctx-bar { height: 5px; border-radius: 99px; background: var(--line); overflow: hidden; }
.tv-ctx-bar i { display: block; height: 100%; border-radius: 99px; }
.tv-ctx-foot { margin-top: 10px; font-size: 10.5px; color: var(--faint); }
.tv-ctx-foot b { color: var(--text-2); }
.tv-foot { display: flex; align-items: flex-start; gap: 8px; padding: 11px 14px; border-radius: 13px; font-size: 11px; line-height: 1.65; color: var(--muted); }
.tv-foot svg { flex-shrink: 0; margin-top: 2px; color: var(--accent); }
.tv-foot code { font-family: var(--mono); font-size: 10.5px; padding: 1px 5px; border-radius: 5px; background: var(--field); color: var(--accent); }

@media (max-width: 1120px) {
  .tv-hero { flex-direction: column; gap: 14px; }
  .tv-today { width: 100%; border-left: none; border-top: 1px solid var(--line); padding: 14px 0 0; flex-direction: row; flex-wrap: wrap; align-items: center; gap: 6px 18px; }
  .tv-goal-row { margin-left: auto; }
  .tv-kpis { grid-template-columns: repeat(2, minmax(0, 1fr)); }
  .tv-grid { grid-template-columns: 1fr; }
}
@media (max-width: 700px) {
  .tv-scroll { padding: 12px 12px 20px; }
  .tv-kpis { grid-template-columns: 1fr 1fr; }
  .tv-donut-wrap { flex-direction: column; align-items: stretch; }
  .tv-donut { margin: 0 auto; }
}
.tvc-col > :not(.tvc-hit) { pointer-events: none; }
</style>
