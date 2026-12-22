// V10.9-M：错题复习 2.0 调度层（纯函数，可与 Node 单测共用）
// 目标：先做最该做的题，而不是机械按到期时间排队；同时避免同一学科/章节连续轰炸。
import { isDue, retrievability } from './fsrs.js'

const DAY = 24 * 3600 * 1000

export const REVIEW_SCOPES = [
  { id: 'due', name: '今日到期', desc: '按优先级与学科交错安排到期错题' },
  { id: 'weak', name: '薄弱攻坚', desc: '连续做错 / 反复遗忘 / 低掌握度的题优先' },
  { id: 'all', name: '全部错题', desc: '不限到期，完整过一遍（可手动筛选学科）' }
]

export function clamp(x, lo, hi) { return Math.max(lo, Math.min(hi, x)) }

export function isLeech(m) {
  if (!m) return false
  return !!m.leech || (Number(m.lapses) || 0) >= 3 || (Number(m.consecutiveWrong) || 0) >= 3 || (Number(m.errorCount) || 0) >= 5
}

export function isSuspended(m) { return !!(m && m.suspended) }

export function masteryLabel(m) {
  if (!m) return '未评估'
  if (isLeech(m)) return '顽固错题'
  const s = Number(m.masteryStars) || 1
  if (s >= 5) return '稳固掌握'
  if (s >= 4) return '基本掌握'
  if (s >= 3) return '逐渐熟练'
  if (s >= 2) return '仍需巩固'
  return '尚未入门'
}

export function daysOverdue(m, now = Date.now()) {
  const due = Number(m && m.dueAt) || 0
  if (!due || due > now) return 0
  return (now - due) / DAY
}

export function priorityScore(m, now = Date.now()) {
  if (!m) return 0
  let score = 0
  const overdue = daysOverdue(m, now)
  if (isDue(m, now)) score += 12
  score += Math.min(28, overdue * 5)
  score += Math.max(0, Number(m.consecutiveWrong) || 0) * 9
  score += Math.max(0, Number(m.lapses) || 0) * 4
  const stars = Number(m.masteryStars) || 1
  score += (5 - stars) * 4
  score += (Number(m.difficulty) || 0) * 1.5
  if (Number(m.lastRating) === 1) score += 7
  else if (Number(m.lastRating) === 2) score += 3
  if ((Number(m.reps) || 0) === 0) score += 5
  if (isLeech(m)) score += 12
  if (m.pinned) score += 15
  // 到期待复习时，记忆可提取度越低越优先（只对已有稳定性的题生效）
  const stability = Number(m.stability) || 0
  if (stability > 0) {
    const elapsed = m.lastReviewAt ? (now - m.lastReviewAt) / DAY : 0
    const r = retrievability(elapsed, stability)
    score += (1 - r) * 8
  }
  return Math.round(score * 10) / 10
}

function normalizeList(mistakes) { return Array.isArray(mistakes) ? mistakes.filter(Boolean) : [] }

/** 统计错题结构与复习负担 */
export function reviewStats(mistakes, now = Date.now()) {
  const list = normalizeList(mistakes)
  const out = {
    total: list.length, due: 0, overdue: 0, hard: 0, leech: 0, suspended: 0,
    newCount: 0, shaky: 0, mastered: 0, bySubject: {}, dueBySubject: {}, byChapter: {}, estimateMin: 0
  }
  for (const m of list) {
    const subj = m.subject || '其他'
    out.bySubject[subj] = (out.bySubject[subj] || 0) + 1
    if (isSuspended(m)) { out.suspended++; continue }
    if (m.pinned) { /* pinned 仍参与统计 */ }
    if (isDue(m, now)) {
      out.due++
      out.dueBySubject[subj] = (out.dueBySubject[subj] || 0) + 1
      if (daysOverdue(m, now) >= 1) out.overdue++
    }
    if ((Number(m.consecutiveWrong) || 0) >= 2) out.hard++
    if (isLeech(m)) out.leech++
    if ((Number(m.reps) || 0) === 0) out.newCount++
    if ((Number(m.masteryStars) || 1) === 1) out.shaky++
    if ((Number(m.masteryStars) || 1) >= 4) out.mastered++
    if (m.chapter) out.byChapter[m.chapter] = (out.byChapter[m.chapter] || 0) + 1
  }
  out.estimateMin = Math.max(0, Math.round(out.due * 1.5))
  return out
}

/** 从复习日志计算今日已复习数（支持同题多轮与重置前记录） */
export function reviewedTodayCount(log, now = Date.now()) {
  const d = new Date(now); const start = new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime()
  const end = start + DAY
  return (Array.isArray(log) ? log : []).filter(x => x && x.at >= start && x.at < end).length
}

/** 从复习日志计算连续复习天数（含今天，今天还没复习时从昨天起算） */
export function reviewStreak(log, now = Date.now()) {
  const days = new Set()
  for (const x of (Array.isArray(log) ? log : [])) {
    if (!x || !x.at) continue
    const d = new Date(x.at); days.add(new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime())
  }
  const cur = new Date(now); let cursor = new Date(cur.getFullYear(), cur.getMonth(), cur.getDate()).getTime()
  if (!days.has(cursor)) cursor -= DAY
  let n = 0
  while (days.has(cursor)) { n++; cursor -= DAY }
  return n
}

function filterByScope(mistakes, opts, now) {
  const scope = opts.scope || (opts.all ? 'all' : 'due')
  let list = normalizeList(mistakes)
  if (opts.ids && opts.ids.length) {
    const set = new Set(opts.ids)
    list = list.filter(m => set.has(m.id))
  }
  if (opts.subject) list = list.filter(m => (m.subject || '其他') === opts.subject)
  if (opts.chapter) list = list.filter(m => (m.chapter || '') === opts.chapter)
  if (scope === 'all') return list
  if (!opts.includeSuspended) list = list.filter(m => !isSuspended(m))
  if (scope === 'weak') {
    return list.filter(m => (Number(m.consecutiveWrong) || 0) >= 2 || isLeech(m) || ((Number(m.masteryStars) || 1) <= 1 && (Number(m.reps) || 0) > 0) || m.pinned)
  }
  return list.filter(m => isDue(m, now) || m.pinned)
}

/**
 * 构建复习队列。
 * opts: { scope:'due'|'weak'|'all', subject, chapter, ids, limit, dailyLimit, reviewedToday, includeSuspended, interleave=true, now }
 */
export function buildReviewQueue(mistakes, opts = {}) {
  const now = opts.now || Date.now()
  const scope = opts.scope || (opts.all ? 'all' : 'due')
  const dailyLimit = Math.max(1, Number(opts.dailyLimit) || 20)
  const reviewed = Number(opts.reviewedToday) || 0
  let limit = Number(opts.limit) || 0
  if (!limit) {
    if (scope === 'due') limit = Math.max(0, dailyLimit - reviewed)
    else if (scope === 'weak') limit = Math.max(8, Math.min(dailyLimit, 20))
    else limit = 0
  }
  let list = filterByScope(mistakes, { ...opts, scope }, now)
  // 全部错题 + 学科/章节筛选：优先安排最薄弱/最该复习的题
  const withScore = list.map(m => {
    const score = priorityScore(m, now)
    const overdue = daysOverdue(m, now)
    const tags = []
    if (isLeech(m)) tags.push('顽固')
    else if ((Number(m.consecutiveWrong) || 0) >= 2) tags.push('连错')
    if (isDue(m, now) && overdue >= 1) tags.push('逾期' + Math.min(99, Math.floor(overdue)) + '天')
    else if (isDue(m, now)) tags.push('今日到期')
    if ((Number(m.reps) || 0) === 0) tags.push('新错题')
    if (m.pinned) tags.push('已置顶')
    return { m, score, tags }
  }).sort((a, b) => b.score - a.score || (Number(a.m.dueAt) || 0) - (Number(b.m.dueAt) || 0))

  // 学科/章节交错：尽量不连续安排 2 道以上同一学科，且同一章节不紧邻
  let ordered = withScore
  if (opts.interleave !== false && withScore.length > 2) {
    const pool = [...withScore]
    const out = []
    let lastSubj = '', lastSubjRun = 0, lastChapter = ''
    while (pool.length) {
      let pick = -1
      for (let i = 0; i < pool.length; i++) {
        const c = pool[i].m
        const subj = c.subject || '其他'
        const ch = c.chapter || ''
        const sameSubj = subj === lastSubj
        const tooManySubj = sameSubj && lastSubjRun >= 1 && pool.some(x => (x.m.subject || '其他') !== subj)
        const sameChapter = ch && ch === lastChapter && pool.some(x => (x.m.chapter || '') !== ch)
        if (tooManySubj || sameChapter) continue
        pick = i; break
      }
      if (pick < 0) pick = 0
      const item = pool.splice(pick, 1)[0]
      out.push(item)
      const subj = item.m.subject || '其他'
      if (subj === lastSubj) lastSubjRun++; else { lastSubj = subj; lastSubjRun = 1 }
      lastChapter = item.m.chapter || ''
    }
    ordered = out
  }
  const selected = limit > 0 ? ordered.slice(0, limit) : ordered
  return selected.map((x, i) => ({
    id: x.m.id, mistake: x.m, priority: i + 1, score: x.score, tags: x.tags,
    subject: x.m.subject || '其他', chapter: x.m.chapter || '未分类'
  }))
}

/** 答题结果插回：答错的题在稍后的位置再出现一次，帮助当轮形成提取练习 */
export function relearnInsertIndex(index, queueLength) {
  const remaining = Math.max(0, queueLength - index - 1)
  if (remaining <= 0) return -1
  return index + 1 + Math.min(remaining, Math.max(2, Math.min(4, Math.floor(queueLength / 4) + 1)))
}

export function sessionPlan(queue) {
  const records = Array.isArray(queue) ? queue : []
  const subjects = {}
  for (const q of records) subjects[q.subject || '其他'] = (subjects[q.subject || '其他'] || 0) + 1
  return {
    total: records.length,
    subjects,
    estimatedMin: Math.max(1, Math.round(records.length * 1.5)),
    hardCount: records.filter(q => (q.tags || []).some(t => t === '顽固' || t === '连错')).length,
    overdueCount: records.filter(q => (q.tags || []).some(t => /^逾期/.test(t))).length
  }
}

/** 7 天到期预测（含逾期累计到今天） */
export function forecast7(mistakes, now = Date.now()) {
  const n = new Date(now); const day0 = new Date(n.getFullYear(), n.getMonth(), n.getDate()).getTime()
  const days = []
  for (let i = 0; i < 7; i++) {
    const start = day0 + i * DAY
    days.push({ key: start, label: i === 0 ? '今天' : i === 1 ? '明天' : `${new Date(start).getMonth() + 1}/${new Date(start).getDate()}`, isToday: i === 0, count: 0 })
  }
  for (const m of normalizeList(mistakes)) {
    if (isSuspended(m)) continue
    const due = Number(m.dueAt) || 0
    if (due < day0 + DAY) days[0].count++
    else {
      const idx = Math.floor((due - day0) / DAY)
      if (idx >= 0 && idx < 7) days[idx].count++
    }
  }
  const max = Math.max(1, ...days.map(d => d.count))
  return days.map(d => ({ ...d, pct: Math.round(d.count / max * 100) }))
}

export function reviewTipsFor(m, profile) {
  const tips = []
  if (isLeech(m)) tips.push('这道题已反复遗忘：先看解析，写出关键步骤，再用自己的话复述错因；连续 3 次答对后会自动脱离顽固标签。')
  if ((Number(m.consecutiveWrong) || 0) >= 2) tips.push(`已连续错 ${m.consecutiveWrong} 次，建议复习后回到原笔记做 1 道同类题。`)
  if (profile && profile.tips && profile.tips.review) tips.push(profile.tips.review)
  if (!tips.length) tips.push('先合上答案完整回忆，再诚实评分；能说出“为什么”比选对答案更重要。')
  return tips
}

export function lastResultSummary(session) {
  const r = session && Array.isArray(session.results) ? session.results : []
  const c = { again: 0, hard: 0, easy: 0, total: r.length }
  for (const x of r) { if (x.rating === 1) c.again++; else if (x.rating === 2) c.hard++; else c.easy++ }
  return c
}
