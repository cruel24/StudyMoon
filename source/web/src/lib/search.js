// V10.5-M Search 2.0：多关键词 AND 匹配 + 字段加权 + 标题/正文摘要。
// 纯函数，侧栏筛选、命令面板与浏览器 mock 共用同一套评分逻辑。
export function tokenizeQuery(query) {
  const raw = String(query || '').trim().toLowerCase()
  if (!raw) return []
  const tokens = raw.split(/[\s,，;；]+/).map(t => t.trim()).filter(Boolean)
  return [...new Set(tokens)].slice(0, 8)
}

function countOccurrences(hay, needle) {
  if (!needle || !hay) return 0
  let n = 0, i = 0
  while (true) {
    const p = hay.indexOf(needle, i)
    if (p < 0) break
    n++; i = p + needle.length
    if (n >= 20) break
  }
  return n
}

// 搜索摘要面向纯文本展示：去掉 $…$、\ce{}、\mathrm{}、上下标花括号等 LaTeX 标记，避免摘要出现源码噪音
export function plainifyMath(text) {
  return String(text || '')
    .replace(/\$\$?/g, '')
    .replace(/\\(?:ce|mathrm|text|mathbf|operatorname)\s*\{/g, '')
    .replace(/\^\{([^{}]*)\}/g, '$1')
    .replace(/_\{([^{}]*)\}/g, '$1')
    .replace(/\\frac\{([^{}]*)\}\{([^{}]*)\}/g, '$1/$2')
    .replace(/\\(?:to|rightarrow|longrightarrow)\b/g, '→')
    .replace(/\\(?:cdot|times)\b/g, (m) => (m.includes('cdot') ? '·' : '×'))
    .replace(/\\(?:left|right)\b/g, '')
    .replace(/\\[,;!\s]/g, ' ')
    .replace(/[{}]/g, '')
    .replace(/\s+/g, ' ')
    .trim()
}

export function buildSnippet(text, tokens, radius = 28) {
  const src = plainifyMath(text)
  if (!src) return ''
  const low = src.toLowerCase()
  let hit = -1, hitLen = 0
  for (const t of tokens) {
    const p = low.indexOf(t)
    if (p >= 0 && (hit < 0 || p < hit)) { hit = p; hitLen = t.length }
  }
  if (hit < 0) return src.length > radius * 2 ? src.slice(0, radius * 2) + '…' : src
  const st = Math.max(0, hit - radius)
  const en = Math.min(src.length, hit + hitLen + radius)
  return (st > 0 ? '…' : '') + src.slice(st, en) + (en < src.length ? '…' : '')
}

export function scoreNote(note, query) {
  if (!note) return null
  const tokens = Array.isArray(query) ? query : tokenizeQuery(query)
  if (!tokens.length) return null
  const title = String(note.title || '').toLowerCase()
  const plain = String(note.plain || note.preview || '').toLowerCase()
  const tags = (note.tags || []).map(t => String(t).toLowerCase())
  const tagStr = tags.join(' ')
  const subject = String(note.subject || '').toLowerCase()
  const all = title + '\n' + plain + '\n' + tagStr + '\n' + subject
  let score = 0
  for (const t of tokens) {
    const inTitle = countOccurrences(title, t)
    const inTags = countOccurrences(tagStr, t)
    const inSubject = countOccurrences(subject, t)
    const inBody = countOccurrences(plain, t)
    if (!inTitle && !inTags && !inSubject && !inBody) return null
    score += Math.min(inTitle, 6) * 14
    score += Math.min(inTags, 4) * 9
    score += Math.min(inSubject, 3) * 6
    score += Math.min(inBody, 12) * 2
    if (tagStr === t) score += 8
    if (subject === t) score += 6
  }
  const phrase = tokens.join(' ')
  if (tokens.length > 1) {
    if (title.includes(phrase)) score += 20
    if (plain.includes(phrase)) score += 8
  }
  const src = String(note.plain || note.title || '')
  const snippet = buildSnippet(src, tokens)
  const matched = tokens.filter(t => all.includes(t))
  return { score, snippet, matched }
}

export function rankNotes(notes, query, limit = 50) {
  const tokens = tokenizeQuery(query)
  if (!tokens.length) return []
  const out = []
  for (const note of notes || []) {
    if (!note || note.deletedAt) continue
    const r = scoreNote(note, tokens)
    if (r) out.push({ note, score: r.score, snippet: r.snippet, matched: r.matched })
  }
  out.sort((a, b) => b.score - a.score || String(b.note.updatedAt || '').localeCompare(String(a.note.updatedAt || '')))
  return out.slice(0, limit)
}

export function searchResultList(notes, query, limit = 20) {
  return rankNotes(notes, query, limit).map(({ note, score, snippet }) => ({
    id: note.id, title: note.title || '未命名笔记', subject: note.subject || '',
    snippet, updatedAt: note.updatedAt || '', score
  }))
}
