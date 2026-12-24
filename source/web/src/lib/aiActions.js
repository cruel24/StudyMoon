// V11.3.3 星月助手「学习操作」能力：
// 1) 纯本地意图解析（不依赖 Vue / 宿主，可直接用 Node 做回归测试）
// 2) 已做题目检索与专题档案 / 做题统计 / 今日复习清单的数据整理
// 3) 所有写操作（创建/更新笔记、打开资料）由 store.js 执行，便于统一持久化与回滚

function uniqueList(arr = []) {
  const out = []
  const seen = new Set()
  for (const raw of arr) {
    const s = String(raw == null ? '' : raw).trim()
    if (!s) continue
    const k = s.toLowerCase()
    if (seen.has(k)) continue
    seen.add(k)
    out.push(s)
  }
  return out
}

function compact(s) {
  return String(s == null ? '' : s)
    .toLowerCase()
    .replace(/[\s\u3000]+/g, '')
    .replace(/[，。、；：！？,.!?;:'"“”‘’（）()【】\[\]《》<>「」『』]/g, '')
}

export function matchTopic(text, topic) {
  const t = String(text == null ? '' : text).toLowerCase()
  const k = String(topic == null ? '' : topic).trim().toLowerCase()
  if (!t || !k) return false
  if (t.includes(k)) return true
  const nt = compact(t)
  const nk = compact(k)
  if (nk && nt.includes(nk)) return true
  const parts = k.split(/[\s\u3000]+/).filter(Boolean)
  return parts.length > 1 && parts.every(p => t.includes(p))
}

function extractQuoted(text) {
  const out = []
  const re = /[「『“"《]([^」』”"》]{1,60})[」』”"》]/g
  let m
  while ((m = re.exec(String(text || '')))) out.push(m[1])
  return out
}

function splitConjunctions(text) {
  let parts = [String(text || '').trim()]
  for (const sep of ['以及', '还有', '和', '与', '及', '跟']) {
    const next = []
    for (const p of parts) {
      if (!p) continue
      if (!p.includes(sep)) { next.push(p); continue }
      const pieces = p.split(sep).map(x => x.trim())
      // 只在连接词两侧都有实际内容时才拆，避免把「饱和」「干涉」等词拆坏
      if (pieces.length > 1 && pieces.every(x => x.length >= 2)) next.push(...pieces)
      else next.push(p)
    }
    parts = next
  }
  return parts
}

export function splitTopics(text) {
  const raw = String(text == null ? '' : text).trim()
  if (!raw) return []
  const parts = raw.split(/[、，,；;\/|]+/).map(x => x.trim()).filter(Boolean)
  return uniqueList(parts.flatMap(splitConjunctions)).filter(x => x.length >= 1 && x.length <= 30)
}

function cleanTopicTrail(s) {
  let cur = String(s == null ? '' : s).trim()
  const trimTokens = ['的题目', '的题', '题目', '错题', '档案', '合集', '题集', '内容', '部分', '相关', '有关', '做过的', '做过', '已做的', '已做', '题目', '题']
  let changed = true
  let guard = 0
  while (changed && guard++ < 8) {
    changed = false
    for (const token of trimTokens) {
      if (cur.endsWith(token) && cur.length > token.length) {
        cur = cur.slice(0, -token.length).trim()
        changed = true
      }
    }
    if (cur.endsWith('的') && cur.length > 1) {
      cur = cur.slice(0, -1).trim()
      changed = true
    }
  }
  return cur
}

function cleanTopic(raw) {
  let s = String(raw == null ? '' : raw).trim()
  s = s.replace(/^[\s"'“”‘’「」『』《》【】()（）]+|[\s"'“”‘’「」『』《》【】()（）]+$/g, '')
  s = s.replace(/^(?:关于|有关|针对|对于|做过的|已做的|做错的|错题里的|我的|我做的|所有|全部)+/g, '')
  s = cleanTopicTrail(s)
  s = s.replace(/^(?:关于|有关|针对|对于|做过的|已做的|做错的|我的|所有|全部)+/g, '')
  s = s.replace(/^[\s"'“”‘’「」『』《》【】()（）]+|[\s"'“”‘’「」『』《》【】()（）]+$/g, '')
  return s.trim().slice(0, 30)
}

function cleanTopicList(list) {
  return uniqueList(list.map(cleanTopic).filter(x => x && x.length <= 30)).slice(0, 8)
}

const ARCHIVE_NOTE_RE = /(专题档案|错题档案|错题本|专题集|合集|题集|档案)/
const ARCHIVE_VERB_RE = /(单独整理|单独弄|单独建|单独做|单独归|单独放|单独收|整理成|整理为|整理|生成|创建|建立|建个|建一个|建一份|建个档案|弄成|弄一个|弄个|弄一份|做成|做一个|做个|做一份|归档|汇总|收集|归到|放进|放到|收进)/
const ACTION_VERB_SCAN_RE = /(单独整理|单独弄|单独建|单独做|单独归|单独放|单独收|整理成|整理为|整理|生成|创建|建立|建个|建一个|建一份|弄成|弄一个|弄个|弄一份|做成|做一个|做个|做一份|归档|汇总|收集|归到|放进|放到|收进)/g

export function extractArchiveTopics(question) {
  const q = String(question || '').trim()
  if (!q) return []
  const quoted = extractQuoted(q)
  if (quoted.length) return cleanTopicList(quoted.flatMap(splitTopics))
  let body = q.replace(/[？?。！!]+$/g, ' ').replace(/[？?。！!]/g, ' ').trim()
  body = body.replace(/(?:吧|谢谢|好吗|可以吗|行吗|一下)$/g, '').trim()
  // 找到最后一个动作词，截断其后「单独弄一个档案」之类的指令尾巴；开头就是动作词（整理单缝…）时不截断
  let m
  let cutIdx = -1
  ACTION_VERB_SCAN_RE.lastIndex = 0
  while ((m = ACTION_VERB_SCAN_RE.exec(body))) {
    if (m.index > 0) cutIdx = m.index
  }
  if (cutIdx > 0) body = body.slice(0, cutIdx)
  body = body.replace(/(?:请|帮我|帮忙|麻烦)+$/g, '').replace(/^(?:请|麻烦)+/g, '').trim()
  let prev = ''
  let guard = 0
  while (prev !== body && guard++ < 10) {
    prev = body
    body = body.replace(
      /^(?:请你?|麻烦你?|帮我|帮忙|我想|我要|想|请)?(?:把|将|给|为|针对|关于|有关|就|对|整理|汇总|归|收集|收录|建|创建|建立|生成|帮我|给我)?(?:我|我的)?(?:已经?做过的题|已经?做过的|做过|做过的题|做过的|已做的|完成过的|完成的|做对的|做错的|错题|所有|全部|相关的?|有关的?|的)*/,
      ''
    ).trim()
  }
  body = body.replace(/(?:成|为|进|到|入)?(?:专题|错题)?(?:档案|合集|题集).*$/g, '').trim()
  let cleaned = cleanTopicTrail(body)
  const parts = splitTopics(cleaned)
  return cleanTopicList(parts)
}

function stripStatsCues(q) {
  const cues = [
    '做题情况统计', '答题情况统计', '学习情况统计',
    '一共做了多少道题', '总共做了多少道题', '一共做了多少题', '总共做了多少题',
    '做了多少道题', '做了多少题', '做了几道题', '做了几题', '做了哪些题', '做过哪些题',
    '做过哪些', '做了哪些', '做了多少道', '做了多少', '做错了几道题', '做错了几道', '做错多少',
    '错了几道题', '错了几道', '错题有多少道', '错题有多少', '有多少错题', '错题多少',
    '做对了几道题', '做对了几道', '做对多少', '做错了哪些题', '做错了哪些', '错了哪些题', '错了哪些',
    '哪些题做错了', '哪些题做错', '做错的题有哪些', '错题有哪些', '有哪些错题',
    '做题统计', '答题统计', '做题情况', '答题情况',
    '学习统计', '正确率', '完成情况', '进度怎么样', '进度如何', '做得怎么样', '完成多少', '多少道题'
  ]
  let s = String(q || '').replace(/[？?。！!]/g, ' ')
  for (const cue of cues) s = s.split(cue).join(' ')
  s = s.replace(/(?:请问|请|帮我|帮忙|看看|看一下|查一下|统计一下|说说|告诉我|我的|我现在|我们|我)/g, ' ')
  return s.trim()
}

export function extractStatsTopics(question) {
  const q = String(question || '').trim()
  if (!q) return []
  const quoted = extractQuoted(q)
  if (quoted.length) return cleanTopicList(quoted.flatMap(splitTopics))
  const body = stripStatsCues(q)
  if (!body) return []
  const parts = splitTopics(body).map(p => {
    let s = p.trim()
    s = s.replace(/^(?:关于|有关|针对|对于|我的|我|总体|整体|全部|统计|的)+/g, '').replace(/(?:我|总体|整体|全部|统计|的)+$/g, '')
    s = s.replace(/(?:的题目|的题|题目|题|内容|部分|方面|相关|里面|里|多少|几道|几题|吗|呢|啊|呀|吧)+$/g, '')
    s = s.replace(/^的+/g, '')
    return cleanTopic(s)
  }).filter(Boolean)
  return cleanTopicList(parts.filter(x => !/^(?:我|多少|几道|几题|题目|题|统计|情况|结果|的)$/.test(x)))
}

export function extractOpenTopics(question) {
  const q = String(question || '').trim()
  if (!q) return []
  const quoted = extractQuoted(q)
  if (quoted.length) return cleanTopicList(quoted.flatMap(splitTopics))
  let body = q.replace(/[？?。！!]/g, ' ')
  body = body.replace(/(?:帮我|帮忙|请|请你|麻烦|打开|跳到|切换到|看看|看一下|查看|找出|找到|显示|我的|这个|那个|一下|吧|谢谢|相关的?|专题|错题|档案|笔记|资料)/g, ' ')
  body = body.replace(/^(?:的|里|中|里面)+/g, '').replace(/(?:的|里|中|里面)+$/g, '').trim()
  if (!body) return []
  const parts = splitTopics(body).map(p => cleanTopic(p.replace(/^(?:的|里|中|里面)+/g, '').replace(/(?:的|里|中|里面)+$/g, '')))
  return cleanTopicList(parts)
}

export function parseAiIntent(question) {
  const q = String(question || '').trim()
  if (!q || q.length > 400) return null

  // 0) 直接打开错题本 / 复习页面
  if (/(打开|去|进入|切换到).{0,6}(错题本|错题复习)/.test(q)) return { type: 'open_view', view: 'mistakes', raw: q }
  if (/^(打开|去|进入|开始|切换到).{0,6}(复习模式|复习页面|错题复习)/.test(q)) return { type: 'open_view', view: 'review', raw: q }

  // 1) 今日复习清单 / 复习计划
  const planNoun = /(复习计划|复习清单|今日计划|学习计划|今日复习|今天复习)/.test(q)
  const planVerb = /(帮我|帮忙|生成|做|列|安排|制定|给|来一个|来份|今日|今天|该复习什么)/.test(q)
  if ((planNoun && planVerb) || /(今天|今日).{0,8}(该)?复习什么/.test(q)) {
    if (!/(什么是|解释|讲讲|怎么理解)/.test(q)) return { type: 'review_plan', raw: q }
  }

  // 2) 打开 / 查找已有档案、笔记、资料（放在创建之前，避免「打开我的档案」被当成创建）
  const openCue = /(打开|跳到|切换到|看看|查看|找出|找到|显示)/.test(q)
  const openNoun = /(档案|笔记|资料)/.test(q)
  const createCue = /(建|创建|建立|生成|弄|整理|归|收|汇总|打包|单独)/.test(q)
  if (openCue && openNoun && !/(建|创建|建立|生成|整理成|汇总成)/.test(q)) {
    const target = /资料/.test(q) && !/(档案|笔记)/.test(q) ? 'doc' : (/档案/.test(q) ? 'archive' : 'note')
    return { type: 'open', keywords: extractOpenTopics(q), target, raw: q }
  }

  // 3) 专题档案 / 错题档案
  if (ARCHIVE_NOTE_RE.test(q) && (ARCHIVE_VERB_RE.test(q) || createCue)) {
    const topics = extractArchiveTopics(q)
    let scope = 'auto'
    if (/(错题|做错|答错|错的)/.test(q)) scope = 'wrong'
    else if (/(没做|未做|还没做|未答)/.test(q)) scope = 'undone'
    else if (/(做过|已做|答过|完成过|做对的|做错的)/.test(q)) scope = 'done'
    else if (/(全部|所有|每道|所有题|全部题)/.test(q)) scope = 'all'
    return { type: 'create_archive', topics, scope, raw: q }
  }

  // 4) 做题统计
  const statsCue = /(做了多少|做了几道|做了几题|做了哪些|做过哪些|做题统计|答题统计|做题情况|答题情况|学习统计|正确率|进度怎么样|进度如何|完成情况|错题有多少|有多少错题|错了几道|做错了几道|做对了几道|完成多少|做得怎么样|做了哪些题|做错了哪些|错了哪些|哪些题做错|做错的题有哪些|错题有哪些|有哪些错题)/.test(q)
  if (statsCue) {
    const topics = extractStatsTopics(q)
    const focus = /(错题|做错|答错|错了|错的)/.test(q) ? 'wrong' : 'all'
    return { type: 'stats', topics, focus, raw: q }
  }

  return null
}

function questionRecord(doc, block, topics) {
  const opts = Array.isArray(block.options) ? block.options : []
  const hay = [
    doc.title, doc.filename, block.title, block.chapter, block.subject, block.text,
    ...opts.map(o => o && o.text ? `${o.key || ''} ${o.text}` : '')
  ].filter(Boolean).join('\n')
  const matchedTopics = topics.filter(t => matchTopic(hay, t))
  const p = doc.progress && doc.progress[block.id] ? doc.progress[block.id] : null
  const done = !!(p && (p.done || p.at || p.gradedBy || (p.myAnswer != null && String(p.myAnswer).trim()) || p.grade))
  return {
    key: `d:${doc.id}:${block.id}`,
    sourceType: 'doc',
    docId: doc.id,
    docTitle: doc.title || doc.filename || '未命名资料',
    blockId: block.id,
    num: block.num || 0,
    title: block.title || (block.num ? `第${block.num}题` : '题目'),
    text: block.text || '',
    options: opts,
    answer: block.answer || '',
    correctAnswer: block.answer || '',
    analysis: block.analysis || '',
    myAnswer: p && p.myAnswer != null ? String(p.myAnswer) : '',
    grade: p && p.grade ? p.grade : '',
    correct: p && typeof p.correct === 'boolean' ? p.correct : null,
    done,
    at: (p && p.at) || 0,
    page: block.page || 1,
    subject: block.subject || doc.subject || '',
    chapter: block.chapter || '',
    matchedTopics,
    hay
  }
}

function mistakeRecord(m, topics) {
  const hay = [m.title, m.subject, m.chapter, m.question, m.myAnswer, m.correctAnswer, m.reason].filter(Boolean).join('\n')
  const matchedTopics = topics.filter(t => matchTopic(hay, t))
  return {
    key: `m:${m.id}`,
    sourceType: 'mistake',
    mistakeId: m.id,
    docId: m.sourceDocId || '',
    docTitle: m.sourceTitle || '错题本',
    blockId: m.sourceBlockId || '',
    num: m.sourceBlockNum || 0,
    title: m.title || '错题',
    text: m.question || m.title || '',
    options: [],
    answer: m.correctAnswer || '',
    analysis: m.reason || '',
    reason: m.reason || '',
    myAnswer: m.myAnswer || '',
    grade: 'wrong',
    correct: false,
    done: true,
    at: Date.parse(String(m.updatedAt || m.createdAt || '').replace(' ', 'T')) || 0,
    page: m.sourcePage || 0,
    subject: m.subject || '',
    chapter: m.chapter || '',
    matchedTopics,
    hay,
    scope: 'mistake'
  }
}

function dedupeKeyForMerge(item) {
  const t = compact(item.text || item.title || '').slice(0, 48)
  return t ? `q:${t}` : item.key
}

export function collectArchiveItems({ documents = [], mistakes = [], topics = [], scope = 'auto' } = {}) {
  const topicList = uniqueList(topics)
  const hasFilter = topicList.length > 0
  const items = []
  const seen = new Set()
  for (const doc of (documents || [])) {
    if (!doc || doc.deletedAt) continue
    for (const block of (doc.blocks || [])) {
      if (!block || block.type !== 'question') continue
      const rec = questionRecord(doc, block, topicList)
      if (hasFilter && !rec.matchedTopics.length) continue
      if (scope === 'done' && !rec.done) continue
      if (scope === 'wrong' && !(rec.done && rec.grade === 'wrong')) continue
      if (scope === 'undone' && rec.done) continue
      if (seen.has(rec.key)) continue
      seen.add(rec.key)
      items.push(rec)
    }
  }
  if (scope === 'wrong') {
    const bySource = new Map()
    const byQuestion = new Map()
    for (const it of items) {
      if (it.docId && it.blockId) bySource.set(`${it.docId}::${it.blockId}`, it)
      byQuestion.set(dedupeKeyForMerge(it), it)
    }
    for (const m of (mistakes || [])) {
      if (!m || m.deletedAt) continue
      const rec = mistakeRecord(m, topicList)
      if (hasFilter && !rec.matchedTopics.length) continue
      const srcKey = rec.docId && rec.blockId ? `${rec.docId}::${rec.blockId}` : ''
      const hit = (srcKey && bySource.get(srcKey)) || byQuestion.get(dedupeKeyForMerge(rec))
      if (hit) {
        if (!hit.reason) hit.reason = rec.reason
        if (!hit.answer) hit.answer = rec.answer
        if (!hit.myAnswer) hit.myAnswer = rec.myAnswer
        if (!hit.analysis) hit.analysis = rec.analysis
        hit.mistakeId = rec.mistakeId
        continue
      }
      if (seen.has(rec.key)) continue
      seen.add(rec.key)
      items.push(rec)
    }
  }
  return items
}

export function collectArchiveSuggestions(documents = [], limit = 6) {
  const counts = new Map()
  let doneCount = 0
  const docTitles = new Set()
  for (const doc of (documents || [])) {
    if (!doc || doc.deletedAt) continue
    for (const block of (doc.blocks || [])) {
      if (!block || block.type !== 'question') continue
      const p = doc.progress && doc.progress[block.id] ? doc.progress[block.id] : null
      const done = !!(p && (p.done || p.at || p.gradedBy || (p.myAnswer != null && String(p.myAnswer).trim()) || p.grade))
      if (!done) continue
      doneCount++
      docTitles.add(doc.title || doc.filename || '未命名资料')
      const label = String(block.chapter || block.subject || doc.subject || doc.autoSubject || '').trim()
      if (label) counts.set(label, (counts.get(label) || 0) + 1)
    }
  }
  const chapters = [...counts.entries()].map(([name, count]) => ({ name, count })).sort((a, b) => b.count - a.count || a.name.localeCompare(b.name, 'zh-CN')).slice(0, limit)
  return { doneCount, chapters, docTitles: [...docTitles].slice(0, 5) }
}

export function groupArchiveItems(items = [], topics = []) {
  const topicList = uniqueList(topics)
  const groups = topicList.map(topic => ({ topic, items: [] }))
  const other = { topic: '其他匹配', items: [] }
  for (const item of items) {
    const hit = topicList.find(t => (item.matchedTopics || []).some(x => x.toLowerCase() === t.toLowerCase()))
    if (hit) groups.find(g => g.topic === hit).items.push(item)
    else other.items.push(item)
  }
  return [...groups.filter(g => g.items.length), ...(other.items.length ? [other] : [])]
}

export function formatQuestionStatus(item) {
  if (!item) return '未知'
  if (item.sourceType === 'mistake' || item.scope === 'mistake' || item.grade === 'wrong') return '答错'
  if (item.grade === 'correct') return '答对'
  if (item.grade === 'reference') return '已作答 · 待自评'
  if (item.done) return '已作答'
  return '未作答'
}

export function shortItemTitle(item) {
  const raw = String((item && item.title) || '').trim()
  const stripped = raw.replace(/^第?\s*\d+\s*题?\s*[·.、:：-]?\s*/, '').trim()
  return (stripped || raw || '题目').slice(0, 34)
}

export function previewText(text, max = 46) {
  const s = String(text == null ? '' : text).replace(/\s+/g, ' ').trim()
  return s.length > max ? s.slice(0, max) + '…' : s
}

function clip(text, max) {
  const s = String(text == null ? '' : text).trim()
  if (!max || s.length <= max) return s
  return s.slice(0, max) + '\n…（内容较长，已截断，可回来源资料查看完整原文）'
}

export function scopeLabelOf(scope) {
  return ({ done: '已做题目', wrong: '错题', undone: '未做题目', all: '资料中的题目', auto: '已做题目' })[scope] || '题目'
}

export function buildArchiveNoteMarkdown({ title, topics = [], groups = [], scope = 'done', dateLabel = '', supplement = false, supplementItems = [] } = {}) {
  const lines = []
  const total = groups.reduce((n, g) => n + (g.items || []).length, 0)
  if (!supplement) {
    lines.push(`# ${title || '专题档案'}`)
    lines.push(`收录范围：${scopeLabelOf(scope)} · 共 ${total} 道题`)
    lines.push(`关键词：${topics.join('、')}`)
    lines.push(`生成时间：${dateLabel}（星月助手根据你的作答记录自动汇总，可继续手动编辑补充）`)
    lines.push('')
  } else {
    lines.push(`## 补充收录｜${dateLabel}`)
    lines.push(`本次新增 ${supplementItems.length} 道题，原有档案正文与你的手动修改保持不变。`)
    lines.push('')
  }
  const list = supplement ? groups.filter(g => (g.items || []).length) : groups
  for (const group of list) {
    if (!group || !group.items || !group.items.length) continue
    lines.push(`### ${group.topic}（${group.items.length} 道）`)
    for (const item of group.items) {
      const numLabel = item.sourceType === 'mistake' ? (item.title || '错题') : (`第${item.num || '?'}题 · ${shortItemTitle(item)}`)
      lines.push(`**${numLabel}**`)
      const sourceBits = [`来源：${item.docTitle || '错题本'}`]
      if (item.page) sourceBits.push(`第 ${item.page} 页`)
      if (item.chapter) sourceBits.push(item.chapter)
      lines.push(sourceBits.join(' · '))
      lines.push(`【作答情况】${formatQuestionStatus(item)}${item.myAnswer ? ` · 我的答案：${clip(item.myAnswer, 200)}` : ''}${item.answer ? ` · 参考答案：${clip(item.answer, 200)}` : ''}`)
      lines.push(`【题干】${clip(item.text, 4000)}`)
      if (item.options && item.options.length) {
        for (const o of item.options) {
          if (!o) continue
          lines.push(`${o.key ? o.key + '. ' : ''}${clip(o.text, 800)}`)
        }
      }
      if (item.analysis) lines.push(`【${item.sourceType === 'mistake' ? '错因 / 解析' : '解析'}】${clip(item.analysis, 3000)}`)
      lines.push('')
    }
  }
  if (supplement) { /* 仅追加内容 */ }
  return lines.join('\n').trim()
}

function statusCounts(groups) {
  const counts = { correct: 0, wrong: 0, reference: 0, other: 0, undone: 0 }
  for (const g of groups) for (const it of (g.items || [])) {
    const st = formatQuestionStatus(it)
    if (st === '答对') counts.correct++
    else if (st === '答错') counts.wrong++
    else if (st.includes('待自评')) counts.reference++
    else if (st === '未作答') counts.undone++
    else counts.other++
  }
  return counts
}

export function buildArchiveReplyMarkdown({ title, topics = [], groups = [], scope = 'done', existing = false, updated = 0, dateLabel = '' } = {}) {
  const total = groups.reduce((n, g) => n + (g.items || []).length, 0)
  const subjects = uniqueList(groups.flatMap(g => (g.items || []).map(it => it.subject || '')).filter(Boolean)).slice(0, 4)
  const counts = statusCounts(groups)
  const head = existing
    ? (updated > 0 ? `已更新专题档案《${title}》` : `专题档案《${title}》已经存在`)
    : `已生成专题档案《${title}》`
  const lines = [`### ${head}`]
  lines.push(`- 收录范围：${scopeLabelOf(scope)} · 共 ${total} 道题`)
  lines.push(`- 关键词：${groups.map(g => `${g.topic}（${g.items.length} 道）`).join('、') || topics.join('、')}`)
  if (subjects.length) lines.push(`- 学科：${subjects.join('、')}`)
  if (counts.wrong || counts.correct || counts.reference) {
    lines.push(`- 作答情况：答对 ${counts.correct} · 答错 ${counts.wrong} · 待自评 ${counts.reference}${counts.other ? ` · 其他已答 ${counts.other}` : ''}`)
  }
  lines.push(`- 已自动打上标签：#专题档案 ${topics.map(t => '#' + t).join(' ')}`)
  if (existing && updated > 0) lines.push(`- 本次补充 ${updated} 道新题，原档案正文与手动修改保持不变`)
  if (existing && updated === 0) lines.push('- 当前匹配的题目都已在档案中，没有重复追加')
  lines.push('', '**档案目录**')
  let shown = 0
  const cap = 12
  for (const g of groups) {
    for (const it of (g.items || [])) {
      if (shown >= cap) break
      const label = it.sourceType === 'mistake' ? (it.title || '错题') : `第${it.num || '?'}题 ${shortItemTitle(it)}`
      lines.push(`- ${g.topic} · ${label}（${formatQuestionStatus(it)}）`)
      shown++
    }
  }
  if (total > cap) lines.push(`- 其余 ${total - cap} 道题也已收入档案正文`)
  lines.push('', existing ? '已为你打开这篇档案；也可以点下方「打开档案」或左侧「#专题档案」标签查看。' : `档案生成于 ${dateLabel}，已自动为你打开；也可以点下方「打开档案」或左侧「#专题档案」标签查看。`)
  return lines.join('\n')
}

// ---------- 做题统计 ----------
export function computeStudyStats({ documents = [], mistakes = [], topics = [], now = Date.now() } = {}) {
  const topicList = uniqueList(topics)
  const hasFilter = topicList.length > 0
  const overall = { total: 0, done: 0, correct: 0, wrong: 0, reference: 0, otherDone: 0 }
  const topicAgg = topicList.map(topic => ({ topic, total: 0, done: 0, correct: 0, wrong: 0, reference: 0, otherDone: 0, items: [] }))
  const bySubject = new Map()
  const matchedDocs = []
  const matchedDocSeen = new Set()
  const allQuestions = []
  const questions = []
  for (const doc of (documents || [])) {
    if (!doc || doc.deletedAt) continue
    for (const block of (doc.blocks || [])) {
      if (!block || block.type !== 'question') continue
      const rec = questionRecord(doc, block, topicList)
      allQuestions.push(rec)
      if (hasFilter && !rec.matchedTopics.length) continue
      questions.push(rec)
      overall.total++
      if (rec.done) overall.done++
      let bucket = 'otherDone'
      if (rec.grade === 'correct') { overall.correct++; bucket = 'correct' }
      else if (rec.grade === 'wrong') { overall.wrong++; bucket = 'wrong' }
      else if (rec.grade === 'reference') { overall.reference++; bucket = 'reference' }
      else if (!rec.done) bucket = ''
      if (bucket === 'otherDone') overall.otherDone++
      const subj = rec.subject || '未分类'
      if (!bySubject.has(subj)) bySubject.set(subj, { subject: subj, total: 0, done: 0 })
      const sb = bySubject.get(subj); sb.total++; if (rec.done) sb.done++
      for (const agg of topicAgg) {
        if (!rec.matchedTopics.some(t => t.toLowerCase() === agg.topic.toLowerCase())) continue
        agg.total++; agg.items.push(rec)
        if (rec.done) agg.done++
        if (rec.grade === 'correct') agg.correct++
        else if (rec.grade === 'wrong') agg.wrong++
        else if (rec.grade === 'reference') agg.reference++
        else if (rec.done) agg.otherDone++
      }
      if (rec.done && !matchedDocSeen.has(doc.id)) {
        matchedDocSeen.add(doc.id)
        if (matchedDocs.length < 3) matchedDocs.push({ docId: doc.id, title: rec.docTitle, page: rec.page, blockId: rec.blockId })
      }
    }
  }
  const activeMistakes = (mistakes || []).filter(m => m && !m.deletedAt && !m.suspended)
  const dueCount = activeMistakes.filter(m => (m.dueAt || 0) <= now).length
  let matchedMistakes = activeMistakes
  if (hasFilter) {
    matchedMistakes = activeMistakes.filter(m => topicList.some(t => matchTopic([m.title, m.question, m.subject, m.chapter, m.reason].filter(Boolean).join('\n'), t)))
    for (const m of matchedMistakes) {
      const mrec = mistakeRecord(m, topicList)
      for (const agg of topicAgg) {
        if (!mrec.matchedTopics.some(t => t.toLowerCase() === agg.topic.toLowerCase())) continue
        const dup = agg.items.some(it => {
          if (it.sourceType === 'doc') {
            if (m.sourceBlockId && it.blockId === m.sourceBlockId && (!m.sourceDocId || it.docId === m.sourceDocId)) return true
            return false
          }
          return it.mistakeId && it.mistakeId === m.id
        })
        if (!dup) agg.items.push(mrec)
      }
    }
  }
  for (const agg of topicAgg) {
    agg.items.sort((a, b) => (a.sourceType === 'mistake' ? 0 : 1) - (b.sourceType === 'mistake' ? 0 : 1) || (b.at || 0) - (a.at || 0))
  }
  return {
    overall,
    topics: topicAgg,
    bySubject: [...bySubject.values()].sort((a, b) => b.total - a.total || a.subject.localeCompare(b.subject, 'zh-CN')),
    totalQuestionsInDocs: allQuestions.length,
    matchedQuestions: questions,
    matchedDocs,
    hasTopicFilter: hasFilter,
    mistakes: {
      total: activeMistakes.length,
      due: dueCount,
      matched: matchedMistakes.length,
      matchedItems: matchedMistakes.slice(0, 6).map(m => ({ id: m.id, title: m.title || '', subject: m.subject || '', chapter: m.chapter || '', due: (m.dueAt || 0) <= now }))
    }
  }
}

function formatAggLine(agg) {
  const pending = Math.max(0, agg.done - agg.correct - agg.wrong - agg.reference)
  return `共 ${agg.total} 道，已作答 ${agg.done} 道（答对 ${agg.correct} / 答错 ${agg.wrong} / 待自评 ${agg.reference}${pending ? ` / 其他 ${pending}` : ''}）`
}

export function buildStudyStatsMarkdown(stats, topics = [], opts = {}) {
  const topicList = uniqueList(topics)
  const o = stats.overall
  const focus = opts.focus || 'all'
  const lines = []
  if (!topicList.length) {
    lines.push(focus === 'wrong' ? '### 错题统计' : '### 做题统计')
    if (stats.totalQuestionsInDocs === 0 && stats.mistakes.total === 0) {
      lines.push('- 资料库中还没有可统计的题目，先导入资料或整理题目吧。')
    } else {
      const pct = o.total ? Math.round(o.done / o.total * 100) : 0
      lines.push(`- 资料题目：共 ${o.total} 道 · 已作答 ${o.done} 道（${pct}%）· 未作答 ${Math.max(0, o.total - o.done)} 道`)
      lines.push(`- 作答结果：答对 ${o.correct} · 答错 ${o.wrong} · 待自评 ${o.reference}${o.otherDone ? ` · 其他已答 ${o.otherDone}` : ''}`)
      const graded = o.correct + o.wrong
      lines.push(graded > 0 ? `- 已判分正确率：${Math.round(o.correct / graded * 100)}%（${o.correct}/${graded}）` : '- 已判分正确率：暂无自动判分记录')
      lines.push(`- 错题本：共 ${stats.mistakes.total} 道 · 今日待复习 ${stats.mistakes.due} 道`)
      const wrongItems = (stats.matchedQuestions || []).filter(it => it.grade === 'wrong')
      if (focus === 'wrong') {
        const seenQ = new Set()
        const rows = []
        for (const it of wrongItems) {
          const key = String(it.blockId || `${it.docId}:${it.num}`)
          if (seenQ.has(key)) continue
          seenQ.add(key)
          rows.push(`- 资料题 第${it.num || '?'}题 ${shortItemTitle(it)}（你的答案：${it.myAnswer || '未作答'} · 参考答案：${it.correctAnswer || '暂无'}）— ${it.docTitle}`)
        }
        for (const m of (stats.mistakes.matchedItems || [])) {
          rows.push(`- 错题本：${previewText(m.title || '错题', 32)}${m.due ? '（今日待复习）' : ''}`)
        }
        if (rows.length) lines.push('', '**错题明细**', ...rows.slice(0, 8))
        else lines.push('- 目前没有做错的题目，错题本也是空的。')
      } else if (wrongItems.length) {
        lines.push('', '**最近错题**')
        for (const it of wrongItems.slice(0, 4)) lines.push(`- 第${it.num || '?'}题 ${shortItemTitle(it)} — ${it.docTitle}`)
      }
      if (focus !== 'wrong') {
        const subs = stats.bySubject.slice(0, 5).map(s => `${s.subject} ${s.total} 道（已做 ${s.done}）`)
        if (subs.length) lines.push(`- 学科分布：${subs.join('；')}`)
        if (stats.mistakes.matchedItems && stats.mistakes.matchedItems.length && !wrongItems.length) {
          lines.push('', '**错题本待复习**')
          for (const m of stats.mistakes.matchedItems.slice(0, 4)) {
            lines.push(`- ${[m.subject, m.chapter].filter(Boolean).join(' · ') || '错题'}：${previewText(m.title || '错题', 32)}${m.due ? '（今日待复习）' : ''}`)
          }
        }
      }
    }
    return lines.join('\n')
  }
  lines.push(focus === 'wrong' ? '### 错题统计' : '### 做题统计')
  for (const agg of stats.topics) {
    const docItems = agg.items.filter(it => it.sourceType !== 'mistake')
    const mistakeItems = agg.items.filter(it => it.sourceType === 'mistake')
    const extraMistake = mistakeItems.length ? `；错题本另有 ${mistakeItems.length} 道相关错题` : ''
    if (!agg.total) lines.push(`- **${agg.topic}**：资料中没有找到相关题目${extraMistake}`)
    else lines.push(`- **${agg.topic}**：${formatAggLine(agg)}${extraMistake}`)

    const shownDoc = (focus === 'wrong' ? docItems.filter(it => it.grade === 'wrong') : docItems.filter(it => it.done)).slice(0, 6)
    if (shownDoc.length) {
      for (const it of shownDoc) {
        const st = formatQuestionStatus(it)
        lines.push(`  - 第${it.num || '?'}题 ${shortItemTitle(it)}（${st}）— ${it.docTitle}`)
      }
      const totalBase = focus === 'wrong' ? docItems.filter(it => it.grade === 'wrong').length : docItems.filter(it => it.done).length
      if (totalBase > shownDoc.length) lines.push(`  - 还有 ${totalBase - shownDoc.length} 道资料题未列出`)
    }

    if (focus === 'wrong' && mistakeItems.length) {
      for (const m of mistakeItems.slice(0, 6)) {
        lines.push(`  - 错题本：${shortItemTitle(m)}（答错）`)
      }
      if (mistakeItems.length > 6) lines.push(`  - 错题本还有 ${mistakeItems.length - 6} 道未列出`)
    }
    if (!shownDoc.length && !(focus === 'wrong' && mistakeItems.length)) {
      lines.push(focus === 'wrong' ? '  - 这个主题暂无错题或做错记录' : '  - 暂无已作答记录')
    }
  }
  lines.push('', `总体：资料题目共 ${o.total} 道，已作答 ${o.done} 道，答对 ${o.correct} / 答错 ${o.wrong} / 待自评 ${o.reference}；错题本共 ${stats.mistakes.total} 道，今日待复习 ${stats.mistakes.due} 道。`)
  return lines.join('\n')
}

// ---------- 今日复习清单 ----------
function mistakePriority(m) {
  let score = 0
  if ((m.consecutiveWrong || 0) >= 2) score += 5
  if (m.leech) score += 4
  if ((m.errorCount || 0) >= 3) score += 3
  if ((m.masteryStars || 1) <= 1) score += 2
  if (m.pinned) score += 2
  return score
}

export function collectReviewPlan({ documents = [], mistakes = [], now = Date.now(), limit = 8 } = {}) {
  const items = []
  const seen = new Set()
  const seenQuestion = new Set()
  const activeMistakes = (mistakes || []).filter(m => m && !m.suspended && !m.deletedAt)
  const dueMistakes = activeMistakes
    .filter(m => (m.dueAt || 0) <= now)
    .sort((a, b) => mistakePriority(b) - mistakePriority(a) || (a.dueAt || 0) - (b.dueAt || 0))
  for (const m of dueMistakes) {
    const key = `m:${m.id}`
    seen.add(key)
    if (m.sourceDocId && m.sourceBlockId) seen.add(`d:${m.sourceDocId}:${m.sourceBlockId}`)
    const qk = compact(m.question || m.title || '').slice(0, 48)
    if (qk) seenQuestion.add(qk)
    items.push({
      kind: 'mistake', key, title: m.title || '错题', text: m.question || m.title || '',
      subject: m.subject || '', chapter: m.chapter || '', myAnswer: m.myAnswer || '', answer: m.correctAnswer || '',
      reason: m.reason || '', grade: 'wrong', dueAt: m.dueAt || 0, priority: mistakePriority(m), source: '错题本'
    })
  }
  const wrongDocs = []
  const doneDocs = []
  for (const doc of (documents || [])) {
    if (!doc || doc.deletedAt) continue
    for (const block of (doc.blocks || [])) {
      if (!block || block.type !== 'question') continue
      const p = doc.progress && doc.progress[block.id] ? doc.progress[block.id] : null
      const done = !!(p && (p.done || p.at || p.gradedBy || (p.myAnswer != null && String(p.myAnswer).trim()) || p.grade))
      if (!done) continue
      const rec = questionRecord(doc, block, [])
      if (p && p.grade === 'wrong') wrongDocs.push(rec)
      else doneDocs.push(rec)
    }
  }
  for (const rec of wrongDocs) {
    if (seen.has(rec.key)) continue
    const qk = compact(rec.text || rec.title || '').slice(0, 48)
    if (qk && seenQuestion.has(qk)) continue
    seen.add(rec.key); if (qk) seenQuestion.add(qk)
    items.push({ kind: 'doc', key: rec.key, docId: rec.docId, blockId: rec.blockId, page: rec.page, title: rec.title, text: rec.text, subject: rec.subject, chapter: rec.chapter, myAnswer: rec.myAnswer, answer: rec.answer, grade: 'wrong', source: rec.docTitle, priority: 2 })
  }
  const pushDocs = (list, gradeMode) => {
    for (const rec of list) {
      if (items.length >= limit) break
      if (seen.has(rec.key)) continue
      const qk = compact(rec.text || rec.title || '').slice(0, 48)
      if (qk && seenQuestion.has(qk)) continue
      seen.add(rec.key); if (qk) seenQuestion.add(qk)
      items.push({
        kind: 'doc', key: rec.key, docId: rec.docId, blockId: rec.blockId, page: rec.page, title: rec.title, text: rec.text,
        subject: rec.subject, chapter: rec.chapter, myAnswer: rec.myAnswer, answer: rec.answer, grade: gradeMode || rec.grade,
        source: rec.docTitle, priority: 0
      })
    }
  }
  if (items.length < limit) pushDocs(doneDocs.filter(r => r.grade === 'reference' || r.grade === 'ungraded' || !r.grade), 'reference')
  if (items.length < limit) pushDocs(doneDocs.filter(r => r.grade === 'correct'), 'correct')
  return {
    items: items.slice(0, limit),
    dueCount: dueMistakes.length,
    wrongCount: items.filter(x => x.grade === 'wrong').length,
    total: Math.min(items.length, limit)
  }
}

export function buildReviewPlanNoteMarkdown(plan, dateLabel = '') {
  const items = plan.items || []
  const lines = [`# 今日复习清单｜${dateLabel}`, `星月助手根据待复习错题与已做题目整理 · 共 ${items.length} 项`, '']
  const wrong = items.filter(x => x.grade === 'wrong')
  const rest = items.filter(x => x.grade !== 'wrong')
  let idx = 0
  if (wrong.length) {
    lines.push(`## 优先复习错题（${wrong.length} 道）`)
    for (const it of wrong) {
      idx++
      const label = [it.subject, it.chapter].filter(Boolean).join(' · ') || '错题'
      lines.push(`${idx}. ${label} · ${previewText(it.title || it.text, 40)}`)
      lines.push(`题目：${clip(it.text, 1800)}`)
      if (it.myAnswer || it.answer) lines.push(`我的答案：${clip(it.myAnswer, 200) || '未填写'}　参考答案：${clip(it.answer, 200) || '未填写'}`)
      if (it.reason) lines.push(`错因 / 提示：${clip(it.reason, 600)}`)
      lines.push(`来源：${it.source || '错题本'}`)
      lines.push('')
    }
  }
  if (rest.length) {
    lines.push(`## 巩固与回顾（${rest.length} 道）`)
    for (const it of rest) {
      idx++
      const label = [it.subject, it.chapter].filter(Boolean).join(' · ') || '已做题目'
      const status = it.grade === 'correct' ? '答对 · 回顾思路' : '已作答 · 待自评'
      lines.push(`${idx}. ${label} · ${it.title || '题目'}（${status}）`)
      lines.push(`题目：${clip(it.text, 1800)}`)
      if (it.myAnswer) lines.push(`我的答案：${clip(it.myAnswer, 200)}`)
      lines.push(`来源：${it.source || '资料库'}`)
      lines.push('')
    }
  }
  lines.push('复习时先合上答案回忆思路，再对照参考答案；完成一项可在心里打勾，重点题可回到资料或错题本继续巩固。')
  return lines.join('\n').trim()
}

export function buildReviewPlanReplyMarkdown({ title, plan, existing = false, dateLabel = '' } = {}) {
  const items = plan.items || []
  const lines = [`### ${existing ? '今日复习清单已存在' : '已生成今日复习清单'}《${title}》`]
  lines.push(`- 共 ${items.length} 项：优先错题 ${items.filter(x => x.grade === 'wrong').length} 道 · 巩固回顾 ${items.filter(x => x.grade !== 'wrong').length} 道`)
  lines.push(`- 其中今日到期错题 ${plan.dueCount || 0} 道`)
  lines.push('')
  lines.push('**建议顺序**')
  items.slice(0, 4).forEach((it, i) => {
    const label = [it.subject, it.chapter].filter(Boolean).join(' · ') || '复习'
    lines.push(`${i + 1}. ${label} · ${previewText(it.title || it.text, 34)}（${it.grade === 'wrong' ? '错题' : '回顾'}）`)
  })
  if (items.length > 4) lines.push(`- 其余 ${items.length - 4} 项已写入清单正文`)
  lines.push('', existing ? '今天已经生成过清单，已直接为你打开；完成后可回到错题本继续复习。' : `生成时间：${dateLabel}，已自动为你打开清单。`)
  return lines.join('\n')
}

// ---------- 查找 / 打开已有档案或笔记 ----------
export function findNotesForQuery(notes = [], keywords = [], opts = {}) {
  const kws = uniqueList(keywords).map(k => k.toLowerCase())
  const archiveOnly = !!opts.archiveOnly
  const isArchive = n => !!(n && (n.archiveMeta || n.aiPlanKey || (Array.isArray(n.tags) && n.tags.includes('专题档案')) || /专题档案|复习清单/.test(String(n.title || ''))))
  const scored = []
  for (const n of (notes || [])) {
    if (!n || n.deletedAt) continue
    if (archiveOnly && !isArchive(n)) continue
    const title = String(n.title || '')
    const tags = (Array.isArray(n.tags) ? n.tags : []).join(' ')
    const plain = String(n.plain || '').slice(0, 6000)
    const metaTopics = (n.archiveMeta && Array.isArray(n.archiveMeta.topics) ? n.archiveMeta.topics : []).join(' ')
    if (!kws.length) {
      const score = (isArchive(n) ? 10 : 0) + (n.archiveMeta ? 3 : 0) + (n.aiPlanKey ? 1 : 0)
      if (!archiveOnly || score > 0) scored.push({ note: n, score, matched: kws.length, exact: true })
      continue
    }
    let matched = 0
    let score = 0
    for (const kw of kws) {
      let hit = 0
      if (title.toLowerCase().includes(kw)) hit += 10
      if (metaTopics.toLowerCase().includes(kw)) hit += 8
      if (tags.toLowerCase().includes(kw)) hit += 5
      if (!hit && plain.toLowerCase().includes(kw)) hit += 2
      if (hit) { matched++; score += hit }
    }
    if (matched > 0) {
      if (isArchive(n) && archiveOnly) score += 2
      scored.push({ note: n, score, matched, exact: matched === kws.length })
    }
  }
  return scored.sort((a, b) => b.score - a.score || String(b.note.updatedAt || '').localeCompare(String(a.note.updatedAt || ''))).slice(0, 8)
}