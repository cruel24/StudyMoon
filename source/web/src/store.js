import { reactive, computed, watch } from 'vue'
import { call, onHostEvent, isHost, assetUrl } from './lib/bridge.js'
import { createDemoState } from './lib/demo.js'
import {
  uid, P, H, card, answerBlock, plainFromDoc, countChars, previewOf, structuredDocFromText,
  guessSubject, guessTags, guessChapter, richFromText, titleFromText, docToMarkdown, localStructure, SUBJECTS, foldBlock, normalizeDoc,
  upgradeDocMath, getSubjectProfile, subjectAudit, cleanQuestionText, isQuestionPlaceholderText, isPlaceholderText, sanitizePromptText, pickSubjectForText
} from './lib/doc.js'
import { dueList, schedule } from './lib/fsrs.js'
import { buildReviewQueue, reviewStats, reviewedTodayCount, reviewStreak, isLeech } from './lib/review.js'
import { localAiText } from './lib/localAi.js'
import { localStamp } from './lib/time.js'
import {
  AI_STUDY_TASK, buildStudyMessages, parseStudyJson, normalizeStudyResult, composeStudyDoc, allAiMistakes,
  resolveAiTabs, splitLongText, splitQuestionBlocks, mergeStudyResults, checkStudyConsistency, mergeCaptureItems
} from './lib/aiStudy.js'
import { rankNotes, tokenizeQuery, scoreNote, buildSnippet } from './lib/search.js'
import {
  APP_VERSION, STUDY_STAGES, LEGACY_SUBJECTS, presetForStage, colorForSubject, canonicalSubjectName, pickSubjectFromList, normalizeContentType, detectContentType
} from './lib/stages.js'
import { parseDocument, blockFullText, estimateTokens, reclassifyBlockKind, segmentBlocks, attachFiguresToBlocks, attachOptionRegionsToBlocks, ocrPayloadToPdfLines, ocrPayloadToFigures, ocrPayloadToOptionGroups, ocrPayloadToFormulaBlocks, stripFigureCaptionLines, stripLooseOptionTail, normalizeAngstromText, polishPiecewiseBlockText, polishMathStemText, polishMathOptionFractions, refreshQuestionTitle } from './lib/docParser.js'
import { renderPdfRegion, bytesToBase64 } from './lib/pdfCache.js'
import { parseChoiceAnswerKeys, choiceKeysFor, isChoiceBlock } from './lib/choiceAnswer.js'
import { loadMemory, saveMemory } from './lib/memory.js'
import { buildFolderTree, clampFolderParent, buildFolderPersistOrder, folderDescendantIdsOf } from './lib/folders.js'
import { remapDocProgress } from './lib/documentProgress.js'
import {
  parseAiIntent, collectArchiveItems, collectArchiveSuggestions, groupArchiveItems, buildArchiveNoteMarkdown,
  buildArchiveReplyMarkdown, computeStudyStats, buildStudyStatsMarkdown, collectReviewPlan,
  buildReviewPlanNoteMarkdown, buildReviewPlanReplyMarkdown, findNotesForQuery, matchTopic, scopeLabelOf, splitTopics
} from './lib/aiActions.js'

// 递归查找 studyCard：兼容 V11.0.2 的选项卡组合（cardGroup）嵌套结构
function findCardDeep(list, kind) {
  for (const x of (list || [])) {
    if (!x) continue
    if (x.type === 'studyCard' && x.attrs && x.attrs.kind === kind) return x
    if (x.type === 'cardGroup') {
      const hit = findCardDeep(x.content, kind)
      if (hit) return hit
    }
  }
  return null
}
function findCardDeepBy(list, pred) {
  for (const x of (list || [])) {
    if (!x) continue
    if (x.type === 'studyCard' && pred(x)) return x
    if (x.type === 'cardGroup') {
      const hit = findCardDeepBy(x.content, pred)
      if (hit) return hit
    }
  }
  return null
}

const UI_KEY = 'studymoon_v9_ui'
const CUR_KEY = 'studymoon_v9_current'
const ARCHIVE_QUEUE_KEY = 'studymoon_v9_ai_archive_queue'
const ARCHIVE_DEFAULTS = { enabled: true, intervalMin: 1 }
const ONBOARDING_VERSION = APP_VERSION
const REVIEW_LOG_KEY = 'studymoon_review_log_v108'
const REVIEW_SESSION_KEY = 'studymoon_review_session_v108'
function loadReviewLog() {
  try { const a = JSON.parse(localStorage.getItem(REVIEW_LOG_KEY) || '[]'); return Array.isArray(a) ? a.slice(-1000) : [] } catch (e) { return [] }
}
function saveReviewLog(log) { try { localStorage.setItem(REVIEW_LOG_KEY, JSON.stringify((log || []).slice(-1000))) } catch (e) {} }
export function persistReviewSession() {
  const r = state.modals.review
  try {
    if (!r || r.finished) localStorage.removeItem(REVIEW_SESSION_KEY)
    else localStorage.setItem(REVIEW_SESSION_KEY, JSON.stringify({ queueIds: r.queueIds, index: r.index, revealed: !!r.revealed, results: r.results || [], mode: r.mode, scope: r.scope || r.mode, startedAt: r.startedAt || Date.now(), plan: r.plan || null, requeues: r.requeues || {}, relearnCount: r.relearnCount || {} }))
  } catch (e) {}
}
export function loadPersistedSession() { try { return JSON.parse(localStorage.getItem(REVIEW_SESSION_KEY) || 'null') } catch (e) { return null } }
export function clearPersistedSession() { try { localStorage.removeItem(REVIEW_SESSION_KEY) } catch (e) {} }
function loadArchiveQueue() {
  try {
    const arr = JSON.parse(localStorage.getItem(ARCHIVE_QUEUE_KEY) || '[]')
    return Array.isArray(arr) ? arr.filter(x => x && x.noteId) : []
  } catch (e) { return [] }
}

function loadUi() {
  const def = { leftCollapsed: false, rightOpen: false, leftWidth: 256, rightWidth: 344, mode: 'normal', theme: 'dark', reducedMotion: false, miniStudyOpen: false, miniStudyCollapsed: false, noteZoom: 1 }
  try { return { ...def, ...(JSON.parse(localStorage.getItem(UI_KEY) || '{}')) } } catch (e) { return def }
}

const initialWorkspaceMemory = loadMemory('workspace', null)
const initialLastDocId = initialWorkspaceMemory && typeof initialWorkspaceMemory === 'object' ? String(initialWorkspaceMemory.lastDocId || '') : ''

export const state = reactive({
  ready: false, booting: true, bootError: '',
  notes: [], folders: [], mistakes: [], inbox: [],
  documents: [], activeDocId: null, lastDocId: initialLastDocId, docDragOver: false, docFocus: null,
  docImport: { active: false, fileName: '', loaded: 0, total: 0, index: 0, count: 0, error: '' },
  docTask: { active: false, docId: '', kind: '', title: '', current: 0, total: 0, detail: '', error: '' },
  docParsePaused: false, docParseCancelled: false,
  settings: { shortcuts: { capture: 'Alt+Q', selection: 'Alt+Shift+S' }, dailyReviewLimit: 20, animations: true, theme: 'dark', tagGroups: [], pet: { version: 4, skin: 'original', bubbleOn: false, form: 'whale', roam: true, whaleMode: 'wander', sysMonitor: true, passThrough: false, autoStart: false, weatherCity: '哈尔滨', scale: 1.0, opacity: 1.0, alwaysOnTop: true, animations: true, x: null, y: null, lines: { enabled: true, mode: 'shuffle', custom: { click: [], feed: [], idle: [], focus: [], sleep: [], wake: [], sit: [] } }, scripts: { enabled: true, theater: true }, pack: '', autoHide: true, powerSave: 'auto' }, studyDetect: { enabled: true, wps: true, pdf: true, studymoon: true, aiChat: true, webStudy: true, chatgpt: true, customRules: [], idleObserve: 60, idleRemind: 180, idlePause: 300, entertainmentPause: true, petHints: true, behavior: { visionInput: false, phoneRemindSec: 45, awayPauseSec: 10, distractPauseSec: 60 } } },
  ai: { mode: 'offline', modeTitle: '离线（本地整理）', modes: [], providers: {}, taskModels: {}, editProvider: null },
  paths: {}, study: {}, migration: null, demo: false,
  currentId: null,
  nav: { view: 'notes', subject: '', folderId: '', tag: '', tagGroup: '', search: '', recent: false },
  ui: loadUi(),
  save: { status: 'saved', lastAt: null, error: '' },
  expanded: { subjects: true, folders: true, tags: true, notes: true },
  modals: { formula: null, orbital: null, mistake: null, canvas: null, settings: false, history: false, command: false, review: null, inboxSelect: null, quickSwitcher: null, imagePreview: null, studyTab: null },
  settingsTab: '',
  aiChat: { thread: [], busy: false, activeId: '', aborting: false },
  aiStatus: null,
  aiEnrich: { active: false, noteId: '', title: '', detail: '', error: '' },
  aiArchive: { pending: [], busy: false, lastRunAt: 0, nextRunAt: 0, processed: 0, failed: 0, lastSummary: '', lastError: '' },
  onboarding: { open: false, tour: false, tourStep: 0, step: 0 },
  announcement: { open: false },
  noteInk: { active: false, tool: 'pen', tick: 0 },
  docRevision: 0,
  mathUpgraded: 0,
  studyRemind: null,
  // 题图候选映射（noteId -> 候选 rel）与模型反馈汇总，初始即声明，避免首次运行时挂键
  pictureCandidates: {},
  modelFeedback: null,
  reviewLog: loadReviewLog(),
  toasts: [],
  dialog: { open: false, kind: 'confirm', title: '', message: '', detail: '', confirmText: '确定', cancelText: '取消', danger: false, value: '', placeholder: '', inputLabel: '', maxlength: 120 },
  shortcutsStatus: { captureOk: true, selectionOk: true, message: '' },
  titleDraft: '',
  // 单条笔记结构回填（noteBackfill）：预览 / 确认 / 校验结果
  backfill: { open: false, busy: false, noteId: '', proposed: null, issues: [], warnings: [], validFields: [], missingFields: [], summary: '', completeness: 0, error: '', empty: false },
  // 导入失败条目级报告（importFiles 携带 error 的条目）
  importReport: { open: false, title: '', items: [] },
  // 桌宠运行态（宿主权威，前端只读回显）与皮肤包清单
  petRuntime: null,
  petPacks: [],
  petLedger: null
})

// V11.0.9 位置记忆：记录上次所在页面、筛选条件与上次打开的资料，重启 / 刷新后自动回到原位置
let workspaceMemoryTimer = null
function workspaceSnapshot() {
  return {
    v: 1,
    nav: {
      view: state.nav.view || 'notes',
      subject: state.nav.subject || '',
      folderId: state.nav.folderId || '',
      tag: state.nav.tag || '',
      tagGroup: state.nav.tagGroup || '',
      recent: !!state.nav.recent
    },
    lastDocId: state.lastDocId || state.activeDocId || '',
    docOpen: !!state.activeDocId,
    updatedAt: Date.now()
  }
}
export function persistWorkspaceMemory() {
  if (workspaceMemoryTimer) { clearTimeout(workspaceMemoryTimer); workspaceMemoryTimer = null }
  saveMemory('workspace', workspaceSnapshot())
}
function queueWorkspaceMemorySave() {
  if (workspaceMemoryTimer) clearTimeout(workspaceMemoryTimer)
  workspaceMemoryTimer = setTimeout(() => { workspaceMemoryTimer = null; saveMemory('workspace', workspaceSnapshot()) }, 100)
}
export function flushWorkspaceMemory() { persistWorkspaceMemory() }

function restoreWorkspaceMemory() {
  const mem = loadMemory('workspace', null)
  if (!mem || typeof mem !== 'object') return
  const nav = (mem.nav && typeof mem.nav === 'object') ? mem.nav : {}
  const validViews = ['home', 'notes', 'favorites', 'review', 'mistakes', 'time', 'inbox', 'docs', 'trash']
  const view = validViews.includes(nav.view) ? nav.view : 'notes'
  const lastDoc = mem.lastDocId ? state.documents.find(d => d.id === mem.lastDocId) : null
  state.lastDocId = lastDoc ? lastDoc.id : ''
  state.activeDocId = view === 'docs' && lastDoc && mem.docOpen !== false ? lastDoc.id : null
  state.nav.view = view
  state.nav.subject = typeof nav.subject === 'string' ? nav.subject : ''
  state.nav.folderId = state.folders.some(f => f.id === nav.folderId) ? nav.folderId : ''
  state.nav.tag = typeof nav.tag === 'string' ? nav.tag : ''
  state.nav.tagGroup = (state.settings.tagGroups || []).some(g => g && g.id === nav.tagGroup) ? nav.tagGroup : ''
  state.nav.recent = view === 'notes' ? !!nav.recent : false
  state.nav.search = ''
  if (['notes', 'favorites', 'trash'].includes(view)) {
    const cur = state.notes.find(n => n.id === state.currentId)
    const fits = cur && (view === 'notes' ? !cur.deletedAt : view === 'favorites' ? (!cur.deletedAt && cur.favorite) : !!cur.deletedAt)
    const inFilter = view !== 'notes' || filteredNotes.value.some(n => n.id === state.currentId)
    if (!fits || !inFilter) {
      const list = view === 'trash' ? trashedNotes.value : (view === 'favorites' ? activeNotes.value.filter(n => n.favorite) : filteredNotes.value)
      if (list.length) setCurrentNoteLocal(list[0].id, { resetStatus: false })
    }
  }
}

watch(
  () => [state.nav.view, state.nav.subject, state.nav.folderId, state.nav.tag, state.nav.tagGroup, state.nav.recent, state.activeDocId, state.lastDocId],
  () => queueWorkspaceMemorySave()
)

let saveTimer = null
let studyPoll = null
let archivePoll = null
let editVersion = 0
// 串行保存队列：避免上一笔还在保存时，切换笔记后的滞后保存写错对象或漏掉最后一笔修改
let saveChain = Promise.resolve(true)
let lastSavePromise = Promise.resolve(true)
const dirtyVersions = new Map()
let editorApi = null
let toastSeq = 0
let hostBound = false

export function registerEditor(api) { editorApi = api }
export function getEditorApi() { return editorApi }

// 切换当前笔记时统一同步标题草稿与本地记住的笔记 ID，避免新建/导入/恢复/删除后标题栏串到上一篇
function setCurrentNoteLocal(id, { resetStatus = true } = {}) {
  const n = id ? (state.notes.find(x => x.id === id) || null) : null
  state.currentId = n ? n.id : null
  state.titleDraft = n ? (n.title || '') : ''
  try {
    if (state.currentId) localStorage.setItem(CUR_KEY, state.currentId)
    else localStorage.removeItem(CUR_KEY)
  } catch (e) {}
  if (resetStatus) { state.save.status = 'saved'; state.save.error = '' }
  return n
}

// ---------- computed ----------
export const activeNotes = computed(() => state.notes.filter(n => !n.deletedAt))
export const trashedNotes = computed(() => state.notes.filter(n => !!n.deletedAt))
export const current = computed(() => state.notes.find(n => n.id === state.currentId) || null)
export const dueMistakes = computed(() => dueList(state.mistakes).filter(m => !m.suspended))
export const dueCount = computed(() => dueMistakes.value.length)
export const hardDueCount = computed(() => dueMistakes.value.filter(m => (m.consecutiveWrong || 0) >= 2 || isLeech(m)).length)
export const reviewSummary = computed(() => reviewStats(state.mistakes))
export const reviewedToday = computed(() => reviewedTodayCount(state.reviewLog))
export const reviewStreakDays = computed(() => reviewStreak(state.reviewLog))
export const isTrashed = computed(() => !!(current.value && current.value.deletedAt))
export const showEditor = computed(() => {
  const c = current.value; if (!c) return false
  const v = state.nav.view
  if (v === 'notes') return true
  if (v === 'favorites') return !!c.favorite
  if (v === 'trash') return !!c.deletedAt
  return false
})

export const folderTree = computed(() => buildFolderTree(state.folders))

// ---------- V11.0 学科管理 ----------
export function normalizeSubjectEntries(raw) {
  const out = []
  const seen = new Set()
  const arr = Array.isArray(raw) ? raw : []
  arr.forEach((it, idx) => {
    const name = String(typeof it === 'string' ? it : (it && it.name) || '').trim()
    if (!name || seen.has(name)) return
    seen.add(name)
    out.push({
      name,
      color: (it && typeof it === 'object' && it.color) || colorForSubject(name, idx),
      folderId: (it && typeof it === 'object' && it.folderId) || '',
      // 保留用户手动新增/改名的标记，切换学习阶段预设时才能保住自定义学科
      custom: !!(it && typeof it === 'object' && it.custom)
    })
  })
  return out
}
export function initialSubjectEntries() {
  return LEGACY_SUBJECTS.map((name, i) => ({ name, color: colorForSubject(name, i), folderId: '' }))
}
export const subjectList = computed(() => {
  const base = normalizeSubjectEntries(state.settings && state.settings.subjects)
  const list = base.length ? base : initialSubjectEntries()
  const seen = new Set(list.map(s => s.name))
  // 兼容旧笔记/错题已使用但不在当前预设中的学科，自动补到列表末尾，避免分类入口消失
  const extras = []
  for (const n of activeNotes.value) { const s = String(n.subject || '').trim(); if (s && !seen.has(s)) { seen.add(s); extras.push(s) } }
  for (const m of state.mistakes) { const s = String(m.subject || '').trim(); if (s && !seen.has(s)) { seen.add(s); extras.push(s) } }
  extras.forEach((name, i) => list.push({ name, color: colorForSubject(name, list.length + i), folderId: '', implicit: true }))
  // 清理指向已删除文件夹的 folderId
  const fids = new Set(state.folders.map(f => f.id))
  return list.map(s => ({ ...s, folderId: fids.has(s.folderId) ? s.folderId : '' }))
})
export const subjectColors = computed(() => {
  const m = {}
  subjectList.value.forEach((s, i) => { m[s.name] = s.color || colorForSubject(s.name, i) })
  return m
})
export const unassignedSubjects = computed(() => subjectList.value.filter(s => !s.folderId))
export const subjectsByFolder = computed(() => {
  const m = {}
  for (const s of subjectList.value) {
    if (!s.folderId) continue
    if (!m[s.folderId]) m[s.folderId] = []
    m[s.folderId].push(s)
  }
  return m
})
export function folderDescendantIds(folderId) {
  return folderDescendantIdsOf(state.folders, folderId)
}
function folderChainIds(folderId) {
  const ids = []
  let cur = state.folders.find(f => f.id === folderId)
  let guard = 0
  while (cur && guard++ < 8) {
    if (!ids.includes(cur.id)) ids.push(cur.id)
    cur = cur.parentId ? state.folders.find(f => f.id === cur.parentId) : null
  }
  return ids
}
function subjectFolderIdOf(name) {
  const hit = subjectList.value.find(s => s.name === (name || '其他'))
  return hit && hit.folderId ? hit.folderId : ''
}

export const subjectCounts = computed(() => {
  const m = {}
  for (const n of activeNotes.value) m[n.subject || '其他'] = (m[n.subject || '其他'] || 0) + 1
  return m
})
// V11.3.2：按用户当前学科列表与资料手动设置解析某个内容块的学科
export function resolveBlockSubject(doc, block, opts = {}) {
  const allowed = subjectList.value.map(s => s.name)
  if (doc && doc.subject && doc.subjectManual !== false) return pickSubjectFromList(doc.subject, allowed)
  if (block && block.subject && allowed.includes(block.subject)) return block.subject
  const text = [block ? blockFullText(block) : '', opts.text || ''].join('\n').trim()
  const title = doc && (doc.title || doc.filename) ? (doc.title || doc.filename) : ''
  const picked = pickSubjectForText(text, allowed, { title })
  if (picked && allowed.includes(picked)) return picked
  return (doc && doc.autoSubject && allowed.includes(doc.autoSubject) ? doc.autoSubject : '') || (allowed.includes('其他') ? '其他' : (allowed[0] || '其他'))
}

export const folderCounts = computed(() => {
  const out = {}
  for (const n of activeNotes.value) {
    const touched = new Set()
    if (n.folderId) for (const id of folderChainIds(n.folderId)) touched.add(id)
    const sf = subjectFolderIdOf(n.subject)
    if (sf) for (const id of folderChainIds(sf)) touched.add(id)
    for (const id of touched) out[id] = (out[id] || 0) + 1
  }
  return out
})
export const allTags = computed(() => {
  const m = {}
  for (const n of activeNotes.value) for (const t of (n.tags || [])) m[t] = (m[t] || 0) + 1
  return Object.entries(m).sort((a, b) => b[1] - a[1]).map(([name, count]) => ({ name, count }))
})
function rawTagGroups() {
  return Array.isArray(state.settings && state.settings.tagGroups) ? state.settings.tagGroups : []
}
const TAG_GROUP_COLORS = ['#c5b4ff', '#74e6cb', '#ffd18b', '#ffadbb', '#8fcaff', '#b9c2e6']
export const tagGroupList = computed(() => {
  const counts = {}
  for (const t of allTags.value) counts[t.name] = t.count
  const seen = new Set()
  return rawTagGroups().filter(g => g && g.id).map(g => {
    const names = Array.isArray(g.tags) ? g.tags : []
    const tags = []
    for (const name of names) {
      if (!name || seen.has(name) || counts[name] == null) continue
      seen.add(name)
      tags.push({ name, count: counts[name] })
    }
    const noteCount = activeNotes.value.filter(n => (n.tags || []).some(t => names.includes(t))).length
    return { id: g.id, name: g.name || '未命名分组', color: g.color || TAG_GROUP_COLORS[0], tags, tagCount: tags.length, noteCount }
  })
})
export const groupedTagNames = computed(() => new Set(tagGroupList.value.flatMap(g => g.tags.map(t => t.name))))
export const ungroupedTags = computed(() => allTags.value.filter(t => !groupedTagNames.value.has(t.name)))

export const filteredNotes = computed(() => {
  let list = state.nav.view === 'trash' ? trashedNotes.value : state.nav.view === 'favorites' ? activeNotes.value.filter(n => n.favorite) : activeNotes.value
  const { subject, folderId, tag, tagGroup, search } = state.nav
  if (subject) list = list.filter(n => (n.subject || '其他') === subject)
  if (folderId) {
    const ids = folderDescendantIds(folderId)
    const idSet = new Set(ids)
    const subSet = new Set(subjectList.value.filter(s => s.folderId && idSet.has(s.folderId)).map(s => s.name))
    list = list.filter(n => idSet.has(n.folderId) || subSet.has(n.subject || '其他'))
  }
  if (tag) list = list.filter(n => (n.tags || []).includes(tag))
  if (tagGroup) {
    const g = rawTagGroups().find(x => x && x.id === tagGroup)
    const gtags = g && Array.isArray(g.tags) ? g.tags : []
    list = gtags.length ? list.filter(n => (n.tags || []).some(t => gtags.includes(t))) : []
  }
  const q = (search || '').trim().toLowerCase()
  if (q) {
    const ranked = rankNotes(list, q, 200)
    return state.nav.recent ? ranked.slice(0, 10).map(r => r.note) : ranked.map(r => r.note)
  }
  let out = [...list].sort((a, b) => String(b.updatedAt || '').localeCompare(String(a.updatedAt || '')))
  if (state.nav.recent) out = out.slice(0, 10)
  return out
})

export const activeDoc = computed(() => state.documents.find(d => d.id === state.activeDocId) || null)

export const navTitle = computed(() => {
  const { view, subject, folderId, tag, tagGroup, recent } = state.nav
  if (view === 'home') return '首页'
  if (recent) return '最近使用'
  if (view === 'favorites') return '我的收藏'
  if (view === 'review') return '今日复习'
  if (view === 'mistakes') return '错题本'
  if (view === 'inbox') return '收集箱'
  if (view === 'time') return '学习时间'
  if (view === 'docs') return '资料库'
  if (view === 'trash') return '回收站'
  if (subject) return subject
  if (folderId) return (state.folders.find(f => f.id === folderId) || {}).name || '文件夹'
  if (tag) return '#' + tag
  if (tagGroup) return (rawTagGroups().find(g => g && g.id === tagGroup) || {}).name || '标签分组'
  return '全部笔记'
})

// ---------- UI helpers ----------
export function applyTheme() {
  document.documentElement.dataset.theme = state.ui.theme
  document.documentElement.classList.toggle('reduce-motion', !!state.ui.reducedMotion)
}
let uiTimer = null
function persistUi() {
  try { localStorage.setItem(UI_KEY, JSON.stringify(state.ui)) } catch (e) {}
}
export function updateUi(patch) {
  Object.assign(state.ui, patch); applyTheme(); persistUi()
}
export function toggleTheme() {
  const theme = state.ui.theme === 'dark' ? 'light' : 'dark'
  updateUi({ theme })
  saveSettings({ theme })
  toast(theme === 'light' ? '已切换到浅色模式' : '已切换到深色模式', 'info')
}
export function setMode(mode) {
  updateUi({ mode })
  if (mode === 'focus' && state.nav.view !== 'notes') { state.nav.view = 'notes' }
}
export function toggleLeft() { updateUi({ leftCollapsed: !state.ui.leftCollapsed }) }
// V11.0.2：笔记页面缩放（65%–180%，持久化到本地 UI 设置）
export function setNoteZoom(z) {
  const n = Number(z)
  if (!isFinite(n)) return
  const next = Math.round(Math.min(1.8, Math.max(0.65, n)) * 100) / 100
  if (state.ui.noteZoom === next) return
  updateUi({ noteZoom: next })
}
export function toggleRight(force) {
  const next = typeof force === 'boolean' ? force : !state.ui.rightOpen
  updateUi({ rightOpen: next })
}

export function toast(message, tone = 'info', actionLabel = '', action = null) {
  const id = ++toastSeq
  // V11.3.0：错误提示与带操作按钮的提示停留更久，悬停时暂停倒计时，避免用户来不及看清或点击
  const ms = actionLabel ? 6000 : (tone === 'error' ? 4200 : 2800)
  const item = { id, message, tone, actionLabel, action, _ttl: ms, _left: ms, _start: 0, _timer: null }
  state.toasts.push(item)
  scheduleToastDismiss(id)
}
function scheduleToastDismiss(id) {
  const t = state.toasts.find(x => x.id === id); if (!t) return
  t._start = Date.now()
  t._timer = setTimeout(() => dismissToast(id), t._left)
}
export function pauseToast(id) {
  const t = state.toasts.find(x => x.id === id); if (!t || t._timer == null) return
  clearTimeout(t._timer); t._timer = null
  t._left = Math.max(700, t._left - (Date.now() - t._start))
}
export function resumeToast(id) {
  const t = state.toasts.find(x => x.id === id); if (!t || t._timer != null) return
  scheduleToastDismiss(id)
}
export function dismissToast(id) {
  const i = state.toasts.findIndex(t => t.id === id)
  if (i >= 0) { const t = state.toasts[i]; if (t._timer != null) { clearTimeout(t._timer); t._timer = null } state.toasts.splice(i, 1) }
}

// V11.3.0 应用内确认 / 输入弹窗：替代 window.confirm / prompt，保持统一视觉与键盘可达性
let dialogResolve = null
function openDialog(opts = {}) {
  if (dialogResolve) { try { dialogResolve(state.dialog.kind === 'prompt' ? null : false) } catch (e) {} dialogResolve = null }
  return new Promise(resolve => {
    dialogResolve = resolve
    state.dialog = {
      open: true,
      kind: opts.kind === 'prompt' ? 'prompt' : 'confirm',
      title: opts.title || (opts.kind === 'prompt' ? '请输入' : '请确认'),
      message: opts.message || '',
      detail: opts.detail || '',
      confirmText: opts.confirmText || '确定',
      cancelText: opts.cancelText || '取消',
      danger: !!opts.danger,
      value: opts.value == null ? '' : String(opts.value),
      placeholder: opts.placeholder || '',
      inputLabel: opts.inputLabel || '',
      maxlength: Math.max(1, Math.min(500, Number(opts.maxlength) || 120))
    }
  })
}
export function confirmDialog(opts = {}) {
  return openDialog({ ...opts, kind: 'confirm' }).then(v => v === true)
}
export function promptDialog(opts = {}) {
  return openDialog({ ...opts, kind: 'prompt' }).then(v => v == null ? null : String(v).trim())
}
export function closeDialog(ok = false) {
  if (!state.dialog.open) return
  const d = state.dialog
  const result = d.kind === 'prompt' ? (ok ? String(d.value || '').trim() : null) : !!ok
  d.open = false
  const resolve = dialogResolve
  dialogResolve = null
  if (resolve) resolve(result)
}

// ---------- bootstrap ----------
export async function bootstrap() {
  applyTheme()
  try {
    let data = await call('bootstrap', {}, 60000)
    if (data.empty) {
      // 首次安装：写入一套可删除的示例数据，并附带一张示例题图
      await call('seedDemo', { state: createDemoState() }, 60000)
      data = await call('bootstrap', {}, 60000)
    }
    applyBootstrap(data)
    if (!state.settings.onboarding.done) { state.onboarding.step = 0; state.onboarding.open = true }
  } catch (e) {
    state.bootError = e && e.message ? e.message : String(e)
  } finally {
    state.ready = true; state.booting = false
  }
  try {
    const dres = await call('docsList', {}, 15000)
    state.documents = (dres && Array.isArray(dres.docs)) ? dres.docs : []
    sanitizeLoadedDocs(state.documents)
  } catch (e) { state.documents = [] }
  await reconcilePictures()
  restoreWorkspaceMemory()
  if (state.activeDocId) {
    const restoredDoc = findDoc(state.activeDocId)
    if (restoredDoc) scheduleLayoutBackfill(restoredDoc)
  }
  if (!hostBound) { hostBound = true; onHostEvent(handleHostEvent) }
  if (!studyPoll) studyPoll = setInterval(refreshStudyStats, 5000)
  if (state.aiArchive.pending.length && !state.aiArchive.nextRunAt) state.aiArchive.nextRunAt = Date.now() + 15000
  if (!archivePoll) archivePoll = setInterval(() => { checkAiArchive() }, 15000)
  refreshAiStatus()
}

async function refreshStudyStats() {
  try {
    const s = await call('getStudyStats', {}, 8000)
    if (s && s.todaySeconds != null) state.study = { ...state.study, ...s }
  } catch (e) {}
}

import { recoverPictures } from './lib/restorePictures.js'
function findQuestionNode(node) {
  if (!node) return null
  if (node.attrs && node.attrs.kind === 'question' && Array.isArray(node.attrs.images)) return node
  for (const child of node.content || []) { const found = findQuestionNode(child); if (found) return found }
  return null
}
function questionImageRel(n) {
  const q = findQuestionNode(n && n.doc)
  if (!q || !Array.isArray(q.attrs.images) || q.attrs.images.length !== 1) return ''
  const img = q.attrs.images[0]
  return img && typeof img === 'object' ? (img.rel || '') : ''
}
async function reconcilePictures() {
  if (!isHost || !state.notes.some(n=>n.sourceDocId)) return
  try {
    const list = await call('captureHistory')
    const before = new Map(state.notes.map(n => [n.id, questionImageRel(n)]))
    const {restored,candidates} = recoverPictures(state.notes,state.documents,list?.items || [])
    state.pictureCandidates = candidates
    if (restored) {
      // 回填命中的笔记逐个落盘：当前笔记走 markDirty 既有草稿/版本链（不覆盖正在编辑的草稿），
      // 非当前笔记静默持久化；否则重载后题图 rel 回退到破损占位。
      const restoredNotes = state.notes.filter(n => !n.deletedAt && (before.get(n.id) || '') !== questionImageRel(n) && questionImageRel(n))
      for (const n of restoredNotes) {
        if (n.id === state.currentId) markDirty()
        else await persistNoteSilently(n)
      }
      if (!saveTimer) state.docRevision++
    }
  } catch (err) { console.warn('未能读取本机题图',err) }
}
function applyBootstrap(data) {
  state.notes = data.notes || []
  state.folders = data.folders || []
  state.mistakes = data.mistakes || []
  state.inbox = data.inbox || []
  state.settings = { shortcuts: { capture: 'Alt+Q', selection: 'Alt+Shift+S' }, dailyReviewLimit: 20, animations: true, theme: 'dark', ...(data.settings || {}) }
  // 旧存档可能缺失 shortcuts 字段，补齐默认对象，避免模板解引用抛 TypeError
  state.settings.shortcuts = { capture: 'Alt+Q', selection: 'Alt+Shift+S', ...(state.settings.shortcuts || {}) }
  state.settings.studyDetect = { enabled: true, wps: true, pdf: true, studymoon: true, aiChat: true, webStudy: true, chatgpt: true, customRules: [], idleObserve: 60, idleRemind: 180, idlePause: 300, entertainmentPause: true, petHints: true, ...((data.settings && data.settings.studyDetect) || {}) }
  if (!Array.isArray(state.settings.studyDetect.customRules)) state.settings.studyDetect.customRules = []
  state.settings.studyDetect.behavior = { visionInput: false, phoneRemindSec: 45, awayPauseSec: 10, distractPauseSec: 60, ...((state.settings.studyDetect && state.settings.studyDetect.behavior) || {}) }
  state.settings.pet = normalizePet((data.settings && data.settings.pet) || {})
  state.petRuntime = null
  state.petPacks = Array.isArray(state.petPacks) ? state.petPacks : []
  state.settings.aiArchive = { ...ARCHIVE_DEFAULTS, ...((data.settings && data.settings.aiArchive) || {}) }
  state.settings.tagGroups = Array.isArray(data.settings && data.settings.tagGroups) ? data.settings.tagGroups.filter(g => g && g.id) : []
  state.settings.onboarding = { done: false, version: '', ...((data.settings && data.settings.onboarding) || {}) }
  state.settings.studyGoalMin = Math.max(15, Math.min(720, Number((data.settings && data.settings.studyGoalMin) || 120) || 120))
  // V11.0：学习阶段 + 可自定义学科列表（首次无配置时用旧版 12 学科兜底；选择阶段后替换为阶段预设）
  state.settings.stage = STUDY_STAGES.includes(data.settings && data.settings.stage) ? data.settings.stage : ''
  const savedSubjects = normalizeSubjectEntries(data.settings && data.settings.subjects)
  if (savedSubjects.length) state.settings.subjects = savedSubjects
  else if (state.settings.stage) state.settings.subjects = presetForStage(state.settings.stage).map((name, i) => ({ name, color: colorForSubject(name, i), folderId: '' }))
  else state.settings.subjects = initialSubjectEntries()
  state.settings.lastSeenVersion = String((data.settings && data.settings.lastSeenVersion) || '')
  state.aiArchive.pending = loadArchiveQueue()
  if (data.ai) state.ai = { ...state.ai, taskModels: {}, ...data.ai }
  state.paths = data.paths || {}
  state.study = data.study || {}
  state.migration = data.migration || null
  state.demo = !!data.demo
  state.shortcutsStatus = data.shortcutsStatus || state.shortcutsStatus
  if (data.settings && data.settings.theme) state.ui.theme = data.settings.theme
  if (state.settings.reducedMotion != null) state.ui.reducedMotion = !!state.settings.reducedMotion
  else if (state.settings.animations === false) state.ui.reducedMotion = true
  applyTheme()
  const saved = localStorage.getItem(CUR_KEY)
  const first = state.notes.find(n => !n.deletedAt)
  const savedNote = saved ? state.notes.find(n => n.id === saved && !n.deletedAt) : null
  setCurrentNoteLocal((savedNote || first || {}).id || null, { resetStatus: false })
  state.titleDraft = current.value ? (current.value.title || '') : ''
  let upgraded = 0
  for (const n of state.notes) {
    if (n.contentType !== 'knowledge') n.contentType = 'question'
    if (n.doc) {
      normalizeDoc(n.doc)
      const up = upgradeDocMath(n.doc)
      if (up.changed) { n.doc = up.doc; upgraded++ }
    }
    if (n.doc) {
      // V11.0.3：plain / preview 也保留上下标（此前 plainFromDoc 丢掉 superscript/subscript mark，导致笔记列表预览少上下标）
      n.plain = plainFromDoc(n.doc)
      n.wordCount = countChars(n.plain)
      n.preview = previewOf(n.plain, 78)
    }
  }
  state.mathUpgraded = upgraded
  if (upgraded) state.docRevision++
  // 已完成新手引导的老用户升级到 V11.0 后首次弹出更新公告
  const obDone = !!(state.settings.onboarding && state.settings.onboarding.done)
  state.announcement.open = obDone && state.settings.lastSeenVersion !== APP_VERSION
}

function handleHostEvent(evt) {
  const { event, payload } = evt
  if (event === 'capture' && payload) {
    if (payload.id && !state.inbox.some(i => i.id === payload.id)) state.inbox.unshift(payload)
    if (payload.action === 'inbox') { toast('截图已保存到收集箱', 'success'); return }
    consumeCapture(payload).catch(() => toast('未能转为笔记，原件已保存在收集箱', 'error'))
  }
  else if (event === 'aiArchiveTick') checkAiArchive()
  else if (event === 'openCanvas') openNewCanvas()
  else if (event === 'openReview') { state.nav.view = 'review'; maybeStartReview() }
  else if (event === 'toast') toast(payload.message || '来自星月', payload.tone || 'info')
  else if (event === 'reload') reloadAll()
  else if (event === 'showNote') { const n = state.notes.find(x => x.id === payload.noteId); if (n) selectNote(n.id) }
  else if (event === 'aiStream') handleAiStream(payload || {})
  else if (event === 'studyStatus') {
    const p = payload || {}
    state.study = {
      ...state.study,
      detectState: p.state || state.study.detectState,
      currentCategory: p.category || '',
      currentCategoryLabel: p.categoryLabel || '',
      currentApp: p.app || '',
      idleSeconds: p.idleSeconds != null ? p.idleSeconds : state.study.idleSeconds,
      lastActiveCategory: p.lastActiveCategory || state.study.lastActiveCategory,
      behavior: p.behavior || state.study.behavior || null,
      behaviorCode: (p.behavior && p.behavior.code) || state.study.behaviorCode || '',
      behaviorLabel: (p.behavior && p.behavior.label) || state.study.behaviorLabel || '',
      behaviorAction: (p.behavior && p.behavior.action) || state.study.behaviorAction || '',
      behaviorConfidence: p.behavior && p.behavior.confidence != null ? p.behavior.confidence : state.study.behaviorConfidence,
      behaviorReason: (p.behavior && p.behavior.reason) || state.study.behaviorReason || '',
      behaviorVisionUsed: !!(p.behavior && p.behavior.visionUsed),
      manualBehaviorPause: !!p.manualBehaviorPause,
      manualPauseReason: p.manualPauseReason || '',
      currentProcess: p.process || state.study.currentProcess || '',
      currentHost: p.host || '',
      currentPageTitle: p.pageTitle || '',
      currentScene: p.sceneLabel || p.categoryLabel || '',
      matchSource: p.matchSource || '',
      matchReason: p.matchReason || '',
      matchConfidence: p.matchConfidence != null ? p.matchConfidence : state.study.matchConfidence,
      matchedRule: p.matchedRule || ''
    }
    if (p.state === 'active' || p.state === 'observing' || p.state === 'remind') {
      if (state.studyRemind && state.studyRemind.kind === 'idle-remind') state.studyRemind = null
    }
    const nowTs = Date.now()
    if (!applyBootstrap._lastStatsPull || nowTs - applyBootstrap._lastStatsPull > 15000) {
      applyBootstrap._lastStatsPull = nowTs
      setTimeout(() => { refreshStudyStats().catch(() => {}) }, 800)
    }
  }
  else if (event === 'studyRemind') {
    const p = payload || {}
    if (p.kind === 'idle-paused') { state.studyRemind = p; toast(p.message || '学习计时已暂停', 'info') }
    else if (p.kind === 'idle-remind') { toast(p.message || '还在学习吗？', 'info') }
    else if (p.kind === 'behavior-paused') {
      state.studyRemind = p
      state.study.manualBehaviorPause = false
      toast(p.promptKind === 'away' ? '检测到可能离开座位，计时已暂停' : '检测到持续看手机，计时已暂停', 'info')
    }
  }
  // 桌宠偏好回推：petSettings 归一化浅合并；petState 写运行态；petPacks 刷新清单。
  else if (event === 'petSettings') {
    const p = payload || {}
    if (p.pet == null) return
    state.settings.pet = normalizePet({ ...(state.settings.pet || {}), ...(p.pet || {}) })
  }
  else if (event === 'petState') {
    const p = payload || {}
    state.petRuntime = { ...(state.petRuntime || {}), ...p }
  }
  else if (event === 'petPacks') {
    const p = payload || {}
    state.petPacks = Array.isArray(p.packs) ? p.packs : []
  }
}

export async function reloadAll() {
  try {
    const data = await call('bootstrap', {}, 60000)
    const cid = state.currentId
    applyBootstrap(data)
    await reconcilePictures()
    if (cid && state.notes.some(n => n.id === cid)) setCurrentNoteLocal(cid)
  } catch (e) { console.error(e) }
}

// ---------- note selection / editing ----------
export function setView(view) {
  flushSave()
  state.nav.view = view
  state.nav.recent = false
  if (['home', 'mistakes', 'review', 'inbox'].includes(view)) {
    // 保留当前筛选，方便继续浏览同学科笔记
  }
  if (view === 'notes') { state.nav.subject = ''; state.nav.folderId = ''; state.nav.tag = ''; state.nav.tagGroup = '' }
}
// 左侧学科 / 文件夹 / 标签筛选后，让主编辑区同步跳到筛选结果（而不是停留在被筛掉的旧笔记）
function syncCurrentToFilteredList() {
  const list = filteredNotes.value
  if (!list.length) {
    if (state.currentId) setCurrentNoteLocal(null)
    return
  }
  if (!list.some(n => n.id === state.currentId)) setCurrentNoteLocal(list[0].id)
}
export function filterSubject(subject) {
  flushSave()
  state.nav.recent = false
  state.nav.subject = state.nav.subject === subject ? '' : subject
  state.nav.folderId = ''; state.nav.tag = ''; state.nav.tagGroup = ''
  if (!['notes', 'favorites', 'trash'].includes(state.nav.view)) state.nav.view = 'notes'
  syncCurrentToFilteredList()
}
export function filterFolder(id) {
  flushSave()
  state.nav.recent = false
  state.nav.folderId = state.nav.folderId === id ? '' : id
  state.nav.subject = ''; state.nav.tag = ''; state.nav.tagGroup = ''
  if (!['notes', 'favorites', 'trash'].includes(state.nav.view)) state.nav.view = 'notes'
  syncCurrentToFilteredList()
}
export function filterTag(tag) {
  flushSave()
  state.nav.recent = false
  state.nav.tag = state.nav.tag === tag ? '' : tag
  state.nav.subject = ''; state.nav.folderId = ''; state.nav.tagGroup = ''
  if (!['notes', 'favorites', 'trash'].includes(state.nav.view)) state.nav.view = 'notes'
  syncCurrentToFilteredList()
}
export function filterTagGroup(groupId) {
  flushSave()
  state.nav.recent = false
  state.nav.tagGroup = state.nav.tagGroup === groupId ? '' : groupId
  state.nav.tag = ''; state.nav.subject = ''; state.nav.folderId = ''
  if (!['notes', 'favorites', 'trash'].includes(state.nav.view)) state.nav.view = 'notes'
  syncCurrentToFilteredList()
}
export function clearFilters() {
  flushSave()
  state.nav.subject = ''; state.nav.folderId = ''; state.nav.tag = ''; state.nav.tagGroup = ''; state.nav.search = ''
  syncCurrentToFilteredList()
}

export async function selectNote(id) {
  if (id === state.currentId) {
    if (!['notes', 'favorites', 'trash'].includes(state.nav.view)) state.nav.view = 'notes'
    // 从资料库/合并卡片等入口再次打开当前笔记时，强制按最新内容刷新编辑器（避免显示整理前的旧内容）
    state.docRevision++
    return
  }
  const flushed = await flushSave()
  if (flushed === false) toast('上一笔修改保存失败，已保留在当前界面，请稍后重试', 'error')
  const n = state.notes.find(x => x.id === id)
  if (!n) return
  setCurrentNoteLocal(id)
  if (!['notes', 'favorites', 'trash'].includes(state.nav.view)) { state.nav.view = 'notes'; state.nav.recent = false }
}

export async function newNote(opts = {}) {
  await flushSave()
  const now = localStamp()
  const note = {
    id: uid('n'), title: opts.title || '未命名笔记', subject: opts.subject || '其他', folderId: opts.folderId || null,
    contentType: opts.contentType === 'knowledge' ? 'knowledge' : 'question',
    tags: opts.tags || [], favorite: false, createdAt: now, updatedAt: now, deletedAt: null,
    doc: { type: 'doc', content: [P('')] }, plain: '', wordCount: 0, preview: '', source: opts.source || '新建'
  }
  state.notes.unshift(note)
  state.nav.view = 'notes'; state.nav.subject = ''; state.nav.folderId = opts.folderId || ''; state.nav.tag = ''; state.nav.recent = false
  setCurrentNoteLocal(note.id)
  await saveNow()
  return note
}

export function onDocUpdate(doc) {
  const n = current.value
  if (!n) return
  n.doc = doc
  n.plain = plainFromDoc(doc)
  n.wordCount = countChars(n.plain)
  n.preview = previewOf(n.plain, 78)
  markDirty()
}

// V10.9.1：记录用户手动改动过的归类字段，AI 整理时不再覆盖
function markManualField(note, field) {
  if (!note || !field) return
  const mf = (note.manualFields && typeof note.manualFields === 'object') ? { ...note.manualFields } : {}
  if (!mf[field]) { mf[field] = true; note.manualFields = mf }
}
export function updateCurrentMeta(patch, immediate = false) {
  const n = current.value
  if (!n) return
  Object.assign(n, patch)
  if (patch && Object.prototype.hasOwnProperty.call(patch, 'title')) markManualField(n, 'title')
  if (patch && Object.prototype.hasOwnProperty.call(patch, 'subject')) markManualField(n, 'subject')
  if (patch && Object.prototype.hasOwnProperty.call(patch, 'folderId')) markManualField(n, 'folder')
  if (patch && Object.prototype.hasOwnProperty.call(patch, 'tags')) markManualField(n, 'tags')
  if (patch && Object.prototype.hasOwnProperty.call(patch, 'contentType')) markManualField(n, 'contentType')
  if (patch.title != null) state.titleDraft = patch.title
  if (immediate) { markDirty(); flushSave() } else markDirty()
}

// V11.0.1：笔记选项卡（卡片）自定义 —— 重命名 / 删除 / 新增自定义功能
export function markTabsCustomized(noteId) {
  const n = noteId ? state.notes.find(x => x.id === noteId) : current.value
  if (!n) return
  if (n.tabsCustomized !== true) {
    n.tabsCustomized = true
    if (n.id === state.currentId) markDirty()
  }
}
export function openStudyTabModal() {
  const n = current.value
  if (!n || n.deletedAt) { toast('请先打开一篇未删除的笔记', 'info'); return }
  state.modals.studyTab = { open: true }
}
export function closeStudyTabModal() { state.modals.studyTab = null }
export function createStudyTab(input = {}) {
  const n = current.value
  if (!n || n.deletedAt) { toast('请先打开一篇未删除的笔记', 'info'); return false }
  const title = String(input.title || '').trim().slice(0, 20)
  if (!title) { toast('请输入选项卡名称', 'info'); return false }
  const format = ['list', 'text', 'quiz'].includes(input.format) ? input.format : 'list'
  const prompt = String(input.prompt || '').trim().slice(0, 300)
  const kind = uid('custom_tab')
  const body = format === 'quiz'
    ? [P(`在这里输入「${title}」的自测题……`), answerBlock(P('在这里写下参考答案与解析……'))]
    : [P(`在这里记录「${title}」，点击工具栏「AI 整理」可按你的功能要求自动生成。`)]
  const node = card(kind, title, body, { badge: '自定义', aiPrompt: prompt, aiFormat: format, contentType: '' })
  let ok = false
  if (editorApi && editorApi.insertStudyCard) {
    try { ok = !!editorApi.insertStudyCard(node) } catch (err) { console.warn('插入选项卡失败', err); ok = false }
  }
  if (!ok) {
    try {
      if (!n.doc || n.doc.type !== 'doc') n.doc = { type: 'doc', content: [P('')] }
      if (!Array.isArray(n.doc.content)) n.doc.content = [P('')]
      n.doc.content.push(node)
      state.docRevision++
      ok = true
    } catch (err) { ok = false }
  }
  if (!ok) { toast('添加选项卡失败，请重试', 'error'); return false }
  markTabsCustomized(n.id)
  markDirty()
  return true
}

export function markDirty() {
  editVersion++
  const noteId = current.value && current.value.id
  if (noteId) dirtyVersions.set(noteId, editVersion)
  state.save.status = 'dirty'; state.save.error = ''
  clearTimeout(saveTimer)
  saveTimer = setTimeout(() => { saveTimer = null; saveNow() }, 850)
}

function snapshotNote(n) {
  const plain = plainFromDoc(n.doc)
  return {
    ...JSON.parse(JSON.stringify({ ...n, plain: undefined, doc: undefined })),
    doc: JSON.parse(JSON.stringify(n.doc)),
    plain, wordCount: countChars(plain), preview: previewOf(plain, 78)
  }
}

export async function saveNow(silent = true) {
  clearTimeout(saveTimer); saveTimer = null
  const n = current.value
  if (!n) return false
  const noteId = n.id
  const ver = dirtyVersions.has(noteId) ? dirtyVersions.get(noteId) : editVersion
  const snap = snapshotNote(n)
  n.plain = snap.plain; n.wordCount = snap.wordCount; n.preview = snap.preview
  if (state.currentId === noteId) { state.save.status = 'saving'; state.save.error = '' }
  const task = async () => {
    try {
      const res = await call('saveNote', { note: snap })
      if (res && res.note) {
        const live = state.notes.find(x => x.id === noteId) || n
        live.updatedAt = res.note.updatedAt || live.updatedAt
      }
      const curVer = dirtyVersions.get(noteId)
      if (curVer == null || curVer <= ver) dirtyVersions.delete(noteId)
      state.save.lastAt = new Date()
      if (state.currentId === noteId) {
        state.save.status = dirtyVersions.has(noteId) ? 'dirty' : 'saved'
        if (state.save.status === 'saved') state.save.error = ''
      }
      return true
    } catch (e) {
      if (state.currentId === noteId) {
        state.save.status = 'error'
        state.save.error = e && e.message ? e.message : '保存失败'
      }
      if (!silent) toast('保存失败：' + (state.save.error || '未知错误'), 'error')
      return false
    }
  }
  // 队列串行化：每次保存都绑定发起时的笔记 ID 与快照，不会在切换笔记后写到新笔记上
  const p = saveChain.then(task, task)
  lastSavePromise = p
  saveChain = p.then(() => true, () => false)
  return p
}

export function flushSave() {
  clearTimeout(saveTimer); saveTimer = null
  const n = current.value
  if (!n) return saveChain
  const id = n.id
  if (dirtyVersions.has(id) || state.save.status === 'dirty' || state.save.status === 'error') return saveNow()
  if (state.save.status === 'saving') {
    return lastSavePromise.then(async ok => {
      if (!ok) return false
      if (current.value && current.value.id === id && dirtyVersions.has(id)) return saveNow()
      return true
    })
  }
  return lastSavePromise
}

export function toggleFavorite(id) {
  const n = state.notes.find(x => x.id === id) || current.value
  if (!n) return
  n.favorite = !n.favorite
  if (n.id === state.currentId) markDirty(); else persistNoteSilently(n)
  toast(n.favorite ? '已加入收藏' : '已取消收藏', 'info')
}
async function persistNoteSilently(n) {
  try { const res = await call('saveNote', { note: snapshotNote(n) }); if (res && res.note) n.updatedAt = res.note.updatedAt } catch (e) {}
}

export async function addTagToCurrent(tag) {
  const n = current.value; if (!n) return
  tag = String(tag || '').trim().replace(/^#/, '')
  if (!tag) return
  if (!n.tags) n.tags = []
  if (!n.tags.includes(tag)) { n.tags.push(tag); markManualField(n, 'tags'); markDirty(); toast('已添加标签 #' + tag, 'info') }
}
export function removeTagFromCurrent(tag) {
  const n = current.value; if (!n) return
  n.tags = (n.tags || []).filter(t => t !== tag); markManualField(n, 'tags'); markDirty()
}

export async function trashNote(id) {
  const n = state.notes.find(x => x.id === id); if (!n) return
  if (id === state.currentId) await flushSave()
  n.deletedAt = localStamp()
  try { await call('deleteNote', { id }) } catch (e) {}
  if (state.currentId === id) pickNextCurrent()
  toast('已移入回收站，可在 30 天内恢复', 'info', '撤销', async () => { await restoreNote(id); toast('已恢复笔记', 'success') })
}
export async function restoreNote(id) {
  const n = state.notes.find(x => x.id === id); if (!n) return
  n.deletedAt = null
  try { await call('restoreNote', { id }) } catch (e) {}
  if (state.nav.view === 'trash') state.nav.view = 'notes'
  setCurrentNoteLocal(id)
}
export async function purgeNote(id) {
  try { await call('purgeNote', { id }) } catch (e) {}
  state.notes = state.notes.filter(n => n.id !== id)
  if (state.currentId === id) {
    if (state.nav.view === 'trash') setCurrentNoteLocal(trashedNotes.value[0]?.id || null)
    else pickNextCurrent()
  }
  toast('已彻底删除', 'info')
}
function pickNextCurrent() {
  const list = activeNotes.value
  setCurrentNoteLocal(list.length ? list[0].id : null)
}

// ---------- folders ----------
export async function saveFolder(folder) {
  let parentId = folder.parentId || null
  if (parentId) {
    const rawParent = state.folders.find(x => x.id === parentId)
    if (!rawParent) { toast('父文件夹不存在，已改为新建顶层文件夹', 'info'); parentId = null }
    else {
      const clamped = clampFolderParent(state.folders, parentId)
      if (clamped !== parentId) { toast('当前支持两级文件夹，已自动归入上层文件夹', 'info'); parentId = clamped }
    }
  }
  if (folder.id && parentId === folder.id) { toast('不能把文件夹移动到自身里面', 'error'); return null }
  const f = { id: folder.id || uid('f'), name: (folder.name || '新建文件夹').trim(), parentId, color: folder.color || '#c5b4ff', sort: folder.sort ?? state.folders.length }
  const i = state.folders.findIndex(x => x.id === f.id)
  const old = i >= 0 ? { ...state.folders[i] } : null
  if (i >= 0) state.folders[i] = f; else state.folders.push(f)
  try {
    const res = await call('saveFolder', { folder: f })
    if (res && res.ok === false) throw new Error(res.error || '保存失败')
  } catch (e) {
    if (old) { const cur = state.folders.findIndex(x => x.id === f.id); if (cur >= 0) state.folders[cur] = old }
    else state.folders = state.folders.filter(x => x.id !== f.id)
    toast('保存文件夹失败：' + (e && e.message ? e.message : e), 'error')
    return null
  }
  return f
}
export async function deleteFolder(id) {
  const f = state.folders.find(x => x.id === id); if (!f) return false
  const removedIds = folderDescendantIds(id)
  const removedFolders = state.folders.filter(x => removedIds.includes(x.id)).map(x => ({ ...x }))
  const affected = state.notes.filter(n => removedIds.includes(n.folderId))
  const old = affected.map(n => ({ id: n.id, folderId: n.folderId }))
  // 先调用宿主删除，成功后再改本地，避免失败后刷新又“复活”或不同步
  try {
    const res = await call('deleteFolder', { id })
    if (res && res.ok === false) throw new Error(res.error || '删除失败')
  } catch (e) { toast('删除文件夹失败：' + (e && e.message ? e.message : e), 'error'); return false }
  affected.forEach(n => { n.folderId = null })
  state.folders = state.folders.filter(x => !removedIds.includes(x.id))
  // 归入被删文件夹（含子文件夹）的学科解除归属，学科本身保留
  const subs = normalizeSubjectEntries(state.settings.subjects)
  const oldSubs = subs.map(s => ({ ...s }))
  let subChanged = false
  subs.forEach(s => { if (removedIds.includes(s.folderId)) { s.folderId = ''; subChanged = true } })
  if (subChanged) await saveSettings({ subjects: subs })
  if (removedIds.includes(state.nav.folderId)) state.nav.folderId = ''
  toast('已删除文件夹，笔记已移至「未分类」', 'info', '撤销', async () => {
    // 撤销时先恢复文件夹本身与学科归属，再恢复笔记归属；否则会留下指向已删文件夹的悬空记录
    for (const folder of removedFolders) await saveFolder(folder)
    const restoredSubs = normalizeSubjectEntries(state.settings.subjects)
    for (const prev of oldSubs) {
      if (!removedIds.includes(prev.folderId)) continue
      const hit = restoredSubs.find(s => s.name === prev.name)
      if (hit) hit.folderId = prev.folderId
      else restoredSubs.push({ ...prev })
    }
    await saveSettings({ subjects: restoredSubs })
    for (const o of old) { const n = state.notes.find(x => x.id === o.id); if (n) { n.folderId = o.folderId; await saveNoteDirect(n) } }
    await reloadAll(); toast('已恢复文件夹', 'success')
  })
  return true
}
export async function reorderFolders(parentId, orderedIds) {
  const pid = parentId || null
  const prevSort = new Map(state.folders.map(f => [f.id, f.sort]))
  orderedIds.forEach((id, i) => {
    const f = state.folders.find(x => x.id === id)
    if (f && (f.parentId || null) === pid) f.sort = i
  })
  const ids = buildFolderPersistOrder(state.folders)
  try {
    const res = await call('reorderFolders', { ids })
    if (res && res.ok === false) throw new Error(res.error || '保存排序失败')
    return true
  } catch (e) {
    for (const f of state.folders) if (prevSort.has(f.id)) f.sort = prevSort.get(f.id)
    toast('调整文件夹顺序失败，已恢复原顺序', 'error')
    return false
  }
}
export async function moveNoteToFolder(noteId, folderId) {
  const n = state.notes.find(x => x.id === noteId); if (!n) return
  n.folderId = folderId || null
  markManualField(n, 'folder')
  if (noteId === state.currentId) { markDirty(); await saveNow() } else await persistNoteSilently(n)
  toast('已移动到文件夹', 'success')
}

// ---------- V11.0 学科/学习阶段管理 ----------
export async function setStudyStage(stage) {
  if (!STUDY_STAGES.includes(stage)) return null
  const existing = normalizeSubjectEntries(state.settings.subjects)
  const preset = presetForStage(stage)
  // 保留用户手动新增的学科，其余按阶段预设重置顺序与默认列表
  const custom = existing.filter(s => s.custom && !preset.includes(s.name))
  const used = new Set()
  for (const n of activeNotes.value) if (n.subject) used.add(n.subject)
  for (const m of state.mistakes) if (m.subject) used.add(m.subject)
  const names = [...preset]
  for (const s of custom) if (!names.includes(s.name)) names.push(s.name)
  // 已有笔记/错题使用的学科保留在末尾，避免已有内容分类入口消失
  for (const name of used) if (name && !names.includes(name)) names.push(name)
  const oldMap = new Map(existing.map(s => [s.name, s]))
  const subjects = names.map((name, i) => {
    const o = oldMap.get(name)
    return { name, color: (o && o.color) || colorForSubject(name, i), folderId: (o && o.folderId) || '', custom: !preset.includes(name) || !!(o && o.custom) }
  })
  await saveSettings({ stage, subjects })
  toast(`已按「${stage}」应用默认学科分类，可继续自定义`, 'success')
  return subjects
}
export async function saveSubject(subject = {}) {
  const oldName = String(subject.oldName || '').trim()
  const name = String(subject.name || '').trim().slice(0, 16)
  if (!name) { toast('学科名称不能为空', 'error'); return null }
  let entries = normalizeSubjectEntries(state.settings.subjects)
  if (!entries.length) entries = initialSubjectEntries()
  const dup = entries.find(s => s.name === name && s.name !== oldName)
  if (dup) { toast(`学科「${name}」已存在`, 'info'); return null }
  const wasExisting = !!oldName && entries.some(s => s.name === oldName)
  let target = entries.find(s => s.name === oldName)
  if (target) {
    target.name = name
    // 用户主动改过名的学科按自定义偏好保留，切换学习阶段时不应被预设重置掉
    if (oldName && oldName !== name) target.custom = true
    if (subject.color) target.color = subject.color
    if (Object.prototype.hasOwnProperty.call(subject, 'folderId')) target.folderId = subject.folderId || ''
  } else {
    const implicit = (!oldName && !subject.folderId) ? subjectList.value.find(s => s.name === name) : null
    target = {
      name,
      color: subject.color || (implicit && implicit.color) || colorForSubject(name, entries.length),
      folderId: subject.folderId || (implicit && implicit.folderId) || '',
      custom: true
    }
    entries.push(target)
  }
  await saveSettings({ subjects: entries })
  if (oldName && oldName !== name) {
    for (const n of state.notes) {
      if ((n.subject || '其他') !== oldName) continue
      n.subject = name
      if (n.id === state.currentId) markDirty() // 直接 saveNow 时由下方统一保存
      else await persistNoteSilently(n)
    }
    for (const m of state.mistakes) {
      if ((m.subject || '其他') === oldName) { m.subject = name; try { await call('saveMistake', { mistake: JSON.parse(JSON.stringify(m)) }) } catch (e) {} }
    }
    if (state.nav.subject === oldName) state.nav.subject = name
    await saveNow()
    toast(`已将学科「${oldName}」重命名为「${name}」`, 'success')
  } else {
    toast(wasExisting ? `已更新学科「${name}」` : `已新建学科「${name}」`, 'success')
  }
  return target
}
export async function deleteSubject(name) {
  const target = String(name || '').trim()
  if (!target) return false
  if (target === '其他') { toast('「其他」是兜底学科，不能删除', 'info'); return false }
  const entries = normalizeSubjectEntries(state.settings.subjects).filter(s => s.name !== target)
  if (!entries.length) entries.push({ name: '其他', color: colorForSubject('其他'), folderId: '' })
  if (!entries.some(s => s.name === '其他')) entries.push({ name: '其他', color: colorForSubject('其他'), folderId: '' })
  for (const n of state.notes) {
    if ((n.subject || '其他') !== target) continue
    n.subject = '其他'
    if (n.id === state.currentId) markDirty(); else await persistNoteSilently(n)
  }
  for (const m of state.mistakes) {
    if ((m.subject || '其他') === target) { m.subject = '其他'; try { await call('saveMistake', { mistake: JSON.parse(JSON.stringify(m)) }) } catch (e) {} }
  }
  if (state.nav.subject === target) state.nav.subject = ''
  await saveSettings({ subjects: entries })
  await saveNow()
  toast(`已删除学科「${target}」，其笔记已归入「其他」`, 'info')
  return true
}
export async function moveNoteToSubject(noteId, subject) {
  const n = state.notes.find(x => x.id === noteId); if (!n) return false
  const target = String(subject || '').trim() || '其他'
  if ((n.subject || '其他') === target) return false
  n.subject = target
  markManualField(n, 'subject')
  if (noteId === state.currentId) { markDirty(); await saveNow() } else await persistNoteSilently(n)
  toast(`已归入学科「${target}」`, 'success')
  return true
}
export async function moveSubjectToFolder(subjectName, folderId) {
  const name = String(subjectName || '').trim()
  if (!name) return false
  let entries = normalizeSubjectEntries(state.settings.subjects)
  if (!entries.length) entries = initialSubjectEntries()
  let item = entries.find(s => s.name === name)
  if (!item) {
    const cur = subjectList.value.find(s => s.name === name)
    item = { name, color: (cur && cur.color) || colorForSubject(name, entries.length), folderId: '', custom: true }
    entries.push(item)
  }
  const fid = folderId && state.folders.some(f => f.id === folderId) ? folderId : ''
  if ((item.folderId || '') === fid) return false
  item.folderId = fid
  await saveSettings({ subjects: entries })
  const f = state.folders.find(x => x.id === fid)
  toast(fid ? `已将学科「${name}」归入文件夹「${f ? f.name : ''}」` : `已将学科「${name}」移出文件夹`, 'success')
  return true
}
export function updateSubjectColor(name, color) {
  const entries = normalizeSubjectEntries(state.settings.subjects)
  const item = entries.find(s => s.name === name)
  if (!item) return
  item.color = color
  saveSettings({ subjects: entries })
}
async function saveNoteDirect(n) {
  const snap = snapshotNote(n); n.plain = snap.plain; n.wordCount = snap.wordCount; n.preview = snap.preview
  try { const res = await call('saveNote', { note: snap }); if (res && res.note) n.updatedAt = res.note.updatedAt } catch (e) {}
}

// ---------- tag groups（左侧标签分组：支持拖拽归类，独立于笔记标签内容） ----------
export async function saveTagGroup(group) {
  const list = rawTagGroups().map(g => ({ ...g, tags: Array.isArray(g.tags) ? [...g.tags] : [] }))
  const name = String((group && group.name) || '').trim().slice(0, 20)
  if (!name) return null
  let g = group.id ? list.find(x => x.id === group.id) : null
  if (g) g.name = name
  else {
    g = { id: uid('tg'), name, color: group.color || TAG_GROUP_COLORS[list.length % TAG_GROUP_COLORS.length], tags: [], sort: list.length }
    list.push(g)
  }
  await saveSettings({ tagGroups: list })
  toast(group.id ? '已重命名标签分组' : `已新建标签分组「${name}」`, 'success')
  return g
}
export async function deleteTagGroup(id) {
  const old = rawTagGroups().find(g => g && g.id === id)
  if (!old) return
  const list = rawTagGroups().filter(g => g && g.id !== id).map(g => ({ ...g }))
  await saveSettings({ tagGroups: list })
  if (state.nav.tagGroup === id) state.nav.tagGroup = ''
  toast(`已删除分组「${old.name || '标签分组'}」，其中标签已移至未分组`, 'info')
}
export async function moveTagToGroup(tagName, groupId) {
  const tag = String(tagName || '').trim()
  if (!tag) return false
  const list = rawTagGroups().map(g => ({ ...g, tags: Array.isArray(g.tags) ? [...g.tags] : [] }))
  const target = groupId ? list.find(g => g.id === groupId) : null
  if (groupId && !target) return false
  let changed = false
  for (const g of list) {
    const has = g.tags.includes(tag)
    if (g.id === groupId) {
      if (!has) { g.tags.push(tag); changed = true }
    } else if (has) {
      g.tags = g.tags.filter(t => t !== tag); changed = true
    }
  }
  if (!changed) return false
  await saveSettings({ tagGroups: list })
  const gName = target ? (target.name || '分组') : ''
  toast(gName ? `已将 #${tag} 归入「${gName}」` : `已将 #${tag} 移出分组`, 'success')
  return true
}

// ---------- mistakes ----------
export function blankMistake(prefill = {}) {
  const now = Date.now()
  return {
    id: uid('m'), noteId: null, subject: '其他', chapter: '', title: '', question: '', myAnswer: '', correctAnswer: '', reason: '',
    masteryStars: 1, errorCount: 1, consecutiveWrong: 0, correctStreak: 0, leech: false, suspended: false, pinned: false,
    stability: 0, difficulty: 0, reps: 0, lapses: 0, lastRating: 0, totalReviewMs: 0,
    lastReviewAt: null, dueAt: now, intervalDays: 0, createdAt: localStamp(), updatedAt: '', history: [],
    ...prefill
  }
}
export function openMistakeModal(mistake = null, prefill = null) {
  state.modals.mistake = mistake ? JSON.parse(JSON.stringify(mistake)) : blankMistake(prefill || {})
}
export function closeMistakeModal() { state.modals.mistake = null }
export async function saveMistake(m) {
  const data = JSON.parse(JSON.stringify(m))
  if (!data.title) data.title = titleFromText(data.question || '错题')
  if (!data.subject) data.subject = guessSubject(data.question || data.title)
  if (!data.chapter) data.chapter = guessChapter(data.question || data.title, data.subject)
  const i = state.mistakes.findIndex(x => x.id === data.id)
  try {
    const res = await call('saveMistake', { mistake: data })
    if (res && res.ok === false) throw new Error(res.error || '保存失败')
    const saved = (res && res.mistake) || data
    if (i >= 0) state.mistakes[i] = saved; else state.mistakes.unshift(saved)
    state.modals.mistake = null
    toast('已保存到错题本', 'success')
    return saved
  } catch (e) { toast('保存错题失败：' + (e && e.message ? e.message : e), 'error'); return null }
}
export async function deleteMistake(id) {
  const old = state.mistakes.find(m => m.id === id)
  try {
    const res = await call('deleteMistake', { id })
    if (res && res.ok === false) throw new Error(res.error || '删除失败')
  } catch (e) { toast('移除错题失败：' + (e && e.message ? e.message : e), 'error'); return false }
  state.mistakes = state.mistakes.filter(m => m.id !== id)
  toast('已从错题本移除', 'info')
  return true
}
export function prefillMistakeFromNote(note) {
  const n = note || current.value; if (!n) return {}
  const qCard = findCardDeep(n.doc?.content, 'question')
  const firstImage = qCard?.attrs?.images?.[0]?.rel || ''
  const lines = []
  if (qCard) {
    const walk = node => { if (node.type === 'text') lines.push(node.text); else if (node.type === 'mathInline') lines.push('$' + node.attrs.latex + '$'); else if (node.content) node.content.forEach(walk) }
    qCard.content.forEach(walk)
  }
  const folder = state.folders.find(f => f.id === n.folderId)
  return {
    noteId: n.id, subject: n.subject || '其他', chapter: (n.tags || []).find(t => /化学|结构|氧化|电化学|平衡|力学|数学|英语/.test(t)) || folder?.name || '',
    title: n.title || '', question: lines.join('\n').slice(0, 800), image: firstImage,
    annotationPages: JSON.parse(JSON.stringify(qCard?.attrs?.annotationPages || []))
  }
}
// ---------- V10.3.1-M AI 定时归档：截图先收进后台队列，按周期批量生成重点/关联/易错/自测/错题并归档知识点 ----------
function archiveConfig() {
  const a = (state.settings && state.settings.aiArchive) || {}
  const raw = Number(a.intervalMin)
  const intervalMin = Math.max(1, Math.min(120, Number.isFinite(raw) && raw > 0 ? Math.round(raw) : ARCHIVE_DEFAULTS.intervalMin))
  return { enabled: a.enabled !== false, intervalMin }
}
function persistArchiveQueue() {
  try { localStorage.setItem(ARCHIVE_QUEUE_KEY, JSON.stringify(state.aiArchive.pending)) } catch (e) {}
}
export function enqueueAiArchive(note, opts = {}) {
  if (!note || !note.id) return null
  // 已由 AI 整理过的笔记不再重复入队，避免重复消耗 token；只整理新增加的笔记
  if (!opts.force && note.aiArchivedAt) return null
  const item = {
    noteId: note.id, action: opts.action || 'note', fresh: opts.fresh !== false,
    questionText: opts.questionText || '', title: note.title || '', addedAt: Date.now(), attempts: 0, lastError: ''
  }
  const i = state.aiArchive.pending.findIndex(x => x.noteId === note.id)
  if (i >= 0) state.aiArchive.pending.splice(i, 1, item)
  else state.aiArchive.pending.push(item)
  const cfg = archiveConfig()
  if (!state.aiArchive.nextRunAt) state.aiArchive.nextRunAt = Date.now() + cfg.intervalMin * 60000
  persistArchiveQueue()
  return item
}
let aiArchiveRunning = false
async function runAiArchive(opts = {}) {
  if (aiArchiveRunning || state.aiArchive.busy) return { ok: false, busy: true }
  const cfg = archiveConfig()
  if (!opts.force && !cfg.enabled) return { ok: false, disabled: true }
  if (!state.aiArchive.pending.length) {
    if (opts.manual) toast('当前没有待归档的题目', 'info')
    return { ok: true, processed: 0, failed: 0, mistakes: 0 }
  }
  if (!aiAutoAvailable()) {
    state.aiArchive.lastError = '尚未配置可用的 AI 模型'
    if (opts.manual) toast('请先在「设置 → AI 模型」选择并配置可用的 AI 模型', 'info')
    return { ok: false, error: 'no-ai' }
  }
  aiArchiveRunning = true; state.aiArchive.busy = true; state.aiArchive.lastError = ''
  let processed = 0, failed = 0, droppedFailures = 0, mistakes = 0, skipped = 0, aiWho = '', lastFail = ''
  const dropIds = new Set()
  const items = [...state.aiArchive.pending]
  try {
    for (const item of items) {
      if (dropIds.has(item.noteId)) continue
      if (!state.aiArchive.pending.some(x => x.noteId === item.noteId)) continue
      const note = state.notes.find(n => n.id === item.noteId)
      if (!note || note.deletedAt) { dropIds.add(item.noteId); continue }
      if (note.aiArchivedAt && !item.force) { skipped++; dropIds.add(item.noteId); continue }
      const res = await enrichNoteWithAi(note, {
        action: item.action || 'note', fresh: item.fresh !== false, questionText: item.questionText || '',
        silent: true, archive: true
      })
      if (res && res.ok) {
        processed++; mistakes += res.savedMistakes || 0
        aiWho = [res.provider, res.model].filter(Boolean).join(' · ') || aiWho
        dropIds.add(item.noteId)
      } else {
        item.attempts = (Number(item.attempts) || 0) + 1
        item.lastError = (res && res.error) || '整理失败'
        lastFail = item.lastError
        failed++
        // 连续失败 3 次后移出队列，避免同一道题反复消耗接口；其余保留到下一个周期重试
        if (item.attempts >= 3) { dropIds.add(item.noteId); droppedFailures++ }
      }
      persistArchiveQueue()
    }
  } finally {
    state.aiArchive.pending = state.aiArchive.pending.filter(x => !dropIds.has(x.noteId))
    persistArchiveQueue()
    const now = Date.now()
    state.aiArchive.lastRunAt = now
    state.aiArchive.processed += processed
    state.aiArchive.failed += failed
    state.aiArchive.nextRunAt = state.aiArchive.pending.length ? now + cfg.intervalMin * 60000 : 0
    const parts = []
    if (processed) parts.push(`已归档 ${processed} 篇`)
    if (skipped) parts.push(`跳过已整理 ${skipped} 篇`)
    if (failed) parts.push(droppedFailures === failed ? `${failed} 篇整理失败` : `${failed} 篇暂未成功，将自动重试`)
    state.aiArchive.lastSummary = parts.length ? parts.join('，') : '没有需要归档的内容'
    if (failed && !processed) state.aiArchive.lastError = lastFail || 'AI 整理失败'
    aiArchiveRunning = false; state.aiArchive.busy = false
  }
  if (!opts.silent && (processed || failed || skipped || opts.manual)) {
    const who = aiWho ? `（${aiWho}）` : ''
    if (processed) {
      toast(`AI 定时归档完成：已归档 ${processed} 篇${mistakes ? `，新增/更新 ${mistakes} 道错题` : ''}${who}`, 'success', mistakes ? '查看错题' : '查看笔记', mistakes ? () => setView('mistakes') : null)
    } else if (!failed && skipped) {
      toast(`AI 定时归档：已跳过 ${skipped} 篇已整理过的笔记`, 'info')
    } else {
      toast(`AI 定时归档：${failed} 篇${droppedFailures === failed ? '整理失败' : '暂未成功，将自动重试'}`, 'info')
    }
  }
  return { ok: processed > 0 || failed === 0, processed, failed, skipped, mistakes }
}
export function checkAiArchive(force = false) {
  const cfg = archiveConfig()
  if (!force && !cfg.enabled) return Promise.resolve({ ok: false, disabled: true })
  if (aiArchiveRunning || state.aiArchive.busy) return Promise.resolve({ ok: false, busy: true })
  if (!state.ready || !state.aiArchive.pending.length) return Promise.resolve({ ok: true, processed: 0 })
  const now = Date.now()
  if (!force) {
    if (!state.aiArchive.nextRunAt) state.aiArchive.nextRunAt = now + cfg.intervalMin * 60000
    if (now < state.aiArchive.nextRunAt) return Promise.resolve({ ok: true, waiting: true })
  }
  return runAiArchive({ force, manual: force })
}
export async function runAiArchiveNow() {
  return runAiArchive({ force: true, manual: true })
}

// ---------- V10.3 AI 学习整理：重点 / 关联知识 / 易错提醒 / 自测 / 错题 ----------
let aiEnrichChain = Promise.resolve()
function aiAutoAvailable() {
  const mode = state.ai && state.ai.mode
  if (!mode || mode === 'offline' || mode === 'manual') return false
  if (mode === 'auto') return !!(state.aiStatus && state.aiStatus.hasLocal)
  return true
}
export function aiAvailableSafe() { return aiAutoAvailable() }
function mistakeKey(m) {
  return String((m && (m.question || m.title)) || '').toLowerCase().replace(/[\s$\\{}]/g, '').slice(0, 180)
}
function questionCardOf(note) {
  return findCardDeep((note && note.doc && Array.isArray(note.doc.content)) ? note.doc.content : [], 'question')
}
function firstQuestionImage(note) {
  const q = questionCardOf(note)
  const img = (q && q.attrs && Array.isArray(q.attrs.images)) ? q.attrs.images[0] : null
  return img && img.rel ? img.rel : ''
}
export function hasVisionModel() {
  const ai = state.ai || {}
  const tm = ai.taskModels || {}
  const mode = ai.mode
  const has = (obj) => !!(obj && typeof obj === 'object' && String(obj.vision || '').trim())
  if (has(tm[mode])) return true
  if (typeof tm.vision === 'string' && tm.vision.trim()) return true
  if (mode === 'auto') return Object.keys(tm).some(k => k !== 'vision' && has(tm[k]))
  return false
}
async function readAssetDataUrl(rel) {
  if (!rel) return ''
  try {
    const res = await call('readAssetBase64', { rel }, 30000)
    return res && res.ok && res.dataUrl ? String(res.dataUrl) : ''
  } catch (e) { return '' }
}
// 收集原题卡片上的全部截图（最多 4 张），供视觉模型连同文字一起识别
function questionImageList(note) {
  const q = questionCardOf(note)
  const imgs = (q && q.attrs && Array.isArray(q.attrs.images)) ? q.attrs.images : []
  return imgs.filter(im => im && im.rel).slice(0, 4)
}
async function readVisionImages(note) {
  const out = []
  for (const im of questionImageList(note)) {
    const dataUrl = await readAssetDataUrl(im.rel)
    if (dataUrl) out.push({ rel: im.rel, dataUrl, caption: im.caption || '' })
  }
  return out
}
async function ocrAssetWithFallback(rel) {
  if (!rel) return { text: '', used: '', info: '' }
  // V11.5：公式 / LaTeX 识别由宿主全局策略统一负责，前端不再逐次强传 forceExternal/forceFormula；
  // 仅在首选结果不理想时以 forceEnhance 作为额外加成重试一次，全局开关关闭时宿主不会跑公式链路。
  const attempts = [{ rel }, { rel, forceEnhance: true }]
  let lastInfo = ''
  for (const a of attempts) {
    try {
      const res = await call('ocrAsset', a, 90000)
      if (res && res.info) lastInfo = res.info
      const rawText = res && res.ok ? String(res.text || '').trim() : ''
      const text = cleanQuestionText(rawText)
      if (text) return { text, used: a.forceEnhance ? 'enhanced' : 'standard', info: res && res.info ? res.info : '', raw: res }
    } catch (e) { /* 本次尝试失败则继续下一种 */ }
  }
  return { text: '', used: '', info: lastInfo }
}
async function recoverTextFromImages(rels) {
  const list = Array.isArray(rels) ? rels : [rels]
  for (const rel of list) {
    if (!rel) continue
    const r = await ocrAssetWithFallback(rel)
    if (r.text) return r.text
  }
  return ''
}
function applyRecoveredQuestionText(note, text) {
  if (!note || !text) return false
  const nodes = richFromText(text, { autoChem: true })
  const qCard = questionCardOf(note)
  if (qCard) qCard.content = nodes
  else {
    if (!note.doc || !Array.isArray(note.doc.content)) note.doc = { type: 'doc', content: [] }
    note.doc.content.unshift(card('question', '原始题目', nodes, { images: [], source: 'OCR 重新识别' }))
  }
  note.plain = plainFromDoc(note.doc)
  note.wordCount = countChars(note.plain)
  note.preview = previewOf(note.plain, 78)
  return true
}
async function recoverQuestionFromNote(note) {
  if (!note) return ''
  const qCard = questionCardOf(note)
  const rels = (qCard && qCard.attrs && Array.isArray(qCard.attrs.images) ? qCard.attrs.images : []).map(im => im && im.rel).filter(Boolean)
  if (!rels.length) return ''
  const text = await recoverTextFromImages(rels)
  if (text) applyRecoveredQuestionText(note, text)
  return text
}
function noteQuestionText(note, fallback = '') {
  const qCard = questionCardOf(note)
  const lines = []
  const walk = (node) => {
    if (!node) return
    if (node.type === 'text') lines.push(node.text || '')
    else if (node.type === 'mathInline') lines.push('$' + (node.attrs?.latex || '') + '$')
    else if (node.type === 'mathBlock') lines.push('\n$$' + (node.attrs?.latex || '') + '$$\n')
    else if (node.type === 'hardBreak') lines.push('\n')
    else if (Array.isArray(node.content)) {
      node.content.forEach(walk)
      if (node.type === 'paragraph' || node.type === 'heading' || node.type === 'listItem') lines.push('\n')
    }
  }
  if (qCard) (qCard.content || []).forEach(walk)
  const fromCard = cleanQuestionText(lines.join('').trim())
  const text = cleanQuestionText(fallback)
  if (text && (!fromCard || text.length >= Math.max(4, fromCard.length * 0.6))) return text
  if (fromCard) return fromCard
  if (qCard) return '' // 原题卡片为空或仅占位提示：不把其他卡片占位语误当题目
  const plain = sanitizePromptText(note.plain || '')
  return plain || cleanQuestionText(note.title || '')
}
async function saveAiMistakesForNote(note, result, opts = {}) {
  if (!result) return 0
  const should = (result.mistakes && result.mistakes.length) || opts.action === 'mistake'
  if (!should) return 0
  const qCard = findCardDeep(note.doc?.content, 'question')
  const firstImage = qCard?.attrs?.images?.[0]?.rel || ''
  const drafts = allAiMistakes(result, note, { question: opts.questionText || '', image: firstImage })
  let saved = 0
  for (const draft of drafts) {
    if (!draft || (!draft.question && !draft.title)) continue
    const key = mistakeKey(draft)
    const existing = state.mistakes.find(m => m.noteId === note.id && mistakeKey(m) === key)
    if (existing) {
      // 同一篇笔记重复整理：更新解析与答案，不重复建题
      if (draft.correctAnswer) existing.correctAnswer = draft.correctAnswer
      if (draft.reason) existing.reason = draft.reason
      if (draft.chapter) existing.chapter = draft.chapter
      if (draft.myAnswer && !existing.myAnswer) existing.myAnswer = draft.myAnswer
      try { await call('saveMistake', { mistake: JSON.parse(JSON.stringify(existing)) }) } catch (e) {}
      continue
    }
    const m = blankMistake({
      noteId: note.id,
      subject: subjectList.value.some(x => x.name === draft.subject) ? draft.subject : (note.subject || guessSubject(draft.question || note.title || '')),
      chapter: draft.chapter || '',
      title: (draft.title || titleFromText(draft.question || 'AI 错题')).slice(0, 60),
      question: draft.question || '',
      myAnswer: draft.myAnswer || '',
      correctAnswer: draft.correctAnswer || '',
      reason: draft.reason || '',
      image: draft.image || firstImage || '',
      masteryStars: 1
    })
    try {
      const res = await call('saveMistake', { mistake: m })
      state.mistakes.unshift((res && res.mistake) || m)
      saved++
    } catch (e) {}
  }
  return saved
}
function folderPathLabel(f) {
  if (!f) return ''
  const chain = [f.name || '']
  let cur = f
  let guard = 0
  while (cur && cur.parentId && guard++ < 6) {
    cur = state.folders.find(x => x.id === cur.parentId)
    if (!cur) break
    chain.unshift(cur.name || '')
  }
  return chain.filter(Boolean).join(' / ')
}
function resolveAiFolder(raw) {
  const want = String(raw || '').trim().replace(/^[「《\[【]+|[」》\]】]+$/g, '')
  if (!want) return null
  const norm = s => String(s || '').replace(/\s+/g, '').toLowerCase()
  const all = state.folders.filter(f => f && f.id && f.name)
  const w = norm(want)
  let f = all.find(x => norm(folderPathLabel(x)) === w) || all.find(x => norm(x.name) === w)
  if (f) return f
  const cands = all.filter(x => { const l = norm(folderPathLabel(x)); return l && (l.includes(w) || w.includes(l)) })
  return cands.length === 1 ? cands[0] : null
}
function applyStudyMeta(note, result, opts = {}) {
  const mf = (note.manualFields && typeof note.manualFields === 'object') ? note.manualFields : {}
  const badTitle = !!(note.title && note.title !== '未命名笔记' && isPlaceholderText(note.title))
  if (!mf.title) {
    const nextTitle = result.title && !isPlaceholderText(result.title) ? result.title.slice(0, 80) : ''
    if (nextTitle && (opts.fresh || !note.title || note.title === '未命名笔记' || badTitle)) {
      note.title = nextTitle
      if (note.id === state.currentId) state.titleDraft = note.title
    }
  }
  if (!mf.contentType && result.contentType) note.contentType = result.contentType
  const allowedSubjects = subjectList.value.map(s => s.name)
  if (!mf.subject && result.subject && allowedSubjects.includes(result.subject)) {
    if (opts.fresh || !note.subject || note.subject === '其他' || !allowedSubjects.includes(note.subject)) note.subject = result.subject
  }
  // 用户手动改过标签：AI 不再增删标签；否则合并 AI 标签并清掉旧版 OCR 失败时留下的“OCR缺失/待补充”类占位标签
  if (!mf.tags) {
    const aiTags = (Array.isArray(result.tags) ? result.tags : []).filter(t => t && !isPlaceholderText(t))
    const baseTags = (note.tags || []).filter(t => t && !isPlaceholderText(t))
    const merged = [...baseTags, ...aiTags]
    note.tags = [...new Set(merged.map(t => String(t || '').trim()).filter(Boolean))].slice(0, 12)
    note.aiTags = [...new Set(aiTags.map(t => String(t || '').trim()).filter(Boolean))].slice(0, 8)
  }
  // AI 直接归类：仅在用户未手动调整文件夹、且笔记尚未放文件夹或文件夹仍是上次 AI 归类结果时，按 AI 返回的文件夹名匹配已有文件夹
  const aiOwnedFolder = !!(note.folderId && note.aiFolderId && note.folderId === note.aiFolderId)
  if (!mf.folder && (!note.folderId || aiOwnedFolder) && result.folder) {
    const f = resolveAiFolder(result.folder)
    if (f && f.id !== note.folderId) {
      note.folderId = f.id
      note.aiFolderId = f.id
      note.aiFolderName = folderPathLabel(f)
    }
  }
}
async function runAiEnrichment(note, opts = {}) {
  if (!note) return { ok: false, error: '没有找到笔记' }
  const live = state.notes.find(n => n.id === note.id)
  if (!live || live.deletedAt) return { ok: false, error: '笔记已不存在' }
  // 后台定时归档只整理尚未 AI 整理过的新增笔记，避免旧的/已归档笔记被反复整理消耗 token
  if (opts.archive && !opts.force && live.aiArchivedAt) return { ok: true, skipped: true }
  let questionText = noteQuestionText(live, opts.questionText || '')
  // OCR 文字丢空/仅占位语时，先自动重新 OCR（普通 → 增强/外部）恢复题干
  if (!questionText.trim()) {
    const recovered = await recoverQuestionFromNote(live)
    if (recovered) {
      questionText = recovered
      if (live.id === state.currentId) { state.docRevision++; await saveNow() }
      else await persistNoteSilently(live)
    }
  }
  // 只要原题卡片有截图且配置了视觉模型，即使 OCR 文字存在也读取原图（最多 4 张），文字+图片一并送视觉模型
  const visionImages = hasVisionModel() ? await readVisionImages(live) : []
  if (!questionText.trim() && !visionImages.length) {
    const hasRel = !!firstQuestionImage(live)
    const errMsg = hasRel
      ? 'OCR 未识别到题目文字（已保留截图）。请点原题卡片上的「重新 OCR」或补全题干；也可在「设置 → AI 模型 → 任务模型分配 → 截图识题」配置支持图片的视觉模型，自动看图整理。'
      : '没有可供 AI 整理的文字内容'
    if (!opts.silent && opts.action === 'mistake') openMistakeModal(null, { ...prefillMistakeFromNote(live), question: '' })
    if (!opts.silent) toast(errMsg, 'info')
    return { ok: false, error: hasRel ? 'ocr-empty' : 'empty' }
  }
  state.aiEnrich = {
    active: true, noteId: live.id, title: live.title || '',
    detail: visionImages.length ? 'AI 正在识别题目截图并按当前选项卡整理…'
      : (opts.archive ? `AI 定时归档：正在按当前选项卡整理《${live.title || '未命名'}》…`
      : (opts.action === 'mistake' ? 'AI 正在识别题目并整理错题…' : 'AI 正在按当前笔记的选项卡、标题与功能要求整理…')),
    error: ''
  }
  // 单次整理：构造消息 → 调用 → 解析 → 归一化 → 一致性校验；不通过带 consistencyRetry 重试一次
  const enrichOne = async (sourceText, images, chunkNote) => {
    const contentHint = (live.manualFields && live.manualFields.contentType) ? live.contentType
      : ((opts.contentType === 'knowledge' || opts.contentType === 'question') ? opts.contentType : '')
    const aiTabs = resolveAiTabs(live.doc, { contentType: contentHint || live.contentType || 'question', tabsCustomized: !!live.tabsCustomized })
    const choiceOptions = isChoiceBlock({ options: opts.choiceOptions }) ? opts.choiceOptions : null
    const baseOpts = {
      title: live.title, subject: live.subject, action: opts.action,
      contentType: contentHint, choiceOptions: choiceOptions || undefined,
      tabs: aiTabs, subjects: subjectList.value.map(s => s.name),
      folders: state.folders.filter(f => f && f.name).map(f => folderPathLabel(f)).filter(Boolean),
      tagGroups: tagGroupList.value.map(g => ({ name: g.name, tags: g.tags.map(t => t.name) })),
      images: images.map(im => im.dataUrl),
      chunkNote: chunkNote || undefined
    }
    const callOnce = async (retry) => {
      const messages = buildStudyMessages(sourceText, { ...baseOpts, consistencyRetry: retry || undefined })
      let res = null
      try { res = await call('aiTaskAsync', { task: AI_STUDY_TASK, messages, mode: state.ai && state.ai.mode, modelKey: images.length ? 'vision' : 'organize' }, 180000) }
      catch (e) { res = { ok: false, error: e && e.message ? e.message : String(e) } }
      if (!res || !res.ok || res.manual || !res.text) {
        const why = (res && res.error) || (res && res.manual ? '当前为复制桥接模式' : (res && res.offline ? '未检测到可用模型' : 'AI 未返回内容'))
        throw new Error(why)
      }
      const parsed = parseStudyJson(res.text)
      if (!parsed) throw new Error('AI 返回内容不是有效 JSON')
      const result = normalizeStudyResult(parsed, { text: sourceText, title: live.title, subject: live.subject, subjects: subjectList.value.map(s => s.name), contentType: contentHint, choiceOptions: choiceOptions || undefined })
      return { result, res }
    }
    let callResult = await callOnce(false)
    let result = callResult.result
    let res = callResult.res
    let consistency = sourceText.trim() ? checkStudyConsistency(sourceText, result) : { ok: true, score: 1, issues: [] }
    if (!consistency.ok) {
      // 一致性未通过：带 consistencyRetry 提示再重试一次，仍不通过则抛错，不写入 live
      callResult = await callOnce(true)
      result = callResult.result; res = callResult.res
      consistency = sourceText.trim() ? checkStudyConsistency(sourceText, result) : { ok: true, score: 1, issues: [] }
    }
    if (!consistency.ok) {
      const err = new Error('一致性校验未通过：' + (consistency.issues || []).join('；'))
      err.inconsistent = true
      throw err
    }
    return { result, consistency, provider: res.provider || '', model: res.model || '' }
  }

  try {
    const blocks = splitQuestionBlocks(questionText)
    let results
    if (blocks.length > 1) {
      // 逐题隔离：每个题目块单独整理；图片数与题数一致时只配对应图片，否则全部图片带 caption 传入，避免串题
      const per = []
      blocks.forEach((block, bi) => {
        const images = visionImages.length === blocks.length ? [visionImages[bi]] : visionImages
        per.push(enrichOne(block.text, images, `第 ${bi + 1}/${blocks.length} 题`))
      })
      results = await Promise.all(per)
    } else {
      // 长文不截断：题干 >4200 字按 splitLongText 分段，逐段调用 AI 并 normalize，再合并
      const chunks = questionText.length > 4200 ? splitLongText(questionText, 4200) : [questionText]
      results = []
      for (let i = 0; i < chunks.length; i++) {
        results.push(await enrichOne(chunks[i], visionImages, chunks.length > 1 ? `第 ${i + 1}/${chunks.length} 段` : undefined))
      }
    }
    // 合并各题/各段结果
    const merged = mergeStudyResults(results.map(r => r.result))
    // 保存 live 前统一做一致性校验：source 原文 vs 合并结果；明显跑题则中止，不写 live.doc/live.plain/错题库
    const consistencySummary = questionText.trim() ? checkStudyConsistency(questionText, merged) : { ok: true, score: 1, issues: [] }
    if (!consistencySummary.ok) {
      const err = new Error('一致性校验未通过：' + (consistencySummary.issues || []).join('；'))
      err.inconsistent = true
      throw err
    }
    const contentHint = (live.manualFields && live.manualFields.contentType) ? live.contentType
      : ((opts.contentType === 'knowledge' || opts.contentType === 'question') ? opts.contentType : '')
    const aiTabs = resolveAiTabs(live.doc, { contentType: contentHint || live.contentType || 'question', tabsCustomized: !!live.tabsCustomized })
    const hasLegacy = !!(merged.core.length || merged.related.length || merged.pitfalls.length || merged.quiz.length || merged.question)
    const hasCustom = (merged.cards || []).some(c => c && ((c.items && c.items.length) || (c.text && String(c.text).trim()) || (c.quiz && c.quiz.length)))
    if (aiTabs.length && !hasLegacy && !hasCustom) {
      throw new Error('AI 没有返回可用的选项卡内容')
    }
    const tabReport = { updated: [], missing: [], preserved: [] }
    const doc = composeStudyDoc(merged, live.doc, { fallbackText: questionText, sourceTitle: live.title, badge: 'AI 整理', tabs: aiTabs, report: tabReport })
    // 原题保护：composeStudyDoc 优先保留旧原题卡片/fallbackText，AI result.question 不会覆盖 live 原题；这里也不把 result.question 写回 live
    live.doc = doc
    live.plain = plainFromDoc(doc)
    live.wordCount = countChars(live.plain)
    live.preview = previewOf(live.plain, 78)
    applyStudyMeta(live, merged, opts)
    // 归档记录：无论定时归档、关闭定时后的立即整理还是手动「AI 整理」，都写入归档时间、模型与知识点
    live.aiArchivedAt = localStamp()
    const whoParts = results.map(r => [r.provider, r.model].filter(Boolean).join(' · ')).filter(Boolean)
    live.aiArchivedBy = whoParts[0] || 'AI'
    live.knowledgePoints = [...new Set([
      ...(merged.tags || []),
      ...((merged.mistakes || []).map(m => m.chapter).filter(Boolean))
    ])].slice(0, 12)
    if (live.id === state.currentId) {
      state.docRevision++
      state.save.status = 'dirty'
      await saveNow()
    } else {
      await persistNoteSilently(live)
    }
    // V11.0：纯知识点不自动收录错题，也不生成“同类错题”；仅题目类笔记按 AI 结果入库（一致性通过后才写入错题库）
    const isKnowledge = live.contentType === 'knowledge' || merged.contentType === 'knowledge'
    const savedMistakes = isKnowledge ? 0 : await saveAiMistakesForNote(live, merged, { action: opts.action, questionText })
    const who = whoParts[0] || 'AI'
    const missingTabs = (tabReport.missing || []).filter(Boolean)
    const missingTip = missingTabs.length
      ? `；但未返回「${missingTabs.slice(0, 3).join('、')}」${missingTabs.length > 3 ? '等' : ''}，已保留原内容，可补充更具体的要求后重试`
      : ''
    if (!opts.silent) {
      if (opts.action === 'mistake') {
        toast((savedMistakes ? `AI 已整理并收录 ${savedMistakes} 道错题（${who}）` : `AI 已整理（${who}）`) + missingTip, missingTabs.length ? 'info' : 'success', '查看错题', () => setView('mistakes'))
      } else {
        toast((savedMistakes ? `AI 已生成重点/关联/易错/自测，并收录 ${savedMistakes} 道错题（${who}）` : (isKnowledge ? `AI 已整理知识点卡片（${who}）` : `AI 已生成重点/关联/易错/自测（${who}）`)) + missingTip, missingTabs.length ? 'info' : 'success')
      }
    }
    return { ok: true, ai: true, provider: results[0].provider || '', model: results[0].model || '', result: merged, savedMistakes, consistency: consistencySummary }
  } catch (e) {
    const msg = e && e.message ? e.message : String(e)
    if (!opts.silent) {
      if (opts.action === 'mistake') openMistakeModal(null, { ...prefillMistakeFromNote(live), question: questionText.slice(0, 800) })
      toast('AI 整理失败：' + msg + '，已保留本地卡片', 'error')
    }
    return { ok: false, error: (e && e.inconsistent) ? 'inconsistent' : msg, fallback: true }
  } finally {
    if (state.aiEnrich.noteId === live.id) state.aiEnrich = { active: false, noteId: '', title: '', detail: '', error: '' }
  }
}
export function enrichNoteWithAi(note, opts = {}) {
  const run = () => runAiEnrichment(note, opts)
  const p = aiEnrichChain.then(run, run)
  aiEnrichChain = p.catch(() => {})
  return p
}
export async function enrichCurrentNote() {
  const n = current.value
  if (!n) { toast('请先打开一篇笔记', 'info'); return { ok: false } }
  if (!aiAutoAvailable()) { toast('请先在「设置 → 模型内核」选择并配置可用的 AI 模型', 'info'); return { ok: false, error: 'no-ai' } }
  return enrichNoteWithAi(n, { action: 'note', fresh: false })
}
export function bumpDocRevision() { state.docRevision++ }

export async function reviewMistake(id, rating, meta = {}) {
  const m = state.mistakes.find(x => x.id === id); if (!m) return null
  const now = Date.now()
  const patch = schedule(m, rating, now, meta)
  const updated = { ...JSON.parse(JSON.stringify(m)), ...patch }
  const i = state.mistakes.findIndex(x => x.id === id)
  const oldMistake = JSON.parse(JSON.stringify(m))
  const oldLog = Array.isArray(state.reviewLog) ? state.reviewLog.slice() : []
  state.mistakes[i] = updated
  if (!Array.isArray(state.reviewLog)) state.reviewLog = []
  state.reviewLog.push({ id, rating: Number(rating) || 4, at: now, responseMs: Number.isFinite(Number(meta.responseMs)) ? Math.max(0, Math.round(Number(meta.responseMs))) : 0, subject: updated.subject || '其他', chapter: updated.chapter || '' })
  if (state.reviewLog.length > 1000) state.reviewLog = state.reviewLog.slice(-1000)
  saveReviewLog(state.reviewLog)
  try {
    const res = await call('saveMistake', { mistake: updated })
    if (!res || res.ok === false || !res.mistake) throw new Error((res && res.error) || '保存失败')
    const k = state.mistakes.findIndex(x => x.id === id)
    if (k >= 0) state.mistakes[k] = res.mistake
    return state.mistakes[k]
  } catch (e) {
    // 写库失败：回滚错题调度和复习日志，避免界面看似评分成功、刷新后又丢失
    const k = state.mistakes.findIndex(x => x.id === id)
    if (k >= 0) state.mistakes[k] = oldMistake
    state.reviewLog = oldLog
    saveReviewLog(oldLog)
    throw e
  }
}
export async function patchMistake(id, patch, message = '已更新错题') {
  const m = state.mistakes.find(x => x.id === id); if (!m) return null
  const updated = { ...JSON.parse(JSON.stringify(m)), ...patch, updatedAt: localStamp() }
  const i = state.mistakes.findIndex(x => x.id === id)
  const old = JSON.parse(JSON.stringify(m))
  state.mistakes[i] = updated
  try {
    const res = await call('saveMistake', { mistake: updated })
    if (!res || res.ok === false || !res.mistake) throw new Error((res && res.error) || '保存失败')
    const k = state.mistakes.findIndex(x => x.id === id)
    if (k >= 0) state.mistakes[k] = res.mistake
  } catch (e) {
    state.mistakes[i] = old
    toast('更新错题失败：' + (e && e.message ? e.message : e), 'error')
    return null
  }
  if (message) toast(message, 'success')
  return state.mistakes[i]
}
export async function suspendMistake(id, flag = true) {
  const cur = state.mistakes.find(x => x.id === id)
  const res = await patchMistake(id, { suspended: !!flag }, flag ? '已暂停该题（不再进入每日复习）' : '已恢复该题到复习队列')
  if (!res) return null
  if (flag && state.modals.review) {
    const r = state.modals.review
    r.queueIds = r.queueIds.filter(x => x !== id)
    if (r.index >= r.queueIds.length) r.index = Math.max(0, r.queueIds.length - 1)
    persistReviewSession()
  }
  return res
}
export async function togglePinMistake(id) {
  const m = state.mistakes.find(x => x.id === id); if (!m) return null
  return patchMistake(id, { pinned: !m.pinned }, m.pinned ? '已取消置顶' : '已置顶：每次复习优先安排')
}
export async function resetMistakeProgress(id) {
  const res = await patchMistake(id, {
    reps: 0, lapses: 0, stability: 0, difficulty: 0, lastRating: 0, lastReviewAt: null, dueAt: Date.now(),
    intervalDays: 0, masteryStars: 1, consecutiveWrong: 0, correctStreak: 0, leech: false, history: [], totalReviewMs: 0
  }, '已重置该题复习进度')
  return res
}
export function startReview(opts = {}) {
  const scope = opts.scope || (opts.all ? 'all' : (opts.ids && !opts.all ? 'all' : 'due'))
  const now = Date.now()
  const dailyLimit = Number(state.settings.dailyReviewLimit) || 20
  const reviewed = reviewedTodayCount(state.reviewLog, now)
  const queue = buildReviewQueue(state.mistakes, {
    scope, subject: opts.subject || '', chapter: opts.chapter || '', ids: opts.ids || null,
    dailyLimit, reviewedToday: reviewed, includeSuspended: !!opts.includeSuspended, interleave: opts.interleave !== false, now
  })
  if (!queue.length) {
    if (scope === 'due' && reviewed >= dailyLimit && dueMistakes.value.length > 0) toast(`今日已复习 ${reviewed} 题，达到每日上限 ${dailyLimit} 题；可在设置中调高或选择「复习全部错题」`, 'info')
    else if (scope === 'due') toast('今天没有到期错题，可以先复习全部错题或做几道新题', 'info')
    else toast('当前筛选下没有可复习的错题', 'info')
    return null
  }
  const planSubjects = {}
  for (const q of queue) planSubjects[q.subject] = (planSubjects[q.subject] || 0) + 1
  state.modals.review = {
    queueIds: queue.map(q => q.id), index: 0, revealed: false, results: [], mode: scope, scope,
    startedAt: now, plan: { total: queue.length, subjects: planSubjects, subject: opts.subject || '', estimatedMin: Math.max(1, Math.round(queue.length * 1.5)), reviewedBefore: reviewed, dailyLimit },
    requeues: {}, relearnCount: {}, responseStartAt: now, lastRateAt: 0
  }
  state.nav.view = 'review'
  persistReviewSession()
  return state.modals.review
}
export async function undoReviewResult(entry) {
  if (!entry || !entry.id) return false
  const i = state.mistakes.findIndex(x => x.id === entry.id)
  if (i < 0 || !entry.prev) return false
  state.mistakes[i] = JSON.parse(JSON.stringify(entry.prev))
  try { await call('saveMistake', { mistake: state.mistakes[i] }) } catch (e) {}
  if (Array.isArray(state.reviewLog) && entry.logAt) {
    const j = state.reviewLog.findIndex(x => x.id === entry.id && x.at === entry.logAt)
    if (j >= 0) state.reviewLog.splice(j, 1)
    saveReviewLog(state.reviewLog)
  }
  return true
}
export async function askAiAboutMistake(id, mode = 'explain') {
  const m = state.mistakes.find(x => x.id === id); if (!m) return null
  toggleRight(true)
  const profileHint = getSubjectProfile(m.subject || guessSubject(m.question || m.title || '')).tips?.ai || ''
  const kind = mode === 'similar' ? '请生成一道同知识点变式题，并给出答案、解析与易错点。'
    : mode === 'why' ? '请分析我为什么反复做错，指出错因链、正确思维路径和 2 条防错提醒。'
      : '请给出这道题的完整解析：关键知识点、正确解法、我的错因与防错提醒。'
  const question = `【错题追问｜${m.subject || '其他'}${m.chapter ? ' · ' + m.chapter : ''}】${kind}\n题目：${m.question || m.title || ''}\n参考答案：${m.correctAnswer || '（未填写）'}\n我的答案：${m.myAnswer || '（未填写）'}\n我的错因：${m.reason || '（未填写）'}\n学科要求：${profileHint}`
  state.nav.view = 'review'
  setTimeout(() => { runAi('followup', { question }).catch(() => {}) }, 60)
  return question
}
// 预留入口：复习会话当前由 Review 页内按钮启动，宿主 openReview 事件只负责切换视图；
// 此函数为空操作占位，后续如需自动开启复习会话在此实现，调用方不依赖其副作用。
export function maybeStartReview() { /* 预留：见上方注释 */ }

// ---------- inbox ----------
export async function deleteInboxItem(id) {
  try {
    const res = await call('deleteInboxItem', { id })
    if (res && res.ok === false) throw new Error(res.error || '删除失败')
  } catch (e) { toast('移除收集项失败：' + (e && e.message ? e.message : e), 'error'); return false }
  state.inbox = state.inbox.filter(x => x.id !== id)
  toast('已移除收集项', 'info')
  return true
}
export async function saveInboxItem(item) {
  const i = state.inbox.findIndex(x => x.id === item.id)
  const old = i >= 0 ? state.inbox[i] : null
  if (i >= 0) state.inbox[i] = item; else state.inbox.unshift(item)
  try {
    const res = await call('saveInboxItem', { item })
    if (res && res.ok === false) throw new Error(res.error || '保存失败')
  } catch (e) {
    if (old) { const k = state.inbox.findIndex(x => x.id === item.id); if (k >= 0) state.inbox[k] = old }
    else state.inbox = state.inbox.filter(x => x.id !== item.id)
    toast('保存收集项失败：' + (e && e.message ? e.message : e), 'error')
    return false
  }
  return true
}
export async function mergeInboxItems(items, folderId = null) {
  if (!items || !items.length) return null
  // 用 mergeCaptureItems 保留多图/多题一一对应：按条目顺序生成【题目 n】块，图片带 caption/itemIndex
  const merged = mergeCaptureItems(items)
  const text = merged.text || ''
  const images = Array.isArray(merged.images) ? merged.images : []
  const shots = images.map(im => ({ rel: im.rel, kind: 'image', text: im.caption || '', caption: im.caption || '', itemIndex: im.itemIndex }))
  const annotationPages = Array.isArray(merged.annotationPages) ? merged.annotationPages : []
  const subjects = [...new Set(items.map(x => x && x.subject).filter(Boolean))]
  const subject = subjects.length === 1 ? subjects[0] : ''
  const title = items.length === 1 ? (items[0].title || '') : (items[0].title || '收集整理').replace(/^WPS 截图 · /, '') + ' 等 ' + items.length + ' 项'
  const note = await consumeCapture({ action: 'note', shots, text, title, subject, folderId, annotationPages, fromInbox: true })
  if (!note) return null
  for (const it of items) await deleteInboxItem(it.id)
  state.nav.view = 'inbox'
  return note
}

// ---------- capture ----------
export async function consumeCapture(payload) {
  if (!payload) return null
  const shots = (payload.shots || []).filter(s => s && (s.rel || s.text))
  let text = cleanQuestionText(payload.text || shots.map(s => s.text || '').filter(Boolean).join('\n'))
  // V10.9.1：OCR 文本丢空时，自动用截图重新识别（普通 → 增强/外部），避免生成只有占位提示的空卡片
  if (!text && shots.length) {
    const recovered = await recoverTextFromImages(shots.map(s => s.rel).filter(Boolean))
    if (recovered) {
      text = recovered
      shots.forEach(s => { if (s.rel && !cleanQuestionText(s.text || '')) s.text = recovered })
    }
  }
  const allowedSubjects = subjectList.value.map(s => s.name)
  const ctype = payload.contentType ? normalizeContentType(payload.contentType, text) : detectContentType(text)
  const explicitSubject = payload.subjectManual && payload.subject && allowedSubjects.includes(payload.subject) ? payload.subject : ''
  const localSubject = explicitSubject || pickSubjectForText(text, allowedSubjects, { title: payload.title || '' })
  // 截图按顺序带上 caption，保证多图/多题与【题目 n】块一一对应，不串题
  const images = shots.filter(s => s.rel).map(s => ({ rel: s.rel, caption: s.caption || s.text || '' }))
  const info = structuredDocFromText(text, images, payload.title || '', { contentType: ctype, subject: localSubject })
  // V10.9-M：来自收集箱/错题画板的手写批注随截图一起进入原题卡片
  if (Array.isArray(payload.annotationPages) && payload.annotationPages.length) {
    const qCard = findCardDeep(info.doc.content, 'question')
    if (qCard) qCard.attrs.annotationPages = JSON.parse(JSON.stringify(payload.annotationPages))
  }
  const now = localStamp()
  const note = {
    id: uid('n'), title: payload.title || info.title, subject: localSubject || info.subject, folderId: payload.folderId || null,
    contentType: ctype,
    tags: info.tags, favorite: false, createdAt: now, updatedAt: now, deletedAt: null,
    doc: info.doc, plain: info.plain, wordCount: countChars(info.plain), preview: previewOf(info.plain, 78), source: shots.length ? '截图收集' : '文本摘录',
    manualFields: payload.folderId ? { folder: true } : undefined
  }
  await flushSave()
  const prevCurrentId = state.currentId
  const prevNavView = state.nav.view
  state.notes.unshift(note)
  const background = payload.background === true
  if (!background) {
    state.nav.view = 'notes'; state.nav.subject = ''; state.nav.folderId = ''; state.nav.tag = ''; state.nav.tagGroup = ''
    setCurrentNoteLocal(note.id)
  }
  // saveNote 会刷新 updatedAt 与历史版本；保存失败时回滚本地笔记，避免调用方删除收集项导致内容丢失
  let saveOk = false
  let saveErr = ''
  try {
    const res = await call('saveNote', { note: snapshotNote(note) })
    if (res && res.note) { note.updatedAt = res.note.updatedAt; saveOk = true }
    else saveErr = (res && res.error) || '宿主未返回已保存笔记'
  } catch (e) { saveErr = (e && e.message) ? e.message : String(e) }
  if (!saveOk) {
    state.notes = state.notes.filter(x => x.id !== note.id)
    if (!background) {
      state.nav.view = prevNavView
      setCurrentNoteLocal(prevCurrentId)
    }
    toast('保存笔记失败，收集内容仍保留：' + saveErr, 'error')
    return null
  }
  if (String(payload.id || '').startsWith('capture_')) {
    try {
      const ack = await call('deleteInboxItem', { id: payload.id })
      if (ack?.ok) state.inbox = state.inbox.filter(it => it.id !== payload.id)
    } catch { toast('已保存笔记，收集箱保留了一份副本', 'info') }
  }
  const isMistake = payload.action === 'mistake'
  const wantAi = payload.useAi !== false && aiAutoAvailable()
  const archiveCfg = archiveConfig()
  if (wantAi) {
    if (archiveCfg.enabled) {
      // V10.3.1-M：截图只保存并进入后台队列，不立刻调用 AI；由定时归档按设定周期统一整理题目与知识点
      enqueueAiArchive(note, { action: isMistake ? 'mistake' : 'note', fresh: true, questionText: text })
      const mins = archiveCfg.intervalMin
      toast(isMistake
        ? `错题已收进后台，AI 将在约 ${mins} 分钟内定时整理并归档…`
        : (shots.length > 1 ? `已合并 ${shots.length} 张截图收进后台，AI 将在约 ${mins} 分钟内定时整理并归档…` : `已收进后台，AI 将在约 ${mins} 分钟内定时整理重点、关联、易错、自测并归档…`), 'info')
    } else {
      toast(isMistake ? '已识别错题，AI 正在整理解析与错因…' : (shots.length > 1 ? `已合并 ${shots.length} 张截图，AI 正在整理学习卡片…` : '已接入 AI，正在生成重点、关联、易错、自测与错题…'), 'info')
      await enrichNoteWithAi(note, { action: isMistake ? 'mistake' : 'note', fresh: true, questionText: text })
    }
  } else {
    toast(shots.length > 1 ? `已合并 ${shots.length} 张截图为一篇笔记` : '已整理为一篇新笔记', 'success')
    if (isMistake) {
      if (!background) openMistakeModal(null, { ...prefillMistakeFromNote(note), question: text.slice(0, 600) })
      toast('当前未启用在线 AI，已打开本地错题确认；配置 AI 后会自动识别并生成解析', 'info')
    } else if (payload.useAi !== false && (payload.action === 'note' || payload.autoAi)) {
      toast('当前未启用在线 AI，已生成本地卡片；在「设置 → 模型内核」配置 AI 后会自动整理', 'info')
    }
  }
  return note
}

// ---------- import ----------
export async function importFilesAsNote() {
  if (state.booting) return
  let res
  try { res = await call('importFiles', {}, 60000) } catch (e) { toast('导入失败：' + (e.message || e), 'error'); return }
  if (!res || res.canceled || !res.items || !res.items.length) return
  // 宿主把读取 / 解码失败的条目连同 error 一并放入 items；前端先分离失败项，避免空内容混进新笔记
  const failedItems = res.items.filter(i => i && i.error)
  const okItems = res.items.filter(i => i && !i.error)
  if (!okItems.length) { showImportReport(failedItems, '导入失败'); return }
  toast('正在识别导入的图片与文本…', 'info')
  const shots = []; const texts = []
  const ocrEmpty = []
  for (const it of okItems) {
    if (it.kind === 'image') {
      let text = '', ocrTables = []
      try { const ocr = await call('ocrAsset', { rel: it.rel }, 120000); if (ocr && ocr.ok) { text = ocr.text || ''; ocrTables = ocr.tables || [] } } catch (e) {}
      shots.push({ rel: it.rel, kind: 'image', text, caption: it.name || '' })
      if (text) texts.push(text)
      for (const tb of ocrTables) texts.push(tb)
      if (!text && !ocrTables.length) ocrEmpty.push({ name: it.name || it.rel || '图片', rel: it.rel, error: '图片识别为空，未提取到文字' })
    } else if (it.text) {
      texts.push(it.text)
      shots.push({ rel: null, kind: 'text', text: it.text })
    }
  }
  failedItems.push(...ocrEmpty)
  const text = texts.join('\n')
  const allowedSubjects = subjectList.value.map(s => s.name)
  const ctype = detectContentType(text)
  const localSubject = pickSubjectForText(text, allowedSubjects, { title: okItems.find(i => i.kind === 'image')?.name?.replace(/\.[^.]+$/, '') || '' })
  const info = structuredDocFromText(text, shots.filter(s => s.rel), okItems.find(i => i.kind === 'image')?.name?.replace(/\.[^.]+$/, '') || '', { contentType: ctype, subject: localSubject })
  const now = localStamp()
  const note = {
    id: uid('n'), title: info.title || '导入资料', subject: localSubject || info.subject, folderId: null, contentType: ctype, tags: info.tags, favorite: false,
    createdAt: now, updatedAt: now, deletedAt: null, doc: info.doc, plain: info.plain,
    wordCount: countChars(info.plain), preview: previewOf(info.plain, 78), source: '导入资料'
  }
  await flushSave()
  const prevCurrentId = state.currentId
  const prevNavView = state.nav.view
  state.notes.unshift(note)
  state.nav.view = 'notes'; state.nav.subject = ''; state.nav.folderId = ''; state.nav.tag = ''; state.nav.tagGroup = ''; state.nav.recent = false
  setCurrentNoteLocal(note.id)
  const saved = await call('saveNote', { note: snapshotNote(note) }).catch(() => null)
  if (!saved || !saved.note) {
    // 写盘失败：回滚内存状态，不把未持久化笔记留在本地，也不登记进 AI 归档队列（与 consumeCapture 口径一致）
    state.notes = state.notes.filter(x => x.id !== note.id)
    state.nav.view = prevNavView
    setCurrentNoteLocal(prevCurrentId)
    failedItems.push({ name: note.title, rel: null, error: '笔记保存失败，已撤销本地草稿' })
    showImportReport(failedItems, '导入失败')
    toast('保存笔记失败，导入草稿已撤销', 'error')
    return null
  }
  note.updatedAt = saved.note.updatedAt
  if (failedItems.length) showImportReport(failedItems, '部分资料导入失败')
  else toast(`已导入 ${shots.length} 项资料，并整理为《${note.title}》`, 'success')
  // 新导入的资料视为新增笔记：仅在开启定时归档且 AI 可用时入队，已有旧笔记不会被扫描重整理
  if (aiAutoAvailable() && archiveConfig().enabled) {
    enqueueAiArchive(note, { action: 'note', fresh: true, questionText: cleanQuestionText(text) })
    toast(`AI 将在约 ${archiveConfig().intervalMin} 分钟内整理这篇新导入的笔记…`, 'info')
  }
  return note
}

// ============================================================
// V11.0 资料库：PDF / Word 拖入导入、阅读刷题、增量整理与手动编辑保护
// ============================================================
const docSaveTimers = {}
const docSaveChains = new Map()

function findDoc(docId) { return state.documents.find(d => d && d.id === docId) || null }

function upsertDocLocal(meta) {
  if (!meta || !meta.id) return null
  const i = state.documents.findIndex(d => d && d.id === meta.id)
  if (i >= 0) state.documents.splice(i, 1, meta); else state.documents.unshift(meta)
  return state.documents.find(d => d.id === meta.id) || meta
}

// 同一份资料的写库严格串行，并在真正发送时取最新内存快照，避免进度/整理结果被旧快照覆盖。
function persistDocMeta(doc) {
  if (!doc || !doc.id) return Promise.resolve(false)
  const id = doc.id
  const prev = docSaveChains.get(id) || Promise.resolve(false)
  const task = prev.catch(() => false).then(async () => {
    const live = findDoc(id) || doc
    if (!findDoc(id)) return false
    try {
      const snap = JSON.parse(JSON.stringify({ ...live, parseProgress: undefined }))
      const res = await call('docSaveMeta', { doc: snap }, 45000)
      return !(res && res.ok === false)
    } catch (e) { return false }
  }).finally(() => { if (docSaveChains.get(id) === task) docSaveChains.delete(id) })
  docSaveChains.set(id, task)
  return task
}

function scheduleSaveDoc(doc, delay = 500) {
  if (!doc || !doc.id) return
  clearTimeout(docSaveTimers[doc.id])
  docSaveTimers[doc.id] = setTimeout(() => {
    delete docSaveTimers[doc.id]
    persistDocMeta(findDoc(doc.id) || doc)
  }, delay)
}

// 立即冲刷资料自动保存（含排队中的定时器与在途写库），供失焦/关闭/备份/手动保存调用。
export async function flushDocSaves(docId = '') {
  const ids = docId ? [docId] : Array.from(new Set([...Object.keys(docSaveTimers), ...docSaveChains.keys()]))
  for (const id of ids) {
    const timer = docSaveTimers[id]
    if (!timer) continue
    clearTimeout(timer)
    delete docSaveTimers[id]
    const d = findDoc(id)
    if (d) persistDocMeta(d)
  }
  const latest = (docId ? [docId] : ids).map(id => docSaveChains.get(id)).filter(Boolean)
  if (latest.length) await Promise.allSettled(latest)
}

// V11.0.5：启动/刷新资料库时修复旧版本留下的坏答案与不一致进度（只修明显坏数据，不触碰正常作答）。
function sanitizeLoadedDocs(docs) {
  for (const doc of (docs || [])) {
    if (!doc || !Array.isArray(doc.blocks)) continue
    let changed = false
    if (doc.progress && typeof doc.progress === 'object' && !Array.isArray(doc.progress)) {
      const validIds = new Set(doc.blocks.map(b => b && b.id).filter(Boolean))
      const pruned = {}
      let dropped = false
      for (const k of Object.keys(doc.progress)) {
        if (validIds.has(k)) pruned[k] = doc.progress[k]
        else dropped = true
      }
      if (dropped) { doc.progress = pruned; changed = true }
    }
    const legacyRepairs = []
    // V11.3.7：旧文档里的“波长 0.4 A”恢复为 Å；已解析 PDF 触发一次 V11.3.7 版面/公式回填
    for (const b of doc.blocks) {
      if (!b) continue
      if (typeof b.text === 'string') { const nt = normalizeAngstromText(b.text); if (nt !== b.text) { b.text = nt; changed = true } }
      if (typeof b.rawText === 'string') { const nt = normalizeAngstromText(b.rawText); if (nt !== b.rawText) { b.rawText = nt; changed = true } }
      if (Array.isArray(b.options)) {
        for (const o of b.options) {
          if (!o || typeof o.text !== 'string') continue
          const nt = normalizeAngstromText(o.text)
          if (nt !== o.text) { o.text = nt; changed = true }
        }
      }
    }
    if (doc.kind === 'pdf' && doc.status === 'parsed' && doc.layoutV118 !== true && (doc.pages || []).some(p => p && p.ocrRel)) {
      if (doc.layoutV116) { doc.layoutV116 = false; changed = true }
    }
    for (const b of doc.blocks) {
      if (!b || b.type !== 'question' || !isChoiceBlock(b)) continue
      const rawBefore = String(b.answer || '').trim()
      const progBefore = doc.progress && doc.progress[b.id] ? { ...doc.progress[b.id] } : null
      const bChanged = sanitizeChoiceBlock(b)
      if (bChanged) {
        changed = true
        const rr = reconcileBlockProgress(doc, b)
        if (rr.changed) {
          if (progBefore && progBefore.grade === 'wrong' && rr.grade !== 'wrong') {
            legacyRepairs.push({ block: b, oldAnswer: rawBefore, oldMyAnswer: progBefore.myAnswer })
          }
        }
      }
    }
    if (changed) {
      scheduleSaveDoc(doc, 350)
      for (const rep of legacyRepairs) cleanupLegacyBlockMistake(doc, rep.block, rep.oldAnswer, rep.oldMyAnswer)
    }
  }
}

export function openDocument(docId, focus = null) {
  const d = findDoc(docId)
  if (!d) { toast('找不到这份资料，可能已被删除', 'info'); return false }
  state.docFocus = focus ? { ...focus, at: Date.now() } : null
  openDocumentById(docId)
  return true
}
function openDocumentById(docId) {
  state.activeDocId = docId
  state.lastDocId = docId
  state.nav.view = 'docs'
  state.nav.recent = false
  state.nav.subject = ''; state.nav.folderId = ''; state.nav.tag = ''; state.nav.tagGroup = ''; state.nav.search = ''
  const opened = findDoc(docId)
  if (opened) scheduleLayoutBackfill(opened)
}
export function closeDocument() {
  state.activeDocId = null
  state.docFocus = null
  setView('notes')
}

export async function refreshDocs() {
  try {
    const res = await call('docsList', {}, 15000)
    if (res && Array.isArray(res.docs)) {
      state.documents = res.docs
      sanitizeLoadedDocs(state.documents)
    }
  } catch (e) {}
}

export async function updateDocMeta(docId, patch, silent = true) {
  const doc = findDoc(docId)
  if (!doc) return
  const p = { ...(patch || {}) }
  if (Object.prototype.hasOwnProperty.call(p, 'subject') && !Object.prototype.hasOwnProperty.call(p, 'subjectManual')) {
    p.subjectManual = !!String(p.subject || '').trim()
  }
  if (p.subjectManual === false) p.subject = ''
  Object.assign(doc, p)
  if (Object.prototype.hasOwnProperty.call(p, 'subject') && !doc.subject) doc.subjectManual = false
  const ok = await persistDocMeta(doc)
  if (!silent) toast(ok ? '资料信息已保存' : '保存失败，请检查数据目录权限', ok ? 'success' : 'error')
}

export async function deleteDocument(docId) {
  const doc = findDoc(docId)
  if (!doc) return false
  clearTimeout(docSaveTimers[docId])
  delete docSaveTimers[docId]
  const inFlight = docSaveChains.get(docId)
  if (inFlight) { try { await inFlight } catch (e) {} }
  try {
    const res = await call('docDelete', { id: docId }, 30000)
    if (res && res.ok === false) throw new Error(res.error || '删除失败')
  } catch (e) { toast('删除资料失败：' + (e && e.message ? e.message : e), 'error'); return false }
  state.documents = state.documents.filter(d => d.id !== docId)
  if (state.activeDocId === docId) state.activeDocId = null
  if (state.lastDocId === docId) state.lastDocId = (state.documents[0] && state.documents[0].id) || ''
  toast(`已删除资料《${doc.title || doc.filename || ''}》（已整理出的笔记仍保留）`, 'info')
  return true
}

// ---------- 拖入上传 / 选择导入 ----------
function readBlobBase64(blob) {
  return new Promise((resolve, reject) => {
    try {
      const fr = new FileReader()
      fr.onload = () => {
        const s = String(fr.result || '')
        const i = s.indexOf(',')
        resolve(i >= 0 ? s.slice(i + 1) : s)
      }
      fr.onerror = () => reject(fr.error || new Error('读取分片失败'))
      fr.readAsDataURL(blob)
    } catch (e) { reject(e) }
  })
}

// V12.0.0：分片上传不再一次性 arrayBuffer 整文件（大文件会同时占用双份内存并卡住主线程），
// 改为按 4MB 切片读取 + FileReader 异步 base64，减少 3/4 的 RPC 往返与同步编码阻塞。
async function uploadDocFile(file, onProgress) {
  if (!isHost) throw new Error('拖入照片、PDF 或 Word 需要在 StudyMoon 桌面客户端中使用')
  const total = Number(file && file.size) || 0
  if (!total) throw new Error('文件内容为空')
  const begin = await call('docUploadBegin', { name: file.name, size: total }, 30000)
  if (!begin || begin.ok === false || !begin.uploadId) throw new Error((begin && begin.error) || '无法创建上传会话')
  const CH = 4 * 1024 * 1024
  let off = 0
  while (off < total) {
    const end = Math.min(total, off + CH)
    const part = file.slice(off, end)
    let dataBase64 = ''
    try {
      dataBase64 = await readBlobBase64(part)
    } catch (e) {
      const buf = await part.arrayBuffer()
      dataBase64 = bytesToBase64(new Uint8Array(buf))
    }
    const r = await call('docUploadChunk', { uploadId: begin.uploadId, dataBase64 }, 120000)
    if (!r || r.ok === false) throw new Error((r && r.error) || '分片上传失败')
    off = end
    if (onProgress) onProgress(off, total)
  }
  const fin = await call('docUploadFinish', { uploadId: begin.uploadId }, 30000)
  if (!fin || !fin.id) throw new Error((fin && fin.error) || '保存上传文件失败')
  return fin
}

async function ingestImportedDocs(metas) {
  if (!metas || !metas.length) return
  const valid = []
  for (const meta of metas) {
    if (!meta || !meta.id) continue
    upsertDocLocal(meta)
    if (meta.status === 'error' || meta.warning) {
      toast(meta.warning || meta.parseError || `《${meta.title || meta.filename}》无法解析`, 'error')
    } else {
      valid.push(meta)
    }
  }
  if (!valid.length) return
  openDocumentById(valid[0].id)
  for (const meta of valid) {
    await parseDocumentById(meta.id)
    if (state.docParseCancelled) break
  }
}

export async function importDocsPick() {
  if (state.docImport.active) { toast('上一批资料还在导入中，请稍候', 'info'); return }
  let res
  try { res = await call('docsImportPick', {}, 60000) } catch (e) { toast('导入失败：' + (e.message || e), 'error'); return }
  if (!res || res.canceled) return
  if (res.errors && res.errors.length) toast(res.errors.join('；'), 'error')
  const items = res.items || []
  if (!items.length) return
  for (const meta of items) upsertDocLocal(meta)
  const valid = items.filter(m => m && m.id && m.status !== 'error' && !m.warning)
  for (const meta of items) if (meta && (meta.status === 'error' || meta.warning)) toast(meta.warning || meta.parseError || `《${meta.title || meta.filename}》无法解析`, 'error')
  if (!valid.length) return
  openDocumentById(valid[0].id)
  for (const meta of valid) {
    await parseDocumentById(meta.id)
    if (state.docParseCancelled) break
  }
}

export async function importDroppedDocuments(fileList) {
  const files = Array.from(fileList || []).filter(f => f && /\.(pdf|docx|doc|jpg|jpeg|png|bmp|webp)$/i.test(f.name || ''))
  if (!files.length) { toast('请拖入照片（JPG、PNG、WebP、BMP）、PDF 或 Word 文件', 'info'); return false }
  if (state.docImport.active) { toast('上一批资料还在导入中，请稍候', 'info'); return false }
  state.nav.view = 'docs'
  const metas = []
  for (let i = 0; i < files.length; i++) {
    const file = files[i]
    state.docImport = { active: true, fileName: file.name, loaded: 0, total: file.size || 0, index: i + 1, count: files.length, error: '' }
    try {
      const meta = await uploadDocFile(file, (loaded, total) => {
        if (state.docImport.active) { state.docImport.loaded = loaded; state.docImport.total = total || file.size || loaded }
      })
      metas.push(meta)
      upsertDocLocal(meta)
    } catch (e) {
      const msg = (e && e.message) ? e.message : String(e)
      state.docImport.error = msg
      toast(`《${file.name}》导入失败：${msg}`, 'error')
    }
  }
  state.docImport = { active: false, fileName: '', loaded: 0, total: 0, index: 0, count: 0, error: state.docImport.error || '' }
  if (!metas.length) return false
  const valid = metas.filter(m => m && m.id && m.status !== 'error' && !m.warning)
  for (const meta of metas) if (meta && (meta.status === 'error' || meta.warning)) toast(meta.warning || meta.parseError || `《${meta.title || meta.filename}》无法解析`, 'error')
  if (valid.length) {
    openDocumentById(valid[0].id)
    toast(`已导入 ${metas.length} 份资料，正在解析…`, 'success')
    for (const meta of valid) {
      await parseDocumentById(meta.id)
      if (state.docParseCancelled) break
    }
  }
  return true
}

// ---------- 解析（PDF / Word + 扫描页自动 OCR，可暂停/取消） ----------
const parsingDocIds = new Set()
const yieldToMain = () => new Promise(r => setTimeout(r, 0))

// ---------- V11.3.5/V11.3.6 旧文档版面/题图/公式选项无感回填 ----------
// 旧版解析出的 PDF：题块 rect 是整页横条、没有题图、公式选项被 OCR 拆碎成主观题。
// 打开时后台用已有 OCR 页面图重新取真实行框/题图/2×2 公式选项组，只更新 rect、figures、options 与 LaTeX 公式行，
// 绝不动用户手改内容与作答进度，保存后下次直接命中 layoutV118。
const layoutBackfillSet = new Set()
function scheduleLayoutBackfill(doc) {
  if (!doc || doc.kind !== 'pdf' || doc.status !== 'parsed' || doc.layoutV118) return
  if (!Array.isArray(doc.blocks) || !doc.blocks.length) return
  if (!(doc.pages || []).some(p => p && p.ocrRel)) return
  if (layoutBackfillSet.has(doc.id)) return
  layoutBackfillSet.add(doc.id)
  setTimeout(() => {
    backfillDocLayoutL115(doc).catch(() => {}).finally(() => {
      layoutBackfillSet.delete(doc.id)
      // 回填过程中若用户正好切到别的资料，回到这份资料时仍可应用最新结果（已写入 doc 对象）
    })
  }, 240)
}

async function backfillDocLayoutL115(doc) {
  if (!doc || doc.layoutV118) return false
  const pagesIn = (doc.pages || []).map(p => ({
    n: p.n, w: p.w, h: p.h, scanned: !!p.scanned, ocr: !!p.ocr, ocrTried: !!p.ocrTried,
    ocrRel: p.ocrRel || '', text: p.text || '',
    lines: Array.isArray(p.lines) ? p.lines.slice() : [],
    figures: Array.isArray(p.figures) ? p.figures.slice() : [],
    optionGroups: Array.isArray(p.optionGroups) ? p.optionGroups.slice() : [],
    formulaBlocks: Array.isArray(p.formulaBlocks) ? p.formulaBlocks.slice() : []
  }))
  let updated = false
  for (const pg of pagesIn) {
    if (!pg.ocrRel) continue
    let r = null
    try { r = await call('ocrAsset', { rel: pg.ocrRel, pdfPage: true }, 120000) } catch (e) { r = null }
    if (!r || !r.ok) continue
    const lns = ocrPayloadToPdfLines(r, pg.w, pg.h)
    if (!lns.length) continue
    pg.lines = lns
    pg.figures = ocrPayloadToFigures(r)
    pg.optionGroups = ocrPayloadToOptionGroups(r)
    pg.formulaBlocks = ocrPayloadToFormulaBlocks(r)
    updated = true
  }
  if (!updated) return false
  let layoutBlocks = []
  try {
    layoutBlocks = segmentBlocks(pagesIn, { kind: 'pdf' }) || []
    attachFiguresToBlocks(layoutBlocks, pagesIn)
    attachOptionRegionsToBlocks(layoutBlocks, pagesIn)
  } catch (e) { return false }
  // 把新的真实 rect / figures 映射回原 block（保持原 id、题目文字、答案与进度不动）
  const used = new Set()
  for (const b of (doc.blocks || [])) {
    if (!b) continue
    let best = null, bestScore = -Infinity
    for (const nb of layoutBlocks) {
      if (used.has(nb) || Number(nb.page) !== Number(b.page)) continue
      let score = 0
      if (b.type === nb.type) score += 20
      if (b.type === 'question' && b.num && nb.num === b.num) score += 100
      if (b.type === 'knowledge' && b.title === nb.title) score += 30
      const bt = blockFullText(b).replace(/\s+/g, '').slice(0, 40)
      const nt = blockFullText(nb).replace(/\s+/g, '').slice(0, 40)
      if (bt.length >= 8 && nt.length >= 8) {
        if (bt.slice(0, 14) === nt.slice(0, 14)) score += 50
        else if (bt.includes(nt.slice(0, 10)) || nt.includes(bt.slice(0, 10))) score += 30
      }
      if (score > bestScore) { bestScore = score; best = nb }
    }
    if (best && bestScore >= 20) {
      used.add(best)
      if (best.rect) b.rect = best.rect
      if (Array.isArray(best.figures) && best.figures.length) b.figures = best.figures
      else if (Array.isArray(b.figures) && b.figures.length) { /* 保留已有题图元数据 */ }
      // V11.3.7：非手改题目用新版重切结果恢复题干（含 Å、分段函数 LaTeX 行、选项碎行清理）
      if (!b.manualEdit && b.type === 'question' && best.type === 'question' && typeof best.text === 'string' && best.text.trim()) {
        const bt = best.text.indexOf('\\begin{cases}') >= 0 ? polishPiecewiseBlockText(best.text) : polishMathStemText(best.text, best.options || [])
        b.text = bt
        refreshQuestionTitle(b, bt)
        if (best.rawText) b.rawText = best.rawText
      }
      // V11.3.6/V11.3.7：公式选项组回填（如第3/4/5题），优先用 LaTeX 文本重建 A–D；仅识别失败项回退原卷裁图
      const bestHasLatexOpts = Array.isArray(best.options) && best.options.some(o => o && o.latex)
      if (!b.manualEdit && Array.isArray(best.options) && best.options.length >= 2 && ((Array.isArray(best.optionRegions) && best.optionRegions.length) || bestHasLatexOpts)) {
        b.options = best.options
        if (Array.isArray(best.optionRegions) && best.optionRegions.length) b.optionRegions = best.optionRegions
        else if (b.optionRegions) delete b.optionRegions
        if (best.qtype) b.qtype = best.qtype
        if (b.text) b.text = stripLooseOptionTail(b.text)
      }
      // V11.3.6：旧解析把“数值+单位 A，”误认成选项 A（如第7题“0.4 A，则U约为（）”），
      // 导致题干截断、A 选项里重复出现“A.940V”。新规则重切出的 best 已恢复正确，用其修复旧块。
      if (!b.manualEdit && b.type === 'question' && best.type === 'question') {
        const oldA = (b.options || []).find(o => o && String(o.key).toUpperCase() === 'A')
        const newA = (best.options || []).find(o => o && String(o.key).toUpperCase() === 'A')
        const brokenInlineA = !!(oldA && /\n\s*A\s*[.．、,，:：)）]\s*\S/.test(String(oldA.text || '')))
        if (brokenInlineA && newA && !/\n\s*A\s*[.．、,，:：)）]\s*\S/.test(String(newA.text || ''))) {
          b.text = best.text
          b.options = best.options
          b.qtype = best.qtype || 'choice'
        }
      }
      // 旧解析把“（1题图） (2题图）”图注行粘进了最后一项选项/rawText；回填时顺手清掉，不动题干、答案与手改内容
      if (!b.manualEdit) {
        if (b.rawText) b.rawText = stripFigureCaptionLines(b.rawText)
        if (Array.isArray(b.options)) {
          for (const o of b.options) {
            if (o && typeof o.text === 'string' && /\n/.test(o.text)) o.text = stripFigureCaptionLines(o.text).trim()
          }
          // V11.3.8：旧块保留的选项（如第2题 2/3 倍）与回填覆盖的选项（第3/5题）统一做分式 LaTeX 归一
          polishMathOptionFractions(b.options)
        }
      }
      // V11.3.8：回填后统一重算非手改题目的自动学科/章节（含第7/12/13题近代物理归类），不覆盖手动学科
      if (!b.manualEdit && b.type === 'question' && b.subjectAuto !== false && !doc.subjectManual) {
        const full = blockFullText(b)
        const audit = subjectAudit(full, { title: doc.title || '' })
        const allowed = subjectList.value.map(s => s.name)
        b.subject = pickSubjectForText(full, allowed, { title: doc.title || '' })
        b.subjectAuto = true
        b.subjectConfidence = audit.confidence
        if (audit.chapter && audit.chapter.chapter && audit.chapter.chapter !== '未分类') b.chapter = audit.chapter.chapter
      }
    }
  }
  doc.pages = pagesIn.map(p => ({
    n: p.n, w: p.w, h: p.h, scanned: !!p.scanned, ocr: !!p.ocr, ocrTried: !!p.ocrTried,
    ocrRel: p.ocrRel || '', text: p.text || '', lines: p.ocr ? (p.lines || []) : [], figures: p.figures || [],
    optionGroups: p.optionGroups || [], formulaBlocks: p.formulaBlocks || []
  }))
  try { await materializeBlockFigures(doc, doc.blocks || []) } catch (e) {}
  try { await materializeBlockOptions(doc, doc.blocks || []) } catch (e) {}
  doc.layoutV115 = true
  doc.layoutV116 = true
  doc.layoutV117 = true
  doc.layoutV118 = true
  try { await persistDocMeta(doc) } catch (e) {}
  return true
}

export function toggleDocParsePause() {
  if (!state.docTask.active || state.docTask.kind !== 'parse') return
  state.docParsePaused = !state.docParsePaused
}
export function cancelDocParse() {
  state.docParseCancelled = true
  state.docParsePaused = false
}

export async function parseDocumentById(docId, opts = {}) {
  const doc = findDoc(docId)
  if (!doc) return false
  if (parsingDocIds.has(docId)) return false
  if ((doc.ext || '').toLowerCase() === '.doc') {
    doc.status = 'error'; doc.parseError = '旧版 .doc 无法直接解析：请用 Word / WPS 另存为 .docx 后再导入'
    await persistDocMeta(doc); toast(doc.parseError, 'error'); return false
  }
  // 重新解析前先保留上一次成功结果；失败/取消时恢复，避免旧切题结果被清空。
  const prevResult = {
    hadBlocks: Array.isArray(doc.blocks) && doc.blocks.length > 0,
    status: doc.status,
    blocks: doc.blocks,
    stats: doc.stats,
    pages: doc.pages,
    html: doc.html,
    kind: doc.kind,
    warnings: doc.warnings,
    parsedAt: doc.parsedAt,
    progress: doc.progress,
    autoSubject: doc.autoSubject || ''
  }
  parsingDocIds.add(docId)
  state.docParsePaused = false; state.docParseCancelled = false
  doc.status = 'parsing'; doc.parseError = ''
  doc.parseProgress = { phase: 'read', current: 0, total: Math.max(1, Number(doc.size) || 1), detail: '准备解析资料…' }
  state.docTask = { active: true, docId, kind: 'parse', title: doc.title || doc.filename || '资料', current: 0, total: Math.max(1, Number(doc.size) || 1), detail: '准备解析资料…', error: '' }
  const myToken = docId
  let lastProgressAt = 0
  let lastProgressPhase = ''
  const onProgress = (pr) => {
    if (!pr) return
    // V12.0.0：解析进度节流（阶段切换立即刷新，同阶段最多 12 次/秒），避免大文件逐页触发整页响应式重绘。
    const now = typeof performance !== 'undefined' && performance.now ? performance.now() : Date.now()
    const phase = String(pr.phase || '')
    const isDone = Number(pr.current || 0) >= Number(pr.total || 1)
    if (!isDone && phase === lastProgressPhase && now - lastProgressAt < 80) return
    lastProgressAt = now
    lastProgressPhase = phase
    doc.parseProgress = pr
    if (state.docTask.active && state.docTask.docId === myToken) {
      state.docTask = { active: true, docId, kind: 'parse', title: doc.title || doc.filename || '资料', current: pr.current || 0, total: pr.total || 1, detail: pr.detail || '', phase: pr.phase || '', error: '' }
    }
  }
  const control = {
    paused: () => state.docTask.docId === myToken && state.docParsePaused,
    cancelled: () => state.docTask.docId === myToken && state.docParseCancelled
  }
  try {
    const aiParseOn = opts.useAi !== false && aiAutoAvailable()
    const res = await parseDocument(doc, {
      onProgress, control,
      ai: { enabled: aiParseOn, mode: state.ai && state.ai.mode, modelKey: 'parse', vision: aiParseOn && hasVisionModel() }
    })
    if (state.docParseCancelled) throw new Error('已停止解析')
    const newBlocks = (res.blocks || []).map(b => ({ ...b, noteId: '', organizedAt: '', noteTitle: '', manualEdit: false, mistakeId: '' }))
    // V11.3.2：解析后立即为每个内容块标注自动学科/章节（不覆盖用户手动固定的资料学科）
    const allowedNames = subjectList.value.map(s => s.name)
    const docTitle = doc.title || doc.filename || ''
    const docManual = !!(doc.subject && doc.subjectManual !== false)
    const allNewText = newBlocks.map(blockFullText).join('\n').slice(0, 12000)
    doc.autoSubject = pickSubjectForText(allNewText, allowedNames, { title: docTitle })
    let subjDone = 0
    for (const b of newBlocks) {
      const full = blockFullText(b)
      const audit = subjectAudit(full, { title: docTitle })
      // V12.0.0：复用同一次 subjectAudit 结果，避免每块重复跑整套关键词/正则；大批量时每 80 块让出主线程一次，防止导入后界面卡死。
      b.subject = docManual ? pickSubjectFromList(doc.subject, allowedNames) : pickSubjectForText(full, allowedNames, { title: docTitle, audit })
      b.subjectAuto = !docManual
      b.subjectConfidence = audit.confidence
      b.chapter = (audit.chapter && audit.chapter.chapter !== '未分类') ? audit.chapter.chapter : ''
      if ((++subjDone % 80) === 0) await yieldToMain()
    }
    // 新分块会换新 id：按结构把旧的作答进度迁移过来，无法对应的旧/孤儿进度随之清理。
    const remappedProgress = remapDocProgress(prevResult.blocks, prevResult.progress, newBlocks)
    doc.kind = res.kind
    doc.pages = (res.pages || []).map(p => ({ n: p.n, w: p.w, h: p.h, scanned: !!p.scanned, ocr: !!p.ocr, ocrTried: !!p.ocrTried, ocrRel: p.ocrRel || '', text: p.text || '', lines: p.ocr ? (p.lines || []) : [], figures: p.figures || [], optionGroups: p.optionGroups || [] }))
    doc.html = res.html || ''
    doc.blocks = newBlocks
    if (res.kind === 'pdf') {
      try { await materializeBlockFigures(doc, newBlocks) } catch (e) {}
      try { await materializeBlockOptions(doc, newBlocks) } catch (e) {}
      doc.layoutV115 = true
      doc.layoutV116 = true
    }
    doc.progress = remappedProgress
    doc.stats = res.stats || {}
    doc.warnings = res.warnings || []
    doc.status = 'parsed'; doc.parseError = ''; doc.parseProgress = null
    doc.parsedAt = localStamp()
    doc.updatedAt = localStamp()
    if (!doc.title || doc.title === doc.filename) doc.title = doc.title || doc.filename
    if (!await persistDocMeta(doc)) {
      toast('资料解析完成，但结果未写入磁盘。请检查存储空间及数据目录权限后重试。', 'error')
      return false
    }
    const st = doc.stats || {}
    if (!doc.blocks.length) {
      toast(`《${doc.title}》解析完成，但没有识别到文字内容${doc.warnings && doc.warnings.length ? '：' + doc.warnings[0] : ''}`, 'info')
    } else {
      const pieces = []
      if (st.questions) pieces.push(`${st.questions} 道题`)
      if (st.knowledge) pieces.push(`${st.knowledge} 个知识点`)
      if (st.ocrPages) pieces.push(`${st.ocrPages} 页已 OCR`)
      const engineTag = st.parser === 'ai' ? '外部模型智能切题' : '本地规则切题'
      toast(`《${doc.title}》解析完成（${engineTag}）：${pieces.join('、') || doc.blocks.length + ' 个内容块'}`, 'success')
    }
    if (doc.warnings && doc.warnings.length) toast(doc.warnings[0], 'info')
    return true
  } catch (e) {
    const msg = (e && e.message) ? e.message : String(e)
    const stopped = msg.indexOf('已停止解析') >= 0
    doc.parseProgress = null
    if (prevResult.hadBlocks) {
      doc.status = 'parsed'; doc.parseError = ''
      doc.blocks = prevResult.blocks; doc.stats = prevResult.stats; doc.pages = prevResult.pages
      doc.html = prevResult.html; doc.kind = prevResult.kind; doc.warnings = prevResult.warnings
      doc.parsedAt = prevResult.parsedAt; doc.progress = prevResult.progress; doc.autoSubject = prevResult.autoSubject
      toast(`《${doc.title || doc.filename}》${stopped ? '已停止解析' : '重新解析失败'}，已保留上次解析结果${stopped ? '' : '（' + msg + '）'}`, stopped ? 'info' : 'error')
    } else {
      doc.status = 'error'; doc.parseError = stopped ? '已停止解析，可点击「重新解析」继续' : ('解析失败：' + msg)
      toast(`《${doc.title || doc.filename}》${doc.parseError}`, 'error')
    }
    try { await persistDocMeta(doc) } catch (err) {}
    return false
  } finally {
    parsingDocIds.delete(docId)
    if (state.docTask.active && state.docTask.docId === docId && state.docTask.kind === 'parse') {
      state.docTask = { active: false, docId: '', kind: '', title: '', current: 0, total: 0, detail: '', error: '' }
    }
    state.docParsePaused = false
  }
}

// ---------- 题图裁切 / 刷题判分 / 错题收录 ----------
// V11.3.5：把已关联到题目块的题图区域从原始 PDF 裁成图片资产，返回可用 rel。
export async function materializeBlockFigures(doc, blocks) {
  if (!doc || doc.kind !== 'pdf' || !Array.isArray(blocks)) return 0
  let made = 0
  for (const b of blocks) {
    if (!b || !Array.isArray(b.figures) || !b.figures.length) continue
    for (const f of b.figures) {
      if (!f || f.rel) continue
      const pm = (doc.pages || []).find(p => Number(p.n) === Number(f.page))
      if (!pm || !pm.w || !pm.h) continue
      try {
        const rect = { x: f.x * pm.w, y: f.y * pm.h, w: f.w * pm.w, h: f.h * pm.h }
        const dataUrl = await renderPdfRegion(doc, f.page, rect, 2.4, 0)
        const r = await call('saveDataUrl', { dataUrl, ext: '.jpg' }, 90000)
        if (r && r.rel) { f.rel = r.rel; made++ }
      } catch (e) {}
    }
  }
  return made
}

// V11.3.6：把问卷公式选项区域（归一化坐标）从原始 PDF 裁成高清 PNG 资产，写入对应 option.imgRel。
// 原卷扫描文字很小，用约 2400px 页宽的等效倍率渲染，保证分式/根号细笔画清晰可读。
export async function materializeBlockOptions(doc, blocks) {
  if (!doc || doc.kind !== 'pdf' || !Array.isArray(blocks)) return 0
  let made = 0
  for (const b of blocks) {
    if (!b || !Array.isArray(b.optionRegions) || !b.optionRegions.length) continue
    const opts = Array.isArray(b.options) ? b.options : []
    for (const reg of b.optionRegions) {
      if (!reg || !reg.key) continue
      const opt = opts.find(o => o && String(o.key).toUpperCase() === String(reg.key).toUpperCase())
      if (!opt || opt.imgRel) continue
      const pm = (doc.pages || []).find(p => Number(p.n) === Number(reg.page))
      if (!pm || !pm.w || !pm.h) continue
      try {
        const rect = { x: reg.x * pm.w, y: reg.y * pm.h, w: Math.max(4, reg.w * pm.w), h: Math.max(4, reg.h * pm.h) }
        const sc = Math.min(5, Math.max(3.2, 2400 / (pm.w || 595)))
        const dataUrl = await renderPdfRegion(doc, reg.page, rect, sc, 0, 'image/png')
        const r = await call('saveDataUrl', { dataUrl, ext: '.png' }, 90000)
        if (r && r.rel) { opt.imgRel = r.rel; made++ }
      } catch (e) {}
    }
  }
  return made
}

const pendingBlockImages = new WeakMap()
export async function ensureBlockImage(doc, block, regenerate = false) {
  if (!doc || !block) return ''
  if (block.imageRel && !regenerate) return block.imageRel
  if (doc.kind !== 'pdf' || !block.page || !block.rect) return ''
  if (pendingBlockImages.has(block)) return pendingBlockImages.get(block)
  const task = captureBlockImage(doc, block).finally(() => pendingBlockImages.delete(block))
  pendingBlockImages.set(block, task)
  return task
}
async function captureBlockImage(doc, block) {
  try {
    let rect = block.rect
    // V11.3.5：题块带题图时，截取范围合并题图区域，整理出的笔记/错题也能看到装置图
    if (Array.isArray(block.figures) && block.figures.length) {
      const pm = (doc.pages || []).find(p => Number(p.n) === Number(block.page))
      if (pm && pm.w && pm.h) {
        let x0 = rect.x, y0 = rect.y, x1 = rect.x + rect.w, y1 = rect.y + rect.h
        for (const f of block.figures) {
          if (!f || f.page !== block.page) continue
          x0 = Math.min(x0, f.x * pm.w); y0 = Math.min(y0, f.y * pm.h)
          x1 = Math.max(x1, (f.x + f.w) * pm.w); y1 = Math.max(y1, (f.y + f.h) * pm.h)
        }
        rect = { x: Math.max(0, x0), y: Math.max(0, y0), w: Math.max(24, x1 - Math.max(0, x0)), h: Math.max(24, y1 - Math.max(0, y0)) }
      }
    }
    const dataUrl = await renderPdfRegion(doc, block.page, rect, 2)
    const r = await call('saveDataUrl', { dataUrl, ext: '.jpg' }, 90000)
    if (r && r.rel) {
      block.imageRel = r.rel
      scheduleSaveDoc(doc, 400)
      return r.rel
    }
  } catch (e) {}
  return ''
}

function compactForCompare(s) { return String(s || '').replace(/\s+/g, '').replace(/[，。；：、,.!?！？;:()（）\[\]【】"'“”]/g, '').toLowerCase() }

function choiceAnswerLabel(block, keys) {
  const opts = Array.isArray(block && block.options) ? block.options : []
  return String(keys || '').split('').filter(Boolean).map(k => {
    const o = opts.find(x => String((x && x.key) || '').toUpperCase() === k)
    return o && o.text ? `${k}（${o.text}）` : k
  }).join('；') || String(keys || '')
}

// V11.0.5：清理旧数据里“选择题答案位被 AI 写成长推导”的坏记录，并把选项文本答案归一成字母。
export function sanitizeChoiceBlock(block) {
  if (!block || block.type !== 'question' || !isChoiceBlock(block)) return false
  const raw = String(block.answer == null ? '' : block.answer).trim()
  if (!raw) return false
  const keys = parseChoiceAnswerKeys(block.options, raw)
  if (keys) {
    if (raw === keys) return false
    block.answer = keys
    if (!block.answerRaw && raw.length > keys.length + 1) block.answerRaw = raw
    return true
  }
  const aiLike = block.answerSource === 'ai' || (!block.manualEdit && raw.length > 8)
  if (aiLike) {
    block.answerRaw = raw
    block.rejectedAnswer = raw
    block.answer = ''
    block.answerSource = ''
    block.answerAt = ''
    return true
  }
  return false
}

export function gradeDocAnswer(block, myAnswer) {
  const mine = String(myAnswer == null ? '' : myAnswer).trim()
  if (!mine) return { grade: 'ungraded', correct: null, message: '请先输入或选择答案' }
  const ans = String(block && block.answer != null ? block.answer : '').trim()
  if (isChoiceBlock(block)) {
    const correctKeys = parseChoiceAnswerKeys(block.options, ans)
    const myKeys = parseChoiceAnswerKeys(block.options, mine)
    if (correctKeys && myKeys) {
      const ok = correctKeys === myKeys
      return { grade: ok ? 'correct' : 'wrong', correct: ok, message: ok ? '回答正确' : `回答错误，正确答案是 ${choiceAnswerLabel(block, correctKeys)}` }
    }
    if (!ans && !block.analysis) return { grade: 'ungraded', correct: null, message: '资料未附带答案，已记录你的作答，可点「问星月助手」让 AI 详解' }
    // 参考答案无法对应到选项字母时不做自动错判，也不乱标绿，交给用户对照自评
    if (ans && !correctKeys) return { grade: 'reference', correct: null, message: '已记录作答；参考答案未匹配到选项字母，请对照参考答案自评' }
    return { grade: 'reference', correct: null, message: '已记录作答，请对照参考答案自评' }
  }
  if (!ans && !block.analysis) return { grade: 'ungraded', correct: null, message: '资料未附带答案，已记录你的作答，可点「问星月助手」让 AI 详解' }
  if (!ans) return { grade: 'reference', correct: null, message: '已记录作答，请对照参考解析自评' }
  const a = compactForCompare(ans), m = compactForCompare(mine)
  if (a && m && (a === m || (a.length >= 4 && (m.indexOf(a) >= 0 || a.indexOf(m) >= 0 && m.length >= a.length * 0.7)))) {
    return { grade: 'correct', correct: true, message: '与参考答案一致，回答正确' }
  }
  return { grade: 'reference', correct: null, message: '已记录作答，请对照参考答案自评' }
}

// 答案解析变化后，按用户之前的作答自动重判；用户手动自评过的结果不覆盖。
export function reconcileBlockProgress(doc, block) {
  if (!doc || !block || !doc.progress || typeof doc.progress !== 'object') return { changed: false }
  const p = doc.progress[block.id]
  if (!p || !p.done) return { changed: false }
  if (p.gradedBy === 'self') return { changed: false }
  const before = p.grade
  const g = gradeDocAnswer(block, p.myAnswer)
  if (g.grade === before && p.correct === g.correct) return { changed: false, grade: before }
  doc.progress[block.id] = { ...p, grade: g.grade, correct: g.correct, at: Date.now(), gradedBy: p.gradedBy || 'auto' }
  return { changed: true, grade: g.grade, was: before, message: g.message }
}

async function clearAutoMistakeForBlock(doc, block) {
  if (!block) return false
  let m = block.mistakeId ? state.mistakes.find(x => x && x.id === block.mistakeId) : null
  if (!m) m = state.mistakes.find(x => x && x.sourceDocId === (doc && doc.id) && x.sourceBlockId === block.id && x.autoFromPractice === true) || null
  if (!m || m.autoFromPractice !== true) return false
  state.mistakes = state.mistakes.filter(x => x.id !== m.id)
  block.mistakeId = ''
  if (doc) scheduleSaveDoc(doc, 250)
  try { await call('deleteMistake', { id: m.id }, 15000) } catch (e) {}
  return true
}

async function cleanupLegacyBlockMistake(doc, block, oldAnswer, oldMyAnswer) {
  if (!doc || !block) return
  const cands = state.mistakes.filter(m => m && m.sourceDocId === doc.id && m.sourceBlockId === block.id && !m.noteId)
  const hit = cands.find(m => m.autoFromPractice === true || (String(m.myAnswer || '') === String(oldMyAnswer || '') && (!m.correctAnswer || String(m.correctAnswer) === String(oldAnswer || ''))))
  if (!hit) return
  state.mistakes = state.mistakes.filter(x => x.id !== hit.id)
  if (block.mistakeId === hit.id) block.mistakeId = ''
  try { await call('deleteMistake', { id: hit.id }, 15000) } catch (e) {}
}

async function reconcileDocBlockAfterUpdate(doc, block, prevAnswerRaw) {
  const pBefore = doc && doc.progress && doc.progress[block.id] ? { ...doc.progress[block.id] } : null
  const rr = reconcileBlockProgress(doc, block)
  if (!rr.changed) return rr
  if (rr.was === 'wrong' && rr.grade !== 'wrong') {
    const removed = await clearAutoMistakeForBlock(doc, block)
    if (!removed && pBefore) await cleanupLegacyBlockMistake(doc, block, prevAnswerRaw, pBefore.myAnswer)
  } else if (rr.grade === 'wrong' && rr.was !== 'wrong') {
    const exists = state.mistakes.some(m => m && m.sourceDocId === doc.id && m.sourceBlockId === block.id)
    if (!exists) { try { await addDocBlockToMistake(doc.id, block.id, { silent: true, auto: true }) } catch (e) {} }
  }
  scheduleSaveDoc(doc, 200)
  return rr
}

// 把 AI 返回的答案/解析安全回填到题目。选择题只回填选项字母，绝不把推导写进答案位。
export function applyAiResultToBlock(block, result, opts = {}) {
  if (!block || block.type !== 'question' || !result) return { answerChanged: false, answerRejected: false }
  const aiAnswerRaw = String(result.answer || '').trim()
  const rejectedRaw = String(result.rejectedAnswer || '').trim()
  const aiAnalysis = String(result.analysis || '').trim()
  let answerChanged = false, answerRejected = false
  if (isChoiceBlock(block)) {
    const existingKeys = parseChoiceAnswerKeys(block.options, block.answer)
    const authoritative = !!existingKeys && (!!block.manualEdit || (!!block.answerSource && block.answerSource !== 'ai'))
    const aiKeys = parseChoiceAnswerKeys(block.options, aiAnswerRaw)
    if (aiKeys) {
      if (!authoritative) {
        if (String(block.answer || '').trim() !== aiKeys) answerChanged = true
        block.answer = aiKeys
        block.answerSource = 'ai'
        block.answerAt = localStamp()
        delete block.rejectedAnswer
        if (rejectedRaw && rejectedRaw !== aiKeys) block.answerRaw = rejectedRaw
      }
    } else if (!existingKeys && rejectedRaw) {
      block.rejectedAnswer = rejectedRaw
      block.answerRaw = rejectedRaw
      answerRejected = true
    } else if (!existingKeys && !aiAnswerRaw) {
      answerRejected = true
    }
  } else if (aiAnswerRaw && !String(block.answer || '').trim()) {
    block.answer = aiAnswerRaw
    block.answerSource = 'ai'
    block.answerAt = localStamp()
    answerChanged = true
  }
  if (aiAnalysis && (!block.analysis || (opts.reorganize && block.analysisSource === 'ai'))) {
    block.analysis = aiAnalysis
    block.analysisSource = 'ai'
  }
  return { answerChanged, answerRejected }
}

// 选择题目 AI 把答案写成长文本/没给字母时，再单独追问一次“只要选项字母”。
export async function ensureChoiceAnswerFromAi(block, result) {
  if (!isChoiceBlock(block) || !result) return result
  if (parseChoiceAnswerKeys(block.options, result.answer)) return result
  try {
    const optLines = block.options.map(o => `${String((o && o.key) || '').toUpperCase()}. ${String((o && o.text) || '').trim()}`).join('\n')
    const messages = [
      { role: 'system', content: '你是严谨的选择题判题助手。先逐项核对题干关键词（第一/第二、最大/最小、k 的取值、角度与单位等），独立计算后再核对选项；只输出严格合法 JSON：{"answer":"选项字母","analysis":"简要推导"}。answer 只能是 1~4 个选项字母（多选连写，如 "AC"），绝不能填写公式、推导、选项原文或句子；不要猜测。' },
      { role: 'user', content: `题干：${String(block.text || '').trim()}\n选项：\n${optLines}\n请判断正确选项，并只返回 JSON。` }
    ]
    const res = await call('aiTaskAsync', { task: AI_STUDY_TASK, messages, mode: state.ai && state.ai.mode, modelKey: 'organize' }, 120000)
    if (res && res.ok && !res.manual && res.text) {
      const parsed = parseStudyJson(res.text)
      const data = Array.isArray(parsed) ? parsed[0] : parsed
      if (data && typeof data === 'object') {
        const rawCandidate = data.answer ?? data.choiceAnswer ?? data.choice ?? data.correctAnswer ?? data.key ?? ''
        const keys = parseChoiceAnswerKeys(block.options, rawCandidate)
        if (keys) {
          result.answer = keys
          if (!result.analysis && data.analysis) result.analysis = String(data.analysis).trim()
          delete result.rejectedAnswer
        }
      }
    }
  } catch (e) {}
  return result
}

export async function submitDocAnswer(docId, blockId, myAnswer) {
  const doc = findDoc(docId); if (!doc) return null
  const block = (doc.blocks || []).find(b => b.id === blockId); if (!block) return null
  const grade = gradeDocAnswer(block, myAnswer)
  if (grade.grade === 'ungraded' && !String(myAnswer || '').trim()) { toast(grade.message, 'info'); return grade }
  if (!doc.progress || typeof doc.progress !== 'object') doc.progress = {}
  doc.progress[blockId] = { done: true, myAnswer: String(myAnswer == null ? '' : myAnswer), grade: grade.grade, correct: grade.correct, at: Date.now(), gradedBy: 'auto' }
  scheduleSaveDoc(doc, 250)
  if (grade.grade === 'wrong') {
    toast(grade.message + '，已自动收进错题本', 'error')
    try { await addDocBlockToMistake(docId, blockId, { silent: true, auto: true }) } catch (e) {}
  } else if (grade.grade === 'correct') {
    try { await clearAutoMistakeForBlock(doc, block) } catch (e) {}
    toast('回答正确', 'success')
  } else if (grade.grade === 'reference') toast('已记录作答，请对照参考答案自评', 'info')
  return grade
}

export async function selfAssessDocAnswer(docId, blockId, isCorrect) {
  const doc = findDoc(docId); if (!doc) return
  const block = (doc.blocks || []).find(b => b.id === blockId); if (!block) return
  if (!doc.progress) doc.progress = {}
  const cur = doc.progress[blockId] || { done: true, myAnswer: '', at: Date.now() }
  doc.progress[blockId] = { ...cur, done: true, grade: isCorrect ? 'correct' : 'wrong', correct: !!isCorrect, at: Date.now(), gradedBy: 'self' }
  scheduleSaveDoc(doc, 250)
  if (!isCorrect) await addDocBlockToMistake(docId, blockId, { silent: false })
  else {
    try { await clearAutoMistakeForBlock(doc, block) } catch (e) {}
    toast('已标记为答对', 'success')
  }
}

export async function addDocBlockToMistake(docId, blockId, opts = {}) {
  const doc = findDoc(docId); if (!doc) return null
  const block = (doc.blocks || []).find(b => b.id === blockId); if (!block) return null
  let existing = state.mistakes.find(m => m && m.sourceDocId === docId && m.sourceBlockId === blockId) || (block.mistakeId ? state.mistakes.find(m => m.id === block.mistakeId) : null)
  if (existing) {
    block.mistakeId = existing.id
    if (!opts.silent) toast('这道题已经在错题本里了', 'info')
    return existing
  }
  const full = blockFullText(block)
  const imageRel = block.photoRel || await ensureBlockImage(doc, block)
  const allowed = subjectList.value.map(s => s.name)
  const subj = resolveBlockSubject(doc, block, { text: full })
  const prog = (doc.progress || {})[blockId] || {}
  const now = localStamp()
  const m = blankMistake({
    noteId: null, subject: subj, chapter: block.chapter || doc.title || '', title: `【${doc.title || '资料'}】${block.title || '第' + (block.num || '') + '题'}`,
    question: full.slice(0, 1200), myAnswer: prog.myAnswer || '', correctAnswer: block.answer || '', reason: block.analysis ? block.analysis.slice(0, 1500) : '',
    image: imageRel || '', sourceDocId: docId, sourceBlockId: blockId, sourcePage: block.page || 1, userId: uid('m'),
    autoFromPractice: !!opts.auto,
    createdAt: now, updatedAt: now
  })
  m.id = uid('m')
  const saved = await saveMistake(m)
  if (saved) {
    block.mistakeId = saved.id
    scheduleSaveDoc(doc, 250)
  }
  return saved
}

// ---------- 手动编辑内容块（标记后批量整理不再改动） ----------
export function patchDocBlock(docId, blockId, patch, markManual = true, immediate = false) {
  const doc = findDoc(docId); if (!doc) return false
  const block = (doc.blocks || []).find(b => b.id === blockId); if (!block) return false
  const prevType = block.type
  const p = { ...(patch || {}) }
  const allowed = subjectList.value.map(s => s.name)
  const hasSubj = Object.prototype.hasOwnProperty.call(p, 'subject')
  const hasChap = Object.prototype.hasOwnProperty.call(p, 'chapter')
  Object.assign(block, p)
  if (block.type === 'question' && isChoiceBlock(block) && block.answer) {
    const keys = parseChoiceAnswerKeys(block.options, block.answer)
    if (keys) block.answer = keys
  }
  if (Array.isArray(block.options) && block.type === 'knowledge') { block.options = [] }
  if (markManual) { block.manualEdit = true; block.manualAt = localStamp() }
  if (hasSubj) {
    if (String(p.subject || '').trim()) { block.subject = pickSubjectFromList(p.subject, allowed); block.subjectAuto = false }
    else {
      block.subject = pickSubjectForText(blockFullText(block), allowed, { title: doc.title || doc.filename || '' })
      block.subjectAuto = true
    }
  }
  if (hasChap) {
    if (!String(p.chapter || '').trim()) {
      const audit = subjectAudit(blockFullText(block), { title: doc.title || doc.filename || '' })
      block.chapter = audit.chapter && audit.chapter.chapter !== '未分类' ? audit.chapter.chapter : ''
    }
  }
  if (patch && Object.prototype.hasOwnProperty.call(patch, 'type') && prevType !== block.type) {
    doc.stats = { ...(doc.stats || {}), questions: (doc.blocks || []).filter(b => b.type === 'question').length, knowledge: (doc.blocks || []).filter(b => b.type === 'knowledge').length }
  }
  block.updatedAt = localStamp()
  if (immediate) return persistDocMeta(doc)
  scheduleSaveDoc(doc, 300)
  return true
}

export function resetDocBlockManual(docId, blockId) {
  const doc = findDoc(docId); if (!doc) return
  const b = (doc.blocks || []).find(x => x.id === blockId); if (!b) return
  b.manualEdit = false
  scheduleSaveDoc(doc, 250)
  toast('已恢复该内容块的自动整理资格（下次增量整理会处理）', 'info')
}

// V11.3.2：一键重新分类（只重算类型/学科/章节，保留块 id、作答进度与已整理笔记；手动编辑块受保护）
export async function reclassifyDocument(docId) {
  const doc = findDoc(docId)
  if (!doc) { toast('找不到这份资料', 'error'); return { changed: 0 } }
  if (doc.status !== 'parsed') { toast('请等待资料解析完成后再重新分类', 'info'); return { changed: 0 } }
  if (state.docTask.active) { toast('当前有任务进行中，请稍候', 'info'); return { changed: 0 } }
  const allowed = subjectList.value.map(s => s.name)
  const title = doc.title || doc.filename || ''
  const docManual = !!(doc.subject && doc.subjectManual !== false)
  let typeChanged = 0, subjectChanged = 0, skipped = 0
  for (const b of doc.blocks || []) {
    if (!b) continue
    if (b.manualEdit) { skipped++; continue }
    const beforeType = b.type
    const beforeSubject = b.subject || ''
    const next = reclassifyBlockKind(b)
    if (next && next !== b) {
      Object.assign(b, next)
      if (b.type !== beforeType) {
        typeChanged++
        if (b.type === 'knowledge') {
          delete b.options; delete b.answer; delete b.analysis; delete b.answerSource; delete b.answerRaw; delete b.qtype; delete b.score
        }
      }
    }
    const full = blockFullText(b)
    const audit = subjectAudit(full, { title })
    const nextSubject = docManual ? pickSubjectFromList(doc.subject, allowed) : pickSubjectForText(full, allowed, { title })
    if (b.subject !== nextSubject) { b.subject = nextSubject; subjectChanged++ }
    b.subjectAuto = !docManual
    b.subjectConfidence = audit.confidence
    const nextChapter = audit.chapter && audit.chapter.chapter !== '未分类' ? audit.chapter.chapter : ''
    if (!docManual && b.chapter !== nextChapter) b.chapter = nextChapter
    b.updatedAt = localStamp()
  }
  const allText = (doc.blocks || []).map(blockFullText).join('\n').slice(0, 12000)
  doc.autoSubject = pickSubjectForText(allText, allowed, { title })
  doc.stats = { ...(doc.stats || {}), questions: (doc.blocks || []).filter(b => b.type === 'question').length, knowledge: (doc.blocks || []).filter(b => b.type === 'knowledge').length }
  doc.updatedAt = localStamp()
  await persistDocMeta(doc)
  toast(`重新分类完成：${typeChanged} 个块调整了题目/知识点，${subjectChanged} 个块更新了学科${skipped ? `，${skipped} 个手动块保持不变` : ''}`, 'success')
  return { typeChanged, subjectChanged, skipped, autoSubject: doc.autoSubject }
}

// ---------- 增量整理：只处理未整理的新内容块；跳过已整理与用户手动改过的块 ----------
function documentPictures(block, imageRel) {
  const pictures = []
  if (imageRel) pictures.push({ rel: imageRel, caption: '原题截图' })
  if (block.photoRel && block.photoRel !== imageRel) pictures.push({ rel: block.photoRel, caption: '题目附图' })
  return pictures
}
function buildDocNoteSnapshot(doc, block, info, imageRel, subject, contentType) {
  const now = localStamp()
  const note = {
    id: uid('n'), title: block.title || (block.type === 'knowledge' ? (doc.title + ' · 知识点') : (doc.title + ' · 第' + (block.num || '') + '题')),
    subject, folderId: doc.folderId || null, contentType, tags: info.tags || [], favorite: false,
    createdAt: now, updatedAt: now, deletedAt: null,
    doc: info.doc, plain: info.plain, wordCount: countChars(info.plain), preview: previewOf(info.plain, 78),
    source: '资料整理 · ' + (doc.title || doc.filename || ''), sourceDocId: doc.id, sourceBlockId: block.id,
    sourcePage: block.page || 1, sourceBlockTitle: block.title || '', sourceBlockType: block.type
  }
  return note
}

export async function organizeDocBlocks(docId, blockIds = null, opts = {}) {
  const doc = findDoc(docId)
  if (!doc) { toast('找不到资料', 'error'); return { created: 0 } }
  if (state.docTask.active) { toast('当前有整理/解析任务进行中，请稍候', 'info'); return { created: 0, busy: true } }
  if (doc.status !== 'parsed') { toast('请等待资料解析完成后再整理', 'info'); return { created: 0 } }
  const all = doc.blocks || []
  const ids = Array.isArray(blockIds) ? new Set(blockIds) : null
  const targets = all.filter(b => (!ids || ids.has(b.id)))
  const todo = []
  let skipOrganized = 0, skipManual = 0, skipEmpty = 0
  for (const b of targets) {
    const hasNote = b.noteId && state.notes.some(n => n.id === b.noteId && !n.deletedAt)
    if (hasNote && !opts.reorganize) { skipOrganized++; continue }
    if (b.manualEdit && !opts.forceManual) { skipManual++; continue }
    const txt = blockFullText(b).trim()
    if (!txt) { skipEmpty++; continue }
    todo.push(b)
  }
  if (!todo.length) {
    const parts = []
    if (skipOrganized) parts.push(`${skipOrganized} 项已整理过（不重复消耗 token）`)
    if (skipManual) parts.push(`${skipManual} 项被你手动改过（已保护，不再改动）`)
    if (skipEmpty) parts.push(`${skipEmpty} 项没有可整理的文字`)
    toast('没有需要整理的新内容：' + (parts.join('，') || '请先切分或补充内容'), 'info')
    return { created: 0, skippedOrganized: skipOrganized, skippedManual: skipManual, skippedEmpty: skipEmpty }
  }
  const useAi = opts.useAi !== false && aiAutoAvailable()
  const estTokens = todo.reduce((n, b) => n + estimateTokens(blockFullText(b)), 0)
  state.docTask = { active: true, docId, kind: 'organize', title: doc.title || '资料', current: 0, total: todo.length, detail: useAi ? '准备调用 AI 整理…' : '准备本地规则整理…', error: '' }
  let created = 0, aiOk = 0, aiFailed = 0, regraded = 0, rejectedCount = 0
  const allowedSubjects = subjectList.value.map(s => s.name)
  try {
    for (let i = 0; i < todo.length; i++) {
      const block = todo[i]
      state.docTask = { active: true, docId, kind: 'organize', title: doc.title || '资料', current: i, total: todo.length, detail: `${useAi ? 'AI 整理' : '本地整理'}「${block.title || '内容块'}」…`, error: '' }
      sanitizeChoiceBlock(block)
      const prevAnswerRaw = String(block.answer || '').trim()
      const full = blockFullText(block).trim()
      const contentType = block.type === 'knowledge' ? 'knowledge' : 'question'
      const subj = resolveBlockSubject(doc, block, { text: full })
      const imageRel = block.type === 'question' ? await ensureBlockImage(doc, block) : ''
      const existingRaw = opts.reorganize && block.noteId ? state.notes.find(n => n.id === block.noteId && !n.deletedAt) : null
      // 合并卡片中的题不整篇重写合并笔记（会破坏其他章节与手改内容）；重新整理本题时另建独立单题笔记，合并卡片保持原样
      const existingNote = existingRaw && !existingRaw.combinedDoc ? existingRaw : null
      let note
      if (existingNote) {
        // 刷题页「整理本题」再次执行：复用原笔记原地更新，不重复创建笔记
        note = existingNote
      } else {
        const info = structuredDocFromText(full, documentPictures(block, imageRel), block.title || doc.title, { contentType, subject: subj })
        note = buildDocNoteSnapshot(doc, block, info, imageRel, subj, contentType)
        state.notes.unshift(note)
        try {
          const saved = await call('saveNote', { note: snapshotNote(note) }, 30000)
          if (saved && saved.note && saved.note.updatedAt) note.updatedAt = saved.note.updatedAt
        } catch (e) {}
      }
      let mode = 'local'
      if (useAi) {
        state.docTask.detail = `AI 正在整理「${block.title || '内容块'}」（${i + 1}/${todo.length}）…`
        try {
          const r = await enrichNoteWithAi(note, {
            action: 'note', fresh: true, questionText: full, silent: true, contentType,
            choiceOptions: isChoiceBlock(block) ? block.options : undefined
          })
          if (r && r.ok && r.ai) {
            mode = 'ai'; aiOk++
            // 整理出的答案与解析同步回原题内容块，刷题页立即可用
            if (block.type === 'question' && r.result) {
              if (isChoiceBlock(block)) await ensureChoiceAnswerFromAi(block, r.result)
              const sync = applyAiResultToBlock(block, r.result, { reorganize: !!opts.reorganize })
              if (sync.answerRejected) rejectedCount++
              const rr = await reconcileDocBlockAfterUpdate(doc, block, prevAnswerRaw)
              if (rr && rr.changed) regraded++
            }
          } else aiFailed++
        } catch (e) { aiFailed++ }
      }
      block.noteId = note.id
      block.noteTitle = note.title || block.title
      block.organizedAt = localStamp()
      block.organizeMode = mode
      created++
      const liveNote = state.notes.find(n => n.id === note.id) || note
      block.noteTitle = liveNote.title || block.title
      scheduleSaveDoc(doc, 200)
    }
    if (doc.stats) doc.stats.answered = all.filter(b => b.type === 'question' && (b.answer || b.analysis)).length
    await persistDocMeta(doc)
    const skipped = skipOrganized + skipManual + skipEmpty
    const bits = [`已整理 ${created} 项`]
    if (useAi) bits.push(aiOk ? `AI 增强 ${aiOk} 项${aiFailed ? `（${aiFailed} 项回退本地规则）` : ''}` : '未连上在线 AI，已用本地规则生成')
    if (regraded) bits.push(`已按你之前的作答重新判分 ${regraded} 题`)
    if (rejectedCount) bits.push(`${rejectedCount} 题 AI 未返回明确选项字母，答案未写入`)
    if (skipped) bits.push(`跳过 ${skipped} 项（已整理/手动修改/空内容）`)
    bits.push(`预计本次调用约 ${useAi ? estTokens.toLocaleString() : 0} tokens，未触碰已整理内容`)
    toast(bits.join('；'), 'success')
    return { created, aiOk, aiFailed, regraded, rejectedCount, skippedOrganized: skipOrganized, skippedManual: skipManual, skippedEmpty: skipEmpty, estTokens: useAi ? estTokens : 0 }
  } catch (e) {
    try { await persistDocMeta(doc) } catch (err) {}
    const msg = (e && e.message) ? e.message : String(e)
    toast('整理中断：' + msg + `（已完成 ${created} 项，进度已保存）`, 'error')
    return { created, error: msg }
  } finally {
    state.docTask = { active: false, docId: '', kind: '', title: '', current: 0, total: 0, detail: '', error: '' }
  }
}

export function combinedDocNoteFor(docId) {
  return state.notes.find(n => n && !n.deletedAt && n.combinedDoc && n.sourceDocId === docId) || null
}

// 把单个内容块整理后的标准文档（5 张学习卡片）展开为一张大卡片内部的章节节点
function combinedNodesFromBlock(block, blockDoc, index) {
  const out = []
  const label = block.type === 'knowledge' ? '知识点' : ('第' + (block.num || (index + 1)) + '题')
  const rawTitle = String(block.title || '').trim()
  const title = rawTitle ? rawTitle : label
  const heading = /^(第\s*\d+\s*题|知识点)/.test(title) ? title : (label + ' · ' + title)
  out.push(H(2, heading))
  const pushCard = (node) => {
    if (!node || typeof node !== 'object') return
    if (node.type === 'cardGroup') {
      for (const child of (node.content || [])) pushCard(child)
      return
    }
    if (node.type === 'studyCard') {
      const cardTitle = (node.attrs && (node.attrs.title || node.attrs.kind)) || '内容'
      out.push(H(3, String(cardTitle)))
      const imgs = (node.attrs && node.attrs.images) || []
      for (const im of imgs) {
        const rel = typeof im === 'string' ? im : (im && im.rel)
        if (!rel) continue
        out.push({ type: 'image', attrs: { src: assetUrl(rel), alt: (im && im.caption) || (label + ' 图片') } })
      }
      for (const child of (node.content || [])) pushCard(child)
      return
    }
    // 只保留大卡片里可渲染的标准块节点；遇到正文内嵌 studyCard 继续展开为标题 + 内容
    if (node.type === 'doc') {
      for (const child of (node.content || [])) pushCard(child)
      return
    }
    out.push(JSON.parse(JSON.stringify(node)))
  }
  for (const node of ((blockDoc && blockDoc.content) || [])) pushCard(node)
  if (!out.length) out.push(P(label + '：整理结果为空，可直接编辑补充。'))
  return out
}

function appendBlockToCombinedNote(note, block, blockDoc, index, clearPlaceholder = false) {
  if (!note.doc || note.doc.type !== 'doc') note.doc = { type: 'doc', content: [] }
  if (!Array.isArray(note.doc.content)) note.doc.content = []
  let big = note.doc.content.find(x => x && x.type === 'studyCard' && x.attrs && x.attrs.kind === 'note' && x.attrs.title === '整份资料整理')
  if (!big) {
    big = card('note', '整份资料整理', [P('整份资料整理结果会集中显示在这张卡片中，可直接编辑、手写批注或让右侧助手继续补充。')], { badge: '整份卡片' })
    note.doc.content.unshift(big)
  }
  if (!Array.isArray(big.content)) big.content = []
  if (clearPlaceholder) big.content = []
  // 起始空占位段落（card 默认生成）清理掉，避免大卡片顶部留空行
  if (big.content.length === 1 && big.content[0] && big.content[0].type === 'paragraph' && !(big.content[0].content || []).some(n => n && ((n.text || '').trim() || n.type !== 'text'))) {
    big.content = []
  }
  big.content.push(...combinedNodesFromBlock(block, blockDoc, index))
}

function buildCombinedCardNoteSnapshot(doc, subject, contentType) {
  const now = localStamp()
  const title = `${doc.title || doc.filename || '学习资料'} · 整份资料卡片`
  const note = {
    id: uid('n'), title, subject: subject || doc.subject || '其他', folderId: doc.folderId || null, contentType,
    tags: [], favorite: false, createdAt: now, updatedAt: now, deletedAt: null,
    doc: { type: 'doc', content: [card('note', '整份资料整理', [P('正在整理整份资料，完成后会汇总在本卡片中…')], { badge: '整份卡片' })] },
    plain: '', wordCount: 0, preview: '',
    source: '资料整理 · 整份资料合并卡片', sourceDocId: doc.id, combinedDoc: true,
    sourcePage: 1, sourceBlockTitle: '整份资料', sourceBlockType: 'combined'
  }
  note.plain = plainFromDoc(note.doc)
  note.wordCount = countChars(note.plain)
  note.preview = previewOf(note.plain, 78)
  return note
}

// 整份资料整理为「1 张卡片」：整份资料只生成 1 篇合并笔记 + 1 张学习卡片，所有新增内容块按章节追加进这张卡片。
// 增量规则与普通整理一致：只处理未整理的新块、跳过手动保护/空内容；已有卡片内容（含用户手动编辑）只追加不改写。
export async function organizeDocAsOneCard(docId, blockIds = null, opts = {}) {
  const doc = findDoc(docId)
  if (!doc) { toast('找不到资料', 'error'); return { created: 0 } }
  if (state.docTask.active) { toast('当前有整理/解析任务进行中，请稍候', 'info'); return { created: 0, busy: true } }
  if (doc.status !== 'parsed') { toast('请等待资料解析完成后再整理', 'info'); return { created: 0 } }
  const all = doc.blocks || []
  const ids = Array.isArray(blockIds) ? new Set(blockIds) : null
  const targets = all.filter(b => (!ids || ids.has(b.id)))
  const todo = []
  let skipOrganized = 0, skipManual = 0, skipEmpty = 0
  for (const b of targets) {
    const hasNote = b.noteId && state.notes.some(n => n.id === b.noteId && !n.deletedAt)
    if (hasNote) { skipOrganized++; continue }
    if (b.manualEdit && !opts.forceManual) { skipManual++; continue }
    const txt = blockFullText(b).trim()
    if (!txt) { skipEmpty++; continue }
    todo.push(b)
  }
  if (!todo.length) {
    const parts = []
    if (skipOrganized) parts.push(`${skipOrganized} 项已整理过（不重复消耗 token）`)
    if (skipManual) parts.push(`${skipManual} 项被你手动改过（已保护，不再改动）`)
    if (skipEmpty) parts.push(`${skipEmpty} 项没有可整理的文字`)
    toast('没有需要合并整理的新内容：' + (parts.join('，') || '请先切分或补充内容'), 'info')
    return { created: 0, skippedOrganized: skipOrganized, skippedManual: skipManual, skippedEmpty: skipEmpty }
  }
  const useAi = opts.useAi !== false && aiAutoAvailable()
  const estTokens = todo.reduce((n, b) => n + estimateTokens(blockFullText(b)), 0)
  const allowedSubjects = subjectList.value.map(s => s.name)
  const docSubj = (doc.subject && doc.subjectManual !== false) ? pickSubjectFromList(doc.subject, allowedSubjects) : pickSubjectForText(all.map(blockFullText).join('\n'), allowedSubjects, { title: doc.title || doc.filename || '' })
  const hasQuestionBlock = all.some(b => b.type === 'question')
  let combinedNote = combinedDocNoteFor(doc.id)
  if (combinedNote && state.currentId === combinedNote.id) {
    // 合并卡片当前正好在编辑器里打开：先落盘可能未保存的手动编辑，再追加新章节，避免旧保存回写覆盖新内容
    try { await flushSave() } catch (e) {}
  }
  const wasNew = !combinedNote
  if (!combinedNote) {
    combinedNote = buildCombinedCardNoteSnapshot(doc, docSubj, hasQuestionBlock ? 'question' : 'knowledge')
    state.notes.unshift(combinedNote)
    try {
      const saved = await call('saveNote', { note: snapshotNote(combinedNote) }, 30000)
      if (saved && saved.note && saved.note.updatedAt) combinedNote.updatedAt = saved.note.updatedAt
    } catch (e) {}
  }
  const fixedTitle = combinedNote.title
  const fixedFolderId = combinedNote.folderId || null
  state.docTask = { active: true, docId, kind: 'organize', title: doc.title || '资料', current: 0, total: todo.length, detail: wasNew ? '准备把整份资料合并整理到 1 张卡片…' : '准备把新增内容追加到整份资料卡片…', error: '' }
  let created = 0, aiOk = 0, aiFailed = 0, regraded = 0, rejectedCount = 0
  let firstSection = true
  try {
    for (let i = 0; i < todo.length; i++) {
      const block = todo[i]
      state.docTask = { active: true, docId, kind: 'organize', title: doc.title || '资料', current: i, total: todo.length, detail: `${useAi ? 'AI' : '本地'}合并整理「${block.title || '内容块'}」到整张卡片（${i + 1}/${todo.length}）…`, error: '' }
      sanitizeChoiceBlock(block)
      const prevAnswerRaw = String(block.answer || '').trim()
      const full = blockFullText(block).trim()
      const contentType = block.type === 'knowledge' ? 'knowledge' : 'question'
      const subj = resolveBlockSubject(doc, block, { text: full })
      const imageRel = block.type === 'question' ? await ensureBlockImage(doc, block) : ''
      const info = structuredDocFromText(full, documentPictures(block, imageRel), block.title || doc.title, { contentType, subject: subj })
      // 暂存已累加的大卡片内容；用同一篇合并笔记在内存里复用现有 AI 整理管线处理当前块，再把结果追加回大卡片。
      // 不新建逐题笔记，不额外占用 token，也不覆盖之前已整理（或用户手动编辑）的章节。
      const accumulatedDoc = combinedNote.doc
      const savedManualFields = combinedNote.manualFields ? JSON.parse(JSON.stringify(combinedNote.manualFields)) : null
      combinedNote.doc = JSON.parse(JSON.stringify(info.doc))
      combinedNote.contentType = contentType
      combinedNote.manualFields = {}
      let mode = 'local'
      let blockDoc = combinedNote.doc
      let aiResult = null
      if (useAi) {
        state.docTask.detail = `AI 正在整理「${block.title || '内容块'}」并合并到整张卡片（${i + 1}/${todo.length}）…`
        try {
          const r = await enrichNoteWithAi(combinedNote, {
            action: 'note', fresh: false, questionText: full, silent: true, contentType,
            choiceOptions: isChoiceBlock(block) ? block.options : undefined
          })
          if (r && r.ok && r.ai) { mode = 'ai'; aiOk++; aiResult = r.result || null } else aiFailed++
        } catch (e) { aiFailed++ }
      }
      blockDoc = JSON.parse(JSON.stringify(combinedNote.doc))
      combinedNote.doc = accumulatedDoc
      combinedNote.manualFields = savedManualFields || {}
      if (mode === 'ai' && block.type === 'question' && aiResult) {
        if (isChoiceBlock(block)) await ensureChoiceAnswerFromAi(block, aiResult)
        const sync = applyAiResultToBlock(block, aiResult, { reorganize: false })
        if (sync.answerRejected) rejectedCount++
        const rr = await reconcileDocBlockAfterUpdate(doc, block, prevAnswerRaw)
        if (rr && rr.changed) regraded++
      }
      appendBlockToCombinedNote(combinedNote, block, blockDoc, i, wasNew && firstSection)
      firstSection = false
      combinedNote.title = fixedTitle
      if (fixedFolderId) combinedNote.folderId = fixedFolderId
      combinedNote.updatedAt = localStamp()
      combinedNote.plain = plainFromDoc(combinedNote.doc)
      combinedNote.wordCount = countChars(combinedNote.plain)
      combinedNote.preview = previewOf(combinedNote.plain, 78)
      block.noteId = combinedNote.id
      block.noteTitle = combinedNote.title
      block.organizedAt = localStamp()
      block.organizeMode = mode
      created++
      try {
        const saved = await call('saveNote', { note: snapshotNote(combinedNote) }, 30000)
        if (saved && saved.note && saved.note.updatedAt) combinedNote.updatedAt = saved.note.updatedAt
      } catch (e) {}
      if (state.currentId === combinedNote.id) state.docRevision++
      scheduleSaveDoc(doc, 200)
    }
    combinedNote.contentType = all.some(b => b.type === 'question') ? 'question' : 'knowledge'
    if (doc.stats) doc.stats.answered = all.filter(b => b.type === 'question' && (b.answer || b.analysis)).length
    await persistDocMeta(doc)
    const skipped = skipOrganized + skipManual + skipEmpty
    const bits = [`已将 ${created} 项合并整理到 1 张卡片《${combinedNote.title}》`]
    if (useAi) bits.push(aiOk ? `AI 增强 ${aiOk} 项${aiFailed ? `（${aiFailed} 项回退本地规则）` : ''}` : '未连上在线 AI，已用本地规则生成')
    if (regraded) bits.push(`已按你之前的作答重新判分 ${regraded} 题`)
    if (rejectedCount) bits.push(`${rejectedCount} 题 AI 未返回明确选项字母，答案未写入`)
    if (skipped) bits.push(`跳过 ${skipped} 项（已整理/手动修改/空内容）`)
    bits.push(`预计本次调用约 ${useAi ? estTokens.toLocaleString() : 0} tokens，只追加新增内容`)
    toast(bits.join('；'), 'success')
    return { created, combined: true, noteId: combinedNote.id, aiOk, aiFailed, regraded, rejectedCount, skippedOrganized: skipOrganized, skippedManual: skipManual, skippedEmpty: skipEmpty, estTokens: useAi ? estTokens : 0 }
  } catch (e) {
    try { combinedNote.plain = plainFromDoc(combinedNote.doc); combinedNote.preview = previewOf(combinedNote.plain, 78); await call('saveNote', { note: snapshotNote(combinedNote) }, 30000) } catch (err) {}
    try { await persistDocMeta(doc) } catch (err) {}
    const msg = (e && e.message) ? e.message : String(e)
    toast('合并整理中断：' + msg + `（已完成 ${created} 项，进度已保存）`, 'error')
    return { created, combined: true, noteId: combinedNote.id, error: msg }
  } finally {
    state.docTask = { active: false, docId: '', kind: '', title: '', current: 0, total: 0, detail: '', error: '' }
  }
}

export function docOrganizePreview(doc, blockIds = null) {
  const all = (doc && doc.blocks) || []
  const ids = Array.isArray(blockIds) ? new Set(blockIds) : null
  const targets = all.filter(b => (!ids || ids.has(b.id)))
  let newCount = 0, organized = 0, manual = 0, empty = 0, tokens = 0
  const activeNoteIds = new Set((state.notes || []).filter(n => n && !n.deletedAt).map(n => n.id))
  for (const b of targets) {
    if (b.noteId && activeNoteIds.has(b.noteId)) { organized++; continue }
    if (b.manualEdit) { manual++; continue }
    const txt = blockFullText(b).trim()
    if (!txt) { empty++; continue }
    newCount++
    tokens += estimateTokens(txt)
  }
  return { total: targets.length, newCount, organized, manual, empty, tokens, useAi: aiAutoAvailable() }
}

// ---------- AI (V10.0 local bridge: streaming / abort / regenerate / offline fallback) ----------
function noteForAi() {
  const n = current.value; if (!n) return null
  return { id: n.id, title: n.title, subject: n.subject, tags: n.tags, plain: n.plain, doc: JSON.parse(JSON.stringify(n.doc)) }
}
export function selectedText() {
  return editorApi && editorApi.getSelectionText ? editorApi.getSelectionText() : ''
}
const TASK_LABEL = { summarize: '总结当前笔记', explain: '解释选中文字', analyze: '解析原题', similar: '生成同类题', extract: '提取知识点', followup: '继续追问' }
const TASK_MODEL_KEY = { followup: 'chat', explain: 'solve', analyze: 'solve', similar: 'solve', summarize: 'organize', extract: 'organize' }
const TASK_INSTRUCTION = {
  summarize: '请用结构化 Markdown 总结当前笔记：先给 2–4 条核心结论，再列关键知识点、易错点；保留重要公式（LaTeX），不要编造笔记中没有的事实。',
  explain: '请解释用户选中的片段：先用一句话说清结论，再分步解释原理与推导，最后给一个易错提醒。',
  analyze: '请解析这道题目：先复述题目要点，再给考点、详细推导步骤、最终答案和易错提醒；化学式可用 mhchem \\ce{}。',
  similar: '请根据当前题目生成 2 道同考点的变式题：先只列题目（不要提前展示答案），再在“参考答案”小节给出简要解析。',
  extract: '请从当前笔记中提取可复习的知识点清单：每条包含知识点名称、一句话解释和掌握程度建议；适合直接做成知识卡片。',
  followup: '请结合当前笔记与对话上下文，准确、简洁地回答用户追问；必要时分点说明，并指出关联知识点。'
}
const pendingAi = new Map()

function buildAiMessages(task, note, selection, question, history, images) {
  const sys = { role: 'system', content: '你是 StudyMoon 星月助手，一名严谨的中文学习助教。回答要准确、简洁、可直接整理进笔记，使用 Markdown；数学公式用 LaTeX 行内 $...$ 或块级 $$...$$；化学式与化学方程式用 mhchem，并写在数学公式内，例如 $\\ce{2H2 + O2 -> 2H2O}$、$\\ce{[Ni(CN)4]^{2-}}$；不要用代码块包裹公式、化学式或整段回答。' + (TASK_INSTRUCTION[task] || TASK_INSTRUCTION.followup) }
  const msgs = [sys]
  for (const m of (history || [])) {
    if (m.role === 'user' && m.text) msgs.push({ role: 'user', content: String(m.text).slice(0, 1200) })
    else if (m.role === 'assistant' && m.text && !m.pending) msgs.push({ role: 'assistant', content: String(m.text).slice(0, 1800) })
  }
  // 兼容单张 dataURL 字符串或多张 { dataUrl } 数组；不截断正文/选中片段，长文由调用方分段处理
  const imageList = (Array.isArray(images) ? images : images ? [images] : [])
    .map(im => typeof im === 'string' ? im : (im && im.dataUrl) || '')
    .filter(Boolean)
  const parts = []
  if (note) {
    const plain = sanitizePromptText(note.plain || '')
    if (plain) {
      parts.push('【当前笔记】\n标题：' + (note.title || '未命名') + '\n学科：' + (note.subject || '未分类') + '\n标签：' + ((note.tags || []).join('、') || '无') + '\n正文：\n' + plain)
    } else if (!imageList.length) {
      parts.push('【当前笔记】\n标题：' + (note.title || '未命名') + '\n（仅保留了题目截图，正文暂无识别文字）')
    }
  }
  if (selection) parts.push('【选中片段 / 题目】\n' + String(selection))
  if (question) parts.push('【我的问题】\n' + String(question).slice(0, 1200))
  if (imageList.length) parts.push('【题目截图】\n' + (task === 'analyze' ? '请先准确识别截图中的题干、选项、公式与已知数据，再按任务要求完成原题解析。' : '请结合题目截图内容回答。'))
  if (!parts.length) parts.push('请回答：' + (TASK_LABEL[task] || '帮我整理学习内容'))
  if (task === 'summarize' && !question) parts.push('请按任务要求总结上面这篇笔记。')
  if (imageList.length) {
    msgs.push({
      role: 'user', content: [
        { type: 'text', text: parts.join('\n\n') },
        ...imageList.map(url => ({ type: 'image_url', image_url: { url } }))
      ]
    })
  } else {
    msgs.push({ role: 'user', content: parts.join('\n\n') })
  }
  return msgs
}

function messageContentText(content) {
  if (typeof content === 'string') return content
  if (Array.isArray(content)) return content.filter(x => x && x.type === 'text').map(x => x.text || '').join('\n')
  return String(content || '')
}

function buildManualPrompt(task, note, selection, question, history, images) {
  const msgs = buildAiMessages(task, note, selection, question, history, images)
  const lines = []
  lines.push(messageContentText(msgs[0].content))
  const hist = (history || []).filter(m => m.text && !m.pending).slice(-4)
  if (hist.length) {
    lines.push('\n【最近对话】\n' + hist.map(m => (m.role === 'user' ? '我：' : '助手：') + String(m.text).slice(0, 500)).join('\n'))
  }
  lines.push('\n' + messageContentText(msgs[msgs.length - 1].content))
  const lastContent = msgs[msgs.length - 1].content
  const imageCount = Array.isArray(lastContent) ? lastContent.filter(x => x && x.type === 'image_url').length : 0
  if (imageCount) lines.push('\n（注：本次任务附带了 ' + imageCount + ' 张题目截图，请直接识别图片内容作答。）')
  lines.push('\n——\n请按以上要求用中文回答，公式使用 LaTeX，便于我直接粘贴回 StudyMoon 笔记。')
  return lines.join('\n')
}

function finishAi(requestId) {
  pendingAi.delete(requestId)
  if (state.aiChat.activeId === requestId) {
    state.aiChat.busy = false; state.aiChat.aborting = false; state.aiChat.activeId = ''
  }
}

function applyAiMeta(msg, p) {
  if (p.provider) msg.provider = p.provider
  if (p.model) msg.model = p.model
  if (p.cost) msg.cost = p.cost
  if (p.costHint) msg.costHint = p.costHint
  if (p.paid != null) msg.paid = !!p.paid
  if (p.local != null) msg.engineLocal = !!p.local
}

function handleAiStream(p) {
  const entry = pendingAi.get(p.requestId); if (!entry) return
  const msg = entry.asstMsg
  applyAiMeta(msg, p)
  if (p.kind === 'chunk') {
    msg.pending = false; msg.streaming = true
    msg.text = (msg.text || '') + (p.text || '')
  } else if (p.kind === 'done') {
    msg.pending = false; msg.streaming = false
    if (p.text) msg.text = p.text
    msg.aborted = !!p.aborted
    if (msg.aborted) msg.notice = '已中断生成，保留了已输出的内容'
    if (entry.sourceText && msg.text && msg.text.trim()) {
      msg.meta.consistency = checkStudyConsistency(entry.sourceText, { analysis: msg.text, core: [], related: [], pitfalls: [], question: '', answer: '', cards: [], tags: [] })
    }
    finishAi(p.requestId)
  } else if (p.kind === 'error') {
    msg.pending = false; msg.streaming = false
    if (p.text) msg.text = p.text
    msg.error = p.error || '模型调用失败'
    finishAi(p.requestId)
  }
}

function aiThreadHistory(reuseUser) {
  let list = state.aiChat.thread.slice()
  if (reuseUser) {
    let idx = -1
    for (let i = list.length - 1; i >= 0; i--) { if (list[i].role === 'user') { idx = i; break } }
    if (idx >= 0) list = list.slice(0, idx)
  }
  return list.filter(m => m.role === 'user' || (m.role === 'assistant' && m.text && !m.pending)).slice(-6)
}

function refreshNoteDerived(note) {
  const snap = snapshotNote(note)
  note.plain = snap.plain
  note.wordCount = snap.wordCount
  note.preview = snap.preview
}

function dominantSubject(items) {
  const counts = new Map()
  for (const it of items || []) {
    const s = String(it && it.subject || '').trim()
    if (s) counts.set(s, (counts.get(s) || 0) + 1)
  }
  let best = ''
  let max = 0
  for (const [name, count] of counts) {
    if (count > max) { best = name; max = count }
  }
  return best || '其他'
}

function localDateLabel() {
  const stamp = localStamp()
  return String(stamp || '').slice(0, 10)
}

function launchAssistantActionText(intent) {
  return {
    type: 'assistant-action',
    intent: intent.type,
    raw: intent.raw || '',
    at: Date.now()
  }
}

export async function runAssistantAction(action) {
  if (!action || !action.type) return false
  if (action.type === 'open-note') {
    const ok = await focusNoteForAi(action.noteId)
    if (!ok) toast('找不到这篇档案或笔记，可能已被删除', 'info')
    return ok
  }
  if (action.type === 'open-doc') {
    const focus = action.blockId || action.page ? { blockId: action.blockId || null, page: action.page || null } : null
    const ok = openDocument(action.docId, focus)
    if (!ok) toast('找不到这份资料，可能已被删除', 'info')
    return ok
  }
  if (action.type === 'view') {
    setView(action.view)
    return true
  }
  return false
}

async function focusNoteForAi(noteId) {
  const note = state.notes.find(n => n.id === noteId && !n.deletedAt)
  if (!note) return false
  try { await flushSave() } catch (e) {}
  state.nav.view = 'notes'
  state.nav.subject = ''
  state.nav.folderId = ''
  state.nav.tag = ''
  state.nav.tagGroup = ''
  state.nav.search = ''
  state.nav.recent = false
  if (state.currentId === noteId) state.docRevision++
  else setCurrentNoteLocal(noteId)
  return true
}

async function persistNoteToHost(note) {
  const res = await call('saveNote', { note: snapshotNote(note) }, 30000)
  if (res && res.ok === false) throw new Error(res.error || res.message || '保存笔记失败')
  if (res && res.note && res.note.updatedAt) note.updatedAt = res.note.updatedAt
  return note
}

async function executeCreateArchiveIntent(intent) {
  const topics = Array.isArray(intent.topics) ? intent.topics.filter(Boolean) : []
  if (!topics.length) {
    const sug = collectArchiveSuggestions(state.documents)
    let text = '### 想给哪类题建专题档案？\n请直接告诉我关键词，例如：\n- `帮我把我做过的「单缝、空气劈尖」单独整理成专题档案`\n- `把错题里的电磁感应整理成错题档案`'
    if (sug && sug.doneCount) {
      const top = (sug.chapters || []).slice(0, 4).map(c => `${c.name}（${c.count}）`).join('、')
      text += `\n\n你目前已作答 ${sug.doneCount} 道题` + (top ? `，主要章节：${top}` : '') + '。'
    }
    return { text, actions: [], meta: { kind: 'create_archive', needTopic: true } }
  }

  let scope = intent.scope || 'auto'
  let items = collectArchiveItems({ documents: state.documents, mistakes: state.mistakes, topics, scope })
  if (scope === 'auto') {
    const doneItems = collectArchiveItems({ documents: state.documents, mistakes: state.mistakes, topics, scope: 'done' })
    if (doneItems.length) { items = doneItems; scope = 'done' }
    else { items = collectArchiveItems({ documents: state.documents, mistakes: state.mistakes, topics, scope: 'all' }); scope = 'all' }
  }
  if (!items.length) {
    const sug = collectArchiveSuggestions(state.documents)
    let text = `### 没有找到可归档的题目\n没有找到包含「${topics.join('、')}」的${scopeLabelOf(scope)}。`
    if (scope === 'done') text += '\n这次只检索了已作答记录；如果想把资料里还没做的同主题题也收进去，可以说“把所有单缝和空气劈尖的题目整理成档案”。'
    else if (scope === 'wrong') text += '\n错题本和已作答错题里暂时没有命中；可以改成“把所有单缝、空气劈尖的题目整理成档案”。'
    if (sug && sug.doneCount) text += `\n目前共作答 ${sug.doneCount} 道题，可以换个更短的关键词再试。`
    return { text, actions: [], meta: { kind: 'create_archive', topics, items: 0 } }
  }

  const title = `专题档案｜${topics.join('、')}`.slice(0, 60)
  const archiveKey = `archive:${topics.join(' ').toLowerCase()}`
  const groups = groupArchiveItems(items, topics)
  const dateLabel = localDateLabel()
  const existing = state.notes.find(n => !n.deletedAt && n.archiveMeta && n.archiveMeta.key === archiveKey)
  let note = existing || null
  let updatedCount = 0
  let created = false
  try {
    if (existing) {
      try { await flushSave() } catch (e) {}
      const oldKeys = new Set(Array.isArray(existing.archiveMeta.itemKeys) ? existing.archiveMeta.itemKeys : [])
      const newItems = items.filter(it => !oldKeys.has(it.key))
      if (newItems.length) {
        const newGroups = groupArchiveItems(newItems, topics)
        const supMd = buildArchiveNoteMarkdown({ title, topics, groups: newGroups, scope, dateLabel, supplement: true, supplementItems: newItems })
        const nodes = richFromText(supMd, { autoChem: true })
        if (!existing.doc || existing.doc.type !== 'doc') existing.doc = { type: 'doc', content: [] }
        if (!Array.isArray(existing.doc.content)) existing.doc.content = []
        existing.doc.content.push(...nodes)
        refreshNoteDerived(existing)
        existing.updatedAt = localStamp()
        existing.tags = Array.from(new Set([...(existing.tags || []), '专题档案', ...topics]))
        const mergedKeys = Array.from(new Set([...oldKeys, ...newItems.map(it => it.key)]))
        existing.archiveMeta = {
          ...existing.archiveMeta,
          key: archiveKey,
          topics,
          scope,
          itemKeys: mergedKeys,
          count: mergedKeys.length,
          updatedAt: existing.updatedAt
        }
        await persistNoteToHost(existing)
        updatedCount = newItems.length
      }
    } else {
      const md = buildArchiveNoteMarkdown({ title, topics, groups, scope, dateLabel })
      const stamp = localStamp()
      note = {
        id: uid('n'),
        title,
        subject: dominantSubject(items),
        folderId: null,
        contentType: 'question',
        tags: Array.from(new Set(['专题档案', ...topics])),
        favorite: false,
        createdAt: stamp,
        updatedAt: stamp,
        deletedAt: null,
        doc: { type: 'doc', content: richFromText(md, { autoChem: true }) },
        plain: '',
        wordCount: 0,
        preview: '',
        source: '星月助手 · 专题档案',
        archiveMeta: {
          key: archiveKey,
          topics,
          scope,
          itemKeys: items.map(it => it.key),
          count: items.length,
          createdAt: stamp,
          updatedAt: stamp
        }
      }
      refreshNoteDerived(note)
      state.notes.unshift(note)
      try {
        await persistNoteToHost(note)
        created = true
      } catch (e) {
        state.notes = state.notes.filter(x => x.id !== note.id)
        throw e
      }
    }
  } catch (e) {
    throw new Error('保存专题档案失败：' + (e && e.message ? e.message : e))
  }

  await focusNoteForAi(note.id)

  const text = buildArchiveReplyMarkdown({
    title, topics, groups, scope, dateLabel,
    existing: !!existing && !created,
    updated: updatedCount,
    created
  })
  const actions = [{ type: 'open-note', noteId: note.id, label: existing && !updatedCount ? '定位到档案' : '打开档案' }]
  const seenDocs = new Set()
  for (const it of items) {
    if (!it.docId || seenDocs.has(it.docId) || actions.length >= 3) continue
    seenDocs.add(it.docId)
    const dt = String(it.docTitle || '').replace(/\s+/g, ' ').slice(0, 12)
    actions.push({
      type: 'open-doc',
      docId: it.docId,
      blockId: it.blockId || null,
      page: it.page || null,
      label: seenDocs.size === 1 && dt ? `查看来源：${dt}` : '查看来源资料'
    })
  }
  return {
    text,
    actions,
    meta: {
      kind: 'create_archive',
      noteId: note.id,
      archiveKey,
      topics,
      scope,
      items: items.length,
      updated: updatedCount,
      existing: !!existing && !created
    }
  }
}

function executeStatsIntent(intent) {
  const topics = Array.isArray(intent.topics) ? intent.topics.filter(Boolean) : []
  const stats = computeStudyStats({ documents: state.documents, mistakes: state.mistakes, topics, now: Date.now() })
  const text = buildStudyStatsMarkdown(stats, topics, { focus: intent.focus || 'all' })
  const actions = []
  if (stats.mistakes.total > 0 || intent.focus === 'wrong') actions.push({ type: 'view', view: 'mistakes', label: '打开错题本' })
  const firstDoc = (stats.matchedDocs || [])[0]
  if (firstDoc) actions.push({ type: 'open-doc', docId: firstDoc.docId, blockId: firstDoc.blockId || null, page: firstDoc.page || null, label: '查看相关题目' })
  return { text, actions, meta: { kind: 'stats', topics } }
}

async function executeReviewPlanIntent() {
  const now = Date.now()
  const dateLabel = localDateLabel()
  const title = `今日复习清单｜${dateLabel}`
  const plan = collectReviewPlan({ documents: state.documents, mistakes: state.mistakes, now, limit: 8 })
  if (!plan.items.length) {
    return {
      text: '### 今天暂时没有需要复习的内容\n目前没有到期错题，也没有已作答的题目可回顾。可以先去做几道题，或导入新资料后再让我生成复习清单。',
      actions: [{ type: 'view', view: 'mistakes', label: '打开错题本' }],
      meta: { kind: 'review_plan', count: 0 }
    }
  }
  const planKey = `review:${dateLabel}`
  const existing = state.notes.find(n => !n.deletedAt && n.aiPlanKey === planKey)
  let note = existing || null
  if (existing) {
    await focusNoteForAi(existing.id)
  } else {
    try {
      const md = buildReviewPlanNoteMarkdown(plan, dateLabel)
      const stamp = localStamp(now)
      note = {
        id: uid('n'),
        title,
        subject: plan.items[0].subject || '其他',
        folderId: null,
        contentType: 'knowledge',
        tags: ['复习清单', '星月助手'],
        favorite: false,
        createdAt: stamp,
        updatedAt: stamp,
        deletedAt: null,
        doc: { type: 'doc', content: richFromText(md, { autoChem: true }) },
        plain: '',
        wordCount: 0,
        preview: '',
        source: '星月助手 · 今日复习清单',
        aiPlanKey: planKey,
        planItemKeys: plan.items.map(it => it.key)
      }
      refreshNoteDerived(note)
      state.notes.unshift(note)
      try { await persistNoteToHost(note) } catch (e) {
        state.notes = state.notes.filter(x => x.id !== note.id)
        throw new Error('保存复习清单失败：' + (e && e.message ? e.message : e))
      }
    } catch (e) {
      throw e
    }
    await focusNoteForAi(note.id)
  }
  const text = buildReviewPlanReplyMarkdown({ title, plan, existing: !!existing, dateLabel })
  const actions = [
    { type: 'open-note', noteId: note.id, label: existing ? '打开今日复习清单' : '打开复习清单' },
    { type: 'view', view: 'review', label: '去复习错题' }
  ]
  return { text, actions, meta: { kind: 'review_plan', noteId: note.id, planKey, count: plan.items.length, existing: !!existing } }
}

async function executeOpenIntent(intent) {
  const keywords = Array.isArray(intent.keywords) ? intent.keywords.filter(Boolean) : []
  const target = intent.target || 'note'
  let matches = findNotesForQuery(state.notes, keywords, { archiveOnly: target === 'archive' })
  if (!matches.length) matches = findNotesForQuery(state.notes, keywords, { archiveOnly: false })
  if (matches.length) {
    const first = matches[0].note
    const ok = await focusNoteForAi(first.id)
    if (!ok) return { text: '### 没有打开成功\n目标笔记可能已被删除，请重新搜索。', actions: [], meta: { kind: 'open', found: false } }
    let text = ''
    if (!keywords.length) {
      text = `### 已为你打开《${first.title || '未命名笔记'}》\n共找到 ${matches.length} 篇笔记，已打开最近更新的一篇。`
    } else if (matches.length > 1) {
      text = `### 已为你打开《${first.title || '未命名笔记'}》\n命中关键词「${keywords.join('、')}」，另外还有 ${matches.length - 1} 篇相关结果，可在下方切换：`
    } else {
      text = `### 已为你打开《${first.title || '未命名笔记'}》\n命中关键词「${keywords.join('、')}」。`
    }
    const actions = matches.slice(0, 4).map(m => ({
      type: 'open-note',
      noteId: m.note.id,
      label: (m.note.id === first.id ? '已打开：' : '打开：') + String(m.note.title || '未命名笔记').slice(0, 14)
    }))
    return { text, actions, meta: { kind: 'open', found: true, noteId: first.id, count: matches.length } }
  }

  if (keywords.length) {
    const docs = state.documents.filter(d => d && !d.deletedAt && keywords.some(k => matchTopic([d.title, d.filename, d.subject].filter(Boolean).join(' '), k)))
    if (docs.length) {
      const first = docs[0]
      openDocument(first.id)
      const actions = docs.slice(0, 3).map(d => ({
        type: 'open-doc',
        docId: d.id,
        label: '打开资料：' + String(d.title || d.filename || '未命名').slice(0, 14)
      }))
      return {
        text: `### 已为你打开资料《${first.title || first.filename || '未命名资料'}》\n没有找到同名笔记或专题档案，已在资料库中打开命中的资料。`,
        actions,
        meta: { kind: 'open', found: true, docId: first.id }
      }
    }
  }

  const archives = state.notes.filter(n => !n.deletedAt && n.archiveMeta).slice(0, 4)
  const actions = archives.map(n => ({ type: 'open-note', noteId: n.id, label: '打开：' + String(n.title || '专题档案').slice(0, 14) }))
  const label = keywords.length ? `「${keywords.join('、')}」` : ''
  let text = `### 没有找到${label}相关的档案或笔记`
  if (target === 'archive' && keywords.length) {
    text += `\n可以让我先建一个，例如：\`帮我把我做过的「${keywords.join('、')}」单独整理成专题档案\`。`
  } else {
    text += '\n可以换个更短的关键词，或告诉我“帮我建一个……专题档案”。'
  }
  return { text, actions, meta: { kind: 'open', found: false } }
}

function executeOpenViewIntent(intent) {
  const view = intent.view || 'mistakes'
  setView(view)
  let text = '### 已为你切换到错题本'
  if (view === 'review') text = '### 已为你切换到复习页面'
  else if (view === 'time') text = '### 已为你切换到学习时间视图'
  else if (view === 'docs') text = '### 已为你切换到资料库'
  else if (view === 'notes') text = '### 已为你切换到笔记页'
  return { text, actions: [], meta: { kind: 'open_view', view } }
}

async function executeAssistantIntent(intent) {
  if (!intent || !intent.type) return { text: '', actions: [], meta: {} }
  if (intent.type === 'create_archive') return await executeCreateArchiveIntent(intent)
  if (intent.type === 'stats') return executeStatsIntent(intent)
  if (intent.type === 'review_plan') return await executeReviewPlanIntent()
  if (intent.type === 'open') return await executeOpenIntent(intent)
  if (intent.type === 'open_view') return executeOpenViewIntent(intent)
  return { text: '', actions: [], meta: {} }
}

async function runAiAction(intent, question) {
  if (state.aiChat.busy) { toast('助手正在回复，可先点击停止生成', 'info'); return }
  const requestId = uid('req')
  const now = Date.now()
  const userMsg = { id: uid('msg'), role: 'user', text: question, at: now, task: 'followup', question, selection: '', userLabel: '', vision: false }
  state.aiChat.thread.push(userMsg)
  const asstMsg = reactive({
    id: uid('msg'),
    role: 'assistant',
    task: 'followup',
    question,
    text: '',
    at: now,
    pending: true,
    streaming: false,
    error: '',
    notice: '',
    provider: '星月助手 · 本地操作',
    model: '智能学习操作',
    cost: '本地执行 · 不产生费用',
    paid: false,
    local: true,
    engineLocal: true,
    manual: false,
    actionMode: true,
    actions: [],
    meta: { task: 'followup', question, selection: '', userLabel: '', vision: false, result: null },
    prompt: '',
    inserted: false,
    aborted: false
  })
  state.aiChat.thread.push(asstMsg)
  state.aiChat.busy = true
  state.aiChat.aborting = false
  state.aiChat.activeId = requestId
  try {
    const res = await executeAssistantIntent(intent)
    asstMsg.pending = false
    asstMsg.streaming = false
    asstMsg.text = res.text || '操作已完成。'
    asstMsg.actions = Array.isArray(res.actions) ? res.actions : []
    asstMsg.meta.result = res.meta || null
  } catch (e) {
    asstMsg.pending = false
    asstMsg.streaming = false
    asstMsg.error = e && e.message ? e.message : '操作失败'
    asstMsg.text = '这次操作没有完成，原有笔记和作答记录没有被改动。可以检查后重试。'
  } finally {
    finishAi(requestId)
  }
}

export async function runAi(task, opts = {}) {
  if (state.aiChat.busy) { toast('助手正在回复，可先点击停止生成', 'info'); return }
  if (task === 'followup' && opts.question) {
    let intent = parseAiIntent(opts.question)
    if (!intent) {
      const lastAsst = [...state.aiChat.thread].reverse().find(m => m.role === 'assistant')
      const pendingResult = lastAsst && lastAsst.meta && lastAsst.meta.result
      if (pendingResult && pendingResult.kind === 'create_archive' && pendingResult.needTopic && String(opts.question).trim().length <= 80) {
        const topics = splitTopics(opts.question)
        if (topics.length) intent = { type: 'create_archive', topics, scope: 'auto', raw: opts.question, fromFollowup: true }
      }
    }
    if (intent) { await runAiAction(intent, opts.question); return }
  }
  let note = noteForAi()
  let selection = cleanQuestionText(opts.selection != null ? opts.selection : (task === 'explain' ? selectedText() : ''))
  if (task === 'explain' && !selection.trim()) { toast('请先在笔记中选中要解释的文字', 'info'); return }
  if (!note && task !== 'followup') { toast('请先打开一篇笔记', 'info'); return }
  const question = opts.question || ''
  // summarize / analyze / explain：有原题截图且配置视觉模型时，主动读取原图一起传给模型（即使已有正文/选中文字），modelKey 用 vision
  let visionImages = []
  if (note && hasVisionModel() && ['summarize', 'analyze', 'explain'].includes(task)) {
    visionImages = await readVisionImages(note)
  }
  if (task === 'analyze' && note && !selection.trim()) {
    const live = state.notes.find(n => n.id === note.id) || null
    let qText = noteQuestionText(live || note, '')
    if (!qText.trim() && live) {
      // OCR 文本丢空/仅占位语：先自动重新 OCR，恢复成功则按文本解析
      const recovered = await recoverQuestionFromNote(live)
      if (recovered) {
        qText = recovered
        if (live.id === state.currentId) { state.docRevision++; await saveNow() } else await persistNoteSilently(live)
        note = noteForAi() || { ...note, plain: live.plain, doc: JSON.parse(JSON.stringify(live.doc)) }
      }
    }
    if (qText.trim()) selection = qText
    else if (!visionImages.length) {
      const rel = firstQuestionImage(live || note)
      if (rel) {
        toast('OCR 未识别到题目文字：请先点原题卡片上的「重新 OCR」或补全题干；也可在「设置 → AI 模型 → 任务模型分配 → 截图识题」配置支持图片的视觉模型后直接看图解析', 'info')
        return
      }
    }
  }
  const userText = task === 'followup' ? question : (task === 'explain' ? '解释：' + selection.slice(0, 120) : (opts.userLabel || TASK_LABEL[task] || task))
  const history = aiThreadHistory(!!opts._reuseUser)
  if (!opts._reuseUser) {
    state.aiChat.thread.push({ id: uid('msg'), role: 'user', task, text: userText, at: Date.now() })
  }
  const asstMsg = reactive({
    id: uid('msg'), role: 'assistant', task, text: '', pending: true, manual: false, local: false,
    provider: '', model: '', prompt: '', error: '', notice: '', inserted: false, at: Date.now(),
    streaming: false, aborted: false, engineLocal: false, cost: '', costHint: '', paid: false,
    meta: { task, selection, question, userLabel: opts.userLabel || '', vision: visionImages.length > 0, consistency: null, chunks: 0 }
  })
  state.aiChat.thread.push(asstMsg)
  const requestId = uid('req')
  asstMsg.requestId = requestId
  state.aiChat.busy = true; state.aiChat.aborting = false; state.aiChat.activeId = requestId

  // 长文分段：summarize 的 note.plain >6000，或 explain/analyze 输入 >2500 时，按 splitLongText 逐段无流式调用再汇总；不用前 N 字符截断
  const plainText = note ? sanitizePromptText(note.plain || '') : ''
  const sourceText = task === 'explain' ? selection : plainText
  const longThreshold = task === 'summarize' ? 6000 : 2500
  const chunks = (sourceText && sourceText.length > longThreshold) ? splitLongText(sourceText, longThreshold) : null
  pendingAi.set(requestId, { asstMsg, task, note, selection, question, visionImages, sourceText })

  if (chunks && chunks.length > 1) {
    const modelKey = visionImages.length ? 'vision' : (TASK_MODEL_KEY[task] || 'chat')
    const chunkTexts = []
    let failed = ''
    for (let i = 0; i < chunks.length; i++) {
      const pseudoNote = (task === 'summarize' || task === 'analyze') ? { ...note, plain: chunks[i] } : note
      const chunkSelection = task === 'explain' ? chunks[i] : selection
      const messages = buildAiMessages(task, pseudoNote, chunkSelection, question, history, visionImages)
      const prompt = buildManualPrompt(task, pseudoNote, chunkSelection, question, history, visionImages)
      let res = null
      try { res = await call('aiTaskAsync', { task: 'followup', mode: state.ai && state.ai.mode, modelKey, messages, prompt, requestId }, 180000) }
      catch (e) { res = { ok: false, error: e && e.message ? e.message : String(e) } }
      if (!res || !res.ok || res.manual || !res.text) {
        failed = (res && res.error) || (res && res.manual ? '当前为复制桥接模式' : (res && res.offline ? '未检测到可用模型' : '分段调用未返回内容'))
        break
      }
      chunkTexts.push(res.text)
    }
    asstMsg.pending = false; asstMsg.streaming = false
    asstMsg.meta.chunks = chunks.length
    if (failed) {
      // 分段失败：明确报错，不伪造中间内容，原有笔记未被改动
      asstMsg.error = failed
      asstMsg.text = '分段处理未完成：' + failed + '。原有笔记未被改动，可缩短篇幅后重试。'
      finishAi(requestId)
      return
    }
    let mergedText = chunkTexts.join('\n\n---\n\n')
    if (chunkTexts.length > 1) {
      const mergeMessages = [
        { role: 'system', content: TASK_INSTRUCTION[task] || TASK_INSTRUCTION.followup },
        { role: 'user', content: '请把下面这些分段整理结果汇总为一篇连贯、不重复的 Markdown 回答，保留关键公式与结论，不要补充原文没有的事实：\n\n' + chunkTexts.join('\n\n---\n\n') }
      ]
      const mergeRes = await call('aiTaskAsync', { task: 'followup', mode: state.ai && state.ai.mode, modelKey, messages: mergeMessages, prompt: '', requestId }, 180000)
        .catch(e => ({ ok: false, error: e && e.message ? e.message : String(e) }))
      if (mergeRes && mergeRes.ok && mergeRes.text) mergedText = mergeRes.text
    }
    asstMsg.text = mergedText
    asstMsg.meta.consistency = sourceText.trim() ? checkStudyConsistency(sourceText, { analysis: mergedText, core: [], related: [], pitfalls: [], question: '', answer: '', cards: [], tags: [] }) : { ok: true, score: 1, issues: [] }
    asstMsg.meta.vision = visionImages.length > 0
    finishAi(requestId)
    return
  }

  const messages = buildAiMessages(task, note, selection, question, history, visionImages)
  const prompt = buildManualPrompt(task, note, selection, question, history, visionImages)
  try {
    const res = await call('aiChat', { requestId, task, modelKey: visionImages.length ? 'vision' : (TASK_MODEL_KEY[task] || 'chat'), messages, prompt, mode: state.ai.mode }, 30000)
    if (res && res.manual) {
      asstMsg.pending = false; asstMsg.manual = true; asstMsg.prompt = res.prompt || prompt
      asstMsg.provider = res.provider || '豆包工作（复制桥接）'; asstMsg.cost = '复制桥接 · 不产生费用'
      asstMsg.text = '当前使用「豆包工作（复制桥接）」模式。我已准备好本次任务的提示词，复制到任意对话模型，再把回复粘贴回笔记即可。'
      finishAi(requestId)
    } else if (!res || !res.ok || !res.streaming) {
      asstMsg.pending = false; asstMsg.local = true; asstMsg.provider = '本地规则整理'
      asstMsg.cost = '离线 · 不产生费用'; asstMsg.text = localAiText(task, note, selection, question)
      if (res && res.error) asstMsg.notice = res.error
      finishAi(requestId)
    } else {
      applyAiMeta(asstMsg, res)
      asstMsg.provider = res.provider || asstMsg.provider || state.ai.modeTitle || '模型'
    }
  } catch (e) {
    asstMsg.pending = false; asstMsg.local = true; asstMsg.provider = '本地规则整理'; asstMsg.cost = '离线 · 不产生费用'
    asstMsg.notice = (e && e.message ? e.message : '调用失败') + '，已自动回退为本地整理'
    asstMsg.text = localAiText(task, note, selection, question)
    finishAi(requestId)
  }
}

export async function abortAi() {
  if (!state.aiChat.busy || !state.aiChat.activeId) return
  state.aiChat.aborting = true
  try { await call('aiAbort', { requestId: state.aiChat.activeId }, 5000) } catch (e) {}
}

export async function regenerateAi(msg) {
  if (!msg || state.aiChat.busy) return
  const idx = state.aiChat.thread.indexOf(msg); if (idx < 0) return
  const meta = { ...(msg.meta || {}) }
  const task = msg.task || 'followup'
  state.aiChat.thread.splice(idx, 1)
  await runAi(task, { ...meta, _reuseUser: true })
}

export function tryLocalForMessage(msg) {
  if (!msg) return
  const note = noteForAi()
  msg.manual = false; msg.local = true; msg.provider = '本地规则整理'; msg.model = ''
  msg.error = ''; msg.aborted = false; msg.streaming = false; msg.pending = false
  msg.cost = '离线 · 不产生费用'; msg.notice = '已改用本地规则整理'
  const task = msg.task || 'followup'
  const sel = task === 'explain' ? (msg.meta?.selection || '') : ''
  const q = msg.meta?.question || (task === 'followup' ? (state.aiChat.thread.filter(m => m.role === 'user').slice(-1)[0]?.text || '') : '')
  msg.text = localAiText(task, note, sel, q)
}
export function insertAiMessage(msg) {
  if (!msg || !msg.text || !current.value) return
  const titleMap = { summarize: 'AI 总结', explain: 'AI 解释', analyze: '原题解析', similar: '同类题', extract: '知识点提取', followup: 'AI 追问' }
  const nodes = richFromText(msg.text)
  const c = card('ai', titleMap[msg.task] || 'AI 助手', nodes, { badge: msg.local ? '本地整理' : 'AI 生成' })
  if (state.nav.view !== 'notes' && state.nav.view !== 'favorites') state.nav.view = 'notes'
  if (editorApi && editorApi.appendNodes) { editorApi.appendNodes([c]); msg.inserted = true; toast('已插入到当前笔记末尾', 'success') }
  else toast('当前没有可编辑的笔记', 'info')
}
export const AI_MIGRATE_TARGETS = [
  { key: 'analysis', label: '解析', title: '解析', cardKind: 'ai', badge: 'AI 解析' },
  { key: 'related', label: '关联知识', title: '关联知识', cardKind: 'related', badge: '关联' },
  { key: 'core', label: '核心知识点', title: '核心知识点', cardKind: 'core', badge: '重点' },
  { key: 'pitfall', label: '易错提醒', title: '易错提醒', cardKind: 'pitfall', badge: '高频易错' },
  { key: 'quiz', label: '自测', title: '自测', cardKind: 'quiz', badge: '自测' }
]
// V10.9.1：把右侧 AI 的回答直接迁移到当前笔记的「解析 / 关联知识 / 核心知识点 / 易错提醒 / 自测」卡片
export function migrateAiMessage(msg, key) {
  const n = current.value
  if (!msg || !msg.text) { toast('暂无可迁移的回答内容', 'info'); return false }
  if (!n) { toast('请先打开一篇笔记', 'info'); return false }
  const target = AI_MIGRATE_TARGETS.find(t => t.key === key) || AI_MIGRATE_TARGETS[0]
  if (msg.migrated && msg.migrated[key]) { toast(`这条回答已迁移到「${target.label}」`, 'info'); return true }
  if (state.nav.view !== 'notes' && state.nav.view !== 'favorites') state.nav.view = 'notes'
  const nodes = richFromText(msg.text, { autoChem: true })
  let res = null
  const hasLiveEditor = !!(editorApi && editorApi.migrateToCard && document.querySelector('.ProseMirror'))
  if (hasLiveEditor) {
    try { res = editorApi.migrateToCard(target, nodes) } catch (e) { console.warn('迁移到卡片失败', e) }
  }
  if (!res || !res.ok) {
    // 编辑器未就绪时的兜底：直接修改笔记文档，随后刷新编辑器
    try {
      if (!n.doc || !Array.isArray(n.doc.content)) n.doc = { type: 'doc', content: [] }
      let found = null
      for (const c of n.doc.content) {
        if (c && c.type === 'studyCard' && c.attrs) {
          const match = target.key === 'analysis' ? (c.attrs.kind === 'ai' && /解析/.test(String(c.attrs.title || ''))) : c.attrs.kind === target.cardKind
          if (match) { found = c; break }
        } else if (c && c.type === 'cardGroup') {
          const hit = findCardDeepBy(c.content, x => {
            const a = x.attrs || {}
            return target.key === 'analysis' ? (a.kind === 'ai' && /解析/.test(String(a.title || ''))) : a.kind === target.cardKind
          })
          if (hit) { found = hit; break }
        }
      }
      const jsonNodes = JSON.parse(JSON.stringify(nodes))
      if (found) {
        const txt = plainFromDoc({ type: 'doc', content: found.content || [] })
        const lines = String(txt || '').split('\n').map(s => s.trim()).filter(Boolean)
        const pristine = !lines.length || lines.every(l => isPlaceholderText(l) || /^#/.test(l) || /^回顾与「/.test(l))
        if (target.key === 'analysis' || pristine) found.content = jsonNodes
        else found.content.push({ type: 'horizontalRule' }, ...jsonNodes)
        res = { ok: true, updated: true, replaced: target.key === 'analysis' || pristine, created: false }
      } else {
        const nc = card(target.cardKind, target.title, jsonNodes, { badge: target.badge })
        let insertAt = n.doc.content.length
        if (target.key === 'analysis') {
          const qi = n.doc.content.findIndex(c => c && (
            (c.type === 'studyCard' && c.attrs && c.attrs.kind === 'question') ||
            (c.type === 'cardGroup' && findCardDeep(c.content, 'question'))
          ))
          if (qi >= 0) insertAt = qi + 1
        }
        n.doc.content.splice(insertAt, 0, nc)
        res = { ok: true, updated: false, replaced: false, created: true }
      }
      n.plain = plainFromDoc(n.doc); n.wordCount = countChars(n.plain); n.preview = previewOf(n.plain, 78)
      markDirty()
      if (n.id === state.currentId) state.docRevision++
    } catch (e) { console.warn('迁移兜底失败', e) }
  }
  if (!res || !res.ok) { toast('迁移失败：当前没有可编辑的笔记', 'error'); return false }
  msg.migrated = { ...(msg.migrated || {}), [key]: true }
  toast(res.created ? `已迁移到「${target.label}」卡片` : `已更新「${target.label}」卡片`, 'success')
  return true
}
export async function copyText(text, opts = {}) {
  const s = String(text == null ? '' : text)
  if (!s) { if (!opts.silent) toast('没有可复制的内容', 'info'); return false }
  let ok = false
  // 优先走宿主剪贴板，避免 WebView2 权限/快捷键策略导致复制失败
  if (isHost) {
    try { const res = await call('copyText', { text: s }, 8000); ok = !!(res && res.ok) } catch (e) {}
  }
  if (!ok && navigator.clipboard && navigator.clipboard.writeText) {
    try { await navigator.clipboard.writeText(s); ok = true } catch (e) {}
  }
  if (!ok) {
    try {
      const ta = document.createElement('textarea')
      ta.value = s; ta.style.position = 'fixed'; ta.style.left = '-9999px'; ta.style.top = '0'; ta.style.opacity = '0'
      document.body.appendChild(ta); ta.focus(); ta.select()
      ok = document.execCommand('copy'); ta.remove()
    } catch (e) { ok = false }
  }
  if (ok) { if (!opts.silent) toast(opts.message || '已复制到剪贴板', 'success') }
  else if (!opts.silent) toast('复制失败', 'error')
  return ok
}

/** 读取系统剪贴板文字：宿主优先，浏览器预览回退 navigator.clipboard。 */
export async function readClipboardText() {
  let text = ''
  if (isHost) {
    try {
      const res = await call('readClipboard', {}, 6000)
      if (res && res.ok) text = String(res.text || '')
    } catch (e) {}
  }
  if (!text && typeof navigator !== 'undefined' && navigator.clipboard && navigator.clipboard.readText) {
    try { text = String(await navigator.clipboard.readText() || '') } catch (e) {}
  }
  return text
}

// ---------- settings / shortcuts / data ----------
export async function saveSettings(patch) {
  state.settings = { ...state.settings, ...patch }
  try { await call('saveSettings', { settings: state.settings }) } catch (e) {}
}

// ---------- 桌宠偏好 schema v1：默认 / 枚举 / 归一化（与宿主 PetPreferences 同口径） ----------
export const PET_CONTENTS = [
  { id: 'balance', label: '余额' },
  { id: 'usage', label: '用量' },
  { id: 'study', label: '学习' },
  { id: 'message', label: '台词' }
]
const PET_SKIN_IDS = ['original', 'deepsea', 'sakura', 'mint', 'twilight', 'caramel', 'silver', 'ink', 'ember', 'jyn-anyejinjin', 'jyn-lanhainishang', 'jyn-bingjing', 'foxtail']
// V11.10.0：旧自调 amber 皮肤迁移到 caramel；其余未知 id 回退 original
const PET_SKIN_MIGRATIONS = { amber: 'caramel' }
const PET_WHALE_MODES = ['wander', 'follow', 'still']
const PET_POWER_IDS = ['auto', 'on', 'off']
const PET_RING_STYLE_IDS = ['none', 'avatar', 'progress', 'level']
const PET_THEME_IDS = ['auto', 'dark', 'light']
const PET_LINE_SCENES = ['click', 'feed', 'idle', 'focus', 'sleep', 'wake', 'sit']
const PET_LINE_MODES = ['shuffle', 'random']
const PET_CONTENT_IDS = PET_CONTENTS.map(c => c.id)

function petIsDict(v) { return v && typeof v === 'object' && !Array.isArray(v) }
function petClampNum(v, min, max, dft) { const n = Number(v); return Number.isFinite(n) ? Math.min(max, Math.max(min, n)) : dft }
function petBool(v, dft) { if (typeof v === 'boolean') return v; if (v === undefined || v === null) return dft; return String(v).toLowerCase() === 'true' }
function petEnum(v, ids, dft) { if (typeof v !== 'string') return dft; const t = v.trim().toLowerCase(); return ids.includes(t) ? t : dft }
function petSkinId(v) { if (typeof v !== 'string') return 'original'; let t = v.trim().toLowerCase(); t = PET_SKIN_MIGRATIONS[t] || t; return PET_SKIN_IDS.includes(t) ? t : 'original' }

function normalizePetLines(raw) {
  const src = petIsDict(raw) ? raw : {}
  const custom = {}
  const csrc = petIsDict(src.custom) ? src.custom : {}
  for (const sc of PET_LINE_SCENES) {
    const arr = Array.isArray(csrc[sc]) ? csrc[sc].filter(x => typeof x === 'string') : []
    custom[sc] = arr.slice(0, 30).map(x => x.slice(0, 30))
  }
  return { enabled: petBool(src.enabled, true), mode: petEnum(src.mode, PET_LINE_MODES, 'shuffle'), custom }
}

/** 归一化 settings.pet：缺键补默认、非法枚举回退、类型校验、未知键保留；非 dict 输入回默认（不展开字符串）。 */
export function normalizePet(raw) {
  const src = petIsDict(raw) ? raw : {}
  const out = { ...src }
  out.version = Number.isFinite(Number(src.version)) ? Number(src.version) : 4
  out.skin = petSkinId(src.skin)
  out.bubbleOn = petBool(src.bubbleOn, false)
  out.bubbleContent = petEnum(src.bubbleContent, PET_CONTENT_IDS, 'balance')
  out.bubbleRefreshSec = Math.round((Number.isFinite(Number(src.bubbleRefreshSec)) && Number(src.bubbleRefreshSec) > 0) ? Math.min(300, Math.max(5, Number(src.bubbleRefreshSec))) : 15)
  let items = Array.isArray(src.bubbleItems) ? src.bubbleItems.filter(x => PET_CONTENT_IDS.includes(x)) : []
  items = [...new Set(items)]
  if (!items.length) items = [out.bubbleContent]
  out.bubbleItems = items
  out.form = 'whale'
  // whaleMode: wander 自由散步 / follow 跟随鼠标 / still 原地待着；与旧 roam 联动：still 时 roam=false，否则 roam=true
  let whaleMode = petEnum(src.whaleMode, PET_WHALE_MODES, '')
  if (!whaleMode) whaleMode = (src.roam === false) ? 'still' : 'wander'
  out.whaleMode = whaleMode
  out.roam = whaleMode !== 'still'
  out.sysMonitor = petBool(src.sysMonitor, true)
  let city = typeof src.weatherCity === 'string' ? src.weatherCity.trim() : ''
  out.weatherCity = city ? city.slice(0, 24) : '哈尔滨'
  out.scale = petClampNum(src.scale, 0.6, 1.6, 1.0)
  out.opacity = Math.round(petClampNum(src.opacity, 0.3, 1.0, 1.0) * 20) / 20
  out.alwaysOnTop = petBool(src.alwaysOnTop, true)
  out.animations = petBool(src.animations, true)
  out.passThrough = petBool(src.passThrough, false)
  out.autoStart = petBool(src.autoStart, false)
  out.x = (src.x == null || typeof src.x === 'number') ? src.x : null
  out.y = (src.y == null || typeof src.y === 'number') ? src.y : null
  out.lines = normalizePetLines(src.lines)
  const scripts = petIsDict(src.scripts) ? src.scripts : {}
  out.scripts = { enabled: petBool(scripts.enabled, true), theater: petBool(scripts.theater, true) }
  out.pack = typeof src.pack === 'string' ? src.pack : ''
  out.autoHide = petBool(src.autoHide, true)
  out.powerSave = petEnum(src.powerSave, PET_POWER_IDS, 'auto')
  out.ringStyle = petEnum(src.ringStyle, PET_RING_STYLE_IDS, 'avatar')
  out.showLevelBadge = petBool(src.showLevelBadge, false)
  out.theme = petEnum(src.theme, PET_THEME_IDS, 'auto')
  return out
}

export async function savePetSettings(patch) {
  const p = patch || {}
  state.settings.pet = normalizePet({ ...(state.settings.pet || {}), ...p })
  try {
    const res = await call('petApplyPatch', { patch: p })
    if (res && res.ok) {
      state.settings.pet = normalizePet({ ...(state.settings.pet || {}), ...(res.pet || {}) })
      return res
    }
    throw new Error((res && res.error) || 'petApplyPatch 未生效')
  } catch (e) {
    // 回退旧路径：浅合并后整包 saveSettings（兼容未实现新 RPC 的宿主）
    try { await call('saveSettings', { settings: state.settings }) } catch (e2) {}
    return { ok: false, error: (e && e.message) || String(e) }
  }
}

// ---------- 桌宠 RPC 薄封装（契约见 pet-ui §4.2；运行态宿主权威，前端只读回显） ----------
export async function petApplyPatch(patch) {
  const res = await call('petApplyPatch', { patch: patch || {} })
  if (res && res.ok) state.settings.pet = normalizePet({ ...(state.settings.pet || {}), ...(res.pet || {}) })
  return res
}
export async function petResetPetDefaults() {
  const res = await call('petResetDefaults', {})
  if (res && res.ok) state.settings.pet = normalizePet(res.pet || {})
  return res
}
export async function petGetState() {
  const res = await call('petGetState', {})
  if (res && res.ok) state.petRuntime = { ...(state.petRuntime || {}), ...res }
  return res
}
export async function petAction(action, variant) {
  const params = { action }
  if (variant != null) params.variant = variant
  const res = await call('petAction', params)
  if (res && res.ok) state.petRuntime = { ...(state.petRuntime || {}), ...res }
  return res
}
export async function petFeed() {
  const res = await call('petFeed', {})
  if (res && res.ok) state.petRuntime = { ...(state.petRuntime || {}), ...res }
  return res
}
export async function petSleep() {
  const res = await call('petSleep', {})
  if (res && res.ok) state.petRuntime = { ...(state.petRuntime || {}), ...res }
  return res
}
export async function petFocus(op, minutes, countToStudy) {
  const params = { op }
  if (minutes != null) params.minutes = minutes
  if (countToStudy != null) params.countToStudy = countToStudy
  const res = await call('petFocus', params)
  if (res && res.ok) state.petRuntime = { ...(state.petRuntime || {}), focus: res.focus || (state.petRuntime && state.petRuntime.focus) }
  return res
}
export async function petLedger() {
  const res = await call('petLedger', {})
  if (res && res.ok) state.petLedger = res
  return res
}
export async function petListPacks() {
  const res = await call('petListPacks', {})
  if (res && res.ok) state.petPacks = Array.isArray(res.packs) ? res.packs : []
  return res
}
export async function petImportPack(payload) { return await call('petImportPack', payload || {}) }
export async function petRemovePack(id) { return await call('petRemovePack', { id }) }
export async function petSetPack(id) {
  const res = await call('petSetPack', { id })
  if (res && res.ok && res.pet) state.settings.pet = normalizePet({ ...(state.settings.pet || {}), ...(res.pet || {}) })
  return res
}
export async function petGetPackPreview(id) { return await call('petGetPackPreview', { id }) }
export async function petGetLines() { return await call('petGetLines', {}) }
export async function petSetLines(lines) { return await call('petSetLines', { lines }) }
export async function petTriggerLine(scene) { return await call('petTriggerLine', { scene }) }
export async function saveShortcuts(shortcuts) {
  try {
    const res = await call('setShortcuts', { shortcuts })
    state.shortcutsStatus = { captureOk: !!res.captureOk, selectionOk: !!res.selectionOk, message: res.message || '' }
    if (res.ok) {
      state.settings.shortcuts = { ...shortcuts }
      await saveSettings({ shortcuts: state.settings.shortcuts })
      toast(res.message || '快捷键已保存', res.captureOk && res.selectionOk ? 'success' : 'info')
    } else toast(res.message || '快捷键注册失败', 'error')
    return res
  } catch (e) { toast('快捷键设置失败', 'error'); return { ok: false } }
}
export async function saveAiConfig(cfg, opts = {}) {
  try {
    const res = await call('saveAiSettings', { config: cfg })
    if (res && res.ai) state.ai = { ...state.ai, ...res.ai }
    if (!opts.silent) toast('AI 设置已保存', 'success')
    refreshAiStatus()
    return true
  } catch (e) { if (!opts.silent) toast('保存 AI 设置失败', 'error'); return false }
}

// ---------- 新手引导 / 界面导览（V10.5-M） ----------
export function openOnboarding(step = 0) {
  state.onboarding.tour = false
  state.onboarding.tourStep = 0
  // V11.5：向导共 6 步（0–5），与 OnboardingWizard.vue 的 step setter 口径一致；原 Math.min(3) 会把 4/5 步压回 3
  state.onboarding.step = Math.max(0, Math.min(5, Number(step) || 0))
  state.onboarding.open = true
}
export async function finishOnboarding(opts = {}) {
  const meta = { done: true, version: ONBOARDING_VERSION, completedAt: localStamp(), skippedAi: !!opts.skippedAi }
  state.settings = { ...state.settings, onboarding: meta, lastSeenVersion: APP_VERSION }
  state.onboarding.open = false
  state.announcement.open = false
  try {
    await call('saveSettings', { settings: state.settings })
  } catch (e) {}
  try { localStorage.setItem('studymoon_v9_onboarding', JSON.stringify(meta)) } catch (e) {}
}
export function startFeatureTour() {
  state.onboarding.open = false
  state.onboarding.tour = true
  state.onboarding.tourStep = 0
}
export async function finishFeatureTour() {
  const wasDone = !!(state.settings.onboarding && state.settings.onboarding.done)
  state.onboarding.tour = false
  if (!wasDone) await finishOnboarding()
}
// ---------- V11.0 笔记内手绘 / 版本公告 ----------
export function startNoteInk(tool = 'pen') {
  state.noteInk.tool = tool || 'pen'
  state.noteInk.active = true
  state.noteInk.tick++
}
export function stopNoteInk() {
  if (!state.noteInk.active) return
  state.noteInk.active = false
  state.noteInk.tick++
}
export function toggleNoteInk(tool = 'pen') {
  if (state.noteInk.active && state.noteInk.tool === tool) stopNoteInk()
  else startNoteInk(tool)
}
// V11.0：保存/清除当前笔记页面的手绘墨迹（PNG 资产 rel + 画布逻辑尺寸）
export async function saveNoteInk(noteId, ink) {
  const n = state.notes.find(x => x.id === noteId) || (current.value && current.value.id === noteId ? current.value : null)
  if (!n) return false
  n.ink = ink ? { ...ink } : null
  if (state.currentId === n.id) { markDirty(); await saveNow() }
  else await persistNoteSilently(n)
  return true
}
export function openAnnouncement() {
  state.announcement.open = true
}
export async function closeAnnouncement() {
  state.announcement.open = false
  if (state.settings.lastSeenVersion !== APP_VERSION) {
    try { await saveSettings({ lastSeenVersion: APP_VERSION }) } catch (e) {}
  }
}
export async function aiTest(cfg) {
  try {
    const res = await call('aiTest', { config: cfg }, 60000)
    toast(res.info || (res.ok ? '连接成功' : '连接失败'), res.ok ? 'success' : 'error')
    return res
  } catch (e) { toast('测试失败：' + (e.message || e), 'error'); return { ok: false, info: e.message } }
}
export async function aiFetchModels(cfg) {
  try { const res = await call('aiFetchModels', { config: cfg }, 60000); return res }
  catch (e) { return { ok: false, error: e.message || String(e) } }
}
export async function refreshAiStatus(draft = null) {
  try {
    const res = await call('aiStatus', { draft }, 15000)
    if (res && res.ok) state.aiStatus = res
    return res
  } catch (e) { return null }
}
export async function studyMakeup(seconds = 300, category = '') {
  try {
    const res = await call('studyMakeup', { seconds, category }, 8000)
    if (res && res.study) state.study = { ...state.study, ...res.study }
    state.studyRemind = null
    if (res && res.ok) toast(`已补记 ${Math.round((res.seconds || seconds) / 60)} 分钟「${res.categoryLabel || '学习'}」`, 'success')
    return res
  } catch (e) { toast('补记失败：' + (e.message || e), 'error'); return null }
}
export function dismissStudyRemind() { state.studyRemind = null }
export async function studyBehaviorCorrect(label = 'continue') {
  try {
    const res = await call('studyBehaviorCorrect', { label }, 8000)
    if (res && res.behavior) state.study = { ...state.study, behavior: res.behavior, behaviorCode: res.behavior.code || '', behaviorLabel: res.behavior.label || '', behaviorAction: res.behavior.action || '', behaviorConfidence: res.behavior.confidence, behaviorReason: res.behavior.reason || '' }
    if (res && res.status) state.study = { ...state.study, behavior: res.status, behaviorCode: res.status.code || '', behaviorLabel: res.status.label || '', behaviorAction: res.status.action || '', behaviorConfidence: res.status.confidence, behaviorReason: res.status.reason || '' }
    state.study.manualBehaviorPause = !!(res && res.manualBehaviorPause)
    state.study.manualPauseReason = (res && res.manualPauseReason) || ''
    state.studyRemind = null
    const msg = label === 'continue' || label === 'still-studying' ? '已按「继续学习」恢复计时' : label === 'away' ? '已确认离开并暂停计时' : label === 'distracted' ? '已确认分心并暂停计时' : '已记录本次纠正，会用于个人校准'
    toast(msg, 'success')
    return res
  } catch (e) { toast('纠正记录失败：' + (e.message || e), 'error'); return null }
}
export async function fusionFeedback(modelId, rawP, correct) {
  try {
    const res = await call('fusionFeedback', { modelId, rawP, correct }, 8000)
    if (res && res.summary) state.modelFeedback = res.summary
    return res
  } catch (e) { return null }
}

// ---------- export / history / backup ----------
export async function exportCurrentMd() {
  const n = current.value; if (!n) { toast('没有可导出的笔记', 'info'); return }
  await flushSave()
  try { const res = await call('exportNote', { id: n.id, title: n.title, markdown: `# ${n.title}\n\n- 学科：${n.subject}\n- 标签：${(n.tags || []).join(' / ')}\n- 更新时间：${n.updatedAt}\n\n` + docToMarkdown(n.doc) }, 60000); if (res.ok) toast('已导出：' + (res.path || 'Markdown'), 'success'); else if (!res.canceled) toast(res.error || '导出失败', 'error') }
  catch (e) { toast('导出失败：' + (e.message || e), 'error') }
}
export async function exportAllMd() {
  await flushSave()
  try { const res = await call('exportAll', {}, 120000); if (res.ok) toast(res.info || '已导出全部笔记', 'success'); else if (!res.canceled) toast(res.error || '导出失败', 'error') }
  catch (e) { toast('导出失败：' + (e.message || e), 'error') }
}
export async function exportPdf() {
  if (!current.value) { toast('没有可导出的笔记', 'info'); return }
  await flushSave(); document.body.classList.add('print-mode'); await new Promise(r => setTimeout(r, 120))
  try { const res = await call('exportPdf', { title: current.value.title }, 120000); if (res.ok) toast('已导出 PDF：' + (res.path || ''), 'success'); else if (!res.canceled) toast(res.error || '导出失败', 'error') }
  catch (e) { toast('导出 PDF 失败：' + (e.message || e), 'error') }
  document.body.classList.remove('print-mode')
}

// ---------- 单条笔记结构回填（noteBackfill） ----------
export async function backfillCurrentNote() {
  const n = current.value
  if (!n || n.deletedAt) { toast('请先打开一篇未删除的笔记', 'info'); return }
  if (state.backfill.busy) return
  state.backfill = { open: true, busy: true, noteId: n.id, proposed: null, issues: [], warnings: [], validFields: [], missingFields: [], summary: '', completeness: 0, error: '', empty: false }
  try {
    const res = await call('noteBackfill', { noteId: n.id }, 30000)
    if (!res || res.ok === false) { state.backfill.error = (res && res.error) || '回填失败，宿主未返回有效结果'; return }
    const proposed = res.note || null
    const v = res.validation || {}
    const issues = Array.isArray(v.issues) ? v.issues : []
    const warnings = Array.isArray(v.warnings) ? v.warnings : []
    const validFields = Array.isArray(v.validFields) ? v.validFields : []
    const missingFields = Array.isArray(v.missingFields) ? v.missingFields : []
    const alreadyComplete = !!(n.title && n.subject && n.subject !== '其他') && !issues.length
    state.backfill = {
      open: true, busy: false, noteId: n.id, proposed,
      issues, warnings, validFields, missingFields,
      summary: v.summary || (alreadyComplete ? '当前笔记结构完整，无需回填' : ''),
      completeness: Number(v.completeness) || 0,
      error: '', empty: alreadyComplete
    }
  } catch (e) {
    state.backfill.busy = false
    state.backfill.error = '回填失败：' + (e && e.message ? e.message : e)
  }
}
export function closeBackfill() { if (!state.backfill.busy) state.backfill.open = false }
export async function applyBackfill() {
  const n = current.value
  const bf = state.backfill
  if (!n || !bf.proposed || bf.busy) return
  const p = bf.proposed
  const manual = n.manualFields && typeof n.manualFields === 'object' ? n.manualFields : {}
  const patch = {}
  if (!manual.title && !String(n.title || '').trim() && String(p.title || '').trim()) patch.title = String(p.title).trim().slice(0, 100)
  if (!manual.subject && (!n.subject || n.subject === '其他') && String(p.subject || '').trim() && p.subject !== '其他') patch.subject = String(p.subject).trim()
  const proposedTags = Array.isArray(p.knowledge_points) ? p.knowledge_points.map(String).filter(Boolean).slice(0, 8) : []
  if (!manual.tags && !(n.tags || []).length && proposedTags.length) patch.tags = proposedTags
  if (!Object.keys(patch).length) { toast('没有需要回填的缺失字段（手动填写的内容已保留）', 'info'); closeBackfill(); return }
  updateCurrentMeta(patch, true)
  await flushSave()
  state.backfill.open = false
  toast(`已回填：${Object.keys(patch).join('、')}`, 'success')
}

// ---------- 导入失败条目级报告 ----------
export function showImportReport(items, title = '导入失败') {
  const rows = (items || []).filter(i => i && i.error).map(i => ({ name: i.name || i.rel || '未命名文件', error: String(i.error || '未知错误') }))
  state.importReport = { open: rows.length > 0, title, items: rows }
}
export function closeImportReport() { state.importReport.open = false }

// ---------- 另存为纯文本（saveTextFile） ----------
export async function exportCurrentPlainText() {
  const n = current.value
  if (!n) { toast('没有可导出的笔记', 'info'); return }
  await flushSave()
  const head = [
    n.title || '未命名笔记',
    n.subject && n.subject !== '其他' ? '学科：' + n.subject : '',
    (n.tags || []).length ? '标签：' + n.tags.join(' / ') : ''
  ].filter(Boolean).join('\n')
  const plain = plainFromDoc(n.doc) || n.plain || ''
  const content = head + '\n\n' + plain
  const safe = String(n.title || '笔记').replace(/[\\/:*?"<>|]/g, '_').trim() || '笔记'
  const name = safe + '.txt'
  try {
    const res = await call('saveTextFile', { defaultName: name, content }, 60000)
    if (res && res.ok) toast('已另存为纯文本：' + (res.path || name), 'success')
    else if (!res || !res.canceled) toast((res && res.error) || '纯文本导出失败', 'error')
  } catch (e) { toast('纯文本导出失败：' + (e.message || e), 'error') }
}
export async function loadHistory() {
  const n = current.value; if (!n) return
  await flushSave()
  try { const res = await call('getHistory', { id: n.id }); state.modals.history = { noteId: n.id, versions: res.versions || [], loading: false } }
  catch (e) { state.modals.history = { noteId: n.id, versions: [], loading: false } }
}
export async function restoreHistoryVersion(versionId) {
  try {
    const res = await call('getHistoryVersion', { id: versionId })
    if (!res || !res.doc) { toast('版本读取失败', 'error'); return }
    if (editorApi && editorApi.setDoc) editorApi.setDoc(res.doc)
    if (res.title != null) updateCurrentMeta({ title: res.title })
    state.modals.history = false
    toast('已恢复历史版本，并保存为最新版本', 'success')
  } catch (e) { toast('恢复失败', 'error') }
}
export async function backupData() {
  await flushSave()
  try { const res = await call('backupData', {}, 120000); if (res.ok) toast('完整备份已保存：' + res.path, 'success'); else if (!res.canceled) toast(res.error || '备份失败', 'error') }
  catch (e) { toast('备份失败', 'error') }
}
export async function restoreBackup() {
  try { const res = await call('restoreBackup', {}, 120000); if (res.ok) { toast('已从备份恢复，正在重新载入…', 'success'); await reloadAll() } else if (!res.canceled) toast(res.error || '恢复失败', 'error') }
  catch (e) { toast('恢复失败', 'error') }
}
export async function openDataDir() { try { await call('openDataDir') } catch (e) {} }

// ---------- canvas / formula / orbital modal ----------
export function openFormulaModal(opts = {}) {
  state.modals.formula = { latex: opts.latex || '', display: !!opts.display, onSave: opts.onSave || null, title: opts.title || (opts.display ? '插入数学公式' : '插入公式 / 化学式') }
}
export function closeFormulaModal() { state.modals.formula = null }
export function openOrbitalModal(onSave = null) { state.modals.orbital = { subshell: '3d', electrons: 8, onSave } }
export function closeOrbitalModal() { state.modals.orbital = null }
export function openCanvas(opts = {}) {
  state.modals.canvas = { pages: JSON.parse(JSON.stringify(opts.pages || [])), background: opts.background || null, mode: opts.mode || 'handwriting', title: opts.title || '手写画板', onSave: opts.onSave || null, pageSize: opts.pageSize || null, initialTool: opts.initialTool || 'pen', mini: !!opts.mini, origin: opts.origin || '', meta: opts.meta || null }
}
export function openCanvasMini(opts = {}) {
  if (!opts.onSave) return openCanvas({ ...opts, mini: true, onSave: (pages, title) => saveCanvasDraftAsNote(pages, title || opts.title || '画板小窗') })
  openCanvas({ ...opts, mini: true })
}
/** 画板小窗独立保存：自动建一篇带手写块的新笔记，避免关闭后笔迹丢失 */
export async function saveCanvasDraftAsNote(pages, title = '画板小窗') {
  if (!Array.isArray(pages) || !pages.length) { toast('画板里还没有内容', 'info'); return null }
  const stamp = localStamp()
  const note = {
    id: uid('n'), title: `${title} · ${stamp.slice(5, 16)}`, subject: '其他', folderId: null, tags: ['手写画板'], favorite: false,
    createdAt: stamp, updatedAt: stamp, deletedAt: null,
    doc: { type: 'doc', content: [{ type: 'handwritingBlock', attrs: { pages: JSON.parse(JSON.stringify(pages)), title: title || '手写画板' } }] },
    plain: '手写画板', wordCount: 0, preview: `手写画板 · ${pages.length} 页`, source: '画板小窗'
  }
  await flushSave()
  state.notes.unshift(note)
  let saved = null
  try { saved = await call('saveNote', { note: snapshotNote(note) }) } catch (e) {}
  if (!saved || !saved.note) {
    state.notes = state.notes.filter(x => x.id !== note.id)
    toast('画板保存为笔记失败，请重试', 'error')
    return null
  }
  toast(`画板已保存为新笔记《${note.title}》`, 'success', '打开笔记', () => { selectNote(note.id) })
  return note
}
/** 打开错题图片批注画板（小窗或全屏），保存后写回错题的 annotationPages，原图不覆盖 */
export function openMistakeCanvas(m, mini = false) {
  if (!m) return
  if (!m.image) { toast('这道错题没有截图，可先添加题目截图', 'info'); return }
  openCanvas({
    pages: JSON.parse(JSON.stringify(m.annotationPages || [])), mode: 'annotation', background: m.image, mini,
    title: '错题批注 · ' + (m.title || '未命名'), origin: mini ? 'mistake-mini' : 'mistake',
    onSave: async (pages) => {
      const live = state.mistakes.find(x => x.id === m.id)
      if (!live) { toast('找不到对应错题，画板已保留，可先导出', 'error'); return false }
      const prevPages = JSON.parse(JSON.stringify(live.annotationPages || []))
      const prevUpdatedAt = live.updatedAt
      live.annotationPages = JSON.parse(JSON.stringify(pages))
      live.updatedAt = localStamp()
      try {
        const res = await call('saveMistake', { mistake: JSON.parse(JSON.stringify(live)) })
        if (!res || res.ok === false) throw new Error((res && res.error) || '保存失败')
        toast(pages.length ? `批注已保存到错题（${pages.length} 页），原图保留不变` : '已清空错题批注', 'success')
      } catch (e) {
        live.annotationPages = prevPages
        live.updatedAt = prevUpdatedAt
        toast('保存批注失败：' + (e && e.message ? e.message : e), 'error')
        return false
      }
    }
  })
}
/** 全局图片灯箱：原图 / 批注预览 + 当前图片相关快捷操作 */
export function openImagePreview(payload = {}) {
  const images = (payload.images || []).filter(x => x && (x.rel || x.page))
  if (!images.length) return
  state.modals.imagePreview = {
    title: payload.title || '图片预览',
    caption: payload.caption || '',
    images,
    index: Math.max(0, Math.min(images.length - 1, Number(payload.index) || 0)),
    actions: Array.isArray(payload.actions) ? payload.actions : []
  }
}
export function closeImagePreview() { state.modals.imagePreview = null }
export function openStudyMini(collapsed = false) { updateUi({ miniStudyOpen: true, miniStudyCollapsed: !!collapsed }) }
export function closeStudyMini() { updateUi({ miniStudyOpen: false }) }
export function toggleStudyMini(collapsed = false) {
  if (state.ui.miniStudyOpen) updateUi({ miniStudyOpen: false })
  else updateUi({ miniStudyOpen: true, miniStudyCollapsed: !!collapsed })
}
export function openTimeView() { state.nav.view = 'time' }
export function closeCanvas() { state.modals.canvas = null }
export function openNewCanvas() {
  const noteId = current.value && current.value.id
  const bgImage = current.value ? prefillMistakeFromNote(current.value).image : ''
  openCanvas({
    pages: [], mode: bgImage ? 'annotation' : 'handwriting', title: bgImage ? '题目批注' : '手写画板', background: bgImage || null,
    onSave: (pages, title = '手写推导') => {
      const node = { type: 'handwritingBlock', attrs: { pages, title } }
      if (noteId && current.value?.id === noteId && !isTrashed.value && editorApi?.appendNodes && editorApi.appendNodes([node]) !== false) {
        toast('手写内容已嵌入当前笔记', 'success')
        return true
      }
      return saveCanvasDraftAsNote(pages, title)
    }
  })
}
// ---------- command palette / global search ----------
export async function searchNotes(query) {
  const q = (query || '').trim()
  if (!q) return []
  try {
    const res = await call('search', { query: q }, 20000)
    if (res && Array.isArray(res.results) && res.results.length) {
      return res.results.map(r => ({ ...r, note: state.notes.find(n => n.id === r.id) }))
    }
  } catch (e) {}
  return rankNotes(activeNotes.value, q, 20).map(({ note: n, score, snippet }) => ({
    id: n.id, title: n.title, subject: n.subject, snippet: snippet || previewOf(n.plain || n.title || '', 64), updatedAt: n.updatedAt, score, note: n
  }))
}

export { SUBJECTS }
