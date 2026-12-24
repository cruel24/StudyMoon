// V11.0：学习阶段默认学科预设（大学四年共用一套，高中/初中各自一套，均可自定义）
export const APP_VERSION = 'V12.1.0'

export const STUDY_STAGES = ['大一', '大二', '大三', '大四', '高中', '初中']

export const STAGE_GROUPS = {
  '大一': '大学',
  '大二': '大学',
  '大三': '大学',
  '大四': '大学',
  '高中': '高中',
  '初中': '初中'
}

export const STAGE_GROUP_LABELS = {
  '大学': '大学（大一至大四共用）',
  '高中': '高中',
  '初中': '初中'
}

export const STAGE_SUBJECT_PRESETS = {
  '大学': ['高等数学', '线性代数', '概率论', '大学物理', '大学化学', '大学英语', '思政', '计算机', '专业课', '其他'],
  '高中': ['语文', '数学', '英语', '物理', '化学', '生物', '政治', '历史', '地理', '其他'],
  '初中': ['语文', '数学', '英语', '物理', '化学', '生物', '道德与法治', '历史', '地理', '其他']
}

// 兼容旧版 12 个固定学科（用户未选择学习阶段时的初始列表）
export const LEGACY_SUBJECTS = ['化学', '数学', '物理', '生物', '英语', '语文', '政治', '历史', '地理', '计算机', '专业课', '其他']

export const SUBJECT_PALETTE = ['#B4A1FF', '#6FB8FF', '#63D7A8', '#F5B765', '#F58AA8', '#7DE3E0', '#FFD36E', '#C7A6FF', '#8FD98A', '#FF9F7A', '#A8B8D8', '#E58BFF']

export const SUBJECT_COLOR_MAP = {
  '化学': '#63D7A8',
  '数学': '#6FB8FF',
  '物理': '#B4A1FF',
  '生物': '#8FD98A',
  '英语': '#F5B765',
  '语文': '#F58AA8',
  '政治': '#FFD36E',
  '历史': '#C7A6FF',
  '地理': '#7DE3E0',
  '计算机': '#A8B8D8',
  '专业课': '#FF9F7A',
  '其他': '#8B93A8',
  '高等数学': '#6FB8FF',
  '线性代数': '#7FB2FF',
  '概率论': '#8FC2FF',
  '大学物理': '#B4A1FF',
  '大学化学': '#63D7A8',
  '大学英语': '#F5B765',
  '思政': '#FFD36E',
  '道德与法治': '#FFD36E',
  '物理化学': '#56C6B4',
  '有机化学': '#70CE9E',
  '无机化学': '#7BC7C9',
  '分析化学': '#8BC7E8',
  '结构化学': '#94B9E8',
  '材料化学': '#9CC8B9',
  '马克思主义基本原理': '#F3CB70',
  '毛泽东思想和中国特色社会主义理论体系概论': '#EFC267',
  '中国近现代史纲要': '#E4B160',
  '思想道德与法治': '#E9C97C',
  '形势与政策': '#E6CE8A'
}

// 自定义/预设学科映射到 12 学科画像，供 AI 提示、章节推断、标签归类复用
export const SUBJECT_CANONICAL = {
  '高等数学': '数学',
  '线性代数': '数学',
  '概率论': '数学',
  '概率论与数理统计': '数学',
  '概率统计': '数学',
  '微积分': '数学',
  '数学分析': '数学',
  '复变函数': '数学',
  '数理方程': '数学',
  '大学物理': '物理',
  '普通物理': '物理',
  '大学化学': '化学',
  '普通化学': '化学',
  '大学英语': '英语',
  '思政': '政治',
  '思想政治': '政治',
  '马原': '政治',
  '马克思主义基本原理': '政治',
  '毛概': '政治',
  '毛泽东思想和中国特色社会主义理论体系概论': '政治',
  '习概': '政治',
  '习近平新时代中国特色社会主义思想概论': '政治',
  '中国近现代史纲要': '历史',
  '近代史': '历史',
  '近现代史': '历史',
  '道德与法治': '政治',
  '道法': '政治',
  '思想道德与法治': '政治',
  '思想道德修养与法律基础': '政治',
  '形势与政策': '政治',
  '化学工程': '化学',
  '化学工程与工艺': '化学',
  '材料化学': '化学',
  '有机化学': '化学',
  '物理化学': '化学',
  '分析化学': '化学',
  '无机化学': '化学',
  '结构化学': '化学',
  '高分子化学': '化学',
  '计算机科学': '计算机',
  '计算机科学与技术': '计算机',
  '程序设计': '计算机',
  'c语言': '计算机',
  'C语言': '计算机',
  'python': '计算机',
  'Python': '计算机',
  '数据结构': '计算机',
  '数据结构与算法': '计算机',
  '计算机网络': '计算机',
  '操作系统': '计算机',
  '数据库': '计算机',
  '数据库原理': '计算机',
  '计算机组成原理': '计算机',
  '软件工程': '计算机',
  '机械设计': '专业课',
  '机械原理': '专业课',
  '机械设计基础': '专业课',
  '材料力学': '专业课',
  '理论力学': '专业课',
  '结构力学': '专业课',
  '工程力学': '专业课',
  '土力学': '专业课',
  '电工学': '专业课',
  '电工电子': '专业课',
  '电路': '专业课',
  '电路分析': '专业课',
  '电路原理': '专业课',
  '模拟电子技术': '专业课',
  '数字电子技术': '专业课',
  '模拟电子': '专业课',
  '数字电子': '专业课',
  '信号与系统': '专业课',
  '自动控制': '专业课',
  '自动控制原理': '专业课',
  '工程热力学': '专业课',
  '流体力学': '专业课',
  '传热学': '专业课',
  '材料科学': '专业课',
  '材料科学基础': '专业课',
  '金属材料': '专业课',
  '微观经济学': '专业课',
  '宏观经济学': '专业课',
  '管理学': '专业课',
  '会计学': '专业课',
  '财务管理': '专业课',
  '市场营销': '专业课',
  '运筹学': '专业课'
}

// 用于把候选学科名/简称映射到用户列表里的实际学科名（不包含宽泛基础名，避免“数学”误配到线性代数）
export const SUBJECT_NAME_ALIASES = {
  '高等数学': ['高数', '微积分', '数学分析', ' calculus'],
  '线性代数': ['线代'],
  '概率论': ['概率统计', '概率论与数理统计', '数理统计'],
  '大学物理': ['普通物理', '大学物理'],
  '大学化学': ['普通化学', '大学化学'],
  '大学英语': ['大学英语'],
  '思政': ['思想政治', '马原', '毛概', '习概', '思想道德与法治', '中国近现代史纲要', '形势与政策'],
  '马克思主义基本原理': ['马原'],
  '毛泽东思想和中国特色社会主义理论体系概论': ['毛概', '毛泽东思想'],
  '习近平新时代中国特色社会主义思想概论': ['习概'],
  '中国近现代史纲要': ['近代史', '近现代史'],
  '思想道德与法治': ['思修', '道法'],
  '形势与政策': ['形策'],
  '物理化学': ['物化'],
  '结构化学': ['结构化学'],
  '材料力学': ['材力'],
  '理论力学': ['理力'],
  '电路分析': ['电路', '电路原理'],
  '信号与系统': ['信号'],
  '自动控制原理': ['自动控制', '自控'],
  '数据结构与算法': ['数据结构'],
  '数据库原理': ['数据库']
}

function aliasTokens(name) {
  const raw = String(name || '').trim()
  if (!raw) return []
  return [...new Set([raw, ...(SUBJECT_NAME_ALIASES[raw] || [])].map(x => String(x).trim()).filter(Boolean))]
}

function normalizeAllowed(allowed) {
  return (Array.isArray(allowed) ? allowed : []).map(x => typeof x === 'string' ? x : (x && x.name)).map(x => String(x || '').trim()).filter(Boolean)
}

export function stageGroupOf(stage) {
  return STAGE_GROUPS[stage] || '大学'
}

export function presetForStage(stage) {
  return [...(STAGE_SUBJECT_PRESETS[stageGroupOf(stage)] || STAGE_SUBJECT_PRESETS['大学'])]
}

export function paletteColorIndex(name = '', index = 0) {
  if (SUBJECT_COLOR_MAP[name]) return SUBJECT_COLOR_MAP[name]
  let hash = 0
  for (let i = 0; i < name.length; i++) hash = (hash * 31 + name.charCodeAt(i)) >>> 0
  return SUBJECT_PALETTE[(hash + index) % SUBJECT_PALETTE.length]
}

export function colorForSubject(name, index = 0) {
  return paletteColorIndex(name, index)
}

// 把任意学科名归一化到画像键（找不到时返回 '其他'）
export function canonicalSubjectName(name) {
  const raw = String(name || '').trim()
  if (!raw) return '其他'
  if (LEGACY_SUBJECTS.includes(raw)) return raw
  const key = Object.keys(SUBJECT_CANONICAL)
  const exact = key.find(k => k === raw) || key.find(k => k.toLowerCase() === raw.toLowerCase())
  if (exact) return SUBJECT_CANONICAL[exact]
  // V11.3.2：先做别名精确匹配，再做包含匹配，避免“大学物理化学”之类被错误归到首个命中项
  const aliasHit = key.find(k => (SUBJECT_NAME_ALIASES[k] || []).some(a => a.trim().toLowerCase() === raw.toLowerCase()))
  if (aliasHit) return SUBJECT_CANONICAL[aliasHit]
  const fuzzy = key.filter(k => raw.includes(k) || (raw.length >= 2 && k.includes(raw))).sort((a, b) => b.length - a.length)[0]
  if (fuzzy) return SUBJECT_CANONICAL[fuzzy]
  const direct = LEGACY_SUBJECTS.find(k => raw.includes(k))
  return direct || '其他'
}

// 在用户当前学科列表中挑选最合适的学科名：只返回列表内真实存在的学科，绝不返回列表外候选
export function pickSubjectFromList(candidate, allowed = [], fallback = '') {
  const list = normalizeAllowed(allowed)
  if (!list.length) return String(candidate || fallback || '').trim() || '其他'
  const cand = String(candidate || '').trim()
  if (cand && list.includes(cand)) return cand
  if (!cand && fallback && list.includes(fallback)) return fallback
  const seed = cand || String(fallback || '').trim()
  const base = canonicalSubjectName(seed)
  if (base && base !== '其他' && list.includes(base)) return base
  const seedTokens = new Set(aliasTokens(seed))
  if (base && base !== '其他') seedTokens.add(base)
  const seedLower = seed.toLowerCase()
  let best = '', bestScore = -1
  list.forEach((name) => {
    let score = -1
    if (name === seed) score = 120
    else if (name === base && base !== '其他') score = 90
    else {
      const tokens = aliasTokens(name)
      if (tokens.some(t => t.toLowerCase() === seedLower || seedLower.includes(t.toLowerCase()) || t.toLowerCase().includes(seedLower))) score = Math.max(score, 70)
      const baseOfName = canonicalSubjectName(name)
      if (baseOfName === base && base !== '其他') score = Math.max(score, 30)
      if (score < 0 && tokens.some(t => seedTokens.has(t))) score = 60
    }
    if (score > bestScore) { bestScore = score; best = name }
  })
  if (bestScore >= 30) return best
  if (fallback && list.includes(fallback)) return fallback
  return list.includes('其他') ? '其他' : list[0]
}

// ---------- V11.3.2：题目 / 知识点内容分类（带权重与上下文证据） ----------
const KNOWLEDGE_HEAD_RE = /^(?:定义|概念|定理|性质|引理|推论|公式|原理|定律|法则|规律|结论|小结|总结|知识点|考点|知识梳理|方法总结|内容提要|本章导读|考纲要求|学习目标|课程简介|实验目的|实验原理|实验步骤|注意事项|知识框架|思维导图|研究内容|研究背景|研究现状|研究方法|技术路线|项目简介|项目目标|预期成果|创新点|可行性分析|进度安排|经费预算|实施方案|工作基础|立论依据|参考文献|致谢|摘要|引言)(?:\s*[:：]|\s|$)/
const KNOWLEDGE_NOTE_HEAD_RE = /^(?:注意|说明|备注|补充|拓展|提示)\s*[:：]/
const KNOWLEDGE_TAIL_RE = /(?:公式|定理|性质|定义|法则|定律|表|清单|总结|小结|提纲|框架)\s*(?:$|[\n。])/
const QUESTION_START_VERB_RE = /^(?:求(?!导(?:公式|数表|法则))|计算|证明|推导|判断|选择|简述|试述|论述|说明|分析|比较|写出|画出|列出|解(?:答|方程|不等式)?|试求|已知|设|若|讨论|化简|分解|翻译|默写|名词解释)/
const ONE_WORD_QUESTION_RE = /(?:多少|等于多少|为何|为什么|如何|怎样|是否|什么|哪一?个|哪一?项|哪一?种|试问|是否正确|哪个正确)/

export function contentTypeAudit(text = '', opts = {}) {
  const raw = String(text || '').replace(/\r\n?/g, '\n').trim()
  const t = raw.replace(/[ \t]+/g, ' ')
  if (!t) return { type: 'question', confidence: 0.3, questionScore: 0, knowledgeScore: 0, reasons: [] }
  let q = 0, k = 0
  const reasons = []
  const optionLines = (raw.match(/(?:^|\n)\s*[A-HＡ-Ｈ]\s*[.．、:：)）]\s*\S/g) || []).length
  const hasOptions = (Number(opts.options) || 0) >= 2 || optionLines >= 2
  if (hasOptions) { q += 6; reasons.push('options') }
  if (opts.hasAnswer) { q += 1.5; reasons.push('answer') }
  if (/(?:下列|以下)(?:关于|说法|叙述|选项|哪|各|描述)|(?:哪一?项|哪项|哪一项|正确(?:的)?是|错误(?:的)?是|不正确(?:的)?是|不属于|符合题意|说法正确|说法错误)/.test(t)) { q += 3; reasons.push('choice-cue') }
  if (/(?:^|\n)\s*(?:第\s*\d{1,3}\s*题|\d{1,3}\s*[.．、)）]\s*\S)/.test(t)) q += 1
  if (/[?？]\s*$|[?？]\s*(?:\n|$)/.test(t)) { q += 2.2; reasons.push('question-mark') }
  if (/[（(]\s{0,8}[)）]|_{2,}|＿{2,}/.test(t)) { q += 1.6; reasons.push('blank') }
  const lines = t.split('\n').map(s => s.trim()).filter(Boolean)
  const firstLine = lines[0] || ''
  const firstAfterNum = firstLine.replace(/^(?:第\s*\d{1,3}\s*题|例\s*\d{1,3}[.．、:：]?|\d{1,3}\s*[.．、)）]|[（(]\s*\d{1,3}\s*[)）])\s*/, '')
  if (QUESTION_START_VERB_RE.test(firstAfterNum)) { q += 2.6; reasons.push('imperative') }
  if (/(?:多少|等于多少|为何|为什么|如何|怎样|是否|什么|哪一?个|哪一?项|哪一?种|试问)/.test(t)) { q += 1.1 }
  if (/(?:故选|答案[为是:：]|参考答案|【答案】|答案与解析|解析[:：])/.test(t)) { q += 1.5; reasons.push('answer-cue') }
  if (/(?:例题|例\s*\d|真题|习题|练习\s*\d|选择题|填空题|解答题|计算题|证明题|简答题)/.test(t)) q += 0.9
  if (/(?:写一篇|写一段|不少于\s*\d+\s*字|字数\s*[:：]?\s*\d+|谈谈|论述|评述|作文题)/.test(t)) { q += 1.8; reasons.push('writing-task') }

  if (KNOWLEDGE_HEAD_RE.test(firstAfterNum) || /(?:^|\n)(?:定义|概念|定理|性质|引理|推论|公式|原理|定律|法则|规律|小结|总结|知识点|考点)\s*[:：]/.test(t)) { k += 3; reasons.push('knowledge-head') }
  if (KNOWLEDGE_NOTE_HEAD_RE.test(firstAfterNum)) { k += 2; reasons.push('note-head') }
  if (KNOWLEDGE_TAIL_RE.test(firstAfterNum) && firstAfterNum.length <= 36) { k += 2; reasons.push('knowledge-title') }
  if (/(?:是指|称为|叫做|定义为|记作|表示为)/.test(t)) { k += 2; reasons.push('definition') }
  if (/(?:^|\n)\s*(?:第[一二三四五六七八九十百\d]+[章节讲单元部分]|[一二三四五六七八九十]+、|（[一二三四五六七八九十]+）)/.test(t)) { k += 1.2 }
  if (/(?:由此可得|因此|所以|由[^，。\n]{0,20}可知|推导如下|证明如下|综上所述)/.test(t)) k += 0.7
  const endsQ = /[?？]\s*$/.test(t)
  const hasStrongQuestion = hasOptions || /(?:下列|哪一?项|正确(?:的)?是|错误(?:的)?是|不正确(?:的)?是|说法正确|说法错误)/.test(t) || QUESTION_START_VERB_RE.test(firstAfterNum)
  const periods = (t.match(/。/g) || []).length
  if (t.length > 90 && !endsQ && !hasStrongQuestion) k += 1.5
  if (t.length > 45 && periods >= 1 && !endsQ && !hasStrongQuestion && !/[（(]\s{0,8}[)）]|_{2,}|＿{2,}/.test(t)) k += 0.9
  if (periods >= 3 && !endsQ && !hasStrongQuestion) k += 0.9
  if (/(?:学习目标|课程简介|实验目的|实验原理|实验步骤|注意事项|内容提要|本章导读|考纲要求|知识框架|思维导图)/.test(firstLine)) k += 2.5

  // 含多个小问/多行题号且短句疑问词密集时，题目权重抬升，抵消“说明/分析”等词被误当成知识点标题
  if (hasStrongQuestion && /[?？]|_{2,}|[（(]\s{0,8}[)）]/.test(t)) q += 1
  const diff = q - k
  let type = 'question'
  if (diff > 0.5) type = 'question'
  else if (diff < -0.5) type = 'knowledge'
  else type = (endsQ || hasStrongQuestion) ? 'question' : 'knowledge'
  const confidence = Math.round((0.5 + Math.min(0.45, Math.abs(diff) * 0.06)) * 100) / 100
  return { type, confidence, questionScore: Math.round(q * 100) / 100, knowledgeScore: Math.round(k * 100) / 100, reasons }
}

// V11.0：区分“题目”与“纯知识点/讲义”
export function normalizeContentType(raw, text = '') {
  const s = String(raw == null ? '' : raw).trim().toLowerCase()
  if (/knowledge|point|概念|知识|讲义|笔记|summary|定理|定义/.test(s)) return 'knowledge'
  if (/question|exercise|problem|题目|习题|题|错题|exam/.test(s)) return 'question'
  return detectContentType(text)
}
export function detectContentType(text = '') {
  return contentTypeAudit(text).type
}
