// 编辑器“识别选中文本 / 当前段落”与粘贴时共用的智能公式识别动作
import { call } from '../lib/bridge.js'
import { richFromText, inlineNodes } from '../lib/doc.js'
import { backendChemSegments, countRichTransforms, localChemSegments } from '../lib/mathtext.js'

export async function fetchChemSegments(text) {
  const local = localChemSegments(String(text || '')).map(x => ({ original: x.original, latex: x.latex }))
  try {
    const res = await call('chemParse', { text: String(text || '').slice(0, 8000), analyze: true, visualHint: 0.95 })
    const segs = backendChemSegments(res)
    if (segs.length) {
      // 后端 M2 结果优先；本地识别补充后端未覆盖的杂化 / 电子排布 / 简单化学式
      const merged = segs.slice()
      for (const l of local) if (!merged.some(b => b.original === l.original)) merged.push(l)
      return merged
    }
  } catch (e) { /* 浏览器预览或宿主不可用时走本地回退 */ }
  return local
}

export function buildSmartNodes(text, chemSegments, multiLine) {
  const opts = { chemSegments }
  if (multiLine || /\n/.test(text)) return richFromText(text, opts)
  return inlineNodes(text, null, opts)
}

// 将编辑器中选中的纯文本（或光标所在段落）识别为公式 / 化学式 / 上下标节点
export async function smartFormatEditor(editor, notify) {
  const toast = typeof notify === 'function' ? notify : () => {}
  if (!editor) return null
  const state = editor.state
  const sel = state.selection
  let from = sel.from, to = sel.to, text = ''
  if (sel.empty) {
    const $from = sel.$from
    const parent = $from.parent
    if (!parent || !parent.isTextblock) { toast('请把光标放在文字段落中再识别', 'info'); return null }
    let hasSpecial = false
    parent.forEach(n => { if (n.type.name !== 'text' && n.type.name !== 'hardBreak') hasSpecial = true })
    if (hasSpecial) { toast('当前段落已含公式或其他元素，请先选中纯文本片段再识别', 'info'); return null }
    text = parent.textContent
    from = $from.start()
    to = $from.end()
  } else {
    text = state.doc.textBetween(sel.from, sel.to, '\n', '\ufffc')
    if (text.includes('\ufffc')) { toast('选区中包含公式或其他元素，请只选中纯文本片段', 'info'); return null }
  }
  if (!text.trim()) { toast('请先输入或选中要识别的文字', 'info'); return null }
  const chemSegments = await fetchChemSegments(text)
  const nodes = buildSmartNodes(text, chemSegments, text.includes('\n'))
  const stats = countRichTransforms(nodes)
  if (!stats.formulas && !stats.scripts) {
    toast('未识别到公式或上下标。可直接输入 $...$、$$...$$、\\(...\\)、\\ce{...}，或输入 x^2 / H_2O 简写', 'info')
    return { formulas: 0, scripts: 0 }
  }
  editor.chain().focus().insertContentAt({ from, to }, nodes).run()
  toast(`已识别 ${stats.formulas} 个公式、${stats.scripts} 处上下标，已转为可渲染内容`, 'success')
  return stats
}