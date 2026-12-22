import { shallowRef } from 'vue'

// V11.1.0：全站统一右键菜单状态。使用 shallowRef 保存菜单项里的图标组件，
// 避免 Vue 深度代理 lucide 组件对象；菜单项动作在打开时捕获上下文，点击时不再依赖当前选区。
export const contextMenu = shallowRef({
  open: false,
  x: 0,
  y: 0,
  title: '',
  subtitle: '',
  icon: null,
  tone: 'default',
  items: [],
  width: 286,
  key: 0
})

let seq = 0

export function openContextMenu(event, config = {}) {
  if (event && typeof event.preventDefault === 'function') event.preventDefault()
  if (event && typeof event.stopPropagation === 'function') event.stopPropagation()
  const x = event && Number.isFinite(event.clientX) ? event.clientX : 12
  const y = event && Number.isFinite(event.clientY) ? event.clientY : 12
  contextMenu.value = {
    open: true,
    x,
    y,
    title: config.title || '快捷操作',
    subtitle: config.subtitle || '',
    icon: config.icon || null,
    tone: config.tone || 'default',
    items: Array.isArray(config.items) ? config.items.filter(Boolean) : [],
    width: Number(config.width) || 286,
    key: ++seq
  }
}

export function closeContextMenu() {
  if (contextMenu.value && contextMenu.value.open) {
    contextMenu.value = { ...contextMenu.value, open: false }
  }
}

/** 获取当前右键位置真正有效的选中文字（输入框按选区取值，正文按选区与实际目标关系校验）。 */
export function selectedTextAt(target) {
  if (!target) return ''
  if (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA') {
    const s = Number.isFinite(target.selectionStart) ? target.selectionStart : 0
    const e = Number.isFinite(target.selectionEnd) ? target.selectionEnd : 0
    if (e > s && typeof target.value === 'string') return target.value.slice(s, e)
    return ''
  }
  const sel = typeof window !== 'undefined' && window.getSelection ? window.getSelection() : null
  if (!sel || !sel.rangeCount) return ''
  const txt = sel.toString()
  if (!txt.trim()) return ''
  try {
    const range = sel.getRangeAt(0)
    const common = range.commonAncestorContainer
    const node = common && common.nodeType === 1 ? common : (common ? common.parentNode : null)
    if (node && node !== target && !(node.contains && node.contains(target)) && !(target.contains && target.contains(node))) return ''
  } catch (e) { /* 跨节点选区时宁可保留可选文本 */ }
  return txt
}

/** 找到右键位置可编辑的输入框 / 文本域 / contenteditable（排除 range、checkbox 等非文字控件）。 */
export function editableTargetAt(target) {
  if (!target || !target.closest) return null
  const el = target.closest('input, textarea, [contenteditable="true"]')
  if (!el || el.disabled) return null
  if (el.tagName === 'INPUT') {
    const t = String(el.type || 'text').toLowerCase()
    if (['range', 'checkbox', 'radio', 'color', 'file', 'button', 'submit', 'reset', 'image'].includes(t)) return null
  }
  return el
}

export function editableSelection(el) {
  if (!el) return ''
  if (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA') {
    const s = Number.isFinite(el.selectionStart) ? el.selectionStart : 0
    const e = Number.isFinite(el.selectionEnd) ? el.selectionEnd : 0
    return e > s ? String(el.value || '').slice(s, e) : ''
  }
  const sel = window.getSelection ? window.getSelection() : null
  return sel ? sel.toString() : ''
}

export function insertIntoEditable(el, text) {
  const value = String(text == null ? '' : text)
  if (!el || !value) return false
  try {
    if (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA') {
      el.focus()
      const cur = String(el.value || '')
      const s = Number.isFinite(el.selectionStart) ? el.selectionStart : cur.length
      const e = Number.isFinite(el.selectionEnd) ? el.selectionEnd : s
      const next = cur.slice(0, s) + value + cur.slice(e)
      // 直接走原生 value setter，避免 execCommand 在菜单焦点切换后返回 true 但未写入
      const proto = el.tagName === 'INPUT' ? HTMLInputElement.prototype : HTMLTextAreaElement.prototype
      const setter = Object.getOwnPropertyDescriptor(proto, 'value')?.set
      if (setter) setter.call(el, next); else el.value = next
      const pos = s + value.length
      try { el.setSelectionRange(pos, pos) } catch (err) {}
      el.dispatchEvent(new Event('input', { bubbles: true }))
      return true
    }
    if (el.isContentEditable) {
      el.focus()
      const sel = window.getSelection ? window.getSelection() : null
      if (sel && sel.rangeCount) {
        const range = sel.getRangeAt(0)
        range.deleteContents()
        const node = document.createTextNode(value)
        range.insertNode(node)
        range.setStartAfter(node); range.collapse(true)
        sel.removeAllRanges(); sel.addRange(range)
        el.dispatchEvent(new Event('input', { bubbles: true }))
        return true
      }
    }
  } catch (e) { /* 忽略单次插入失败 */ }
  return false
}

export function deleteEditableSelection(el) {
  if (!el) return false
  try {
    if (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA') {
      const s = Number.isFinite(el.selectionStart) ? el.selectionStart : 0
      const e = Number.isFinite(el.selectionEnd) ? el.selectionEnd : s
      if (e <= s) return false
      const cur = String(el.value || '')
      const next = cur.slice(0, s) + cur.slice(e)
      // 菜单按钮点击后 execCommand('delete') 可能返回 true 却未生效，这里直接精确删除并触发 v-model 更新
      const proto = el.tagName === 'INPUT' ? HTMLInputElement.prototype : HTMLTextAreaElement.prototype
      const setter = Object.getOwnPropertyDescriptor(proto, 'value')?.set
      if (setter) setter.call(el, next); else el.value = next
      try { el.setSelectionRange(s, s) } catch (err) {}
      el.dispatchEvent(new Event('input', { bubbles: true }))
      return true
    }
    if (el.isContentEditable) {
      el.focus()
      const sel = window.getSelection ? window.getSelection() : null
      if (sel && sel.rangeCount) sel.deleteFromDocument()
      el.dispatchEvent(new Event('input', { bubbles: true }))
      return true
    }
  } catch (e) {}
  return false
}

export function selectAllEditable(el) {
  if (!el) return false
  try {
    el.focus()
    if (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA') { el.select(); return true }
    if (el.isContentEditable) {
      const range = document.createRange()
      range.selectNodeContents(el)
      const sel = window.getSelection()
      if (sel) { sel.removeAllRanges(); sel.addRange(range) }
      return true
    }
  } catch (e) {}
  return false
}