// 中文输入法组合态保护：Enter 用于确认候选词时，不应触发提交/重命名/跳转。
export function isImeEnter(e) {
  return !!(e && (e.isComposing || e.keyCode === 229 || e.which === 229))
}

export function imeEnter(e, fn) {
  if (!e || e.key !== 'Enter' || isImeEnter(e)) return
  e.preventDefault()
  if (typeof fn === 'function') fn(e)
}

export function imeBlur(e) {
  imeEnter(e, () => {
    const el = e && e.target
    if (el && typeof el.blur === 'function') el.blur()
  })
}