<template>
  <footer class="statusbar" data-tour="statusbar">
    <div class="sb-left">
      <button class="sb-save" :class="saveStatus" title="点击立即保存" @click="saveNow(false)">
        <template v-if="saveStatus === 'saved'">
          <svg class="check-svg" width="14" height="14" viewBox="0 0 24 24" fill="none"><path class="check-path" d="M4.5 12.6l5 5L19.6 6.8" stroke="currentColor" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round" /></svg>
          <span>已保存{{ savedTime }}</span>
        </template>
        <template v-else-if="saveStatus === 'saving'"><LoaderCircle :size="13" class="spin" /><span>正在保存…</span></template>
        <template v-else-if="saveStatus === 'error'"><CircleAlert :size="13" /><span>保存失败，点击重试</span></template>
        <template v-else><CircleDot :size="13" /><span>编辑中…</span></template>
      </button>
      <span class="sb-dot">·</span>
      <span class="sb-item"><ShieldCheck :size="12" /> 本地存储</span>
      <span class="sb-dot">·</span>
      <span class="sb-item offline"><CloudOff :size="12" /> 离线可用</span>
    </div>
    <div class="sb-right">
      <button class="sb-item sb-detect" :class="detectTone" :title="detectTitle" @click="studyOpen = !studyOpen">
        <span class="sbd-dot"></span><Eye :size="11" /><span>{{ detectLabel }}</span>
      </button>
      <span class="sb-dot">·</span>
      <span v-if="current" class="sb-item strong">{{ current.subject || '其他' }}</span>
      <span v-if="current" class="sb-dot">·</span>
      <span v-if="current" class="sb-item">{{ current.wordCount || 0 }} 字</span>
      <span v-if="todayMinutes != null" class="sb-dot">·</span>
      <button v-if="todayMinutes != null" class="sb-item sb-today" :title="todayTitle" @click="studyOpen = !studyOpen"><Clock3 :size="12" /> 今日学习 {{ todayMinutes }} 分钟</button>
      <template v-if="archiveLabel"><span class="sb-dot">·</span><button class="sb-item sb-archive" :title="archiveTitle" @click="openAiSettings"><Archive :size="11" /><span>{{ archiveLabel }}</span></button></template>
      <span class="sb-item ai-mode" :title="aiTitle"><Sparkles :size="11" /> {{ aiLabel }}</span>
    </div>

    <!-- 学习检测详情浮层 -->
    <template v-if="studyOpen">
      <div class="sb-pop-mask" @click="studyOpen = false"></div>
      <div class="sb-pop card">
        <div class="sbp-head">
          <div><b>学习检测 · M4 行为内核</b><small>V11.0 · 本地识别前台/键鼠 + 可选视觉信号（默认关闭）</small></div>
          <button class="icon-btn" @click="studyOpen = false"><X :size="14" /></button>
        </div>
        <div class="sbp-now" :class="detectTone"><span class="sbd-dot"></span><span>{{ detectStateText }}</span></div>
        <div class="sbp-detail">{{ detectDetail }}</div>

        <div class="sbp-m4">
          <div class="sbp-m4-head">
            <b>M4 学习状态</b>
            <span v-if="behavior" class="sbp-badge" :class="behaviorTone">{{ behavior.code }} {{ behavior.label }}</span>
            <span v-else class="sbp-badge muted">等待宿主上报</span>
          </div>
          <div v-if="detectState === 'paused-other' || detectState === 'paused-entertainment'" class="sbp-m4-note">当前前台不是学习场景，M4 暂未更新；下方为最近一次学习场景判定。</div>
          <template v-if="behavior">
            <div class="sbp-m4-row"><span>置信度</span><b>{{ behaviorPercent }}%</b><i>{{ behavior.calibrated ? '已反馈校准' : '未校准' }} · 原始 {{ behaviorRawPercent }}%</i></div>
            <div class="sbp-m4-row"><span>计时策略</span><b>{{ behavior.actionLabel }}</b></div>
            <div class="sbp-m4-reason">{{ behavior.reason || '—' }}</div>
            <div class="sbp-m4-feat"><span>5s</span>{{ windowText('5s') }}<span>30s</span>{{ windowText('30s') }}<span>120s</span>{{ windowText('120s') }}</div>
            <div class="sbp-m4-sig">{{ behavior.signals }}</div>
          </template>
          <div class="sbp-m4-correct">
            <button class="btn sm" @click="correctBehavior('continue')">继续学习</button>
            <button class="btn sm" @click="correctBehavior('paper-writing')">纸笔写题</button>
            <button class="btn sm" @click="correctBehavior('calculator')">计算器/查资料</button>
            <button class="btn sm" @click="correctBehavior('distracted')">分心</button>
            <button class="btn sm" @click="correctBehavior('away')">离开</button>
          </div>
        </div>

        <div class="sbp-cats">
          <div v-for="c in catRows" :key="c.key" class="sbp-cat"><span>{{ c.label }}</span><b>{{ c.text }}</b></div>
          <div v-if="!catRows.length" class="sbp-empty">今天还没有分类计时记录。打开 WPS 做题、PDF 阅读或 StudyMoon 笔记时自动累计。</div>
        </div>
        <div class="sbp-actions">
          <button class="btn sm primary" data-testid="sb-open-study-mini" @click="openMini"><Timer :size="12" />学习小窗</button>
          <button class="btn sm" @click="openTimeStats"><ChartLine :size="12" />时间统计</button>
          <button class="btn sm" @click="doMakeup"><Clock3 :size="12" />补记 5 分钟</button>
          <button class="btn sm" @click="openStudySettings"><Settings2 :size="12" />学习检测设置</button>
        </div>
      </div>
    </template>

    <!-- 暂停提示：空闲暂停 / M4 行为暂停 / 用户确认暂停 -->
    <Transition name="fade">
      <div v-if="pausedRemind || manualPauseCard" class="study-remind card">
        <div class="sr-ico"><MoonStar :size="17" /></div>
        <div class="sr-main">
          <b>{{ remindTitle }}</b>
          <small>{{ remindMessage }}</small>
        </div>
        <div class="sr-actions">
          <template v-if="pausedRemind && pausedRemind.kind === 'idle-paused'">
            <button class="btn sm primary" @click="doPausedMakeup"><Clock3 :size="12" />补记 5 分钟</button>
            <button class="btn sm" @click="dismissStudyRemind()">不用了</button>
          </template>
          <template v-else-if="pausedRemind && pausedRemind.kind === 'behavior-paused'">
            <button class="btn sm primary" @click="correctBehavior('continue')">继续学习</button>
            <button class="btn sm" @click="correctBehavior('calculator')">在查资料/用计算器</button>
            <button class="btn sm" @click="correctBehavior(pausedRemind.promptKind === 'away' ? 'away' : 'distracted')">{{ pausedRemind.promptKind === 'away' ? '确认离开' : '确实分心' }}</button>
          </template>
          <template v-else>
            <button class="btn sm primary" @click="correctBehavior('continue')">继续学习</button>
            <button class="btn sm" @click="dismissStudyRemind()">收起</button>
          </template>
        </div>
      </div>
    </Transition>
  </footer>
</template>

<script setup>
import { ref, computed, onMounted, onBeforeUnmount } from 'vue'
import { LoaderCircle, CircleAlert, CircleDot, ShieldCheck, CloudOff, Clock3, Sparkles, Eye, X, Settings2, MoonStar, Archive, Timer, ChartLine } from 'lucide-vue-next'
import { state, current, saveNow, studyMakeup, dismissStudyRemind, studyBehaviorCorrect, openStudyMini } from '../store.js'

const studyOpen = ref(false)
const saveStatus = computed(() => {
  const s = state.save && state.save.status
  return s === 'dirty' ? 'dirty' : s || 'saved'
})
const savedTime = computed(() => {
  const d = state.save && state.save.lastAt ? new Date(state.save.lastAt) : null
  if (!d || isNaN(d.getTime())) return ''
  return ' ' + String(d.getHours()).padStart(2, '0') + ':' + String(d.getMinutes()).padStart(2, '0')
})
const todayMinutes = computed(() => {
  const s = state.study || {}
  if (s.todaySeconds != null) return Math.floor((Number(s.todaySeconds) || 0) / 60)
  if (s.todayMinutes != null) return Math.round(Number(s.todayMinutes) || 0)
  return null
})
const todayTitle = computed(() => {
  const s = state.study || {}
  const sec = s.todaySeconds != null ? Number(s.todaySeconds) || 0 : (Number(s.todayMinutes) || 0) * 60
  const h = Math.floor(sec / 3600), m = Math.floor((sec % 3600) / 60)
  const parts = []
  parts.push(h > 0 ? `${h} 小时 ${m} 分钟` : `${m} 分钟`)
  if (s.totalSeconds) parts.push(`累计 ${Math.round(s.totalSeconds / 3600)} 小时`)
  if (s.topCategory) parts.push('V8 主要分类：' + s.topCategory)
  return '来自 V8 学习计时 + V9/V10 学习检测：' + parts.join(' · ')
})
const aiLabel = computed(() => {
  const a = state.aiStatus && state.aiStatus.active
  if (a && a.kind !== 'offline') return a.provider + (a.model ? ' · ' + a.model : '')
  return state.ai.modeTitle || '离线整理'
})
const aiTitle = computed(() => {
  const a = state.aiStatus && state.aiStatus.active
  if (!a) return state.ai.modeTitle || ''
  return `${a.provider}${a.model ? ' · ' + a.model : ''} ｜ ${a.cost || ''} ｜ ${a.costHint || ''}`
})

const archivePending = computed(() => (state.aiArchive && state.aiArchive.pending ? state.aiArchive.pending.length : 0))
const archiveLabel = computed(() => {
  const a = state.aiArchive || {}
  const cfg = state.settings.aiArchive || {}
  if (a.busy) return `AI 归档中${archivePending.value ? ' · 余 ' + archivePending.value : '…'}`
  if (cfg.enabled === false) return archivePending.value ? `AI 归档已关闭 · 待 ${archivePending.value}` : ''
  if (archivePending.value) return `AI 定时归档 · 待整理 ${archivePending.value}`
  return ''
})
const archiveTitle = computed(() => {
  const a = state.aiArchive || {}
  const cfg = state.settings.aiArchive || {}
  const n = archivePending.value
  const left = Number(a.nextRunAt) > Date.now() ? Math.ceil((a.nextRunAt - Date.now()) / 60000) : 0
  const parts = [`AI 定时归档：每 ${cfg.intervalMin || 1} 分钟自动整理截图题目与知识点`]
  if (n) parts.push(`待归档 ${n} 篇` + (left ? `，下次约 ${left} 分钟后` : ''))
  if (a.lastSummary) parts.push('最近：' + a.lastSummary)
  parts.push('点击打开 AI 归档设置')
  return parts.join(' · ')
})
function openAiSettings() { state.settingsTab = 'ai'; state.modals.settings = true }

const detectState = computed(() => state.study.detectState || 'idle')
const detectTone = computed(() => {
  const s = detectState.value
  if (s === 'active') return 'ok'
  if (s === 'observing' || s === 'remind' || s === 'confirm') return 'warn'
  if (s === 'disabled' || s === 'paused-other' || s === 'paused-entertainment' || s === 'paused-chat' || s === 'paused-browse' || s === 'paused-work' || s === 'paused-web-disabled' || s === 'paused-chatgpt-disabled' || s === 'locked' || s === 'suspended') return 'muted'
  return 'neutral'
})
const detectLabel = computed(() => {
  const s = state.study
  switch (detectState.value) {
    case 'active': return '学习中 · ' + (s.behaviorLabel || s.currentCategoryLabel || '学习')
    case 'observing': return '学习中 · 观察中'
    case 'remind': return '学习中 · 还在吗？'
    case 'confirm': return s.manualBehaviorPause ? '已暂停 · 已确认离开/分心' : (s.behaviorAction === 'pause' ? '已暂停 · 待确认' : '已暂停 · 待补记')
    case 'paused-entertainment': return '已暂停 · 娱乐'
    case 'paused-chat': return '已暂停 · 聊天沟通'
    case 'paused-browse': return '已暂停 · 网页浏览'
    case 'paused-work': return '已暂停 · 工作办公'
    case 'paused-other': return '已暂停 · 非学习' + (s.currentScene ? '（' + s.currentScene + '）' : '')
    case 'paused-chatgpt-disabled': return '已暂停 · AI 问答未启用'
    case 'paused-web-disabled': return '已暂停 · 学习网页未启用'
    case 'locked': return '已暂停 · 锁屏'
    case 'suspended': return '已暂停 · 休眠'
    case 'disabled': return '检测已关闭'
    default: return '学习检测待机'
  }
})
const detectTitle = computed(() => `${detectStateText.value}${state.study.currentApp ? ' · ' + state.study.currentApp : ''} · 点击查看分类计时与设置`)
const detectStateText = computed(() => {
  const s = state.study
  switch (detectState.value) {
    case 'active': return `正在计时 · ${s.behaviorCode ? s.behaviorCode + ' ' + s.behaviorLabel + ' · ' : ''}${s.currentCategoryLabel || '学习场景'}`
    case 'observing': return s.behaviorAction === 'pending' ? '暂存待确认 · S5 疑似分心，暂不扣时' : '观察中 · 超过设定时间无键鼠输入'
    case 'remind': return '等待确认 · 桌宠已轻提示，仍继续计时'
    case 'confirm': return s.manualBehaviorPause ? '已暂停 · ' + (s.manualPauseReason || '你已确认分心/离开') : (s.behaviorAction === 'pause' ? '已暂停 · ' + (s.behaviorReason || 'M4 检测到离开或持续看手机') : '已暂停 · 长时间无操作，可补记阅读时间')
    case 'paused-entertainment': return '已暂停 · 当前为娱乐 / 游戏'
    case 'paused-chat': return '已暂停 · 当前为聊天沟通（' + (s.currentScene || '即时通讯') + '）'
    case 'paused-browse': return '已暂停 · 当前为网页浏览'
    case 'paused-work': return '已暂停 · 当前为工作办公'
    case 'paused-other': return '已暂停 · 当前为其他非学习应用'
    case 'paused-chatgpt-disabled': return '已暂停 · AI 学习问答计时未启用'
    case 'paused-web-disabled': return '已暂停 · 学习网页计时未启用'
    case 'locked': return '已暂停 · 锁屏'
    case 'suspended': return '已暂停 · 系统休眠'
    case 'disabled': return '学习检测已关闭'
    default: return '学习检测待机'
  }
})
const detectDetail = computed(() => {
  const s = state.study
  if (!s.detectState) return '宿主启动后每秒检测前台应用与最后输入时间。'
  const idle = s.idleSeconds != null ? ` · 已 ${s.idleSeconds} 秒无键鼠输入` : ''
  const vision = s.behavior ? (s.behavior.visionUsed ? ' · 视觉信号：已使用' : ' · 视觉信号：未提供（降级）') : ''
  const host = s.currentHost ? ` · ${s.currentHost}` : ''
  const src = s.matchSource ? ` · 识别：${s.matchSource}${s.matchReason ? '（' + s.matchReason + '）' : ''}` : ''
  return `当前应用：${s.currentApp || '桌面'}${host}${src}${idle}${vision}`
})
const behavior = computed(() => state.study.behavior || null)
const behaviorTone = computed(() => {
  const b = behavior.value; if (!b) return 'muted'
  if (b.action === 'pause') return 'bad'
  if (b.action === 'pending') return 'warn'
  if (b.action === 'count') return 'ok'
  return 'muted'
})
const behaviorPercent = computed(() => Math.round((Number(behavior.value && behavior.value.confidence) || 0) * 100))
const behaviorRawPercent = computed(() => Math.round((Number(behavior.value && behavior.value.rawConfidence) || 0) * 100))
function f2(v) { return v == null ? '—' : Number(v).toFixed(2) }
function windowText(w) {
  const b = behavior.value; const ws = b && b.windows && b.windows[w]; if (!ws) return '—'
  const parts = [`A=${f2(ws.A)}`, `活动=${f2(ws.activity)}`]
  if (ws.H != null) parts.push(`H=${f2(ws.H)}`, `P=${f2(ws.P)}`, `B=${f2(ws.B)}`)
  return parts.join(' ')
}
async function correctBehavior(label) { await studyBehaviorCorrect(label); studyOpen.value = false }
const manualPauseCard = computed(() => !pausedRemind.value && !!state.study.manualBehaviorPause && detectState.value === 'confirm')
const remindTitle = computed(() => {
  if (pausedRemind.value && pausedRemind.value.kind === 'behavior-paused') return pausedRemind.value.promptKind === 'away' ? '可能离开座位 · 计时已暂停' : '持续看手机 · 计时已暂停'
  if (manualPauseCard.value) return '已确认暂停计时'
  return '学习计时已暂停'
})
const remindMessage = computed(() => {
  if (pausedRemind.value) return pausedRemind.value.message || '已连续一段时间没有操作，如果是阅读思考，可以补记阅读时间。'
  return state.study.manualPauseReason || '继续学习时点「继续学习」即可恢复计时。'
})
const CAT_META = [['studymoon', 'StudyMoon 整理笔记'], ['wps', 'WPS 文档做题'], ['pdf', 'PDF 阅读'], ['chatgpt', 'AI 学习问答'], ['web_study', '学习网页 / 在线课程']]
function fmtSec(n) { n = Math.round(Number(n) || 0); const h = Math.floor(n / 3600), m = Math.floor((n % 3600) / 60), s = n % 60; if (h) return `${h} 小时 ${m} 分`; if (m) return `${m} 分 ${s} 秒`; return `${s} 秒` }
const catRows = computed(() => {
  const cs = state.study.v9CategorySeconds || {}
  return CAT_META.filter(c => (Number(cs[c[0]]) || 0) > 0).map(c => ({ key: c[0], label: c[1], text: fmtSec(cs[c[0]]) }))
})
const pausedRemind = computed(() => {
  const r = state.studyRemind
  return r && (r.kind === 'idle-paused' || r.kind === 'behavior-paused') ? r : null
})
async function doMakeup() { studyOpen.value = false; await studyMakeup(300, state.study.lastActiveCategory || state.study.currentCategory || 'pdf') }
async function doPausedMakeup() { const r = pausedRemind.value; await studyMakeup(300, (r && r.makeupCategory) || state.study.lastActiveCategory || 'pdf') }
function openStudySettings() { studyOpen.value = false; state.settingsTab = 'study'; state.modals.settings = true }
function openMini() { studyOpen.value = false; openStudyMini(false) }
function openTimeStats() { studyOpen.value = false; state.nav.view = 'time' }
function onShellKeydown(e) { if (e.isComposing) return; if (e.key === 'Escape') studyOpen.value = false }
onMounted(() => window.addEventListener('keydown', onShellKeydown, true))
onBeforeUnmount(() => window.removeEventListener('keydown', onShellKeydown, true))
</script>

<style scoped>
.statusbar { height: 28px; flex-shrink: 0; display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 0 14px; background: var(--side-2); border-top: 1px solid var(--line); font-size: 11px; color: var(--faint); user-select: none; overflow: visible; position: relative; }
.sb-left, .sb-right { display: flex; align-items: center; gap: 7px; white-space: nowrap; min-width: 0; }
.sb-save { display: inline-flex; align-items: center; gap: 5px; height: 22px; padding: 0 4px; border-radius: 6px; color: var(--muted); font-size: 11px; transition: background var(--t-fast), color var(--t-fast); }
.sb-save:hover { background: var(--field); color: var(--text); }
.sb-save.saved { color: var(--mint); }
.sb-save.saving { color: var(--accent); }
.sb-save.dirty { color: var(--amber); }
.sb-save.error { color: var(--danger); }
.sb-dot { opacity: .45; }
.sb-item { display: inline-flex; align-items: center; gap: 4px; overflow: hidden; text-overflow: ellipsis; max-width: 230px; }
.sb-item.strong { color: var(--text-2); font-weight: 600; }
.sb-item.offline { color: var(--mint); opacity: .85; }
.sb-item.ai-mode { color: var(--accent); padding: 1px 7px; border-radius: 5px; background: var(--accent-softer); margin-left: 3px; }
.sb-item.sb-archive { color: var(--accent); padding: 1px 7px; border-radius: 5px; background: var(--accent-softer); height: 22px; font-size: 11px; }
.sb-item.sb-archive:hover { background: var(--accent-soft); }
.sb-today { color: inherit; font-size: 11px; border-radius: 6px; padding: 2px 4px; height: 22px; }
.sb-today:hover { background: var(--field); color: var(--text-2); }
.sb-detect { color: var(--muted); gap: 4px; padding: 2px 7px; height: 22px; border-radius: 6px; border: 1px solid transparent; font-size: 11px; }
.sb-detect:hover { background: var(--field); border-color: var(--line); }
.sbd-dot { width: 6px; height: 6px; border-radius: 50%; background: var(--faint); flex-shrink: 0; }
.sb-detect.ok { color: var(--mint); }
.sb-detect.ok .sbd-dot { background: var(--mint); box-shadow: 0 0 0 3px color-mix(in srgb, var(--mint) 18%, transparent); }
.sb-detect.warn { color: var(--amber); }
.sb-detect.warn .sbd-dot { background: var(--amber); }
.sb-detect.muted { color: var(--faint); }
.sb-detect.neutral { color: var(--muted); }

.sb-pop-mask { position: fixed; inset: 0; z-index: 200; background: transparent; }
.sb-pop { position: absolute; right: 12px; bottom: 34px; z-index: 201; width: 372px; max-height: calc(100vh - 90px); overflow-y: auto; padding: 12px 13px; border-radius: 14px; background: var(--card); border: 1px solid var(--line-strong); box-shadow: 0 16px 44px rgba(0, 0, 0, .42); text-align: left; white-space: normal; }
.sbp-head { display: flex; align-items: flex-start; justify-content: space-between; gap: 8px; margin-bottom: 9px; }
.sbp-head b { display: block; font-size: 12.5px; color: var(--text); margin-bottom: 2px; }
.sbp-head small { display: block; font-size: 10px; color: var(--faint); line-height: 1.45; }
.sbp-head .icon-btn { width: 24px; height: 24px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; color: var(--faint); flex-shrink: 0; }
.sbp-head .icon-btn:hover { background: var(--field); color: var(--text); }
.sbp-now { display: flex; align-items: center; gap: 7px; padding: 7px 9px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); font-size: 11.5px; font-weight: 650; color: var(--text-2); margin-bottom: 5px; }
.sbp-now.ok { background: var(--mint-soft); border-color: color-mix(in srgb, var(--mint) 34%, var(--line)); color: var(--mint); }
.sbp-now.ok .sbd-dot { background: var(--mint); }
.sbp-now.warn { background: var(--amber-soft); border-color: color-mix(in srgb, var(--amber) 36%, var(--line)); color: var(--amber); }
.sbp-now.warn .sbd-dot { background: var(--amber); }
.sbp-detail { font-size: 10.5px; color: var(--faint); margin-bottom: 9px; line-height: 1.5; }
.sbp-m4 { padding: 8px 9px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); margin-bottom: 9px; }
.sbp-m4-head { display: flex; align-items: center; gap: 6px; margin-bottom: 5px; }
.sbp-m4-head b { font-size: 11px; color: var(--text-2); margin-right: auto; }
.sbp-badge { font-size: 10px; font-weight: 700; padding: 2px 7px; border-radius: 6px; background: var(--accent-soft); color: var(--accent); }
.sbp-badge.ok { background: var(--mint-soft); color: var(--mint); }
.sbp-badge.warn { background: var(--amber-soft); color: var(--amber); }
.sbp-badge.bad { background: var(--pink-soft); color: var(--danger, var(--pink)); }
.sbp-badge.muted { background: var(--line); color: var(--faint); }
.sbp-m4-row { display: flex; align-items: center; gap: 6px; font-size: 10.5px; color: var(--muted); margin-bottom: 3px; }
.sbp-m4-row b { color: var(--text); font-weight: 700; }
.sbp-m4-row i { font-style: normal; color: var(--faint); margin-left: auto; font-size: 9.5px; }
.sbp-m4-reason { font-size: 10px; color: var(--muted); line-height: 1.5; margin: 4px 0; }
.sbp-m4-note { font-size: 10px; color: #b26a00; background: #fff6e0; border: 1px solid #f3d9a4; border-radius: 6px; padding: 4px 7px; margin: 4px 0; line-height: 1.5; }
.sbp-m4-feat { font-size: 9px; color: var(--faint); line-height: 1.7; font-variant-numeric: tabular-nums; }
.sbp-m4-feat span { display: inline-block; min-width: 30px; color: var(--accent); font-weight: 700; margin-right: 3px; }
.sbp-m4-feat span:not(:first-child) { margin-left: 6px; }
.sbp-m4-sig { font-size: 9px; color: var(--faint); margin: 3px 0 6px; line-height: 1.5; }
.sbp-m4-correct { display: flex; flex-wrap: wrap; gap: 4px; }
.sbp-m4-correct .btn { height: 24px; padding: 0 7px; font-size: 9.5px; }
.sbp-cats { display: flex; flex-direction: column; gap: 4px; margin-bottom: 10px; }
.sbp-cat { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 5px 8px; border-radius: 7px; background: var(--field); font-size: 10.5px; color: var(--muted); }
.sbp-cat b { color: var(--text-2); font-weight: 650; font-variant-numeric: tabular-nums; }
.sbp-empty { padding: 8px; border-radius: 7px; background: var(--field); border: 1px dashed var(--line); font-size: 10.5px; line-height: 1.55; color: var(--faint); }
.sbp-actions { display: flex; gap: 6px; flex-wrap: wrap; }
.sbp-actions .btn { height: 27px; font-size: 10.5px; }

.study-remind { position: fixed; right: 16px; bottom: 40px; z-index: 190; width: min(440px, calc(100vw - 32px)); display: flex; align-items: flex-start; gap: 10px; padding: 11px 12px; border-radius: 14px; background: var(--card); border: 1px solid color-mix(in srgb, var(--amber) 46%, var(--line)); box-shadow: 0 14px 40px rgba(0, 0, 0, .42); text-align: left; white-space: normal; flex-wrap: wrap; }
.sr-ico { width: 32px; height: 32px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center; background: var(--amber-soft); color: var(--amber); flex-shrink: 0; }
.sr-main { flex: 1; min-width: 160px; }
.sr-main b { display: block; font-size: 12px; color: var(--text); margin-bottom: 3px; }
.sr-main small { display: block; font-size: 10.5px; line-height: 1.55; color: var(--muted); }
.sr-actions { display: flex; gap: 5px; align-items: center; width: 100%; justify-content: flex-end; }
.sr-actions .btn { height: 26px; font-size: 10.5px; }

.spin { animation: spin 0.9s linear infinite; }
.check-svg { overflow: visible; }
.check-path { stroke-dasharray: 26; stroke-dashoffset: 26; animation: draw-check 350ms var(--ease) forwards; }
@keyframes draw-check { to { stroke-dashoffset: 0; } }
</style>