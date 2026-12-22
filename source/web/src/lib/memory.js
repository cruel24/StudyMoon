// V11.0.9 学习位置记忆：统一读写 localStorage 中的界面断点，任何异常都不影响主流程
const PREFIX = 'studymoon_memory_v1:'

function storageKey(scope) {
  return PREFIX + String(scope || '')
}

export function loadMemory(scope, fallback = null) {
  try {
    const raw = localStorage.getItem(storageKey(scope))
    if (raw == null) return fallback
    const val = JSON.parse(raw)
    return val == null ? fallback : val
  } catch (e) {
    return fallback
  }
}

export function saveMemory(scope, value) {
  try {
    localStorage.setItem(storageKey(scope), JSON.stringify(value))
    return true
  } catch (e) {
    return false
  }
}

export function removeMemory(scope) {
  try { localStorage.removeItem(storageKey(scope)) } catch (e) {}
}

export function debounceSave(scope, delay = 180) {
  let timer = null
  let latest = null
  const flush = () => {
    if (timer) { clearTimeout(timer); timer = null }
    if (latest !== null) { saveMemory(scope, latest); latest = null }
  }
  const schedule = (value) => {
    latest = value
    if (timer) clearTimeout(timer)
    timer = setTimeout(flush, delay)
  }
  return { schedule, flush }
}