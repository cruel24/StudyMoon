import { createDemoState } from './demo.js'
import { localAiText } from './localAi.js'
import { docToMarkdown, plainFromDoc, countChars, previewOf, uid, guessSubject, guessTags, structuredDocFromText } from './doc.js'
import { localStamp } from './time.js'
import { searchResultList } from './search.js'

const KEY = 'studymoon_mock_v9_state'
const ASSET_KEY = 'studymoon_mock_v9_assets'
let mem = null
let assetMem = null
// V10.5-M 浏览器预览模拟：后台任务队列与引擎缓存统计（仅内存，刷新重置）
let mockTaskSeq = 0
let mockTasks = []
let mockCache = { entries: 4, hits: 9, misses: 5, savedMs: 3260, evictions: 0, usedMB: 1.84, cleared: false }
function mockTaskLabel(type, params = {}) {
  if (type === 'semanticRebuild') return '重建语义向量索引'
  if (type === 'engineProbeAll') return '批量探活 5 个识别引擎'
  if (type === 'engineProbe') return '探活识别引擎 · ' + (params.key || 'ocr')
  if (type === 'noteAnalyze') return '题目结构分析'
  return type
}

function clone(o) { return JSON.parse(JSON.stringify(o)) }
function load() {
  if (mem) return mem
  try {
    const raw = localStorage.getItem(KEY)
    if (raw) { mem = JSON.parse(raw); assetMem = JSON.parse(localStorage.getItem(ASSET_KEY) || '{}'); return mem }
  } catch (e) {}
  mem = createDemoState()
  assetMem = {}
  save()
  return mem
}
function save() {
  try { localStorage.setItem(KEY, JSON.stringify(mem)); localStorage.setItem(ASSET_KEY, JSON.stringify(assetMem || {})) } catch (e) {}
}
const ts = () => localStamp()
// 浏览器预览：非流式 AI 请求取消注册表（与宿主 AiBridge cancelled/active 语义对齐）
const mockCancelled = new Set()

// ---------- 桌宠 mock 内存态（dev / 浏览器预览回显，契约对齐 pet-ui §4.2） ----------
const PET_LINE_SCENES = ['click', 'feed', 'idle', 'focus', 'sleep', 'wake', 'sit']
const PET_BUILTIN_LINES = [
  { id: 'bl-click-1', scene: 'click', text: '点我一下，今天也要加油呀～' },
  { id: 'bl-feed-1', scene: 'feed', text: '吃饱饱才有力气继续学习！' },
  { id: 'bl-idle-1', scene: 'idle', text: '星光不问赶路人，再坚持一会儿吧。' },
  { id: 'bl-focus-1', scene: 'focus', text: '专注当下，努力都会被记住。' },
  { id: 'bl-sleep-1', scene: 'sleep', text: '晚安，好梦，明天再一起出发。' },
  { id: 'bl-wake-1', scene: 'wake', text: '早上好，新的一天开始啦。' },
  { id: 'bl-sit-1', scene: 'sit', text: '久坐起身活动一下，喝口水看看远处。' }
]
function petTodayStr() { const d = new Date(); return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0') }
let petMem = null
function petState() {
  if (!petMem) {
    petMem = {
      state: 'idle', variant: '',
      autoHidden: false, autoHideReason: '', onBattery: false,
      growth: { mood: 70, energy: 80, fullness: 70, intimacy: 0, fedToday: 0, fedTotal: 0, day: petTodayStr() },
      focus: { minutes: 25, running: false, endsAt: 0, countToStudy: false, remainSec: 0 },
      line: null, importedPacks: []
    }
  }
  if (petMem.growth.day !== petTodayStr()) { petMem.growth.day = petTodayStr(); petMem.growth.fedToday = 0 }
  return petMem
}
function petPref(s) { return (s.settings && s.settings.pet) || {} }
function petBuiltinPacks(activeId) {
  const bases = [['whale', '鲸鱼娘·大肥鱼'], ['classic', '经典悬浮球'], ['capsule', '迷你胶囊'], ['full', '圆月团子'], ['ring', '专注进度环']]
  return bases.map(([id, name]) => ({ id, name, author: '内置', version: '1.0.0', base: id, builtin: true, active: activeId === id, hasPreview: true }))
}
function petDefaultPref() {
  return { version: 4, skin: 'original', bubbleOn: false, form: 'whale', roam: true, whaleMode: 'wander', sysMonitor: true, passThrough: false, autoStart: false, weatherCity: '哈尔滨', scale: 1.0, opacity: 1.0, alwaysOnTop: true, animations: true, x: null, y: null, lines: { enabled: true, mode: 'shuffle', custom: { click: [], feed: [], idle: [], focus: [], sleep: [], wake: [], sit: [] } }, scripts: { enabled: true, theater: true }, pack: '', autoHide: true, powerSave: 'auto' }
}

function download(filename, content, mime = 'text/plain;charset=utf-8') {
  const blob = new Blob([content], { type: mime })
  const a = document.createElement('a')
  a.href = URL.createObjectURL(blob); a.download = filename; document.body.appendChild(a); a.click()
  setTimeout(() => { URL.revokeObjectURL(a.href); a.remove() }, 500)
}

const DEMO_OCR = `关于 [Ni(CN)4]2- 的描述中，错误的是（  ）
A. 中心离子为 Ni2+，电子构型为 3d8
B. CN- 为强场配体，可使 3d 电子重排
C. 中心离子采用 dsp2 杂化，空间构型为平面正方形
D. 该配离子中含有未成对电子，表现为顺磁性`

const MOCK_MODE_MATRIX = [
  { feature: '图像增强', light: '基础（原图或轻度缩放）', balanced: '按 Q 值自动（1–3 版本）', high: '多方案多版本增强' },
  { feature: 'OCR', light: '本地 PP-OCRv6 单遍为主（失败回退 Windows OCR；外部 OCR 默认不调用）', balanced: '本地 PP-OCRv6 优先（正常即直接采用）；异常/空/乱码时才回退 Windows OCR 多版本，外部 OCR 仅作按需对照/兜底', high: '本地 PP-OCRv6 优先 + 异常时 Windows OCR 多版本增强 + 对照融合；外部 OCR 仅作对照/兜底' },
  { feature: '公式识别', light: '已配置外部公式引擎且全局开关开启时自动择优（未配置 / 超时 / 空 / 乱码降级系统识别）', balanced: '检测到公式/化学式时自动调用外部公式接口并给出可采用候选', high: '自动复核 + 外部 OCR 对照 + 公式候选' },
  { feature: '摄像头检测', light: '低频（≥5 秒/帧）', balanced: '动态频率（约 2 秒/帧）', high: '较高频率（约 1 秒/帧）' },
  { feature: 'AI 纠错', light: '关闭', balanced: '低置信度时提供手动 AI 复核', high: '允许全面 AI 复核（仍需用户点击，按量计费）' },
  { feature: '结果对照', light: '本地 PP-OCRv6 单结果（失败时 Windows OCR）', balanced: '本地 PP-OCRv6 主结果 / Windows OCR 兜底可切换；开启外部 OCR 对照时附带外部候选', high: '本地 PP-OCRv6 主结果 + Windows OCR / 外部 OCR / 公式版面候选可切换' },
  { feature: '资源占用', light: '低', balanced: '中', high: '较高' }
]
function mockRecognition(s) {
  const r = (s.settings && s.settings.recognition) || {}
  const mode = ['light', 'balanced', 'high'].includes(r.mode) ? r.mode : 'balanced'
  const eng = r.engines || {}
  const labels = { light: '轻量模式', balanced: '均衡模式（推荐）', high: '高精度模式' }
  const conf = k => !!(eng[k] && String(eng[k]).trim())
  // V11.5：全局公式 / LaTeX 总开关（默认开启）；关闭时任何模式都不走外部公式链路
  const globalFormula = r.globalFormula !== false
  // V11.5：统一 LaTeX 规范化开关（默认开启）；关闭后只做识别，不规范化公式 / LaTeX 串
  const normalizeLatex = r.normalizeLatex !== false
  // 新口径：light 档不再阻断已配置的外部公式引擎（宿主 Ocr 门控：UseExternalFormula && (Mode=="light" || FormulaReview)）；
  // 未配置 / 超时 / 空 / 乱码仍由 OCR 侧降级到系统识别。
  const useExternalFormula = conf('formula') && globalFormula
  return {
    mode, modeLabel: labels[mode],
    maxOcrPasses: mode === 'light' ? 1 : 3,
    useExternalOcr: mode !== 'light' && conf('ocr'),
    useExternalFormula,
    useExternalLayout: mode !== 'light' && conf('layout'),
    formulaReview: mode !== 'light', aiCorrection: mode === 'high',
    globalFormula, normalizeLatex,
    externalOcrPriority: mode !== 'light' && r.externalOcrPriority === true,
    visionIntervalMs: mode === 'light' ? 5000 : mode === 'high' ? 1000 : 2000,
    engines: { ocr: conf('ocr'), layout: conf('layout'), formula: conf('formula'), handwriting: conf('handwriting'), embed: conf('embed') }
  }
}
function mockAnalyzeQuestion(text) {
  const raw = String(text || '').trim()
  const lines = raw.split(/\r?\n/).map(x => x.trim()).filter(Boolean)
  const opts = []
  const optRe = /(?:^|\s)([A-D])[\.、．:：]\s*/g
  const flat = lines.filter(l => !/^(我的答案|正确答案|答案|解析|知识点|追问|易错|变式)/.test(l)).join('\n')
  let m, last = null
  while ((m = optRe.exec(flat))) {
    if (last) opts.push(last)
    const start = m.index + m[0].length
    last = { label: m[1], start }
  }
  if (last) opts.push(last)
  const options = opts.map((o, i) => ({ label: o.label, text: flat.slice(o.start, i + 1 < opts.length ? opts[i + 1].start : flat.length).replace(/^[\s\n]+|[\s\n]+$/g, '') })).filter(o => o.text)
  let stem = lines.filter(l => !/^[A-D][\.、．:：]/.test(l) && !/^(我的答案|正确答案|答案|解析|知识点|追问|易错|变式)/.test(l)).join('\n')
  if (options.length && stem) { const cut = stem.indexOf(options[0].label + '.'); if (cut > 0) stem = stem.slice(0, cut).trim() }
  const find = re => { for (const l of lines) { const x = l.match(re); if (x) return (x[1] || '').trim() } return '' }
  const userAnswer = find(/^我的答案[：:]\s*(.+)$/)
  const correctAnswer = find(/^(?:正确答案|答案)[：:]\s*(.+)$/)
  const analysis = find(/^解析[：:]\s*(.+)$/)
  const followUps = lines.filter(l => /^追问[：:]/.test(l)).map(l => l.replace(/^追问[：:]\s*/, ''))
  const mistakes = lines.filter(l => /^易错[：:]/.test(l)).map(l => l.replace(/^易错[：:]\s*/, ''))
    .concat(options.filter(o => correctAnswer && o.label !== correctAnswer && /错误|正确/.test(o.text) && false).map(o => ''))
    .filter(Boolean)
  const kpText = find(/^知识点[：:]\s*(.+)$/)
  let kps = kpText ? kpText.split(/[、,，;；\s]+/).filter(Boolean) : []
  const rule = [['配位键', /配位/], ['杂化轨道', /杂化|sp3|d2sp3|sp3d2/], ['配合物', /配合物|配离子|\[.*\]/], ['原电池', /原电池|负极|正极/], ['氧化还原反应', /氧化|还原|\-\s*2e|2e-/], ['化学平衡', /平衡/], ['有机化学', /有机|烯|醇|酯|苯/]]
  for (const [name, re] of rule) if (re.test(raw) && !kps.includes(name)) kps.push(name)
  const formulas = Array.from(new Set(raw.match(/\[[A-Z][^\]]{1,24}\]\d*[+-]?|[A-Z][a-z]?\d+[A-Z][a-z]?\d*|\b(?:Zn|Cu|Fe|Ag|Cl)\b(?:\s*[+-]\s*\d*e-)?/g) || [])).slice(0, 12)
  const subject = /化学|溶液|电极|杂化|配合物|\[/.test(raw) ? '化学' : '其他'
  const chapter = /配合物|配位/.test(raw) ? '物质结构与性质 · 配合物' : /原电池|电极/.test(raw) ? '化学反应与能量 · 电化学' : '未分类'
  const structureSummary = '题干 ' + (stem ? '已分离' : '缺失') + ' · 选项 ' + options.length + ' 个' + (correctAnswer ? ' · 已提取答案' : '') + (analysis ? ' · 已提取解析' : '') + (kps.length ? ' · 知识点 ' + kps.length + ' 个' : '')
  const structuredNote = {
    title: (stem || '未命名题目').slice(0, 24), subject, chapter, original_question: stem, user_answer: userAnswer, correct_answer: correctAnswer,
    knowledge_points: kps, reasoning_steps: analysis ? [analysis] : [], common_mistakes: mistakes, formulas,
    related_notes: [], practice_questions: [], sources: []
  }
  const validation = mockValidate(structuredNote, raw)
  return {
    ok: true, raw, subject, chapter, stem, options, optionsCount: options.length, userAnswer, correctAnswer, analysis, followUps,
    knowledgePoints: kps, knowledgeScores: Object.fromEntries(kps.map(k => [k, 0.8])), knowledgeEvidence: [], commonMistakes: mistakes,
    reasoningSteps: analysis ? [analysis] : [], derivedQuestions: [], formulas, duplicateKnowledgePoints: [], sources: [], practiceQuestions: [],
    relatedNotes: [], relatedInfo: '浏览器预览模式：不检索真实向量索引', structureSummary, suggestMerge: false,
    mergeHint: '浏览器预览模式：未连接宿主 SQLite 历史笔记', structuredNote, validation
  }
}
function mockValidate(note, sourceText) {
  const required = ['title', 'subject', 'chapter', 'original_question']
  const listFields = ['knowledge_points', 'reasoning_steps', 'common_mistakes', 'formulas', 'related_notes', 'practice_questions', 'sources']
  const issues = [], warnings = []
  for (const f of required) if (!String(note[f] || '').trim()) issues.push({ level: 'error', field: f, message: '必填字段为空' })
  for (const f of listFields) if (!Array.isArray(note[f])) issues.push({ level: 'error', field: f, message: '字段类型应为数组' })
  const oq = String(note.original_question || '').replace(/\s+/g, ''), src = String(sourceText || '').replace(/\s+/g, '')
  if (src && oq && !src.includes(oq.slice(0, Math.min(18, oq.length)))) warnings.push({ level: 'warning', field: 'original_question', message: '结构化原文与输入文本不能逐字对应，请检查是否被改写' })
  for (const f of (Array.isArray(note.formulas) ? note.formulas : [])) if (/[\[(（【]/.test(f) && (f.split('[').length - 1) !== (f.split(']').length - 1)) warnings.push({ level: 'warning', field: 'formulas', message: '公式括号不配对：' + f })
  const missing = Object.keys(note).filter(k => note[k] == null)
  const completeness = Math.max(0, Math.min(1, 1 - (missing.length + issues.length * 0.5 + warnings.length * 0.25) / 13))
  return { ok: issues.length === 0, issues, warnings, validFields: Object.keys(note).filter(k => note[k] != null), missingFields: missing, completeness: Number(completeness.toFixed(3)), summary: issues.length ? issues.length + ' 个错误需修正' : (warnings.length ? '必填字段通过，' + warnings.length + ' 条提醒' : '字段与公式校验通过') }
}

function mockGrams(str) {
  const clean = String(str || '').replace(/\s+/g, '').toLowerCase(); const set = new Set()
  for (let i = 0; i < clean.length - 1; i++) set.add(clean.slice(i, i + 2))
  return set
}
function mockSimilarity(a, b) {
  const A = mockGrams(a), B = mockGrams(b)
  if (!A.size || !B.size) return 0
  let inter = 0; for (const x of A) if (B.has(x)) inter++
  return inter / Math.sqrt(A.size * B.size)
}
function mockDecision(sim) {
  if (sim >= 0.92) return ['duplicate', 'duplicate', '可能重复：建议先核对原文，再决定合并或新建']
  if (sim >= 0.80) return ['merge', 'merge', '推荐增量合并：把新结论、易错点补充进已有笔记']
  if (sim >= 0.65) return ['related', 'related', '建立关联候选：可互链但不必合并']
  return ['new', 'new', '建议新建笔记']
}

export async function mockCall(method, params = {}) {
  const s = load()
  await new Promise(r => setTimeout(r, 30))
  switch (method) {
    case 'bootstrap': {
      return clone({ ...s, ai: s.ai, paths: s.paths, study: s.study, migration: s.migration, firstRun: false, empty: s.notes.length === 0 })
    }
    case 'seedDemo': {
      const d = createDemoState(); mem = d; save(); return { ok: true }
    }
    case 'saveNote': {
      const n = clone(params.note)
      n.updatedAt = ts(); n.plain = plainFromDoc(n.doc); n.wordCount = countChars(n.plain); n.preview = previewOf(n.plain, 78)
      const idx = s.notes.findIndex(x => x.id === n.id)
      if (idx >= 0) s.notes[idx] = n; else s.notes.unshift(n)
      s.history = s.history || []
      s.history.push({ id: Date.now(), noteId: n.id, savedAt: n.updatedAt, wordCount: n.wordCount, preview: n.preview, doc: clone(n.doc), title: n.title })
      save(); return { ok: true, note: clone(n) }
    }
    case 'deleteNote': {
      const n = s.notes.find(x => x.id === params.id); if (n) n.deletedAt = ts(); save(); return { ok: true }
    }
    case 'restoreNote': {
      const n = s.notes.find(x => x.id === params.id); if (n) n.deletedAt = null; save(); return { ok: true }
    }
    case 'purgeNote': { s.notes = s.notes.filter(x => x.id !== params.id); save(); return { ok: true } }
    case 'getHistory': {
      const h = (s.history || []).filter(x => x.noteId === params.id).slice(-30).reverse().map(({ doc, ...rest }) => rest)
      return { versions: h }
    }
    case 'getHistoryVersion': {
      const vid = params.versionId != null ? params.versionId : params.id
      const h = (s.history || []).find(x => x.id === vid || String(x.id) === String(vid))
      return h ? { doc: h.doc } : { error: '版本不存在' }
    }
    case 'saveFolder': {
      const f = clone(params.folder); const i = s.folders.findIndex(x => x.id === f.id)
      if (i >= 0) s.folders[i] = f; else s.folders.push(f); save(); return { ok: true, folder: f }
    }
    case 'deleteFolder': {
      s.folders = s.folders.filter(x => x.id !== params.id && x.parentId !== params.id)
      s.notes.forEach(n => { if (n.folderId === params.id) n.folderId = null })
      save(); return { ok: true }
    }
    case 'reorderFolders': {
      const order = params.ids || []
      s.folders.forEach(f => { const i = order.indexOf(f.id); if (i >= 0) f.sort = i }); save(); return { ok: true }
    }
    case 'saveMistake': {
      const m = clone(params.mistake); m.updatedAt = ts()
      const i = s.mistakes.findIndex(x => x.id === m.id)
      if (i >= 0) s.mistakes[i] = m; else s.mistakes.unshift(m)
      save(); return { ok: true, mistake: m }
    }
    case 'deleteMistake': { s.mistakes = s.mistakes.filter(x => x.id !== params.id); save(); return { ok: true } }
    case 'saveInboxItem': {
      const it = clone(params.item); const i = s.inbox.findIndex(x => x.id === it.id)
      if (i >= 0) s.inbox[i] = it; else s.inbox.unshift(it); save(); return { ok: true, item: it }
    }
    case 'deleteInboxItem': { s.inbox = s.inbox.filter(x => x.id !== params.id); save(); return { ok: true } }
    case 'search': {
      const q = String(params.query || '').trim()
      if (!q) return { results: [] }
      return { results: searchResultList(s.notes.filter(n => !n.deletedAt), q, 20) }
    }
    case 'getStudyStats': return clone(s.study || {})
    case 'studyMakeup': {
      const secs = Math.max(1, Math.round(Number(params.seconds) || 300))
      const cat = params.category || 'studymoon'
      const st = s.study || (s.study = { todaySeconds: 0, totalSeconds: 0, days: [] })
      const today = new Date()
      const date = `${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, '0')}-${String(today.getDate()).padStart(2, '0')}`
      st.todaySeconds = (Number(st.todaySeconds) || 0) + secs
      st.totalSeconds = (Number(st.totalSeconds) || 0) + secs
      if (!Array.isArray(st.days)) st.days = []
      let row = st.days.find(d => d.date === date)
      if (!row) {
        row = { date, total: 0, groups: { study: 0, chat: 0, entertainment: 0, work: 0, browse: 0, other: 0 }, detail: { document: 0, ai: 0, pdf: 0, studymoon: 0, study_other: 0 }, hourly: new Array(24).fill(0) }
        st.days.push(row)
      }
      row.total += secs; row.groups.study = (row.groups.study || 0) + secs
      if (cat === 'wps') row.detail.document = (row.detail.document || 0) + secs
      else if (cat === 'pdf') row.detail.pdf = (row.detail.pdf || 0) + secs
      else if (cat === 'chatgpt') row.detail.ai = (row.detail.ai || 0) + secs
      else if (cat === 'web_study') row.detail.web = (row.detail.web || 0) + secs
      else if (cat === 'other') row.detail.study_other = (row.detail.study_other || 0) + secs
      else row.detail.studymoon = (row.detail.studymoon || 0) + secs
      row.hourly[today.getHours()] = (row.hourly[today.getHours()] || 0) + secs
      if (!st.todayGroups) st.todayGroups = { ...row.groups }; else st.todayGroups.study = row.groups.study
      if (!st.todayDetail) st.todayDetail = { ...row.detail }; else st.todayDetail = { ...row.detail }
      st.hourly = [...row.hourly]
      save()
      const labels = { studymoon: '星月整理', wps: 'WPS 文档做题', pdf: 'PDF 阅读', chatgpt: 'AI 学习问答', web_study: '学习网页', other: '其他学习' }
      return { ok: true, seconds: secs, category: cat, categoryLabel: labels[cat] || '学习', study: clone(st) }
    }
    case 'saveSettings': {
      s.settings = { ...s.settings, ...(params.settings || {}) }
      if (params.settings && params.settings.theme) { s.settings.theme = params.settings.theme }
      save(); return { ok: true, settings: s.settings }
    }
    case 'saveAiSettings': {
      const p = params.config || {}
      s.ai.mode = p.mode || s.ai.mode
      const modeObj = (s.ai.modes || []).find(x => x.id === s.ai.mode)
      s.ai.modeTitle = modeObj ? modeObj.name : s.ai.mode
      if (p.providerId) { s.ai.providers = s.ai.providers || {}; s.ai.providers[p.providerId] = { ...(s.ai.providers[p.providerId] || {}), ...p } }
      if (p.taskModels && typeof p.taskModels === 'object') s.ai.taskModels = { ...(s.ai.taskModels || {}), ...p.taskModels }
      save(); return { ok: true, ai: clone(s.ai) }
    }
    case 'aiTest': return { ok: true, info: '浏览器预览模式：无需联网，本地模拟已启用。' }
    case 'autoConfigureEngines': {
      const base = 'http://127.0.0.1:8766'
      const engines = { ocr: base + '/ocr', layout: base + '/layout', formula: base + '/formula', handwriting: base + '/handwriting', embed: base + '/embed' }
      s.settings = { ...(s.settings || {}), recognition: { ...((s.settings && s.settings.recognition) || {}), mode: 'balanced', engines } }
      save()
      return { ok: true, changed: 5, gateway: { ok: true, running: true, baseUrl: base, engine: 'StudyMoon 内置本地识别网关', version: 'V10.9-M', note: '浏览器预览模式 · 本地模拟网关' }, engines, settings: clone(s.settings) }
    }
    case 'localGatewayInfo': return { ok: true, gateway: { ok: true, running: true, baseUrl: 'http://127.0.0.1:8766', engine: 'StudyMoon 内置本地识别网关', version: 'V10.9-M', note: '浏览器预览模式 · 本地模拟网关' } }
    case 'aiFetchModels': return { ok: true, models: ['gpt-4o-mini', 'deepseek-chat', 'qwen2.5:7b'] }
    case 'aiTask': {
      if (s.ai.mode === 'manual') {
        return { ok: true, manual: true, prompt: `请作为学习助手完成「${params.task}」任务：\n\n${params.note?.plain || ''}`, provider: '豆包工作桥接', model: '' }
      }
      const text = localAiText(params.task, params.note, params.selection || '', params.question || '')
      return { ok: true, local: true, text, provider: '离线（本地整理）', model: '' }
    }
    case 'aiAbort': {
      if (params.requestId) mockCancelled.add(params.requestId)
      return { ok: true }
    }
    case 'aiTaskAsync': {
      if (params.requestId && mockCancelled.has(params.requestId)) {
        mockCancelled.delete(params.requestId)
        return { ok: false, aborted: true, error: '已停止本次回答', requestId: params.requestId }
      }
      if (s.ai.mode === 'manual') {
        return { ok: true, manual: true, prompt: params.prompt || '', provider: '豆包工作桥接', model: '', requestId: params.requestId || '' }
      }
      const text = localAiText(params.task, null, '', params.prompt || '')
      return { ok: true, local: true, text, provider: '离线（本地整理）', model: '', requestId: params.requestId || '' }
    }
    case 'ocrAsset': {
      if (params.forceExternal) {
        let forceFail = false
        try { forceFail = localStorage.getItem('studymoon_mock_extfail') === '1' } catch (e) {}
        if (forceFail) return { ok: false, text: DEMO_OCR, externalOcrError: '模拟：外部 OCR 服务未启动（http://127.0.0.1:8767/ocr 无法连接）', info: '外部增强识别未返回新结果' }
        const alt = DEMO_OCR.replace('d2sp3', 'd2sp3').replace('sp3d2', 'sp3d2')
        return {
          ok: true, text: alt, tables: [], info: '模拟外部增强 OCR · 已识别 4 行', confidence: 0.93, confidencePercent: 93,
          decision: 'show', decisionLabel: '建议采用', needsReview: false, quality: 0.9, passes: 1, bestVariant: 'external',
          selectedSource: 'external', externalOcrUsed: true, externalEngine: 'rapidocr-onnxruntime', externalForced: true, externalEnhanced: true,
          externalFormulaUsed: true, externalFormulaEngine: 'pix2tex', externalFormulaError: '',
          externalFormulas: [{ original: 'Zn - 2e- -> Zn^2+', latex: '\\ce{Zn - 2e- -> Zn^{2+}}', confidence: 0.91, source: 'external-formula' }],
          alternatives: [
            { source: 'external', label: '外部 OCR · rapidocr-onnxruntime', text: alt, confidence: 0.93, selected: true },
            { source: 'windows', label: '系统 OCR · 原图', text: DEMO_OCR, confidence: 0.84, selected: false }
          ]
        }
      }
      return { ok: true, text: DEMO_OCR, tables: [], info: '模拟 OCR · 4 行已识别' }
    }
    case 'importFiles': {
      const items = [
        { name: '配位化学题目截图.png', ext: '.png', kind: 'image', rel: 'assets/demo-question.png', width: 900, height: 380 },
        { name: '课堂摘录.txt', ext: '.txt', kind: 'text', text: '在八面体场中，d 轨道分裂为 t2g 和 eg 两组，分裂能记为 Δo。' }
      ]
      try { if (localStorage.getItem('studymoon_mock_importfail') === '1') items.push({ name: '损坏截图.png', ext: '.png', kind: 'image', error: '模拟：图片解码失败（文件已损坏或格式不支持）' }) } catch (e) {}
      return { canceled: false, items }
    }
    case 'pasteImage': return { ok: false, empty: true }
    case 'pickImage': return { canceled: false, rel: 'assets/demo-question.png' }
    case 'saveDataUrl': {
      const rel = 'assets/mock-' + uid('img') + (params.ext || '.png')
      assetMem[rel] = params.dataUrl; save(); return { ok: true, rel }
    }
    case 'exportNote': {
      const n = s.notes.find(x => x.id === params.id); if (!n) return { ok: false, error: '笔记不存在' }
      const md = `# ${n.title}\n\n- 学科：${n.subject}\n- 标签：${(n.tags || []).join(' / ')}\n- 更新时间：${n.updatedAt}\n\n` + docToMarkdown(n.doc)
      download((n.title || '笔记') + '.md', md); return { ok: true, path: (n.title || '笔记') + '.md' }
    }
    case 'exportAll': {
      let out = '# 星月学习工作台 · 笔记导出\n\n'
      for (const n of s.notes.filter(x => !x.deletedAt)) out += `\n\n---\n\n# ${n.title}\n\n- 学科：${n.subject}\n\n` + docToMarkdown(n.doc)
      download('星月笔记导出.md', out); return { ok: true, info: '已导出 ' + s.notes.length + ' 篇笔记' }
    }
    case 'exportPdf': { window.print(); return { ok: true, path: '浏览器打印' } }
    case 'saveTextFile': { download(params.defaultName || '导出.md', params.content || ''); return { ok: true, path: params.defaultName } }
    case 'saveBase64': {
      try {
        const bin = atob(params.dataBase64 || ''); const u8 = new Uint8Array(bin.length)
        for (let i = 0; i < bin.length; i++) u8[i] = bin.charCodeAt(i)
        const blob = new Blob([u8], { type: params.mime || 'application/octet-stream' })
        const a = document.createElement('a'); a.href = URL.createObjectURL(blob); a.download = params.defaultName || '导出文件'; document.body.appendChild(a); a.click()
        setTimeout(() => { URL.revokeObjectURL(a.href); a.remove() }, 800)
        return { ok: true, path: params.defaultName }
      } catch (e) { return { ok: false, error: String(e) } }
    }
    case 'setShortcuts': {
      s.settings.shortcuts = { ...(s.settings.shortcuts || {}), ...(params.shortcuts || {}) }; save()
      return { ok: true, captureOk: true, selectionOk: true, message: '快捷键已更新（预览模式）' }
    }
    case 'backupData': return { ok: true, path: 'C:\\Users\\admin\\AppData\\Local\\StudyTrackerV2\\backups\\studymoon_backup.zip', info: '已完整备份' }
    case 'restoreBackup': return { ok: false, canceled: true }
    case 'openDataDir': return { ok: true }
    case 'createFromCapture': {
      const now2 = Date.now(); const text = params.text || ''
      const info = structuredDocFromText(text, params.shots || [], params.title || '')
      const note = { id: uid('n'), title: params.title || info.title, subject: params.subject || info.subject, folderId: params.folderId || null, tags: info.tags, favorite: false, createdAt: ts(), updatedAt: ts(), deletedAt: null, doc: info.doc, plain: info.plain, wordCount: countChars(info.plain), preview: previewOf(info.plain, 78), source: '截图收集' }
      s.notes.unshift(note); save(); return { ok: true, note }
    }
    case 'getCaptureState': {
      if (!s.captureDraft) s.captureDraft = { shots: [], title: '', text: '' }
      return { shots: clone(s.captureDraft.shots || []), settings: s.settings }
    }
    case 'captureResnip': {
      if (!s.captureDraft) s.captureDraft = { shots: [], title: '', text: '' }
      s.captureDraft.shots = s.captureDraft.shots || []
      const n = s.captureDraft.shots.length + 1
      let rich = false
      try { rich = localStorage.getItem('studymoon_mock_review') === '1' } catch (e) {}
      const baseShot = { kind: 'question', rel: 'assets/demo-question.png', text: n === 1 ? DEMO_OCR : `（补充截图 ${n}）请结合上方原题与手写过程继续分析配离子的杂化方式与磁性。`, name: 'WPS 截图 · ' + n, createdAt: ts() }
      if (rich && n === 1) {
        const altText = DEMO_OCR
        const rawText = DEMO_OCR.replace('平面正方形', '四面体形').replace('反磁性', '顺磁性')
        Object.assign(baseShot, {
          text: rawText, confidence: 0.71, decision: 'mark', decisionLabel: '需人工核对', needsReview: true, quality: 0.58, passes: 2, bestVariant: 'light',
          selectedSource: 'windows', externalOcrUsed: true, externalEngine: 'rapidocr-onnxruntime', externalFormulaUsed: true, externalFormulaEngine: 'pix2tex',
          externalFormulas: [{ original: '[Ni(CN)4]2-', latex: '\\ce{[Ni(CN)4]^{2-}}', confidence: 0.92, source: 'external-formula' }],
          alternatives: [
            { source: 'windows', label: '系统 OCR · 轻度增强', text: rawText, confidence: 0.72, selected: true },
            { source: 'external', label: '外部 OCR · rapidocr-onnxruntime', text: altText, confidence: 0.94, selected: false }
          ]
        })
      }
      s.captureDraft.shots.push(baseShot)
      save(); return { ok: true, shots: clone(s.captureDraft.shots) }
    }
    case 'captureUpdateShot': {
      const sh = params.shot || {}
      const rel = params.rel || sh.rel
      if (s.captureDraft && Array.isArray(s.captureDraft.shots)) {
        const idx = s.captureDraft.shots.findIndex(x => x.rel === rel)
        if (idx >= 0) s.captureDraft.shots.splice(idx, 1, clone(sh))
        save()
      }
      return { ok: true, shots: clone((s.captureDraft && s.captureDraft.shots) || []) }
    }
    case 'captureRemoveShot': {
      if (s.captureDraft && s.captureDraft.shots) {
        const idx = params.index != null ? params.index : s.captureDraft.shots.findIndex(x => x.rel === params.rel)
        if (idx >= 0) s.captureDraft.shots.splice(idx, 1)
        save()
      }
      return { ok: true, shots: clone((s.captureDraft && s.captureDraft.shots) || []) }
    }
    case 'captureCommit': {
      const text = params.text || ''; const shots = params.shots || []
      const info = structuredDocFromText(text, shots, params.title || '')
      const note = { id: uid('n'), title: params.title || info.title, subject: params.subject || info.subject, folderId: params.folderId || null, tags: info.tags, favorite: false, createdAt: ts(), updatedAt: ts(), deletedAt: null, doc: info.doc, plain: info.plain, wordCount: countChars(info.plain), preview: previewOf(info.plain, 78), source: '截图收集' }
      s.notes.unshift(note); s.captureDraft = { shots: [], title: '', text: '' }; s.inbox = s.inbox || []
      if (params.action === 'mistake') {
        s.inbox.unshift({ id: uid('ib'), title: params.title || info.title, subject: params.subject || info.subject, text, shots: clone(shots), createdAt: ts(), fromCapture: true })
      }
      save(); return { ok: true, noteId: note.id, action: params.action || 'note', title: note.title, subject: note.subject }
    }
    case 'captureCancel': { if (s.captureDraft) { s.captureDraft = { shots: [], title: '', text: '' }; save() } return { ok: true } }
    case 'captureClose': { if (s.captureDraft) { s.captureDraft = { shots: [], title: '', text: '' }; save() } return { ok: true } }
    case 'recognitionPolicy': {
      const r = mockRecognition(s)
      return { ok: true, ...r, modeMatrix: MOCK_MODE_MATRIX, engines: (s.settings.recognition && s.settings.recognition.engines) || {} }
    }
    case 'engineProbe': {
      const url = String(params.url || '').trim()
      if (!url) return { ok: false, error: '未填写引擎地址' }
      return { ok: false, error: '浏览器预览模式不连接外部引擎；请在桌面宿主中使用' }
    }
    case 'engineCacheStats': {
      const total = mockCache.hits + mockCache.misses
      return { ok: true, ...mockCache, hitRate: total ? Number((mockCache.hits / total).toFixed(3)) : 0, ttlMin: 15, maxEntries: 96, maxMB: 64, usedBytes: Math.round(mockCache.usedMB * 1024 * 1024), info: mockCache.cleared ? '暂无缓存结果；重复识别同一图片 / 题目 / 笔迹时会自动复用' : '已缓存 ' + mockCache.entries + ' 个引擎结果，命中 ' + mockCache.hits + ' 次，节省约 ' + (mockCache.savedMs / 1000).toFixed(1) + ' 秒' }
    }
    case 'engineCacheClear': {
      mockCache = { entries: 0, hits: 0, misses: 0, savedMs: 0, evictions: 0, usedMB: 0, cleared: true }
      return { ok: true, cleared: true, info: '已清空外部引擎结果缓存' }
    }
    case 'taskSubmit': {
      const type = String(params.type || '')
      const tp = params.params || {}
      if (!['semanticRebuild', 'engineProbeAll', 'engineProbe', 'noteAnalyze'].includes(type)) return { ok: false, error: '不支持的后台任务类型：' + type }
      const now = Date.now()
      const task = { id: 'mock_bg_' + (++mockTaskSeq), type, label: mockTaskLabel(type, tp), status: 'queued', statusLabel: '排队中', progress: 0, summary: '排队中', error: '', createdAt: now, startedAt: 0, finishedAt: 0, cancelRequested: false, durationMs: 0, result: {} }
      mockTasks.unshift(task)
      if (mockTasks.length > 30) mockTasks = mockTasks.slice(0, 30)
      const id = task.id
      setTimeout(() => {
        const t = mockTasks.find(x => x.id === id); if (!t || t.status === 'cancelled') return
        t.status = 'running'; t.statusLabel = '进行中'; t.progress = 35; t.startedAt = Date.now(); t.summary = '正在执行…'
      }, 80)
      setTimeout(() => {
        const t = mockTasks.find(x => x.id === id); if (!t || t.status === 'cancelled') return
        const active = s.notes.filter(n => !n.deletedAt).length
        let result = { ok: true, summary: '完成' }
        if (type === 'semanticRebuild') result = { ok: true, indexed: active, failed: 0, removed: 0, model: 'studymoon-hash-zh-v1', dim: 192, durationMs: 420, cancelled: false, buckets: [{ model: 'studymoon-hash-zh-v1', count: active, dim: 192 }], summary: '已为 ' + active + ' 篇笔记重建语义向量（studymoon-hash-zh-v1 · 192 维）' }
        else if (type === 'engineProbeAll') result = { ok: true, okCount: 5, failCount: 0, probes: [], summary: '5 个引擎探活完成：5 成功 / 0 失败（浏览器预览模拟）' }
        else if (type === 'engineProbe') result = { ok: true, summary: '探活成功（浏览器预览模拟）' }
        else if (type === 'noteAnalyze') result = { ...mockAnalyzeQuestion(tp.text || ''), summary: '题目结构分析完成（浏览器预览模拟）' }
        t.status = 'done'; t.statusLabel = '已完成'; t.progress = 100; t.finishedAt = Date.now(); t.durationMs = Math.max(120, t.finishedAt - (t.startedAt || t.createdAt)); t.summary = result.summary; t.result = result
      }, 680)
      return { ok: true, task: clone(task) }
    }
    case 'taskList': {
      const limit = Number(params.limit) || 20
      const tasks = mockTasks.slice(0, limit).map(t => clone(t))
      return { ok: true, tasks, running: tasks.filter(t => t.status === 'queued' || t.status === 'running').length }
    }
    case 'taskStatus': {
      const t = mockTasks.find(x => x.id === params.id)
      return t ? { ok: true, task: clone(t) } : { ok: false, error: '后台任务不存在或已过期' }
    }
    case 'taskCancel': {
      const t = mockTasks.find(x => x.id === params.id)
      if (!t) return { ok: false, error: '后台任务不存在或已过期' }
      if (t.status === 'done' || t.status === 'failed' || t.status === 'cancelled') return { ok: true, task: clone(t), info: '任务已结束，无需取消' }
      t.cancelRequested = true
      if (t.status === 'queued') { t.status = 'cancelled'; t.statusLabel = '已取消'; t.finishedAt = Date.now(); t.summary = '任务在开始前已取消'; t.progress = 0 }
      else { t.statusLabel = '正在取消…'; t.summary = '正在取消…'; t.status = 'cancelled'; t.finishedAt = Date.now(); t.progress = 0; t.summary = '任务已取消，已完成的部分结果保留' }
      return { ok: true, task: clone(t), info: '已取消' }
    }
    case 'handwritingRecognize': {
      const strokes = Array.isArray(params.strokes) ? params.strokes : []
      let points = 0; for (const st of strokes) points += (st.points || []).length
      const hasStroke = strokes.length > 0
      return {
        ok: true, text: hasStroke ? '2H2 + O2 -> 2H2O' : '', rawText: hasStroke ? '2H2 + O2 -> 2H2O' : '', preCalibrationText: hasStroke ? '2H2 + O2 -> 2H2O' : '',
        latex: hasStroke ? '2H_2 + O_2 -> 2H_2O' : '',
        latexCandidates: hasStroke ? [{ latex: '2H_2 + O_2 -> 2H_2O', score: 0.82, kind: 'equation', source: 'local', needsConfirm: true }] : [],
        category: hasStroke ? 'formula' : 'unknown', categoryLabel: hasStroke ? '化学公式' : '未识别到笔迹', confidence: hasStroke ? 0.84 : 0.2,
        decision: hasStroke ? 'review' : 'reject', decisionLabel: hasStroke ? '需人工确认' : '无法识别', needsReview: true,
        engine: 'browser-mock', engineLabel: '浏览器预览模拟', externalUsed: false, fallbackUsed: false, mode: 'balanced', modeLabel: '均衡模式',
        appliedConfusions: [], calibrationHints: [], strokeCount: strokes.length, pointCount: points, durationMs: 0, pressureAvailable: false,
        strokeBounds: params.bounds || null, selectedOnly: !!params.selectedOnly,
        info: '浏览器预览模拟识别；桌面宿主支持笔迹几何分类 + Windows OCR 回退 / 可选外部手写接口'
      }
    }
    case 'handwritingFeedback': return { ok: true, pairs: [], recorded: true, info: '浏览器预览：已记录识别反馈（本地模拟）' }
    case 'noteSemanticStatus': {
      const active = s.notes.filter(n => !n.deletedAt).length
      const rec = mockRecognition(s)
      const model = rec.engines.embed ? 'external-embed (浏览器预览未连接)' : 'studymoon-hash-zh-v1'
      const buckets = [{ model, count: active, dim: 192 }]
      return { ok: true, localModel: 'studymoon-hash-zh-v1', localDim: 192, model, dim: 192, indexed: active, activeNotes: active, stale: 0, staleCount: 0, missing: 0, orphaned: 0, bucketCount: 1, buckets, externalEmbedConfigured: rec.engines.embed, mode: rec.mode, modeLabel: rec.modeLabel, thresholds: { duplicate: 0.92, merge: 0.8, related: 0.65 }, info: '浏览器预览 · 已索引 ' + active + ' / ' + active + ' 篇（' + model + ' · 1 个模型桶）' }
    }
    case 'noteSemanticRebuild': {
      const active = s.notes.filter(n => !n.deletedAt).length
      return { ok: true, indexed: active, failed: 0, removed: 0, model: 'studymoon-hash-zh-v1', dim: 192, durationMs: 0, cancelled: false, buckets: [{ model: 'studymoon-hash-zh-v1', count: active, dim: 192 }], info: '浏览器预览：已为 ' + active + ' 篇笔记重建向量（模拟）' }
    }
    case 'noteRelated': {
      const text = String(params.text || '').trim()
      const active = s.notes.filter(n => !n.deletedAt && n.id !== params.noteId)
      const source = text || (() => { const n = active.find(x => x.id === params.noteId); return n ? ((n.title || '') + '\n' + (n.plain || '')) : '' })()
      const matches = active.map(n => { const sim = mockSimilarity(source, (n.title || '') + '\n' + (n.plain || '')); const [action, actionLabel, rec] = mockDecision(sim); return { noteId: n.id, title: n.title, subject: n.subject || '其他', updatedAt: n.updatedAt, similarity: Number(sim.toFixed(3)), action, actionLabel, recommendation: rec, snippet: (n.preview || '').slice(0, 90) } }).sort((a, b) => b.similarity - a.similarity).slice(0, Number(params.limit) || 5)
      const top = matches[0]
      return { ok: true, textLength: source.length, model: 'studymoon-hash-zh-v1', dim: 192, local: true, thresholds: { duplicate: 0.92, merge: 0.8, related: 0.65 }, topAction: top ? top.action : 'new', topActionLabel: top ? top.actionLabel : '建议新建笔记', topRecommendation: top ? top.recommendation : '暂无相近笔记，建议新建笔记', matches, info: '浏览器预览：比对 ' + active.length + ' 篇已有笔记（模拟相似度）' }
    }
    case 'noteAnalyze': return mockAnalyzeQuestion(params.text || '')
    case 'noteValidate': {
      const note = params.note || mockAnalyzeQuestion(params.text || '').structuredNote
      return { ...mockValidate(note, params.sourceText != null ? params.sourceText : (params.text || '')), note }
    }
    case 'noteBackfill': {
      const n = s.notes.find(x => x.id === params.noteId)
      const a = mockAnalyzeQuestion(n ? (n.plain || n.title || '') : '')
      const note = a.structuredNote ? { ...a.structuredNote } : null
      if (note) {
        if (n && String(n.title || '').trim()) note.title = n.title
        if (n && n.subject && n.subject !== '其他') note.subject = n.subject
      }
      return { ok: true, note, analysis: a, validation: a.validation }
    }
    case 'noteTopicClusters': {
      const active = s.notes.filter(n => !n.deletedAt)
      return { ok: true, threshold: Number(params.threshold) || 0.65, clusters: [], totalNotes: active.length, clusteredNotes: 0, info: '浏览器预览：共 ' + active.length + ' 篇笔记，暂无可合并主题（模拟）' }
    }
    case 'modelCenter': {
      const rec = mockRecognition(s)
      const active = s.notes.filter(n => !n.deletedAt).length
      const modules = [
        { id: 'M1', name: '图像识别 / OCR 模型', status: '本地 PP-OCRv6 medium 主引擎（全入口）+ Windows OCR 兜底 + 多版本增强 + 版面结构分离；外部 OCR 仅作对照/兜底', mode: '本地 PP-OCRv6 优先', note: '完整版内置 PaddleOCRSharp 6.2.0 与 PP-OCRv6 模型；外部 8767 仅作对照/兜底' },
        { id: 'M2', name: '化学表达式解析器', status: '本地化学式解析、候选评分与歧义人工确认；支持外部公式复核接口', mode: '本地规则 + 外部复核', note: '不自动改写原题原文' },
        { id: 'M3', name: '手写识别模型', status: '画板笔迹几何分类 + Windows OCR 回退 + 外部 TrOCR 接口 + 字符级个人纠错', mode: '本地 + 外部适配', note: 'TrOCR 可通过外部服务模板按需安装；累计 2 次混淆自动应用' },
        { id: 'M4', name: '学习行为模型', status: '规则分类 + 3 尺度特征 + HMM 平滑 + 个人校准（含暂停询问、离开确认）', mode: '本地规则', note: '摄像头采集 / MediaPipe / YOLO 未内置（默认关闭）' },
        { id: 'M5', name: '语义向量与知识聚合', status: '本地 192 维哈希语义向量、重复 / 合并检测、题目结构分析、结构化校验', mode: '本地向量 + 外部嵌入接口', note: '本地哈希向量离线可用；BGE 可通过外部服务模板安装后接入' },
        { id: 'M6', name: '多模型置信度融合', status: '候选置信度融合、冲突保守裁决与反馈校准', mode: '本地融合', note: '保留原图与原文，由用户确认候选' }
      ]
      const rawEng = (s.settings.recognition && s.settings.recognition.engines) || {}
      const endpointMap = {}
      for (const k of ['ocr', 'layout', 'formula', 'handwriting', 'embed']) {
        const u = String(rawEng[k] || '').trim()
        endpointMap[k] = { url: u, configuredUrl: u, configured: !!u, label: k }
      }
      return {
        ok: true, modules, thresholds: { fusionMark: 0.8, fusionShow: 0.6, duplicate: 0.92, merge: 0.8, related: 0.65 },
        fusionSummary: { feedbackEvents: 0, marks: 0, shows: 0, confusions: 0, updatedAt: '' }, behavior: null, ocr: {},
        recognition: rec, modeMatrix: MOCK_MODE_MATRIX, engines: endpointMap,
        semantic: { ok: true, model: 'studymoon-hash-zh-v1', dim: 192, indexed: active, activeNotes: active, stale: 0, bucketCount: 1, buckets: [{ model: 'studymoon-hash-zh-v1', count: active, dim: 192 }], thresholds: { duplicate: 0.92, merge: 0.8, related: 0.65 }, info: '浏览器预览 · 已索引 ' + active + ' / ' + active + ' 篇（studymoon-hash-zh-v1 · 1 个模型桶）' }
      }
    }
    // ---------- 桌宠 RPC（mock 内存态，结构对齐宿主契约；不破坏已有分支） ----------
    case 'petApplyPatch': {
      const patch = params.patch && typeof params.patch === 'object' ? params.patch : {}
      s.settings = s.settings || {}
      const SKIN_IDS = ['original', 'deepsea', 'sakura', 'mint', 'twilight', 'caramel', 'silver', 'ink', 'ember', 'jyn-anyejinjin', 'jyn-lanhainishang', 'jyn-bingjing', 'foxtail']
      const SKIN_MIGRATIONS = { amber: 'caramel' }
      const WHALE_MODES = ['wander', 'follow', 'still']
      const merged = { ...(s.settings.pet || {}), ...patch }
      merged.form = 'whale'
      let nextSkin = String(merged.skin == null ? '' : merged.skin).trim().toLowerCase()
      nextSkin = SKIN_MIGRATIONS[nextSkin] || nextSkin
      merged.skin = SKIN_IDS.includes(nextSkin) ? nextSkin : 'original'
      let whaleMode = String(merged.whaleMode == null ? '' : merged.whaleMode).trim().toLowerCase()
      if (!WHALE_MODES.includes(whaleMode)) whaleMode = (merged.roam === false) ? 'still' : 'wander'
      merged.whaleMode = whaleMode
      merged.roam = whaleMode !== 'still'
      merged.sysMonitor = typeof merged.sysMonitor === 'boolean' ? merged.sysMonitor : merged.sysMonitor !== false
      let city = typeof merged.weatherCity === 'string' ? merged.weatherCity.trim() : ''
      merged.weatherCity = city ? city.slice(0, 24) : '哈尔滨'
      s.settings.pet = merged
      save()
      return { ok: true, pet: clone(s.settings.pet) }
    }
    case 'petResetDefaults': {
      s.settings = s.settings || {}
      s.settings.pet = petDefaultPref()
      save()
      return { ok: true, pet: clone(s.settings.pet) }
    }
    case 'petGetState': {
      const p = petState(); const pref = petPref(s)
      return { ok: true, state: p.state, variant: p.variant, form: pref.form || 'whale', whaleMode: pref.whaleMode || 'wander', roam: pref.whaleMode ? pref.whaleMode !== 'still' : pref.roam !== false, sysMonitor: pref.sysMonitor !== false, weatherCity: pref.weatherCity || '哈尔滨', scale: Number(pref.scale != null ? pref.scale : 1.0), opacity: Number(pref.opacity != null ? pref.opacity : 1.0), alwaysOnTop: pref.alwaysOnTop !== false, animations: pref.animations !== false, autoHidden: p.autoHidden, autoHideReason: p.autoHideReason, powerSave: pref.powerSave || 'auto', onBattery: p.onBattery, autoHideEnabled: pref.autoHide !== false, growth: clone(p.growth), focus: clone(p.focus), line: p.line ? clone(p.line) : null }
    }
    case 'petAction': {
      const p = petState()
      p.state = String(params.action || 'idle')
      if (params.variant != null) p.variant = String(params.variant)
      return { ok: true, state: p.state }
    }
    case 'petFeed': {
      const p = petState(); const g = p.growth
      g.fedToday += 1; g.fedTotal += 1
      g.fullness = Math.min(100, g.fullness + 12); g.intimacy = Math.min(100, g.intimacy + 4); g.mood = Math.min(100, g.mood + 6)
      p.state = 'eat'
      return { ok: true, fedToday: g.fedToday, fedTotal: g.fedTotal, variant: '', growth: clone(g) }
    }
    case 'petSleep': {
      const p = petState()
      p.state = p.state === 'sleep' ? 'idle' : 'sleep'
      return { ok: true, state: p.state }
    }
    case 'petFocus': {
      const p = petState(); const f = p.focus
      const op = String(params.op || 'set')
      if (op === 'start') { f.minutes = Math.max(5, Math.min(120, Number(params.minutes) || f.minutes || 25)); f.running = true; f.endsAt = Date.now(); f.remainSec = f.minutes * 60; if (params.countToStudy != null) f.countToStudy = !!params.countToStudy }
      else if (op === 'stop') { f.running = false; f.remainSec = 0; f.endsAt = 0 }
      else { if (params.minutes != null) f.minutes = Math.max(5, Math.min(120, Number(params.minutes) || 25)); if (params.countToStudy != null) f.countToStudy = !!params.countToStudy }
      return { ok: true, focus: clone(f) }
    }
    case 'petLedger': {
      return { ok: true, today: { tokens: 1284, cost: 0.42, requests: 37 }, days: [{ day: petTodayStr(), tokens: 1284, cost: 0.42, requests: 37 }], balance: { ok: true, balance: '余额充足', todayCost: 0.42, provider: '本机配置', model: '' } }
    }
    case 'petListPacks': {
      const p = petState(); const activeId = petPref(s).pack || ''
      const imported = (p.importedPacks || []).map(im => ({ ...im, active: activeId === im.id, builtin: false, hasPreview: !!im.dataUrl }))
      return { ok: true, packs: clone(petBuiltinPacks(activeId).concat(imported)) }
    }
    case 'petGetPackPreview': {
      const p = petState(); const im = (p.importedPacks || []).find(x => x.id === params.id)
      if (!im) return { ok: false, error: 'pack not found' }
      return { ok: true, dataUrl: im.dataUrl || '' }
    }
    case 'petImportPack': {
      const p = petState(); const name = String(params.name || '未命名皮肤包')
      const b64 = String(params.dataBase64 || '')
      if (!b64) return { ok: false, error: '皮肤包数据为空' }
      if (b64.length > 2 * 1024 * 1024) return { ok: false, error: '皮肤包超过 2MB 上限' }
      const id = 'pack-' + Date.now().toString(36)
      p.importedPacks = p.importedPacks || []
      p.importedPacks.push({ id, name, author: '本地导入', version: '1.0.0', base: 'classic', dataUrl: '' })
      return { ok: true, id, name }
    }
    case 'petRemovePack': {
      const p = petState(); const id = String(params.id || '')
      const im = (p.importedPacks || []).find(x => x.id === id)
      if (!im) return { ok: false, error: 'builtin pack' }
      p.importedPacks = p.importedPacks.filter(x => x.id !== id)
      if (petPref(s).pack === id) { s.settings.pet.pack = ''; save() }
      return { ok: true }
    }
    case 'petSetPack': {
      const id = String(params.id || '')
      s.settings = s.settings || {}
      s.settings.pet = { ...(s.settings.pet || {}), pack: id }
      save()
      return { ok: true, pet: clone(s.settings.pet) }
    }
    case 'petGetLines': {
      const pref = petPref(s)
      const lines = pref.lines || { enabled: true, mode: 'shuffle', custom: { click: [], feed: [], idle: [], focus: [], sleep: [], wake: [], sit: [] } }
      return { ok: true, lines: clone(lines), builtin: clone(PET_BUILTIN_LINES) }
    }
    case 'petSetLines': {
      const lines = params.lines && typeof params.lines === 'object' ? params.lines : {}
      const custom = {}
      for (const sc of PET_LINE_SCENES) {
        const arr = Array.isArray(lines.custom && lines.custom[sc]) ? lines.custom[sc].filter(x => typeof x === 'string').slice(0, 30).map(x => x.slice(0, 30)) : []
        custom[sc] = arr
      }
      const normalized = { enabled: lines.enabled !== false, mode: ['shuffle', 'random'].includes(String(lines.mode || '').toLowerCase()) ? String(lines.mode).toLowerCase() : 'shuffle', custom }
      s.settings = s.settings || {}
      s.settings.pet = { ...(s.settings.pet || {}), lines: normalized }
      save()
      return { ok: true, lines: clone(normalized) }
    }
    case 'petTriggerLine': {
      const scene = String(params.scene || 'idle')
      const pref = petPref(s)
      const customArr = (pref.lines && pref.lines.custom && pref.lines.custom[scene]) || []
      const text = customArr.length ? customArr[Math.floor(Math.random() * customArr.length)] : (PET_BUILTIN_LINES.find(x => x.scene === scene) || {}).text || ''
      return { ok: true, text, scene }
    }
    default: return { ok: true }
  }
}

export function mockAssetUrl(rel) {
  if (!rel) return ''
  if (rel.startsWith('assets/demo-')) return '/app/demo-assets/' + rel.slice(7)
  const s = load()
  if (assetMem && assetMem[rel]) return assetMem[rel]
  return '/app/demo-assets/' + rel.replace(/^assets\//, '')
}