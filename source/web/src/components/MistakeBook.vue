<template>
  <div ref="mbScrollEl" class="mb-scroll" @scroll.passive="onMbScroll">
    <div class="mb">
      <div class="mb-head">
        <div>
          <h1><span class="head-orb"><NotebookPen :size="19" /></span>错题本</h1>
          <p>把每一次做错都变成可复习的资产 · 今日已复习 {{ reviewedToday }} / {{ dailyLimit }} 题 · 连续复习 {{ reviewStreakDays }} 天 · 支持按学科专攻、暂停、置顶与单题突破</p>
        </div>
        <div class="mb-head-actions">
          <button class="btn" @click="openMistakeModal()"><Plus :size="14" />添加错题</button>
          <button class="btn" :disabled="!state.mistakes.length" @click="startReview({ all: true })"><Layers :size="14" />复习全部</button>
          <button class="btn primary" :disabled="!dueCount" @click="startReview()"><Brain :size="14" />{{ dueCount ? `开始复习 · ${dueCount} 题到期` : '今日已清空' }}</button>
        </div>
      </div>

      <div class="mb-stats">
        <div class="mb-stat card"><span class="ms-ico accent"><BookMarked :size="16" /></span><div><b>{{ state.mistakes.length }}</b><small>错题总数</small></div></div>
        <div class="mb-stat card"><span class="ms-ico amber"><CalendarClock :size="16" /></span><div><b>{{ dueCount }}</b><small>今日到期</small></div></div>
        <div class="mb-stat card"><span class="ms-ico pink"><Flame :size="16" /></span><div><b>{{ hardDueCount }}</b><small>薄弱 / 顽固错题</small></div></div>
        <div class="mb-stat card"><span class="ms-ico mint"><BadgeCheck :size="16" /></span><div><b>{{ masteredCount }}</b><small>已熟练掌握</small></div></div>
      </div>

      <div class="mb-toolbar">
        <div class="mb-subjects">
          <button :class="{ active: subj === '全部' }" @click="subj = '全部'">全部 <span>{{ state.mistakes.length }}</span></button>
          <button v-for="s in subjectList" :key="s" :class="{ active: subj === s }" @click="subj = s"><i :style="{ background: subjColor(s) }"></i>{{ s }} <span>{{ state.mistakes.filter(m => (m.subject || '其他') === s).length }}</span></button>
        </div>
        <div class="mb-filters">
          <div class="mb-seg">
            <button v-for="f in STATUS" :key="f.id" :class="{ active: status === f.id }" @click="status = f.id">{{ f.label }}</button>
          </div>
          <div class="select-wrap">
            <select v-model="sortBy" class="field sm"><option value="due">到期优先</option><option value="priority">优先级最高</option><option value="errors">错误最多</option><option value="recent">最近添加</option><option value="hard">掌握度最低</option></select>
            <ChevronDown :size="12" />
          </div>
          <div class="mb-search field sm"><Search :size="13" /><input v-model="keyword" placeholder="搜索题目、章节、错因…" spellcheck="false" /></div>
        </div>
      </div>

      <div v-if="rows.length" class="mb-list">
        <article v-for="m in rows" :key="m.id" class="m-card card" :class="{ due: isDue(m) && !m.suspended, hard: ((m.consecutiveWrong || 0) >= 2 || isLeech(m)) && !m.suspended, paused: m.suspended, pinned: m.pinned }" @contextmenu.prevent.stop="onCardMenu($event, m)">
          <div class="mc-bar" :style="{ background: subjColor(m.subject || '其他') }"></div>
          <div v-if="m.image" class="mc-thumb" :class="{ annotated: (m.annotationPages || []).length }" title="点击预览原图与手写批注" data-testid="mistake-thumb" @click.stop="previewImage(m)">
            <img :src="assetUrl(m.image)" alt="题目截图" />
            <span v-if="(m.annotationPages || []).length" class="mc-anno-badge"><PenTool :size="10" />已批注 {{ m.annotationPages.length }} 页</span>
            <div class="mc-thumb-actions" @click.stop>
              <button title="在画板小窗中批注（原图保留不变）" data-testid="mistake-mini-annotate" @click="annotate(m, true)"><Minimize2 :size="11" />小窗批注</button>
              <button title="全屏批注" data-testid="mistake-full-annotate" @click="annotate(m, false)"><PenTool :size="11" />全屏</button>
            </div>
          </div>
          <div class="mc-main">
            <div class="mc-top">
              <span class="mc-subject" :style="{ '--sc': subjColor(m.subject || '其他') }">{{ m.subject || '其他' }}</span>
              <span class="mc-chapter">{{ m.chapter || '未分类' }}</span>
              <span v-if="m.suspended" class="mc-paused-tag"><PauseCircle :size="11" /> 已暂停</span>
              <span v-else-if="isDue(m)" class="mc-due-tag"><Clock3 :size="11" /> {{ overdueText(m) }}</span>
              <span v-else class="mc-future"><CalendarClock :size="11" /> {{ formatDueDate(m.dueAt) }}复习</span>
              <span v-if="!m.suspended && isLeech(m)" class="mc-leech-tag"><Flame :size="11" /> 顽固错题</span>
              <span v-else-if="!m.suspended && (m.consecutiveWrong || 0) >= 2" class="mc-hard-tag"><Flame :size="11" /> 连续错 {{ m.consecutiveWrong }} 次</span>
              <span v-if="m.pinned" class="mc-pin-tag"><Pin :size="10" /> 已置顶</span>
              <span class="mc-priority" title="复习优先级评分">优先级 {{ priorityOf(m) }}</span>
              <span class="mc-time">{{ relDate(m.updatedAt || m.createdAt) }}</span>
            </div>
            <h3
              class="mc-title"
              role="button"
              tabindex="0"
              :aria-label="'打开错题：' + (m.title || '未命名错题')"
              @click="openMistakeModal(m)"
              @keydown.enter="openMistakeModal(m)"
              @keydown.space.prevent="openMistakeModal(m)"
            ><MathText :text="m.title || '未命名错题'" /></h3>
            <p class="mc-question"><MathText :text="m.question || '（没有题目文字）'" /></p>
            <div class="mc-answers">
              <span class="ans-chip wrong"><b>我的答案</b><MathText :text="m.myAnswer || '—'" /></span>
              <span class="ans-chip right"><b>正确答案</b><MathText :text="m.correctAnswer || '—'" /></span>
              <span v-if="m.reason" class="mc-reason"><b>错因</b><MathText :text="m.reason" /></span>
            </div>
            <div v-if="(m.annotationPages || []).length" class="mc-anno-row" title="点击在画板小窗中继续批注" @click.stop="annotate(m, true)">
              <div v-for="(pg, i) in m.annotationPages.slice(0, 2)" :key="pg.id || i" class="mc-anno-page"><CanvasPreview :page="pg" /></div>
              <span class="mc-anno-note"><PenTool :size="11" />手写批注 {{ m.annotationPages.length }} 页 · 点击小窗继续编辑<small>原图与批注分开保存</small></span>
            </div>
          </div>
          <div class="mc-side">
            <div class="mc-stars" :title="'掌握度 ' + (m.masteryStars || 1) + ' 星'">
              <Star v-for="i in 5" :key="i" :size="12" :fill="i <= (m.masteryStars || 1) ? 'currentColor' : 'none'" :class="{ on: i <= (m.masteryStars || 1) }" />
            </div>
            <div class="mc-nums">
              <span>错 <b>{{ m.errorCount || 1 }}</b> 次</span>
              <span>刷 <b>{{ m.reps || 0 }}</b> 轮</span>
            </div>
            <div class="mc-mastery-line" :class="{ leech: isLeech(m) }">{{ masteryLabel(m) }} · {{ m.masteryStars || 1 }}★</div>
            <div class="mc-actions">
              <button class="btn sm primary" :disabled="!!m.suspended" :title="m.suspended ? '该题已暂停，恢复后可复习' : '单题突破：立即复习这道题'" @click="startReview({ ids: [m.id] })"><Brain :size="12" />复习</button>
              <button v-if="m.image" class="btn sm" data-testid="mistake-annotate" title="用画板小窗批注题目截图" @click="annotate(m, true)"><PenTool :size="12" />批注</button>
              <button class="btn sm" @click="openMistakeModal(m)"><Edit3 :size="12" />编辑</button>
              <button v-if="m.noteId" class="btn sm ghost" title="打开来源笔记" @click="openNote(m)"><FileText :size="12" />笔记</button>
            </div>
            <div class="mc-actions mc-actions-secondary">
              <button class="btn sm ghost" :class="{ on: m.pinned }" data-testid="mistake-pin" :title="m.pinned ? '取消置顶' : '置顶后每次复习优先安排'" @click="togglePinMistake(m.id)"><Pin :size="11" />{{ m.pinned ? '已置顶' : '置顶' }}</button>
              <button class="btn sm ghost" data-testid="mistake-suspend" :title="m.suspended ? '恢复到每日复习队列' : '暂停：不再进入每日复习，保留全部记录'" @click="suspendMistake(m.id, !m.suspended)"><component :is="m.suspended ? PlayCircle : PauseCircle" :size="11" />{{ m.suspended ? '恢复复习' : '暂停' }}</button>
            </div>
          </div>
        </article>
      </div>

      <div v-else class="mb-empty">
        <div class="mbe-orb"><NotebookPen :size="26" /></div>
        <h3>{{ state.mistakes.length ? '没有符合筛选条件的错题' : '错题本还是空的' }}</h3>
        <p>{{ state.mistakes.length ? '试试切换学科或清除搜索关键词。' : '做题时遇到卡壳的地方，截图或在笔记原题卡片上点“错题”，就会自动收录到这里。' }}</p>
        <div class="mbe-actions">
          <button v-if="state.mistakes.length" class="btn" @click="resetFilters"><X :size="14" />清除筛选</button>
          <button class="btn primary" @click="openMistakeModal()"><Plus :size="14" />手动添加错题</button>
        </div>
      </div>
    </div>
  </div>
</template>

<script setup>
import { ref, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import {
  NotebookPen, Plus, Layers, Brain, BookMarked, CalendarClock, Flame, BadgeCheck, ChevronDown, Search, Clock3, Star, Edit3, FileText, X, PenTool, Minimize2, Pin, PlayCircle, PauseCircle,
  Copy, Sparkles, RotateCcw, Trash2
} from 'lucide-vue-next'
import {
  state, dueCount, hardDueCount, openMistakeModal, startReview, selectNote, toast, openMistakeCanvas, openImagePreview,
  suspendMistake, togglePinMistake, reviewSummary, reviewedToday, reviewStreakDays,
  copyText, askAiAboutMistake, resetMistakeProgress, deleteMistake, confirmDialog,
  subjectList as allSubjects, subjectColors
} from '../store.js'
import { SUBJECTS, SUBJECT_COLORS } from '../lib/doc.js'
import { isDue, formatDueDate } from '../lib/fsrs.js'
import { isLeech, priorityScore, masteryLabel, daysOverdue } from '../lib/review.js'
import { assetUrl } from '../lib/bridge.js'
import { loadMemory, saveMemory } from '../lib/memory.js'
import { openContextMenu } from '../lib/contextMenu.js'
import MathText from './MathText.vue'
import CanvasPreview from './CanvasPreview.vue'

const STATUS = [
  { id: 'all', label: '全部' }, { id: 'due', label: '已到期' }, { id: 'hard', label: '薄弱/顽固' }, { id: 'mastered', label: '已掌握' }, { id: 'paused', label: '已暂停' }
]
const subj = ref('全部')
const status = ref('all')
const sortBy = ref('due')
const keyword = ref('')
// V11.0.9：错题本筛选 / 排序 / 搜索词与滚动位置记忆
const mbScrollEl = ref(null)
let mbScrollTimer = null
let mbMemReady = false
let mbScrollSaved = 0
const MB_SORTS = ['due', 'priority', 'errors', 'recent', 'hard']
function saveMbMemory() {
  if (!mbMemReady) return
  const scrollTop = mbScrollEl.value ? Math.max(0, Math.round(mbScrollEl.value.scrollTop)) : mbScrollSaved
  mbScrollSaved = scrollTop
  saveMemory('panel:mistakes', { v: 1, subj: subj.value, status: status.value, sortBy: sortBy.value, keyword: keyword.value, scrollTop })
}
function onMbScroll() {
  if (!mbMemReady) return
  mbScrollSaved = mbScrollEl.value ? Math.max(0, Math.round(mbScrollEl.value.scrollTop)) : 0
  if (mbScrollTimer) clearTimeout(mbScrollTimer)
  mbScrollTimer = setTimeout(() => { mbScrollTimer = null; saveMbMemory() }, 160)
}
function flushMbMemory() {
  if (mbScrollTimer) { clearTimeout(mbScrollTimer); mbScrollTimer = null }
  saveMbMemory()
}
watch([subj, status, sortBy, keyword], () => saveMbMemory())
onMounted(() => {
  const saved = loadMemory('panel:mistakes', null)
  if (saved && typeof saved === 'object') {
    if (typeof saved.subj === 'string' && (saved.subj === '全部' || allSubjects.value.some(x => x.name === saved.subj) || subjectList.value.includes(saved.subj))) subj.value = saved.subj
    if (STATUS.some(f => f.id === saved.status)) status.value = saved.status
    if (MB_SORTS.includes(saved.sortBy)) sortBy.value = saved.sortBy
    if (typeof saved.keyword === 'string') keyword.value = saved.keyword
    mbScrollSaved = Math.max(0, Number(saved.scrollTop) || 0)
  }
  nextTick(() => {
    if (mbScrollEl.value) mbScrollEl.value.scrollTop = mbScrollSaved
    mbMemReady = true
  })
  window.addEventListener('pagehide', flushMbMemory)
  window.addEventListener('blur', flushMbMemory)
})
onBeforeUnmount(() => {
  flushMbMemory()
  window.removeEventListener('pagehide', flushMbMemory)
  window.removeEventListener('blur', flushMbMemory)
})

function subjColor(name) {
  return subjectColors.value[name] || SUBJECT_COLORS[name] || SUBJECT_COLORS['其他'] || '#b4a1ff'
}
const subjectList = computed(() => {
  const present = new Set(state.mistakes.map(m => m.subject || '其他'))
  const names = allSubjects.value.map(x => x.name).filter(s => present.has(s))
  for (const s of present) if (s && !names.includes(s)) names.push(s)
  return names
})
const masteredCount = computed(() => state.mistakes.filter(m => (m.masteryStars || 1) >= 4 && !isLeech(m)).length)
const dailyLimit = computed(() => Number(state.settings.dailyReviewLimit) || 20)
function priorityOf(m) { return priorityScore(m, Date.now()) }
function overdueText(m) { const d = Math.floor(daysOverdue(m)); return d >= 1 ? `已逾期 ${d} 天` : '已到期' }

const rows = computed(() => {
  const kw = keyword.value.trim().toLowerCase()
  let list = state.mistakes.filter(m => {
    if (subj.value !== '全部' && (m.subject || '其他') !== subj.value) return false
    if (status.value === 'paused') { if (!m.suspended) return false } else {
      if (m.suspended && status.value !== 'all') return false
      if (status.value === 'due' && !isDue(m)) return false
      if (status.value === 'hard' && !((m.masteryStars || 1) <= 2 || (m.consecutiveWrong || 0) >= 2 || isLeech(m))) return false
      if (status.value === 'mastered' && ((m.masteryStars || 1) < 4 || isLeech(m))) return false
    }
    if (kw) {
      const hay = [m.title, m.question, m.chapter, m.reason, m.subject, m.myAnswer, m.correctAnswer].join(' ').toLowerCase()
      if (!hay.includes(kw)) return false
    }
    return true
  })
  const sorted = [...list]
  if (sortBy.value === 'due') sorted.sort((a, b) => Number(!!a.suspended) - Number(!!b.suspended) || (a.dueAt || 0) - (b.dueAt || 0))
  else if (sortBy.value === 'priority') sorted.sort((a, b) => priorityScore(b) - priorityScore(a))
  else if (sortBy.value === 'errors') sorted.sort((a, b) => (b.errorCount || 0) - (a.errorCount || 0))
  else if (sortBy.value === 'recent') sorted.sort((a, b) => String(b.createdAt || '').localeCompare(String(a.createdAt || '')))
  else if (sortBy.value === 'hard') sorted.sort((a, b) => (a.masteryStars || 1) - (b.masteryStars || 1))
  return sorted
})

function resetFilters() { subj.value = '全部'; status.value = 'all'; keyword.value = ''; sortBy.value = 'due' }
function onCardMenu(e, m) {
  if (!m) return
  const items = [
    { group: '复习与掌握 · ' + (m.subject || '其他') + (m.chapter ? ' · ' + m.chapter : '') },
    { label: m.suspended ? '该题已暂停' : '单题突破复习', desc: m.suspended ? '恢复复习后才能刷这道题' : '立即进入这道题的复习卡片', icon: Brain, disabled: !!m.suspended, action: () => startReview({ ids: [m.id] }) },
    { label: m.pinned ? '取消置顶' : '置顶错题', desc: m.pinned ? '取消后按正常优先级排序' : '每次复习优先安排这道题', icon: Pin, checked: !!m.pinned, action: () => togglePinMistake(m.id) },
    { label: m.suspended ? '恢复复习' : '暂停复习', desc: m.suspended ? '重新加入每日复习队列' : '暂时移出每日队列，保留全部记录', icon: m.suspended ? PlayCircle : PauseCircle, action: () => suspendMistake(m.id, !m.suspended) },
    { label: '编辑错题', desc: '修改题干、答案、错因、掌握度等', icon: Edit3, action: () => openMistakeModal(m) },
    { label: '复制题目与答案', desc: '复制题干、我的答案、正确答案与错因', icon: Copy, action: () => copyText([m.title, m.question, '我的答案：' + (m.myAnswer || '—'), '正确答案：' + (m.correctAnswer || '—'), m.reason ? '错因：' + m.reason : ''].filter(Boolean).join('\n'), { message: '已复制错题内容' }) }
  ]
  if (m.image) {
    items.push({ sep: true })
    items.push({ group: '原图与批注' })
    items.push({ label: '查看原图与手写批注', desc: (m.annotationPages || []).length ? '含 ' + m.annotationPages.length + ' 页批注' : '打开灯箱预览题目截图', icon: FileText, action: () => previewImage(m) })
    items.push({ label: '画板小窗批注', desc: '浮窗批注，原图保留不变', icon: PenTool, action: () => annotate(m, true) })
    items.push({ label: '全屏批注', desc: '进入大画板批注这道题', icon: PenTool, action: () => annotate(m, false) })
  }
  items.push({ sep: true })
  items.push({ group: '关联笔记与 AI' })
  if (m.noteId) items.push({ label: '打开来源笔记', desc: '跳转到收录这道题的笔记', icon: FileText, action: () => openNote(m) })
  items.push({ label: 'AI 完整解析', desc: '关键知识点、正确解法、错因与防错提醒', icon: Sparkles, action: () => askAiAboutMistake(m.id, 'explain') })
  items.push({ label: 'AI 分析反复做错的原因', desc: '梳理错因链、正确思维路径与 2 条防错提醒', icon: Sparkles, action: () => askAiAboutMistake(m.id, 'why') })
  items.push({ label: 'AI 生成同知识点变式题', desc: '给出变式题、答案与解析', icon: Sparkles, action: () => askAiAboutMistake(m.id, 'similar') })
  items.push({ sep: true })
  items.push({ group: '复习记录' })
  items.push({ label: '重置复习进度', desc: '清零错误次数、掌握度与复习历史', icon: RotateCcw, action: async () => { if (await confirmDialog({ title: '重置复习进度', message: '重置这道错题的复习进度？', detail: '题干、答案与批注会保留，错误次数、掌握度与复习历史清零。', confirmText: '重置进度' })) await resetMistakeProgress(m.id) } })
  items.push({ label: '从错题本删除', desc: '移除这道错题及批注，操作不可恢复', icon: Trash2, danger: true, action: async () => { if (await confirmDialog({ title: '删除错题', message: '确定从错题本删除这道错题？此操作不可恢复。', danger: true, confirmText: '删除错题' })) await deleteMistake(m.id) } })
  openContextMenu(e, {
    title: m.title || '未命名错题',
    subtitle: (m.subject || '其他') + (m.chapter ? ' · ' + m.chapter : '') + ' · ' + masteryLabel(m) + ' ' + (m.masteryStars || 1) + '★' + (m.pinned ? ' · 已置顶' : '') + (m.suspended ? ' · 已暂停' : ''),
    icon: NotebookPen, tone: 'amber', width: 318, items
  })
}

function annotate(m, mini = false) { openMistakeCanvas(m, mini) }
function previewImage(m) {
  if (!m.image) return
  const images = [{ rel: m.image, caption: '题目原图' }]
  for (const [i, pg] of (m.annotationPages || []).entries()) images.push({ page: pg, caption: `手写批注 · 第 ${i + 1} 页` })
  openImagePreview({
    title: m.title || '错题图片', images, index: 0,
    actions: [
      { label: '画板小窗批注', kind: 'annotate', primary: true, run: () => openMistakeCanvas(m, true) },
      { label: '全屏批注', kind: 'annotate', run: () => openMistakeCanvas(m, false) }
    ]
  })
}
function openNote(m) {
  if (!m.noteId) return
  if (!state.notes.some(n => n.id === m.noteId)) { toast('来源笔记已不在笔记库中', 'info'); return }
  selectNote(m.noteId)
}
function relDate(s) {
  if (!s) return ''
  const d = new Date(String(s).replace(' ', 'T')); if (isNaN(d.getTime())) return ''
  const diff = (Date.now() - d.getTime()) / 86400000
  if (diff < 1) return '今天'
  if (diff < 2) return '昨天'
  if (diff < 7) return Math.floor(diff) + ' 天前'
  return `${d.getMonth() + 1} 月 ${d.getDate()} 日`
}
</script>

<style scoped>
.mb-scroll { flex: 1; overflow-y: auto; padding: 22px 26px 60px; }
.mb { max-width: 1100px; margin: 0 auto; }
.mb-head { display: flex; align-items: flex-end; justify-content: space-between; gap: 16px; margin-bottom: 16px; flex-wrap: wrap; }
.mb-head h1 { display: flex; align-items: center; gap: 9px; margin: 0 0 6px; font-size: 23px; font-weight: 800; color: var(--text); letter-spacing: -0.01em; }
.head-orb { width: 36px; height: 36px; border-radius: 12px; display: inline-flex; align-items: center; justify-content: center; background: linear-gradient(135deg, var(--accent-soft), var(--mint-soft)); color: var(--accent); border: 1px solid var(--line); }
.mb-head p { margin: 0; font-size: 12px; color: var(--faint); }
.mb-head-actions { display: flex; gap: 7px; flex-wrap: wrap; }

.mb-stats { display: grid; grid-template-columns: repeat(4, 1fr); gap: 9px; margin-bottom: 13px; }
.mb-stat { display: flex; align-items: center; gap: 10px; padding: 11px 13px; border-radius: 14px; }
.ms-ico { width: 32px; height: 32px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; }
.ms-ico.accent { background: var(--accent-soft); color: var(--accent); }
.ms-ico.amber { background: var(--amber-soft); color: var(--amber); }
.ms-ico.pink { background: var(--pink-soft); color: var(--pink); }
.ms-ico.mint { background: var(--mint-soft); color: var(--mint); }
.mb-stat b { display: block; font-size: 18px; line-height: 1.15; font-weight: 800; color: var(--text); font-variant-numeric: tabular-nums; }
.mb-stat small { display: block; font-size: 10.5px; color: var(--faint); margin-top: 2px; white-space: nowrap; }

.mb-toolbar { display: flex; align-items: center; justify-content: space-between; gap: 10px; margin-bottom: 12px; flex-wrap: wrap; }
.mb-subjects { display: flex; gap: 4px; flex-wrap: wrap; }
.mb-subjects button { display: inline-flex; align-items: center; gap: 5px; height: 29px; padding: 0 10px; border-radius: 9px; font-size: 12px; color: var(--muted); border: 1px solid transparent; transition: all var(--t-fast); }
.mb-subjects button i { width: 6px; height: 6px; border-radius: 50%; }
.mb-subjects button span { font-size: 10px; color: var(--faint); }
.mb-subjects button:hover { background: var(--field); color: var(--text); }
.mb-subjects button.active { background: var(--accent-soft); color: var(--accent); font-weight: 650; }
.mb-subjects button.active span { color: var(--accent); opacity: .75; }
.mb-filters { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
.mb-seg { display: inline-flex; padding: 3px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); }
.mb-seg button { height: 23px; padding: 0 8px; border-radius: 6px; font-size: 11.5px; color: var(--muted); white-space: nowrap; }
.mb-seg button.active { background: var(--card); color: var(--accent); font-weight: 650; box-shadow: 0 2px 6px rgba(0, 0, 0, .14); }
.select-wrap { position: relative; display: inline-flex; align-items: center; }
.select-wrap select { appearance: none; padding-right: 24px; cursor: pointer; font-family: inherit; }
.select-wrap :deep(svg) { position: absolute; right: 8px; color: var(--faint); pointer-events: none; }
.field.sm { height: 30px; font-size: 11.5px; padding: 0 9px; border-radius: 9px; width: auto; }
.mb-search { display: inline-flex; align-items: center; gap: 5px; padding: 0 9px; width: 176px; height: 30px; border-radius: 9px; }
.mb-search input { flex: 1; min-width: 0; background: transparent; border: none; outline: none; font-size: 11.5px; color: var(--text); font-family: inherit; }

.mb-list { display: flex; flex-direction: column; gap: 9px; }
.m-card { position: relative; display: flex; gap: 13px; padding: 14px 15px 13px 18px; border-radius: 16px; overflow: hidden; transition: all var(--t-fast); }
.m-card:hover { border-color: var(--line-strong); box-shadow: var(--shadow); }
.m-card.due { background: linear-gradient(150deg, color-mix(in srgb, var(--amber) 5%, var(--card)), var(--card-2)); }
.mc-bar { position: absolute; left: 0; top: 0; bottom: 0; width: 3px; opacity: .85; }
.mc-thumb { width: 108px; height: 80px; border-radius: 10px; overflow: hidden; background: #fff; border: 1px solid var(--line); flex-shrink: 0; cursor: pointer; }
.mc-thumb img { width: 100%; height: 100%; object-fit: cover; }
.mc-main { flex: 1; min-width: 0; }
.mc-top { display: flex; align-items: center; gap: 7px; flex-wrap: wrap; margin-bottom: 5px; }
.mc-subject { font-size: 10.5px; font-weight: 700; padding: 2px 7px; border-radius: 6px; color: var(--sc, var(--accent)); background: color-mix(in srgb, var(--sc, #b4a1ff) 14%, transparent); }
.mc-chapter { font-size: 10.5px; color: var(--muted); }
.mc-due-tag { display: inline-flex; align-items: center; gap: 3px; font-size: 10px; font-weight: 700; color: var(--amber); background: var(--amber-soft); padding: 2px 7px; border-radius: 99px; }
.mc-future { display: inline-flex; align-items: center; gap: 3px; font-size: 10px; color: var(--faint); }
.mc-hard-tag { display: inline-flex; align-items: center; gap: 3px; font-size: 10px; font-weight: 700; color: var(--pink); background: var(--pink-soft); padding: 2px 7px; border-radius: 99px; }
.mc-time { margin-left: auto; font-size: 10px; color: var(--faint); }
.mc-title { margin: 0 0 5px; font-size: 15px; font-weight: 750; color: var(--text); cursor: pointer; line-height: 1.4; }
.mc-title:hover { color: var(--accent); }
.mc-title:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; border-radius: 6px; }
.mc-question { margin: 0 0 8px; font-size: 12.5px; line-height: 1.68; color: var(--muted); display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden; }
.mc-question :deep(.math-text) { display: inline; }
.mc-answers { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
.ans-chip { display: inline-flex; align-items: center; gap: 5px; min-height: 23px; padding: 3px 8px; border-radius: 7px; font-size: 11px; font-weight: 600; line-height: 1.5; max-width: 100%; }
.ans-chip :deep(.math-text) { white-space: pre-wrap; }
.ans-chip b { font-weight: 500; font-size: 10px; opacity: .7; flex-shrink: 0; }
.ans-chip.wrong { background: var(--pink-soft); color: var(--pink); }
.ans-chip.right { background: var(--mint-soft); color: var(--mint); }
.mc-reason { font-size: 11px; color: var(--faint); line-height: 1.55; max-width: 100%; flex: 1 1 100%; }
.mc-reason b { color: var(--muted); font-weight: 600; margin-right: 4px; }
.mc-side { width: 156px; flex-shrink: 0; display: flex; flex-direction: column; align-items: flex-end; justify-content: space-between; gap: 7px; }
.mc-stars { display: flex; gap: 1px; color: var(--faint); }
.mc-stars :deep(svg).on { color: var(--amber); }
.mc-nums { display: flex; gap: 9px; font-size: 10.5px; color: var(--faint); }
.mc-nums b { color: var(--text-2); }
.mc-actions { display: flex; gap: 4px; flex-wrap: wrap; justify-content: flex-end; }

.mb-empty { display: flex; flex-direction: column; align-items: center; text-align: center; padding: 56px 20px; }
.mbe-orb { width: 62px; height: 62px; border-radius: 20px; display: flex; align-items: center; justify-content: center; background: var(--field); border: 1px solid var(--line); color: var(--accent); margin-bottom: 14px; }
.mb-empty h3 { margin: 0 0 7px; font-size: 16px; color: var(--text); }
.mb-empty p { margin: 0 0 15px; max-width: 420px; font-size: 12.5px; line-height: 1.7; color: var(--faint); }
.mbe-actions { display: flex; gap: 7px; }

@media (max-width: 900px) {
  .mb-stats { grid-template-columns: repeat(2, 1fr); }
  .mc-side { width: 120px; }
  .mc-thumb { display: none; }
}
@media (max-width: 680px) {
  .m-card { flex-direction: column; }
  .mc-side { width: 100%; flex-direction: row; align-items: center; flex-wrap: wrap; }
  .mb-search { width: 100%; }
}

/* V10.9-M 错题图片 ↔ 画板批注 */
.mc-thumb { display: block; position: relative; cursor: zoom-in; overflow: hidden; }
.mc-thumb img { transition: transform 300ms var(--ease), opacity 200ms; }
.mc-thumb:hover img { transform: scale(1.04); }
.mc-thumb-actions { position: absolute; left: 50%; bottom: 6px; transform: translate(-50%, 8px); display: flex; gap: 4px; opacity: 0; pointer-events: none; transition: all 180ms var(--ease); white-space: nowrap; }
.mc-thumb:hover .mc-thumb-actions, .mc-thumb:focus-within .mc-thumb-actions { opacity: 1; pointer-events: auto; transform: translate(-50%, 0); }
.mc-thumb-actions button { display: inline-flex; align-items: center; gap: 3px; height: 24px; padding: 0 7px; border-radius: 7px; font-size: 10px; font-weight: 650; color: #fff; background: rgba(12, 13, 26, .78); border: 1px solid rgba(255, 255, 255, .16); backdrop-filter: blur(10px); }
.mc-thumb-actions button:hover { background: var(--accent-2); color: #fff; }
.mc-anno-badge { position: absolute; left: 5px; top: 5px; display: inline-flex; align-items: center; gap: 3px; padding: 2px 6px; border-radius: 99px; font-size: 9.5px; font-weight: 700; color: #fff; background: linear-gradient(135deg, var(--accent), var(--accent-2)); box-shadow: 0 3px 10px rgba(0, 0, 0, .3); pointer-events: none; }
.mc-anno-row { display: flex; align-items: center; gap: 8px; margin-top: 9px; padding: 6px 8px; border-radius: 11px; background: var(--field); border: 1px dashed var(--line-strong); cursor: pointer; transition: all 160ms; max-width: 100%; overflow: hidden; }
.mc-anno-row:hover { border-color: var(--accent); background: var(--accent-softer); }
.mc-anno-page { width: 72px; height: 44px; flex-shrink: 0; border-radius: 6px; overflow: hidden; background: #fff; border: 1px solid var(--line); }
.mc-anno-note { display: flex; flex-direction: column; gap: 2px; font-size: 10.5px; font-weight: 650; color: var(--accent); min-width: 0; }
.mc-anno-note :deep(svg) { vertical-align: -2px; margin-right: 3px; }
.mc-anno-note small { font-size: 9.5px; font-weight: 400; color: var(--faint); }
.mc-thumb.annotated { box-shadow: inset 0 0 0 2px color-mix(in srgb, var(--accent) 55%, transparent); }
</style><style scoped>
.mc-paused-tag, .mc-leech-tag, .mc-pin-tag, .mc-priority { display: inline-flex; align-items: center; gap: 3px; font-size: 10.5px; font-weight: 650; padding: 2px 7px; border-radius: 99px; white-space: nowrap; }
.mc-paused-tag { background: var(--field); color: var(--muted); border: 1px dashed var(--line-strong); }
.mc-leech-tag { background: var(--pink-soft); color: var(--pink); }
.mc-pin-tag { background: var(--accent-soft); color: var(--accent); }
.mc-priority { background: var(--field); color: var(--faint); border: 1px solid var(--line); font-weight: 600; }
.m-card.paused { opacity: .72; }
.m-card.paused .mc-bar { filter: grayscale(.7); }
.m-card.pinned { box-shadow: inset 0 0 0 1px color-mix(in srgb, var(--accent) 35%, transparent); }
.mc-mastery-line { font-size: 10.5px; font-weight: 650; color: var(--mint); margin-bottom: 7px; }
.mc-mastery-line.leech { color: var(--pink); }
.mc-actions-secondary { margin-top: 5px; }
.mc-actions-secondary .btn.on { background: var(--accent-soft); color: var(--accent); }
</style>
