// 应用内文本的 LaTeX / 化学式 / 上下标识别与富文本构造（纯函数，可在 Node 中单测）
// 支持：$...$、$$...$$、\(...\)、\[...\]、\ce{...}、\pu{...} 以及 x^2 / H_2O / Fe^{3+} 简写，
// 以及纯文本中的常见化学式、配离子、化学方程式与杂化/电子排布（作为后端 chemParse 的本地回退）。


const SUPERSCRIPT_MARK = { type: 'superscript' }
const SUBSCRIPT_MARK = { type: 'subscript' }

export function escapeHtml(s) {
  return String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]))
}

function readBraced(s, braceIdx) {
  if (s[braceIdx] !== '{') return null
  let depth = 0
  for (let i = braceIdx; i < s.length; i++) {
    const c = s[i]
    if (c === '\\') { i++; continue }
    if (c === '{') depth++
    else if (c === '}') { depth--; if (depth === 0) return { content: s.slice(braceIdx + 1, i), end: i + 1 } }
  }
  return null
}

// 第一遍：把显式 LaTeX 语法拆成 text / inline / display 片段
export function splitMathSegments(input) {
  const s = String(input ?? '')
  const out = []
  let buf = ''
  const flush = () => { if (buf) { out.push({ type: 'text', value: buf }); buf = '' } }
  for (let i = 0; i < s.length;) {
    if (s[i] === '\\' && s[i + 1] === '$') { buf += '$'; i += 2; continue }
    if (s.startsWith('$$', i)) {
      let end = s.indexOf('$$', i + 2)
      if (end > i + 2) {
        const raw = s.slice(i + 2, end)
        if (raw.trim()) { flush(); out.push({ type: 'display', latex: raw.trim() }); i = end + 2; continue }
      }
    }
    if (s[i] === '$' && s[i + 1] !== '$') {
      let j = i + 1
      while (j < s.length && s[j] !== '$' && s[j] !== '\n') {
        if (s[j] === '\\' && j + 1 < s.length) j += 2
        else j++
      }
      if (j < s.length && s[j] === '$' && j > i + 1) {
        const raw = s.slice(i + 1, j)
        if (raw.trim()) { flush(); out.push({ type: 'inline', latex: raw.trim() }); i = j + 1; continue }
      }
    }
    if (s.startsWith('\\(', i)) {
      const end = s.indexOf('\\)', i + 2)
      if (end > i + 2) {
        const raw = s.slice(i + 2, end)
        if (raw.trim()) { flush(); out.push({ type: 'inline', latex: raw.trim() }); i = end + 2; continue }
      }
    }
    if (s.startsWith('\\[', i)) {
      const end = s.indexOf('\\]', i + 2)
      if (end > i + 2) {
        const raw = s.slice(i + 2, end)
        if (raw.trim()) { flush(); out.push({ type: 'display', latex: raw.trim() }); i = end + 2; continue }
      }
    }
    if (s.startsWith('\\ce{', i) || s.startsWith('\\pu{', i)) {
      const brace = i + 3
      const g = readBraced(s, brace)
      if (g && g.content.trim()) {
        flush()
        out.push({ type: 'inline', latex: s.slice(i, brace) + '{' + g.content + '}' })
        i = g.end
        continue
      }
    }
    buf += s[i]
    i++
  }
  flush()
  return out
}

// 把跨行的 $$...$$ 或 \[...\] 切成 display 块与普通文本块（用于 richFromText）
export function splitDisplayBlocks(input) {
  const s = String(input ?? '')
  const out = []
  let buf = ''
  const flush = () => { if (buf) { out.push({ type: 'text', value: buf }); buf = '' } }
  for (let i = 0; i < s.length;) {
    if (s.startsWith('$$', i)) {
      const end = s.indexOf('$$', i + 2)
      if (end > i + 2) {
        const raw = s.slice(i + 2, end)
        if (raw.trim()) { flush(); out.push({ type: 'display', latex: raw.trim() }); i = end + 2; continue }
      }
    }
    if (s.startsWith('\\[', i)) {
      const end = s.indexOf('\\]', i + 2)
      if (end > i + 2) {
        const raw = s.slice(i + 2, end)
        if (raw.trim()) { flush(); out.push({ type: 'display', latex: raw.trim() }); i = end + 2; continue }
      }
    }
    buf += s[i]
    i++
  }
  flush()
  return out
}

// ---------- 常见化学式 / 配离子 / 方程式 / 杂化与电子排布（本地回退识别） ----------
const ELEMENTS = new Set(('H He Li Be B C N O F Ne Na Mg Al Si P S Cl Ar K Ca Sc Ti V Cr Mn Fe Co Ni Cu Zn Ga Ge As Se Br Kr Rb Sr Y Zr Nb Mo Tc Ru Rh Pd Ag Cd In Sn Sb Te I Xe Cs Ba La Ce Pr Nd Pm Sm Eu Gd Tb Dy Ho Er Tm Yb Lu Hf Ta W Re Os Ir Pt Au Hg Tl Pb Bi Po At Rn Fr Ra Ac Th Pa U Np Pu Am Cm Bk Cf Es Fm Md No Lr Rf Db Sg Bh Hs Mt Ds Rg Cn Nh Fl Mc Lv Ts Og').split(' '))
const PLAIN_FORMULAS = new Set(['HCl', 'HBr', 'HF', 'HCN', 'NaCl', 'KCl', 'KBr', 'KI', 'NaOH', 'KOH', 'CaO', 'MgO', 'Na2O', 'Al2O3', 'Fe2O3', 'NaHCO3', 'CH3COOH', 'C2H5OH', 'CO', 'NO'])
const CHEM_RUN_RE = /\[[A-Za-z0-9()]+\][0-9]*[+-]?|[A-Za-z0-9()^+\-]+/g

function parseChemCore(core, depth = 0) {
  if (!core || depth > 6) return false
  let i = 0
  let atoms = 0
  while (i < core.length) {
    const c = core[i]
    if (c === '[' || c === '(') {
      const close = c === '[' ? ']' : ')'
      let d = 0, j = i
      for (; j < core.length; j++) {
        if (core[j] === c) d++
        else if (core[j] === close) { d--; if (d === 0) break }
      }
      if (j >= core.length) return false
      const inner = core.slice(i + 1, j)
      if (!inner || !parseChemCore(inner, depth + 1)) return false
      i = j + 1
      while (i < core.length && /[0-9]/.test(core[i])) i++
      atoms++
      continue
    }
    if (c >= 'A' && c <= 'Z') {
      let sym = c
      if (i + 1 < core.length && core[i + 1] >= 'a' && core[i + 1] <= 'z') { sym += core[i + 1]; i += 2 } else i++
      if (!ELEMENTS.has(sym)) return false
      while (i < core.length && /[0-9]/.test(core[i])) i++
      atoms++
      continue
    }
    return false
  }
  return atoms > 0
}

function chemTokenInfo(tok) {
  if (!tok || tok.length < 2 || tok.length > 48) return null
  if (/^[A-D][0-9]$/.test(tok)) return null
  if (/[A-Z]{3}/.test(tok)) return null
  let rest = tok
  const coeff = (rest.match(/^\d+/) || [''])[0]
  if (coeff) {
    if (/^0\d/.test(coeff)) return null
    rest = rest.slice(coeff.length)
    if (!/^[A-Z[(]/.test(rest)) return null
    // 避免把 OCR 数字选项（如 0.50C 被截出的 50C / 040C）误判成化学式
    if (coeff.length >= 2 && /^[A-Z][a-z]?$/.test(rest)) return null
  }
  let charge = ''
  let m
  if ((m = rest.match(/\^\{?([0-9]*[+-])\}?$/))) { charge = m[0]; rest = rest.slice(0, -m[0].length) }
  else if ((m = rest.match(/[+-]+$/))) { charge = m[0]; rest = rest.slice(0, -m[0].length) }
  if (!rest) return null
  if (!parseChemCore(rest)) return null
  const hasDigit = /[0-9]/.test(tok)
  const hasBracket = /[\[(]/.test(tok)
  const hasCharge = !!charge
  if (!hasDigit && !hasBracket && !hasCharge && !PLAIN_FORMULAS.has(tok)) return null
  return { original: tok, latex: '\\ce{' + tok + '}' }
}

function hybridInfo(tok) {
  if (!tok) return null
  const special = {
    d2sp3: 'd^{2}sp^{3}', sp3d2: 'sp^{3}d^{2}', dsp2: 'dsp^{2}', d2sp: 'd^{2}sp',
    sp3: 'sp^{3}', sp2: 'sp^{2}', t2g6eg2: 't_{2g}^{6}e_{g}^{2}', t2g: 't_{2g}', eg: 'e_{g}'
  }
  if (special[tok]) return special[tok]
  if (/^[1-7][spdf][0-9]{1,2}$/.test(tok)) return tok[0] + tok[1] + '^{' + tok.slice(2) + '}'
  return null
}

export function localChemSegments(text) {
  const s = String(text ?? '')
  const found = []
  // 1) 常见化学式 / 配离子 / 方程式词元
  CHEM_RUN_RE.lastIndex = 0
  let m
  while ((m = CHEM_RUN_RE.exec(s))) {
    const tok = m[0]
    const prev = s[m.index - 1] || ''
    // 避免把 H_2O / x^2 中的 “2O” 等片段误判为独立化学式
    if (/[_^]/.test(prev)) continue
    if (m.index > 0 && /[A-Za-z0-9]/.test(prev) && /^[0-9]/.test(tok)) continue
    const info = chemTokenInfo(tok)
    if (info) found.push({ start: m.index, end: m.index + tok.length, original: tok, latex: info.latex, kind: 'chem' })
  }
  // 合并相邻的化学式 + 连接符（+ / -> / → / ⇌ / <=> / =）为完整方程式
  for (let i = 0; i < found.length - 1;) {
    const a = found[i], b = found[i + 1]
    const sep = s.slice(a.end, b.start)
    // 支持还原半反应中的电子成员（如 Fe3+ + e- -> Fe2+、2Fe3+ + 2e- -> 2Fe2+）
    const withElectron = /^\s*\+\s*(?:\d+\s*)?e\^?-?\s*(?:\->|→|⇌|<=>|=)\s*$/.test(sep)
    if (/^\s*(?:\+|\->|→|⇌|<=>|=)\s*$/.test(sep) || withElectron) {
      let orig = s.slice(a.start, b.end).replace(/\s+/g, ' ').trim()
      if (withElectron) orig = orig.replace(/e\^?-/, 'e-')
      found.splice(i, 2, { start: a.start, end: b.end, original: orig, latex: '\\ce{' + orig + '}', kind: 'equation' })
    } else i++
  }
  // 2) 杂化 / 电子排布（如 d2sp3、sp3、3d6）
  const hybridRe = /(^|[^A-Za-z0-9])(d2sp3|sp3d2|dsp2|d2sp|sp3|sp2|t2g6eg2|t2g|eg|[1-7][spdf][0-9]{1,2})(?![A-Za-z0-9])/g
  while ((m = hybridRe.exec(s))) {
    const tok = m[2]
    const start = m.index + m[1].length, end = start + tok.length
    if (found.some(x => start < x.end && end > x.start)) continue
    const latex = hybridInfo(tok)
    if (latex) found.push({ start, end, original: tok, latex, kind: 'hybrid' })
  }
  found.sort((a, b) => a.start - b.start)
  return found
}

// ---------- 上下标简写扫描（x^2 / H_2O / Fe^{3+} / 10^{-3}）与 Unicode 上下标 ----------
const UNI_SUP_MAP = { '⁰': '0', '¹': '1', '²': '2', '³': '3', '⁴': '4', '⁵': '5', '⁶': '6', '⁷': '7', '⁸': '8', '⁹': '9', '⁺': '+', '⁻': '-', '⁼': '=', '⁽': '(', '⁾': ')', 'ⁿ': 'n', 'ⁱ': 'i' }
const UNI_SUB_MAP = { '₀': '0', '₁': '1', '₂': '2', '₃': '3', '₄': '4', '₅': '5', '₆': '6', '₇': '7', '₈': '8', '₉': '9', '₊': '+', '₋': '-', '₌': '=', '₍': '(', '₎': ')', 'ₐ': 'a', 'ₑ': 'e', 'ₒ': 'o', 'ₓ': 'x', 'ₕ': 'h', 'ₖ': 'k', 'ₗ': 'l', 'ₘ': 'm', 'ₙ': 'n', 'ₚ': 'p', 'ₛ': 's', 'ₜ': 't' }
// 把编辑器 superscript/subscript mark 文本还原为可读上下标（Unicode 优先，罕见字符回退 ^{}/_{}）
export function scriptToReadable(text, kind = 'sup') {
  const map = kind === 'sub' ? UNI_SUB_MAP : UNI_SUP_MAP
  const rev = {}
  for (const [uni, plain] of Object.entries(map)) if (!(plain in rev)) rev[plain] = uni
  const chars = Array.from(String(text ?? ''))
  if (chars.length && chars.every(ch => rev[ch])) return chars.map(ch => rev[ch]).join('')
  return (kind === 'sub' ? '_{' : '^{') + String(text ?? '') + '}'
}

function uniScriptAt(s, i) {
  const sup = !!UNI_SUP_MAP[s[i]]
  const sub = !!UNI_SUB_MAP[s[i]]
  if (!sup && !sub) return null
  const map = sup ? UNI_SUP_MAP : UNI_SUB_MAP
  let j = i
  let text = ''
  while (j < s.length && map[s[j]]) { text += map[s[j]]; j++ }
  return { type: sup ? 'sup' : 'sub', text, end: j }
}

function readScriptAt(s, i, kind) {
  const next = s[i + 1]
  if (next === '{') {
    let j = i + 2
    while (j < s.length && s[j] !== '}' && s[j] !== '\n' && j - (i + 2) <= 32) j++
    if (s[j] !== '}') return null
    const content = s.slice(i + 2, j)
    if (!content.trim() || /[{}]/.test(content)) return null
    return { content, end: j + 1 }
  }
  const rest = s.slice(i + 1)
  const m = kind === 'sup'
    ? rest.match(/^(?:[+-][0-9]+|[0-9]+|[A-Za-z\u0370-\u03ff])/)
    : rest.match(/^(?:[0-9]+|[A-Za-z\u0370-\u03ff])/)
  if (!m) return null
  return { content: m[0], end: i + 1 + m[0].length }
}

export function scanScriptTokens(text) {
  const s = String(text ?? '')
  const out = []
  let buf = ''
  const flush = () => { if (buf) { out.push({ type: 'text', text: buf }); buf = '' } }
  for (let i = 0; i < s.length;) {
    const c = s[i]
    const uni = uniScriptAt(s, i)
    if (uni) { flush(); out.push({ type: uni.type, text: uni.text }); i = uni.end; continue }
    if ((c === '^' || c === '_') && i > 0 && /[A-Za-z0-9)\]\u0370-\u03ff]/.test(s[i - 1]) && s[i - 1] !== '\\') {
      const kind = c === '^' ? 'sup' : 'sub'
      const sc = readScriptAt(s, i, kind)
      if (sc) { flush(); out.push({ type: kind, text: sc.content }); i = sc.end; continue }
    }
    buf += c
    i++
  }
  flush()
  return out
}

// ---------- 供只读文本渲染（MathText.vue）使用：合并显式 LaTeX、化学式与上下标 ----------
export function buildReadableTokens(text) {
  const out = []
  for (const seg of splitMathSegments(text)) {
    if (seg.type === 'display') { out.push({ type: 'display', latex: seg.latex }); continue }
    if (seg.type === 'inline') { out.push({ type: 'inline', latex: seg.latex }); continue }
    const s = seg.value
    const chems = localChemSegments(s)
    let last = 0
    for (const c of chems) {
      if (c.start > last) out.push(...scanScriptTokens(s.slice(last, c.start)))
      out.push({ type: 'inline', latex: c.latex })
      last = c.end
    }
    if (last < s.length) out.push(...scanScriptTokens(s.slice(last)))
  }
  return out
}

// ---------- 供编辑器 Tiptap 文档使用：转换为一组 inline 节点 ----------
function textNode(text, marks) {
  if (!text) return null
  const n = { type: 'text', text: String(text) }
  if (marks && marks.length) n.marks = marks.map(m => ({ ...m }))
  return n
}
function withMark(marks, mark) {
  const arr = marks ? marks.map(m => ({ ...m })) : []
  if (!arr.some(m => m.type === mark.type)) arr.push({ ...mark })
  return arr
}

function pushPlainWithScripts(out, text, marks) {
  if (!text) return
  for (const tok of scanScriptTokens(text)) {
    if (tok.type === 'text') { const n = textNode(tok.text, marks); if (n) out.push(n) }
    else {
      const mark = tok.type === 'sup' ? SUPERSCRIPT_MARK : SUBSCRIPT_MARK
      const n = textNode(tok.text, withMark(marks, mark))
      if (n) out.push(n)
    }
  }
}

function applyChemMatches(out, text, marks, matches) {
  if (!matches.length) { pushPlainWithScripts(out, text, marks); return }
  let last = 0
  for (const m of matches) {
    if (m.start > last) pushPlainWithScripts(out, text.slice(last, m.start), marks)
    out.push({ type: 'mathInline', attrs: { latex: m.latex } })
    last = m.end
  }
  if (last < text.length) pushPlainWithScripts(out, text.slice(last), marks)
}

// str: 行内文本；marks: 已有 marks；opts.chemSegments: 后端 chemParse 返回的 segments；opts.autoChem: 是否用本地化学识别（默认 false，交给调用方决定）
export function parseInlineNodes(str, marks, opts = {}) {
  const out = []
  if (str == null) return out
  const backend = Array.isArray(opts.chemSegments) ? opts.chemSegments.filter(x => x && x.original && x.latex) : []
  for (const seg of splitMathSegments(String(str))) {
    if (seg.type === 'display') {
      // 行内上下文里把 $$...$$ 也作为可渲染公式处理；独立块由 richFromText / 输入规则转为 mathBlock
      out.push({ type: 'mathInline', attrs: { latex: seg.latex } })
      continue
    }
    if (seg.type === 'inline') { out.push({ type: 'mathInline', attrs: { latex: seg.latex } }); continue }
    const plain = seg.value
    if (!plain) continue
    let matches = []
    if (backend.length) {
      // 按后端 M2 识别结果替换；长串优先，避免 H2O 抢占 H2O2
      const uniq = []
      for (const b of backend) if (!uniq.some(u => u.original === b.original)) uniq.push({ original: String(b.original), latex: String(b.latex) })
      uniq.sort((a, b) => b.original.length - a.original.length)
      let cursor = 0
      while (cursor < plain.length) {
        let hit = null
        for (const u of uniq) {
          const idx = plain.indexOf(u.original, cursor)
          if (idx < 0) continue
          if (!hit || idx < hit.idx || (idx === hit.idx && u.original.length > hit.original.length)) hit = { idx, ...u }
        }
        if (!hit) break
        const before = plain[hit.idx - 1], after = plain[hit.idx + hit.original.length]
        const badBefore = before && /[A-Za-z0-9]/.test(before) && /^[A-Za-z0-9]/.test(hit.original)
        const badAfter = after && /[A-Za-z0-9]/.test(after) && /[A-Za-z0-9]$/.test(hit.original)
        if (badBefore || badAfter) { cursor = hit.idx + 1; continue }
        matches.push({ start: hit.idx, end: hit.idx + hit.original.length, latex: hit.latex })
        cursor = hit.idx + hit.original.length
      }
      matches.sort((a, b) => a.start - b.start)
    } else if (opts.autoChem) {
      matches = localChemSegments(plain)
    }
    applyChemMatches(out, plain, marks, matches)
  }
  return out
}

// 统计转换结果里的公式与上下标数量（用于提示）
export function countRichTransforms(nodes) {
  let formulas = 0, scripts = 0
  const walk = arr => {
    for (const n of arr || []) {
      if (!n) continue
      if (n.type === 'mathInline' || n.type === 'mathBlock') formulas++
      if (n.type === 'text' && Array.isArray(n.marks) && n.marks.some(m => m.type === 'superscript' || m.type === 'subscript')) scripts++
      if (Array.isArray(n.content)) walk(n.content)
    }
  }
  walk(nodes)
  return { formulas, scripts }
}

// 是否值得走“识别公式/上下标”流程
export function containsMathSyntax(text) {
  const s = String(text ?? '')
  if (!s.trim()) return false
  if (/\$[^$\n]+\$|\\\(|\\\[|\\ce\{|\\pu\{/.test(s)) return true
  if (/(?:[A-Za-z0-9)\]\u0370-\u03ff])(?:\^\{[^{}\n]+\}|_\{[^{}\n]+\}|\^[0-9A-Za-z\u0370-\u03ff]+|_[0-9A-Za-z\u0370-\u03ff]+)/.test(s)) return true
  if (/[\u00B2\u00B3\u00B9\u2070-\u209C]/.test(s)) return true
  if (localChemSegments(s).some(x => x.kind === 'chem' || x.kind === 'equation')) return true
  if (localChemSegments(s).some(x => x.kind === 'hybrid')) return true
  return false
}

// 提取供后端 chemParse 的文本（仅当前文本，不修改原文）
export function backendChemSegments(res) {
  if (!res || res.ok === false) return []
  const arr = Array.isArray(res.segments) ? res.segments : []
  return arr.filter(x => x && x.original && x.latex).map(x => ({ original: String(x.original), latex: String(x.latex) }))
}

// ---------- V11.5 全局 LaTeX 规范化（纯函数；与宿主 FormulaNormalizer.cs 规则保持一致） ----------
// 目标：分式统一 \frac、分段函数 cases、上下标、根号、单位 Å / °、化学式与离子电荷。
// 只规范化公式/LaTeX 字符串，不回写 OCR 原文；输入无法识别时原样返回，绝不丢文本。

const NORM_UNI_SUP = { '⁰': '0', '¹': '1', '²': '2', '³': '3', '⁴': '4', '⁵': '5', '⁶': '6', '⁷': '7', '⁸': '8', '⁹': '9', '⁺': '+', '⁻': '-', 'ⁿ': 'n', 'ⁱ': 'i' }
const NORM_UNI_SUB = { '₀': '0', '₁': '1', '₂': '2', '₃': '3', '₄': '4', '₅': '5', '₆': '6', '₇': '7', '₈': '8', '₉': '9', '₊': '+', '₋': '-', 'ₐ': 'a', 'ₑ': 'e', 'ₒ': 'o', 'ₓ': 'x', 'ₕ': 'h', 'ₖ': 'k', 'ₗ': 'l', 'ₘ': 'm', 'ₙ': 'n', 'ₚ': 'p', 'ₛ': 's', 'ₜ': 't' }

function convertUniScripts(s, map, wrap) {
  let out = '', i = 0
  while (i < s.length) {
    if (map[s[i]]) {
      let j = i, run = ''
      while (j < s.length && map[s[j]]) { run += map[s[j]]; j++ }
      out += wrap + '{' + run + '}'
      i = j
    } else { out += s[i]; i++ }
  }
  return out
}

// 保护 \ce{...} / \pu{...} / \text{...} / \mathrm{...} 等内部内容，避免分式/化学式规则误改
function protectSpans(s, marker) {
  const spans = []
  const re = /\\(?:ce|pu|text|mathrm|mathbf|textbf|mathit|operatorname|unit|si)\{/g
  let m
  while ((m = re.exec(s))) {
    const close = m.index + m[0].length
    let depth = 1, j = close
    while (j < s.length && depth > 0) {
      if (s[j] === '\\') { j += 2; continue } // 转义 \{ \} 不计入配对
      if (s[j] === '{') depth++
      else if (s[j] === '}') depth--
      j++
    }
    spans.push(s.slice(m.index, j))
    s = s.slice(0, m.index) + marker + (spans.length - 1) + marker + s.slice(j)
    re.lastIndex = m.index + marker.length + String(spans.length - 1).length + marker.length
  }
  return { s, spans }
}

function restoreSpans(s, spans, marker) {
  spans.forEach((sp, idx) => {
    s = s.split(marker + idx + marker).join(sp)
  })
  return s
}

// 分式：裸斜杠分式 → \frac。先排除日期、单位词元、退化分母；宁可漏转也不误伤单位/日期。
function stripOuterPair(x) {
  return x.replace(/^\((.*)\)$/, '$1').replace(/^\[(.*)\]$/, '$1')
}

// 常见单位缩写词元（两侧都在表内即判定为单位斜杠，不转分式）
const UNIT_TOKENS = new Set(('mol mmol kmol g kg mg μg t L mL μL m cm mm μm km s ms min h N kN Pa kPa MPa J kJ kWh cal W kW V kV A mA Ω Hz MHz ppm ppb K C S T F Bq Gy Sv lx cd rad eV keV MeV rpm dB M mM').split(' '))

function normalizeFractions(s) {
  // 三段日期（YYYY/MM/DD、YY/MM/DD、MM/DD/YY，允许前后有任意非数字/非斜杠上下文）整段掩码保护，
  // a/b 规则不得从日期内部截取（避免 "日期 2024/06/15" 被打成 2024/0\frac{6}{15}）
  const dateRe = /(?<![\d/])\d{1,4}\/\d{1,2}\/\d{1,2}(?![\d/])/g
  const alt = [...UNIT_TOKENS].sort((a, b) => b.length - a.length).join('|')
  const group = '\\([^()]*\\)|\\[[^\\[\\]]*\\]'
  const unitRe = new RegExp('(' + alt + ')\\s*/\\s*(' + group + '|' + alt + ')(?![A-Za-z0-9])', 'g')
  const masked = []
  const maskedS = s
    .replace(dateRe, whole => { masked.push(whole); return '\u0002' + (masked.length - 1) + '\u0002' })
    .replace(unitRe, whole => { masked.push(whole); return '\u0002' + (masked.length - 1) + '\u0002' })
  // 数字段禁止前导 0，避免把日期 2024/06 误当分式
  const num = String.raw`(?:(?!0\d)\d{1,3}(?:\.\d+)?|[A-Za-zπθλμνρσφωΔΩ]|\([^/{}]+\)|\[[^/{}]+\])`
  const re = new RegExp('(' + num + ')\\s*/\\s*(' + num + ')(?![A-Za-z0-9])', 'g')
  let out = maskedS.replace(re, (whole, a, b) => {
    const A = a.trim(), B = b.trim()
    if (A === '' || B === '' || A === '0' || B === '0') return whole // 退化 / 除零不转
    return '\\frac{' + stripOuterPair(A) + '}{' + stripOuterPair(B) + '}'
  })
  out = out.replace(/\u0002(\d+)\u0002/g, (_, i) => masked[+i])
  return out
}

// 元素符号边界判定：单元素离子（Fe3+、Cu2+、Cl-）数字归电荷；多元素分子式（NO3-、SO42-）按下标/电荷拆分
function isSimpleIon(el, prev) {
  if (!ELEMENTS.has(el)) return false
  return prev === '' || /[ +\-(\[\]\\]/.test(prev)
}

// 单位：Å / ° / 化学式上下标与离子电荷
function normalizeUnitsAndChem(s) {
  // 0.4 Å / 0.4A → 0.4\,\text{Å}
  s = s.replace(/(\d(?:\.\d+)?)\s*Å/g, '$1\\,\\text{Å}')
  // 裸 A：仅小数/非整数数值按埃 Å（如 0.4 A）；整数 A 视为安培单位，不转（10 A 保留）
  s = s.replace(/(\d+\.\d+)\s+A(?![A-Za-z])/g, '$1\\,\\text{Å}')
  // 温度：37℃ / 25°C → ^{\circ}\mathrm{C}；90° → ^{\circ}
  s = s.replace(/(\d(?:\.\d+)?)\s*°C/g, '$1\\,^{\\circ}\\mathrm{C}')
  s = s.replace(/(\d(?:\.\d+)?)\s*℃/g, '$1\\,^{\\circ}\\mathrm{C}')
  s = s.replace(/(\d(?:\.\d+)?)\s*°/g, '$1\\,^{\\circ}')
  // 化学式：尾随数字 + 电荷。单元素离子数字归电荷；多元素分子式 ≥2 位时末位为电荷、其余为下标，单数字全为下标、电荷 ±1
  s = s.replace(/([A-Z][a-z]?)(\d+)([+-])(?=\s|$|\\)/g, (whole, el, digits, sign, idx) => {
    const prev = idx > 0 ? s[idx - 1] : ''
    let sub, sup
    if (isSimpleIon(el, prev)) { sub = ''; sup = digits + sign }
    else if (digits.length >= 2) { sub = digits.slice(0, -1); sup = digits.slice(-1) + sign }
    else { sub = digits; sup = sign }
    return el + (sub ? '_{' + sub + '}' : '') + '^{' + sup + '}'
  })
  // 无数字裸电荷：单元素离子（Cl-、OH-、Na+）与多元素词尾（CH3COO-）补 ±1 上标
  s = s.replace(/([A-Z][a-z]?)([+-])(?=\s|$|\\)/g, (whole, el, sign, idx) => {
    let body = '', tail = el
    if (!ELEMENTS.has(el) && el.length === 2 && ELEMENTS.has(el[1])) { body = el[0]; tail = el[1] }
    const prev = idx > 0 ? s[idx - 1] : ''
    if (/[A-Za-z0-9]/.test(prev) || isSimpleIon(tail, prev)) return body + tail + '^{' + sign + '}'
    return whole
  })
  // 配合物括号收尾电荷：[Fe(CN)6]3- → ]^{3-}
  s = s.replace(/\](\d*)([+-])(?=\s|$|\\)/g, (whole, digits, sign) => ']^{' + digits + sign + '}')
  // 剩余元素后数字转下标
  s = s.replace(/([A-Z][a-z]?)(\d+)(?![+-])(?=[A-Za-z\[\]()]|$|\s)/g, '$1_{$2}')
  // 括号后的计量数转下标：(NH3)4 → (NH3)_{4}
  s = s.replace(/\)(\d+)(?=[A-Za-z\[\]()]|$|\s)/g, ')_{$1}')
  return s
}

function normalizeCases(s) {
  // 统一 cases 换行间距；空环境不补造。guard 与规整正则同口径，兼容 \begin {cases} 带空格变体
  if (/\\begin\s*\{cases\}/.test(s)) {
    s = s.replace(/\\begin\s*\{cases\}/g, '\\begin{cases}')
    s = s.replace(/\\end\s*\{cases\}/g, '\\end{cases}')
    s = s.replace(/\\{2,}/g, ' \\\\ ')
  }
  return s
}

export function normalizeLatex(input) {
  const raw = String(input ?? '').trim()
  if (!raw) return ''
  if (raw.indexOf('\\') < 0 && !/[0-9/°ÅA+-⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻₀₁₂₃₄₅₆₇₈₉]/.test(raw)) return raw
  let s = raw
  const marker = ''
  const { s: protectedS, spans } = protectSpans(s, marker)
  let t = protectedS
  t = convertUniScripts(t, NORM_UNI_SUP, '^')
  t = convertUniScripts(t, NORM_UNI_SUB, '_')
  t = normalizeFractions(t)
  t = normalizeUnitsAndChem(t)
  t = normalizeCases(t)
  t = t.replace(/\s{2,}/g, ' ').trim()
  return restoreSpans(t, spans, marker)
}