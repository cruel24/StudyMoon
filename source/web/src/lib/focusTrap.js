/**
 * 弹窗焦点陷阱工具（Wave 2 a11y 修复）。
 *
 * 能力：
 *  - 打开弹窗时记录触发元素（document.activeElement）；
 *  - Tab / Shift+Tab 在弹窗可聚焦元素之间循环，不落到遮罩之外；
 *  - 背景元素标记 `inert`，避免 Tab / 读屏扫到被遮罩的底层页面；
 *  - 关闭时还原焦点到触发元素。
 *
 * 已接入：ImportReportDialog.vue / NoteBackfillDialog.vue / MistakeModal.vue。
 * 其它弹窗如需复用，直接调用 `createFocusTrap(container)` 或 `useDialogFocusTrap(ref, openRef)`。
 *
 * 与 Esc 的分工：本工具只处理 Tab 循环，不拦截 Escape；
 * Escape 仍由各弹窗既有的窗口级 capture 监听收口，避免重复关闭或吞键。
 */
import { watch, nextTick, onBeforeUnmount } from 'vue'

const FOCUSABLE_SELECTOR = [
  'a[href]',
  'button:not([disabled])',
  'input:not([disabled])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
  '[contenteditable="true"]'
].join(', ')

/** 收集容器内可见、可聚焦的元素（保持 DOM 顺序）。 */
export function getFocusableEls(container) {
  if (!container || typeof container.querySelectorAll !== 'function') return []
  return Array.from(container.querySelectorAll(FOCUSABLE_SELECTOR)).filter((el) => {
    if (el.disabled) return false
    // offsetParent 为 null 表示不可见；当前已聚焦元素即使在隐藏容器内也保留，避免焦点丢失。
    if (el.offsetParent === null && el !== document.activeElement) return false
    return true
  })
}

/**
 * Tab 循环：正向到末项回绕首项，Shift+Tab 反向到首项回绕末项；
 * 焦点不在容器内时，正向聚焦首项、反向聚焦末项。
 */
export function trapTabKey(e, container) {
  const els = getFocusableEls(container)
  if (!els.length) { e.preventDefault(); return }
  const first = els[0]
  const last = els[els.length - 1]
  const active = document.activeElement
  const inside = !!(active && container.contains(active))
  if (e.shiftKey) {
    if (!inside || active === first) { e.preventDefault(); last.focus() }
  } else {
    if (!inside || active === last) { e.preventDefault(); first.focus() }
  }
}

/** 把除 `exceptEl` 之外的 body 直接子节点标记 inert，返回还原函数。 */
export function markBackgroundInert(exceptEl) {
  const restored = []
  Array.from(document.body.children).forEach((el) => {
    if (el === exceptEl) return
    if (!el.hasAttribute('inert')) { el.setAttribute('inert', ''); restored.push(el) }
  })
  return () => restored.forEach((el) => el.removeAttribute('inert'))
}

/**
 * 创建一个焦点陷阱。
 * @param {HTMLElement} container 弹窗面板（或遮罩）元素
 * @param {{ backgroundInert?: boolean }} opts backgroundInert=false 关闭背景 inert 标记
 * @returns {{ release: (restore?: boolean) => void, container: HTMLElement, previousActive: Element }}
 */
export function createFocusTrap(container, opts = {}) {
  const previousActive = document.activeElement
  let released = false
  const restoreInert = opts.backgroundInert === false ? null : markBackgroundInert(container)

  function onKeydown(e) {
    if (e.key === 'Tab') trapTabKey(e, container)
  }
  container.addEventListener('keydown', onKeydown, true)

  const els = getFocusableEls(container)
  if (els.length) {
    els[0].focus()
  } else if (!container.hasAttribute('tabindex')) {
    container.setAttribute('tabindex', '-1')
  }

  return {
    container,
    previousActive,
    release(restore = true) {
      if (released) return
      released = true
      container.removeEventListener('keydown', onKeydown, true)
      if (restoreInert) restoreInert()
      if (restore && previousActive && typeof previousActive.focus === 'function') {
        previousActive.focus()
      }
    }
  }
}

/**
 * Vue 组合式封装：跟随 `openRef` 的真假创建 / 释放陷阱。
 * @param {import('vue').Ref<HTMLElement|null>} panelRef 面板元素 ref
 * @param {import('vue').Ref<boolean>} openRef 弹窗打开状态 ref/computed
 * @param {object} opts 透传给 createFocusTrap
 */
export function useDialogFocusTrap(panelRef, openRef, opts = {}) {
  let trap = null
  watch(openRef, (open) => {
    if (open) {
      nextTick(() => {
        if (!openRef.value) return
        if (panelRef.value) trap = createFocusTrap(panelRef.value, opts)
      })
    } else if (trap) {
      trap.release()
      trap = null
    }
  }, { immediate: true })
  onBeforeUnmount(() => { if (trap) trap.release(false) })
}
