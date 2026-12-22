// FSRS 4.5 风格的间隔重复调度器（三档自评：1 完全不会 / 2 有点模糊 / 4 已经掌握）
// 参考 open-spaced-repetition/fsrs4anki 的默认权重，本地计算，不依赖网络。
const W = [0.4072, 1.1829, 3.1262, 15.4722, 7.2102, 0.5316, 1.0651, 0.0234, 1.616, 0.1544, 1.0824, 1.9813, 0.0953, 0.2975, 2.2042, 0.2407, 2.9466, 0.5034, 0.6567]
const DECAY = -0.5
const FACTOR = 19 / 81
const DAY = 24 * 3600 * 1000

const clamp = (x, lo, hi) => Math.max(lo, Math.min(hi, x))
const round2 = x => Math.round(x * 100) / 100

export const RATINGS = {
  1: { id: 1, key: 'again', icon: '🔴', label: '完全不会', tone: 'red', desc: '10 分钟后再次出现' },
  2: { id: 2, key: 'hard', icon: '🟠', label: '有点模糊', tone: 'orange', desc: '明天再巩固一次' },
  4: { id: 4, key: 'easy', icon: '🟢', label: '已经掌握', tone: 'green', desc: '拉长复习间隔' }
}

export function retrievability(elapsedDays, stability) {
  if (!stability || stability <= 0) return 0
  return Math.pow(1 + FACTOR * Math.max(0, elapsedDays) / stability, DECAY)
}

export function nextInterval(stability, retention = 0.9) {
  const s = Math.max(0.1, stability || 0.1)
  const iv = (s / FACTOR) * (Math.pow(retention, 1 / DECAY) - 1)
  return Math.max(1, Math.round(iv))
}

export function initialDifficulty(rating) {
  return clamp(W[4] - Math.exp(W[5] * (rating - 1)) + 1, 1, 10)
}

// 计算下一次复习状态。传入旧 mistake（可能没有 FSRS 字段），返回新字段（不修改原对象）
export function schedule(mistake, rating, now = Date.now(), meta = {}) {
  const r = RATINGS[rating] ? rating : 4
  const prevReps = mistake.reps || 0
  const last = mistake.lastReviewAt || null
  let stability = Number(mistake.stability) || 0
  let difficulty = Number(mistake.difficulty) || 0
  let lapses = mistake.lapses || 0
  const elapsedDays = last ? Math.max(0, (now - last) / DAY) : 0

  if (prevReps === 0 || !stability) {
    stability = W[r - 1]
    difficulty = initialDifficulty(r)
  } else {
    const R = retrievability(elapsedDays, stability)
    if (r === 1) {
      lapses += 1
      stability = W[11] * Math.pow(difficulty, -W[12]) * (Math.pow(stability + 1, W[13]) - 1) * Math.exp(W[14] * (1 - R))
      stability = Math.max(0.1, stability)
    } else {
      const hardPenalty = r === 2 ? W[15] : 1
      const easyBonus = r === 4 ? W[16] : 1
      stability = stability * (1 + Math.exp(W[8]) * (11 - difficulty) * Math.pow(stability, -W[9]) * (Math.exp(W[10] * (1 - R)) - 1) * hardPenalty * easyBonus)
      stability = Math.max(0.1, stability)
    }
    difficulty = difficulty - W[6] * (r - 3)
    difficulty = W[7] * initialDifficulty(4) + (1 - W[7]) * difficulty
    difficulty = clamp(difficulty, 1, 10)
  }

  stability = round2(clamp(stability, 0.1, 3650))
  difficulty = round2(clamp(difficulty, 1, 10))

  let dueAt, intervalDays
  if (r === 1) {
    dueAt = now + 10 * 60 * 1000
    intervalDays = 0
  } else if (r === 2) {
    // 有点模糊：短间隔巩固（首次 1 天，之后按稳定性但不超过 3 天）
    intervalDays = prevReps === 0 ? 1 : Math.max(1, Math.min(3, Math.round(nextInterval(stability))))
    dueAt = now + intervalDays * DAY
  } else {
    intervalDays = nextInterval(stability)
    dueAt = now + intervalDays * DAY
  }

  const errorCount = (mistake.errorCount || 1) + (r === 1 ? 1 : 0)
  const consecutiveWrong = r === 1 || r === 2 ? (mistake.consecutiveWrong || 0) + 1 : 0
  const correctStreak = r === 4 ? (Number(mistake.correctStreak) || 0) + 1 : 0
  // V10.9-M：顽固错题判定（反复遗忘或连续出错）；连续 3 次“已经掌握”后自动解除
  let leech = !!mistake.leech || lapses >= 3 || consecutiveWrong >= 3 || errorCount >= 5
  if (correctStreak >= 3 && consecutiveWrong === 0) leech = false
  const masteryStars = deriveStars(stability, difficulty, lapses)
  const histItem = { at: now, rating: r, stability, difficulty, dueAt, intervalDays }
  if (meta && Number.isFinite(Number(meta.responseMs))) histItem.responseMs = Math.max(0, Math.round(Number(meta.responseMs)))
  if (meta && meta.confidence) histItem.confidence = String(meta.confidence)
  const history = [...(mistake.history || []), histItem].slice(-80)

  return {
    stability, difficulty, lapses, reps: prevReps + 1, lastRating: r,
    lastReviewAt: now, dueAt, intervalDays, errorCount, consecutiveWrong, correctStreak, leech,
    totalReviewMs: (Number(mistake.totalReviewMs) || 0) + (meta && Number.isFinite(Number(meta.responseMs)) ? Math.max(0, Math.round(Number(meta.responseMs))) : 0),
    masteryStars, history
  }
}

export function deriveStars(stability, difficulty = 5, lapses = 0) {
  let stars = 1
  if (stability >= 0.8) stars = 2
  if (stability >= 3.5) stars = 3
  if (stability >= 12) stars = 4
  if (stability >= 40) stars = 5
  if (difficulty >= 8 && stars > 1) stars -= 1
  if (lapses >= 4 && stars > 1) stars -= 1
  return clamp(stars, 1, 5)
}

export function formatInterval(dueAt, now = Date.now()) {
  const diff = dueAt - now
  if (diff <= 0) return '现在'
  const mins = Math.round(diff / 60000)
  if (mins < 60) return mins + ' 分钟后'
  const hours = Math.round(mins / 60)
  if (hours < 24) return hours + ' 小时后'
  const days = Math.round(diff / DAY)
  if (days < 30) return days + ' 天后'
  const months = Math.round(days / 30)
  return months + ' 个月后'
}

export function formatDueDate(dueAt, now = Date.now()) {
  const d = new Date(dueAt), n = new Date(now)
  const day0 = new Date(n.getFullYear(), n.getMonth(), n.getDate()).getTime()
  const day1 = new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime()
  const delta = Math.round((day1 - day0) / DAY)
  if (delta <= 0) return '今天'
  if (delta === 1) return '明天'
  if (delta === 2) return '后天'
  if (delta < 7) return delta + ' 天后'
  return (d.getMonth() + 1) + ' 月 ' + d.getDate() + ' 日'
}

// 给 UI 用的三档预览（在真正评分前显示下次间隔）
export function previewSchedule(mistake, now = Date.now()) {
  const out = {}
  for (const r of [1, 2, 4]) {
    const s = schedule(mistake, r, now)
    out[r] = r === 1 ? '10 分钟后' : s.intervalDays + ' 天后'
  }
  return out
}

export function isDue(mistake, now = Date.now()) {
  return (mistake.dueAt || 0) <= now
}

export function dueList(mistakes, now = Date.now()) {
  return mistakes.filter(m => isDue(m, now)).sort((a, b) => (a.dueAt || 0) - (b.dueAt || 0))
}

export function reminderMessage(mistakes, now = Date.now()) {
  const due = dueList(mistakes, now)
  if (!due.length) return ''
  const hard = due.filter(m => (m.consecutiveWrong || 0) >= 2)
  const chapterCount = {}
  for (const m of hard) chapterCount[m.chapter || m.subject || '薄弱章节'] = (chapterCount[m.chapter || m.subject || '薄弱章节'] || 0) + 1
  const top = Object.entries(chapterCount).sort((a, b) => b[1] - a[1])[0]
  if (top) return `今天还有 ${due.length} 道错题需要复习，其中 ${top[1]} 道是你之前连续做错的${top[0]}题目。`
  return `今天还有 ${due.length} 道错题需要复习，趁记忆还热乎，先解决 3 道吧。`
}