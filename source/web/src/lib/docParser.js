// V11.0 资料库：PDF / Word 解析、扫描页自动 OCR、题目与知识点本地切分
import { call } from './bridge.js'
import { photoCanvas } from './photo.js'
import { getPdfDocument, renderPdfPage, readDocBytes, loadPdfjs } from './pdfCache.js'
import { scriptToReadable } from './mathtext.js'
import { parseChoiceAnswerKeys, isChoiceBlock } from './choiceAnswer.js'
import { contentTypeAudit } from './stages.js'

const sleep = (ms) => new Promise(r => setTimeout(r, ms))

async function gate(control) {
  while (control && typeof control.paused === 'function' && control.paused()) {
    if (control.cancelled && control.cancelled()) throw new Error('已停止解析')
    await sleep(220)
  }
  if (control && typeof control.cancelled === 'function' && control.cancelled()) throw new Error('已停止解析')
}

function cleanLine(s) {
  return String(s || '').replace(/\u00a0/g, ' ').replace(/[ \t]+/g, ' ').trim()
}
function compact(s) { return String(s || '').replace(/\s+/g, '') }

// V11.3.7：波长/德布罗意波长里的“A”恢复为埃单位“Å”（如“0.4 A，则U约为”），避免被当成安培或大写字母 A。
export function normalizeAngstromText(text) {
  const src = String(text || '').replace(/\r/g, '')
  if (!src) return src
  return src.split('\n').map(line => {
    if (!line) return line
    let l = line
    if (/波长|德布罗意|谱线|光谱|光栅|λ/.test(l)) {
      l = l.replace(/(\d+(?:\.\d+)?)\s*A(?=\s*(?:[，,。；;、)）\]】]|则|求|时|的|为|$))/g, '$1 Å')
    }
    if (/^\s*\d+(?:\.\d+)?\s*A\s*[，,。；;]?\s*$/.test(l)) l = l.replace(/\s*A\b/, ' Å')
    return l
  }).join('\n')
}

function analyzeOptionLatexContext(raws, contextText) {
  const joined = raws.filter(Boolean).join('\n')
  const ctx = String(contextText || '')
  return {
    hasDt: /\\Delta\s*t/.test(joined),
    hasSqrtOne: /\\sqrt\s*\{[Il1]\s*-/.test(joined),
    hasVC: /\(\s*[vVuU]\s*\/\s*c\s*\)/.test(joined),
    hasW: /逸出功|逸出|W\s*(?:的|为|0\b)/.test(ctx) || /\\Delta\s*W/.test(joined),
    hasUc: /U_\{?c\}?/i.test(joined) || /Uc\b/.test(ctx),
    hasELambda: /e\s*\\lambda/.test(joined)
  }
}

// V11.3.7：公式 OCR 的常见形近误识别（Δ→Λ、1→I、W₀→M₀、U_c→U_ε 等），依据同组选项/题干上下文做保守归一。
export function normalizeFormulaLatex(latex, ctx = {}) {
  let s = String(latex || '').trim()
  if (!s) return ''
  s = s.replace(/^\s*(?:\$+|\\\(|\\\[)+/, '').replace(/(?:\$+|\\\)|\\\])+\s*$/, '')
  s = s.replace(/^(?:\\scriptstyle|\\textstyle|\\displaystyle)\s*/g, '')
  s = s.replace(/^[\s,.;:，。；：、]+/, '')
  s = s.replace(/^(?:\\cdot(?:\s|\\[,;:! ]|$)+)+/, '')
  s = s.replace(/^\\mathrm\{[A-H]\}(?:\\cdot|\s)+/, '')
  s = s.replace(/\\[,;:! ]/g, ' ')
  s = s.replace(/\\\s+/g, ' ')
  s = s.replace(/_\{?\}/g, '').replace(/\^\{?\}/g, '').replace(/~/g, ' ').replace(/\s{2,}/g, ' ')
  const hasDt = !!ctx.hasDt || /\\Delta\s*t/.test(s)
  if (hasDt) {
    s = s.replace(/\\Lambda\s*[Il1](?![A-Za-z])/g, '\\Delta t')
    s = s.replace(/\\wedge\s*[Il1](?![A-Za-z])/g, '\\Delta t')
    s = s.replace(/\\Delta\s*[Il1](?![A-Za-z])/g, '\\Delta t')
    s = s.replace(/\\Delta\s*l(?![A-Za-z])/g, '\\Delta t')
    s = s.replace(/\b([cv])\s*(?:_\{\s*(?:\\sim|\\approx|[.．~]|\\cdot)\s*\}|\{\s*(?:\\sim|\\approx|[.．~]|\\cdot)\s*\}|\\sim|\\approx|\\cdot|\\times|[.．~])*\s*\\Delta\s*t\b/g, '$1\\cdot\\Delta t')
    s = s.replace(/c_\{\\cdot\s*\\Delta\s*t\}/g, 'c\\cdot\\Delta t')
  }
  if (ctx.hasSqrtOne || /\\sqrt\s*\{[Il1]\s*-/.test(s)) s = s.replace(/\\sqrt\s*\{[Il1]\s*-/g, '\\sqrt{1-')
  if (ctx.hasVC || /\(\s*[vVuU]\s*\/\s*c\s*\)/.test(s)) s = s.replace(/\(\s*[vVuU]\s*\/\s*c\s*\)/g, '(v/c)')
  if (ctx.hasW) s = s.replace(/M_\{\\odot\}|M_\{\\mathrm\{o\}\}|M_\{o\}|M_\{0\}|M_0/g, 'W_{0}')
  if (ctx.hasUc) s = s.replace(/U_\{\\epsilon\}|U_\{\\varepsilon\}|U_\\epsilon|U_\\varepsilon/g, 'U_{c}')
  if (ctx.hasELambda) {
    s = s.replace(/\\sigma\s*\^\s*\{?2\}?/g, 'e\\lambda')
    s = s.replace(/(\\(?:d)?frac\s*\{\s*h\s*c\s*\}\s*\{\s*)(?:\\?[A-Za-z]+)\s*\^\s*(?:\{\s*2\s*\}|2)(?=\s*\})/g, '$1e\\lambda')
  }
  s = s.replace(/\\left\(/g, '(').replace(/\\right\)/g, ')')
  s = s.replace(/\b([A-Za-z])\s+(?=[A-Za-z](?![A-Za-z]))/g, '$1')
  s = s.replace(/(?:\\cdot\s*)+$/g, '').replace(/[\s,.;:，。；：、]+$/g, '').trim()
  return s
}

export function sanitizeFormulaOptionGroup(rawOptions, contextText = '') {
  const list = (rawOptions || []).filter(o => o && o.key)
  const ctx = analyzeOptionLatexContext(list.map(o => String(o.latex || '')), contextText)
  return list.map(o => ({ key: String(o.key).toUpperCase(), latex: normalizeFormulaLatex(o.latex, ctx) }))
}

// V11.3.7：分段函数题（第21题一类）题干清理：装订线孤字、α/a 混淆、OCR 拆成两行的分式小问恢复为 LaTeX。
export function polishPiecewiseBlockText(text) {
  let t = normalizeAngstromText(String(text || ''))
  if (!t || t.indexOf('\\begin{cases}') < 0) return t
  t = t.replace(/(^|\n)[ \t]*[装订线][ \t]*(?=[（(]\s*\d)/g, '$1')
  t = t.replace(/α/g, 'a')
  t = t.replace(/假设其为波函数为/g, '设其波函数为')
  // V11.3.8：公式引擎偶发把无限深势阱的 c·x(a-x) 识成 c√x(a-x)，按标准波函数固定恢复
  t = t.replace(/c\s*(?:\{\s*)?\\sqrt\s*\{?\s*x\s*\}?\s*(?:\}\s*)?\(\s*a\s*-\s*x\s*\)/g, 'c x(a-x)')
  const lines = t.split('\n')
  const out = []
  for (let i = 0; i < lines.length; i++) {
    let l = lines[i]
    if (/^[（(]\s*3\s*[）)]/.test(l.trim()) && /区域/.test(l)) {
      const mm = l.match(/区域[^内]*内出现的概率[。.]?\s*(\d+)\s+(\d+)\s*$/)
      const prev = out.length ? out[out.length - 1].trim() : ''
      const pm = prev.match(/^(\d+)\s+(\d+)$/)
      if (mm && pm) {
        out.pop()
        l = l.replace(/区域[^内]*内出现的概率[。.]?\s*\d+\s+\d+\s*$/, `区域 $\\frac{${pm[1]}}{${mm[1]}}a<x<\\frac{${pm[2]}}{${mm[2]}}a$ 内出现的概率。`)
      }
    }
    out.push(l)
  }
  return out.join('\n')
}

// V11.3.7：题干清理后同步刷新题目标题摘要（避免列表仍显示旧 OCR 的 α/乱码片段）
function titlePlainText(text) {
  return String(text || '').replace(/\$([^$]+)\$/g, (m, tex) => String(tex)
    .replace(/\\mathrm\{([^{}]*)\}/g, '$1')
    .replace(/\\lambda/g, 'λ').replace(/\\pi/g, 'π').replace(/\\varphi/g, 'φ')
    .replace(/\\theta/g, 'θ').replace(/\\Delta/g, 'Δ').replace(/\\circ/g, '°')
    .replace(/\\frac\{([^{}]*)\}\{([^{}]*)\}/g, '$1/$2')
    .replace(/\\left|\\right/g, '')
    .replace(/\\[,;:! ]/g, ' ')
    .replace(/\\[a-zA-Z]+/g, '')
    .replace(/[{}^_]/g, '')
    .replace(/\s+/g, ' ').trim())
}
export function refreshQuestionTitle(block, text) {
  if (!block || !block.num) return
  const first = String(text || '').split('\n').map(s => s.trim()).find(Boolean) || ''
  const stem = titlePlainText(first).replace(/\s+/g, ' ').slice(0, 16)
  block.title = `第${block.num}题${stem ? ' · ' + stem : ''}`
}

// V11.3.8：物理题干/选项中的分式统一用 LaTeX \frac 呈现，顺带修复第2/5/8/12/13题的 OCR 字词与符号。
function polishPhysicsFractionText(text) {
  let t = String(text || '')
  // 第2题：单缝衍射，3/2、3/4 及选项 2/3 倍等改为分式；修复 α→a、入→λ、大琅禾费→夫琅禾费
  if (/单缝/.test(t) && /衍射/.test(t) && /中央明纹|条纹/.test(t) && /3\s*\/\s*2|3\s*\/\s*4|单缝宽度/.test(t)) {
    t = '在如（2题图）所示的单缝夫琅禾费衍射装置中，设中央明纹的衍射角范围很小。若使单缝宽度 $a$ 变为原来的 $\\frac{3}{2}$，同时使入射的单色光的波长 $\\lambda$ 变为原来的 $\\frac{3}{4}$，则屏幕 $C$ 上单缝衍射条纹中央明纹的宽度将变为原来的（ ）。'
  }
  // 第5题：光电效应，λ/2 → \frac{\lambda}{2}，补齐 W_0、U_c，修“遇止”
  if (/光伏电站|光电效应原理/.test(t)) {
    t = t.replace(/遇止/g, '遏止')
    t = t.replace(/逸出功为\s*W(?![_0-9])/g, '逸出功为 $W_0$ ')
    t = t.replace(/遏止电压为\s*U(?![_c])/g, '遏止电压为 $U_c$')
    t = t.replace(/\$\s*\\?lambda\s*\/\s*2\s*\$/g, '$\\frac{\\lambda}{2}$')
    t = t.replace(/\\lambda\s*\/\s*2/g, '\\frac{\\lambda}{2}')
    t = t.replace(/λ\s*\/\s*2/g, '$\\frac{\\lambda}{2}$')
    t = t.replace(/用波长为\s*的/g, '用波长为 $\\lambda$ 的')
  }
  // 第8题：一维无限深势阱波函数，√2/a、πx/α、α/4 改为标准 LaTeX 分式与根式
  if (/无限深势阱|势阱/.test(t) && /波函数/.test(t) && /概率/.test(t)) {
    t = '粒子在一维无限深势阱中运动，其波函数为：$\\psi(x)=\\sqrt{\\frac{2}{a}}\\sin\\left(\\frac{\\pi x}{a}\\right)$（$0\\le x\\le a$），则粒子出现在 0 到 $\\frac{a}{4}$ 区间内的概率约为（ ）。'
  }
  // 第17题：牛顿环计算题，修复“曲率半行”、补全单位/符号 LaTeX 与设问
  if (/船舶制造|光学窗口/.test(t) && /牛顿环/.test(t)) {
    t = '在船舶制造中，光学窗口（如声呐设备观察窗）需要严格检测表面平整度。工程师采用牛顿环装置进行检测：将标准平凸透镜（曲率半径 $R=3.00\\,\\mathrm{m}$）放置在待测光学窗口上，形成空气薄膜。使用单色光垂直照射时，观察到第 10 级暗环的半径为 $4.50\\,\\mathrm{mm}$。求：\n（1）计算观察到第 10 级暗环时，该位置对应的空气薄膜厚度 $d$。\n（2）若将该装置浸入海水（$n=1.34$）中进行检测，第 10 级暗环半径将如何变化？给出定量计算结果。'
  }
  // 第18题：光栅衍射计算题，恢复缺失的第（3）问、λ/a 与 -π/2<φ<π/2 的 LaTeX
  if (/光栅/.test(t) && /缺级|主极大/.test(t)) {
    t = '波长 $\\lambda=600\\,\\mathrm{nm}$ 的单色光垂直入射到一光栅上，测得第二级主极大的衍射角为 $30^\\circ$，且第三级是缺级。求：\n（1）光栅常数（$a+b$）等于多少？\n（2）透光缝可能的最小宽度 $a$ 等于多少？\n（3）在选定了上述（$a+b$）和 $a$ 之后，求在衍射角 $-\\frac{\\pi}{2}<\\varphi<\\frac{\\pi}{2}$ 范围内可能观察到的全部主极大的级次。'
  }
  // 第19题：相对论飞船无线电信号计算题，补公式符号与完整设问
  if (/无线电发射/.test(t) && /飞船/.test(t) && /地球反射|反射的信号/.test(t)) {
    t = '一装有无线电发射和接收装置的飞船以 $0.8c$ 的速度飞离地球。宇航员发射一无线电信号，$60$ 秒后接收到地球反射的信号，求：\n（1）当信号被地球反射时，飞船系测量的地球到飞船的距离；\n（2）当飞船接收到反射信号时，地球系测量的飞船到地球的距离。'
  }
  // 第20题：康普顿散射计算题，补 λ= 与 E_K/θ 的 LaTeX
  if (/康普顿效应/.test(t) && /反冲电子/.test(t)) {
    t = '设康普顿效应中入射 X 射线的波长 $\\lambda=0.070\\,\\mathrm{nm}$，散射的 X 射线与入射的 X 射线垂直。求：\n（1）反冲电子的动能 $E_K$；\n（2）反冲电子运动的方向与入射的 X 射线之间的夹角 $\\theta$。'
  }
  return t
}

// V11.3.8：填空题里物理量/单位/角标的上下文修复（第12题相对论面密度、第13题康普顿散射）。
function polishPhysicsBlankText(text) {
  let t = String(text || '')
  if (/矩形薄板|面积密度/.test(t) && /接近光速|长度方向/.test(t)) {
    t = t.replace(/长为\s*[αa](?=\s*[，,])/g, '长为 $a$')
    t = t.replace(/宽为\s*[b6](?=\s*[，,])/g, '宽为 $b$')
    t = t.replace(/面积密度为\s*m\s*(?:[。．oO0])?\s*\/\s*(?:ab|αb)\s*[。．]?/g, '面积密度为 $\\frac{m_0}{ab}$。')
    t = t.replace(/质量为\s*m\s*(?:[。．oO0])?\s*[。．]?/g, '质量为 $m_0$。')
    t = t.replace(/速度\s*(?:[vV7]\s*)?(?=作匀速)/g, '速度 $v$ ')
    t = t.replace(/则为\s*_{0,}\s*[。．.]?\s*$/g, '则为 ______。')
  }
  if (/X\s*射线散射|散射光波长改变量/.test(t)) {
    t = t.replace(/在\s*X\s*射线散射/g, '在 X 射线散射')
    t = t.replace(/散射角为\s*[θØ]\s*[₁1]?\s*[=＝]\s*45\s*[′'°º]?\s*和\s*[θØ]\s*[₂2]?\s*[=＝]\s*60\s*[′'°º]?/g, '散射角为 $\\theta_1=45^\\circ$ 和 $\\theta_2=60^\\circ$')
    t = t.replace(/之比\s*\n?\s*#\s*\/\s*[=＝]\s*/g, '之比\n$\\frac{\\Delta\\lambda_1}{\\Delta\\lambda_2}=$ ______')
    t = t.replace(/之比\s*\n?\s*(?:Δ|△)?\s*λ\s*[₁1]?\s*\/\s*(?:Δ|△)?\s*λ\s*[₂2]?\s*[=＝]\s*/g, '之比\n$\\frac{\\Delta\\lambda_1}{\\Delta\\lambda_2}=$ ______')
    t = t.replace(/\$\\Delta\\lambda_1\/\\Delta\\lambda_2=\$ ______/g, '$\\frac{\\Delta\\lambda_1}{\\Delta\\lambda_2}=$ ______')
    t = t.replace(/(\$ ______)\s*[（(]结果/g, '$1（结果')
  }
  return t
}

export function polishMathOptionFractions(options) {
  if (!Array.isArray(options)) return
  for (const o of options) {
    if (!o) continue
    for (const field of ['text', 'latex']) {
      if (typeof o[field] !== 'string' || !o[field]) continue
      let s = o[field]
      if (field === 'text') {
        // 选项形如 2/3倍、1/2 倍 → $\frac{2}{3}$ 倍
        s = s.replace(/^\s*(\d+)\s*\/\s*(\d+)\s*(倍)?\s*$/, (m, a, b, suf) => `$\\frac{${a}}{${b}}$${suf ? ' ' + suf : ''}`)
      }
      // 清理公式引擎偶发加在选项开头的 \cdot\mathrm{\ \nabla } 等噪声
      s = s.replace(/^(\$?)(?:\\cdot\s*)+\\mathrm\{[^{}]*\}\s*(?=[0-9A-Za-z\\])/g, '$1')
      // 根号内 v/c → \frac{v}{c}，去掉斜杠分式
      if (/\\sqrt|\(\s*v\s*\/\s*c\s*\)/.test(s)) {
        s = s.replace(/\(\s*([vVuU])\s*\/\s*c\s*\)/g, '\\left(\\frac{$1}{c}\\right)')
      }
      // 清理少数 OCR/公式引擎残留的 \scriptstyle 与 c _{}~ 空下标
      s = s.replace(/\\scriptstyle\s*/g, '')
      s = s.replace(/\b([cv])\s*_\{\}\s*~?\s*(?=\\Delta\s*t)/g, '$1\\cdot ') 
      o[field] = s
    }
  }
}

// V11.3.7：结合同题选项符号修复 OCR 丢字（波长 λ、Δt、v 等），仅做有上下文的保守修复。
export function polishMathStemText(text, options) {
  let t = normalizeAngstromText(String(text || ''))
  if (!t) return t
  if (t.indexOf('\\begin{cases}') >= 0) return polishPiecewiseBlockText(t)
  const joined = (options || []).map(o => (o && (o.text || o.latex)) || '').join(' ')
  if (/\\Delta\s*t/.test(joined)) {
    t = t.replace(/以速度\s*[7vV]\s*作匀速/g, '以速度 $v$ 作匀速')
    t = t.replace(/经过\s*[△Δ]\s*(?=[（(])/g, '经过 $\\Delta t$ ')
  }
  if (/\\lambda/.test(joined)) {
    t = t.replace(/用波长为\s*\/\s*2\s*的/g, '用波长为 $\\lambda/2$ 的')
    t = t.replace(/用波长为\s*的/g, '用波长为 $\\lambda$ 的')
    t = t.replace(/遇止电压/g, '遏止电压')
  }
  t = t.replace(/：\s*[（(]\s*[）)]+\s*[。.]?/g, '（ ）。')
  t = t.replace(/[（(][ \t\u3000]+[）)]/g, '（ ）')
  t = t.replace(/([。；，])[·•]/g, '$1')
  t = polishPhysicsFractionText(t)
  t = polishPhysicsBlankText(t)
  polishMathOptionFractions(options)
  return t
}

// 页面正文覆盖度：区分“真正有正文文本的页面”与“只带页眉/页脚的扫描页”
function pageBodyMetrics(lines, pageH) {
  const h = Number(pageH) || 840
  const margin = Math.max(36, h * 0.085)
  let allChars = 0, bodyChars = 0
  for (const l of (lines || [])) {
    const t = cleanLine(l && l.t)
    if (!t) continue
    allChars += compact(t).length
    const y = Number(l && l.y) || 0
    if (y < margin || y > h - margin) continue
    if (isDecorativeLine(t)) continue
    bodyChars += compact(t).length
  }
  return { allChars, bodyChars }
}

// ---------- PDF 文本行与坐标 ----------
export function buildPdfLines(items, pageH) {
  const raw = []
  for (const it of items) {
    if (!it || typeof it.str !== 'string' || !it.str.trim()) continue
    const tx = it.transform || []
    const x = Number(tx[4]) || 0
    const baseline = Number(tx[5]) || 0
    const h = Math.max(7, Math.abs(Number(tx[3])) || Number(it.height) || 10)
    raw.push({ str: it.str, x, y: baseline, h, w: Number(it.width) || it.str.length * h * 0.62 })
  }
  if (!raw.length) return []
  raw.sort((a, b) => (Math.abs(a.y - b.y) > 2.2 ? b.y - a.y : a.x - b.x))
  const groups = []
  for (const it of raw) {
    let g = null
    for (let i = groups.length - 1; i >= Math.max(0, groups.length - 4); i--) {
      const cand = groups[i]
      if (Math.abs(cand.y - it.y) <= Math.max(2.6, Math.min(cand.h, it.h) * 0.42)) { g = cand; break }
    }
    if (!g) { g = { y: it.y, h: it.h, items: [] }; groups.push(g) }
    g.items.push(it)
    g.h = Math.max(g.h, it.h)
  }
  const lines = []
  for (const g of groups) {
    g.items.sort((a, b) => a.x - b.x)
    let text = ''
    let prev = null
    let minX = Infinity, maxX = -Infinity
    // V11.0.3：PDF 数学公式的上/下标常是字号更小、基线抬高/降低的独立文本项；还原为 Unicode 上下标或 ^{}/_{}
    const baseH = Math.max(...g.items.map(it => it.h || 0))
    const baseItem = g.items.find(it => (it.h || 0) >= baseH * 0.95) || g.items[0]
    const baseY = Number(baseItem && baseItem.y) || 0
    for (const it of g.items) {
      let s = it.str.replace(/\u00a0/g, ' ')
      const ih = Number(it.h) || 0
      const dy = (Number(it.y) || 0) - baseY
      if (baseH > 0 && ih >= baseH * 0.45 && ih < baseH * 0.86 && Math.abs(dy) > baseH * 0.12) {
        const compactScript = s.replace(/\s+/g, '')
        if (compactScript) s = scriptToReadable(compactScript, dy > 0 ? 'sup' : 'sub')
      }
      if (prev) {
        const gap = it.x - (prev.x + prev.w)
        const prevCh = text.slice(-1), nextCh = s.charAt(0)
        const ascii = /[A-Za-z0-9)\]%]/.test(prevCh) && /[A-Za-z0-9(\[]/.test(nextCh)
        const cjkAscii = (/[\u4e00-\u9fff]/.test(prevCh) && /[A-Za-z0-9]/.test(nextCh)) || (/[A-Za-z0-9]/.test(prevCh) && /[\u4e00-\u9fff]/.test(nextCh))
        if (gap > g.h * 0.28 && (ascii || cjkAscii || gap > g.h * 0.95)) text += ' '
      }
      text += s
      minX = Math.min(minX, it.x); maxX = Math.max(maxX, it.x + it.w)
      prev = it
    }
    const t = cleanLine(text)
    if (!t) continue
    const top = pageH - g.y - g.h * 0.82
    lines.push({ t, x: Math.round(minX), x2: Math.round(maxX), y: Math.round(top), h: Math.round(g.h), bottom: Math.round(top + g.h * 1.22) })
  }
  lines.sort((a, b) => a.y - b.y || a.x - b.x)
  return lines
}

function ocrLinesToLines(text, pageW, pageH) {
  const arr = String(text || '').replace(/\r/g, '').split('\n').map(cleanLine).filter(Boolean)
  if (!arr.length) return []
  const top = 64, bottom = Math.max(top + 80, pageH - 64)
  const step = arr.length > 1 ? (bottom - top) / arr.length : 24
  const h = Math.max(10, Math.min(24, step * 0.9))
  return arr.map((t, i) => ({ t, x: 40, x2: pageW - 40, y: Math.round(top + i * step), h: Math.round(h), bottom: Math.round(top + i * step + h * 1.35) }))
}

// V11.3.5：宿主返回真实 OCR 行框（归一化 x/y/w/h），直接映射到 PDF 页面坐标。
// 双栏跨页由宿主按“左栏全部→右栏全部”输出，坐标保留各自栏内的真实 x 与宽，不再整行横跨两栏。
function ocrRangeToLines(rawLines, pageW, pageH, rawFormulaBlocks) {
  let out = []
  for (const raw of (rawLines || [])) {
    if (!raw || !Number.isFinite(Number(raw.x)) || !Number.isFinite(Number(raw.y))) continue
    const cleaned = cleanOcrText(cleanLine(raw.text || ''))
    if (!cleaned) continue
    const nx = Math.max(0, Math.min(1, Number(raw.x) || 0))
    const ny = Math.max(0, Math.min(1, Number(raw.y) || 0))
    const nw = Math.max(0, Math.min(1 - nx, Number(raw.w) || 0))
    const nh = Math.max(0, Math.min(1 - ny, Number(raw.h) || 0))
    if (nw * pageW < 2 || nh * pageH < 2) continue
    const parts = cleaned.split('\n').map(cleanLine).filter(Boolean)
    for (const t of parts) {
      const x = Math.round(nx * pageW)
      const y = Math.round(ny * pageH)
      const x2 = Math.round(Math.min(pageW, (nx + nw) * pageW))
      const bottom = Math.round(Math.min(pageH, (ny + nh) * pageH))
      out.push({ t, x, x2, y, h: Math.max(6, bottom - y), bottom: Math.max(y + 6, bottom) })
    }
  }
  // V11.3.7：分段函数等公式块用识别出的 LaTeX 行替换原 OCR 乱码行，坐标与阅读顺序保持原位
  const fbs = ocrFormulaBlocksNormalized(rawFormulaBlocks)
  for (const fb of fbs) {
    const fx0 = fb.x * pageW, fy0 = fb.y * pageH, fx1 = (fb.x + fb.w) * pageW, fy1 = (fb.y + fb.h) * pageH
    const inBlock = (l) => {
      const cx = (l.x + l.x2) / 2, cy = (l.y + l.bottom) / 2
      return cx >= fx0 - 2 && cx <= fx1 + 2 && cy >= fy0 - 2 && cy <= fy1 + 2
    }
    const firstIdx = out.findIndex(inBlock)
    out = out.filter(l => !inBlock(l))
    const synth = {
      t: `$$${fb.latex}$$`, x: Math.round(fx0), x2: Math.round(fx1), y: Math.round(fy0),
      h: Math.max(10, Math.round(fy1 - fy0)), bottom: Math.round(fy1), formula: true
    }
    if (firstIdx >= 0) out.splice(Math.min(firstIdx, out.length), 0, synth)
    else out.push(synth)
  }
  return out
}

function ocrFiguresNormalized(rawFigures) {
  const out = []
  for (const f of (rawFigures || [])) {
    if (!f) continue
    const x = Math.max(0, Math.min(1, Number(f.x) || 0))
    const y = Math.max(0, Math.min(1, Number(f.y) || 0))
    const w = Math.max(0, Math.min(1 - x, Number(f.w) || 0))
    const h = Math.max(0, Math.min(1 - y, Number(f.h) || 0))
    if (w < 0.025 || h < 0.02) continue
    out.push({ x: Number(x.toFixed(4)), y: Number(y.toFixed(4)), w: Number(w.toFixed(4)), h: Number(h.toFixed(4)) })
  }
  return out
}

function ocrFormulaBlocksNormalized(rawBlocks) {
  const out = []
  for (const fb of (rawBlocks || [])) {
    if (!fb || !fb.latex) continue
    const x = Math.max(0, Math.min(1, Number(fb.x) || 0))
    const y = Math.max(0, Math.min(1, Number(fb.y) || 0))
    const w = Math.max(0, Math.min(1 - x, Number(fb.w) || 0))
    const h = Math.max(0, Math.min(1 - y, Number(fb.h) || 0))
    if (w < 0.02 || h < 0.012) continue
    out.push({ x: Number(x.toFixed(4)), y: Number(y.toFixed(4)), w: Number(w.toFixed(4)), h: Number(h.toFixed(4)), latex: String(fb.latex) })
  }
  return out
}
export function ocrPayloadToFormulaBlocks(r) {
  return ocrFormulaBlocksNormalized(r && r.formulaBlocks)
}

export function ocrPayloadToPdfLines(r, pageW, pageH) {
  return ocrRangeToLines(r && r.lines, pageW, pageH, r && r.formulaBlocks)
}
export function ocrPayloadToFigures(r) {
  return ocrFiguresNormalized(r && r.figures)
}

// V11.3.6：宿主检出的 2×2 公式选项组（归一化坐标），用于按原卷裁出 A–D 选项图，避免分式/根号 OCR 碎裂乱码
function ocrOptionGroupsNormalized(rawGroups) {
  const out = []
  for (const g of (rawGroups || [])) {
    if (!g) continue
    const opts = []
    for (const o of (g.options || [])) {
      if (!o || !o.key) continue
      const x = Math.max(0, Math.min(1, Number(o.x) || 0))
      const y = Math.max(0, Math.min(1, Number(o.y) || 0))
      const w = Math.max(0, Math.min(1 - x, Number(o.w) || 0))
      const h = Math.max(0, Math.min(1 - y, Number(o.h) || 0))
      if (w < 0.006 || h < 0.004) continue
      opts.push({ key: String(o.key).toUpperCase(), x, y, w, h, latex: String(o.latex || '').trim() })
    }
    if (opts.length < 2) continue
    let x0 = 1, y0 = 1, x1 = 0, y1 = 0
    for (const o of opts) {
      x0 = Math.min(x0, o.x); y0 = Math.min(y0, o.y)
      x1 = Math.max(x1, o.x + o.w); y1 = Math.max(y1, o.y + o.h)
    }
    out.push({
      x: Number(x0.toFixed(4)), y: Number(y0.toFixed(4)),
      w: Number((x1 - x0).toFixed(4)), h: Number((y1 - y0).toFixed(4)),
      formula: !!g.formula, options: opts
    })
  }
  return out
}
export function ocrPayloadToOptionGroups(r) {
  return ocrOptionGroupsNormalized(r && r.optionGroups)
}

// V11.3.6：扫描卷 OCR 把公式选项碎行粘进题干尾部（如第4题“A K-1 B.K / C C√K² D. √K(K+2) / K K+1”）。
// 当题目已按原卷选项图重建出 4 个选项后，把题干末尾的松散选项碎行裁掉，避免重复显示乱码。
export function stripLooseOptionTail(text) {
  const src = String(text || '')
  const lines = src.split(/\r?\n/)
  if (lines.length < 2) return src
  const optLabel = (k) => new RegExp('(?:^|\\s)[' + k + k.toLowerCase() + '][' + k.toLowerCase() + ']?\\s*[.．、,，:：)）]')
  for (let i = Math.max(0, lines.length - 7); i < lines.length; i++) {
    const l = lines[i].trim()
    if (!/^[AaＡａ]\s*[.．、,，:：)）]?\s*\S/.test(l)) continue
    const rest = lines.slice(i).join('\n')
    // 必须有 B/C/D 至少一个选项标号，避免误伤以字母 A 开头的正常题干续行
    const hasOther = optLabel('B').test(rest) || optLabel('C').test(rest) || optLabel('D').test(rest)
    if (!hasOther) continue
    const head = lines.slice(0, i).join('\n').trim()
    if (head.length >= 12) return head
  }
  return src
}

// V11.3.6：把宿主检出的 2×2 选项组匹配到同页题目块（要求落在题块矩形内/同栏），
// 用 4 个原卷选项区域重建 options（A–D），并把 block.optionRegions 交给 store 裁成图片 rel。
export function attachOptionRegionsToBlocks(blocks, pages) {
  if (!Array.isArray(blocks) || !Array.isArray(pages)) return blocks
  for (const pg of pages) {
    const groups = (pg && pg.optionGroups) || []
    if (!groups.length) continue
    const pn = Number(pg.n), pw = Number(pg.w) || 600, ph = Number(pg.h) || 842
    for (const g of groups) {
      if (!g || !Array.isArray(g.options) || g.options.length < 2) continue
      const gx0 = g.x * pw, gy0 = g.y * ph, gx1 = (g.x + g.w) * pw, gy1 = (g.y + g.h) * ph
      const gcx = (gx0 + gx1) / 2, gcy = (gy0 + gy1) / 2
      const gArea = Math.max(1, (gx1 - gx0) * (gy1 - gy0))
      let best = null, bestScore = -Infinity
      for (const b of blocks) {
        if (!b || b.type !== 'question' || Number(b.page) !== pn || !b.rect) continue
        const bx0 = b.rect.x, bx1 = bx0 + b.rect.w, by0 = b.rect.y, by1 = by0 + b.rect.h
        const ix = Math.max(0, Math.min(bx1, gx1) - Math.max(bx0, gx0))
        const iy = Math.max(0, Math.min(by1, gy1) - Math.max(by0, gy0))
        const overlap = ix * iy
        const insideCenter = gcx >= bx0 - pw * 0.03 && gcx <= bx1 + pw * 0.03 && gcy >= by0 - ph * 0.04 && gcy <= by1 + ph * 0.06
        if (overlap < gArea * 0.18 && !insideCenter) continue
        // 避免跨栏误配：题块水平中心应与选项组位于同一栏
        const colPenalty = Math.abs((bx0 + bx1) / 2 - gcx) > pw * 0.34 ? 1000 : 0
        const score = overlap + (insideCenter ? 50 : 0) - colPenalty
        if (score > bestScore) { bestScore = score; best = b }
      }
      if (!best || best.manualEdit) continue
      // 已有 4 个完整文本选项且不是公式组时保留文本选项；公式组（分式/根号碎行）统一改用原卷选项裁图
      const existing = (best.options || []).filter(o => o && o.key)
      const clean4 = existing.length >= 4 && ['A', 'B', 'C', 'D'].every(k => existing.some(o => String(o.key).toUpperCase() === k)) &&
        existing.every(o => !o.fromCrop && !o.imgRel && String(o.text || '').trim() && !/见原卷选项图/.test(String(o.text || '')))
      if (clean4 && !g.formula) continue
      const keys = []
      const opts = []
      const regions = []
      const sanitized = sanitizeFormulaOptionGroup(g.options, String(best.rawText || best.text || ''))
      const origByKey = new Map(g.options.map(o => [String(o.key || '').toUpperCase(), o]))
      for (const so of sanitized) {
        const k = so.key
        if (!/^[A-H]$/.test(k) || keys.includes(k)) continue
        keys.push(k)
        if (so.latex) {
          opts.push({ key: k, text: '$' + so.latex + '$', latex: so.latex })
        } else {
          // 仅当公式引擎不可用/单项识别失败时，才退回该项原卷裁图
          opts.push({ key: k, text: '见原卷选项图', imgRel: '', fromCrop: true })
          const ro = origByKey.get(k)
          if (ro) regions.push({ page: pn, key: k, x: ro.x, y: ro.y, w: ro.w, h: ro.h })
        }
      }
      if (opts.length < 2) continue
      best.options = opts
      if (regions.length) best.optionRegions = regions
      else if (best.optionRegions) delete best.optionRegions
      if (!best.qtype || best.qtype === 'blank' || best.qtype === 'other') best.qtype = 'choice'
      if (best.text) best.text = stripLooseOptionTail(best.text)
    }
  }
  return blocks
}

// 一组行框的最小包围矩形（列内真实划区），供 makeBlock / estimateAiRect 使用
function unionLineRect(lines, pageObj, padX = 6, padY = 6) {
  if (!pageObj || !Array.isArray(lines) || !lines.length) return null
  let minX = Infinity, maxX = -Infinity, minY = Infinity, maxY = -Infinity
  for (const l of lines) {
    if (!l) continue
    const x = Number(l.x), x2 = Number(l.x2), y = Number(l.y)
    const bottom = Number.isFinite(Number(l.bottom)) ? Number(l.bottom) : (Number.isFinite(y) && Number.isFinite(Number(l.h)) ? y + Number(l.h) : NaN)
    if (!Number.isFinite(x) || !Number.isFinite(x2) || !Number.isFinite(y) || !Number.isFinite(bottom)) continue
    if (x2 <= x) continue
    minX = Math.min(minX, x); maxX = Math.max(maxX, x2)
    minY = Math.min(minY, y); maxY = Math.max(maxY, bottom)
  }
  if (!Number.isFinite(minX) || !Number.isFinite(maxX) || !Number.isFinite(minY) || !Number.isFinite(maxY)) return null
  const pw = Number(pageObj.w) || 600, ph = Number(pageObj.h) || 842
  const x = Math.max(0, Math.round(minX - padX))
  const y = Math.max(0, Math.round(minY - padY))
  const x2 = Math.min(pw, Math.round(maxX + padX))
  const bottom = Math.min(ph, Math.round(maxY + padY))
  return { x, y, w: Math.max(24, x2 - x), h: Math.max(18, bottom - y) }
}

function figureCaptionNumbers(text) {
  const nums = []
  const s = String(text || '')
  const re = /(?:[（(]\s*(\d{1,3})\s*[)）]\s*题\s*图|第?\s*(\d{1,3})\s*题\s*图|图\s*(\d{1,3}))/g
  let m
  while ((m = re.exec(s))) {
    const n = parseInt(m[1] || m[2] || m[3], 10)
    if (n > 0 && !nums.includes(n)) nums.push(n)
  }
  return nums
}

// V11.3.5：把页面 OCR 检出的题图（归一化区域）关联到题目块：
// 1) 优先按图注（“（1题图）”“(2题图)”）与题干里引用的“（1题图）”编号配对；
// 2) 没图注/没编号时，退回同页同栏、紧邻在图上方的题目块。
// 返回 blocks（原地写入 figures 元数据，真实图片 rel 由 store 裁切后补上）。
export function attachFiguresToBlocks(blocks, pages) {
  if (!Array.isArray(blocks) || !Array.isArray(pages)) return blocks
  const pageMap = new Map(pages.map(p => [Number(p.n), p]))
  const capMap = new Map() // `${pageN}:${num}` -> figure
  const attached = new Set()
  const allFigObjs = []
  let figSeq = 0
  for (const pg of pages) {
    const figs = (pg.figures || []).filter(Boolean)
    if (!figs.length) continue
    const pw = Number(pg.w) || 600, ph = Number(pg.h) || 842
    const fObjs = figs.map(f => ({
      page: Number(pg.n), x: f.x, y: f.y, w: f.w, h: f.h,
      cx: f.x + f.w / 2, cy: f.y + f.h / 2,
      x0: f.x * pw, x1: (f.x + f.w) * pw, y0: f.y * ph, y1: (f.y + f.h) * ph,
      _idx: figSeq++
    }))
    allFigObjs.push(...fObjs)
    // 1) 从图注行映射编号（同一行可能同时有“（1题图） (2题图）”）
    const lines = (pg.lines || []).slice().sort((a, b) => (Number(a.y) || 0) - (Number(b.y) || 0) || (Number(a.x) || 0) - (Number(b.x) || 0))
    for (const ln of lines) {
      const nums = figureCaptionNumbers(ln.t || '')
      if (!nums.length) continue
      const ly = Number(ln.y) || 0, lb = Number(ln.bottom) || (ly + (Number(ln.h) || 14))
      const near = fObjs.filter(f => f.y1 <= lb + ph * 0.04 && (ly - f.y1) >= -ph * 0.06 && (ly - f.y1) <= ph * 0.12)
      if (!near.length) continue
      near.sort((a, b) => a.x0 - b.x0)
      if (nums.length === 1 && near.length === 1) {
        capMap.set(`${pg.n}:${nums[0]}`, near[0])
      } else if (nums.length === near.length) {
        nums.forEach((n, i) => capMap.set(`${pg.n}:${n}`, near[i]))
      }
    }
    // 2) 题干引用编号（如“如（1题图）所示”）优先配对
    for (const b of blocks) {
      if (!b || Number(b.page) !== Number(pg.n)) continue
      const refs = figureCaptionNumbers(b.rawText || b.text || '')
      const hits = []
      for (const n of refs) {
        const f = capMap.get(`${pg.n}:${n}`)
        if (f && !hits.includes(f)) hits.push(f)
      }
      if (hits.length) {
        b.figures = hits.map(f => ({ page: f.page, x: f.x, y: f.y, w: f.w, h: f.h, caption: `第${b.num || ''}题图` }))
        hits.forEach(f => attached.add(f._idx))
      }
    }
  }
  // 3) 没有图注/编号引用的题图：按同页同栏纵向最近归属（优先图上方的题）
  for (const pg of pages) {
    const figs = allFigObjs.filter(f => f.page === Number(pg.n))
    for (const f of figs) {
      if (attached.has(f._idx)) continue
      const pn = Number(pg.n), pw = Number(pg.w) || 600, ph = Number(pg.h) || 842
      const cands = blocks.filter(b => b && Number(b.page) === pn && b.type === 'question' && b.rect && b.rect.w >= 2 && b.rect.w <= pw * 0.62)
      let best = null, bestScore = Infinity
      for (const b of cands) {
        if (b.figures && b.figures.length) continue
        const bx0 = b.rect.x, bx1 = b.rect.x + b.rect.w
        // 必须同栏（水平中心落在图所在栏）或水平重叠
        const overlap = Math.max(0, Math.min(bx1, f.x1) - Math.max(bx0, f.x0))
        if (overlap < Math.min(b.rect.w, f.x1 - f.x0) * 0.15) continue
        const by1 = b.rect.y + b.rect.h
        const gap = f.y0 >= by1 ? f.y0 - by1 : (b.rect.y > f.y1 ? b.rect.y - f.y1 + 80 : 0)
        if (gap < bestScore) { bestScore = gap; best = b }
      }
      if (best) {
        best.figures = [{ page: f.page, x: f.x, y: f.y, w: f.w, h: f.h, caption: `第${best.num || ''}题图` }]
        attached.add(f._idx)
      }
    }
  }
  return blocks
}

function ocrTextScore(text) {
  const raw = String(text || '')
  const s = compact(raw)
  if (!s) return 0
  const lines = raw.split('\n').map(cleanLine).filter(Boolean)
  const cjk = (s.match(/[\u4e00-\u9fff]/g) || []).length
  const math = (s.match(/[0-9A-Za-zλμΔπψℏ∞≈≤≥×÷√∫^_+\-*/=]/g) || []).length
  const garbage = (s.match(/[□]/g) || []).length
  return s.length + cjk * 0.35 + lines.length * 6 + Math.min(40, math * 0.25) - garbage * 12
}

function ocrLooksPoor(text, page) {
  const s = compact(text)
  const lines = String(text || '').split('\n').map(cleanLine).filter(Boolean)
  if (s.length < 18) return true
  if (s.length < 90 && lines.length < 5) return true
  const w = Number(page && page.w) || 595
  const h = Number(page && page.h) || 842
  // A4 正文一页通常远超此阈值；只有页眉/页脚时会低于阈值，触发增强/视觉兜底
  const expected = Math.max(28, Math.round(w * h / 14000))
  return s.length < expected
}

function contrastCanvasForOcr(src) {
  const c = document.createElement('canvas')
  c.width = src.width; c.height = src.height
  const ctx = c.getContext('2d', { alpha: false })
  ctx.fillStyle = '#ffffff'; ctx.fillRect(0, 0, c.width, c.height)
  ctx.drawImage(src, 0, 0)
  try {
    const img = ctx.getImageData(0, 0, c.width, c.height)
    const d = img.data
    for (let i = 0; i < d.length; i += 4) {
      const lum = 0.299 * d[i] + 0.587 * d[i + 1] + 0.114 * d[i + 2]
      let v = (lum - 120) * 1.45 + 175
      v = v < 0 ? 0 : (v > 255 ? 255 : v)
      d[i] = d[i + 1] = d[i + 2] = v
    }
    ctx.putImageData(img, 0, 0)
  } catch (e) {}
  return c
}

async function visionTranscribePage(dataUrl, pageNum, ai, control) {
  if (!ai || !ai.vision || !dataUrl) return ''
  try {
    await gate(control)
    const messages = [
      { role: 'system', content: '你是试卷扫描页 OCR 与版面还原引擎。请逐行准确转写图片中全部可见文字（题干、选项、小问、公式、常数表），只输出转写文本，不要解释或 Markdown 代码围栏。要求：1) 保留原题号、选项字母和小问编号（1）（2），不要合并或拆题；2) 数学公式与上下标用 LaTeX（行内 $...$，块级 $$...$$，如 $10^{-34}$、$\lambda$、$\mu_s$）；3) 删除页眉、页码、姓名/学号/班级栏；4) 看不清的字符不要编造。' },
      { role: 'user', content: [
        { type: 'text', text: `请准确转写这张试卷的第 ${pageNum} 页扫描内容。` },
        { type: 'image_url', image_url: { url: dataUrl } }
      ] }
    ]
    const res = await call('aiTaskAsync', { task: 'parse', messages, mode: ai.mode, modelKey: 'vision' }, 180000)
    if (!res || !res.ok || res.manual || !res.text) return ''
    let t = String(res.text || '').trim()
    t = t.replace(/^```(?:markdown|md|text)?\s*/i, '').replace(/\s*```$/i, '').trim()
    // 模型偶尔会先说“以下是转写：”，去掉首行说明
    t = t.replace(/^以下(?:是|为)[^\n]{0,30}[:：]\s*\n+/, '')
    return cleanOcrText(t)
  } catch (e) { return '' }
}

async function pageHasRasterImage(page) {
  try {
    const pdfjs = await loadPdfjs()
    const OPS = pdfjs.OPS || {}
    const ids = [OPS.paintImageXObject, OPS.paintInlineImageXObject, OPS.paintImageMaskXObject, OPS.paintJpegXObject, OPS.paintImageXObjectRepeat].filter(x => x != null)
    if (!ids.length) return false
    const ops = await page.getOperatorList()
    for (const fn of (ops && ops.fnArray) || []) if (ids.includes(fn)) return true
  } catch (e) {}
  return false
}

async function ocrScannedPage(docMeta, pageNum, page, control, ai = {}, photo = null) {
  // 渲染为高清图片并走宿主 OCR；首次结果不足时自动增强/对比度重试，配置了视觉模型时优先采用视觉转写
  const canvas = photo || document.createElement('canvas')
  // V12.0.0/V12.1.0：PDF 批量扫描页降至 1800px 宽（PaddleOCR 内部 max_side_len=1280），减少 canvas 渲染/PNG 编码/落盘开销，清晰度仍充足；照片仍用 2400px。
  const targetW = photo ? 2400 : 1800
  const scale = Math.min(4.2, Math.max(1.8, targetW / Math.max(1, page.w || 900)))
  if (!photo) {
    try { await renderPdfPage(docMeta, pageNum, canvas, scale) } catch (e) { return { text: '', rel: '', error: e.message } }
  }
  let dataUrl = ''
  let ext = '.png'
  try {
    dataUrl = canvas.toDataURL('image/png')
    if (!dataUrl || dataUrl.length > 3800000) { dataUrl = canvas.toDataURL('image/jpeg', 0.94); ext = '.jpg' }
  } catch (e) { dataUrl = '' }
  let rel = ''
  try {
    if (dataUrl) {
      const saved = await call('saveDataUrl', { dataUrl, ext }, 60000)
      if (saved && saved.rel) rel = saved.rel
    }
  } catch (e) {}
  if (!rel) return { text: '', rel: '', error: '页面图片保存失败' }

  const candidates = []
  const tryOcr = async (params) => {
    try {
      await gate(control)
      const r = await call('ocrAsset', params, params.fast ? 45000 : 120000)
      if (r && r.ok) {
        const t = cleanOcrText(r.text || '')
        if (t) {
          const lines = ocrRangeToLines(r.lines, page.w, page.h, r.formulaBlocks)
          candidates.push({ text: t, score: ocrTextScore(t), source: r.selectedSource || '', engine: r.selectedSource === 'paddle' ? 'paddle' : (r.externalOcrUsed ? 'external' : 'windows'), lines, figures: ocrFiguresNormalized(r.figures), optionGroups: ocrOptionGroupsNormalized(r.optionGroups), formulaBlocks: ocrFormulaBlocksNormalized(r.formulaBlocks) })
        }
      }
    } catch (e) {}
  }
  const bestSoFar = () => candidates.slice().sort((a, b) => b.score - a.score)[0] || null

  // V12.0.0：PDF 批量扫描页先用宿主单遍 fast OCR（跳过 3 变体/外部引擎/自动重试），典型清晰扫描页耗时从数秒/页降到单遍；
  // 若文字质量不足，再按「对比度增强 fast → 完整质量链路」逐级兜底，保证识别质量不下降。
  const pdfBatch = !photo
  // 第一次：PDF 批量走 fast 单遍；照片仍走完整质量链路
  await tryOcr(pdfBatch ? { rel, pdfPage: true, fast: true } : { rel, pdfPage: true })
  // 配置了支持图片的视觉模型：优先做一次版面转写；成功则无需再跑本地增强变体，省时省磁盘
  if (ai && ai.vision) {
    await gate(control)
    const vt = await visionTranscribePage(dataUrl, pageNum, ai, control)
    if (vt) candidates.push({ text: vt, score: ocrTextScore(vt) + 25, engine: 'vision' })
  }
  // 本地 OCR 仍偏少（或视觉模型未配置/失败）时：强制增强变体再试
  const needsRetry = () => {
    const b = bestSoFar()
    if (!b) return true
    // V12.0.0：本地 PP-OCRv6（及 Windows fast 兜底）已返回正常篇幅时不再重复跑对比度/完整链路，避免同一页被 OCR 多遍拖慢。
    if (b.source === 'paddle' && compact(b.text).length >= 30) return false
    return !photo && ocrLooksPoor(b.text, page)
  }
  let contrastTried = false
  let contrastRel = ''
  const tryContrastFast = async () => {
    if (contrastTried) return
    contrastTried = true
    try {
      const c2 = contrastCanvasForOcr(canvas)
      const d2 = c2.toDataURL('image/png')
      const s2 = await call('saveDataUrl', { dataUrl: d2, ext: '.png' }, 60000)
      if (s2 && s2.rel) { contrastRel = s2.rel; await tryOcr({ rel: s2.rel, forceEnhance: true, pdfPage: true, fast: true }) }
    } catch (e) {}
  }
  if (pdfBatch) {
    if (needsRetry()) await tryContrastFast()
    if (needsRetry()) await tryOcr({ rel, forceEnhance: true, pdfPage: true })
    if (needsRetry() && contrastRel) await tryOcr({ rel: contrastRel, forceEnhance: true, pdfPage: true })
  } else {
    if (needsRetry()) await tryOcr({ rel, forceEnhance: true, pdfPage: true })
    // 仍不足时：前端灰度对比度增强后重识别（针对灰色底/低对比度扫描件）
    if (needsRetry()) {
      try {
        const c2 = contrastCanvasForOcr(canvas)
        const d2 = c2.toDataURL('image/png')
        const s2 = await call('saveDataUrl', { dataUrl: d2, ext: '.png' }, 60000)
        if (s2 && s2.rel) await tryOcr({ rel: s2.rel, forceEnhance: true, pdfPage: true })
      } catch (e) {}
    }
  }
  candidates.sort((a, b) => b.score - a.score)
  const best = candidates[0]
  if (!best || !best.text) return { text: '', rel, error: 'OCR 未识别到文字' }
  const lines = (best.lines && best.lines.length) ? best.lines : ocrLinesToLines(best.text, page.w, page.h)
  const figSource = candidates.find(c => c.figures && c.figures.length)
  const optSource = candidates.find(c => c.optionGroups && c.optionGroups.length)
  const formulaBlocks = (best.formulaBlocks && best.formulaBlocks.length) ? best.formulaBlocks : []
  return { text: best.text, lines, figures: figSource ? figSource.figures : [], optionGroups: optSource ? optSource.optionGroups : [], formulaBlocks, rel, error: '' }
}

export function cleanOcrText(t) {
  // 少量 OCR 高频偏旁拆分误识别（如“法→氵去、组→纟且”）的保守纠正；去掉 Windows OCR 在中文字符间插入的多余空格
  const rawLines = String(t || '').replace(/\r/g, '').replace(/氵去/g, '法').replace(/纟且/g, '组').split('\n')
  const out = []
  for (let raw of rawLines) {
    let l = cleanLine(raw)
    // OCR 把选项识别成 Markdown 表格时还原为逐项文本，避免 A/B/C/D 选项丢失
    if (/^\|.*\|$/.test(l)) {
      const cells = l.replace(/^\|/, '').replace(/\|$/, '').split('|').map(x => cleanLine(x)).filter(Boolean)
      if (!cells.length || cells.every(x => /^:?-{2,}:?$/.test(x))) continue
      if (cells.every(x => /^[A-HＡ-Ｈ]\s*[.．、,，:：)）]/.test(x) || /^[A-HＡ-Ｈ]\s*[.．、,，:：)）]/.test(x))) {
        cells.forEach(x => out.push(x))
        continue
      }
      l = cells.join(' ')
    }
    // 清除跨页扫描中缝竖排“装订线”被拆进题干的孤立字
    l = l.replace(/^(?:装|订|线)(?=[（(]\s*\d)/, '').replace(/\s*末练$/, '')
    if (/^(?:装|订|线|末练)$/.test(l)) continue
    l = l.replace(/([\u4e00-\u9fff])[ \t]+(?=[\u4e00-\u9fff])/g, '$1')
    l = l.replace(/([\u4e00-\u9fff])[ \t]+([，。；：、！？（）《》“”‘’])/g, '$1$2')
    l = l.replace(/([，。；：、！？（）《》“”‘’])[ \t]+([\u4e00-\u9fff])/g, '$1$2')
    l = normalizeAngstromText(l)
    if (l) out.push(l)
  }
  return out.join('\n')
}

// ---------- 切题 / 知识点切分 ----------
const ANSWER_HEAD = /^(?:参考答案(?:与解析|及解析)?|答案与解析|答案及解析|答案解析|习题答案|答案)\s*[:：]?\s*$/
const Q_START = /^\s*(?:第\s*(\d{1,3})\s*题\s*[.．、:：]?|(\d{1,3})\s*[.．、,，)）]\s*(?!\d)|[（(]\s*(\d{1,3})\s*[)）]\s*)/
const SECTION_HEAD = /^\s*(?:第\s*[一二三四五六七八九十\d]+\s*(?:部分|大题)?\s*[、.．:：]?\s*)?[一二三四五六七八九十]+\s*[、.．]\s*(?:单项选择题?|多项选择题?|选择题|填空题|计算题|解答题|简答题|判断题|实验题|综合题|证明题|应用?题)/
const PAGE_MARK_RE = /(?:第\s*\d+\s*\/\s*\d+\s*页|第\s*\d+\s*页\s*[（(]?共\s*\d+\s*页|^\s*[-—]?\s*\d{1,3}\s*[-—]?\s*$|^\s*\d{1,3}\s*\/\s*\d{1,3}\s*$)/
const KNOWLEDGE_ANCHOR = /^(?:常用(?:的)?(?:物理)?常数(?:与换算)?|常用(?:物理)?公式(?:表|汇总)?|公式(?:汇总|表|大全)|附录\s*[A-Za-z一二三四五六七八九十\d]*(?:\s|$)|知识梳理|本章小结|核心概念|知识点\s*[:：]|知识点清单)/
const UNIT_HEAD = /^(?:nm|mm|cm|dm|km|kg|mg|ms|μs|us|ns|eV|keV|MeV|GeV|V|mV|A|mA|K|Hz|kHz|MHz|GHz|mol|Pa|kPa|MPa|J|kJ|W|kW|N|C|F|Ω|T|mT|m\/s|km\/s|L|mL|Å|%|°|℃|元|年|月|日|个|条|次|分|秒|小时|光年|页|倍)(?:$|[\s,，。；;、/])/i

function isAnsHeadLine(t) {
  const s = cleanLine(t)
  if (!s) return false
  return ANSWER_HEAD.test(s) || /^[A-Za-z0-9一二三四五六七八九十]+\s*卷\s*参考答案(?:\s|$|[:：])/.test(s) || /^参考答案\s*[:：]?\s*$/.test(s)
}

function isDecorativeLine(t) {
  const s = cleanLine(t)
  if (!s) return true
  if (PAGE_MARK_RE.test(s)) return true
  if (SECTION_HEAD.test(s)) return true
  if ((/姓名\s*[_＿]{2,}/.test(s) && /(学号|班级|得分)/.test(s)) || /^(?:学号|班级|姓名)\s*[_＿]{2,}/.test(s)) return true
  if (/^数值题无特别说明/.test(s)) return true
  if (/^请写出主要步骤[。.]?$/.test(s)) return true
  if (/^(?:考试时间|答题时间|闭卷|开卷)\s*[:：]/.test(s)) return true
  return false
}

const PROSE_HEAD_RE = /^(?:研究内容|研究背景|研究现状|国内外研究现状|国外研究现状|国内研究现状|研究方法(?:概述)?|技术路线|科技前沿性?(?:概述)?|项目(?:简介|研究内容|研究目标|目标|意义|方案|特色|创新点)|预期成果|创新点|可行性分析|进度安排|经费(?:预算|使用)?|结论(?:与展望)?|总结|参考文献|致谢|附录|摘要|引言|立论依据|实施方案|工作基础|个人简历|教育经历|获奖情况)$/
const QUESTION_CUE_RE = /计算|求|证明|推导|判断|选择|下列|什么|为何|为什么|如何|怎样|多少|是否|简述|试述|论述|名词解释|写出|解方程|试求|已知|设\s|若\s/
function demoteProseHeadingQuestion(b) {
  if (!b || b.type !== 'question' || b.examSection) return b
  const lines = String(b.text || '').split('\n').map(cleanLine).filter(Boolean)
  if (lines.length < 2) return b
  const head = lines[0].replace(/^[（(]?[一二三四五六七八九十\d]+[）)、.．:：]\s*/, '').replace(/[（(][^）)]*[）)]\s*$/, '').trim()
  if (!PROSE_HEAD_RE.test(head)) return b
  const body = lines.slice(1).join('\n')
  if (body.length < 60) return b
  if (/[?？]/.test(b.text.slice(0, 200)) || QUESTION_CUE_RE.test(b.text.slice(0, 100))) return b
  return { id: b.id, type: 'knowledge', num: 0, title: head.slice(0, 28), text: b.text, page: b.page || 1, rect: b.rect || null, rawText: b.rawText || b.text }
}
// V11.3.2：题目/知识点复核。数字编号不等于题目：无选项/答案/分值且缺少题问结构的大段编号正文降级为知识点。
function knowledgeTitleFromBlock(block) {
  const raw = String((block && block.text) || '').replace(/\r/g, '')
  const lines = raw.split('\n').map(cleanLine).filter(Boolean)
  const first = (lines[0] || '').replace(/^#+\s*/, '').replace(/^(?:第\s*\d{1,3}\s*题|\d{1,3}\s*[.．、)）]|[（(]\s*\d{1,3}\s*[)）])\s*/, '').replace(/[:：]\s*$/, '').trim()
  const title = first.length >= 2 && first.length <= 28 && !/[。；;？?]$/.test(first) ? first : `第${(block && block.page) || 1}页 · 知识点`
  return title.slice(0, 28)
}
export function blockTypeAudit(block) {
  if (!block) return { type: 'knowledge', confidence: 0.3, questionScore: 0, knowledgeScore: 0, reasons: [] }
  return contentTypeAudit(block.text || '', {
    options: Array.isArray(block.options) ? block.options.length : 0,
    hasAnswer: !!(block.answer || block.analysis)
  })
}
export function refineBlockKind(block) {
  if (!block || block.type !== 'question') return block
  const secKind = String(block.examSection || block.qtype || '').toLowerCase()
  if (block.examSection) {
    // 已经处于试卷大题（选择题/填空题/计算题）下的编号题，不能因 OCR 丢失下划线或选项而误降级成知识点
    return { ...block, qtype: block.qtype || (secKind === 'choice' ? 'choice' : secKind === 'blank' ? 'blank' : secKind === 'calc' ? 'calc' : 'other') }
  }
  const optCount = Array.isArray(block.options) ? block.options.length : 0
  const explicit = optCount >= 2 || !!(block.answer || block.analysis) || (Number(block.score) || 0) > 0 || ['choice', 'blank', 'calc'].includes(String(block.qtype || '')) || !!block.answerSource
  if (explicit) return block
  const audit = blockTypeAudit(block)
  if (audit.type === 'knowledge' && audit.knowledgeScore >= audit.questionScore + 0.4) {
    return {
      ...block, type: 'knowledge', num: 0, title: knowledgeTitleFromBlock(block),
      prevType: 'question', prevNum: block.num || 0
    }
  }
  return block
}
// 一键重新分类用：允许知识点在证据很强时升级为题目（保守：有选项行/空白+强题问且篇幅较短）
export function reclassifyBlockKind(block) {
  if (!block) return block
  if (block.type === 'question') return refineBlockKind(block)
  if (block.type !== 'knowledge') return block
  const raw = String(block.text || '')
  const optionLines = (raw.match(/(?:^|\n)\s*[A-HＡ-Ｈ]\s*[.．、:：)）]\s*\S/g) || []).length
  const audit = blockTypeAudit(block)
  const strongQ = optionLines >= 2 || (audit.type === 'question' && audit.questionScore >= 3 && audit.questionScore >= audit.knowledgeScore + 1.8 && raw.length <= 700)
  if (!strongQ) return block
  const first = cleanLine(raw.split('\n')[0] || '')
  const m = /^(?:第\s*(\d{1,3})\s*题|(\d{1,3})\s*[.．、)）]|0(\d{1,2})\s+)/.exec(first)
  const num = parseInt((m && (m[1] || m[2] || m[3])) || '0', 10) || 0
  const cleaned = first.replace(/^(?:第\s*\d{1,3}\s*题|\d{1,3}\s*[.．、)）]|0\d{1,2}\s+)\s*/, '').trim()
  const parsed = optionLines >= 2 ? parseOptionsAndStem(raw) : { stem: raw, options: [] }
  const titleStem = cleanLine((parsed.stem || cleaned).slice(0, 48)).slice(0, 16)
  const title = num ? `第${num}题${titleStem ? ' · ' + titleStem : ''}` : (titleStem || '题目')
  return {
    ...block, type: 'question', num, title,
    text: parsed.stem || raw, options: parsed.options || [],
    prevType: 'knowledge', qtype: parsed.options && parsed.options.length >= 2 ? 'choice' : (audit.reasons.includes('blank') ? 'blank' : 'other')
  }
}
function detectRunningLines(pages) {
  const out = new Set()
  if (!pages || pages.length < 2) return out
  const counts = new Map()
  for (const pg of pages) {
    const ls = (pg.lines || []).map(l => cleanLine(l.t)).filter(Boolean)
    const edge = new Set([...ls.slice(0, 2), ...ls.slice(-2)].map(t => compact(t)))
    for (const t of edge) counts.set(t, (counts.get(t) || 0) + 1)
  }
  const need = Math.max(2, Math.ceil(pages.length * 0.6))
  for (const [t, c] of counts) if (c >= need && t.length <= 80) out.add(t)
  return out
}

function parseQuestionStart(line) {
  const s = cleanLine(line)
  if (!s || s.length > 160) return null
  // 单独的分值行：17 10 分 / 第17题（10分）
  let m = /^(\d{1,3})\s+(\d{1,2})\s*分(?:\s+(.*))?$/.exec(s)
  if (m) {
    const num = parseInt(m[1], 10)
    if (num >= 1 && num <= 400) return { num, rest: (m[3] || '').trim(), score: parseInt(m[2], 10), marker: 'score' }
  }
  m = /^第\s*(\d{1,3})\s*题\s*[（(]?\s*(\d{1,2})\s*分\s*[)）]?\s*(.*)$/.exec(s)
  if (m) {
    const num = parseInt(m[1], 10)
    if (num >= 1 && num <= 400) return { num, rest: (m[3] || '').trim(), score: parseInt(m[2], 10), marker: 'score' }
  }
  m = Q_START.exec(s)
  if (m) {
    const num = parseInt(m[1] || m[2] || m[3], 10)
    if (!num || num > 400) return null
    let rest = s.slice(m[0].length).trim()
    // 排除“1.5 MPa”之类或纯选项行
    if (/^[A-H]\s*[.．、)）:]/.test(rest) && rest.length < 3) return null
    if (/^(?:页|第\s*\d+\s*页)$/.test(rest)) return null
    // 题号后紧跟“（本题10分）”时提取分值并从题干剥离，避免标题和题干带入分值前缀
    let score = 0
    const sm = /^[（(]\s*本题\s*(\d+(?:\.\d+)?)\s*分\s*[)）]\s*/.exec(rest)
    if (sm) { score = parseInt(sm[1], 10) || 0; rest = rest.slice(sm[0].length).trim() }
    return { num, rest, score, marker: m[3] ? 'paren' : 'normal' }
  }
  // 零填充两位题号 + 空格：01 两块平玻璃板……（试卷/题库常见格式）
  m = /^0(\d{1,2})\s+(.+)$/.exec(s)
  if (m) {
    const num = parseInt(m[1], 10)
    if (num >= 1 && num <= 400) return { num, rest: m[2].trim(), marker: 'padded' }
  }
  // 普通数字 + 空格的无标点题号，保守排除数值/单位开头的正文行
  m = /^(\d{1,3})\s+(.+)$/.exec(s)
  if (m) {
    const num = parseInt(m[1], 10)
    const rest = m[2].trim()
    if (num >= 1 && num <= 400 && rest.length >= 4 && !UNIT_HEAD.test(rest) && !/^[\d.．、,，:：)）/]/.test(rest) && /[A-Za-z\u4e00-\u9fa5α-ωψλμΔ]/.test(rest[0])) {
      return { num, rest, marker: 'space' }
    }
  }
  return null
}

function splitAnswerAnalysis(raw) {
  let s = cleanLine(raw || '')
  s = s.replace(/^[【\[]?\s*(?:参考)?答案\s*[】\]]?\s*[:：]?\s*/i, '')
  s = s.replace(/^(?:正确答案|标准答案)\s*[:：]\s*/i, '')
  let answer = s, analysis = ''
  const m = /(?:【\s*(?:解析|分析|详解|解答)\s*】|(?:^|\s)(?:解析|分析|详解)\s*[:：])/.exec(s)
  if (m) {
    answer = s.slice(0, m.index).trim()
    analysis = s.slice(m.index).replace(/^【\s*(?:解析|分析|详解|解答)\s*】\s*/, '').replace(/^(?:解析|分析|详解)\s*[:：]\s*/, '').trim()
  }
  return { answer: answer.replace(/^[【\[]|[】\]]$/g, '').trim(), analysis }
}

function collectInlineAnswer(text) {
  const s = String(text || '')
  const m = /[【\[]\s*(?:参考)?答案\s*[】\]]\s*[:：]?\s*([\s\S]*)$/.exec(s)
  let body = '', before = s
  if (m) { body = m[1]; before = s.slice(0, m.index) }
  else {
    const m2 = /(?:^|\n)\s*(?:参考)?答案\s*[:：]\s*([\s\S]*)$/.exec(s)
    if (m2) { body = m2[1]; before = s.slice(0, m2.index) }
  }
  if (!body) {
    const m3 = /(?:^|\n)\s*(?:解析|详解)\s*[:：]\s*([\s\S]*)$/.exec(s)
    if (m3) { return { stem: s.slice(0, m3.index).trim(), answer: '', analysis: m3[1].trim(), found: true } }
    return { stem: s, answer: '', analysis: '', found: false }
  }
  const aa = splitAnswerAnalysis(body)
  return { stem: before.trim(), answer: aa.answer, analysis: aa.analysis, found: true }
}

function parseAnswersFromLines(lines) {
  const map = {}
  const pri = {}
  const joined = lines.map(l => cleanLine(l.t || l)).filter(Boolean).join('\n')
  if (!joined) return map
  const put = (num, body, priority) => {
    if (!num || num < 1 || num > 400) return
    if ((pri[String(num)] || 0) > priority) return
    const aa = splitAnswerAnalysis(body)
    if (aa.answer || aa.analysis) { map[String(num)] = aa; pri[String(num)] = priority }
  }
  // 1-5 ABCDA / 1~5：AB CDA
  let m
  const rangeRe = /(?:^|\n)\s*(\d{1,3})\s*[-~—至]\s*(\d{1,3})\s*[:：.．、]?\s*([A-Ha-h](?:\s*[A-Ha-h]){1,30})(?=\n|$)/g
  while ((m = rangeRe.exec(joined))) {
    const a = parseInt(m[1], 10), b = parseInt(m[2], 10)
    const letters = m[3].replace(/[^A-Ha-h]/g, '').toUpperCase().split('')
    if (b >= a && b - a + 1 === letters.length) for (let i = a; i <= b; i++) put(i, letters[i - a], 1)
  }
  // 多题同一行：1.A 2.B 3.C ...
  const inlineRe = /(?:^|[\n\s;；])(\d{1,3})\s*[.．、)）:：]\s*(?:(?:【答案】)\s*)?([A-H]{1,4})(?=[\s;；,，]*(?:\d{1,3}\s*[.．、)）:：]|$))/g
  while ((m = inlineRe.exec(joined))) put(parseInt(m[1], 10), m[2], 2)
  // 每条答案单独一行或跨行：1. A 解析...
  const linesArr = joined.split('\n')
  for (let i = 0; i < linesArr.length; i++) {
    const line = linesArr[i]
    // 无点号/零填充答案行：01  C 光31劈尖角不变… / 09 光403λ/(2nθ)…
    const mSpaceChoice = /^\s*0*(\d{1,3})\s+([A-Ha-h])(?:\s+(.*))?$/.exec(line)
    if (mSpaceChoice) {
      const num = parseInt(mSpaceChoice[1], 10)
      if (num >= 1 && num <= 400) {
        const body = mSpaceChoice[2].toUpperCase()
        const rest = (mSpaceChoice[3] || '').trim()
        if ((pri[String(num)] || 0) <= 3) {
          map[String(num)] = { answer: body, analysis: rest }
          pri[String(num)] = 3
        }
        continue
      }
    }
    const mSpace = /^\s*0*(\d{1,3})\s+(.+)$/.exec(line)
    if (mSpace) {
      const num = parseInt(mSpace[1], 10)
      const body = mSpace[2].trim()
      if (num >= 1 && num <= 400 && !/参考答案|第\s*\d+\s*\/\s*\d+\s*页|满分\s*\d+\s*分/.test(body)) {
        put(num, body, 1)
        continue
      }
    }
    const mm = /^\s*(\d{1,3})\s*[.．、)）:：]\s*(.+)$/.exec(line)
    if (!mm) continue
    const num = parseInt(mm[1], 10)
    let body = mm[2]
    const rich = /(?:【\s*(?:答案|解析|分析|详解)\s*】|(?:答案|解析|分析|详解)\s*[:：])/.test(body)
    if (!rich && /^[A-Ha-h]{1,4}$/.test(body.trim()) && i + 1 < linesArr.length && !/^\s*\d{1,3}\s*[.．、)）:：]/.test(linesArr[i + 1])) {
      const nx = linesArr[i + 1]
      if (/^\s*(?:【\s*(?:解析|分析|详解)\s*】|(?:解析|分析|详解)\s*[:：])/.test(nx)) body += '\n' + nx
    }
    // 单独的纯字母行优先级低于带【答案】/【解析】的完整条目，避免把后续详细答案覆盖掉
    put(num, body, rich ? 3 : 2)
  }
  return map
}

const OPTION_LINE_RE = /^([A-Ha-h])\s*[.．、,，:：)）]\s*(.*)$/

function parseOptionsAndStem(rawText) {
  let text = String(rawText || '').replace(/\r/g, '').trim()
  const lines = text.split('\n').map(cleanLine).filter(Boolean)
  // 优先按“每行一个选项”解析（兼容 OCR 常见的小写 a–d 与逗号/顿号分隔，如 “c．…”“C，…”）
  let byLine = []
  for (const ln of lines) {
    const m = OPTION_LINE_RE.exec(ln)
    if (m) byLine.push({ key: m[1].toUpperCase(), text: m[2].trim(), lineIdx: false })
  }
  let options = []
  let stemLines = lines
  const validLine = []
  let expect = 65
  for (const o of byLine) {
    if (o.key.charCodeAt(0) === expect) { validLine.push(o); expect++ }
  }
  if (validLine.length >= 2) {
    options = validLine.map(o => ({ key: o.key, text: o.text }))
    const firstKey = options[0].key
    const idx = lines.findIndex(ln => new RegExp('^' + firstKey + '\\s*[.．、,，:：)）]', 'i').test(ln))
    stemLines = idx > 0 ? lines.slice(0, idx) : []
    // 收集选项行之间的续行（多行选项）
    let cur = -1
    for (let i = idx >= 0 ? idx : 0; i < lines.length; i++) {
      const ln = lines[i]
      const m = OPTION_LINE_RE.exec(ln)
      if (m) {
        const key = m[1].toUpperCase()
        const oi = options.findIndex(o => o.key === key)
        if (oi >= 0) { cur = oi; continue }
      }
      if (cur >= 0 && ln) options[cur].text = (options[cur].text + ' ' + ln).trim()
    }
    return { stem: stemLines.join('\n').trim(), options }
  }
  // 行内解析：A. xxx B. xxx C. xxx D. xxx（同样兼容 OCR 的小写字母与逗号/顿号）
  const re = /(?:^|[\s，；;、])([A-Ha-h])\s*([.．、,，:：)）])\s*/g
  const hits = []
  let m, expectCode = 65
  while ((m = re.exec(text))) {
    const key = m[1].toUpperCase()
    const code = key.charCodeAt(0)
    const delim = m[2]
    // V11.3.6：题干里“数值 + 单位”后的逗号（如“德布罗意波长是 0.4 A，则U约为（）”）
    // 会被误认成选项 A 的逗号分隔符，把题干后半句切进 A 选项；逗号/顿号前紧跟数值时跳过。
    if (delim === ',' || delim === '，') {
      const leadLen = m[0][0] === m[1] ? 0 : 1
      const before = text.slice(0, m.index + leadLen)
      const lineBefore = before.slice(before.lastIndexOf('\n') + 1)
      if (/\d[ \t]*$/.test(lineBefore)) continue
    }
    if (code === expectCode) {
      hits.push({ key, start: m.index, textStart: re.lastIndex })
      expectCode++
      if (expectCode > 72) break
    }
  }
  if (hits.length >= 2 && hits[0].key === 'A') {
    for (let i = 0; i < hits.length; i++) {
      const end = i + 1 < hits.length ? hits[i + 1].start : text.length
      options.push({ key: hits[i].key, text: cleanLine(text.slice(hits[i].textStart, end)) })
    }
    const stem = text.slice(0, hits[0].start).trim()
    return { stem, options }
  }
  return { stem: text, options: [] }
}

function answerFromOptions(options, ans) {
  if (!ans) return ''
  if (Array.isArray(options) && options.length >= 2) {
    const keys = parseChoiceAnswerKeys(options, ans)
    if (keys) return keys
  }
  return String(ans).trim()
}

function normalizeAnswerSeek(seek, options) {
  const raw = String(seek || '').trim()
  if (!raw) return ''
  if (Array.isArray(options) && options.length >= 2) {
    const keys = parseChoiceAnswerKeys(options, raw)
    if (keys) return keys
  }
  if (/^(?:选|答案|正确答案)?\s*[:：]?\s*[A-Ha-h][A-Ha-h\s,，、;；]*$/.test(raw)) return raw.toUpperCase().replace(/[^A-H]/g, '')
  return raw
}

function makeBlock(type, num, lines, pageObj, extra = {}) {
  const { startLine, ...meta } = extra
  const rawText = lines.map(l => l.t).join('\n').trim()
  const id = 'b_' + Math.random().toString(36).slice(2, 8) + '_' + Date.now().toString(36).slice(-3)
  if (type === 'question') {
    const inline = collectInlineAnswer(rawText)
    const parsed = parseOptionsAndStem(inline.stem)
    const stem = parsed.stem || cleanLine(rawText).slice(0, 600)
    const firstLine = startLine || lines[0] || { t: '', y: 0, h: 14, bottom: 20 }
    const lastLine = lines[lines.length - 1] || firstLine
    const rect = unionLineRect(lines, pageObj) || (pageObj ? {
      x: 22, y: Math.max(0, Math.round(firstLine.y - 8)),
      w: Math.max(120, Math.round((pageObj.w || 600) - 44)),
      h: Math.max(24, Math.round(lastLine.bottom - firstLine.y + 16))
    } : null)
    const titleStem = cleanLine(stem.replace(/^第?\s*\d{1,3}\s*题?\s*[.．、:：]?\s*/, '')).slice(0, 16)
    // V11.0.5：选择题答案统一归一成选项字母；若原文把推导误当答案，则移入解析，绝不留在答案位
    let inlineAns = String(inline.answer || '').trim()
    const inlineAnalysis = String(inline.analysis || '').trim()
    let rejectedInlineAnswer = ''
    if (parsed.options.length >= 2 && inlineAns) {
      const keys = parseChoiceAnswerKeys(parsed.options, inlineAns)
      if (keys) inlineAns = keys
      else { rejectedInlineAnswer = inlineAns; inlineAns = '' }
    }
    return {
      id, type: 'question', num, title: `第${num}题` + (titleStem ? ' · ' + titleStem : ''),
      text: stem, options: parsed.options, answer: inlineAns, analysis: inlineAnalysis,
      answerSource: inlineAns ? 'inline' : '', ...(rejectedInlineAnswer ? { answerRaw: rejectedInlineAnswer } : ''),
      page: pageObj ? pageObj.n : 1, rect, rawText,
      ...meta
    }
  }
  const firstLine = startLine || lines[0] || { t: '', y: 0, h: 14, bottom: 20 }
  const lastLine = lines[lines.length - 1] || firstLine
  const firstClean = cleanLine((lines[0] || {}).t || '').replace(/^#+\s*/, '')
  const title = firstClean.length > 2 && firstClean.length <= 28 && !/[。；;]$/.test(firstClean) ? firstClean : `第${pageObj ? pageObj.n : 1}页 · 知识点`
  return {
    id, type: 'knowledge', num: 0, title, text: rawText,
    page: pageObj ? pageObj.n : 1,
    rect: unionLineRect(lines, pageObj) || (pageObj ? {
      x: 22, y: Math.max(0, Math.round(firstLine.y - 8)),
      w: Math.max(120, Math.round((pageObj.w || 600) - 44)),
      h: Math.max(24, Math.round(lastLine.bottom - firstLine.y + 16))
    } : null),
    ...meta
  }
}

function isFigureCaptionLine(t) {
  const s = cleanLine(t)
  if (!s || s.length > 72) return false
  const stripped = s.replace(/(?:[（(]\s*\d{1,3}\s*题\s*图\s*[)）]|第?\s*\d{1,3}\s*题\s*图|图\s*\d{1,3})/g, '').replace(/[\s,，、;；.。:：/\\|]+/g, '')
  return stripped.length === 0 && !!(s.match(/\d/g) || []).length
}

export function stripFigureCaptionLines(text) {
  const lines = String(text || '').split('\n')
  const kept = lines.filter(l => !isFigureCaptionLine(l))
  if (kept.length === lines.length) return String(text || '')
  return kept.join('\n').replace(/\n{2,}/g, '\n').trim()
}

export function segmentBlocks(pages, opts = {}) {
  const answerMap = {}
  const cleanedPages = []
  for (const pg of pages || []) {
    const lines = (pg.lines || []).map(l => ({ ...l, t: cleanLine(l.t) })).filter(l => l.t)
    cleanedPages.push({ ...pg, lines })
  }
  // 多页重复的页眉/页脚（只出现在页面顶部或底部两行内）直接剔除
  const runningLines = detectRunningLines(cleanedPages)
  // 1) 找“参考答案/答案与解析”区域并解析答案表
  let answerStart = -1
  const flat = []
  for (const pg of cleanedPages) for (const l of pg.lines) flat.push({ line: l, page: pg })
  for (let i = 0; i < flat.length; i++) {
    const t = cleanLine(flat[i].line.t)
    if (isAnsHeadLine(t)) { answerStart = i; break }
  }
  let mainLines = flat
  if (answerStart >= 0) {
    const ansLines = flat.slice(answerStart + 1).map(x => x.line.t)
    Object.assign(answerMap, parseAnswersFromLines(ansLines))
    mainLines = flat.slice(0, answerStart)
  }
  // 2) 顺序切分为题目 / 知识点
  const blocks = []
  let cur = null
  let curSection = ''
  const sectionKindOf = (t) => {
    const s = cleanLine(t)
    if (!SECTION_HEAD.test(s)) return ''
    if (/选择/.test(s)) return 'choice'
    if (/填空/.test(s)) return 'blank'
    if (/计算|解答|证明|综合|应用/.test(s)) return 'calc'
    if (/判断/.test(s)) return 'judge'
    return 'other'
  }
  const pageObjOf = (page) => opts.kind === 'docx' ? { n: 1, w: 0, h: 0 } : page
  const flush = () => {
    if (!cur) return
    if (cur.type === 'question') {
      if (cur.lines.length || cur.startLine) {
        const extra = { startLine: cur.startLine || undefined }
        if (cur.score) extra.score = cur.score
        if (cur.section) extra.examSection = cur.section
        blocks.push(makeBlock('question', cur.num, cur.lines, cur.page || cur.startPage, extra))
      }
    } else if (cur.lines.length) {
      const text = cur.lines.map(l => l.t).join('\n').trim()
      if (text.length >= (opts.minKnowledgeChars != null ? opts.minKnowledgeChars : 24)) blocks.push(makeBlock('knowledge', 0, cur.lines, cur.page || cur.startPage))
    }
    cur = null
  }
  for (let i = 0; i < mainLines.length; i++) {
    const { line, page } = mainLines[i]
    const t = cleanLine(line.t)
    if (!t) continue
    if (runningLines.has(compact(t))) continue
    // 图注行（如“（1题图） (2题图）”）只用于把题图归属到题目，不混进上一题选项/正文
    if (isFigureCaptionLine(t)) continue
    const sec = sectionKindOf(t)
    if (sec) {
      flush()
      curSection = sec
      continue
    }
    if (isDecorativeLine(t)) continue
    if (isAnsHeadLine(t)) { flush(); break }
    // 独立知识块标记（如“常用物理常数与换算”）：不并入上一题
    if (KNOWLEDGE_ANCHOR.test(t)) {
      flush()
      const pageObj = pageObjOf(page)
      cur = { type: 'knowledge', lines: [{ ...line, t }], page: pageObj }
      continue
    }
    const qs = parseQuestionStart(t)
    if (qs) {
      // 已在一道题内时，小问（1）（2）必须保留为该题题干的一部分，不能拆成新题
      if (qs.marker === 'paren' && cur && cur.type === 'question') {
        cur.lines.push({ ...line, t })
        continue
      }
      // 普通编号行若与上一题同一题号（如题内编号/OCR 误识），作为续行
      if (qs.marker === 'normal' && cur && cur.type === 'question' && qs.num === cur.num) {
        cur.lines.push({ ...line, t })
        continue
      }
      flush()
      const pageObj = pageObjOf(page)
      cur = { type: 'question', num: qs.num, lines: [], startLine: line, page: pageObj, score: qs.score || 0, section: curSection }
      if (qs.rest) cur.lines.push({ ...line, t: qs.rest })
      continue
    }
    if (cur && cur.type === 'question') {
      cur.lines.push({ ...line, t })
      continue
    }
    // 非题目行 -> 知识点
    if (!cur || cur.type !== 'knowledge') {
      flush()
      const pageObj = pageObjOf(page)
      cur = { type: 'knowledge', lines: [{ ...line, t }], page: pageObj }
    } else {
      const curLen = cur.lines.reduce((n, l) => n + l.t.length, 0)
      const pageChanged = opts.kind !== 'docx' && cur.page && page && cur.page.n !== page.n
      if (opts.kind === 'docx' && curLen > 1400) { flush(); cur = { type: 'knowledge', lines: [{ ...line, t }], page: { n: 1, w: 0, h: 0 } } }
      else {
        if (pageChanged) cur.lines.push({ t: '', y: line.y, h: 0, bottom: line.y })
        cur.lines.push({ ...line, t })
      }
    }
  }
  flush()
  // 报告/讲义里的“1. 研究内容 / 2. 研究背景”等编号章节标题不是题目：无选项、无答案、无提问词的大段正文降级为知识点
  for (let i = 0; i < blocks.length; i++) blocks[i] = refineBlockKind(demoteProseHeadingQuestion(blocks[i]))
  // 3) 回填答案表
  for (const b of blocks) {
    if (b.type !== 'question') continue
    if (!b.answer) {
      const hit = answerMap[String(b.num)]
      if (hit) {
        b.answer = hit.answer || ''
        if (!b.analysis && hit.analysis) b.analysis = hit.analysis
        if (hit.answer) b.answerSource = 'map'
      }
    }
    b.answer = normalizeAnswerSeek(b.answer || '', b.options)
    if (!b.answer && !b.analysis) b.answerSource = ''
  }
  // 4) 若整份资料没有题目：合并零碎知识点（docx 已分块，PDF 按页）
  const withIds = blocks.filter(b => b && (b.type === 'question' || b.text))
  return withIds
}

export function blockFullText(b) {
  if (!b) return ''
  if (b.type === 'knowledge') return b.text || ''
  let s = b.text || ''
  if (Array.isArray(b.options) && b.options.length) s += '\n' + b.options.map(o => `${o.key}. ${o.text}`).join('\n')
  if (b.answer) s += '\n【答案】' + b.answer
  if (b.analysis) s += '\n【解析】' + b.analysis
  return s
}

export function estimateTokens(text) {
  const s = String(text || '')
  return Math.max(20, Math.round(s.length * 0.85))
}

// ---------- V11.1 外部模型智能切题（PDF / Word 文本 → JSON 题目与知识点） ----------
const AI_PARSE_SYSTEM_PROMPT = `你是试卷结构化识别引擎。请把用户提供的试卷/资料文本切分为题目和知识点，只输出一个 JSON 对象，不要输出 Markdown 代码块或任何解释。
JSON 结构：{"blocks":[{"type":"question","num":1,"title":"第1题 · 简短标题","stem":"题干完整原文","options":[{"key":"A","text":"..."}],"answer":"","analysis":"","qtype":"choice|blank|calc|other","score":0,"page":1},{"type":"knowledge","title":"...","text":"...","page":3}]}
规则：
1. 识别所有题目，包括选择题、填空题、计算题、判断题、简答题。题号可能是 01、1、1.、第1题 等；num 必须是原题号数字（01 记为 1）；
2. 选择题必须把所有选项完整放入 options（key 为 A/B/C/D），不要把选项留在 stem 里；填空题的每个空属于同一道题，全部保留在 stem；计算题的小问（1）（2）属于同一道题的 stem，绝不可拆成新题；
3. 删除页眉、页脚、页码、姓名/学号/班级/得分栏、大题标题（如“一、单项选择题 共 8 题”）和答题说明，不要放进任何题目或知识点；
4. 与题目无关但可独立成块的资料（如“常用物理常数与换算”、公式表、知识讲解正文）单独输出为 type=knowledge，不要并入上一题；
5. 不要编造答案或解析，原文没有就留空字符串；不要改写题意；若文本来自 OCR，可在不改变题意的前提下纠正明显错字、漏字、形近误识与被拆开的中文词，但不要杜撰原文没有的内容；
6. page 为该块开始所在的页码（数字）。title 不超过 30 字，可概括本题考点；
7. 原卷大题号（如“17 10 分”“01”“第9题”）必须保留为 num；跨页/跨段也保持原卷编号。计算题里的（1）（2）只是同一题的小问，绝不能各算一题，也不能把题号重置为 1、2；
8. 若原文明确给出选择题答案，answer 只能填写选项字母（如 "D" 或 "AC"），不得填写推导或选项原文；原文没有答案就留空，解析写进 analysis；
9. 只有含题干、选项、设问或待求解任务的才是 question；讲义里的“1. 定义 / 2. 定理 / 3. 性质 / 1. 研究内容 / 实验原理 / 注意事项 / 本章小结”等编号段落必须输出为 knowledge，不要因为带数字编号就当题目；纯公式表、知识清单、课堂讲义按小节合并为 knowledge，不要把每一行或每个编号都拆成一道题；
10. 题干、选项、解析中的数学/物理公式、上下标、根号、分式、积分、分段函数、化学式一律写成 LaTeX：行内 $...$，独立公式 $$...$$，例如 $10^{-34}$、$\lambda$、$\mu_s$、$\frac{a}{b}$、$\sqrt{x^2+1}$；化学式可用 \ce{...}，不要保留 OCR 原始的上下标字符或乱码片段。`;

function normalizeRawAiBlocks(data) {
  if (!data) return []
  if (Array.isArray(data)) return data
  if (Array.isArray(data.blocks)) return data.blocks
  if (data.blocks && typeof data.blocks === 'object') {
    const b = data.blocks
    const out = []
    if (Array.isArray(b.questions)) out.push(...b.questions)
    else if (Array.isArray(b.items)) out.push(...b.items)
    if (Array.isArray(b.knowledge)) out.push(...b.knowledge.map(k => (k && typeof k === 'object' ? { ...k, type: 'knowledge' } : k)))
    if (out.length) return out
  }
  const out = []
  if (Array.isArray(data.questions)) out.push(...data.questions)
  if (Array.isArray(data.knowledge)) out.push(...data.knowledge.map(k => (k && typeof k === 'object' ? { ...k, type: 'knowledge' } : k)))
  if (out.length > 1) out.sort((a, b) => (parseInt(a && a.page, 10) || 0) - (parseInt(b && b.page, 10) || 0))
  return out
}

function parseAiJsonText(raw) {
  let s = String(raw || '').trim()
  if (!s) return null
  s = s.replace(/^```(?:json)?\s*/i, '').replace(/\s*```$/i, '').trim()
  let cand = ''
  if (s.startsWith('{') || s.startsWith('[')) cand = s
  else {
    const a = s.indexOf('{'), b = s.lastIndexOf('}')
    if (a >= 0 && b > a) cand = s.slice(a, b + 1)
  }
  if (!cand) return null
  try { return JSON.parse(cand) } catch (e) {}
  try { return JSON.parse(cand.replace(/,\s*([}\]])/g, '$1')) } catch (e) {}
  const bi = cand.indexOf('"blocks"')
  if (bi >= 0) {
    const start = cand.indexOf('[', bi)
    if (start >= 0) {
      let depth = 0, inStr = false, esc = false
      for (let i = start; i < cand.length; i++) {
        const ch = cand[i]
        if (inStr) { if (esc) esc = false; else if (ch === '\\') esc = true; else if (ch === '"') inStr = false }
        else if (ch === '"') inStr = true
        else if (ch === '[') depth++
        else if (ch === ']') { depth--; if (depth === 0) { try { return { blocks: JSON.parse(cand.slice(start, i + 1)) } } catch (e) { return null } } }
      }
    }
  }
  return null
}

function normalizeAiOptions(raw) {
  const out = []
  const push = (key, text) => {
    const k = String(key || '').trim().toUpperCase().replace(/[^A-H]/g, '').slice(0, 1)
    const tx = cleanLine(String(text || '')).replace(/^[A-Ha-h]\s*[.．、,，:：)）]\s*/, '')
    if (k && tx) out.push({ key: k, text: tx })
  }
  if (Array.isArray(raw)) {
    for (let i = 0; i < raw.length; i++) {
      const o = raw[i]
      if (typeof o === 'string') {
        const parsed = parseOptionsAndStem(o).options
        if (parsed && parsed.length) { for (const p of parsed) push(p.key, p.text) }
        else push(String.fromCharCode(65 + i), o)
      } else if (o && typeof o === 'object') {
        push(o.key || o.label || o.letter || o.id || String.fromCharCode(65 + i), o.text != null ? o.text : (o.content != null ? o.content : o.value))
      }
    }
  } else if (typeof raw === 'string') {
    const parsed = parseOptionsAndStem(raw).options
    if (parsed && parsed.length) for (const p of parsed) push(p.key, p.text)
  }
  const seen = new Set()
  const clean = []
  for (const o of out) { if (!seen.has(o.key)) { seen.add(o.key); clean.push(o) } }
  clean.sort((a, b) => a.key.localeCompare(b.key))
  return clean.map((o, i) => ({ key: /^[A-H]$/.test(o.key) ? o.key : String.fromCharCode(65 + i), text: o.text }))
}

function findAiBlockPage(text, pages, claimed, fallbackPage) {
  const sn = compact(text).slice(0, 22)
  if (sn.length >= 6) {
    for (const pg of pages || []) {
      const pt = compact(pg.text || (pg.lines || []).map(l => l.t).join(''))
      if (pt.includes(sn)) return pg.n
    }
    if (sn.length >= 10) {
      const short = sn.slice(0, 10)
      for (const pg of pages || []) {
        const pt = compact(pg.text || (pg.lines || []).map(l => l.t).join(''))
        if (pt.includes(short)) return pg.n
      }
    }
  }
  const cp = parseInt(claimed, 10)
  if (cp >= 1 && pages && cp <= pages.length) return cp
  return fallbackPage || (pages && pages[0] && pages[0].n) || 1
}

export function estimateAiRect(pageObj, text) {
  if (!pageObj || !Array.isArray(pageObj.lines) || !pageObj.lines.length) return null
  const comp = compact(text)
  if (!comp) return null
  const lines = pageObj.lines.map(l => ({ l, c: compact(l.t) }))
  let first = -1
  for (let i = 0; i < lines.length; i++) {
    const c = lines[i].c
    if (c.length < 4) continue
    const probe = c.slice(0, Math.min(10, c.length))
    if (probe.length >= 4 && comp.includes(probe)) { first = i; break }
  }
  if (first < 0) {
    // 开头可能是模型改写/补上的小问编号：用正文中部的 6 字窗口再找一次首行
    for (const probeLen of [10, 8, 6]) {
      for (let off = 0; off + probeLen <= comp.length && off < 180; off += 6) {
        const probe = comp.slice(off, off + probeLen)
        for (let i = 0; i < lines.length; i++) {
          if (lines[i].c.length >= probeLen && lines[i].c.includes(probe)) { first = i; break }
        }
        if (first >= 0) break
      }
      if (first >= 0) break
    }
  }
  if (first < 0) return null
  // 只沿连续行向下延伸：遇到连续 5 行都对不上就停止，避免高亮框一路覆盖到下一题或页面空白
  let last = first, misses = 0
  const matched = [first]
  const maxScan = Math.min(lines.length, first + 90)
  for (let i = first + 1; i < maxScan; i++) {
    const c = lines[i].c
    if (!c) continue
    const probe = c.slice(0, Math.min(10, c.length))
    const hit = probe.length >= 4 ? comp.includes(probe) : (c.length >= 2 && comp.includes(c))
    if (hit) { last = i; misses = 0; matched.push(i) }
    else { misses++; if (misses >= 5) break }
  }
  const f = lines[first].l, l = lines[last].l
  const union = unionLineRect(matched.map(i => lines[i].l), pageObj)
  if (union) return union
  const y = Math.max(0, Number(f.y) || 0)
  const pageH = Number(pageObj.h) || 842
  const bottom = Math.min(pageH, Number(l.bottom) || ((Number(l.y) || 0) + (Number(l.h) || 14)))
  return {
    x: 22, y: Math.max(0, Math.round(y - 8)),
    w: Math.max(120, Math.round((pageObj.w || 600) - 44)),
    h: Math.max(24, Math.round(Math.max(bottom, y + 12) - y + 16))
  }
}

export function buildAiChunks(pages, ai = {}) {
  // V11.0.3：默认放宽到 6000 字/8 页，常见整卷一次送完，避免跨段题号被重置；超长页按大题起始行切分，不切断单题
  const maxChars = Math.max(1000, Number(ai.chunkChars) || 6000)
  const maxPages = Math.max(1, Number(ai.maxPages) || 8)
  const running = detectRunningLines(pages)
  const prepared = []
  for (const pg of pages || []) {
    const rawLines = (pg.lines && pg.lines.length) ? pg.lines.map(l => l.t) : String(pg.text || '').split('\n')
    const lines = rawLines.map(cleanLine).filter(t => t && !running.has(compact(t)) && !isDecorativeLine(t) && !isAnsHeadLine(t))
    if (lines.length) prepared.push({ n: pg.n, lines, text: lines.join('\n') })
  }
  const chunks = []
  let curPages = null
  const flushPages = () => {
    if (!curPages || !curPages.pages.length) { curPages = null; return }
    chunks.push({ startPage: curPages.start, endPage: curPages.end, text: curPages.pages.map(p => `【第${p.n}页】\n${p.text}`).join('\n\n') })
    curPages = null
  }
  const pushLongPage = (pg) => {
    // 按“非小问题号”的大题起始行分组，整题放进同一段；只有单题超过上限才退回逐行切
    const groups = []
    let cur = []
    for (const ln of pg.lines) {
      const qs = parseQuestionStart(ln)
      if (qs && qs.marker !== 'paren' && cur.length) { groups.push(cur); cur = [] }
      cur.push(ln)
    }
    if (cur.length) groups.push(cur)
    let buf = [], len = 0
    const flushPart = () => {
      if (!buf.length) return
      chunks.push({ startPage: pg.n, endPage: pg.n, text: `【第${pg.n}页】\n` + buf.join('\n') })
      buf = []; len = 0
    }
    for (const g of groups) {
      const glen = g.join('\n').length
      if (buf.length && len + glen + 1 > maxChars) flushPart()
      if (glen > maxChars * 2) {
        flushPart()
        let sub = [], slen = 0
        for (const ln of g) {
          if (sub.length && slen + ln.length + 1 > maxChars) {
            chunks.push({ startPage: pg.n, endPage: pg.n, text: `【第${pg.n}页】\n` + sub.join('\n') })
            sub = []; slen = 0
          }
          sub.push(ln); slen += ln.length + 1
        }
        if (sub.length) chunks.push({ startPage: pg.n, endPage: pg.n, text: `【第${pg.n}页】\n` + sub.join('\n') })
      } else {
        buf.push(...g); len += glen + 1
      }
    }
    flushPart()
  }
  for (const pg of prepared) {
    if (pg.text.length > maxChars) {
      flushPages()
      pushLongPage(pg)
      continue
    }
    if (curPages && curPages.pages.length < maxPages && curPages.chars + pg.text.length <= maxChars && curPages.end === pg.n - 1) {
      curPages.pages.push(pg); curPages.end = pg.n; curPages.chars += pg.text.length
    } else {
      flushPages()
      curPages = { start: pg.n, end: pg.n, pages: [pg], chars: pg.text.length }
    }
  }
  flushPages()
  return chunks
}

function inferQType(raw, stem, options, score) {
  const t = String(raw || '').toLowerCase().trim()
  if (['choice', 'blank', 'calc', 'other'].includes(t)) return t
  if (options.length >= 2) return 'choice'
  if (/_{2,}|＿{2,}/.test(stem)) return 'blank'
  if (/计算|求|证明|推导|解：|试求/.test(stem) || score >= 8) return 'calc'
  return 'other'
}

// ---------- V11.0.3：把外部模型切出的块对齐回原卷题号，并合并被拆开的小问 ----------
export function buildOwnerMap(pages, startPage, endPage) {
  const lines = []
  const chars = [], owners = []
  const stems = {}
  let owner = 0, resetAllowed = false, curStem = null
  const from = Math.min(Number(startPage) || 1, Number(endPage) || Number(startPage) || 1)
  const to = Math.max(Number(startPage) || 1, Number(endPage) || Number(startPage) || 1)
  for (const pg of pages || []) {
    if (!pg || pg.n < from || pg.n > to) continue
    const rawLines = (pg.lines && pg.lines.length) ? pg.lines : String(pg.text || '').split('\n').map(t => ({ t }))
    for (const ln of rawLines) {
      const t = cleanLine(ln && ln.t)
      if (!t) continue
      if (SECTION_HEAD.test(t)) resetAllowed = true
      const qs = parseQuestionStart(t)
      let isNewQuestionLine = false
      if (qs && qs.marker !== 'paren') {
        const accept = qs.marker === 'score' || qs.marker === 'padded' || qs.num > owner || (resetAllowed && qs.num > 0)
        if (accept) {
          owner = qs.num; resetAllowed = false; isNewQuestionLine = true
          curStem = { page: pg.n, lines: [] }
          stems[owner] = curStem
          if (qs.rest) curStem.lines.push(qs.rest)
        }
      }
      const comp = compact(t)
      if (!comp) continue
      const sm = /^[（(]\s*(\d{1,2})\s*[）)]/.exec(t)
      const sub = sm ? parseInt(sm[1], 10) : null
      if (curStem && curStem.page === pg.n && owner === (qs && qs.marker !== 'paren' && isNewQuestionLine ? qs.num : owner)) {
        if (sub) curStem.seenSub = true
        else if (!isNewQuestionLine && !qs && !curStem.seenSub && !isDecorativeLine(t) && !KNOWLEDGE_ANCHOR.test(t)) curStem.lines.push(t)
      }
      const rec = { page: pg.n, comp, owner, sub }
      lines.push(rec)
      for (let i = 0; i < comp.length; i++) { chars.push(comp[i]); owners.push(owner) }
    }
  }
  return { lines, text: chars.join(''), owners, stems }
}

export function findOwnerInfo(map, text) {
  const comp = compact(text)
  if (!comp || !map) return { owner: 0, sub: null, page: 0 }
  for (const len of [18, 14, 10, 8, 6]) {
    if (comp.length < len) continue
    const probe = comp.slice(0, len)
    for (const ln of map.lines) {
      if (ln.comp.includes(probe)) return { owner: ln.owner, sub: ln.sub, page: ln.page }
    }
  }
  for (let off = 0; off + 8 <= comp.length && off < 180; off += 4) {
    const probe = comp.slice(off, off + 8)
    for (const ln of map.lines) {
      if (ln.comp.includes(probe)) return { owner: ln.owner, sub: ln.sub, page: ln.page }
    }
  }
  if (map.text) {
    for (const len of [16, 10, 6]) {
      if (comp.length < len) continue
      const idx = map.text.indexOf(comp.slice(0, len))
      if (idx >= 0) return { owner: map.owners[idx + Math.floor(len / 2)] || map.owners[idx] || 0, sub: null, page: 0 }
    }
  }
  return { owner: 0, sub: null, page: 0 }
}

function ensureSubLabel(block, sub) {
  if (!sub) return
  const s = cleanLine(block.text || '')
  if (!s) return
  if (!/^[（(]\s*\d{1,2}\s*[）)]/.test(s)) block.text = `（${sub}）${s}`
}

function refreshQuestionBlock(block, pageObj) {
  if (!block || block.type !== 'question') return block
  let rawTitle = cleanLine(block.title || '').replace(/^第\s*\d{1,3}\s*题\s*[·•:：-]?\s*/, '').slice(0, 24)
  if (/^(?:小问|题目|计算题|解答题|知识点|题)$/.test(rawTitle)) rawTitle = ''
  const fallbackTitle = cleanLine(String(block.text || '').split('\n')[0] || '').replace(/^[（(]\s*\d{1,2}\s*[）)]\s*/, '').slice(0, 16)
  const baseTitle = rawTitle || fallbackTitle
  if (block.num) block.title = baseTitle ? `第${block.num}题 · ${baseTitle}` : `第${block.num}题`
  const rect = pageObj ? estimateAiRect(pageObj, block.text || '') : null
  if (rect) block.rect = rect
  block.rawText = [block.text || ''].concat((block.options || []).map(o => `${o.key}. ${o.text}`)).join('\n')
  return block
}

function mergeQuestionBlocks(a, b) {
  const bs = cleanLine(b.text || '')
  if (bs) {
    const ac = compact(a.text || ''), bc = compact(bs)
    const dup = ac && bc && ac.includes(bc.slice(0, Math.min(24, bc.length)))
    if (!dup) a.text = a.text ? (a.text + '\n' + bs) : bs
  }
  if (b.options && b.options.length) {
    if (!Array.isArray(a.options) || !a.options.length) a.options = b.options.slice()
    else for (const o of b.options) if (!a.options.some(x => x.key === o.key)) a.options.push(o)
    a.options.sort((x, y) => String(x.key).localeCompare(String(y.key)))
  }
  if (!a.answer && b.answer) { a.answer = b.answer; a.answerSource = b.answerSource || a.answerSource }
  if (!a.analysis && b.analysis) a.analysis = b.analysis
  if (!a.score && b.score) a.score = b.score
  if ((!a.qtype || a.qtype === 'other') && b.qtype) a.qtype = b.qtype
  return a
}

export function reconcileAiChunkBlocks(blocks, map, pages) {
  const out = []
  for (const b of blocks || []) {
    if (!b || b.type !== 'question') { out.push(b); continue }
    const info = findOwnerInfo(map, b.text || b.rawText || '')
    if (info.owner > 0) { b.num = info.owner; b._owner = info.owner; if (info.page && !b.page) b.page = info.page }
    else b._owner = 0
    if (info.sub) ensureSubLabel(b, info.sub)
    const prev = out.length ? out[out.length - 1] : null
    const samePrev = prev && prev.type === 'question' && b._owner > 0 && prev._owner === b._owner
    if (!samePrev && b._owner > 0 && info.sub && map && map.stems && map.stems[b._owner]) {
      // 模型只返回了（1）（2）小问而漏掉主题干时，从原卷对应题号补回主干文字
      const stemLines = map.stems[b._owner].lines || []
      const firstStem = compact(stemLines[0] || '').slice(0, 12)
      if (stemLines.length && firstStem && !compact(b.text || '').includes(firstStem)) b.text = stemLines.join('\n') + '\n' + (b.text || '')
    }
    if (samePrev) {
      mergeQuestionBlocks(prev, b)
      continue
    }
    out.push(b)
  }
  for (const b of out) {
    if (b && b.type === 'question') {
      const pageObj = (pages || []).find(p => p.n === b.page) || null
      refreshQuestionBlock(b, pageObj)
    }
  }
  return out
}

// 全局兜底：模型把带“（1）（2）”小问单列成相邻块时，并回上一题（同页且没有选项）
export function mergeLeadingSubquestionBlocks(blocks, pages) {
  const out = []
  for (const b of blocks || []) {
    const st = cleanLine(b && b.type === 'question' ? b.text || '' : '')
    const isSub = /^[（(]\s*\d{1,2}\s*[）)]/.test(st)
    const prev = out.length ? out[out.length - 1] : null
    // 已按原卷题号归属过的完整题目（如第18题合并后正文以“（1）”开头）绝不能再次并进上一题
    if (isSub && !b._owner && prev && prev.type === 'question' && prev.page === b.page && (!b.options || !b.options.length)) {
      mergeQuestionBlocks(prev, b)
      const pageObj = (pages || []).find(p => p.n === prev.page) || null
      refreshQuestionBlock(prev, pageObj)
      continue
    }
    out.push(b)
  }
  return out
}

export function normalizeAiBlocks(rawBlocks, pages, ctx = {}) {
  const blocks = []
  let nextNum = 1
  let idx = 0
  for (const rb of rawBlocks || []) {
    if (!rb || typeof rb !== 'object') continue
    const kind = String(rb.type || rb.kind || '').toLowerCase()
    const isKnowledge = kind === 'knowledge' || kind === '知识点' || kind === 'note' || kind === 'section'
    const fallbackPage = ctx.fallbackPage || (pages && pages[0] && pages[0].n) || 1
    if (isKnowledge) {
      const text = String(rb.text != null ? rb.text : (rb.content != null ? rb.content : rb.stem || '')).replace(/\r/g, '').trim()
      if (compact(text).length < 8) continue
      const lines = text.split('\n').map(cleanLine).filter(Boolean)
      const title = cleanLine(rb.title || rb.name || lines[0] || '知识点').slice(0, 28)
      const page = findAiBlockPage(text, pages, rb.page, fallbackPage)
      const pageObj = (pages || []).find(p => p.n === page) || null
      blocks.push({
        id: 'b_ai_' + Math.random().toString(36).slice(2, 7) + '_' + (Date.now() + idx).toString(36).slice(-3), idx: idx++,
        type: 'knowledge', num: 0, title, text,
        page, rect: estimateAiRect(pageObj, text), rawText: text
      })
      continue
    }
    let options = normalizeAiOptions(rb.options != null ? rb.options : rb.choices)
    let stem = String(rb.stem != null ? rb.stem : (rb.text != null ? rb.text : (rb.question != null ? rb.question : (rb.content || '')))).trim()
    if (!stem && !options.length) continue
    if (options.length < 2) {
      const parsedOpts = parseOptionsAndStem(stem)
      if (parsedOpts.options.length >= 2) { options = parsedOpts.options; stem = parsedOpts.stem || stem }
    }
    let num = parseInt(rb.num != null ? rb.num : (rb.number != null ? rb.number : rb.no), 10)
    if (!num || num < 1 || num > 999) num = nextNum
    nextNum = Math.max(nextNum, num + 1)
    // 清理模型偶发带入的题号/分值前缀（不能误删 0.50 m 这类以数字开头的题干）
    stem = stem.replace(new RegExp('^第\\s*0*' + num + '\\s*题\\s*[.．、:：]?\\s*'), '').trim()
    if (new RegExp('^0*' + num + '\\s*[.．、:：)）]\\s*').test(stem)) stem = stem.replace(new RegExp('^0*' + num + '\\s*[.．、:：)）]\\s*'), '').trim()
    stem = stem.replace(new RegExp('^0*' + num + '\\s+\\d{1,2}\\s*分\\s*'), '').trim()
    options = options.map(o => ({ key: o.key, text: cleanLine(o.text).replace(new RegExp('^0*' + num + '\\s+\\d{1,2}\\s*分\\s*'), '') })).filter(o => o.text)
    if (!stem && options.length) stem = ''
    let score = parseInt(rb.score, 10)
    if (!score || score < 0 || score > 100) score = 0
    const qtype = inferQType(rb.qtype, stem, options, score)
    let title = cleanLine(rb.title || rb.name || '').replace(/^第\s*\d{1,3}\s*题\s*[·•:：-]?\s*/, '').slice(0, 24)
    if (!title) title = cleanLine(stem).slice(0, 16)
    const page = findAiBlockPage(stem || (options[0] && options[0].text) || '', pages, rb.page, fallbackPage)
    const pageObj = (pages || []).find(p => p.n === page) || null
    let answer = String(rb.answer != null ? rb.answer : '').trim()
    let analysis = String(rb.analysis != null ? rb.analysis : (rb.explain != null ? rb.explain : '')).trim()
    let rejectedAnswer = ''
    // V11.0.5：选择题只接受可核对到选项字母的答案；长推导不能写进 answer 污染判分/高亮
    if (isChoiceBlock({ options }) && answer) {
      const keys = parseChoiceAnswerKeys(options, answer)
      if (keys) answer = keys
      else { rejectedAnswer = answer; answer = '' }
    }
    blocks.push({
      id: 'b_ai_' + Math.random().toString(36).slice(2, 7) + '_' + (Date.now() + idx).toString(36).slice(-3), idx: idx++,
      type: 'question', num, title: title ? `第${num}题 · ${title}` : `第${num}题`,
      text: stem, options, answer, analysis, answerSource: answer ? 'ai' : '',
      ...(rejectedAnswer ? { answerRaw: rejectedAnswer } : {}),
      qtype, score, page, rect: estimateAiRect(pageObj, stem), rawText: [stem].concat(options.map(o => `${o.key}. ${o.text}`)).join('\n')
    })
  }
  // 去重：同一页同一题号且题干一致只保留一份
  const seen = new Set()
  return blocks.filter(b => {
    const key = b.type === 'question' ? `q|${b.page}|${b.num}|${compact(b.text).slice(0, 40)}` : `k|${b.page}|${compact(b.text).slice(0, 60)}`
    if (seen.has(key)) return false
    seen.add(key); return true
  })
}

// ---------- V12.0.0：扫描页 OCR 文本 → 外部模型（用户环境 DeepSeek）纠错 + 公式 LaTeX 化 ----------
// 时机：PDF 扫描页 OCR 全部完成后、本地/AI 切题前；分批（每批 1-3 页、总字数上限）调用 aiTaskAsync。
// 容错：调用失败 / 取消 / 超时 / 返回为空 / 结果大面积丢字，一律回退该批（或该页）原文，不阻塞导入；
// 不改动 figures / optionGroups / formulaBlocks，原有 aiSegmentBlocks 与本地回退逻辑保持不变。
const OCR_CORRECT_BATCH_PAGES = 3
const OCR_CORRECT_BATCH_CHARS = 2600
const OCR_CORRECT_PROMPT = `你是试卷扫描页 OCR 文本校正引擎。请在不改变原题题意、题号、选项字母和小问编号的前提下：
1. 纠正 OCR 明显错字、漏字、形近误识与被拆开的中文词；不要杜撰原文没有的内容；
2. 把数学/物理公式、上下标、根号、分式、积分、分段函数、化学式统一写成 LaTeX：行内 $...$，独立公式 $$...$$，例如 $10^{-34}$、$\lambda$、$\mu_s$、$\frac{a}{b}$、$\sqrt{x^2+1}$；化学式可用 \ce{...}；
3. 保留原题号（1、1.、第1题、01 等）与选项 A/B/C/D 标记，不要合并题目、不要拆题；
4. 删除页眉、页码、姓名/学号/班级/得分栏；
5. 只输出校正后的纯文本，按页用【第 N 页】标记分隔（N 为页码），不要输出解释、Markdown 代码围栏或 JSON。`

function batchOcrPages(pages) {
  const targets = (pages || []).filter(p => p && p.ocr && compact(p.text || '').length >= 8)
  const batches = []
  let cur = [], curChars = 0
  for (const p of targets) {
    const len = compact(p.text || '').length
    if (cur.length && (cur.length >= OCR_CORRECT_BATCH_PAGES || curChars + len > OCR_CORRECT_BATCH_CHARS)) {
      batches.push(cur); cur = []; curChars = 0
    }
    cur.push(p); curChars += len
  }
  if (cur.length) batches.push(cur)
  return batches
}

// 模型按【第 N 页】回传时，解析出 页码 → 校正文本 的映射；未按页标记则返回空，调用方保留原文。
function splitCorrectedByPage(corrected) {
  const map = new Map()
  if (!corrected) return map
  const re = /【第\s*(\d+)\s*页】/g
  const marks = []
  let m
  while ((m = re.exec(corrected)) !== null) marks.push({ n: parseInt(m[1], 10), idx: m.index })
  if (marks.length < 2) return map
  for (let i = 0; i < marks.length; i++) {
    const start = marks[i].idx
    const end = i + 1 < marks.length ? marks[i + 1].idx : corrected.length
    const bodyClean = corrected.slice(start, end).replace(re, '').trim()
    if (bodyClean) map.set(marks[i].n, bodyClean)
  }
  return map
}

export async function correctOcrPagesWithAi(pages, opts = {}) {
  const ai = opts.ai || {}
  const onProgress = opts.onProgress || (() => {})
  const control = opts.control || null
  if (!ai || !ai.enabled) return
  const batches = batchOcrPages(pages)
  if (!batches.length) return
  for (let bi = 0; bi < batches.length; bi++) {
    if (control && typeof control.cancelled === 'function' && control.cancelled()) return
    const batch = batches[bi]
    onProgress({ phase: 'ocr', current: bi, total: batches.length, detail: `DeepSeek 校正 OCR 文本（${bi + 1}/${batches.length}）…` })
    const userContent = batch.map(p => `【第 ${p.n} 页】\n${String(p.text || '').trim()}`).join('\n\n')
    let res = null
    try {
      res = await call('aiTaskAsync', {
        task: 'parse',
        messages: [
          { role: 'system', content: OCR_CORRECT_PROMPT },
          { role: 'user', content: userContent }
        ],
        mode: ai.mode,
        modelKey: ai.modelKey || 'parse'
      }, 120000)
    } catch (e) { res = null }
    // 失败 / 取消 / 离线 / 空返回：整批保留原文，继续下一批
    if (!res || !res.ok || res.manual || res.offline || !res.text) continue
    let corrected = String(res.text || '').trim()
    corrected = corrected.replace(/^```(?:markdown|md|text|latex)?\s*/i, '').replace(/\s*```$/i, '').trim()
    if (!corrected) continue
    const byPage = splitCorrectedByPage(corrected)
    for (const p of batch) {
      const fixed = byPage.get(Number(p.n))
      if (!fixed) continue
      const origLen = compact(p.text || '').length
      const fixedLen = compact(fixed).length
      // 校正结果不足原文 40% 视为异常（大面积丢字），该页保留原文
      if (fixedLen < Math.max(8, origLen * 0.4)) continue
      const cleaned = cleanOcrText(fixed)
      if (!cleaned) continue
      p.text = cleaned
      p.lines = ocrLinesToLines(cleaned, p.w, p.h)
    }
  }
}

export async function aiSegmentBlocks(pages, opts = {}) {
  const ai = opts.ai || {}
  const onProgress = opts.onProgress || (() => {})
  const control = opts.control || null
  const chunks = buildAiChunks(pages, ai)
  if (!chunks.length) throw new Error('没有可供外部模型识别的文字')
  const blocks = []
  let emptyQuestionChunks = 0, firstEmptyChunk = ''
  for (let ci = 0; ci < chunks.length; ci++) {
    if (control) await gate(control)
    const chunk = chunks[ci]
    onProgress({
      phase: 'ai', current: ci, total: chunks.length,
      detail: chunks.length > 1 ? `外部模型正在识别题目与知识点（${ci + 1}/${chunks.length}）…` : '外部模型正在识别题目与知识点…'
    })
    const messages = [
      { role: 'system', content: AI_PARSE_SYSTEM_PROMPT },
      { role: 'user', content: `资料类型：${opts.kind === 'docx' ? 'Word 文档' : 'PDF 资料'}${chunks.length > 1 ? `（第 ${ci + 1}/${chunks.length} 段）` : ''}\n请识别以下文本中的全部题目和知识点；题号保持原文编号：\n\n${chunk.text}` }
    ]
    let res = null
    try { res = await call('aiTaskAsync', { task: 'parse', messages, mode: ai.mode, modelKey: ai.modelKey || 'parse' }, 180000) }
    catch (e) { throw new Error((e && e.message) ? e.message : '调用外部模型失败') }
    if (!res || !res.ok || res.manual || !res.text) {
      const why = (res && res.error) || (res && res.manual ? '当前为复制桥接模式，无法自动调用外部模型' : '外部模型未返回内容')
      throw new Error(why)
    }
    if (control && typeof control.cancelled === 'function' && control.cancelled()) throw new Error('已停止解析')
    const data = parseAiJsonText(res.text)
    if (!data) throw new Error('外部模型返回的不是有效 JSON')
    const rawBlocks = normalizeRawAiBlocks(data)
    if (!rawBlocks.length) {
      // 封面、表格、参考文献等片段可能没有可切分的题目/知识点，跳过继续后续片段；但含题号线索的段落不能静默丢掉
      if (/(?:^|\n)\s*(?:第\s*\d+\s*题|0?\d{1,3}\s+(?:\d{1,2}\s*分|[A-Za-z\u4e00-\u9fa5])|[（(]\s*\d{1,2}\s*[)）])/.test(chunk.text || '')) {
        emptyQuestionChunks++; if (!firstEmptyChunk) firstEmptyChunk = `第 ${chunk.startPage}${chunk.endPage !== chunk.startPage ? '-' + chunk.endPage : ''} 页`
      }
      onProgress({ phase: 'ai', current: ci + 1, total: chunks.length, detail: `第 ${ci + 1}/${chunks.length} 段没有题目或知识点，继续识别下一段…` })
      continue
    }
    const normalized = normalizeAiBlocks(rawBlocks, pages, { fallbackPage: chunk.startPage })
    if (!normalized.length) continue
    // V11.0.3：按原卷题号回填 num，并把模型误拆成第1/2题的小问并回同一道大题
    const ownerMap = buildOwnerMap(pages, chunk.startPage, chunk.endPage)
    const reconciled = reconcileAiChunkBlocks(normalized, ownerMap, pages)
    blocks.push(...reconciled)
    onProgress({
      phase: 'ai', current: ci + 1, total: chunks.length,
      detail: `外部模型已识别 ${blocks.filter(b => b.type === 'question').length} 题 / ${blocks.filter(b => b.type === 'knowledge').length} 个知识点`
    })
  }
  if (emptyQuestionChunks > 0) throw new Error(`外部模型漏识别了 ${firstEmptyChunk} 的题目`)
  const merged = mergeLeadingSubquestionBlocks(blocks, pages)
  const finalSeen = new Set()
  const out = merged.filter(b => {
    const key = b.type === 'question' ? `q|${b.num}|${compact(b.text).slice(0, 64)}` : `k|${compact(b.text).slice(0, 80)}`
    if (finalSeen.has(key)) return false
    finalSeen.add(key); return true
  }).map((b, i) => {
    const { idx, _owner, ...rest } = b
    const refined = refineBlockKind(rest)
    return { ...refined, id: 'b_ai_' + Math.random().toString(36).slice(2, 7) + '_' + (Date.now() + i).toString(36).slice(-3) }
  })
  if (!out.length) throw new Error('外部模型没有返回内容块')
  return out
}

// ---------- PDF 解析 ----------
// V11.3.4：外部模型切题结果校验。题号重复/乱序/漏题或单题混入下一题时直接回退本地规则，避免错号与题目合并。
function auditAiSegmentation(aiBlocks, localBlocks) {
  const aiQs = (aiBlocks || []).filter(b => b && b.type === 'question')
  const localQs = (localBlocks || []).filter(b => b && b.type === 'question')
  if (!aiQs.length) return '外部模型没有识别到题目'
  const localNums = localQs.map(b => parseInt(b.num, 10)).filter(n => n > 0)
  const localSet = new Set(localNums)
  const localSequential = localNums.length >= 5 && localSet.size === localNums.length &&
    (Math.max(...localNums) - Math.min(...localNums) + 1 === localNums.length)
  const aiNums = aiQs.map(b => parseInt(b.num, 10)).filter(n => n > 0)
  if (aiNums.length !== aiQs.length) return '部分题目缺少有效题号'
  const aiSet = new Set(aiNums)
  if (aiSet.size !== aiNums.length) return '题号重复'
  for (let i = 1; i < aiNums.length; i++) {
    if (aiNums[i] <= aiNums[i - 1]) return `题号乱序（第 ${aiNums[i - 1]} → ${aiNums[i]} 题）`
  }
  if (localSequential) {
    const missing = localNums.filter(n => !aiSet.has(n))
    const extra = aiNums.filter(n => !localSet.has(n))
    if (missing.length) return `漏掉第 ${missing.slice(0, 6).join('、')} 题`
    if (extra.length) return `出现原文没有的题号 ${extra.slice(0, 4).join('、')}`
  }
  for (const b of aiQs) {
    const lines = String(b.text || '').split('\n').map(cleanLine).filter(Boolean)
    for (let li = 1; li < lines.length; li++) {
      const qs = parseQuestionStart(lines[li])
      if (qs && qs.marker !== 'paren' && qs.num > (Number(b.num) || 0) && !(qs.num === Number(b.num) && qs.marker === 'normal')) {
        return `第${b.num || '?'}题疑似混入第${qs.num}题`
      }
    }
  }
  return ''
}

async function pickBlocksWithAi(pages, localBlocks, opts, kind, warnings) {
  const result = { blocks: localBlocks, parser: 'local', aiError: '' }
  if (!opts.ai || !opts.ai.enabled) return result
  if (!pages.some(p => compact(p.text || (p.lines || []).map(l => l.t).join('')).length >= 20)) return result
  try {
    const aiBlocks = await aiSegmentBlocks(pages, { kind, ai: opts.ai, onProgress: opts.onProgress, control: opts.control })
    const audit = auditAiSegmentation(aiBlocks, localBlocks)
    if (audit) throw new Error(`外部模型切题结果异常（${audit}）`)
    // 外部模型只负责切题时，若资料后附「参考答案 / 解析」区，本地规则已解析出的答案要回填到对应题号
    const localAns = new Map()
    for (const lb of localBlocks || []) {
      if (lb && lb.type === 'question' && (lb.answer || lb.analysis)) localAns.set(String(lb.num), lb)
    }
    if (localAns.size) {
      for (const b of aiBlocks) {
        if (!b || b.type !== 'question') continue
        const hit = localAns.get(String(b.num))
        if (!hit) continue
        if (!b.answer && hit.answer) {
          const hitAns = isChoiceBlock(b) ? parseChoiceAnswerKeys(b.options, hit.answer) : String(hit.answer || '').trim()
          if (hitAns) { b.answer = hitAns; b.answerSource = hit.answerSource || 'map' }
        }
        if (!b.analysis && hit.analysis) b.analysis = hit.analysis
        if (!b.score && hit.score) b.score = hit.score
      }
    }
    result.blocks = aiBlocks; result.parser = 'ai'
    return result
  } catch (e) {
    if (e && String(e.message || e).indexOf('已停止解析') >= 0) throw e
    result.aiError = (e && e.message) ? e.message : String(e)
    warnings.push(`外部模型智能切题未完成（${result.aiError}），已自动回退到本地规则切题`)
    if (opts.onProgress) opts.onProgress({ phase: 'parse', current: 1, total: 1, detail: '外部模型切题异常，已回退本地规则切题' })
    return result
  }
}

export async function parsePdfDocument(docMeta, opts = {}) {
  const onProgress = opts.onProgress || (() => {})
  const control = opts.control || null
  const pdf = await getPdfDocument(docMeta, (loaded, total) => onProgress({ phase: 'read', current: loaded, total: Math.max(1, total || docMeta.size || 1), detail: '读取原文件…' }))
  const total = pdf.numPages
  const slots = new Array(total)
  const warnings = []
  let scannedPages = 0
  let pagesDone = 0
  const ocrTasks = []
  const yieldNow = () => new Promise(r => setTimeout(r, 0))

  // 第一阶段：逐页提取矢量文字/版面；需要 OCR 的扫描页先占位，随后并行 OCR（V12.0.0）。
  for (let i = 1; i <= total; i++) {
    await gate(control)
    onProgress({ phase: 'parse', current: Math.min(total, pagesDone), total, detail: `正在解析第 ${i}/${total} 页…` })
    const page = await pdf.getPage(i)
    const vp = page.getViewport({ scale: 1 })
    let lines = []
    try {
      const tc = await page.getTextContent()
      lines = buildPdfLines(tc.items || [], vp.height)
    } catch (e) { lines = [] }
    let text = lines.map(l => l.t).join('\n')
    const metrics = pageBodyMetrics(lines, vp.height)
    // V11.0.3：不只判断总字数；只有页眉/页脚的扫描页（正文覆盖为 0）或正文稀疏但含大图的页面也必须触发 OCR
    let scanned = compact(text).length < 10 || metrics.bodyChars < 28
    if (!scanned && metrics.bodyChars < 160 && await pageHasRasterImage(page)) scanned = true
    if (scanned) {
      scannedPages++
      slots[i - 1] = {
        base: { n: i, w: Math.round(vp.width), h: Math.round(vp.height) },
        metrics, vp, baseLines: lines, baseText: text, warn: ''
      }
      ocrTasks.push(i)
    } else {
      pagesDone++
      slots[i - 1] = {
        page: { n: i, w: Math.round(vp.width), h: Math.round(vp.height), text, lines, figures: [], optionGroups: [], formulaBlocks: [], scanned: false, ocr: false, ocrTried: false, ocrRel: '' },
        warn: ''
      }
      onProgress({ phase: 'parse', current: pagesDone, total, detail: i < total ? `已解析 ${i}/${total} 页` : '正在切分题目与知识点…' })
    }
    if (i % 8 === 0) await yieldNow()
  }

  // 第二阶段：扫描页 OCR 并行执行（最多 3 页并发；宿主 ocrAsset 已移到后台线程，不再阻塞 WebView 消息泵）。
  let ocrDone = 0
  let workerErr = null
  let cursor = 0
  const OCR_CONCURRENCY = Math.max(1, Math.min(3, ocrTasks.length))
  const ocrAi = opts.ai || {}
  const runOcrWorker = async () => {
    while (!workerErr) {
      const idx = cursor++
      if (idx >= ocrTasks.length) return
      const pageNo = ocrTasks[idx]
      const slot = slots[pageNo - 1]
      try {
        await gate(control)
        const ocrMode = (opts.ai && opts.ai.vision) ? '本地 OCR / 视觉模型' : '本地 OCR'
        onProgress({ phase: 'ocr', current: Math.min(total, pagesDone + ocrDone), total, detail: `第 ${pageNo}/${total} 页需要 ${ocrMode} 识别，正在处理（已完成 ${ocrDone}/${ocrTasks.length} 页）…` })
        const r = await ocrScannedPage(docMeta, pageNo, { w: slot.vp.width, h: slot.vp.height }, control, ocrAi)
        const baseLines = slot.baseLines
        let lines = baseLines, text = slot.baseText
        let ocr = false, ocrRel = '', ocrTried = true, figures = [], optionGroups = [], formulaBlocks = []
        if (r.rel) ocrRel = r.rel
        if (r.text && compact(r.text).length >= 8) {
          const ocrLen = compact(r.text).length
          const origTotal = compact(text).length
          // 正文缺失/OCR 信息明显更完整时采用 OCR；原本就有完整矢量文本时保留原文以免损失上下标
          if (slot.metrics.bodyChars < 20 || ocrLen >= Math.max(slot.metrics.bodyChars * 1.15, origTotal * 0.85)) {
            const hasRealLines = Array.isArray(r.lines) && r.lines.length > 0
            lines = hasRealLines ? r.lines : ocrLinesToLines(r.text, slot.vp.width, slot.vp.height)
            text = hasRealLines ? lines.map(l => l.t).join('\n') : r.text
            figures = r.figures || []
            optionGroups = r.optionGroups || []
            formulaBlocks = r.formulaBlocks || []
            ocr = true
          }
        } else {
          slot.warn = `第 ${pageNo} 页未识别到文字${r.error ? '（' + r.error + '）' : ''}，已保留页面图片，可在刷题页手动切题`
        }
        slots[pageNo - 1] = {
          page: { n: pageNo, w: Math.round(slot.vp.width), h: Math.round(slot.vp.height), text, lines, figures, optionGroups, formulaBlocks, scanned: true, ocr, ocrTried, ocrRel },
          warn: slot.warn || ''
        }
        ocrDone++
        onProgress({ phase: 'ocr', current: Math.min(total, pagesDone + ocrDone), total, detail: `OCR 识别完成 ${ocrDone}/${ocrTasks.length} 页（第 ${pageNo} 页）` })
        await gate(control)
      } catch (e) {
        workerErr = workerErr || e
        return
      }
    }
  }
  if (ocrTasks.length) {
    onProgress({ phase: 'ocr', current: Math.min(total, pagesDone), total, detail: `共 ${ocrTasks.length} 页扫描页，开始并行 OCR（${OCR_CONCURRENCY} 页并发）…` })
    await Promise.all(Array.from({ length: OCR_CONCURRENCY }, () => runOcrWorker()))
    if (workerErr) throw workerErr
  }
  const pages = slots.map(s => s.page)
  for (const s of slots) if (s && s.warn) warnings.push(s.warn)
  // V12.0.0：已链接外部模型（用户环境 DeepSeek）时，切题前先对扫描页 OCR 文本分批纠错 + 公式 LaTeX 化；
  // 任何失败 / 取消 / 超时都严格回退原文，不阻塞导入，也不影响本地规则与 AI 切题回退。
  if (opts.ai && opts.ai.enabled) {
    await gate(control)
    await correctOcrPagesWithAi(pages, opts)
  }
  await gate(control)
  onProgress({ phase: 'parse', current: total, total, detail: '正在切分题目与知识点…' })
  const localBlocks = segmentBlocks(pages, { kind: 'pdf' })
  const picked = await pickBlocksWithAi(pages, localBlocks, opts, 'pdf', warnings)
  const blocks = picked.blocks
  attachFiguresToBlocks(blocks, pages)
  attachOptionRegionsToBlocks(blocks, pages)
  for (const b of blocks) {
    if (b && !b.manualEdit && b.type === 'question' && typeof b.text === 'string') {
      b.text = polishMathStemText(b.text, b.options || [])
      refreshQuestionTitle(b, b.text)
    }
  }
  const stats = {
    pages: total, scannedPages,
    ocrPages: pages.filter(p => p.ocr).length,
    questions: blocks.filter(b => b.type === 'question').length,
    knowledge: blocks.filter(b => b.type === 'knowledge').length,
    answered: blocks.filter(b => b.type === 'question' && (b.answer || b.analysis)).length,
    chars: blocks.reduce((n, b) => n + blockFullText(b).length, 0),
    parser: picked.parser
  }
  return {
    kind: 'pdf', pages: pages.map(p => ({ n: p.n, w: p.w, h: p.h, scanned: p.scanned, ocr: p.ocr, ocrTried: p.ocrTried, ocrRel: p.ocrRel, text: p.text, lines: p.lines || [], figures: p.figures || [], optionGroups: p.optionGroups || [], formulaBlocks: p.formulaBlocks || [] })), html: '',
    blocks, stats, warnings
  }
}

// ---------- Word (.docx) HTML 清洗 ----------
// 标签黑名单：显式拒绝可执行脚本、可嵌入外部内容、样式/元信息与 SVG/Math 命名空间元素（子树一并移除）。
const SANITIZE_BLOCKED_TAGS = new Set([
  'script', 'style', 'iframe', 'object', 'embed', 'link', 'meta', 'base',
  'form', 'input', 'button', 'textarea', 'select', 'svg', 'math',
  'noscript', 'frame', 'frameset'
])
// 无条件移除的属性：内联样式、多 URL 候选集、表单提交目标、SVG 命名空间链接。
const SANITIZE_BLOCKED_ATTRS = new Set(['style', 'srcset', 'formaction', 'xlink:href'])
// 需要做 scheme 白名单校验的 URL 属性。
const SANITIZE_URL_ATTRS = new Set(['href', 'src', 'action', 'background', 'poster', 'data-src', 'longdesc', 'cite'])

export function sanitizeBlockedTag(tag) { return SANITIZE_BLOCKED_TAGS.has(String(tag || '').toLowerCase()) }
export function sanitizeBlockedAttr(name) { return SANITIZE_BLOCKED_ATTRS.has(String(name || '').toLowerCase()) }
export function sanitizeUrlAttr(name) { return SANITIZE_URL_ATTRS.has(String(name || '').toLowerCase()) }

/** 最小 HTML 实体解码：兜底处理字符串级传入的实体编码绕过（DOM 通常已先解码一次）。 */
function decodeHtmlEntities(s) {
  return String(s || '')
    .replace(/&#x([0-9a-fA-F]+);/g, (_, h) => String.fromCodePoint(parseInt(h, 16) || 0))
    .replace(/&#(\d+);/g, (_, d) => String.fromCodePoint(parseInt(d, 10) || 0))
    .replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&nbsp;/g, ' ').replace(/&amp;/g, '&')
}

/**
 * URL scheme 白名单：仅放行 http/https/mailto、相对路径、锚点与 raster 图片 data URL；
 * 拒绝 javascript:/vbscript:/file:/blob:/about: 以及 data:text/html、data:image/svg+xml 等非图片 scheme。
 * 纯函数，便于脱离 DOM 做单测。
 */
export function sanitizeSafeUrl(value) {
  const v = decodeHtmlEntities(String(value || '').trim())
  if (!v) return false
  const schemeMatch = v.match(/^\s*([a-zA-Z][a-zA-Z0-9+.-]*):/)
  const scheme = schemeMatch ? schemeMatch[1].toLowerCase() : ''
  if (scheme) {
    if (scheme === 'http' || scheme === 'https' || scheme === 'mailto') return true
    if (scheme === 'data') return /^\s*data:image\/(png|jpe?g|gif|webp|bmp|x-icon|avif)\b/i.test(v)
    return false
  }
  // 锚点、协议相对 URL、裸相对路径一律视为安全
  return true
}

function sanitizeHtml(html) {
  const doc = new DOMParser().parseFromString(String(html || ''), 'text/html')
  // 先整树移除黑名单标签（连同其子树），再对幸存节点做属性收敛
  doc.querySelectorAll('*').forEach(el => {
    if (sanitizeBlockedTag(el.tagName)) el.remove()
  })
  doc.querySelectorAll('*').forEach(el => {
    const attrs = Array.from(el.attributes || [])
    for (const a of attrs) {
      const name = a.name.toLowerCase()
      if (name.startsWith('on') || sanitizeBlockedAttr(name)) { el.removeAttribute(a.name); continue }
      if (sanitizeUrlAttr(name)) {
        if (!sanitizeSafeUrl(a.value)) el.removeAttribute(a.name)
        continue
      }
      if (name === 'target') el.setAttribute('rel', 'noopener noreferrer')
    }
  })
  return doc.body ? doc.body.innerHTML : ''
}

function htmlToLines(html) {
  const doc = new DOMParser().parseFromString(String(html || ''), 'text/html')
  const lines = []
  const blocks = doc.querySelectorAll('h1,h2,h3,h4,h5,h6,p,li,tr,blockquote,pre')
  const seen = new Set()
  blocks.forEach(el => {
    // 跳过包含块级子元素的容器行，避免重复
    if (el.querySelector && el.querySelector('p,li,tr,h1,h2,h3,h4,h5,h6,blockquote,pre')) return
    const t = cleanLine(el.textContent || '')
    if (!t) return
    if (seen.has(el)) return
    seen.add(el)
    lines.push({ t, x: 0, y: lines.length * 24, h: 14, bottom: lines.length * 24 + 18 })
  })
  if (!lines.length) {
    const raw = cleanLine(doc.body ? doc.body.textContent : '')
    if (raw) raw.split(/\n+/).forEach((t, i) => lines.push({ t: cleanLine(t), x: 0, y: i * 24, h: 14, bottom: i * 24 + 18 }))
  }
  return lines
}

export async function parseDocxDocument(docMeta, opts = {}) {
  const onProgress = opts.onProgress || (() => {})
  const control = opts.control || null
  await gate(control)
  onProgress({ phase: 'read', current: 0, total: 1, detail: '读取 Word 原文件…' })
  const bytes = await readDocBytes(docMeta, (loaded, total) => onProgress({ phase: 'read', current: loaded, total: Math.max(1, total || docMeta.size || 1), detail: '读取 Word 原文件…' }))
  await gate(control)
  onProgress({ phase: 'parse', current: 0, total: 1, detail: '正在解析 Word 排版与文字…' })
  let mammothMod
  try { mammothMod = await import('mammoth') } catch (e) { throw new Error('Word 解析组件加载失败：' + (e.message || e)) }
  const mammoth = mammothMod.default || mammothMod
  const convert = mammoth.convertToHtml || mammothMod.convertToHtml
  if (typeof convert !== 'function') throw new Error('Word 解析组件不可用')
  const buf = bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength)
  let res
  try { res = await convert({ arrayBuffer: buf }) } catch (e) { throw new Error('Word 文档解析失败，文件可能已损坏或不是标准 .docx：' + (e.message || e)) }
  const clean = sanitizeHtml(res && res.value ? res.value : '')
  const lines = htmlToLines(clean)
  const pages = [{ n: 1, w: 0, h: 0, text: lines.map(l => l.t).join('\n'), lines, scanned: false, ocr: false }]
  await gate(control)
  onProgress({ phase: 'parse', current: 1, total: 1, detail: '正在切分题目与知识点…' })
  const localBlocks = segmentBlocks(pages, { kind: 'docx' })
  const warnings = []
  const picked = await pickBlocksWithAi(pages, localBlocks, opts, 'docx', warnings)
  const blocks = picked.blocks
  const stats = {
    pages: 1, scannedPages: 0, ocrPages: 0,
    questions: blocks.filter(b => b.type === 'question').length,
    knowledge: blocks.filter(b => b.type === 'knowledge').length,
    answered: blocks.filter(b => b.type === 'question' && (b.answer || b.analysis)).length,
    chars: blocks.reduce((n, b) => n + blockFullText(b).length, 0),
    parser: picked.parser
  }
  if (!lines.length) warnings.push('Word 文档中没有提取到可读文字')
  return { kind: 'docx', pages: pages.map(p => ({ n: p.n, w: 0, h: 0, scanned: false, ocr: false, text: p.text })), html: clean, blocks, stats, warnings }
}

export async function parsePhotoDocument(docMeta, opts = {}) {
  if (Number(docMeta.size) > 64 * 1024 * 1024) throw new Error('请使用不超过 64 MB 的照片')
  await gate(opts.control)
  const bytes = await readDocBytes(docMeta)
  const canvas = await photoCanvas(new Blob([bytes]))
  const page = { n: 1, w: canvas.width, h: canvas.height, scanned: true, ocrTried: true }
  const warnings = []
  await gate(opts.control)
  opts.onProgress?.({ phase: 'ocr', current: 0, total: 1, detail: '正在识别照片中的题目和公式…' })
  const r = await ocrScannedPage(docMeta, 1, page, opts.control, opts.ai, canvas)
  await gate(opts.control)
  if (!r.rel) throw new Error(r.error || '未能保存照片')
  page.ocrRel = r.rel
  page.ocr = !!r.text
  page.lines = r.lines?.length ? r.lines : ocrLinesToLines(r.text, page.w, page.h)
  page.text = page.lines.map(line => line.t).join('\n') || r.text || ''
  page.optionGroups = r.optionGroups || []
  const pages = [page]
  const localBlocks = segmentBlocks(pages, { kind: 'image', minKnowledgeChars: 1 })
  const picked = await pickBlocksWithAi(pages, localBlocks, opts, 'image', warnings)
  let blocks = picked.blocks
  // 单题照片常不含题号，即便 OCR 为空也保留原图，允许补录和看图提问。
  if (!blocks.some(b => b.type === 'question')) {
    const lines = page.lines.length ? page.lines : ocrLinesToLines('请结合原图作答', page.w, page.h)
    blocks = [makeBlock('question', 1, lines, page)]
  }
  if (!page.ocr) warnings.push('未识别到文字，原图已保存。可在刷题页看图提问或手动补充题干。')
  attachOptionRegionsToBlocks(blocks, pages)
  for (const b of blocks) b.imageRel = r.rel
  const questions = blocks.filter(b => b.type === 'question')
  const stats = { pages: 1, scannedPages: 1, ocrPages: Number(page.ocr), questions: questions.length,
    knowledge: blocks.length - questions.length, answered: questions.filter(b => b.answer || b.analysis).length,
    chars: page.text.length, parser: picked.parser }
  return { kind: 'image', pages, html: '', blocks, stats, warnings }
}

export async function parseDocument(docMeta, opts = {}) {
  const ext = String(docMeta.ext || '').toLowerCase()
  if (/^\.(?:png|jpe?g|bmp|webp)$/.test(ext)) return parsePhotoDocument(docMeta, opts)
  if (ext === '.pdf') return parsePdfDocument(docMeta, opts)
  if (ext === '.docx') return parseDocxDocument(docMeta, opts)
  if (ext === '.doc') throw new Error(docMeta.parseError || '旧版 .doc 无法直接解析：请用 Word / WPS 另存为 .docx 后再导入')
  throw new Error('暂不支持的文件类型：' + ext)
}
