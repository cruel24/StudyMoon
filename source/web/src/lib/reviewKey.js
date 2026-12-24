// ReviewSession 键盘判定纯函数：从组件内抽出，便于脱离 Vue 做纯逻辑单测。
// 判定口径与历史 / 错题 / 公式 / 轨道等弹窗保持一致：Esc 走窗口 capture 监听；
// 输入法组合态（isComposing）不触发任何快捷键；焦点在输入框或按钮上时不响应快捷键。

/** 判断事件目标是否为按钮类可点击元素（对应 DocumentStudio 的 isButtonLike）。 */
export function isButtonLikeTarget(el) {
  return !!(el && el.closest && el.closest('button, a, [role="button"], [role="link"], [role="menuitem"]'))
}

/**
 * 计算复习会话键盘事件应执行的动作。
 * @param {object} ctx
 * @param {boolean} ctx.session  当前是否存在复习会话（r.value 非空）
 * @param {boolean} ctx.overlayBlocked 已有其他弹窗叠加（设置/错题/指令面板），快捷键整体让位
 * @param {boolean} ctx.finished 会话是否已进入总结屏
 * @param {boolean} ctx.revealed 当前题答案是否已展开
 * @param {object} e  keydown 事件桩：{ key, code, isComposing, target, ctrlKey, metaKey }
 * @returns {string|{action:string, level:number}} 'exit' | 'reveal' | 'undo' | { action:'rate', level } | 'none'
 */
export function decideReviewKey(ctx, e) {
  if (e.isComposing) return 'none'
  if (!ctx.session || ctx.overlayBlocked) return 'none'
  // Escape 优先于 finished / 输入框 / 按钮守卫：总结屏也能退出复习
  if (e.key === 'Escape') return 'exit'
  const tag = String((e.target && e.target.tagName) || '').toLowerCase()
  if (tag === 'input' || tag === 'textarea' || (e.target && e.target.isContentEditable)) return 'none'
  if (isButtonLikeTarget(e.target)) return 'none'
  if (ctx.finished) return 'none'
  if (e.code === 'Space') return 'reveal'
  if (ctx.revealed) {
    if (e.key === '1') return { action: 'rate', level: 1 }
    if (e.key === '2') return { action: 'rate', level: 2 }
    if (e.key === '3') return { action: 'rate', level: 4 }
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z') return 'undo'
  }
  return 'none'
}
