import katex from 'katex'
import 'katex/contrib/mhchem'
import 'katex/dist/katex.min.css'
import { normalizeLatex } from './mathtext.js'
import { katexTrustPolicy } from './trustPolicy.js'

export { trustPolicy } from './trustPolicy.js'

export function renderTex(tex, display = false) {
  // V11.5：渲染前统一规范化（\frac / cases / 上下标 / 单位 Å / ° / 化学式电荷），存量笔记里的非规范 LaTeX 也能正确渲染
  const src = normalizeLatex(tex)
  try {
    return katex.renderToString(src, {
      displayMode: !!display,
      throwOnError: false,
      strict: false,
      trust: katexTrustPolicy,
      output: 'htmlAndMathml',
      macros: { '\\degree': '^{\\circ}', '\\p': '\\partial', '\\d': '\\mathrm{d}' }
    })
  } catch (e) {
    return '<span class="tex-error">' + escapeHtml(src) + '</span>'
  }
}

export function escapeHtml(s) {
  return String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]))
}

export const FORMULA_TEMPLATES = [
  { label: '配合物', tex: '\\ce{[Ni(CN)4]^{2-}}', hint: '配离子 · mhchem' },
  { label: '化学方程式', tex: '\\ce{2KMnO4 + 16HCl -> 2KCl + 2MnCl2 + 5Cl2 ^ + 8H2O}', hint: '箭头与气体符号' },
  { label: '可逆反应', tex: '\\ce{N2(g) + 3H2(g) <=>[\\text{高温高压}][\\text{催化剂}] 2NH3(g)}', hint: '条件标注' },
  { label: '电子排布', tex: '1s^2\\,2s^2\\,2p^6\\,3s^2\\,3p^6\\,3d^8', hint: '上下标' },
  { label: '能斯特方程', tex: 'E = E^{\\ominus} - \\frac{RT}{nF}\\ln Q', hint: '电化学' },
  { label: '平衡常数', tex: 'K_a^{\\ominus} = \\frac{c(H^+) \\cdot c(A^-)}{c(HA)}', hint: '分式' },
  { label: '杂化与构型', tex: '\\ce{Ni^{2+}}: 3d^8 \\xrightarrow{\\text{强场 } CN^-} dsp^2 \\Rightarrow \\text{平面正方形}', hint: '推导链' }
]

export const SUBSCRIPT_MAP = { '₀': '0', '₁': '1', '₂': '2', '₃': '3', '₄': '4', '₅': '5', '₆': '6', '₇': '7', '₈': '8', '₉': '9', '₊': '+', '₋': '-' }
export const SUPERSCRIPT_MAP = { '⁰': '0', '¹': '1', '²': '2', '³': '3', '⁴': '4', '⁵': '5', '⁶': '6', '⁷': '7', '⁸': '8', '⁹': '9', '⁺': '+', '⁻': '-', '⁰': '0' }