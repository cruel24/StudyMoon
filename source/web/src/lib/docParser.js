// V11.0 资料库：PDF / Word 解析、扫描页自动 OCR、题目与知识点本地切分
import { call } from './bridge.js'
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

async function ocrScannedPage(docMeta, pageNum, page, control, ai = {}) {
  // 渲染为高清图片并走宿主 OCR；首次结果不足时自动增强/对比度重试，配置了视觉模型时优先采用视觉转写
  const canvas = document.createElement('canvas')
  const targetW = 2400
  const scale = Math.min(4.2, Math.max(2, targetW / Math.max(1, page.w || 900)))
  try { await renderPdfPage(docMeta, pageNum, canvas, scale) } catch (e) { return { text: '', rel: '', error: e.message } }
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
      const r = await call('ocrAsset', params, 120000)
      if (r && r.ok) {
        const t = cleanOcrText(r.text || '')
        if (t) candidates.push({ text: t, score: ocrTextScore(t), engine: r.externalOcrUsed ? 'external' : 'windows' })
      }
    } catch (e) {}
  }
  const bestSoFar = () => candidates.slice().sort((a, b) => b.score - a.score)[0] || null

  // 第一次：标准高清识别（作为基础结果与视觉模型失败时的兜底）
  await tryOcr({ rel })
  // 配置了支持图片的视觉模型：优先做一次版面转写；成功则无需再跑本地增强变体，省时省磁盘
  if (ai && ai.vision) {
    await gate(control)
    const vt = await visionTranscribePage(dataUrl, pageNum, ai, control)
    if (vt) candidates.push({ text: vt, score: ocrTextScore(vt) + 25, engine: 'vision' })
  }
  // 本地 OCR 仍偏少（或视觉模型未配置/失败）时：强制增强变体再试
  if (!bestSoFar() || ocrLooksPoor(bestSoFar().text, page)) await tryOcr({ rel, forceEnhance: true })
  // 仍不足时：前端灰度对比度增强后重识别（针对灰色底/低对比度扫描件）
  if (!bestSoFar() || ocrLooksPoor(bestSoFar().text, page)) {
    try {
      const c2 = contrastCanvasForOcr(canvas)
      const d2 = c2.toDataURL('image/png')
      const s2 = await call('saveDataUrl', { dataUrl: d2, ext: '.png' }, 60000)
      if (s2 && s2.rel) await tryOcr({ rel: s2.rel, forceEnhance: true })
    } catch (e) {}
  }
  candidates.sort((a, b) => b.score - a.score)
  const best = candidates[0]
  if (!best || !best.text) return { text: '', rel, error: 'OCR 未识别到文字' }
  return { text: best.text, rel, error: '' }
}

function cleanOcrText(t) {
  // 少量 OCR 高频偏旁拆分误识别（如“法→氵去、组→纟且”）的保守纠正；去掉 Windows OCR 在中文字符间插入的多余空格
  return String(t || '').replace(/\r/g, '').replace(/氵去/g, '法').replace(/纟且/g, '组')
    .split('\n').map(raw => {
      let l = cleanLine(raw)
      l = l.replace(/([\u4e00-\u9fff])[ \t]+(?=[\u4e00-\u9fff])/g, '$1')
      l = l.replace(/([\u4e00-\u9fff])[ \t]+([，。；：、！？（）《》“”‘’])/g, '$1$2')
      l = l.replace(/([，。；：、！？（）《》“”‘’])[ \t]+([\u4e00-\u9fff])/g, '$1$2')
      return l
    }).filter(Boolean).join('\n')
}

// ---------- 切题 / 知识点切分 ----------
const ANSWER_HEAD = /^(?:参考答案(?:与解析|及解析)?|答案与解析|答案及解析|答案解析|习题答案|答案)\s*[:：]?\s*$/
const Q_START = /^\s*(?:第\s*(\d{1,3})\s*题\s*[.．、:：]?|(\d{1,3})\s*[.．、)）]\s*(?!\d)|[（(]\s*(\d{1,3})\s*[)）]\s*)/
const SECTION_HEAD = /^\s*(?:第\s*[一二三四五六七八九十\d]+\s*(?:部分|大题)?\s*[、.．:：]?\s*)?[一二三四五六七八九十]+\s*[、.．]\s*(?:单项选择题?|多项选择题?|选择题|填空题|计算题|解答题|简答题|判断题|实验题|综合题|证明题|应用?题)/
const PAGE_MARK_RE = /(?:第\s*\d+\s*\/\s*\d+\s*页|第\s*\d+\s*页\s*[（(]?共\s*\d+\s*页|^\s*[-—]?\s*\d{1,3}\s*[-—]?\s*$|^\s*\d{1,3}\s*\/\s*\d{1,3}\s*$)/
const KNOWLEDGE_ANCHOR = /^(?:常用(?:物理)?常数(?:与换算)?|常用(?:物理)?公式(?:表|汇总)?|公式(?:汇总|表|大全)|附录\s*[A-Za-z一二三四五六七八九十\d]*(?:\s|$)|知识梳理|本章小结|核心概念|知识点\s*[:：]|知识点清单)/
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
  if (!b || b.type !== 'question') return b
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
    const rest = s.slice(m[0].length).trim()
    // 排除“1.5 MPa”之类或纯选项行
    if (/^[A-H]\s*[.．、)）:]/.test(rest) && rest.length < 3) return null
    if (/^(?:页|第\s*\d+\s*页)$/.test(rest)) return null
    return { num, rest, marker: m[3] ? 'paren' : 'normal' }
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
  const re = /(?:^|[\s，；;、])([A-Ha-h])\s*[.．、,，:：)）]\s*/g
  const hits = []
  let m, expectCode = 65
  while ((m = re.exec(text))) {
    const key = m[1].toUpperCase()
    const code = key.charCodeAt(0)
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
    const rect = pageObj ? {
      x: 22, y: Math.max(0, Math.round(firstLine.y - 8)),
      w: Math.max(120, Math.round((pageObj.w || 600) - 44)),
      h: Math.max(24, Math.round(lastLine.bottom - firstLine.y + 16))
    } : null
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
    rect: pageObj ? {
      x: 22, y: Math.max(0, Math.round(firstLine.y - 8)),
      w: Math.max(120, Math.round((pageObj.w || 600) - 44)),
      h: Math.max(24, Math.round(lastLine.bottom - firstLine.y + 16))
    } : null,
    ...meta
  }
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
  const pageObjOf = (page) => opts.kind === 'docx' ? { n: 1, w: 0, h: 0 } : page
  const flush = () => {
    if (!cur) return
    if (cur.type === 'question') {
      if (cur.lines.length || cur.startLine) {
        const extra = { startLine: cur.startLine || undefined }
        if (cur.score) extra.score = cur.score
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
    if (runningLines.has(compact(t)) || isDecorativeLine(t)) continue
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
      cur = { type: 'question', num: qs.num, lines: [], startLine: line, page: pageObj, score: qs.score || 0 }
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
5. 不要编造答案或解析，原文没有就留空字符串；保留原公式、符号、上下标和单位，不要改写题意；若文本来自 OCR，可修正明显错字但不要杜撰内容；
6. page 为该块开始所在的页码（数字）。title 不超过 30 字，可概括本题考点；
7. 原卷大题号（如“17 10 分”“01”“第9题”）必须保留为 num；跨页/跨段也保持原卷编号。计算题里的（1）（2）只是同一题的小问，绝不能各算一题，也不能把题号重置为 1、2；
8. 若原文明确给出选择题答案，answer 只能填写选项字母（如 "D" 或 "AC"），不得填写推导或选项原文；原文没有答案就留空，解析写进 analysis；
9. 只有含题干、选项、设问或待求解任务的才是 question；讲义里的“1. 定义 / 2. 定理 / 3. 性质 / 1. 研究内容 / 实验原理 / 注意事项 / 本章小结”等编号段落必须输出为 knowledge，不要因为带数字编号就当题目；纯公式表、知识清单、课堂讲义按小节合并为 knowledge，不要把每一行或每个编号都拆成一道题。`;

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
  const maxScan = Math.min(lines.length, first + 90)
  for (let i = first + 1; i < maxScan; i++) {
    const c = lines[i].c
    if (!c) continue
    const probe = c.slice(0, Math.min(10, c.length))
    const hit = probe.length >= 4 ? comp.includes(probe) : (c.length >= 2 && comp.includes(c))
    if (hit) { last = i; misses = 0 }
    else { misses++; if (misses >= 5) break }
  }
  const f = lines[first].l, l = lines[last].l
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
async function pickBlocksWithAi(pages, localBlocks, opts, kind, warnings) {
  const result = { blocks: localBlocks, parser: 'local', aiError: '' }
  if (!opts.ai || !opts.ai.enabled) return result
  if (!pages.some(p => compact(p.text || (p.lines || []).map(l => l.t).join('')).length >= 20)) return result
  try {
    const aiBlocks = await aiSegmentBlocks(pages, { kind, ai: opts.ai, onProgress: opts.onProgress, control: opts.control })
    const aiQ = aiBlocks.filter(b => b.type === 'question').length
    const localQ = localBlocks.filter(b => b.type === 'question').length
    if (!aiBlocks.length || (localQ >= 3 && aiQ === 0)) throw new Error('外部模型没有识别到题目')
    if (localQ >= 3 && aiQ < Math.max(1, Math.floor(localQ * 0.7))) throw new Error(`外部模型只识别到 ${aiQ} 题，本地规则识别到 ${localQ} 题，疑似漏题，已回退本地规则`)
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
    if (opts.onProgress) opts.onProgress({ phase: 'parse', current: 1, total: 1, detail: '外部模型不可用，已回退本地规则切题' })
    return result
  }
}

export async function parsePdfDocument(docMeta, opts = {}) {
  const onProgress = opts.onProgress || (() => {})
  const control = opts.control || null
  const pdf = await getPdfDocument(docMeta, (loaded, total) => onProgress({ phase: 'read', current: loaded, total: Math.max(1, total || docMeta.size || 1), detail: '读取原文件…' }))
  const total = pdf.numPages
  const pages = []
  const warnings = []
  let scannedPages = 0
  for (let i = 1; i <= total; i++) {
    await gate(control)
    onProgress({ phase: 'parse', current: i - 1, total, detail: `正在解析第 ${i}/${total} 页…` })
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
    let ocr = false, ocrRel = '', ocrTried = false
    if (scanned) {
      scannedPages++
      const ocrMode = (opts.ai && opts.ai.vision) ? '本地 OCR / 视觉模型' : '本地 OCR'
      onProgress({ phase: 'ocr', current: i - 1, total, detail: `第 ${i}/${total} 页需要 ${ocrMode} 识别，正在处理…` })
      const r = await ocrScannedPage(docMeta, i, { w: vp.width, h: vp.height }, control, opts.ai || {})
      ocrTried = true
      if (r.rel) ocrRel = r.rel
      if (r.text && compact(r.text).length >= 8) {
        const ocrLen = compact(r.text).length
        const origTotal = compact(text).length
        // 正文缺失/OCR 信息明显更完整时采用 OCR；原本就有完整矢量文本时保留原文以免损失上下标
        if (metrics.bodyChars < 20 || ocrLen >= Math.max(metrics.bodyChars * 1.15, origTotal * 0.85)) {
          text = r.text
          lines = ocrLinesToLines(text, vp.width, vp.height)
          ocr = true
        }
      } else {
        warnings.push(`第 ${i} 页未识别到文字${r.error ? '（' + r.error + '）' : ''}，已保留页面图片，可在刷题页手动切题`)
      }
    }
    pages.push({
      n: i, w: Math.round(vp.width), h: Math.round(vp.height), text, lines,
      scanned, ocr, ocrTried, ocrRel
    })
    onProgress({ phase: 'parse', current: i, total, detail: i < total ? `已解析 ${i}/${total} 页` : '正在切分题目与知识点…' })
  }
  await gate(control)
  const localBlocks = segmentBlocks(pages, { kind: 'pdf' })
  const picked = await pickBlocksWithAi(pages, localBlocks, opts, 'pdf', warnings)
  const blocks = picked.blocks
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
    kind: 'pdf', pages: pages.map(p => ({ n: p.n, w: p.w, h: p.h, scanned: p.scanned, ocr: p.ocr, ocrTried: p.ocrTried, ocrRel: p.ocrRel, text: p.text })), html: '',
    blocks, stats, warnings
  }
}

// ---------- Word (.docx) 解析 ----------
function sanitizeHtml(html) {
  const doc = new DOMParser().parseFromString(String(html || ''), 'text/html')
  const banned = 'script,style,iframe,object,embed,link,meta,form,input,button,textarea,select'
  doc.querySelectorAll(banned).forEach(el => el.remove())
  doc.querySelectorAll('*').forEach(el => {
    const attrs = Array.from(el.attributes || [])
    for (const a of attrs) {
      const name = a.name.toLowerCase()
      if (name.startsWith('on')) el.removeAttribute(a.name)
      else if ((name === 'href' || name === 'src' || name === 'xlink:href') && /^\s*javascript:/i.test(a.value || '')) el.removeAttribute(a.name)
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

export async function parseDocument(docMeta, opts = {}) {
  const ext = String(docMeta.ext || '').toLowerCase()
  if (ext === '.pdf') return parsePdfDocument(docMeta, opts)
  if (ext === '.docx') return parseDocxDocument(docMeta, opts)
  if (ext === '.doc') throw new Error(docMeta.parseError || '旧版 .doc 无法直接解析：请用 Word / WPS 另存为 .docx 后再导入')
  throw new Error('暂不支持的文件类型：' + ext)
}