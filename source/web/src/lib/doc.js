// Tiptap 文档构造、纯文本提取、Markdown 导出与旧版字段兼容工具
import { localStamp } from './time.js'
import { parseInlineNodes, splitDisplayBlocks, scriptToReadable } from './mathtext.js'
import { SUBJECT_NAMES, guessSubject, guessTags, guessChapter, getSubjectProfile, subjectAudit, subjectTips, pickSubjectForText } from './subjects.js'
import { detectContentType } from './stages.js'

export function uid(prefix = 'n') {
  return prefix + '_' + Date.now().toString(36) + Math.random().toString(36).slice(2, 7)
}

export const SUBJECTS = SUBJECT_NAMES
export { guessSubject, guessTags, guessChapter, getSubjectProfile, subjectAudit, subjectTips, pickSubjectForText }
export const SUBJECT_COLORS = {
  '化学': '#74e6cb', '数学': '#8fcaff', '物理': '#c5b4ff', '生物': '#9be28f',
  '英语': '#ffadbb', '语文': '#ffd18b', '政治': '#f39ac7', '历史': '#d7b48a',
  '地理': '#7fd6d0', '计算机': '#9fa8ff', '专业课': '#b9c2e6', '其他': '#a8aec8'
}

function inlineContent(arr) {
  // 允许 P('文本') 直接传裸字符串：自动转换为 text / 行内公式节点，避免 Tiptap fromJSON 报 Unknown node type
  return flat(arr).flatMap(x => (typeof x === 'string' || typeof x === 'number') ? inlineNodes(String(x)) : [x])
}
export function T(t, marks) { return marks && marks.length ? { type: 'text', text: t, marks } : { type: 'text', text: t } }
export function P(...content) { return { type: 'paragraph', content: inlineContent(content) } }
export function H(level, ...content) { return { type: 'heading', attrs: { level }, content: inlineContent(content) } }
export function UL(items) { return { type: 'bulletList', content: items.map(i => ({ type: 'listItem', content: Array.isArray(i) ? i : [P(i)] })) } }
export function OL(items) { return { type: 'orderedList', attrs: { start: 1 }, content: items.map(i => ({ type: 'listItem', content: Array.isArray(i) ? i : [P(i)] })) } }
export function Quote(...content) { return { type: 'blockquote', content: inlineContent(content) } }
export function inlineMath(latex) { return { type: 'mathInline', attrs: { latex } } }
export function blockMath(latex) { return { type: 'mathBlock', attrs: { latex } } }
export function orbital(subshell = '3d', electrons = 8) { return { type: 'orbitalBlock', attrs: { subshell, electrons } } }
export function answerBlock(...content) { return { type: 'answerBlock', attrs: { label: '参考答案' }, content: flat(content).length ? flat(content) : [P('')] } }
export function foldBlock(title, ...content) { return { type: 'foldBlock', attrs: { title, open: true }, content: flat(content).length ? flat(content) : [P('')] } }

export function card(kind, title, content, attrs = {}) {
  const body = (content || []).filter(Boolean)
  return {
    type: 'studyCard',
    attrs: { kind, title, icon: '', collapsed: false, images: [], annotationPages: [], badge: '', ...attrs },
    content: body.length ? body : [P('')]
  }
}

export function handwriting(pages, attrs = {}) {
  return { type: 'handwritingBlock', attrs: { pages: pages || [], ...attrs } }
}

export function table(rows, header = true) {
  const cols = Math.max(...rows.map(r => r.length))
  const makeCell = (type, text) => ({ type, attrs: { colspan: 1, rowspan: 1, colwidth: null }, content: [P(...inlineNodes(String(text ?? ''), null, { autoChem: true }))] })
  return {
    type: 'table',
    content: rows.map((r, ri) => {
      const cells = []
      for (let c = 0; c < cols; c++) cells.push(makeCell(header && ri === 0 ? 'tableHeader' : 'tableCell', r[c] ?? ''))
      return { type: 'tableRow', content: cells }
    })
  }
}

// 规范化 Tiptap 文档：把内容数组中的裸字符串转为 text 节点（行内）或 paragraph（块级），避免 Unknown node type
export function normalizeDoc(node) {
  if (Array.isArray(node)) return node.map(normalizeDoc)
  if (!node || typeof node !== 'object') return node
  if (Array.isArray(node.content)) {
    const inline = node.type === 'paragraph' || node.type === 'heading'
    const out = []
    const pushRaw = (raw) => {
      if (raw == null) return
      if (Array.isArray(raw)) { raw.forEach(pushRaw); return }
      if (typeof raw === 'string' || typeof raw === 'number') {
        const s = String(raw)
        if (!s) return
        if (inline) out.push(T(s)); else out.push(P(s))
        return
      }
      out.push(normalizeDoc(raw))
    }
    node.content.forEach(pushRaw)
    node.content = out
  }
  return node
}
export function normalizeDocDeep(doc) { return normalizeDoc(JSON.parse(JSON.stringify(doc || { type: 'doc', content: [] }))) }

function flat(arr) {
  const out = []
  for (const a of arr) {
    if (a == null) continue
    if (Array.isArray(a)) out.push(...flat(a))
    else out.push(a)
  }
  return out
}

// 把字符串拆成文本 / 公式 / 上下标节点：支持 $...$、$$...$$、\(...\)、\[...\]、\ce{}、\pu{} 及 x^2 / H_2O 简写
export function inlineNodes(str, marks, opts = {}) {
  return parseInlineNodes(str, marks, opts)
}

// 多行纯文本转成段落/列表/公式块节点（用于 AI 结果、OCR、粘贴与智能识别）
export function richFromText(text, opts = {}) {
  const out = []
  let list = null
  const flush = () => { if (list) { out.push(list.type === 'ul' ? UL(list.items) : OL(list.items)); list = null } }
  const processChunk = (chunk) => {
    const lines = String(chunk || '').replace(/\r\n/g, '\n').split('\n')
    for (const raw of lines) {
      const line = raw.replace(/\s+$/, '')
      if (!line.trim()) { flush(); continue }
      let m
      if ((m = line.match(/^\s*[-*•·]\s+(.+)$/))) {
        if (!list || list.type !== 'ul') { flush(); list = { type: 'ul', items: [] } }
        list.items.push([P(...inlineNodes(m[1], null, opts))]); continue
      }
      if ((m = line.match(/^\s*\d+[.、)]\s+(.+)$/))) {
        if (!list || list.type !== 'ol') { flush(); list = { type: 'ol', items: [] } }
        list.items.push([P(...inlineNodes(m[1], null, opts))]); continue
      }
      flush()
      if ((m = line.match(/^###\s+(.+)$/))) { out.push(H(3, ...inlineNodes(m[1], null, opts))); continue }
      if ((m = line.match(/^##\s+(.+)$/))) { out.push(H(2, ...inlineNodes(m[1], null, opts))); continue }
      if ((m = line.match(/^#\s+(.+)$/))) { out.push(H(1, ...inlineNodes(m[1], null, opts))); continue }
      if ((m = line.match(/^\s*\$\$([\s\S]+)\$\$\s*$/))) { out.push(blockMath(m[1].trim())); continue }
      if ((m = line.match(/^>\s?(.+)$/))) { out.push(Quote(...inlineNodes(m[1], null, opts))); continue }
      if (/^\s*([-—–]{3,})\s*$/.test(line)) { out.push({ type: 'horizontalRule' }); continue }
      out.push(P(...inlineNodes(line.replace(/\*\*(.+?)\*\*/g, '$1'), null, opts)))
    }
    flush()
  }
  for (const block of splitDisplayBlocks(String(text || ''))) {
    if (block.type === 'display') { flush(); out.push(blockMath(block.latex)) }
    else processChunk(block.value)
  }
  if (!out.length) out.push(P(''))
  return out
}

export function textOfNode(node) {
  if (!node) return ''
  if (node.type === 'text') {
    const marks = Array.isArray(node.marks) ? node.marks : []
    let s = node.text || ''
    if (marks.some(m => m && m.type === 'superscript')) s = scriptToReadable(s, 'sup')
    else if (marks.some(m => m && m.type === 'subscript')) s = scriptToReadable(s, 'sub')
    return s
  }
  if (node.type === 'mathInline') return '$' + (node.attrs?.latex || '') + '$'
  if (node.type === 'mathBlock') return '\n$$' + (node.attrs?.latex || '') + '$$\n'
  if (node.type === 'orbitalBlock') return '[' + node.attrs?.subshell + (node.attrs?.electrons ?? '') + ']'
  if (node.type === 'handwritingBlock') return '[手写推导]'
  if (node.type === 'hardBreak') return '\n'
  let s = ''
  if (node.type === 'tableRow') return (node.content || []).map(textOfNode).join(' | ') + '\n'
  if (node.type === 'studyCard') {
    s += (node.attrs?.title || '') + '\n'
  }
  if (node.type === 'paragraph' || node.type === 'heading' || node.type === 'listItem') {
    s += (node.content || []).map(textOfNode).join('') + '\n'
  } else if (node.content) {
    s += node.content.map(textOfNode).join('')
    if (['blockquote', 'bulletList', 'orderedList', 'answerBlock', 'foldBlock'].includes(node.type) && !s.endsWith('\n')) s += '\n'
  }
  return s
}

export function plainFromDoc(doc) {
  if (!doc) return ''
  return textOfNode(doc).replace(/\n{3,}/g, '\n\n').trim()
}
export function countChars(s) { return String(s || '').replace(/\s+/g, '').length }
export function previewOf(s, n = 72) {
  const t = String(s || '').replace(/\s+/g, ' ').trim()
  return t.length > n ? t.slice(0, n) + '…' : t
}

// 本地轻量整理：把一段 OCR / 文本变成结构化卡片（V10.9-M：学科识别/标签/章节统一来自 lib/subjects.js）
export function titleFromText(text) {
  for (const raw of String(text || '').replace(/\r\n/g, '\n').split('\n')) {
    let l = raw.trim()
    if (!l || l.startsWith('|') || l.startsWith('---')) continue
    l = l.replace(/^[\-*•·●○\s]+/, '').replace(/^(\d+[.、)）]|[（(]\d+[)）]|[①②③④⑤⑥⑦⑧⑨⑩])\s*/, '')
    l = l.replace(/^(定义|概念|注意|知识点|标题)[：:]\s*/, '')
    if (!l) continue
    return l.length > 24 ? l.slice(0, 24) + '…' : l
  }
  return '未命名笔记'
}
export function parseMarkdownTableLines(lines) {
  const rows = []
  for (const l of lines) {
    if (/^\s*\|?[\s:|-]+\|?\s*$/.test(l)) continue
    const cells = l.trim().replace(/^\|/, '').replace(/\|$/, '').split(/(?<!\\)\|/).map(s => s.replace(/\\\|/g, '|').trim())
    if (cells.length >= 2) rows.push(cells.map(c => c.replace(/\*\*/g, '')))
  }
  return rows
}
function splitSentences(text) {
  return String(text || '').replace(/\r\n/g, '\n').split(/\n|[。；;]\s*/).map(s => s.trim()).filter(s => s.length >= 4)
}
export function localStructure(text) {
  const raw = String(text || '').trim()
  const audit = subjectAudit(raw)
  const subject = audit.subject
  const tags = guessTags(raw, subject)
  const chapter = audit.chapter && audit.chapter.chapter ? audit.chapter.chapter : guessChapter(raw, subject)
  const tips = subjectTips(subject)
  const lines = raw.split('\n').map(s => s.trim()).filter(Boolean)
  const tableLines = lines.filter(l => l.startsWith('|') && l.endsWith('|'))
  const tableGroups = []
  let cur = []
  for (const l of lines) {
    if (l.startsWith('|') && l.endsWith('|')) cur.push(l)
    else if (cur.length) { if (cur.length >= 2) tableGroups.push(cur); cur = [] }
  }
  if (cur.length >= 2) tableGroups.push(cur)
  const tableSet = new Set(tableLines)
  const bodyText = lines.filter(l => !tableSet.has(l)).join('\n')
  const sentences = splitSentences(bodyText)
  const pitfalls = sentences.filter(s => /注意|易错|误区|不能|不要|容易|错|例外|切记|区分|小心|陷阱|混淆/.test(s)).slice(0, 4)
  const points = sentences.filter(s => !pitfalls.includes(s)).slice(0, 6)
  const title = titleFromText(bodyText || raw)
  return { subject, subjectConfidence: audit.confidence, chapter, tips, tags, title, pitfalls, points, tables: tableGroups.map(parseMarkdownTableLines).filter(t => t.length >= 2), raw }
}

// V10.9.1：识别系统占位语，避免把占位提示当成有效 OCR 文本送往 AI
// OCR 把版式误判成 Markdown 表格时（例如“题号+题干一行、选项一行”），把表格行还原为可读文本行，避免题干被当成表格整段跳过
const OCR_TABLE_SEP_RE = /^:?-{2,}:?$/
function splitOcrTableRow(line) {
  let t = String(line || '').trim()
  if (!t.startsWith('|')) return []
  t = t.slice(1)
  if (t.endsWith('|')) t = t.slice(0, -1)
  const cells = []
  let cur = ''
  for (let i = 0; i < t.length; i++) {
    const ch = t[i]
    if (ch === '\\' && t[i + 1] === '|') { cur += '|'; i++; continue }
    if (ch === '|') { cells.push(cur.trim()); cur = ''; continue }
    cur += ch
  }
  cells.push(cur.trim())
  return cells
}
export function normalizeOcrText(s) {
  const lines = String(s || '').replace(/\r\n?/g, '\n').split('\n')
  const out = []
  let tableBuf = []
  const flushTable = () => {
    if (!tableBuf.length) return
    const rows = tableBuf.map(splitOcrTableRow)
    tableBuf = []
    for (const r of rows) {
      if (!r.length) continue
      if (r.every(c => !c || OCR_TABLE_SEP_RE.test(c))) continue
      const cells = r.filter(c => c && !/^列\d+$/.test(c))
      if (!cells.length) continue
      out.push(cells.join(' '))
    }
  }
  for (const raw of lines) {
    const l = raw.trim()
    if (!l) { flushTable(); continue }
    if (l.startsWith('|') && l.endsWith('|') && l.length > 1) { tableBuf.push(l); continue }
    flushTable()
    out.push(l)
  }
  flushTable()
  return out.join('\n').trim()
}

// 旧版 AI 把“OCR 为空/占位语”原样当成题目后，会把拒绝说明写回原题卡片；这些说明线也必须当作占位语清掉
const OCR_EMPTY_META_PATTERNS = [
  /^截图已保存[，,].*?(补充题干|重新\s*OCR)/i,
  /^旧版笔记图片已保留/i,
  /^开始记录题目或想法/,
  /^当前识别文本(?:仅|只)(?:为|包含|有)/,
  /^当前(?:OCR\s*)?识别(?:文本|结果)?(?:为空|缺失|为\s*[“"']?空)/i,
  /^OCR\s*(?:识别)?(?:内容|结果|文本)?(?:为空|缺失|失败|无内容|未识别)/i,
  /^(?:待补充|OCR\s*(?:识别)?(?:内容)?(?:缺失|失败|为空|未识别|待补充))$/i,
  /^未包含任何题干/,
  /^未识别到(?:题目|有效|任何)?文字/,
  /^(?:其中|文中|材料中?|截图中?)(?:并)?(?:没有|未包含|不包含|未提供)(?:任何)?(?:可识别的|有效的)?(?:题干|题目|选项|公式|数据|文字)/,
  /^因此无法(?:校正|还原|解析|生成|推断)/,
  /^无法(?:校正|还原|解析|生成|推断)(?:为|出)?(?:完整)?(?:的)?(?:题目|原题|题干)/,
  /^请(?:重新|再次)?(?:上传|拍摄|截图).{0,24}(?:截图|题目|图片)/,
  /^请(?:在|于)?原位置补充题干/,
  /^请重新上传清晰截图或补全题干文字后再进行整理/,
  /^（旧版笔记没有正文）/
]
const PLACEHOLDER_LINE_PATTERNS = [
  /^在这里整理核心知识点/,
  /^记录容易混淆的概念、适用条件或自己踩过的坑[。.]?$/,
  /^合上笔记，尝试用自己的话复述这道题的关键判断依据[。.]?$/,
  /^参考答案可在整理后补充/,
  /^整理后补充与本题相关的概念与规律[。.]?$/,
  /^AI 未返回核心知识点/,
  /^回顾与「.+」相关的定义、条件和典型例题[。.]?$/
]
export function isPlaceholderText(s) {
  const t = String(s || '').trim()
  if (!t) return true
  if (OCR_EMPTY_META_PATTERNS.some(re => re.test(t))) return true
  if (t.length > 300) return false
  return PLACEHOLDER_LINE_PATTERNS.some(re => re.test(t))
}
export function isQuestionPlaceholderText(s) {
  const t = String(s || '').trim()
  if (!t) return true
  if (OCR_EMPTY_META_PATTERNS.some(re => re.test(t))) return true
  if (t.length > 300) return false
  return /^（旧版笔记没有正文）/.test(t)
}
export function cleanQuestionText(s) {
  const lines = normalizeOcrText(s).split('\n')
  const kept = []
  for (const raw of lines) {
    const l = raw.trim()
    if (!l) continue
    if (isQuestionPlaceholderText(l)) continue
    kept.push(l)
  }
  return kept.join('\n').trim()
}
export function sanitizePromptText(s) {
  const lines = normalizeOcrText(s).split('\n')
  return lines.map(l => l.trim()).filter(l => l && !isPlaceholderText(l)).join('\n').trim()
}

export function structuredDocFromText(text, images = [], sourceTitle = '', opts = {}) {
  images = (Array.isArray(images) ? images : []).map(im => typeof im === 'string' ? { rel: im } : im)
    .filter(im => typeof im?.rel === 'string' && im.rel.trim())
  const qText = cleanQuestionText(text)
  const info = localStructure(qText)
  const contentType = opts.contentType === 'knowledge' ? 'knowledge' : (opts.contentType === 'question' ? 'question' : detectContentType(qText))
  const isKnowledge = contentType === 'knowledge'
  const questionParas = []
  if (qText) {
    for (const line of qText.split('\n')) {
      if (!line.trim()) continue
      questionParas.push(P(...inlineNodes(line.trim(), null, { autoChem: true })))
    }
  }
  if (!questionParas.length) questionParas.push(P(images.length ? (isKnowledge ? '截图已保存，但尚未识别到文字。可点击卡片上方「重新 OCR」或在此补充内容。' : '截图已保存，但尚未识别到题目文字。可点击卡片上方「重新 OCR」或在此补充题干。') : (isKnowledge ? '开始记录知识点…' : '开始记录题目或想法…')))
  const qAttrs = { images: images.map(im => ({ rel: im.rel, caption: im.caption || '' })), source: sourceTitle || '截图收集', subject: opts.subject || info.subject, chapter: info.chapter, contentType }
  const coreBody = []
  if (info.points.length) coreBody.push(UL(info.points.map(s => [P(...inlineNodes(s, null, { autoChem: true }))])))
  else coreBody.push(P('在这里整理核心知识点。选中文字可让右侧助手解释，或使用 / 命令插入表格、公式与画板。'))
  for (const tb of info.tables) coreBody.push(table(tb, true))
  const doc = {
    type: 'doc',
    content: [
      card('question', isKnowledge ? '原始知识点' : '原始题目', questionParas, qAttrs),
      card('core', '核心知识点', coreBody),
      card('pitfall', '易错提醒', info.pitfalls.length ? info.pitfalls.map(s => P(...inlineNodes(s, null, { autoChem: true }))) : [P('记录容易混淆的概念、适用条件或自己踩过的坑。')]),
      card('related', '关联知识', [P(...inlineNodes(info.tags.map(t => '#' + t).join('　'), null, { autoChem: true })), UL(info.tags.slice(0, 3).map(t => [P('回顾与「' + t + '」相关的定义、条件和典型例题。')]))]),
      card('quiz', '自测', [P(isKnowledge ? '合上笔记，尝试用自己的话复述这个知识点的定义、条件与适用场景。' : '合上笔记，尝试用自己的话复述这道题的关键判断依据。'), answerBlock(P('参考答案可在整理后补充，或点击卡片下方「生成同类题」进行巩固。'))])
    ]
  }
  return { doc, title: sourceTitle || info.title, subject: opts.subject || info.subject, chapter: info.chapter, subjectConfidence: info.subjectConfidence, tips: info.tips, tags: info.tags, contentType, plain: plainFromDoc(doc) }
}

// 旧版 v8 NoteItem -> v9 Note
export function migrateLegacyNote(old) {
  const content = []
  const text = old.text || ''
  const imageList = (old.images || []).map(rel => ({ rel, caption: '' }))
  const qParas = []
  for (const line of String(text).replace(/\r\n/g, '\n').split('\n')) {
    if (!line.trim()) continue
    if (line.trim().startsWith('|') && line.trim().endsWith('|')) continue
    qParas.push(P(...inlineNodes(line.trim(), null, { autoChem: true })))
  }
  if (!qParas.length) qParas.push(P(imageList.length ? '旧版笔记图片已保留，可在此补充题干。' : '（旧版笔记没有正文）'))
  content.push(card('question', '原始题目', qParas, { images: imageList, legacySource: old.source || 'V8 迁移' }))
  if (old.summary) content.push(card('core', '摘要', [P(...inlineNodes(old.summary, null, { autoChem: true }))]))
  const core = []
  const lines = s => String(s || '').replace(/\r\n/g, '\n').split('\n').map(x => x.trim()).filter(Boolean)
  const pts = lines(old.points)
  if (pts.length) core.push(UL(pts.map(s => [P(...inlineNodes(s, null, { autoChem: true }))])))
  const defs = lines(old.definitions)
  if (defs.length) core.push(UL(defs.map(s => [P(...inlineNodes(s, null, { autoChem: true }))])))
  const tbls = old.tables || []
  for (const tb of tbls) {
    const rows = parseMarkdownTableLines(String(tb).split('\n'))
    if (rows.length >= 2) core.push(table(rows, true))
  }
  if (core.length) content.push(card('core', '核心知识点', core))
  const pit = lines(old.pitfalls)
  if (pit.length) content.push(card('pitfall', '易错提醒', pit.map(s => P(...inlineNodes(s, null, { autoChem: true })))))
  if (old.diagram) content.push(card('note', '示意图 / 记忆图', [P(...inlineNodes(old.diagram, null, { autoChem: true }))]))
  const tags = String(old.tags || '').split(/[、,，\s]+/).filter(Boolean)
  if (tags.length) content.push(card('related', '关联知识', [P(...inlineNodes(tags.map(t => '#' + t).join('　'), null, { autoChem: true }))]))
  const now = localStamp()
  const doc = { type: 'doc', content }
  const plain = plainFromDoc(doc)
  return {
    id: old.id || uid('n'), title: old.title || '未命名笔记', subject: old.subject || guessSubject(text),
    folderId: null, tags, favorite: false, createdAt: old.createdAt || now, updatedAt: old.updatedAt || old.createdAt || now,
    deletedAt: null, doc, plain, wordCount: countChars(plain), preview: previewOf(plain, 76), source: 'v8',
    legacy: { text, summary: old.summary || '', points: old.points || '', definitions: old.definitions || '', pitfalls: old.pitfalls || '', diagram: old.diagram || '' }
  }
}

// Markdown 导出
export function docToMarkdown(doc, opts = {}) {
  const lines = []
  const inline = (node) => {
    if (!node) return ''
    if (node.type === 'text') {
      let s = node.text || ''
      const marks = node.marks || []
      if (marks.some(m => m.type === 'bold')) s = '**' + s + '**'
      if (marks.some(m => m.type === 'italic')) s = '*' + s + '*'
      if (marks.some(m => m.type === 'code')) s = '`' + s + '`'
      if (marks.some(m => m.type === 'highlight')) s = '==' + s + '=='
      if (marks.some(m => m.type === 'subscript')) s = '~' + s + '~'
      if (marks.some(m => m.type === 'superscript')) s = '^' + s + '^'
      return s
    }
    if (node.type === 'mathInline') return '$' + (node.attrs?.latex || '') + '$'
    if (node.type === 'hardBreak') return '  \n'
    if (node.type === 'image') return `![${node.attrs?.alt || '图片'}](${mediaMarkdown(node.attrs?.rel || node.attrs?.src || '')})`
    return ''
  }
  const mediaMarkdown = (rel) => rel ? rel.replace(/^assets\//, 'assets/') : ''
  const walk = (node, depth = 0) => {
    if (!node) return
    const pad = '  '.repeat(depth)
    switch (node.type) {
      case 'doc': (node.content || []).forEach(n => walk(n, 0)); break
      case 'heading': lines.push('', '#'.repeat(node.attrs?.level || 2) + ' ' + inlines(node)); lines.push(''); break
      case 'paragraph': lines.push(pad + inlines(node)); lines.push(''); break
      case 'text': break
      case 'bulletList': (node.content || []).forEach(li => walkListItem(li, depth, '- ')); lines.push(''); break
      case 'orderedList': (node.content || []).forEach((li, i) => walkListItem(li, depth, (i + 1) + '. ')); lines.push(''); break
      case 'blockquote': lines.push('> ' + inlines(node).replace(/\n/g, '\n> ')); lines.push(''); break
      case 'codeBlock': lines.push('```' + (node.attrs?.language || '')); lines.push((node.content || []).map(n => n.text || '').join('')); lines.push('```', ''); break
      case 'horizontalRule': lines.push('---', ''); break
      case 'mathBlock': lines.push('$$', node.attrs?.latex || '', '$$', ''); break
      case 'orbitalBlock': lines.push('**电子排布 · ' + (node.attrs?.subshell || '3d') + '^' + (node.attrs?.electrons ?? 0) + '^**', '', orbitalAscii(node.attrs?.subshell, node.attrs?.electrons), ''); break
      case 'table': {
        const rows = (node.content || []).map(tr => (tr.content || []).map(td => inlines(td).replace(/\|/g, '\\|').replace(/\n/g, ' ')))
        if (rows.length) {
          lines.push('| ' + rows[0].join(' | ') + ' |')
          lines.push('| ' + rows[0].map(() => '---').join(' | ') + ' |')
          rows.slice(1).forEach(r => lines.push('| ' + r.join(' | ') + ' |'))
          lines.push('')
        }
        break
      }
      case 'studyCard': {
        const kindLabels = { question: '原始题目', core: '核心知识点', pitfall: '易错提醒', related: '关联知识', quiz: '自测', note: '笔记', ai: 'AI 助手', summary: '总结' }
        const title = node.attrs?.title || kindLabels[node.attrs?.kind] || '内容卡片'
        lines.push('', '## ' + title, '')
        const imgs = node.attrs?.images || []
        for (const im of imgs) if (im.rel) lines.push(`![${im.caption || '题目截图'}](${im.rel})`, '')
        if (node.attrs?.annotationPages?.length) lines.push('> 本题包含手写批注，可在星月学习工作台中继续编辑。', '')
        ;(node.content || []).forEach(n => walk(n, 0))
        break
      }
      case 'answerBlock': lines.push('> **' + (node.attrs?.label || '参考答案') + '**', '>'); (node.content || []).forEach(n => { const before = lines.length; walk(n, 0); for (let i = before; i < lines.length; i++) if (lines[i]) lines[i] = '> ' + lines[i] }); lines.push(''); break
      case 'foldBlock': lines.push('<details>', '<summary>' + (node.attrs?.title || '展开查看') + '</summary>', ''); (node.content || []).forEach(n => walk(n, 0)); lines.push('', '</details>', ''); break
      case 'handwritingBlock': {
        const pages = node.attrs?.pages || []
        lines.push('> 手写推导（' + pages.length + ' 页，原始笔迹保存在学习工作台中，可继续编辑）', '')
        for (const pg of pages) if (pg.pngRel) lines.push(`![手写页](${pg.pngRel})`, '')
        break
      }
      case 'image': lines.push(`![${node.attrs?.alt || '图片'}](${node.attrs?.rel || node.attrs?.src || ''})`, ''); break
      default: (node.content || []).forEach(n => walk(n, depth))
    }
  }
  const inlines = (node) => {
    if (!node) return ''
    if (node.type === 'hardBreak') return '  \n'
    if (node.type === 'mathInline') return '$' + (node.attrs?.latex || '') + '$'
    if (node.type === 'image') return `![${node.attrs?.alt || '图片'}](${node.attrs?.rel || node.attrs?.src || ''})`
    if (node.type === 'text') return inline(node)
    return (node.content || []).map(inlines).join('')
  }
  const walkListItem = (li, depth, bullet) => {
    const blocks = li.content || []
    let first = true
    for (const b of blocks) {
      if (b.type === 'paragraph') { lines.push('  '.repeat(depth) + (first ? bullet : '  ') + inlines(b)); first = false }
      else if (b.type === 'bulletList' || b.type === 'orderedList') walk(b, depth + 1)
      else if (first) { lines.push('  '.repeat(depth) + bullet + inlines(b)); first = false }
    }
  }
  walk(doc)
  return lines.join('\n').replace(/\n{3,}/g, '\n\n').trim() + '\n'
}
// 旧笔记 / OCR 纯文本节点升级：把段落、标题、表格单元格里的裸公式、化学式与上下标转为可渲染的公式节点
const MATH_SKIP_CONTAINERS = new Set(['codeBlock', 'mathBlock', 'orbitalBlock', 'handwritingBlock'])
const MATH_INLINE_HOSTS = new Set(['paragraph', 'heading', 'tableCell', 'tableHeader'])
export function upgradeDocMath(doc) {
  let changed = false
  const source = doc && doc.type === 'doc' ? JSON.parse(JSON.stringify(doc)) : { type: 'doc', content: [] }
  const walk = (node) => {
    if (!node || typeof node !== 'object') return node
    if (MATH_SKIP_CONTAINERS.has(node.type)) return node
    if (MATH_INLINE_HOSTS.has(node.type) && Array.isArray(node.content)) {
      const next = []
      for (const ch of node.content) {
        if (!ch || ch.type !== 'text') { next.push(ch); continue }
        const marks = ch.marks || []
        if (marks.some(m => m && m.type === 'code')) { next.push(ch); continue }
        const text = ch.text || ''
        if (!text) { next.push(ch); continue }
        const parsed = inlineNodes(text, marks, { autoChem: true })
        const same = parsed.length === 1 && parsed[0].type === 'text' && parsed[0].text === text && JSON.stringify(parsed[0].marks || []) === JSON.stringify(marks)
        if (same) next.push(ch)
        else { changed = true; next.push(...parsed) }
      }
      node.content = next
      return node
    }
    if (Array.isArray(node.content)) node.content = node.content.map(walk)
    return node
  }
  walk(source)
  return { doc: source, changed }
}

function orbitalAscii(subshell, e) {
  const map = { s: 1, p: 3, d: 5, f: 7 }
  const n = map[(subshell || '3d').slice(-1)] || 5
  const boxes = Array.from({ length: n }, (_, i) => {
    const cap = 2 * n
    if (e >= 2 * i + 2) return '[↑↓]'
    if (e >= 2 * i + 1) return '[↑ ]'
    return '[  ]'
  })
  return (subshell || '3d') + (e ?? 0) + '  ' + boxes.join(' ')
}
