// 编辑器内实时识别：键入 $...$ / $$...$$ / \(...\) / \[...\] / \ce{} / \pu{} 自动转公式节点；
// 键入 x^2、H_2O、Fe^{3+}、10^{-3} 等自动转上标 / 下标；无需离开键盘或打开公式弹窗。
import { Extension } from '@tiptap/core'
import { Plugin } from '@tiptap/pm/state'
import { Fragment } from '@tiptap/pm/model'

function trailingText($from) {
  const parent = $from.parent
  const before = parent.textBetween(0, $from.parentOffset, undefined, '\ufffc')
  const after = parent.textBetween($from.parentOffset, parent.content.size, undefined, '\ufffc')
  return { before, after }
}

function replaceRangeWith(view, start, end, content) {
  const { state } = view
  const tr = state.tr.replaceWith(start, end, content)
  // 插入上下标节点后清除继承的 stored mark，避免后续空格 / 标点继续带上标或下标
  for (const name of ['superscript', 'subscript']) {
    const mt = state.schema.marks[name]
    if (mt && typeof tr.removeStoredMark === 'function') tr.removeStoredMark(mt)
  }
  view.dispatch(tr.scrollIntoView())
}

function replaceParagraphWithBlock(view, $from, blockNode) {
  const { state } = view
  const start = $from.before($from.depth)
  const end = $from.after($from.depth)
  const tr = state.tr.replaceWith(start, end, blockNode)
  view.dispatch(tr.scrollIntoView())
}

function scriptNodeFor(schema, kind, content, extraMark) {
  const markName = kind === '^' ? 'superscript' : 'subscript'
  const markType = schema.marks[markName]
  if (!markType) return null
  const marks = [markType.create()]
  if (extraMark && extraMark.type && extraMark.type.name !== markName) marks.push(extraMark)
  return schema.text(String(content), marks)
}

export const MathInput = Extension.create({
  name: 'mathInput',

  addProseMirrorPlugins() {
    return [
      new Plugin({
        props: {
          handleTextInput(view, from, to, text) {
            const { state } = view
            if (from !== to || !text || text.length !== 1) return false
            const $from = state.doc.resolve(from)
            const parent = $from.parent
            if (!parent || !parent.isTextblock || parent.type.name === 'codeBlock') return false
            const { schema } = state
            const { before, after } = trailingText($from)
            const full = before + text

            // 1) $$...$$ 或 $...$ 输入结束定界符时转为公式
            if (text === '$') {
              let m = full.match(/\$\$([^$\n]+)\$\$$/)
              if (m) {
                const content = m[1].trim()
                if (!content) return false
                const start = from - (before.length - m.index)
                const whole = full.slice(0, m.index).trim() === '' && after.trim() === ''
                if (whole && schema.nodes.mathBlock) {
                  replaceParagraphWithBlock(view, $from, schema.nodes.mathBlock.create({ latex: content }))
                } else {
                  replaceRangeWith(view, start, from, schema.nodes.mathInline.create({ latex: content }))
                }
                return true
              }
              m = full.match(/\$([^$\n]+)\$$/)
              if (m && full[m.index - 1] !== '$') {
                const raw = m[1]
                if (!raw.trim() || /^\s|\s$/.test(raw)) return false // 忽略 "$5 and $10" 这类普通文本
                const start = from - (before.length - m.index)
                replaceRangeWith(view, start, from, schema.nodes.mathInline.create({ latex: raw.trim() }))
                return true
              }
            }

            // 2) \(...\)、\[...\]、\ce{...}、\pu{...}
            if (text === ')') {
              const m = full.match(/\\\(([^\n]+?)\\\)$/)
              if (m && m[1].trim()) {
                const start = from - (before.length - m.index)
                replaceRangeWith(view, start, from, schema.nodes.mathInline.create({ latex: m[1].trim() }))
                return true
              }
            }
            if (text === ']') {
              const m = full.match(/\\\[([^\n]+?)\\\]$/)
              if (m && m[1].trim()) {
                const start = from - (before.length - m.index)
                const whole = full.slice(0, m.index).trim() === '' && after.trim() === ''
                if (whole && schema.nodes.mathBlock) replaceParagraphWithBlock(view, $from, schema.nodes.mathBlock.create({ latex: m[1].trim() }))
                else replaceRangeWith(view, start, from, schema.nodes.mathInline.create({ latex: m[1].trim() }))
                return true
              }
            }
            if (text === '}') {
              const m = full.match(/\\(ce|pu)\{((?:[^{}]|\{(?:[^{}]|\{[^{}]*\})*\})*)\}$/)
              if (m && m[2].trim()) {
                const start = from - (before.length - m.index)
                replaceRangeWith(view, start, from, schema.nodes.mathInline.create({ latex: '\\' + m[1] + '{' + m[2] + '}' }))
                return true
              }
            }

            // 3) 上下标简写：x^2、H_2O、Fe^{3+}、10^{-3}
            // 3a) 输入的恰好是花括号的右括号：把 x^{...} / x_{...} 收束为上下标
            if (text === '}') {
              const m = before.match(/([A-Za-z0-9π)\]])(\^|_)\{([^{}\n]{1,32})$/)
              if (m && m[3].trim()) {
                const start = from - m[0].length
                const baseNode = schema.text(m[1])
                const scriptNode = scriptNodeFor(schema, m[2], m[3])
                if (baseNode && scriptNode) {
                  replaceRangeWith(view, start, from, Fragment.fromArray([baseNode, scriptNode]))
                  return true
                }
              }
            }
            // 3b) 裸写法：等待数字输入完成后再在下一个非数字字符到来时收束
            if (text === '^' || text === '_' || text === '{' || /[0-9]/.test(text)) return false
            const isSign = text === '+' || text === '-'
            const supNoSign = before.match(/([A-Za-z0-9π)\]])(\^)([0-9]+)$/)
            if (isSign && supNoSign) {
              const start = from - supNoSign[0].length
              const baseNode = schema.text(supNoSign[1])
              const scriptNode = scriptNodeFor(schema, '^', supNoSign[3] + text)
              if (baseNode && scriptNode) {
                replaceRangeWith(view, start, from, Fragment.fromArray([baseNode, scriptNode]))
                return true
              }
            }
            const supAny = before.match(/([A-Za-z0-9π)\]])\^([0-9]+[+-]?|[+-][0-9]+)$/)
            if (supAny) {
              const start = from - supAny[0].length
              const baseNode = schema.text(supAny[1])
              const scriptNode = scriptNodeFor(schema, '^', supAny[2])
              if (baseNode && scriptNode) {
                const typedNode = schema.text(text)
                replaceRangeWith(view, start, from, Fragment.fromArray([baseNode, scriptNode, typedNode]))
                return true
              }
            }
            const subAny = before.match(/([A-Za-z0-9π)\]])\_([0-9]+)$/)
            if (subAny) {
              const start = from - subAny[0].length
              const baseNode = schema.text(subAny[1])
              const scriptNode = scriptNodeFor(schema, '_', subAny[2])
              if (baseNode && scriptNode) {
                const typedNode = schema.text(text)
                replaceRangeWith(view, start, from, Fragment.fromArray([baseNode, scriptNode, typedNode]))
                return true
              }
            }
            return false
          }
        }
      })
    ]
  }
})