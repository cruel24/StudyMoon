// Selection-question answer helpers.
//
// Choice answers must be normalized to option letters (A-H) before they are
// stored, graded, or used to highlight options. Never scan arbitrary prose for
// letters A-H: derivations contain plenty of a/b/c/d/e/f/g/h characters and
// previously caused every option to look correct.

export function optionKeysOf(options) {
  if (!Array.isArray(options) || options.length < 2) return []
  const keys = []
  for (const o of options) {
    const k = String((o && o.key) || '').trim().toUpperCase()
    if (/^[A-H]$/.test(k) && !keys.includes(k)) keys.push(k)
  }
  return keys
}

export function isChoiceBlock(block) {
  return optionKeysOf(block && block.options).length >= 2
}

function toHalfWidth(s) {
  return String(s == null ? '' : s).replace(/[Ａ-Ｚａ-ｚ]/g, ch => String.fromCharCode(ch.charCodeAt(0) - 0xFEE0))
}

function compactOptionText(s) {
  return toHalfWidth(s)
    .replace(/\\lambda\b/gi, 'λ')
    .replace(/\\theta\b/gi, 'θ')
    .replace(/\\mu\b/gi, 'μ')
    .replace(/\\pi\b/gi, 'π')
    .replace(/\\alpha\b/gi, 'α')
    .replace(/\\beta\b/gi, 'β')
    .replace(/\\left\b|\\right\b/gi, '')
    .replace(/[\\{}$]/g, '')
    .replace(/\s+/g, '')
    .replace(/[，。；：、,.!?！？;:()（）\[\]【】"'“”]/g, '')
    .toLowerCase()
}

function validateLetters(rawLetters, valid) {
  const compact = String(rawLetters || '').toUpperCase().replace(/[^A-H]/g, '')
  if (!compact || compact.length > 4) return ''
  const letters = [...new Set(compact.split(''))]
  if (!letters.every(k => valid.includes(k))) return ''
  return letters.sort().join('')
}

// Strict parser for a user's selected options / a clean letter-only answer.
// Accepts: "D", "A C", "A、C", "答案：D", "（D）", "故选 D".
export function parseChoiceLetters(options, raw) {
  const valid = optionKeysOf(options)
  if (!valid.length) return ''
  let s = toHalfWidth(raw).trim()
  if (!s) return ''
  s = s.replace(/^[\s*`$]+|[\s*`$]+$/g, '').trim()
  s = s.replace(/^(?:我的答案|我的作答|作答|正确答案|参考答案|答案)\s*[:：]?\s*/i, '').trim()
  s = s.replace(/^(?:故选|应选|选择|选(?!项))\s*[:：]?\s*/i, '').trim()
  s = s.replace(/^[（(【\[]\s*/, '').replace(/\s*[)）】\]]$/, '').trim()
  s = s.replace(/[。.!！]+$/g, '').trim()
  const compact = s.toUpperCase().replace(/[\s,，、;；/|]+/g, '')
  if (!/^[A-H]{1,4}$/.test(compact)) return ''
  return validateLetters(compact, valid)
}

// Tolerant parser for answers produced by AI or manually typed in the editor.
// It accepts letter-only answers, "D. 2λ", "(D) 2λ", exact option text ("2λ"),
// and explicit conclusions inside a derivation ("故选 D", "答案：D").
// Random letters in a long derivation are deliberately NOT matched.
export function parseChoiceAnswerKeys(options, raw) {
  const valid = optionKeysOf(options)
  if (!valid.length) return ''
  const rawStr = String(raw == null ? '' : raw).trim()
  if (!rawStr) return ''

  // 1) Letter-only answer (with common labels / delimiters)
  const pure = parseChoiceLetters(options, rawStr)
  if (pure) return pure

  let s = toHalfWidth(rawStr).replace(/^[\s*`$]+|[\s*`$]+$/g, '').trim()
  s = s.replace(/^(?:参考)?(?:正确)?答案\s*(?:是|为)?\s*[:：]?\s*/i, '').trim()
  s = s.replace(/^(?:故选|应选|选择|选(?!项))\s*[:：]?\s*/i, '').trim()

  // 2) Multi-select prose conclusion: "A、B两项均正确", "A和B都正确", "AB两项均正确", "选项A、B均正确"
  //    必须同时满足「多个合法选项字母」+「明确的均正确/都正确/全选结论」，避免把推导中的字母当答案。
  let multi = /^(?:选项\s*[:：]?\s*)?[（(【\[]?\s*([A-H](?:\s*(?:[、,，;；/]|和|与|及)?\s*[A-H]){1,3})\s*[)）】\]]?\s*(.+)$/.exec(s)
  if (multi) {
    const keys = validateLetters(multi[1], valid)
    const tail = String(multi[2] || '').replace(/[（(【\[]/g, '').replace(/[)）】\]]/g, '').replace(/[。.!！]+$/g, '').trim()
    const conclusion = /^(?:(?:以上|这|此)?(?:[两二三四2-4]|几)?(?:个)?(?:项|选项)?\s*(?:均|都|全)?\s*(?:正确|正确无误|符合题意|当选)|(?:均|都|全)\s*(?:正确|正确无误|符合题意|当选)|全选|多选|不定项(?:选择)?)(?:[，,。.!！；;\s]|$)/
    if (keys.length > 1 && conclusion.test(tail)) return keys
  }

  // 2b) Leading option key followed by punctuation / its own option text:
  //    "D. 2λ", "D、2λ", "(D) 2λ", "D（2λ）"
  //    若开头是 "A、B…" 这类多选项列举，但结论不是明确的“都正确”，不要退化成只取 A。
  const looksMultiHead = /^[（(【\[]?\s*[A-H]\s*(?:[、,，;；/]|和|与|及)\s*[A-H]/.test(s)
  let m = /^[（(【\[]?\s*([A-H])\s*[)）】\]]?\s*(?:[.．、,，:：;；\-—–]\s*)?(.*)$/.exec(s)
  if (m && valid.includes(m[1]) && !looksMultiHead) {
    const hadSep = /^[（(【\[]?\s*[A-H]\s*(?:[)）】\]]|[（(【\[]|[.．、,，:：;；\-—–])/.test(s)
    const rest = (m[2] || '').trim().replace(/^[（(【\[]\s*/, '').replace(/\s*[)）】\]]$/, '').trim()
    const opt = options.find(o => String((o && o.key) || '').toUpperCase() === m[1])
    if (!rest) return m[1]
    if (opt && compactOptionText(opt.text) === compactOptionText(rest)) return m[1]
    if (hadSep && rest.length <= 40 && !/[。；;\n]/.test(rest)) return m[1]
  }

  // 3) Answer is exactly one option's text (with optional $...$ / spaces)
  const compact = compactOptionText(s)
  if (compact) {
    const hits = []
    for (const o of options) {
      const k = String((o && o.key) || '').toUpperCase()
      if (valid.includes(k) && compactOptionText(o.text) === compact) hits.push(k)
    }
    if (hits.length === 1) return hits[0]
  }

  // 4) Explicit conclusion markers inside a longer derivation. Use the LAST
  //    match so earlier mentions of distractor options do not win.
  let last = ''
  const markerRes = [
    /(?:最终|正确)?答案\s*(?:是|为|选|[:：])\s*[（(【\[]?\s*([A-H](?:[\s,，、;；]*[A-H]){0,3})\s*[)）】\]]?/g,
    /(?:故|因此|所以|综上)?\s*(?:应选|故选|选择|选)\s*[（(【\[]?\s*([A-H](?:[\s,，、;；]*[A-H]){0,3})\s*[)）】\]]?/g,
    /(?:正确选项|答案选项|应选选项)\s*(?:是|为|[:：])?\s*[（(【\[]?\s*([A-H](?:[\s,，、;；]*[A-H]){0,3})\s*[)）】\]]?/g
  ]
  for (const re of markerRes) {
    let mm
    while ((mm = re.exec(s))) {
      const keys = validateLetters(mm[1], valid)
      if (keys) last = keys
    }
  }
  if (last) return last

  // 5) A standalone option in parentheses at the very end: "……（D）。"
  m = /[（(]\s*([A-H])\s*[)）]\s*[。.!！]?$/.exec(s)
  if (m && valid.includes(m[1])) return m[1]

  return ''
}

export function choiceKeysFor(block) {
  if (!block) return ''
  return parseChoiceAnswerKeys(block.options, block.answer)
}

export function normalizeChoiceAnswerValue(block, raw) {
  const isChoice = isChoiceBlock(block)
  const keys = isChoice ? parseChoiceAnswerKeys(block.options, raw) : ''
  return keys || String(raw == null ? '' : raw).trim()
}

// True when raw looks like a long derivation / prose rather than an option key.
export function looksLikeLongAnswer(raw) {
  const s = String(raw == null ? '' : raw).trim()
  return s.length > 8 && !/^[A-Ha-h\s,，、;；()（）]{1,4}$/.test(s)
}