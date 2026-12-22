<template>
  <div class="home-scroll">
    <div class="home">
      <!-- Hero -->
      <section class="hero card-glass">
        <div class="hero-stars"></div>
        <div class="hero-left">
          <div class="hero-date"><CalendarDays :size="13" /> {{ dateText }} · {{ weekday }}</div>
          <h1>{{ greeting }}，<span>星月陪你一起学</span></h1>
          <p>{{ heroText }}</p>
          <div class="hero-actions">
            <button class="btn primary lg" data-testid="home-start-review" :disabled="!dueCount" @click="startReview()">
              <Brain :size="16" />{{ dueCount ? `开始今日复习 · ${dueCount} 题` : '今日错题已清空' }}
            </button>
            <button v-if="hardDueCount" class="btn lg" data-testid="home-start-hard" title="优先攻克连续做错/反复遗忘的题" @click="startReview({ scope: 'weak' })"><Flame :size="15" />只练薄弱 {{ hardDueCount }} 题</button>
            <button class="btn lg" @click="continueLast"><BookOpen :size="15" />继续阅读笔记</button>
            <button v-if="lastDoc" class="btn lg" data-testid="home-continue-doc" title="回到上次打开的资料与阅读位置" @click="continueDoc"><FileText :size="15" />继续上次资料</button>
            <button class="btn lg ghost" @click="newNote()"><Plus :size="15" />新建</button>
          </div>
        </div>
        <div class="hero-right">
          <div class="ring-wrap">
            <svg viewBox="0 0 120 120" class="ring">
              <defs>
                <linearGradient id="ringGrad" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="#b4a1ff" /><stop offset="100%" stop-color="#66d9b7" /></linearGradient>
              </defs>
              <circle cx="60" cy="60" r="50" class="ring-bg" />
              <circle cx="60" cy="60" r="50" class="ring-fg" :stroke-dasharray="RING_C" :stroke-dashoffset="ringOffset" />
            </svg>
            <div class="ring-center">
              <span class="ring-num">{{ dueCount }}</span>
              <span class="ring-cap">今日待复习</span>
            </div>
          </div>
          <div class="ring-side">
            <div class="rs-item"><span>今日已复习</span><b>{{ reviewedToday }} 题</b></div>
            <div class="rs-item"><span>薄弱 / 顽固</span><b class="pink">{{ hardDueCount }} 题</b></div>
            <div class="rs-item"><span>连续复习</span><b>{{ reviewStreakDays }} 天</b></div>
          </div>
        </div>
      </section>

      <!-- Stats -->
      <section class="stats-row">
        <div class="stat card stat-click" data-testid="home-study-card" title="打开学习时间可视化（趋势 / 占比 / 节律）" @click="setView('time')">
          <div class="stat-ico accent"><Clock3 :size="17" /></div>
          <div class="stat-main"><div class="stat-num">{{ todayDuration }}</div><div class="stat-label">今日学习时长</div></div>
          <div class="stat-spark" aria-hidden="true"><i v-for="d in homeSpark" :key="d.date" :style="{ height: d.h + '%', background: d.today ? 'var(--mint)' : 'var(--accent)' }"></i></div>
          <div class="stat-sub">累计 {{ totalDuration }} · <span class="stat-link">查看时间统计 →</span></div>
        </div>
        <div class="stat card">
          <div class="stat-ico mint"><NotebookPen :size="17" /></div>
          <div class="stat-main"><div class="stat-num">{{ activeNotes.length }}<small> 篇</small></div><div class="stat-label">知识笔记</div></div>
          <div class="stat-sub">{{ state.folders.length }} 个文件夹</div>
        </div>
        <div class="stat card">
          <div class="stat-ico amber"><Layers :size="17" /></div>
          <div class="stat-main"><div class="stat-num">{{ totalCards }}<small> 张</small></div><div class="stat-label">知识卡片</div></div>
          <div class="stat-sub">重点 · 易错 · 自测</div>
        </div>
        <div class="stat card">
          <div class="stat-ico blue"><Sparkles :size="17" /></div>
          <div class="stat-main"><div class="stat-num">{{ avgMastery }}<small> ★</small></div><div class="stat-label">错题平均掌握度</div></div>
          <div class="stat-sub">越复习越熟练</div>
        </div>
      </section>

      <div class="home-cols">
        <div class="col-main">
          <!-- Today review list -->
          <section class="panel card">
            <div class="panel-head">
              <div class="ph-title"><span class="ph-ico amber"><CalendarClock :size="15" /></span><h3>今日复习</h3><span class="ph-badge" v-if="dueCount">{{ dueCount }} 题到期</span></div>
              <button class="link-btn" @click="setView('review')">查看复习计划 <ArrowRight :size="13" /></button>
            </div>
            <div v-if="dueMistakes.length" class="due-list">
              <button v-for="m in dueMistakes.slice(0, 4)" :key="m.id" class="due-item" @click="openDetail(m)">
                <span class="due-subject" :style="{ '--sc': SUBJECT_COLORS[m.subject] || SUBJECT_COLORS['其他'] }">{{ m.subject || '其他' }}</span>
                <span class="due-main">
                  <span class="due-title"><MathText :text="m.title || '未命名错题'" /></span>
                  <span class="due-meta">{{ m.chapter || '未分类' }} · 已错 {{ m.errorCount || 1 }} 次<template v-if="m.consecutiveWrong >= 2"> · <b class="pink">连续错 {{ m.consecutiveWrong }} 次</b></template></span>
                </span>
                <span class="due-diff" :class="diffTone(m)">{{ diffLabel(m) }}</span>
                <ChevronRight :size="14" class="due-arrow" />
              </button>
            </div>
            <div v-else class="panel-empty small"><CircleCheck :size="18" /><span>今天到期的错题已经全部复习完了，去整理一篇新笔记吧。</span></div>
            <button v-if="dueMistakes.length" class="btn primary review-cta" @click="startReview()"><Brain :size="15" />按 FSRS 计划开始复习</button>
          </section>

          <!-- Recent notes -->
          <section class="panel card">
            <div class="panel-head">
              <div class="ph-title"><span class="ph-ico accent"><History :size="15" /></span><h3>最近使用</h3></div>
              <button class="link-btn" @click="goAllNotes">全部笔记 <ArrowRight :size="13" /></button>
            </div>
            <div class="recent-grid">
              <button v-for="n in recentNotes" :key="n.id" class="recent-card" @click="selectNote(n.id)">
                <div class="rc-top">
                  <span class="rc-dot" :style="{ background: SUBJECT_COLORS[n.subject] || SUBJECT_COLORS['其他'] }"></span>
                  <span class="rc-subject">{{ n.subject || '其他' }}</span>
                  <Star v-if="n.favorite" :size="12" class="rc-star" fill="currentColor" />
                </div>
                <div class="rc-title"><MathText :text="n.title || '未命名笔记'" :break-lines="false" /></div>
                <div class="rc-preview"><MathText :text="n.preview || '还没有正文内容'" /></div>
                <div class="rc-foot"><span>{{ n.wordCount || 0 }} 字</span><span>{{ relDate(n.updatedAt) }}</span></div>
              </button>
            </div>
          </section>
        </div>

        <div class="col-side">
          <!-- Pet reminder -->
          <section class="pet-card card-glass">
            <div class="pet-moon"><MoonStar :size="26" /></div>
            <div class="pet-name">星月提醒</div>
            <p class="pet-msg">{{ reminder || '今天没有到期的错题，可以自由整理新知识，或者把之前的笔记再读一遍。' }}</p>
            <div class="pet-actions">
              <button v-if="dueCount" class="btn primary sm" @click="startReview()"><Brain :size="13" />去复习</button>
              <button class="btn sm" @click="setView('mistakes')"><NotebookPen :size="13" />错题本</button>
            </div>
            <div class="pet-note">桌宠保留在工作区之外，不会遮挡笔记；提醒会同步到桌面</div>
          </section>

          <!-- Subject progress -->
          <section class="panel card">
            <div class="panel-head">
              <div class="ph-title"><span class="ph-ico mint"><ChartPie :size="15" /></span><h3>学科分布</h3></div>
              <span class="faint small">{{ activeNotes.length }} 篇笔记</span>
            </div>
            <div class="subj-list">
              <button v-for="s in subjectRows" :key="s.name" class="subj-row" @click="filterSubject(s.name)">
                <span class="subj-name"><i :style="{ background: s.color }"></i>{{ s.name }}</span>
                <span class="subj-bar"><span class="subj-fill" :style="{ width: s.pct + '%', background: s.color }"></span></span>
                <span class="subj-val">{{ s.count }} 篇</span>
                <span class="subj-due" :class="{ on: s.due > 0 }">{{ s.due ? s.due + ' 待复习' : '已清空' }}</span>
              </button>
              <div v-if="!subjectRows.length" class="panel-empty small"><span>还没有学科笔记</span></div>
            </div>
          </section>

          <!-- Quick actions -->
          <section class="quick-grid">
            <button class="quick card" @click="doCapture"><span class="qi"><ScanLine :size="17" /></span><span><b>截图收集</b><small>{{ state.settings.shortcuts.capture }} 框选屏幕，多张合并</small></span></button>
            <button class="quick card" @click="importFilesAsNote"><span class="qi mint"><FolderInput :size="17" /></span><span><b>导入资料</b><small>图片 OCR · 文本自动整理</small></span></button>
            <button class="quick card" @click="newNote()"><span class="qi amber"><PenLine :size="17" /></span><span><b>新建笔记</b><small>连续文档，/ 唤出卡片</small></span></button>
            <button class="quick card" @click="openNewCanvas"><span class="qi blue"><PenTool :size="17" /></span><span><b>手写画板</b><small>无限画布 · 批注题目</small></span></button>
            <button class="quick card" data-testid="home-study-mini" @click="openStudyMini(false)"><span class="qi mint"><Timer :size="17" /></span><span><b>学习小窗</b><small>悬浮计时 · 分类与 7 日趋势</small></span></button>
            <button class="quick card" data-testid="home-board-mini" @click="openBoardMini"><span class="qi amber"><PenTool :size="17" /></span><span><b>画板小窗</b><small>浮在笔记上随时演算，自动存为笔记</small></span></button>
          </section>
        </div>
      </div>
      <div style="height: 26px"></div>
    </div>
  </div>
</template>

<script setup>
import { computed } from 'vue'
import {
  CalendarDays, Brain, BookOpen, Plus, Clock3, NotebookPen, Layers, Sparkles, CalendarClock, ArrowRight, ChevronRight,
  CircleCheck, History, Star, MoonStar, ChartPie, ScanLine, FolderInput, PenLine, PenTool, Timer, Flame, FileText
} from 'lucide-vue-next'
import {
  state, activeNotes, dueMistakes, dueCount, hardDueCount, current, newNote, selectNote, startReview, setView, filterSubject,
  openMistakeModal, openNewCanvas, importFilesAsNote, toast, openStudyMini, openCanvasMini,
  reviewedToday as reviewedTodayLog, reviewStreakDays, openDocument, subjectList, subjectColors
} from '../store.js'
import { buildStudyModel, continuousRange } from '../lib/studyTime.js'
import { SUBJECTS, SUBJECT_COLORS } from '../lib/doc.js'
import MathText from './MathText.vue'
import { reminderMessage } from '../lib/fsrs.js'
import { call, isHost } from '../lib/bridge.js'

const RING_C = 2 * Math.PI * 50
const now = new Date()
const hour = now.getHours()
const greeting = hour < 5 ? '夜深了' : hour < 11 ? '早上好' : hour < 14 ? '中午好' : hour < 18 ? '下午好' : '晚上好'
const weekdays = ['星期日', '星期一', '星期二', '星期三', '星期四', '星期五', '星期六']
const weekday = weekdays[now.getDay()]
const dateText = `${now.getMonth() + 1} 月 ${now.getDate()} 日`

const study = computed(() => state.study || {})
const todayDuration = computed(() => fmtDur(study.value.todaySeconds || 0))
const homeSpark = computed(() => {
  const m = buildStudyModel(study.value, new Date())
  const rows = continuousRange(m, 7, new Date())
  const max = Math.max(...rows.map(r => r.total), 1)
  return rows.map(r => ({ date: r.date, h: r.total ? Math.max(12, Math.round(r.total / max * 100)) : 6, today: r.date === m.todayStr }))
})
function openBoardMini() { openCanvasMini({ title: '画板小窗', mode: 'handwriting', origin: 'home' }) }
const totalDuration = computed(() => fmtDur(study.value.totalSeconds || 0))
function fmtDur(sec) {
  sec = Math.max(0, Math.round(sec || 0))
  const h = Math.floor(sec / 3600), m = Math.round((sec % 3600) / 60)
  if (h > 0) return `${h} 小时 ${m} 分`
  return `${Math.max(1, m)} 分钟`.replace('0 分钟', '不到 1 分钟')
}
const heroText = computed(() => {
  const learn = study.value.topCategory ? `之前的主要学习场景是「${study.value.topCategory}」。` : ''
  const tail = dueCount.value ? `今天还有 ${dueCount.value} 道到期错题，先用 10 分钟把最薄弱的知识点过一遍吧。` : '今日错题已清空，适合把最近的笔记再整理成知识卡片。'
  return `${learn}${tail}`
})
const reviewedToday = computed(() => reviewedTodayLog.value)
const ringPct = computed(() => {
  const total = dueCount.value + reviewedToday.value
  return total ? Math.round(reviewedToday.value / total * 100) : (state.mistakes.length ? 100 : 0)
})
const ringOffset = computed(() => RING_C * (1 - ringPct.value / 100))

const totalCards = computed(() => {
  let count = 0
  const walk = node => { if (!node) return; if (node.type === 'studyCard') { count++; (node.content || []).forEach(walk) } else if (node.content) node.content.forEach(walk) }
  for (const n of activeNotes.value) walk(n.doc)
  return count
})
const avgMastery = computed(() => {
  const ms = state.mistakes
  if (!ms.length) return '0.0'
  const avg = ms.reduce((a, m) => a + (m.masteryStars || 1), 0) / ms.length
  return avg.toFixed(1)
})
const recentNotes = computed(() => [...activeNotes.value].sort((a, b) => String(b.updatedAt).localeCompare(String(a.updatedAt))).slice(0, 4))
const reminder = computed(() => reminderMessage(state.mistakes))
const subjectRows = computed(() => {
  const names = subjectList.value.map(s => s.name)
  for (const n of activeNotes.value) { const s = n.subject || '其他'; if (!names.includes(s)) names.push(s) }
  for (const m of dueMistakes.value) { const s = m.subject || '其他'; if (!names.includes(s)) names.push(s) }
  const rows = names.map(name => {
    const count = activeNotes.value.filter(n => (n.subject || '其他') === name).length
    const due = dueMistakes.value.filter(m => (m.subject || '其他') === name).length
    return { name, count, due, color: subjectColors.value[name] || SUBJECT_COLORS[name] || '#b4a1ff' }
  }).filter(s => s.count > 0 || s.due > 0).sort((a, b) => (b.count + b.due) - (a.count + a.due))
  const max = Math.max(1, ...rows.map(r => r.count))
  return rows.map(r => ({ ...r, pct: Math.max(6, Math.round(r.count / max * 100)) }))
})

function diffLabel(m) { const s = m.masteryStars || 1; return s <= 2 ? '较难' : s === 3 ? '中等' : '熟练' }
function diffTone(m) { const s = m.masteryStars || 1; return s <= 2 ? 'hard' : s === 3 ? 'mid' : 'easy' }
function relDate(s) {
  if (!s) return ''
  const d = new Date(String(s).replace(' ', 'T')); const now2 = new Date()
  const dd = new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime()
  const day0 = new Date(now2.getFullYear(), now2.getMonth(), now2.getDate()).getTime()
  if (dd === day0) return '今天'
  if (dd === day0 - 86400000) return '昨天'
  return `${d.getMonth() + 1} 月 ${d.getDate()} 日`
}
function continueLast() {
  if (current.value) selectNote(current.value.id)
  else if (activeNotes.value.length) selectNote(activeNotes.value[0].id)
  else newNote()
}
const lastDoc = computed(() => (state.documents || []).find(d => d.id === state.lastDocId) || null)
function continueDoc() { if (lastDoc.value) openDocument(lastDoc.value.id) }
function goAllNotes() { state.nav.view = 'notes'; state.nav.recent = false }
function openDetail(m) { setView('mistakes') ; setTimeout(() => openMistakeModal(m), 0) }
async function doCapture() {
  if (!isHost) { toast('预览模式：在桌面版按 ' + state.settings.shortcuts.capture + ' 即可框选屏幕', 'info'); return }
  try { await call('requestCapture') } catch (e) { toast('无法唤起截图：' + (e.message || e), 'error') }
}
</script>

<style scoped>
.home-scroll { flex: 1; overflow-y: auto; padding: 22px 28px 0; }
.home { max-width: 1180px; margin: 0 auto; }
.hero { position: relative; display: flex; align-items: center; justify-content: space-between; gap: 24px; padding: 26px 30px; border-radius: 22px; overflow: hidden; margin-bottom: 14px; }
.hero-stars { position: absolute; inset: 0; background-image: radial-gradient(1.2px 1.2px at 12% 22%, rgba(255,255,255,.55), transparent), radial-gradient(1px 1px at 28% 72%, rgba(180,161,255,.6), transparent), radial-gradient(1.6px 1.6px at 46% 18%, rgba(255,255,255,.35), transparent), radial-gradient(1px 1px at 62% 80%, rgba(102,217,183,.45), transparent), radial-gradient(1.4px 1.4px at 78% 26%, rgba(255,255,255,.4), transparent), radial-gradient(1px 1px at 90% 66%, rgba(180,161,255,.55), transparent), radial-gradient(circle at 78% 48%, rgba(146,124,255,.22), transparent 46%); pointer-events: none; }
.hero-left { position: relative; z-index: 1; min-width: 0; }
.hero-date { display: inline-flex; align-items: center; gap: 5px; font-size: 11.5px; color: var(--muted); padding: 4px 9px; border-radius: 99px; background: var(--field); border: 1px solid var(--line); margin-bottom: 11px; }
.hero h1 { margin: 0 0 7px; font-size: 27px; line-height: 1.3; font-weight: 800; color: var(--text); letter-spacing: -0.02em; }
.hero h1 span { background: linear-gradient(100deg, var(--accent), var(--mint)); -webkit-background-clip: text; background-clip: text; color: transparent; }
.hero p { margin: 0 0 16px; max-width: 560px; font-size: 13px; line-height: 1.75; color: var(--muted); }
.hero-actions { display: flex; flex-wrap: wrap; gap: 8px; }
.hero-right { position: relative; z-index: 1; display: flex; align-items: center; gap: 14px; flex-shrink: 0; }
.ring-wrap { position: relative; width: 132px; height: 132px; }
.ring { width: 100%; height: 100%; transform: rotate(-90deg); }
.ring-bg { fill: none; stroke: var(--field); stroke-width: 8; }
.ring-fg { fill: none; stroke: url(#ringGrad); stroke-width: 8; stroke-linecap: round; transition: stroke-dashoffset 600ms var(--ease); filter: drop-shadow(0 0 6px rgba(180, 161, 255, .45)); }
.ring-center { position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 1px; }
.ring-num { font-size: 30px; font-weight: 800; color: var(--text); line-height: 1; font-variant-numeric: tabular-nums; }
.ring-cap { font-size: 10px; color: var(--faint); }
.ring-side { display: flex; flex-direction: column; gap: 6px; }
.rs-item { display: flex; align-items: center; justify-content: space-between; gap: 16px; min-width: 134px; padding: 6px 9px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); font-size: 11px; color: var(--muted); }
.rs-item b { color: var(--text); font-size: 12px; font-weight: 700; }
.rs-item b.pink { color: var(--pink); }

.stats-row { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 10px; margin-bottom: 14px; }
.stat { display: flex; align-items: center; gap: 10px; padding: 13px 14px; border-radius: 15px; flex-wrap: wrap; }
.stat-ico { width: 36px; height: 36px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; }
.stat-ico.accent { background: var(--accent-soft); color: var(--accent); }
.stat-ico.mint { background: var(--mint-soft); color: var(--mint); }
.stat-ico.amber { background: var(--amber-soft); color: var(--amber); }
.stat-ico.blue { background: var(--blue-soft); color: var(--blue); }
.stat-main { min-width: 0; }
.stat-num { font-size: 18px; font-weight: 800; color: var(--text); line-height: 1.2; font-variant-numeric: tabular-nums; white-space: nowrap; }
.stat-num small { font-size: 11px; font-weight: 500; color: var(--faint); }
.stat-label { font-size: 11px; color: var(--muted); margin-top: 2px; }
.stat-sub { width: 100%; font-size: 10.5px; color: var(--faint); padding-left: 46px; margin-top: -6px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

.home-cols { display: grid; grid-template-columns: minmax(0, 1.55fr) minmax(280px, 1fr); gap: 14px; align-items: start; }
.col-main, .col-side { display: flex; flex-direction: column; gap: 14px; min-width: 0; }
.panel { padding: 15px 16px 16px; border-radius: 17px; }
.panel-head { display: flex; align-items: center; justify-content: space-between; gap: 10px; margin-bottom: 11px; }
.ph-title { display: flex; align-items: center; gap: 8px; min-width: 0; }
.ph-title h3 { margin: 0; font-size: 14px; font-weight: 750; color: var(--text); }
.ph-ico { width: 27px; height: 27px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; }
.ph-ico.amber { background: var(--amber-soft); color: var(--amber); }
.ph-ico.accent { background: var(--accent-soft); color: var(--accent); }
.ph-ico.mint { background: var(--mint-soft); color: var(--mint); }
.ph-badge { font-size: 10.5px; padding: 2px 7px; border-radius: 99px; background: var(--amber-soft); color: var(--amber); font-weight: 700; white-space: nowrap; }
.link-btn { display: inline-flex; align-items: center; gap: 3px; font-size: 11.5px; color: var(--muted); padding: 4px 6px; border-radius: 6px; white-space: nowrap; transition: all var(--t-fast); }
.link-btn:hover { color: var(--accent); background: var(--accent-soft); }
.faint.small { font-size: 11px; color: var(--faint); }

.due-list { display: flex; flex-direction: column; gap: 4px; }
.due-item { display: flex; align-items: center; gap: 9px; width: 100%; padding: 8px 8px; border-radius: 11px; text-align: left; transition: background var(--t-fast), transform var(--t-fast); }
.due-item:hover { background: var(--field); transform: translateX(2px); }
.due-subject { flex-shrink: 0; height: 21px; padding: 0 7px; border-radius: 6px; display: inline-flex; align-items: center; font-size: 10.5px; font-weight: 700; color: var(--sc, var(--accent)); background: color-mix(in srgb, var(--sc, #b4a1ff) 14%, transparent); }
.due-main { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
.due-title { font-size: 13px; font-weight: 600; color: var(--text); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.due-meta { font-size: 10.5px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.due-meta b.pink { color: var(--pink); font-weight: 600; }
.due-diff { flex-shrink: 0; font-size: 10px; font-weight: 700; padding: 2px 7px; border-radius: 99px; }
.due-diff.hard { background: var(--pink-soft); color: var(--pink); }
.due-diff.mid { background: var(--amber-soft); color: var(--amber); }
.due-diff.easy { background: var(--mint-soft); color: var(--mint); }
.due-arrow { color: var(--faint); flex-shrink: 0; opacity: .5; }
.review-cta { width: 100%; justify-content: center; margin-top: 11px; height: 36px; }
.panel-empty { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 7px; padding: 24px 12px; color: var(--faint); font-size: 12px; text-align: center; }
.panel-empty.small { flex-direction: row; padding: 12px 8px; font-size: 11.5px; }
.panel-empty.small :deep(svg) { color: var(--mint); flex-shrink: 0; }

.recent-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 8px; }
.recent-card { display: flex; flex-direction: column; align-items: flex-start; text-align: left; padding: 11px 12px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); transition: all var(--t-fast); min-width: 0; }
.recent-card:hover { transform: translateY(-2px); border-color: var(--line-strong); box-shadow: var(--shadow); background: var(--card-2); }
.rc-top { display: flex; align-items: center; gap: 5px; margin-bottom: 6px; width: 100%; }
.rc-dot { width: 6px; height: 6px; border-radius: 50%; }
.rc-subject { font-size: 10.5px; color: var(--muted); font-weight: 600; }
.rc-star { margin-left: auto; color: var(--amber); }
.rc-title { font-size: 13px; font-weight: 700; color: var(--text); margin-bottom: 4px; line-height: 1.4; display: -webkit-box; -webkit-line-clamp: 1; -webkit-box-orient: vertical; overflow: hidden; width: 100%; }
.rc-preview { font-size: 11px; line-height: 1.55; color: var(--faint); display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; margin-bottom: 8px; width: 100%; min-height: 34px; }
.rc-foot { display: flex; justify-content: space-between; width: 100%; font-size: 10px; color: var(--faint); }

.pet-card { position: relative; padding: 18px 18px 14px; border-radius: 17px; text-align: center; overflow: hidden; }
.pet-card::after { content: ''; position: absolute; width: 170px; height: 170px; border-radius: 50%; background: radial-gradient(circle, rgba(180, 161, 255, .22), transparent 68%); top: -70px; right: -50px; pointer-events: none; }
.pet-moon { width: 50px; height: 50px; margin: 0 auto 8px; border-radius: 17px; display: flex; align-items: center; justify-content: center; color: var(--accent); background: linear-gradient(145deg, var(--card), var(--field)); border: 1px solid var(--line-strong); box-shadow: var(--shadow); position: relative; z-index: 1; }
.pet-name { font-size: 12px; font-weight: 700; color: var(--accent); letter-spacing: .04em; margin-bottom: 5px; }
.pet-msg { margin: 0 0 11px; font-size: 12.5px; line-height: 1.72; color: var(--text-2); position: relative; z-index: 1; }
.pet-actions { display: flex; justify-content: center; gap: 6px; position: relative; z-index: 1; }
.pet-note { margin-top: 10px; font-size: 10px; color: var(--faint); line-height: 1.5; position: relative; z-index: 1; }

.subj-list { display: flex; flex-direction: column; gap: 6px; }
.subj-row { display: flex; align-items: center; gap: 8px; width: 100%; padding: 5px 4px; border-radius: 8px; text-align: left; transition: background var(--t-fast); }
.subj-row:hover { background: var(--field); }
.subj-name { width: 54px; flex-shrink: 0; display: inline-flex; align-items: center; gap: 5px; font-size: 12px; color: var(--text-2); font-weight: 600; }
.subj-name i { width: 6px; height: 6px; border-radius: 50%; flex-shrink: 0; }
.subj-bar { flex: 1; height: 5px; border-radius: 99px; background: var(--field); overflow: hidden; min-width: 30px; }
.subj-fill { display: block; height: 100%; border-radius: 99px; opacity: .85; }
.subj-val { width: 32px; text-align: right; font-size: 11px; color: var(--muted); flex-shrink: 0; font-variant-numeric: tabular-nums; }
.subj-due { width: 52px; text-align: right; font-size: 10px; color: var(--faint); flex-shrink: 0; white-space: nowrap; }
.subj-due.on { color: var(--amber); font-weight: 600; }

.quick-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
.quick { display: flex; align-items: center; gap: 9px; padding: 11px 11px; border-radius: 13px; text-align: left; transition: all var(--t-fast); min-width: 0; }
.quick:hover { transform: translateY(-2px); border-color: var(--line-strong); box-shadow: var(--shadow); }
.qi { width: 32px; height: 32px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); flex-shrink: 0; }
.qi.mint { background: var(--mint-soft); color: var(--mint); }
.qi.amber { background: var(--amber-soft); color: var(--amber); }
.qi.blue { background: var(--blue-soft); color: var(--blue); }
.quick b { display: block; font-size: 12px; color: var(--text); font-weight: 650; margin-bottom: 2px; white-space: nowrap; }
.quick small { display: block; font-size: 10px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 130px; }

@media (max-width: 1120px) {
  .stats-row { grid-template-columns: repeat(2, minmax(0, 1fr)); }
  .home-cols { grid-template-columns: 1fr; }
  .col-side { display: grid; grid-template-columns: 1fr 1fr; align-items: start; }
  .quick-grid { grid-column: 1 / -1; grid-template-columns: repeat(4, 1fr); }
}
@media (max-width: 820px) {
  .home-scroll { padding: 14px 14px 0; }
  .hero { flex-direction: column; align-items: flex-start; padding: 20px; }
  .hero-right { width: 100%; justify-content: flex-start; flex-wrap: wrap; }
  .hero h1 { font-size: 22px; }
  .recent-grid { grid-template-columns: 1fr; }
  .col-side { grid-template-columns: 1fr; }
  .quick-grid { grid-template-columns: 1fr 1fr; }
  .stat-sub { display: none; }
}

/* V10.9-M 首页学习时长卡快捷联动 */
.stat-click { cursor: pointer; transition: transform 180ms var(--ease), border-color 180ms, background 180ms; position: relative; }
.stat-click:hover { transform: translateY(-2px); border-color: var(--line-strong); background: var(--card-hover); }
.stat-spark { margin-left: auto; display: flex; align-items: flex-end; gap: 2px; height: 24px; width: 34px; flex-shrink: 0; }
.stat-spark i { flex: 1; min-width: 3px; border-radius: 2px 2px 1px 1px; opacity: .72; }
.stat-click:hover .stat-spark i { opacity: 1; }
.stat-link { color: var(--accent); font-weight: 650; }
</style>