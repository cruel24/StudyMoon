// 本地时间戳：与 C# 宿主的 "yyyy-MM-dd HH:mm:ss" 保持一致（本地时区，避免 UTC 造成的 8 小时偏差）
export function localStamp(ms = Date.now()) {
  const d = new Date(ms)
  const p = n => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}:${p(d.getSeconds())}`
}

export function parseStamp(s) {
  if (!s) return 0
  if (typeof s === 'number') return s
  const t = Date.parse(String(s).replace(' ', 'T'))
  return Number.isFinite(t) ? t : 0
}