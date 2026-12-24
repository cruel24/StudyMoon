// V10.3-M：由用户所选 AI 生成重点 / 关联知识 / 易错提醒 / 自测 / 错题，并把结果合并进笔记文档
import {
  SUBJECTS, P, UL, card, richFromText, inlineNodes, answerBlock, guessSubject, guessChapter, titleFromText,
  plainFromDoc, cleanQuestionText, isQuestionPlaceholderText, isPlaceholderText
} from './doc.js'
import { subjectAudit, subjectPromptHint, getSubjectProfile, pickSubjectForText } from './subjects.js'
import { pickSubjectFromList, canonicalSubjectName, normalizeContentType, detectContentType } from './stages.js'
import { parseChoiceAnswerKeys, isChoiceBlock } from './choiceAnswer.js'
export { normalizeContentType, detectContentType } from './stages.js'

export const AI_STUDY_TASK = 'organize'

const SYSTEM_PROMPT = [
  '你是 StudyMoon 星月学习工作台的 AI 学习整理引擎，擅长把 OCR 识别出的题目、讲义或笔记片段整理成结构化的学习卡片。',
  '你只输出一个严格合法的 JSON 对象，不要输出 Markdown 代码块、不要输出任何前后解释文字。',
  '输出字段固定为：',
  '{"title":"12字以内标题","contentType":"question|knowledge","subject":"化学","folder":"已有文件夹名或空","tags":["标签1","标签2"],"question":"校正后的完整题目/知识点原文","answer":"原题正确答案（题目类填写；纯知识点留空）","analysis":"原题解析或推导（题目类填写；纯知识点留空）","core":["核心知识点"],"related":["关联知识"],"pitfalls":["易错提醒"],"quiz":[{"question":"自测题","answer":"答案与简要解析"}],"mistakes":[{"title":"错题标题","question":"题干","myAnswer":"","correctAnswer":"正确答案","reason":"错因分析与关键提醒","chapter":"章节或知识点"}],"cards":[{"id":"core","items":["要点1","要点2"]},{"id":"quiz","quiz":[{"question":"自测题","answer":"答案与解析"}]}]}',
  '内容规则：',
  '0. contentType 必须先判断材料类型：包含题干、选项、设问、待求解问题的记为 "question"；只有概念定义、定理性质、公式总结、课堂讲义或知识清单而没有待解题目的记为 "knowledge"。question 字段：题目类放校正后的完整题目（保留选项）；知识点类放校正后的知识点原文摘录，不要把讲义硬改成题目。',
  '1. core 给 3-6 条，覆盖定义、原理、判断依据、关键结论；每条是一句可直接阅读的完整结论。',
  '2. related 给 2-4 条，写与本题/本知识点相关的概念、公式、规律或易混淆对象；pitfalls 给 2-4 条，写清楚错在哪一步、为什么错、如何避免。',
  '3. quiz 给 2-3 道自测题，难度递进，必须给出答案与简要解析。',
  '4. mistakes：材料是题目（contentType=question）时给 1-2 条，按原题整理错题（学生答案 myAnswer 未知时留空，不要编造）；材料是纯知识点/讲义（contentType=knowledge）时 mistakes 必须为空数组 []，不要硬造错题。',
  '5. subject 只能从用户消息中提供的【可选学科】列表里选择最贴切的一个；用户没有提供列表时从这些值中选：' + SUBJECTS.join('、') + '。',
  '6. 只依据材料整理，可以修正明显 OCR 错字、补全被截断的公式，但不要改变题意、不要编造材料没有的数据。',
  '7. 若本次提供的是题目截图而非 OCR 文本，请先准确识别截图中的题干、选项、公式与已知数据，再按上述 JSON 格式输出；截图优先于缺失的 OCR 文本。',
  '8. folder 只能从用户提供的【已有文件夹】列表中选择最贴切的一个名称（优先写完整路径，如“化学 / 配位化学”）；没有合适的或列表为空时必须填空字符串 ""，绝对不要自造文件夹名。',
  '9. 当用户消息给出【当前笔记的选项卡】时，必须额外输出 cards 数组：严格按照用户给出的选项卡 id、标题、顺序与生成要求逐项生成内容，不得增删、改名、合并或跳过；要点列表用 {"id":"...","items":["..."]}，完整文本用 {"id":"...","text":"..."}，自测题用 {"id":"...","quiz":[{"question":"...","answer":"..."}]}。用户重命名了选项卡时，必须按新标题与新要求生成；凡是标记【已重定义】的选项卡（用户改名、自定义要求、改输出形式或新增），只能用 cards 按新要求返回，绝不能用旧用途内容顶替，对应旧字段（question/core/related/pitfalls/quiz）必须留空；自定义选项卡（id 以 custom_ 开头）只能通过 cards 返回。若用户消息明确说当前没有选项卡，cards 必须返回空数组 [] 且不要生成任何卡片内容。',
  '10. answer 与 analysis 用于回填刷题页：题目类（contentType=question）请给出原题的正确答案与简洁分步解析；若原材料或用户消息中已有标准答案则优先采用原材料答案。选择题的 answer 只能是 1~4 个选项字母（如 "D" 或多选 "AC"），严禁把公式、推导、选项原文或句子写进 answer，推导只能写在 analysis；mistakes[].correctAnswer 若对应本题也必须只写选项字母。作答前先核对题干关键词（如第一/第二、最大/最小、k 的取值、单位），再逐项验算，保证 answer 字母与 analysis 推导结论一致。',
  '11. 原题保护：材料中已提供【原始题目】或题干原文时，必须保持原题题意、已知条件、符号与图形不变，不得改换题意、不得编造材料中没有的数据，也不得用其他题目、相邻章节或讲义内容顶替原题。',
  '12. 截图优先：同时提供 OCR 文本与题目截图时，以原题截图为准核对题干、选项、公式、已知数据与图形；OCR 文本只是辅助，OCR 与截图冲突时以截图为准，不得被错误 OCR 带偏或据此改写题意。',
  '13. 多题隔离：材料含【题目 1】【题目 2】等标记时，必须逐题独立处理，标题、核心知识点、解析与答案不得串题；每道题分别对应各自的题干、截图与答案，不得把一道题的条件或结论写到另一道题上。',
  '14. 主题一致：输出的 title、core、analysis、cards 必须与原始题目属于同一主题；若发现已有内容与原题不符，一律以原题为准重新组织，不要套用其他章节或相邻知识点。',
  '公式与符号硬性规则（必须全部遵守）：',
  '- 所有数学公式、化学式、离子、电子排布、杂化、上下标都必须写成标准 LaTeX，并用 $...$ 包裹。',
  '- 化学式与反应优先用 mhchem：例如 $\\ce{H2O}$、$\\ce{[Co(NH3)6]^{3+}}$、$\\ce{Zn - 2e- -> Zn^2+}$；不要把化学式写成普通文本。',
  '- 上下标必须明确：例如 $d^2sp^3$、$3d^6$、$10^{-3}$、$\\ce{Fe^{3+}}$、$\\ce{SO4^{2-}}$，不得省略上标或下标，不得输出乱码。',
  '- 不要用 Unicode 上下标字符（如 ² ³ ⁺ ₂）代替 LaTeX，也不要把 LaTeX 放进代码块或反引号里。',
  '- 分数写 $\\frac{a}{b}$，根号写 $\\sqrt{x}$，箭头写 $\\rightarrow$ 或 $\\ce{->}$。',
  'JSON 格式硬性规则：',
  '- 整个回复只能是一个 JSON 对象，字符串中不能有未转义的换行或双引号。',
  '- 换行写成 \\n；LaTeX 命令的反斜杠在 JSON 字符串中必须双写：例如 $\\ce{H2O}$ 的 JSON 写法是 "$\\\\ce{H2O}$"，$\\frac{1}{2}$ 的 JSON 写法是 "$\\\\frac{1}{2}$"。',
  '- 普通文本中不要使用 **加粗**、# 标题、``` 代码块或 Markdown 表格。'
].join('\n')

// ---------- 长文本切分：按段落/行边界优先，单段超长再按标点/硬切；不丢中间任何字符 ----------
export function splitLongText(text, maxChars = 4200) {
  if (text == null) return []
  const raw = String(text).replace(/\r\n?/g, '\n')
  if (!raw.trim()) return []
  const limit = Math.max(1, Number(maxChars) || 4200)
  if (raw.length <= limit) return [raw]

  // 把一段超长文本按标点优先切成不超过 limit 的片段；切分点兜底为硬切
  const hardCut = (seg) => {
    const parts = []
    while (seg.length > limit) {
      const win = seg.slice(0, limit)
      let cut = -1
      for (const ch of ['。', '；', ';', '！', '？', '，', ',', ' ']) {
        const i = win.lastIndexOf(ch)
        if (i > cut) cut = i
      }
      cut = cut > 0 ? cut + 1 : limit
      parts.push(seg.slice(0, cut))
      seg = seg.slice(cut)
    }
    if (seg) parts.push(seg)
    return parts
  }

  const chunks = []
  let cur = ''
  const flush = () => { if (cur.trim()) chunks.push(cur); cur = '' }
  for (const line of raw.split('\n')) {
    for (const piece of hardCut(line)) {
      if (!piece) continue
      if (cur && (cur + '\n' + piece).length > limit) flush()
      cur = cur ? cur + '\n' + piece : piece
      if (cur.length >= limit) flush()
    }
  }
  flush()
  return chunks
}

// ---------- 按【题目 n】标记拆题块；不按普通“1.”“2.”拆分，避免拆开一道题的小问 ----------
export function splitQuestionBlocks(text) {
  const raw = String(text || '').replace(/\r\n?/g, '\n').trim()
  if (!raw) return []
  const markRe = /(?:^|\n)\s*【\s*题目\s*([0-9０-９]+)\s*】/g
  const matches = []
  let m
  while ((m = markRe.exec(raw)) != null) matches.push(m)
  if (!matches.length) return [{ index: 1, label: '', text: raw }]
  const blocks = []
  const toArabic = (s) => s.replace(/[０-９]/g, d => String.fromCharCode(d.charCodeAt(0) - 0xFEE0))
  matches.forEach((mm, i) => {
    const num = parseInt(toArabic(mm[1]), 10) || i + 1
    const start = mm.index + mm[0].length
    const end = i + 1 < matches.length ? matches[i + 1].index : raw.length
    const body = raw.slice(start, end).replace(/^\s*\n/, '').trim()
    blocks.push({ index: num, label: '题目 ' + num, text: body })
  })
  return blocks
}

// ---------- 收集箱条目合并：保留多图/多题对应关系，块顺序与图片顺序一一对应 ----------
export function mergeCaptureItems(items) {
  const list = Array.isArray(items) ? items : []
  const images = []
  const blocks = []
  const annotationPages = []
  list.forEach((item, i) => {
    if (!item) return
    const shots = Array.isArray(item.shots) ? item.shots : []
    const parts = []
    const pushText = (t) => {
      const s = String(t == null ? '' : t).trim()
      if (s && !parts.includes(s)) parts.push(s)
    }
    pushText(item.text)
    shots.forEach(shot => {
      if (shot && shot.rel) {
        images.push({ rel: shot.rel, caption: String(shot.text || ''), itemIndex: i + 1 })
      }
      pushText(shot.text)
    })
    if (Array.isArray(item.annotationPages)) {
      item.annotationPages.forEach(p => { if (p != null && !annotationPages.includes(p)) annotationPages.push(p) })
    }
    let block = parts.join('\n')
    if (list.length > 1) block = '【题目 ' + (i + 1) + '】\n' + block
    if (block.trim()) blocks.push(block)
  })
  return { text: blocks.join('\n\n'), images, annotationPages }
}

export function buildStudyMessages(text, opts = {}) {
  const raw = String(text || '').replace(/\r\n?/g, '\n').trim()
  const hints = []
  if (opts.title) hints.push('当前标题：' + opts.title)
  const allowedSubjects = Array.isArray(opts.subjects) ? opts.subjects.map(s => typeof s === 'string' ? s : (s && s.name)).filter(Boolean) : []
  const subjectChoices = allowedSubjects.length ? allowedSubjects : SUBJECTS
  if (allowedSubjects.length) hints.push('可选学科（subject 只能从中选择最贴切的一个，不可自造）：' + allowedSubjects.join('、'))
  const detected = subjectAudit(raw, { title: opts.title || '' })
  const explicitSubject = (opts.subject && subjectChoices.includes(opts.subject)) ? opts.subject : ''
  const subj = explicitSubject || pickSubjectForText(raw, subjectChoices, { title: opts.title || '' })
  if (explicitSubject) hints.push('学科提示：' + explicitSubject)
  else hints.push('自动识别学科：' + subj + '（规则置信度 ' + Math.round((detected.confidence || 0) * 100) + '%' + (detected.subfieldKey ? '，细分方向：' + detected.subfieldKey : '') + '）')
  if (opts.contentType === 'knowledge') hints.push('内容类型提示：用户已标记为纯知识点/讲义，contentType 应为 "knowledge"，mistakes 返回空数组。')
  else if (opts.contentType === 'question') hints.push('内容类型提示：用户已标记为题目，contentType 应为 "question"。')
  else hints.push('请先判断 contentType：有题干/选项/设问的题目填 "question"；纯概念、定理、讲义、知识清单填 "knowledge"。')
  if (isChoiceBlock({ options: opts.choiceOptions })) {
    const lines = opts.choiceOptions.map(o => `${String(o.key || '').toUpperCase()}. ${String(o.text || '').trim()}`).join('\n')
    hints.push('【本题是选择题】选项如下：\n' + lines + '\n判定要求：先在内部逐项核算，特别核对“第一/第二、最大/最小、k 的取值、角度/单位”等关键词；answer 字段只能返回选项字母（如 "D" 或多选 "AC"），绝对不要写公式、推导、选项原文或句子；推导过程只写进 analysis。mistakes[].correctAnswer 也只能写选项字母。')
  }
  hints.push(subjectPromptHint(canonicalSubjectName(subj)))
  hints.push('mistakes[].chapter 必须从该学科章节列表中选一个真实章节；若材料不足以判断，选最接近的章节，不要写“综合/其他”。')
  if (opts.action === 'mistake' && opts.contentType !== 'knowledge') hints.push('本次重点是整理错题，mistakes 至少 1 条。')
  const folders = Array.isArray(opts.folders) ? opts.folders.map(x => String(x || '').trim()).filter(Boolean) : []
  if (folders.length) hints.push('已有文件夹（folder 只能从中选择最贴切的一个，没有合适的就留空）：' + folders.slice(0, 60).join('、'))
  else hints.push('当前没有已有文件夹，folder 必须填空字符串 ""。')
  const tagGroups = Array.isArray(opts.tagGroups) ? opts.tagGroups.filter(g => g && g.name) : []
  if (tagGroups.length) hints.push('已有标签分组（tags 优先复用其中贴切的已有标签；不要改写或调整分组）：' + tagGroups.slice(0, 12).map(g => g.name + '：' + ((g.tags || []).map(t => '#' + t).join('、') || '暂无标签')).join('；'))
  // V11.0.1：按用户当前笔记里的选项卡（可重命名 / 删除 / 新增自定义功能）动态约束 AI 输出
  if (Array.isArray(opts.tabs)) {
    if (!opts.tabs.length) {
      hints.push('【当前笔记的选项卡】无（用户已删除全部选项卡）。cards 必须返回空数组 []，不要生成任何卡片内容；仍按系统要求返回 title、contentType、subject、folder、tags、mistakes 等元数据。')
    } else {
      hints.push('【当前笔记的选项卡】（必须严格按此生成 cards，顺序、id、标题与生成要求都不得改变；不要新增、删除、改名或合并）：')
      opts.tabs.forEach((t, i) => {
        const fmt = t.format === 'quiz'
          ? '自测题 → {"id":"' + t.id + '","quiz":[{"question":"...","answer":"..."}]}'
          : (t.format === 'text'
            ? '完整文本 → {"id":"' + t.id + '","text":"..."}'
            : '要点列表 → {"id":"' + t.id + '","items":["...","..."]}')
        const state = t.redefined
          ? '【已重定义】按此标题与生成要求生成；禁止用旧用途内容或旧字段回填'
          : '内置默认用途'
        hints.push(`${i + 1}. id="${t.id}"｜标题="${t.title}"｜状态：${state}｜格式：${fmt}｜生成要求：${t.prompt}`)
      })
      hints.push('cards 必须只包含上述 ' + opts.tabs.length + ' 个 id，每个 id 各返回一项且内容切题；标题被用户重命名或标记【已重定义】时，内容必须严格按新标题与新要求生成。')
      hints.push('旧字段 core/related/pitfalls/quiz/question 仅作兼容：只有未标记【已重定义】的内置选项卡才可同时回填对应旧字段；标记【已重定义】的选项卡对应旧字段必须留空（[] 或 ""），只通过 cards 返回。custom_ 开头的自定义选项卡只通过 cards 返回，数组元素请带上与上面完全一致的 id。')
    }
  }
  if (opts.chunkNote) hints.push(String(opts.chunkNote))
  if (opts.consistencyRetry) hints.push('上次生成的结果与原始题目主题不一致，请严格依据原始题目/截图重新生成：标题、核心知识点、解析必须与原始题目为同一主题，不得改换题意，也不得套用其他章节或相邻知识点。')
  hints.push('【原题保护】材料中已提供【原始题目】或题干原文时，必须保持原题题意、条件、符号与图形不变，不得改换题意、不得用其他题目或章节内容顶替。')
  hints.push('【截图优先】若同时提供 OCR 文字与题目截图，以原题截图为准核对题干、符号、选项与图形；OCR 只是辅助，OCR 与截图冲突时以截图为准，不得被错误 OCR 带偏。')
  hints.push('【多题隔离】若材料含【题目 1】【题目 2】等标记，必须逐题独立处理，标题、知识点、解析与答案不得串题；每道题分别对应各自的题干、截图与答案。')
  const head = hints.length ? hints.join('\n') + '\n\n' : ''
  const user = raw
    ? head + '请整理下面这段识别文本，直接输出 JSON：\n' + raw
    : head + '请识别题目截图中的题干、选项、公式与已知数据（不要遗漏关键条件），再按系统要求整理成学习卡片，直接输出 JSON。'
  const images = []
  if (opts.image) images.push(opts.image)
  if (Array.isArray(opts.images)) opts.images.forEach(u => { if (u) images.push(u) })
  const content = images.length
    ? [{ type: 'text', text: user }, ...images.map(url => ({ type: 'image_url', image_url: { url } }))]
    : user
  return [
    { role: 'system', content: SYSTEM_PROMPT },
    { role: 'user', content }
  ]
}

// ---------- 宽松 JSON 解析：兼容代码块、裸 LaTeX 反斜杠与字符串内换行 ----------
function repairJsonLike(src) {
  let out = ''
  let inStr = false
  for (let i = 0; i < src.length; i++) {
    const c = src[i]
    if (!inStr) {
      if (c === '"') inStr = true
      out += c
      continue
    }
    if (c === '"') { inStr = false; out += c; continue }
    if (c === '\n') { out += '\\n'; continue }
    if (c === '\r') continue
    if (c === '\t') { out += '\\t'; continue }
    if (c !== '\\') { out += c; continue }
    const n = src[i + 1] || ''
    if (n === '"' || n === '\\' || n === '/') { out += '\\' + n; i++; continue }
    if (n === 'u') {
      if (/^[0-9a-fA-F]{4}$/.test(src.slice(i + 2, i + 6))) { out += '\\u'; i++; continue }
      out += '\\\\'; continue
    }
    if ('bfnrt'.includes(n)) {
      const after = src[i + 2] || ''
      // \frac / \text / \right / \neq / \beta / \to 等 LaTeX 命令：双写反斜杠，保住命令名
      if (/[A-Za-z]/.test(after)) { out += '\\\\' + n; i++; continue }
      out += '\\' + n; i++; continue
    }
    // 非法转义（例如 \ce、\{、\,、\%）按字面反斜杠处理
    out += '\\\\' + n; i++
  }
  return out.replace(/,\s*([}\]])/g, '$1')
}

function tryParseJson(candidate) {
  try { return JSON.parse(candidate) } catch (e) {}
  try { return JSON.parse(repairJsonLike(candidate)) } catch (e) {}
  return null
}

export function parseStudyJson(raw) {
  if (raw && typeof raw === 'object') return raw
  let s = String(raw || '').replace(/^\uFEFF/, '').trim()
  if (!s) return null
  const fence = s.match(/```(?:json)?\s*([\s\S]*?)```/i)
  if (fence && fence[1]) s = fence[1].trim()
  const direct = tryParseJson(s)
  if (direct && typeof direct === 'object') return direct
  for (let start = s.indexOf('{'); start >= 0; start = s.indexOf('{', start + 1)) {
    let depth = 0, inStr = false, esc = false, end = -1
    for (let i = start; i < s.length; i++) {
      const c = s[i]
      if (inStr) {
        if (esc) esc = false
        else if (c === '\\') esc = true
        else if (c === '"') inStr = false
        continue
      }
      if (c === '"') { inStr = true; continue }
      if (c === '{') depth++
      else if (c === '}') { depth--; if (depth === 0) { end = i; break } }
    }
    if (end < 0) continue
    const obj = tryParseJson(s.slice(start, end + 1))
    if (obj && typeof obj === 'object') return obj
  }
  return null
}

// ---------- 结果清洗与归一化 ----------
function cleanText(v) {
  if (v == null) return ''
  if (Array.isArray(v)) return v.map(cleanText).filter(Boolean).join('\n')
  if (typeof v === 'object') return cleanText(v.text || v.content || v.value || v.latex || v.title || '')
  let s = String(v)
    .replace(/\r\n?/g, '\n')
    .replace(/[\u200B-\u200D\uFEFF]/g, '')
    .replace(/\u00A0/g, ' ')
  s = s.replace(/^\s*```[a-zA-Z]*\s*/,'').replace(/\s*```\s*$/,'')
  s = s.replace(/^\s*#{1,6}\s+/gm, '')
  s = s.replace(/^\s*[-*•·]\s+/gm, '')
  s = s.replace(/\*\*([^*\n]+)\*\*/g, '$1')
  s = s.replace(/`([^`\n]+)`/g, '$1')
  return s.trim()
}

function splitItems(v) {
  const arr = Array.isArray(v) ? v : (v == null ? [] : [v])
  const out = []
  for (const item of arr) {
    let s = ''
    if (item && typeof item === 'object') {
      const head = cleanText(item.title || item.name || item.point || item.concept || '')
      const body = cleanText(item.text || item.content || item.detail || item.desc || item.description || item.explanation || '')
      if (head && body && head !== body) s = head + '：' + body
      else s = head || body
    } else s = cleanText(item)
    if (!s) continue
    for (const line of s.split('\n')) {
      const t = line.replace(/^\s*(?:\d+[.、)]|[-*•·])\s*/, '').trim()
      if (t) out.push(t)
    }
  }
  return out.slice(0, 12)
}

function normQuiz(v) {
  const arr = Array.isArray(v) ? v : (v ? [v] : [])
  const out = []
  for (const item of arr) {
    if (item && typeof item === 'object') {
      const q = cleanText(item.question || item.q || item.stem || item.prompt || item.title || '')
      const a = cleanText(item.answer || item.a || item.solution || item.analysis || item.explanation || item.result || '')
      if (q) out.push({ question: q, answer: a })
    } else {
      const s = cleanText(item)
      if (!s) continue
      const m = s.match(/^(.+?)(?:答案|解析|答)[:：]\s*([\s\S]+)$/)
      if (m) out.push({ question: m[1].trim(), answer: m[2].trim() })
      else out.push({ question: s, answer: '' })
    }
  }
  return out.slice(0, 6)
}

function normMistakes(v) {
  const arr = Array.isArray(v) ? v : (v ? [v] : [])
  const out = []
  for (const item of arr) {
    if (!item) continue
    if (typeof item === 'string') {
      const s = cleanText(item)
      if (s) out.push({ title: '', question: s, myAnswer: '', correctAnswer: '', reason: '', chapter: '' })
      continue
    }
    if (typeof item !== 'object') continue
    const m = {
      title: cleanText(item.title || item.name || ''),
      question: cleanText(item.question || item.stem || item.q || item.content || ''),
      myAnswer: cleanText(item.myAnswer || item.my_answer || item.studentAnswer || item.wrongAnswer || ''),
      correctAnswer: cleanText(item.correctAnswer || item.correct_answer || item.answer || item.correct || ''),
      reason: cleanText(item.reason || item.analysis || item.explanation || item.pitfall || item.errorReason || ''),
      chapter: cleanText(item.chapter || item.knowledgePoint || item.knowledge || item.tag || '')
    }
    if (m.question || m.title || m.reason) out.push(m)
  }
  return out.slice(0, 4)
}

// ---------- V11.0.1 选项卡（卡片）配置：支持用户重命名 / 删除 / 新增自定义功能 ----------
export const AI_TAB_DEFS = {
  question: { format: 'text', title: '原始题目', titleKnowledge: '原始知识点' },
  core: { format: 'list', title: '核心知识点' },
  related: { format: 'list', title: '关联知识' },
  pitfall: { format: 'list', title: '易错提醒' },
  quiz: { format: 'quiz', title: '自测' }
}
export const AI_TAB_FORMATS = [
  { id: 'list', label: '要点列表', desc: '适合罗列概念、步骤、结论；AI 输出 2-6 条要点' },
  { id: 'text', label: '段落 / 推导', desc: '适合整段解释、公式推导、原文摘录；AI 输出多段文本' },
  { id: 'quiz', label: '自测题', desc: '适合随堂检测；AI 输出题目 + 答案与解析' }
]
export function isManagedTabKind(kind) {
  const k = String(kind || '')
  return Object.prototype.hasOwnProperty.call(AI_TAB_DEFS, k) || k === 'custom' || k.startsWith('custom_')
}
const TAB_LEGACY_TITLES = {
  question: ['原始题目', '原始知识点', '原题', '题目'],
  core: ['核心知识点', '重点知识', '重点', '核心知识'],
  related: ['关联知识', '关联', '相关知识'],
  pitfall: ['易错提醒', '易错', '易错点', '高频易错'],
  quiz: ['自测', '自测练习', '自测题', '练习']
}
export function defaultTabTitle(kind, contentType = '') {
  const k = String(kind || '')
  const d = AI_TAB_DEFS[k]
  if (!d) return '自定义选项卡'
  return k === 'question' && contentType === 'knowledge' ? d.titleKnowledge : d.title
}
export function isRenamedBuiltinTab(kind, title, contentType = '') {
  const k = String(kind || '')
  if (!AI_TAB_DEFS[k]) return false
  const t = String(title || '').trim()
  if (!t) return false
  if (t === defaultTabTitle(k, contentType)) return false
  return !(TAB_LEGACY_TITLES[k] || []).includes(t)
}
export function tabFormatOf(kind, attrs = {}) {
  const k = String(kind || '')
  // 用户显式为任何选项卡选择的输出形式优先（内置选项卡也允许改输出形式）
  const f = String((attrs && attrs.aiFormat) || '').trim()
  if (['list', 'text', 'quiz'].includes(f)) return f
  if (AI_TAB_DEFS[k]) return AI_TAB_DEFS[k].format
  return 'list'
}
function titlePromptHint(title) {
  const t = String(title || '')
  if (/公式|推导/.test(t)) return '写出核心公式、推导步骤、适用条件与各符号含义，公式使用 LaTeX'
  if (/实验|现象/.test(t)) return '写清实验操作或反应条件、观察到的现象、结论与注意事项'
  if (/对比|辨析|区别|异同/.test(t)) return '分条对比容易混淆的概念或对象，说明相同点、不同点与快速判断方法'
  if (/模板|步骤|方法|思路/.test(t)) return '总结这类题的解题步骤、通用模板，以及每一步的判断依据与注意点'
  if (/口诀|记忆|速记/.test(t)) return '提炼简洁好记的口诀或关键词，并逐条解释它对应的知识点'
  if (/自测|练习|检测|测验/.test(t)) return '生成 2-3 道难度递进的自测题，每题必须给出答案与简要解析'
  if (/错题|易错|陷阱|坑/.test(t)) return '列出最容易出错的地方，写清楚错在哪一步、为什么错、如何避免'
  if (/关联|拓展|联系|迁移/.test(t)) return '给出与本内容相关的概念、公式、规律或易混淆对象，并说明它们的联系'
  return '围绕这个主题提取关键结论、依据与适用条件，条目清晰、可直接复习'
}
export function defaultTabPrompt(kind, opts = {}) {
  const k = String(kind || '')
  const given = String(opts.title || '').trim()
  const isK = opts.contentType === 'knowledge'
  const fmt = ['list', 'text', 'quiz'].includes(opts.format) ? opts.format : ''
  const def = AI_TAB_DEFS[k]
  if (!def) {
    const title = given || '自定义选项卡'
    if (fmt === 'quiz' || /自测|练习|检测/.test(title)) return `围绕当前${isK ? '知识点' : '题目'}，按「${title}」这一主题生成 2-3 道难度递进的自测题，每题必须给出答案与简要解析`
    return `围绕当前${isK ? '知识点' : '题目'}，按「${title}」这一主题整理：${titlePromptHint(title)}`
  }
  const renamed = isRenamedBuiltinTab(k, given, opts.contentType)
  if (renamed) {
    // 用户把内置选项卡改名，代表用途已经变化：完全按新标题生成，不再夹杂旧用途要求
    return `用户已把此选项卡改名为「${given}」，用途以新名称「${given}」为准。请围绕当前${isK ? '知识点' : '题目'}，按「${given}」这一主题重新整理：${titlePromptHint(given)}。不要沿用该位置原来的用途，也不要生成「${defaultTabTitle(k, opts.contentType)}」的旧内容。`
  }
  let base = ''
  if (k === 'question') {
    base = isK
      ? '校正并保留完整的知识点/讲义原文摘录，保留公式与关键条件，不要硬改成题目'
      : '校正并保留完整的题目原文（题干、选项、已知条件、公式与数据），不要改变题意或编造数据'
  } else if (k === 'core') {
    base = '提取 3-6 条核心知识点，覆盖定义、原理、判断依据、关键结论；每条是一句可直接阅读的完整结论'
  } else if (k === 'related') {
    base = '给出 2-4 条与本内容相关的概念、公式、规律或易混淆对象，并说明它们的联系'
  } else if (k === 'pitfall') {
    base = '给出 2-4 条易错提醒，写清楚错在哪一步、为什么错、如何避免'
  } else if (k === 'quiz') {
    base = '生成 2-3 道难度递进的自测题，每题必须给出答案与简要解析'
  }
  if (fmt === 'quiz') base += '（以自测题形式输出，每道题必须给出答案与简要解析）'
  return base
}
export function defaultStudyTabs(contentType = '') {
  const isK = contentType === 'knowledge'
  return Object.keys(AI_TAB_DEFS).map(id => {
    const d = AI_TAB_DEFS[id]
    return {
      id,
      title: id === 'question' && isK ? d.titleKnowledge : d.title,
      format: d.format,
      prompt: defaultTabPrompt(id, { contentType }),
      custom: false,
      customPrompt: '',
      renamed: false,
      formatOverridden: false,
      redefined: false
    }
  })
}
export function extractStudyTabs(doc, opts = {}) {
  const content = doc && Array.isArray(doc.content) ? doc.content : []
  const seen = new Set()
  const tabs = []
  const walk = (list) => {
    for (const node of list || []) {
      if (!node) continue
      if (node.type === 'cardGroup') { walk(node.content || []); continue }
      if (node.type !== 'studyCard') continue
      const attrs = node.attrs || {}
      const id = String(attrs.kind || '')
      if (!isManagedTabKind(id) || seen.has(id)) continue
      seen.add(id)
      const builtin = AI_TAB_DEFS[id] || null
      const defTitle = defaultTabTitle(id, opts.contentType)
      const title = String(attrs.title || '').trim() || defTitle
      const customPrompt = String(attrs.aiPrompt || '').trim()
      const baseFormat = builtin ? builtin.format : 'list'
      const rawFormat = String(attrs.aiFormat || '').trim()
      const format = ['list', 'text', 'quiz'].includes(rawFormat) ? rawFormat : baseFormat
      const formatOverridden = !!builtin && format !== baseFormat
      const renamed = !!builtin && isRenamedBuiltinTab(id, title, opts.contentType)
      // 已重定义：不是默认内置用途（改名 / 自定义 AI 要求 / 改输出形式 / 自定义新增）
      const redefined = !builtin || renamed || formatOverridden || !!customPrompt
      tabs.push({
        id,
        title,
        format,
        prompt: customPrompt || defaultTabPrompt(id, { ...opts, title, format, renamed, formatOverridden }),
        custom: !builtin,
        customPrompt,
        renamed,
        formatOverridden,
        redefined
      })
    }
  }
  walk(content)
  return tabs
}
export function resolveAiTabs(doc, opts = {}) {
  const existing = extractStudyTabs(doc, opts)
  if (existing.length) return existing
  if (opts.tabsCustomized) return []
  return defaultStudyTabs(opts.contentType || '')
}

function normalizeRawCards(v) {
  let arr = []
  if (Array.isArray(v)) arr = v
  else if (v && typeof v === 'object') {
    if (v.id || v.tabId || v.items || v.text || v.quiz || v.content || v.title) arr = [v]
    else arr = Object.entries(v).map(([id, val]) => {
      if (val && typeof val === 'object' && !Array.isArray(val)) return { id, ...val }
      if (Array.isArray(val)) return { id, items: val }
      return { id, text: val == null ? '' : String(val) }
    })
  }
  const out = []
  const seen = new Set()
  for (const raw of arr) {
    if (!raw) continue
    let id = ''
    if (typeof raw === 'object' && !Array.isArray(raw)) {
      id = cleanText(raw.id ?? raw.tabId ?? raw.tab_id ?? raw.key ?? raw.kind ?? raw.title ?? raw.name ?? '').replace(/\s+/g, '').slice(0, 80)
    }
    if (!id) id = 'card_' + (out.length + 1)
    const idKey = id.toLowerCase()
    if (seen.has(idKey)) continue
    seen.add(idKey)
    const obj = { id, title: '', items: [], text: '', quiz: [] }
    if (Array.isArray(raw)) {
      obj.items = splitItems(raw)
      out.push(obj); continue
    }
    const objRaw = raw
    obj.title = cleanText(objRaw.title ?? objRaw.name ?? objRaw.heading ?? '')
    const quizSrc = objRaw.quiz ?? objRaw.tests ?? objRaw.questions ?? objRaw.selfTest
      ?? (Array.isArray(objRaw.items) && objRaw.items.some(x => x && typeof x === 'object' && (x.question || x.q || x.answer)) ? objRaw.items : undefined)
    obj.quiz = normQuiz(quizSrc)
    const listSrc = objRaw.items ?? objRaw.points ?? objRaw.point ?? objRaw.list ?? objRaw.lines ?? objRaw.bullets ?? objRaw.values
      ?? objRaw.knowledge ?? (Array.isArray(objRaw.content) ? objRaw.content : undefined)
    obj.items = listSrc != null ? splitItems(listSrc) : []
    const textSrc = objRaw.text ?? (typeof objRaw.content === 'string' ? objRaw.content : undefined)
      ?? objRaw.body ?? objRaw.paragraph ?? objRaw.answer ?? objRaw.explanation ?? objRaw.detail ?? objRaw.description
    obj.text = cleanText(textSrc || '')
    if (!obj.items.length && !obj.text && !obj.quiz.length) {
      const head = obj.title
      const body = cleanText(typeof objRaw.content === 'object' && objRaw.content != null ? objRaw.content : '')
      if (body) obj.items = splitItems(head && head !== body ? head + '：' + body : body)
    }
    out.push(obj)
  }
  return out
}

export function normalizeStudyResult(raw, fb = {}) {
  const r = raw && typeof raw === 'object' ? raw : {}
  const fbText = fb.text || ''
  const allowed = (Array.isArray(fb.subjects) ? fb.subjects.map(x => typeof x === 'string' ? x : (x && x.name)).filter(Boolean) : [])
  const subjectPool = allowed.length ? allowed : SUBJECTS
  const subjectRaw = cleanText(r.subject)
  let subject = ''
  if (subjectRaw) {
    if (subjectPool.includes(subjectRaw)) subject = subjectRaw
    else subject = pickSubjectForText(subjectRaw + '\n' + fbText, subjectPool, { title: fb.title || '' })
  }
  if (!subject || !subjectPool.includes(subject)) {
    // 保留已有可信学科提示，但“其他”不压过正文里的明确信号
    const hint = fb.subject && subjectPool.includes(fb.subject) && fb.subject !== '其他' ? fb.subject : ''
    subject = pickSubjectForText(fbText, subjectPool, { title: fb.title || '', subject: hint })
  }
  if (!subjectPool.includes(subject)) subject = subjectPool.includes('其他') ? '其他' : subjectPool[0]
  const contentType = normalizeContentType(r.contentType ?? r.content_type ?? r.type, [cleanText(r.question ?? r.stem ?? ''), fbText].join('\n'))
  const tagRaw = Array.isArray(r.tags) ? r.tags : (r.tags ? String(r.tags).split(/[,，、;；\s]+/) : [])
  const tags = [...new Set(tagRaw.map(t => cleanText(t).replace(/^#/, '')).filter(t => t && !isPlaceholderText(t)))].slice(0, 8)
  const cards = normalizeRawCards(r.cards ?? r.tabs ?? r.cardContents ?? r.sections)
  const cardKey = s => String(s || '').trim().replace(/^["'“”]+|["'“”]+$/g, '').toLowerCase().replace(/\s+/g, '')
  const cardOf = id => cards.find(c => c.id === id) || cards.find(c => cardKey(c.id) === cardKey(id)) || null
  const cardItems = id => (cardOf(id) && cardOf(id).items) ? cardOf(id).items.slice(0, 12) : []
  const cardText = id => (cardOf(id) && cardOf(id).text) ? cardOf(id).text : ''
  const core = splitItems(r.core ?? r.keyPoints ?? r.points ?? r.knowledgePoints ?? r.knowledge)
  if (!core.length) core.push(...cardItems('core'))
  const related = splitItems(r.related ?? r.relatedKnowledge ?? r.connections ?? r.relations)
  if (!related.length) related.push(...cardItems('related'))
  const pitfalls = splitItems(r.pitfalls ?? r.pitfall ?? r.commonMistakes ?? r.warnings ?? r.errorProne)
  if (!pitfalls.length) pitfalls.push(...cardItems('pitfall'))
  let quiz = normQuiz(r.quiz ?? r.selfTest ?? r.questions ?? r.tests)
  if (!quiz.length && cardOf('quiz') && cardOf('quiz').quiz.length) quiz = cardOf('quiz').quiz.slice(0, 6)
  let mistakes = normMistakes(r.mistakes ?? r.mistake ?? r.wrongQuestions ?? r.wrong)
  if (contentType === 'knowledge') mistakes = []
  let question = cleanQuestionText(cleanText(r.question ?? r.originalQuestion ?? r.stem ?? ''))
  if (!question) question = cleanQuestionText(cardText('question') || cardItems('question').join('\n'))
  let answer = cleanText(r.answer ?? r.correctAnswer ?? r.answerText ?? '')
  let analysis = cleanText(r.analysis ?? r.solution ?? r.explanation ?? r.explain ?? '')
  const choiceOptions = isChoiceBlock({ options: fb.choiceOptions }) ? fb.choiceOptions : null
  const answerKeyOf = (v) => {
    if (!choiceOptions) return String(v || '').trim()
    return parseChoiceAnswerKeys(choiceOptions, v)
  }
  let rejectedAnswer = ''
  if (choiceOptions) {
    // V11.0.5：选择题 answer 只保留可核对的选项字母；无法核对到选项的长文本不进入答案位，避免污染判分与选项高亮
    const aKey = answerKeyOf(answer)
    if (!aKey && answer) rejectedAnswer = answer
    answer = aKey || ''
  }
  if (!answer && mistakes[0] && mistakes[0].correctAnswer) {
    if (choiceOptions) {
      const mk = answerKeyOf(mistakes[0].correctAnswer)
      if (mk) answer = mk
    } else answer = mistakes[0].correctAnswer
  }
  if (!analysis && mistakes[0] && mistakes[0].reason) analysis = mistakes[0].reason
  if (contentType === 'knowledge') { answer = ''; analysis = '' }
  let title = cleanText(r.title ?? r.topic ?? '').slice(0, 40)
  if (isPlaceholderText(title)) title = ''
  title = title || ((fb.title && !isPlaceholderText(fb.title)) ? fb.title : titleFromText(fbText))
  const folderRaw = cleanText(r.folder ?? r.folderName ?? r.folderPath ?? '').split('\n')[0].trim().slice(0, 80)
  const folder = /^(无|空|none|null|不归类|未分类|其他|-)$/i.test(folderRaw) ? '' : folderRaw
  return { title, contentType, subject, folder, tags, question, answer, analysis, rejectedAnswer, core, related, pitfalls, quiz, mistakes, cards }
}

// ---------- 多分段 / 逐题结果合并：不修改入参 ----------
function mergeUniqueStr(list) {
  const out = []
  for (const v of list || []) {
    const s = String(v == null ? '' : v).trim()
    if (s && !out.includes(s)) out.push(s)
  }
  return out
}
function quizKey(q) { return q && String(q.question || '').trim() }
function mistakeKey(m) { return m ? (String(m.question || '') + '|' + String(m.title || '')).trim() : '' }

export function mergeStudyResults(results) {
  const list = Array.isArray(results) ? results.filter(r => r && typeof r === 'object') : []
  if (!list.length) return null
  const first = list[0]
  const out = {
    title: '', contentType: 'knowledge', subject: '', folder: '', tags: [],
    question: '', answer: '', analysis: '', core: [], related: [], pitfalls: [],
    quiz: [], mistakes: [], cards: []
  }
  const firstNonEmpty = key => {
    for (const r of list) {
      const v = r[key]
      if (v != null && String(v).trim()) return String(v).trim()
    }
    return ''
  }
  out.subject = firstNonEmpty('subject')
  out.folder = firstNonEmpty('folder')
  // title：取第一个非占位标题，保序
  for (const r of list) {
    const t = String(r.title || '').trim()
    if (t && !isPlaceholderText(t)) { out.title = t; break }
  }
  if (!out.title) out.title = String(first.title || '').trim()
  // contentType：任一为 question 即 question
  out.contentType = list.some(r => r.contentType === 'question') ? 'question' : (first.contentType || 'knowledge')
  // question：非空唯一拼接，\n\n 分隔
  const qParts = []
  for (const r of list) {
    const q = String(r.question || '').trim()
    if (q && !qParts.includes(q)) qParts.push(q)
  }
  out.question = qParts.join('\n\n')
  out.answer = firstNonEmpty('answer')
  out.analysis = firstNonEmpty('analysis')
  out.tags = mergeUniqueStr(list.flatMap(r => r.tags || []))
  out.core = mergeUniqueStr(list.flatMap(r => r.core || []))
  out.related = mergeUniqueStr(list.flatMap(r => r.related || []))
  out.pitfalls = mergeUniqueStr(list.flatMap(r => r.pitfalls || []))
  for (const r of list) {
    for (const q of (r.quiz || [])) {
      const k = quizKey(q)
      if (k && !out.quiz.some(x => quizKey(x) === k)) out.quiz.push(q)
    }
  }
  for (const r of list) {
    for (const m of (r.mistakes || [])) {
      const k = mistakeKey(m)
      if (k && !out.mistakes.some(x => mistakeKey(x) === k)) out.mistakes.push(m)
    }
  }
  // cards 按 id 合并：items 去重、text 非空换行拼接、quiz 去重
  const cardMap = new Map()
  const cardKey = s => String(s || '').trim().toLowerCase().replace(/\s+/g, '')
  for (const r of list) {
    for (const c of (r.cards || [])) {
      if (!c) continue
      const idKey = cardKey(c.id || '')
      let existing = cardMap.get(idKey)
      if (!existing) {
        existing = { id: c.id || '', title: c.title || '', items: [], text: '', quiz: [] }
        cardMap.set(idKey, existing)
      }
      for (const it of (c.items || [])) {
        const s = String(it == null ? '' : it).trim()
        if (s && !existing.items.includes(s)) existing.items.push(s)
      }
      const t = String(c.text || '').trim()
      if (t) existing.text = existing.text ? existing.text + '\n' + t : t
      for (const q of (c.quiz || [])) {
        const k = quizKey(q)
        if (k && !existing.quiz.some(x => quizKey(x) === k)) existing.quiz.push(q)
      }
    }
  }
  out.cards = [...cardMap.values()]
  return out
}

// ---------- 确定性图文/主题一致性启发式检查（不联网） ----------
const CONSISTENCY_STOPWORDS = new Set([
  '判断', '计算', '求解', '已知', '如图', '所示', '下列', '以下', '问题', '我们', '可以',
  '一个', '这个', '的是', '以及', '题目', '选项', '正确', '错误', '答案', '解析', '分析',
  '说明', '写出', '给出', '关于', '根据', '哪种', '哪些', '属于', '上述', '其中', '对于',
  '进行', '得到', '求出', '证明', '试求', '下列', '本题', '材料', '整理', '相关', '主要',
  '定义', '概念', '公式', '规律', '条件', '结论', '下列', '下列'
])

function extractConsistencyKeywords(text) {
  const set = new Set()
  const raw = String(text || '')
  const enRe = /[A-Za-z0-9]+(?:\.[0-9]+)*/g
  let m
  while ((m = enRe.exec(raw)) != null) {
    const t = m[0].toLowerCase()
    if (t.length >= 2 && !CONSISTENCY_STOPWORDS.has(t)) set.add(t)
  }
  const cjkRe = /[\u4e00-\u9fff]+/g
  while ((m = cjkRe.exec(raw)) != null) {
    const run = m[0]
    if (run.length <= 4) {
      if (!CONSISTENCY_STOPWORDS.has(run)) set.add(run)
      continue
    }
    for (let i = 0; i + 2 <= run.length; i++) {
      const bg = run.slice(i, i + 2)
      if (!CONSISTENCY_STOPWORDS.has(bg)) set.add(bg)
    }
    for (let i = 0; i + 3 <= run.length; i += 3) {
      const tg = run.slice(i, i + 3)
      if (!CONSISTENCY_STOPWORDS.has(tg)) set.add(tg)
    }
  }
  return set
}

export function checkStudyConsistency(sourceText, result) {
  const sourceSet = extractConsistencyKeywords(sourceText)
  const r = result && typeof result === 'object' ? result : {}
  const resultText = [r.title, r.core, r.related, r.pitfalls, r.question, r.analysis]
    .concat(Array.isArray(r.cards) ? r.cards : [])
    .map(v => {
      if (v == null) return ''
      if (typeof v === 'object') return String(v.text || v.title || v.question || v.answer || '')
      return String(v)
    })
    .join('\n')
  const resultSet = extractConsistencyKeywords(resultText)
  const sourceArr = [...sourceSet]
  const matched = sourceArr.filter(k => resultSet.has(k) || resultText.includes(k))
  const score = sourceArr.length ? matched.length / sourceArr.length : 1
  const issues = []
  const titleText = String(r.title || '')
  const titleSet = extractConsistencyKeywords(titleText)
  if (sourceArr.length >= 4) {
    const titleHit = sourceArr.some(k => titleSet.has(k) || titleText.includes(k))
    if (!titleHit && titleSet.size >= 2) issues.push('title_off_topic')
    if (score < 0.15) issues.push('topic_off_topic')
  }
  const ok = sourceArr.length < 4 ? true : issues.length === 0
  return {
    ok,
    score: Math.round(score * 1000) / 1000,
    issues,
    sourceKeywords: sourceArr,
    resultKeywords: [...resultSet]
  }
}

// ---------- 文档合并 ----------
function stripLead(s) { return String(s || '').replace(/^\s*(?:\d+[.、)]|[-*•·])\s*/, '').trim() }
function inlineP(s) { return P(...inlineNodes(stripLead(s), null, { autoChem: true })) }
function answerNode(label, blocks) {
  const content = Array.isArray(blocks) ? blocks.filter(Boolean) : []
  return { type: 'answerBlock', attrs: { label: label || '参考答案' }, content: content.length ? content : [P('')] }
}
function listFromItems(items) {
  const lines = []
  for (const it of items || []) {
    for (const line of String(it).split('\n')) {
      const t = stripLead(line)
      if (t) lines.push([inlineP(t)])
    }
  }
  return lines.length ? UL(lines) : null
}

function quizBlocksFrom(quiz, isKnowledge) {
  const blocks = []
  ;(quiz || []).forEach((item, idx) => {
    const q = stripLead(item.question || '').replace(/\n+/g, '　')
    if (q) blocks.push(P(...inlineNodes('第 ' + (idx + 1) + ' 题：' + q, null, { autoChem: true })))
    const ans = item.answer ? richFromText(item.answer, { autoChem: true }) : [P('暂无答案，可在复习时补充。')]
    blocks.push(answerNode('第 ' + (idx + 1) + ' 题 · 参考答案', ans))
  })
  if (!blocks.length) blocks.push(P(isKnowledge ? '合上笔记，尝试用自己的话复述这个知识点的定义、条件与适用场景。' : '合上笔记，尝试用自己的话复述这道题的关键判断依据。'))
  return blocks
}

export function composeStudyDoc(result, existingDoc, opts = {}) {
  const oldContent = (existingDoc && Array.isArray(existingDoc.content)) ? existingDoc.content : []
  const oldCards = []
  const collectCards = (list) => {
    for (const n of list || []) {
      if (!n) continue
      if (n.type === 'studyCard') oldCards.push(n)
      else if (n.type === 'cardGroup') collectCards(n.content || [])
    }
  }
  collectCards(oldContent)
  const managedCards = oldCards.filter(n => isManagedTabKind(n.attrs && n.attrs.kind))
  const isKnowledge = result.contentType === 'knowledge'
  // V11.0.1：以用户当前笔记里的选项卡为准（重命名保留标题，删除的不再重建，自定义选项卡按功能说明生成）
  const activeTabs = Array.isArray(opts.tabs)
    ? opts.tabs
    : (managedCards.length ? extractStudyTabs(existingDoc, { contentType: result.contentType }) : defaultStudyTabs(result.contentType))
  const activeTabMap = new Map(activeTabs.map(t => [t.id, t]))
  const oldQ = oldCards.find(n => n.attrs && n.attrs.kind === 'question')
  const oldQBlocks = oldQ && Array.isArray(oldQ.content) && oldQ.content.length ? oldQ.content : null
  const oldQRaw = oldQBlocks ? cleanQuestionText(plainFromDoc({ type: 'doc', content: oldQBlocks })) : ''
  const oldQUsable = !!(oldQBlocks && oldQRaw && !isQuestionPlaceholderText(oldQRaw))
  const fallbackText = cleanQuestionText(opts.fallbackText || '')
  // 原题保护：oldQUsable 的 oldQRaw > fallbackText > result.question(AI) > ''；已有原题/原始 OCR 文本绝不被 AI 覆盖
  const qText = oldQUsable ? oldQRaw : (fallbackText || cleanQuestionText(result.question || ''))

  const report = opts.report && typeof opts.report === 'object' ? opts.report : null
  if (report) {
    if (!Array.isArray(report.updated)) report.updated = []
    if (!Array.isArray(report.missing)) report.missing = []
    if (!Array.isArray(report.preserved)) report.preserved = []
  }
  const usedCards = new Set()
  const cardKey = s => String(s || '').trim().replace(/^["'“”]+|["'“”]+$/g, '').toLowerCase().replace(/\s+/g, '')
  const cardKeyBase = s => cardKey(s).replace(/^(?:custom_tab|custom)[_-]?/, '')
  const TAB_PLACEHOLDER_RE = /在这里记录「|点击工具栏「AI 整理」|AI 这次没有返回|AI 未返回|整理后补充与|记录容易混淆的概念|在这里输入「|在这里写下参考答案|暂无答案，可在复习时补充|合上笔记，尝试用自己的话复述|截图已保存，可在此补充题干|知识点原文已保存，可在此补充内容/
  function cardOldText(node) {
    try { return cleanText(plainFromDoc({ type: 'doc', content: (node && node.content) || [] })) } catch (e) { return '' }
  }
  function oldCardUsable(node) {
    if (!node) return false
    const t = cardOldText(node)
    return !!(t && !TAB_PLACEHOLDER_RE.test(t) && !isQuestionPlaceholderText(t))
  }
  function resolveResultCard(cards, tab, index) {
    if (!Array.isArray(cards) || !cards.length) return null
    const idKey = cardKey(tab.id)
    const titleKey = cardKey(tab.title)
    let c = cards.find(x => x && cardKey(x.id) === idKey)
    if (!c && idKey.startsWith('custom')) {
      const base = cardKeyBase(tab.id)
      c = cards.find(x => x && cardKeyBase(x.id) === base)
    }
    if (!c && titleKey) {
      c = cards.find(x => x && x.title && cardKey(x.title) === titleKey) || cards.find(x => x && cardKey(x.id) === titleKey)
    }
    // 模型偶尔会自造一个 id：仅当卡片总数与当前选项卡数量一致、按顺序对应且该卡片未被占用时兜底
    if (!c && cards.length === activeTabs.length && cards[index] && !usedCards.has(cards[index])) {
      const cand = cards[index]
      const candKey = cardKey(cand.id)
      const belongsOther = activeTabs.some((t, i) => i !== index && (cardKey(t.id) === candKey || (cand.title && cardKey(t.title) === cardKey(cand.title))))
      if (!belongsOther) c = cand
    }
    if (c) usedCards.add(c)
    return c || null
  }
  function blocksFromResultCard(c, format) {
    if (!c) return []
    let blocks = []
    if (format === 'quiz') {
      if (c.quiz && c.quiz.length) blocks = quizBlocksFrom(c.quiz, isKnowledge)
      else if (c.items && c.items.length) blocks = [listFromItems(c.items)]
      else if (c.text) blocks = richFromText(c.text, { autoChem: true })
    } else if (format === 'text') {
      const txt = String(c.text || '').trim() || (c.items && c.items.length ? c.items.join('\n') : '')
      if (txt) blocks = richFromText(txt, { autoChem: true })
      else if (c.quiz && c.quiz.length) blocks = quizBlocksFrom(c.quiz, isKnowledge)
    } else {
      if (c.items && c.items.length) blocks = [listFromItems(c.items)]
      else if (c.text) blocks = richFromText(c.text, { autoChem: true })
      else if (c.quiz && c.quiz.length) blocks = quizBlocksFrom(c.quiz, isKnowledge)
    }
    return (blocks || []).filter(Boolean)
  }
  function resolveTitle(oldCard, tab) {
    const raw = String(tab && tab.title || (oldCard && oldCard.attrs && oldCard.attrs.title) || '').trim()
    if (raw) return raw
    return defaultTabTitle(tab.id, result.contentType)
  }
  function pushUnique(list, title) { if (list && title && !list.includes(title)) list.push(title) }

  function buildGeneratedCard(oldCard, tab, index = 0) {
    const id = tab.id
    const attrsBase = { ...(oldCard && oldCard.attrs ? oldCard.attrs : {}) }
    delete attrsBase.badge
    const title = resolveTitle(oldCard, tab)
    attrsBase.title = title
    const badge = opts.badge || 'AI 整理'
    const cards = Array.isArray(result.cards) ? result.cards : []

    const keepOldOrExplain = () => {
      pushUnique(report && report.missing, title)
      if (oldCard && oldCardUsable(oldCard)) {
        pushUnique(report && report.preserved, title)
        // 保留用户原有内容，仅同步新标题（绝不因 AI 漏返回而清空）
        return { ...oldCard, attrs: { ...oldCard.attrs, title } }
      }
      return card(id, title, [P(`AI 这次没有返回「${title}」的内容。可补充更具体的功能要求后再点「AI 整理」重试，或先在这里自己记录。`)], { ...attrsBase, badge })
    }
    const finish = (blocks) => {
      pushUnique(report && report.updated, title)
      return card(id, title, blocks, { ...attrsBase, badge })
    }

    // 已重定义 / 自定义选项卡：完全按用户当前标题、功能要求与输出形式，从 cards 取内容，不再套用内置旧逻辑
    if (tab.redefined || tab.custom) {
      const c = resolveResultCard(cards, tab, index)
      let blocks = blocksFromResultCard(c, tab.format || tabFormatOf(id, attrsBase))
      if (!blocks.length && tab.format !== 'text' && c && c.text && String(c.text).trim()) {
        blocks = richFromText(c.text, { autoChem: true }).filter(Boolean)
      }
      if (!blocks.length) return keepOldOrExplain()
      return finish(blocks)
    }

    if (id === 'question') {
      const emptyPlaceholder = isKnowledge ? '知识点原文已保存，可在此补充内容。' : '截图已保存，可在此补充题干。'
      // oldQUsable：保留旧块（含原图片/属性），不用 AI 文本改写原文；否则按 qText 渲染
      let qBlocks = oldQUsable
        ? oldQBlocks
        : (qText.trim() ? richFromText(qText, { autoChem: true }) : [P(emptyPlaceholder)])
      if (!qBlocks.length) qBlocks = [P(emptyPlaceholder)]
      const qAttrs = { ...attrsBase }
      delete qAttrs.badge
      qAttrs.title = title
      // 不再以 aiCorrected=true 覆盖原题；保留原有属性但不改写原文
      delete qAttrs.aiCorrected
      qAttrs.contentType = result.contentType || 'question'
      if (opts.sourceTitle) qAttrs.source = opts.sourceTitle
      pushUnique(report && report.updated, title)
      return card('question', title, qBlocks, qAttrs)
    }

    if (id === 'core' || id === 'related' || id === 'pitfall') {
      const items = id === 'core' ? result.core : (id === 'related' ? result.related : result.pitfalls)
      const list = listFromItems(items)
      if (!list) {
        // 旧字段为空时，优先尝试 cards 里的同 id 内容，再决定保留原内容或说明
        const c = resolveResultCard(cards, tab, index)
        let blocks = blocksFromResultCard(c, tabFormatOf(id, attrsBase))
        if (!blocks.length) return keepOldOrExplain()
        if (id === 'related' && result.tags && result.tags.length) {
          blocks.push(P(...inlineNodes('关联标签：' + result.tags.map(t => '#' + t).join('　'), null, { autoChem: true })))
        }
        return finish(blocks)
      }
      const blocks = [list]
      if (id === 'related' && result.tags && result.tags.length) {
        blocks.push(P(...inlineNodes('关联标签：' + result.tags.map(t => '#' + t).join('　'), null, { autoChem: true })))
      }
      return finish(blocks)
    }

    if (id === 'quiz') {
      if (!result.quiz || !result.quiz.length) {
        const c = resolveResultCard(cards, tab, index)
        const blocks = blocksFromResultCard(c, 'quiz')
        if (blocks.length) return finish(blocks)
        return keepOldOrExplain()
      }
      return finish(quizBlocksFrom(result.quiz, isKnowledge))
    }

    // 兼容其它受管类型（如有）：按自定义要求处理
    const c = resolveResultCard(cards, tab, index)
    const blocks = blocksFromResultCard(c, tab.format || tabFormatOf(id, attrsBase))
    if (!blocks.length) return keepOldOrExplain()
    return finish(blocks)
  }

  const content = []
  const placedIds = new Set()
  // 递归保留 cardGroup（组合）结构：只替换受管选项卡内容，组合内顺序、组名、折叠与卡片缩放等排版属性全部保留
  const mapBlock = (node) => {
    if (!node) return null
    if (node.type === 'cardGroup') {
      const kids = []
      for (const ch of node.content || []) {
        const mapped = mapBlock(ch)
        if (mapped) kids.push(mapped)
      }
      if (!kids.length) return null
      return { ...node, content: kids }
    }
    if (node.type === 'studyCard' && isManagedTabKind(node.attrs && node.attrs.kind)) {
      const id = node.attrs.kind
      const tab = activeTabMap.get(id)
      if (!tab) return null // 用户删除的选项卡不再重建
      if (placedIds.has(id)) return node // 重复添加的同名卡片保持原样
      placedIds.add(id)
      return buildGeneratedCard(node, tab, activeTabs.findIndex(t => t.id === id))
    }
    return node
  }
  for (const node of oldContent) {
    const mapped = mapBlock(node)
    if (mapped) content.push(mapped)
  }
  // 首次整理（或旧版无选项卡的笔记）：按默认 / 当前配置生成全部选项卡
  if (!managedCards.length && activeTabs.length) {
    const generated = activeTabs.map((tab, i) => buildGeneratedCard(null, tab, i))
    content.unshift(...generated)
  }
  return { type: 'doc', content: content.length ? content : [P('')] }
}

export function buildAiMistake(result, note, fallback = {}) {
  const list = result && Array.isArray(result.mistakes) ? result.mistakes : []
  const m = list[0] || {}
  const q = m.question || (result && result.question) || fallback.question || note.plain || note.title || ''
  const answer = m.correctAnswer || fallback.correctAnswer || (result && result.quiz && result.quiz[0] && result.quiz[0].answer) || ''
  const reason = m.reason || (result && Array.isArray(result.pitfalls) ? result.pitfalls.join('；') : '') || fallback.reason || ''
  const title = (m.title || (result && result.title) || note.title || titleFromText(q) || 'AI 错题').slice(0, 60)
  const images = Array.isArray(fallback.images) ? fallback.images : []
  return {
    title,
    subject: (result && result.subject) || note.subject || '其他',
    chapter: (m.chapter || fallback.chapter || guessChapter(m.question || q, (result && result.subject) || note.subject || '其他') || (result && result.tags && result.tags[0]) || '').replace('未分类', '').slice(0, 30),
    question: q,
    myAnswer: m.myAnswer || fallback.myAnswer || '',
    correctAnswer: answer,
    reason: reason || 'AI 整理：结合核心知识点与易错提醒复习。',
    image: (fallback.image || (images[0] && (images[0].rel || images[0])) || ''),
    noteId: note.id
  }
}

export function allAiMistakes(result, note, fallback = {}) {
  if (result && result.contentType === 'knowledge') return []
  const list = (result && Array.isArray(result.mistakes) && result.mistakes.length) ? result.mistakes : [null]
  return list.slice(0, 3).map((m, i) => buildAiMistake({ ...result, mistakes: m ? [m] : [] }, note, fallback))
}