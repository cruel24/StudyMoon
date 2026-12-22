// V10.9-M 学习时间统一数据层：把宿主返回的 V8 CSV + V9/V10 历史合并结构整理成可视化模型。
export const TIME_GROUPS = [
  { key: 'study', label: '学习', color: '#b4a1ff', soft: 'rgba(180,161,255,.16)', desc: '做题、阅读、AI 与整理' },
  { key: 'chat', label: '聊天', color: '#66d9b7', soft: 'rgba(102,217,183,.16)', desc: '即时通讯与社交' },
  { key: 'entertainment', label: '娱乐', color: '#ff879d', soft: 'rgba(255,135,157,.16)', desc: '视频、音乐与游戏' },
  { key: 'work', label: '工作', color: '#ffd18b', soft: 'rgba(255,209,139,.16)', desc: '办公与文档处理' },
  { key: 'browse', label: '浏览', color: '#8fcaff', soft: 'rgba(143,202,255,.16)', desc: '网页检索与阅读' },
  { key: 'other', label: '其他', color: '#8c93b4', soft: 'rgba(140,147,180,.16)', desc: '未归类时段' }
]
export const STUDY_DETAILS = [
  { key: 'document', label: '文档做题', color: '#b4a1ff', soft: 'rgba(180,161,255,.16)' },
  { key: 'ai', label: 'AI 学习问答', color: '#8fcaff', soft: 'rgba(143,202,255,.16)' },
  { key: 'pdf', label: 'PDF 阅读', color: '#66d9b7', soft: 'rgba(102,217,183,.16)' },
  { key: 'web', label: '学习网页', color: '#c9a6ff', soft: 'rgba(201,166,255,.16)' },
  { key: 'studymoon', label: '星月整理', color: '#ffd18b', soft: 'rgba(255,209,139,.16)' },
  { key: 'study_other', label: '其他学习', color: '#ff879d', soft: 'rgba(255,135,157,.16)' }
]
const GROUP_KEYS = TIME_GROUPS.map(g => g.key)
const DETAIL_KEYS = STUDY_DETAILS.map(g => g.key)
export const CONTEXT_KEYS = ['chat', 'browse', 'work', 'entertainment', 'other']
export const CONTEXT_META = [
  { key: 'chat', label: '聊天沟通', color: '#66d9b7' },
  { key: 'browse', label: '网页浏览', color: '#8fcaff' },
  { key: 'work', label: '工作办公', color: '#ffd18b' },
  { key: 'entertainment', label: '娱乐游戏', color: '#ff879d' },
  { key: 'other', label: '其他应用', color: '#8c93b4' }
]

export function ymd(d) {
  const y = d.getFullYear(), m = String(d.getMonth() + 1).padStart(2, '0'), day = String(d.getDate()).padStart(2, '0')
  return `${y}-${m}-${day}`
}
export function parseYmd(s) {
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(String(s || ''))
  if (!m) return null
  return new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]))
}
export function addDays(d, n) { const x = new Date(d.getFullYear(), d.getMonth(), d.getDate()); x.setDate(x.getDate() + n); return x }
export function weekLabel(s) {
  const d = parseYmd(s) || new Date()
  return '周' + '日一二三四五六'[d.getDay()]
}
export function shortDate(s) {
  const d = parseYmd(s)
  if (!d) return s || ''
  return `${d.getMonth() + 1}/${d.getDate()}`
}
export function fmtClock(sec) {
  const n = Math.max(0, Math.round(Number(sec) || 0))
  const h = Math.floor(n / 3600), m = Math.floor((n % 3600) / 60), s = n % 60
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
}
export function fmtDuration(sec, opts = {}) {
  const n = Math.max(0, Math.round(Number(sec) || 0))
  if (opts.clock) return fmtClock(n)
  // 先四舍五入到总分钟再拆时分，避免 59 分 40 秒显示成「60 分钟 / 60m」。
  const totalMin = Math.round(n / 60)
  const h = Math.floor(totalMin / 60)
  const m = totalMin % 60
  if (opts.compact) {
    if (n < 60) return `${n}s`
    if (h) return m ? `${h}h ${m}m` : `${h}h`
    return `${totalMin}m`
  }
  if (h) return m ? `${h} 小时 ${m} 分` : `${h} 小时`
  if (n < 60) return `${n} 秒`
  return `${totalMin} 分钟`
}
export function fmtPct(part, total) {
  if (!total) return '0%'
  const p = (part / total) * 100
  return (p >= 10 ? Math.round(p) : p.toFixed(1)) + '%'
}
function dict(keys, src) {
  const out = {}
  for (const k of keys) out[k] = Math.max(0, Math.round(Number(src && src[k]) || 0))
  return out
}
function normalizeDay(raw, fallbackDate = '') {
  const groups = dict(GROUP_KEYS, raw && raw.groups)
  const detail = dict(DETAIL_KEYS, raw && raw.detail)
  const context = dict(CONTEXT_KEYS, raw && raw.context)
  // 学习明细之和用于补齐/校验学习总时长（外部 CSV 可能包含新版未细分的 study_other）
  const detailSum = DETAIL_KEYS.reduce((s, k) => s + detail[k], 0)
  if (groups.study > 0 && detailSum === 0) detail.study_other = groups.study
  if (groups.study === 0 && detailSum > 0) groups.study = detailSum
  let total = GROUP_KEYS.reduce((s, k) => s + groups[k], 0)
  if (raw && raw.total != null) {
    const declared = Math.max(0, Math.round(Number(raw.total) || 0))
    if (total === 0 && declared > 0) { total = declared; groups.study = declared }
  }
  const hours = Array.from({ length: 24 }, (_, i) => Math.max(0, Math.round(Number(raw && raw.hourly && raw.hourly[i]) || 0)))
  return { date: (raw && raw.date) || fallbackDate, total, groups, detail, hourly: hours, context }
}
export function emptyDay(date) {
  return { date, total: 0, groups: dict(GROUP_KEYS, {}), detail: dict(DETAIL_KEYS, {}), hourly: new Array(24).fill(0), context: dict(CONTEXT_KEYS, {}) }
}

/** 将 state.study（宿主 getStudyStats 或 mock）整理为完整模型 */
export function buildStudyModel(study, now = new Date()) {
  const s = study || {}
  const todayStr = ymd(now)
  let days = Array.isArray(s.days) ? s.days.map(d => normalizeDay(d)).filter(d => d.date) : []
  if (!days.length && (s.todaySeconds != null || s.todayGroups || s.todayDetail)) {
    const groups = dict(GROUP_KEYS, s.todayGroups)
    const detail = dict(DETAIL_KEYS, s.todayDetail)
    if (!s.todayGroups && s.v9CategorySeconds) {
      let studySec = 0
      for (const [k, v] of Object.entries(s.v9CategorySeconds || {})) {
        const sec = Math.max(0, Number(v) || 0)
        studySec += sec
        if (k === 'wps') detail.document += sec
        else if (k === 'studymoon') detail.studymoon += sec
        else if (k === 'pdf') detail.pdf += sec
        else if (k === 'chatgpt') detail.ai += sec
        else if (k === 'web_study') detail.web += sec
        else detail.study_other += sec
      }
      groups.study = (Number(s.v8TodaySeconds) || 0) + studySec
    } else if (!groups.study && Number(s.todaySeconds) > 0) groups.study = Number(s.todaySeconds)
    const hourly = Array.isArray(s.hourly) ? s.hourly : []
    const total = GROUP_KEYS.reduce((sum, k) => sum + groups[k], 0) || Math.max(0, Number(s.todaySeconds) || 0)
    const context = dict(CONTEXT_KEYS, s.todayContext)
    days = [normalizeDay({ date: s.date || todayStr, total, groups, detail, hourly, context }, todayStr)]
  }
  const byDate = new Map()
  for (const d of days) {
    const prev = byDate.get(d.date)
    if (prev) {
      // 同日重复行合并而不是覆盖
      for (const k of GROUP_KEYS) prev.groups[k] += d.groups[k]
      for (const k of DETAIL_KEYS) prev.detail[k] += d.detail[k]
      for (const k of CONTEXT_KEYS) prev.context[k] += d.context[k]
      for (let i = 0; i < 24; i++) prev.hourly[i] += d.hourly[i]
      prev.total += d.total
    } else byDate.set(d.date, { ...d, groups: { ...d.groups }, detail: { ...d.detail }, hourly: [...d.hourly], context: { ...d.context } })
  }
  const sorted = [...byDate.values()].sort((a, b) => a.date.localeCompare(b.date))
  const today = byDate.get(todayStr) || emptyDay(todayStr)
  const liveToday = {
    ...today,
    total: Math.max(today.total, Number(s.todaySeconds) || 0),
    groups: { ...today.groups },
    detail: { ...today.detail },
    context: { ...today.context }
  }
  if ((Number(s.todaySeconds) || 0) > today.groups.study) liveToday.groups.study = Number(s.todaySeconds)
  if (s.todayGroups) liveToday.groups = { ...liveToday.groups, ...dict(GROUP_KEYS, s.todayGroups) }
  if (s.todayDetail) liveToday.detail = { ...liveToday.detail, ...dict(DETAIL_KEYS, s.todayDetail) }
  if (s.todayContext) liveToday.context = { ...liveToday.context, ...dict(CONTEXT_KEYS, s.todayContext) }
  if (Array.isArray(s.hourly) && s.hourly.length) liveToday.hourly = Array.from({ length: 24 }, (_, i) => Math.max(0, Number(s.hourly[i]) || 0))
  const hourlySum = liveToday.hourly.reduce((a, b) => a + (Number(b) || 0), 0)
  liveToday.total = Math.max(liveToday.total, GROUP_KEYS.reduce((sum, k) => sum + (liveToday.groups[k] || 0), 0), hourlySum)
  return { days: sorted, today: liveToday, todayStr, raw: s }
}

/** 取截至今天的连续 N 天（缺日补零，方便画趋势和算日均） */
export function continuousRange(model, n, now = new Date()) {
  const map = new Map(model.days.map(d => [d.date, d]))
  map.set(model.todayStr, model.today)
  const out = []
  for (let i = n - 1; i >= 0; i--) {
    const date = ymd(addDays(now, -i))
    const found = map.get(date)
    out.push(found ? { ...found, groups: { ...found.groups }, detail: { ...found.detail }, hourly: [...found.hourly], context: { ...found.context } } : emptyDay(date))
  }
  return out
}

export function sumRange(days, mode = 'groups') {
  const keys = mode === 'detail' ? DETAIL_KEYS : GROUP_KEYS
  const totals = dict(keys, {})
  for (const d of days || []) {
    const src = mode === 'detail' ? d.detail : d.groups
    for (const k of keys) totals[k] += (src && src[k]) || 0
  }
  const total = keys.reduce((s, k) => s + totals[k], 0)
  let topKey = '', topVal = 0
  for (const k of keys) if (totals[k] > topVal) { topVal = totals[k]; topKey = k }
  return { totals, total, topKey, topVal }
}

export function streakDays(model, now = new Date()) {
  const map = new Map(model.days.map(d => [d.date, d]))
  map.set(model.todayStr, model.today)
  let cursor = new Date(now.getFullYear(), now.getMonth(), now.getDate())
  // 今天还没开始学习不打断连续记录，从昨天往前数
  const todayRow = map.get(model.todayStr)
  if (!todayRow || !(todayRow.total > 0)) cursor = addDays(cursor, -1)
  let n = 0
  for (let i = 0; i < 366; i++) {
    const row = map.get(ymd(cursor))
    if (row && row.total > 0) { n++; cursor = addDays(cursor, -1) } else break
  }
  return n
}

export function peakDay(days) {
  let best = null
  for (const d of days || []) if (d.total > 0 && (!best || d.total > best.total)) best = d
  return best
}

export function activeSum(days) {
  const list = days || []
  const active = list.filter(d => d.total > 0)
  const sum = sumRange(list, 'groups')
  const total = sum.total || active.reduce((s, d) => s + d.total, 0)
  return {
    activeDays: active.length, total, totals: sum.totals, topKey: sum.topKey, topVal: sum.topVal,
    avgOverDays: list.length ? Math.round(total / list.length) : 0,
    avgActive: active.length ? Math.round(total / active.length) : 0
  }
}

export function sourceLabel(study) {
  const s = study || {}
  const parts = []
  if (s.v8TodaySeconds != null || s.source) parts.push('V8 计时记录')
  parts.push('V9/V10 学习检测')
  return parts.join(' + ')
}
