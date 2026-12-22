// V10.9-M：本地离线整理加强 —— 12 学科化结构、错题追问脚手架与分层解析，不依赖任何外部模型。
import { localStructure, plainFromDoc, guessSubject, guessChapter, sanitizePromptText } from './doc.js'
import { getSubjectProfile, subjectAudit } from './subjects.js'

function sentencesOf(text) {
  return String(text || '').replace(/\r\n/g, '\n').split(/\n|[。；;]\s*/).map(s => s.trim()).filter(s => s.length >= 6)
}

function fieldOf(text, label) {
  const m = String(text || '').match(new RegExp(label + '：([^\\n]+)'))
  return m ? m[1].trim() : ''
}

function localMistakeTutor(question, fallbackInfo) {
  const subject = (question.match(/【错题追问｜([^】·]+)/) || [])[1]?.trim() || fallbackInfo.subject || '其他'
  const chMatch = question.match(/【错题追问｜[^】·]+·\s*([^】]+)】/)
  const chapter = (chMatch && chMatch[1].trim()) || guessChapter(question, subject)
  const prof = getSubjectProfile(subject)
  const qText = fieldOf(question, '题目') || '（题目未填写）'
  const correct = fieldOf(question, '参考答案') || '（未填写）'
  const mine = fieldOf(question, '我的答案') || '（未填写）'
  const reason = fieldOf(question, '我的错因') || '（未填写）'
  const isVariation = /变式题/.test(question)
  const isWhy = /反复做错|错因链/.test(question)
  const chapterRule = (prof.chapters || []).find(c => c.chapter === chapter)
  const focusPoints = chapterRule && chapterRule.points.length ? chapterRule.points : [chapter || subject]
  const lines = []
  if (isVariation) {
    lines.push(`### 本地变式题脚手架 · ${subject}${chapter && chapter !== '未分类' ? ' · ' + chapter : ''}`)
    lines.push('当前为离线本地模式，无法凭空生成可靠的新题，但可以按下面的模板快速自拟一道同型变式并自测：')
    lines.push('')
    lines.push(`**原题聚焦**：${focusPoints[0]}`)
    lines.push('**变式 1（换条件）**：保留题干的知识背景，把关键数值、物质、时间或条件替换为相近对象，重新判断结论是否仍成立。')
    lines.push('**变式 2（换设问）**：把“正确的是/错误的是”改为“说明理由”，或把选择题改写成两步计算/简答题。')
    lines.push('**变式 3（找反例）**：刻意构造一个不满足条件的反例，说明原结论为什么失效。')
    lines.push('')
    lines.push('**自测核对清单**：')
    lines.push('1. 变式题是否仍对应同一知识点：' + focusPoints.join('、'))
    lines.push('2. 条件改变后，哪些结论必须跟着改变？')
    lines.push('3. 用下面的学科检查表核对答案：' + prof.tips.review)
    return lines.join('\n')
  }
  lines.push(`### 错题解析脚手架 · ${subject}${chapter && chapter !== '未分类' ? ' · ' + chapter : ''}`)
  lines.push('> 当前为离线本地模式：以下是基于题目、答案与学科规则生成的解题框架，不是完整标准答案；配置 AI 后可获得逐题推导。')
  lines.push('')
  lines.push('**1. 题目在考什么**')
  lines.push(`- 学科：${subject}；章节/知识点：${chapter || '未分类'}；核心考点：${focusPoints.join('、')}。`)
  lines.push(`- 题干提取：${qText.slice(0, 180)}`)
  lines.push('')
  lines.push('**2. 正确思路（按学科检查表）**')
  lines.push(`- ${prof.tips.review}`)
  lines.push(`- 先写出题目给出的条件与所求，再回到「${focusPoints[0]}」的定义、公式或判定规则，不要凭印象直接选。`)
  lines.push(`- 参考答案对照：${correct}`)
  if (isWhy || (reason && reason !== '（未填写）')) {
    lines.push('')
    lines.push('**3. 错因链复盘**')
    lines.push(`- 我的答案：${mine}`)
    lines.push(`- 我记录的错因：${reason}`)
    lines.push(`- 可能断点：条件识别不全 → 套用 ${focusPoints[0]} 时忽略限制 → 没有回头检验 ${correct} 是否满足全部条件。`)
    lines.push('- 下次遇到同类题，先停 3 秒写下“题目限制词 + 要用的规则”，再动笔计算或选择。')
  }
  lines.push('')
  lines.push('**4. 防错提醒**')
  lines.push(`- ${prof.tips.review}`)
  lines.push(`- 把本题和「${chapter || subject}」中相近概念并排比较，各写一个适用条件和一个反例。`)
  lines.push('')
  lines.push('**5. 下一步**')
  lines.push('- 回到关联笔记补全该知识点，再合上答案独立重做本题一次；答对后到复习卡片选择“已经掌握”。')
  return lines.join('\n')
}

function subjectSimilar(subj, info) {
  if (subj === '化学' && /配合物|配体|杂化|晶体场/.test(info.raw)) {
    return [
      '### 同类题 · 配合物结构与磁性',
      '关于 $\\ce{[Co(NH3)6]^{3+}}$ 的说法中，正确的是（　）',
      'A．中心离子采取 $sp^3d^2$ 杂化，为外轨型配合物',
      'B．中心离子有 4 个未成对电子，表现为顺磁性',
      'C．$\\ce{NH3}$ 为强场配体，中心离子采取 $d^2sp^3$ 杂化',
      'D．中心离子与配体之间的作用为共价键',
      '', '**答案**：C', '**解析**：$\\ce{Co^{3+}}$ 为 $3d^6$，$\\ce{NH3}$ 使 d 电子重排，形成低自旋内轨型配合物，采用 $d^2sp^3$ 杂化，0 个未成对电子，表现为抗磁性。'
    ].join('\n')
  }
  const prof = getSubjectProfile(subj)
  const point = (info.points && info.points[0]) || prof.chapters.find(c => c.chapter === info.chapter)?.points?.[0] || info.chapter || prof.name
  const prompts = {
    '数学': ['写出原题用到的核心公式/定理，并标明每个符号与适用条件。', '替换一个参数或函数形式，重新求极限/导数/概率，并检验定义域或边界。', '对照原题，指出哪一步最容易因条件变化而失效。'],
    '物理': ['先画受力/电路/过程示意图，标出已知量与正方向。', '保持模型不变，改变质量、电阻或初始条件中的一个量，重新列方程求解。', '检查单位、矢量方向与边界条件是否自洽。'],
    '生物': ['用“结构—功能”或“刺激—调节—效应”因果链复述原题结论。', '把条件中的环境因素或基因型改变，推断调节/遗传结果如何变化。', '写出教材规范术语，避免口语化表达。'],
    '英语': ['圈出原句的主谓宾和连接词，判断时态/语态/非谓语。', '保持句意不变，改写为不同句型（从句↔非谓语、主动↔被动）。', '检查主谓一致、时态呼应和固定搭配。'],
    '语文': ['回到原文定位关键句，按“手法—内容—效果—情感/主旨”列要点。', '换一则材料或诗歌，用同一套答题术语完成赏析。', '检查是否脱离文本空套术语。'],
    '政治': ['判断设问主体与知识模块（经济/政治/文化/哲学/法律）。', '用“原理表述＋材料分析”写成两条要点，再换一则材料迁移。', '核对学科术语是否规范、是否有多点重复。'],
    '历史': ['用“时间—背景—事件—影响—评价”列出原题结构。', '补充一则不同立场的史料，说明它如何支持或削弱原结论。', '区分根本原因/直接原因与积极/消极影响。'],
    '地理': ['先定位区域与尺度，再按“自然+人文+可持续”建立因果链。', '改变一个自然或人文条件，推断对区域发展的影响。', '检查方向、等值线与地理术语是否准确。'],
    '计算机': ['写出算法的核心不变量、边界条件与时间/空间复杂度。', '改变数据规模或输入形态（有序/逆序/重复），重新分析复杂度。', '检查空输入、单元素、越界与终止条件。'],
    '专业课': ['画出结构/电路/流程框图，列出已知量、假设与单位制。', '改变一个设计参数，重新代入专业公式并检查工程合理性。', '核对符号、单位、边界条件与近似假设。']
  }
  const list = prompts[subj] || ['用自己的话复述核心结论与成立条件。', '构造一个满足条件的正例和一个不满足条件的反例。', '改变一个关键条件，说明结论如何变化。']
  return [
    `### 同类题 · ${subj}${info.chapter && info.chapter !== '未分类' ? ' · ' + info.chapter : ''}`,
    `围绕「${point}」完成下面的变式任务：`,
    ...list.map((x, i) => `${i + 1}. ${x}`),
    '', `**参考要点**：${info.points[0] || prof.tips.review}`
  ].join('\n')
}

export function localAiText(task, note, selection = '', question = '') {
  const plain = sanitizePromptText((note && (note.plain || plainFromDoc(note.doc))) || '')
  const focus = (selection || '').trim() || plain
  const info = localStructure(focus)
  const title = (note && note.title) || info.title || '当前笔记'
  const audit = subjectAudit(focus)
  const subject = info.subject || audit.subject || '其他'
  const prof = getSubjectProfile(subject)
  const chapter = info.chapter || audit.chapter || guessChapter(focus, subject)

  if (task === 'summarize') {
    const ss = sentencesOf(plain)
    const lead = ss.slice(0, 2).join('。') || '这篇笔记还没有足够的正文，先补充题目或知识点。'
    const points = ss.slice(2, 6)
    return [
      '### 一句话总结', lead + (lead.endsWith('。') ? '' : '。'), '',
      `### 学科定位：${subject}${chapter && chapter !== '未分类' ? ' · ' + chapter : ''}`,
      `- 识别置信度：${Math.round((info.subjectConfidence || audit.confidence || 0.5) * 100)}%；关键词：${(info.tags || []).join('、')}`,
      `- 学科复习建议：${prof.tips.review}`, '',
      '### 关键要点',
      ...(points.length ? points.map(s => '- ' + s) : ['- 尝试合上笔记，用自己的话复述核心概念。']),
      '', '### 易错提醒', ...(info.pitfalls.length ? info.pitfalls.slice(0, 3).map(s => '- ' + s) : ['- 注意区分相近概念的定义条件与适用对象。']),
      '', '> 离线本地整理 · 由「' + title + '」生成'
    ].join('\n')
  }
  if (task === 'extract') {
    const chapterRule = prof.chapters.find(c => c.chapter === chapter)
    return [
      '### 知识点提取',
      ...(info.points.length ? info.points.slice(0, 5).map(s => '- ' + s) : ['- ' + (plain.slice(0, 80) || '暂无内容')]),
      '', `### 学科与章节（${subject}）`,
      `- 建议章节：${chapter && chapter !== '未分类' ? chapter : (chapterRule ? chapterRule.chapter : prof.chapters[0].chapter)}`,
      ...(chapterRule ? chapterRule.points.map(p => '- 核心考点：' + p) : []),
      '', '### 易错点', ...(info.pitfalls.length ? info.pitfalls.slice(0, 3).map(s => '- ' + s) : ['- 暂无明确易错表述，可结合课堂强调补充：' + prof.tips.review]),
      '', '### 关联标签', info.tags.map(t => '#' + t).join('　')
    ].join('\n')
  }
  if (task === 'explain') {
    const s = selection.trim() || plain.slice(0, 160) || '当前内容'
    const subj = subjectAudit(s).subject
    const sp = getSubjectProfile(subj)
    return [
      '### 解释选中内容', '> ' + s.replace(/\n/g, ' '), '',
      `**学科判断**：${subj}（${sp.chapters.map(c => c.chapter).join(' / ')}）`,
      '可以按三层来理解：',
      '1. **它在说什么**：先用自己的话复述对象、条件和结论，圈出关键词与限制条件。',
      '2. **为什么成立**：回到定义或基本规律，检查是否用到了隐含条件。' + sp.tips.review,
      '3. **怎么考**：把容易混淆的概念并排写出来，对比适用范围与典型反例。',
      '', '如果要把这段解释写进笔记，点击下方「插入笔记」即可生成一张知识卡片。'
    ].join('\n')
  }
  if (task === 'analyze') {
    const ss = sentencesOf(plain)
    const q = ss[0] || title
    return [
      '### 原题解析', `**学科定位**：${subject} · ${chapter}`, '**题目核心**：' + q, '',
      '**解题步骤**',
      '1. 先圈出题干中的限定词：物质、条件、数量或“错误/正确”的要求。',
      `2. 回到「${chapter && chapter !== '未分类' ? chapter : subject}」对应的定义或公式，把每个选项逐一改写成判断句。`,
      '3. 对拿不准的选项，用反例或边界条件验证。',
      '', '**本题关键**：' + (info.points[0] || prof.tips.review),
      ...(info.pitfalls.length ? ['', '**易错点**：' + info.pitfalls[0]] : []),
      '', '> 离线规则解析；配置 AI 后可获得更完整的逐项推导。'
    ].join('\n')
  }
  if (task === 'similar') return subjectSimilar(subject, info)

  // followup / default
  const q = String(question || '').trim()
  if (/错题追问/.test(q)) return localMistakeTutor(q, info)
  const rawQ = q || '请帮我梳理这道题的思路'
  return [
    '### 关于「' + rawQ.slice(0, 24) + '」',
    `结合当前笔记（${subject}${chapter && chapter !== '未分类' ? ' · ' + chapter : ''}），可以这样拆解：`,
    '1. 先定位题目考查的核心概念：' + (info.tags[0] || subject || '核心概念') + '。',
    '2. 写出判断依据：' + (info.points[0] || prof.tips.review),
    '3. ' + (info.pitfalls.length ? '特别留意：' + info.pitfalls[0] : '用一道变式题检验自己是否真正理解。'),
    '', '**学科检查表**：' + prof.tips.review,
    '', '> 当前为离线本地模式。配置模型后，可在右侧直接进行多轮追问；本地结果基于学科规则与笔记原文生成。'
  ].join('\n')
}
