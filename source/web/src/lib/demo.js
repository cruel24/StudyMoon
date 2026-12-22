import {
  P, T, H, UL, OL, Quote, inlineMath, blockMath, orbital, answerBlock, card, handwriting, table,
  plainFromDoc, countChars, previewOf, uid, normalizeDoc
} from './doc.js'
import { localStamp } from './time.js'

const now = Date.now()
const iso = (ms) => localStamp(ms)
const DAY = 86400000

function finish(note) {
  normalizeDoc(note.doc)
  note.plain = plainFromDoc(note.doc)
  note.wordCount = countChars(note.plain)
  note.preview = previewOf(note.plain, 78)
  return note
}


function createDemoStudy(baseNow) {
  const ymdLocal = (d) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
  const patterns = [
    [7200, 560, 820, 600, 420, 120], [6800, 380, 1100, 900, 300, 80], [8100, 620, 500, 700, 680, 160],
    [5400, 440, 960, 1100, 510, 60], [8900, 720, 300, 480, 260, 200], [7600, 500, 1250, 860, 740, 100],
    [6100, 360, 680, 520, 380, 90], [9300, 840, 720, 760, 620, 240], [7000, 460, 420, 620, 350, 70],
    [8400, 680, 980, 700, 560, 150], [6500, 420, 1450, 880, 490, 110], [7800, 590, 640, 640, 410, 180],
    [9000, 760, 860, 520, 680, 230], [8370, 620, 640, 740, 470, 180]
  ]
  const days = []
  for (let i = 13; i >= 0; i--) {
    const dt = addDaysLocal(baseNow, -i)
    const p = patterns[13 - i]
    const groups = { study: p[0], chat: p[1], entertainment: p[2], work: p[3], browse: p[4], other: p[5] }
    const study = groups.study
    const detail = { document: Math.round(study * .46), ai: Math.round(study * .2), pdf: Math.round(study * .17), studymoon: 0, study_other: 0 }
    detail.studymoon = Math.round(study * .12)
    detail.study_other = Math.max(0, study - detail.document - detail.ai - detail.pdf - detail.studymoon)
    const hourly = new Array(24).fill(0)
    if (i === 0) {
      const active = [8, 9, 10, 11, 14, 15, 16, 17, 19, 20, 21]
      active.forEach((h, idx) => { hourly[h] = [420, 880, 760, 540, 690, 920, 810, 430, 760, 980, 620][idx] })
    } else {
      const active = [8, 9, 10, 14, 15, 16, 19, 20, 21]
      active.forEach((h, idx) => { hourly[h] = Math.round(study * [.09, .13, .1, .12, .16, .12, .08, .12, .08][idx]) })
    }
    days.push({
      date: ymdLocal(dt), total: p[0] + p[1] + p[2] + p[3] + p[4] + p[5],
      groups, detail, hourly
    })
  }
  const today = days[days.length - 1]
  const totalSeconds = days.reduce((sum, d) => sum + d.groups.study, 0)
  return {
    todaySeconds: today.groups.study, todayMinutes: Math.floor(today.groups.study / 60), totalSeconds,
    v8TodaySeconds: 0, v9TodaySeconds: today.groups.study, topCategory: 'WPS 文档做题', date: today.date,
    source: 'V8 学习计时 + V9 前台/学习检测计时',
    v9CategorySeconds: { studymoon: today.detail.studymoon, wps: today.detail.document, pdf: today.detail.pdf, chatgpt: today.detail.ai, web_study: today.detail.web || 0, other: today.detail.study_other },
    todayGroups: today.groups, todayDetail: today.detail, hourly: today.hourly, days,
    detectState: 'active', currentCategory: 'wps', currentAppLabel: 'WPS 文档做题', currentApp: 'wps.exe', idleSeconds: 4
  }
}
function addDaysLocal(d, n) { const x = new Date(d.getFullYear(), d.getMonth(), d.getDate()); x.setDate(x.getDate() + n); return x }

export function createDemoState() {
  const folders = [
    { id: 'f-chem', name: '化学', parentId: null, color: '#74e6cb', sort: 0 },
    { id: 'f-coord', name: '配位化学', parentId: 'f-chem', color: '#c5b4ff', sort: 1 },
    { id: 'f-redox', name: '氧化还原', parentId: 'f-chem', color: '#ffd18b', sort: 2 },
    { id: 'f-struct', name: '物质结构', parentId: 'f-chem', color: '#8fcaff', sort: 3 },
    { id: 'f-math', name: '数学', parentId: null, color: '#8fcaff', sort: 4 },
    { id: 'f-phys', name: '物理', parentId: null, color: '#c5b4ff', sort: 5 },
    { id: 'f-eng', name: '英语', parentId: null, color: '#ffadbb', sort: 6 }
  ]

  const demoPage = {
    id: 'hw-demo-1', w: 1200, h: 300, bg: null, bgType: 'dots', items: [
      { id: 'st1', type: 'stroke', tool: 'pen', color: '#c5b4ff', width: 4, opacity: 1, points: [[70, 152], [130, 148], [200, 150], [280, 147], [340, 150]] },
      { id: 'st2', type: 'stroke', tool: 'highlighter', color: '#ffd18b', width: 26, opacity: 0.25, points: [[664, 214], [770, 211], [860, 213], [962, 210]] },
      { id: 'st3', type: 'line', arrow: true, color: '#74e6cb', width: 5, x1: 470, y1: 122, x2: 640, y2: 122 },
      { id: 'tx1', type: 'text', x: 70, y: 128, text: 'Ni²⁺  3d⁸', color: '#f1f2f8', size: 48 },
      { id: 'tx2', type: 'text', x: 468, y: 112, text: '强场 CN⁻', color: '#74e6cb', size: 30 },
      { id: 'tx3', type: 'text', x: 664, y: 128, text: 'dsp²', color: '#c5b4ff', size: 52 },
      { id: 'tx4', type: 'text', x: 800, y: 128, text: '→ 平面正方形', color: '#f1f2f8', size: 40 },
      { id: 'tx5', type: 'text', x: 660, y: 228, text: '0 个未成对电子 · 抗磁性', color: '#ffd18b', size: 34 }
    ]
  }

  const n1 = finish({
    id: 'note-coord-hybrid', title: '配合物的杂化方式判断', subject: '化学', folderId: 'f-coord',
    tags: ['配位化学', '杂化方式', '重点', '待复习'], favorite: true,
    createdAt: iso(now - 2 * DAY), updatedAt: iso(now - 1000 * 60 * 4), deletedAt: null, source: 'WPS 截图 · OCR 校对',
    doc: {
      type: 'doc', content: [
        card('question', '原始题目', [
          P(...['关于 ', inlineMath('\\ce{[Ni(CN)4]^{2-}}'), ' 的描述中，错误的是（　　）']),
          P(...['A．中心离子为 ', inlineMath('\\ce{Ni^{2+}}'), '，电子构型为 ', inlineMath('3d^8')]),
          P(...['B．', inlineMath('\\ce{CN^-}'), ' 为强场配体，可使 3d 电子发生重排']),
          P(...['C．中心离子采用 ', inlineMath('dsp^2'), ' 杂化，空间构型为平面正方形']),
          P(...['D．该配离子中含有未成对电子，表现为顺磁性'])
        ], {
          images: [{ rel: 'assets/demo-question.png', caption: 'WPS 原题截图 · 自动作为批注底图' }],
          source: 'WPS 截图 · OCR 校对'
        }),
        card('core', '核心知识点', [
          P(...['配位数为 4 的配合物，需要结合中心离子的 d 电子数与配体场强判断杂化方式和空间构型。']),
          table([
            ['属性', '判断结果'],
            ['中心离子', '$\\ce{Ni^{2+}}$'],
            ['电子构型', '$3d^8$'],
            ['配体场强', '强场（$\\ce{CN^-}$）'],
            ['杂化方式', '$dsp^2$'],
            ['空间构型', '平面正方形'],
            ['磁性', '抗磁性（0 个未成对电子）']
          ]),
          orbital('3d', 8),
          P(...['中心离子 ', inlineMath('\\ce{Ni^{2+}}'), ' 的 8 个 d 电子在强场配体作用下两两配对，空出一个 3d 轨道参与杂化，形成 4 个等同的 ', inlineMath('dsp^2'), ' 杂化轨道。'])
        ], { icon: 'sparkles', badge: '重点' }),
        card('pitfall', '易错提醒', [
          P(...['配位数为 4 的配合物既可能采用 ', inlineMath('sp^3'), ' 杂化，也可能采用 ', inlineMath('dsp^2'), ' 杂化。关键看中心离子是否有空的内层 d 轨道，以及配体是强场还是弱场。']),
          UL([
            [P(...['强场配体（', inlineMath('\\ce{CN^-}'), '、', inlineMath('\\ce{NO2^-}'), '、', inlineMath('\\ce{CO}'), '）→ 电子重排 → 内轨型，多为低自旋'] )],
            [P(...['弱场配体（', inlineMath('\\ce{Cl^-}'), '、', inlineMath('\\ce{Br^-}'), '、', inlineMath('\\ce{I^-}'), '、', inlineMath('\\ce{H2O}'), '）→ 电子不重排 → 外轨型，多为高自旋'] )]
          ])
        ], { icon: 'alert-triangle', badge: '高频易错' }),
        card('related', '关联知识', [
          P(...['围绕“d 电子怎么排、轨道怎么杂化、磁性怎么判断”三条线建立联系：']),
          UL([
            [P(...['**晶体场理论**：强场使 d 轨道分裂能 Δ 增大，d 电子优先配对。'])],
            [P(...['**内外轨配合物**：内轨型使用 ', inlineMath('(n-1)d'), ' 轨道，外轨型使用 ', inlineMath('nd'), ' 轨道。'])],
            [P(...['**未成对电子数与磁性**：有未成对电子为顺磁性，全部配对为抗磁性。'])]
          ])
        ], { icon: 'link-2' }),
        card('quiz', '自测', [
          P(...['如果将 ', inlineMath('\\ce{CN^-}'), ' 替换为 ', inlineMath('\\ce{Cl^-}'), '，空间构型和磁性会如何变化？请先写出中心离子的 d 电子排布，再作判断。']),
          answerBlock(
            P(...['', inlineMath('\\ce{Cl^-}'), ' 是弱场配体，不能使 3d 电子重排。']),
            P(...['中心离子保持 ', inlineMath('3d^8'), ' 排布，有 2 个未成对电子，采用 ', inlineMath('sp^3'), ' 杂化。']),
            UL([
              [P('空间构型：平面正方形 → 正四面体')],
              [P('磁性：抗磁性 → 顺磁性')]
            ])
          )
        ], { icon: 'circle-help', badge: '主动回忆' }),
        handwriting([demoPage], { title: '手写推导' })
      ]
    }
  })

  const n2 = finish({
    id: 'note-redox', title: '氧化还原反应配平：电子守恒', subject: '化学', folderId: 'f-redox',
    tags: ['氧化还原', '电子守恒', '配平'], favorite: false,
    createdAt: iso(now - 5 * DAY), updatedAt: iso(now - DAY), deletedAt: null, source: '课堂笔记',
    doc: {
      type: 'doc', content: [
        card('question', '原始题目', [
          P('用化合价升降法配平下列反应，并标出氧化剂与还原剂：'),
          blockMath('\\ce{KMnO4 + HCl -> KCl + MnCl2 + Cl2 ^ + H2O}')
        ], { source: '课堂例题' }),
        card('core', '核心知识点', [
          P('配平氧化还原反应的核心是：氧化剂得电子总数 = 还原剂失电子总数，同时满足原子守恒与电荷守恒。'),
          OL([
            [P('标变价：找出化合价升高的元素和降低的元素。')],
            [P('列升降：计算每种元素单个原子得失电子数。')],
            [P('求公倍数：使升降总数相等，确定氧化剂与还原剂的系数。')],
            [P('平其余：用观察法配平其他原子，最后检查氧原子与电荷。')]
          ]),
          P(...['本题中 ', inlineMath('\\ce{Mn}'), ' 由 +7 降到 +2（得 5e⁻），', inlineMath('\\ce{Cl}'), ' 由 −1 升到 0（失 1e⁻），最小公倍数为 5。'])
        ], { badge: '方法' }),
        card('pitfall', '易错提醒', [
          P('氧化剂本身被还原，还原剂本身被氧化，不要混淆“剂”与“产物”。'),
          P('配平后一定要检查电荷守恒；若是离子方程式，还要检查两边电荷总数是否相等。')
        ]),
        card('quiz', '自测', [
          P('配平后的 MnCl₂ 与 Cl₂ 的系数分别是多少？'),
          answerBlock(P('MnCl₂ 的系数为 2，Cl₂ 的系数为 5；配平结果：2KMnO₄ + 16HCl → 2KCl + 2MnCl₂ + 5Cl₂↑ + 8H₂O。'))
        ])
      ]
    }
  })

  const n3 = finish({
    id: 'note-cft', title: '晶体场理论：分裂能与光谱化学序列', subject: '化学', folderId: 'f-coord',
    tags: ['配位化学', '晶体场理论', '分裂能'], favorite: true,
    createdAt: iso(now - 4 * DAY), updatedAt: iso(now - 2 * DAY), deletedAt: null, source: '资料整理',
    doc: {
      type: 'doc', content: [
        card('core', '核心知识点', [
          P('配体接近中心离子时，d 轨道受到不同方向的排斥，简并解除并分裂为不同能级的轨道组。'),
          blockMath('\\ce{[Fe(CN)6]^{3-}} \\quad \\Delta_o > P \\Rightarrow t_{2g}^5 e_g^0 \\Rightarrow \\text{低自旋，1 个未成对电子}'),
          table([
            ['配体', '场强', '与中心离子作用'],
            ['$\\ce{CN^-}$、$\\ce{CO}$', '强场', '分裂能大，易形成低自旋'],
            ['$\\ce{H2O}$', '中等', '八面体配合物常见配体'],
            ['$\\ce{Cl^-}$、$\\ce{Br^-}$、$\\ce{I^-}$', '弱场', '分裂能小，易形成高自旋']
          ])
        ], { badge: '重点' }),
        card('pitfall', '易错提醒', [
          P('光谱化学序列是经验顺序：I⁻ < Br⁻ < Cl⁻ < F⁻ < OH⁻ < H₂O < NH₃ < en < NO₂⁻ < CN⁻ ≈ CO。做题时不要把场强顺序与还原性顺序混为一谈。')
        ]),
        card('quiz', '自测', [
          P(...['比较 ', inlineMath('\\ce{[Fe(CN)6]^{3-}}'), ' 和 ', inlineMath('\\ce{[Fe(H2O)6]^{3+}}'), ' 的未成对电子数。']),
          answerBlock(P('CN⁻ 为强场配体，Fe³⁺（3d⁵）形成低自旋 t₂g⁵eg⁰，有 1 个未成对电子；H₂O 为中等场配体，通常形成高自旋 t₂g³eg²，有 5 个未成对电子。'))
        ])
      ]
    }
  })

  const n4 = finish({
    id: 'note-quantum', title: '四个量子数：电子的“住址”', subject: '化学', folderId: 'f-struct',
    tags: ['物质结构', '量子数', '电子排布'], favorite: false,
    createdAt: iso(now - 7 * DAY), updatedAt: iso(now - 3 * DAY), deletedAt: null, source: '课本整理',
    doc: {
      type: 'doc', content: [
        card('core', '核心知识点', [
          table([
            ['量子数', '符号', '取值', '物理意义'],
            ['主量子数', '$n$', '$1,2,3\\dots$', '电子层 / 主要决定能量'],
            ['角量子数', '$l$', '$0,1,\\dots,n-1$', '亚层形状（s p d f）'],
            ['磁量子数', '$m$', '$-l,\\dots,0,\\dots,+l$', '轨道空间取向'],
            ['自旋磁量子数', '$m_s$', '$+\\frac{1}{2},-\\frac{1}{2}$', '电子自旋方向']
          ]),
          P(...['同一原子中，四个量子数 ', inlineMath('(n,l,m,m_s)'), ' 才能完全确定一个电子的运动状态。'])
        ], { badge: '基础' }),
        card('pitfall', '易错提醒', [
          P('判断量子数组合是否合理时，先看 l 是否小于 n，再看 |m| 是否不超过 l，最后看 m_s 是否只取 ±1/2。')
        ]),
        card('quiz', '自测', [
          P('下列哪组量子数是不合理的？ A. (2,1,0,+1/2)　B. (3,2,-2,-1/2)　C. (4,0,0,+1/2)　D. (3,3,1,+1/2)'),
          answerBlock(P('D 不合理。n = 3 时 l 只能取 0、1、2，不能取 3。'))
        ])
      ]
    }
  })

  const n5 = finish({
    id: 'note-taylor', title: '泰勒展开与常见麦克劳林级数', subject: '数学', folderId: 'f-math',
    tags: ['高等数学', '泰勒展开', '级数'], favorite: false,
    createdAt: iso(now - 9 * DAY), updatedAt: iso(now - 4 * DAY), deletedAt: null, source: '复习整理',
    doc: {
      type: 'doc', content: [
        card('core', '核心知识点', [
          P('把复杂函数在一点附近用多项式逼近，是极限、误差估计和近似计算中的常用工具。'),
          blockMath('f(x)=\\sum_{n=0}^{\\infty}\\frac{f^{(n)}(x_0)}{n!}(x-x_0)^n'),
          table([
            ['函数', '麦克劳林展开（前几项）'],
            ['$e^x$', '$1+x+\\frac{x^2}{2!}+\\frac{x^3}{3!}+\\cdots$'],
            ['$\\sin x$', '$x-\\frac{x^3}{3!}+\\frac{x^5}{5!}-\\cdots$'],
            ['$\\ln(1+x)$', '$x-\\frac{x^2}{2}+\\frac{x^3}{3}-\\cdots,\\;|x|<1$']
          ])
        ], { badge: '公式' }),
        card('fold', '展开到第几阶？', [
          P('分子分母同阶时，通常展开到第一个未被抵消的非零项；加减法中要防止“主项相消”，乘除法中按最低阶保留。')
        ])
      ]
    }
  })

  const n6 = finish({
    id: 'note-rotation', title: '刚体定轴转动：转动惯量与角动量', subject: '物理', folderId: 'f-phys',
    tags: ['力学', '刚体', '角动量'], favorite: false,
    createdAt: iso(now - 8 * DAY), updatedAt: iso(now - 5 * DAY), deletedAt: null, source: '课堂笔记',
    doc: {
      type: 'doc', content: [
        card('core', '核心知识点', [
          P('定轴转动的动力学方程与牛顿第二定律形式对应：'),
          blockMath('M = J\\alpha,\\qquad L = J\\omega,\\qquad E_k = \\frac{1}{2}J\\omega^2'),
          UL([
            [P('转动惯量 $J$ 取决于质量分布与转轴位置，平行轴定理：$J = J_C + md^2$。')],
            [P('角动量守恒条件：合外力矩为零。')]
          ])
        ], { badge: '公式' })
      ]
    }
  })

  const n7 = finish({
    id: 'note-clause', title: '长难句拆解：非限制性定语从句', subject: '英语', folderId: 'f-eng',
    tags: ['语法', '定语从句', '长难句'], favorite: false,
    createdAt: iso(now - 6 * DAY), updatedAt: iso(now - 6 * DAY), deletedAt: null, source: '阅读整理',
    doc: {
      type: 'doc', content: [
        card('question', '原句', [
          P('The lecture, which was given by a visiting professor, offered a new perspective on coordination chemistry.'),
          P('参考译文：这场由访问教授主讲的讲座，为配位化学提供了一个新的视角。')
        ]),
        card('core', '核心知识点', [
          UL([
            [P('先行词是物，关系代词用 which，不能用 that。')],
            [P('非限制性定语从句用逗号隔开，删除后主句仍然完整。')],
            [P('拆句顺序：先找主谓宾，再把两个逗号之间的插入部分拿掉。')]
          ])
        ], { badge: '语法' })
      ]
    }
  })

  n6.doc.content.push(card('pitfall', '易错提醒', [P('使用角动量守恒前，先确认所选参考点或转轴上的合外力矩是否真的为零。')]))
  finish(n6); finish(n7)

  const mistakes = [
    {
      id: 'm-coord-1', noteId: n1.id, subject: '化学', chapter: '配位化学', title: '配合物的杂化方式判断',
      question: '关于 [Ni(CN)₄]²⁻ 的描述中，错误的是（　）A．中心离子为 Ni²⁺，电子构型为 3d⁸　B．CN⁻ 为强场配体　C．中心离子采用 dsp² 杂化　D．该配离子含有未成对电子，表现为顺磁性',
      myAnswer: 'C', correctAnswer: 'D', reason: '混淆杂化方式与磁性判断：看到配位数 4 就直接套用 sp³，忽略了 CN⁻ 是强场配体。',
      masteryStars: 2, errorCount: 3, consecutiveWrong: 2, stability: 0.82, difficulty: 6.8, reps: 3, lapses: 2, lastRating: 1,
      lastReviewAt: now - 2 * DAY, dueAt: now - 3600 * 1000, intervalDays: 0, createdAt: iso(now - 9 * DAY), updatedAt: iso(now - 2 * DAY),
      history: [{ at: now - 5 * DAY, rating: 1, stability: 0.4, difficulty: 6.2, dueAt: now - 4 * DAY, intervalDays: 0 }]
    },
    {
      id: 'm-coord-2', noteId: n3.id, subject: '化学', chapter: '配位化学', title: '[Fe(CN)₆]³⁻ 的未成对电子数',
      question: '[Fe(CN)₆]³⁻ 中中心离子的未成对电子数为（　）A．0　B．3　C．1　D．5',
      myAnswer: 'B', correctAnswer: 'C', reason: '把 Fe³⁺ 的 3d⁵ 直接按高自旋处理，忘记 CN⁻ 是强场配体，d 电子会重排。',
      masteryStars: 2, errorCount: 3, consecutiveWrong: 2, stability: 1.5, difficulty: 6.1, reps: 2, lapses: 1, lastRating: 2,
      lastReviewAt: now - 1 * DAY, dueAt: now - 1800 * 1000, intervalDays: 1, createdAt: iso(now - 7 * DAY), updatedAt: iso(now - 1 * DAY),
      history: []
    },
    {
      id: 'm-coord-3', noteId: n1.id, subject: '化学', chapter: '配位化学', title: '四氨合铜(II)的空间构型',
      question: '[Cu(NH₃)₄]²⁺ 的空间构型是（　）A．正四面体　B．平面正方形　C．三角双锥　D．八面体',
      myAnswer: 'A', correctAnswer: 'B', reason: 'Cu²⁺ 为 3d⁹，Jahn–Teller 效应使四配位结构趋于平面正方形，不能只背“配位数 4 → 四面体”。',
      masteryStars: 3, errorCount: 2, consecutiveWrong: 0, stability: 3.8, difficulty: 5.2, reps: 2, lapses: 1, lastRating: 4,
      lastReviewAt: now - 2 * DAY, dueAt: now - 7200 * 1000, intervalDays: 3, createdAt: iso(now - 6 * DAY), updatedAt: iso(now - 2 * DAY),
      history: []
    },
    {
      id: 'm-redox-1', noteId: n2.id, subject: '化学', chapter: '氧化还原', title: 'KMnO₄ 与浓盐酸反应配平',
      question: '配平离子方程式并判断氧化剂与还原剂的物质的量之比：__MnO₄⁻ + __Cl⁻ + __H⁺ → __Mn²⁺ + __Cl₂↑ + __H₂O',
      myAnswer: '1 : 5', correctAnswer: '2 : 10（即 1 : 5）', reason: '把 Mn 的化合价变化算成了 +7 → +4，实际在酸性条件下产物是 Mn²⁺（+2）。',
      masteryStars: 3, errorCount: 2, consecutiveWrong: 1, stability: 2.6, difficulty: 5.8, reps: 2, lapses: 1, lastRating: 2,
      lastReviewAt: now - 2 * DAY, dueAt: now - 5400 * 1000, intervalDays: 2, createdAt: iso(now - 8 * DAY), updatedAt: iso(now - 2 * DAY),
      history: []
    },
    {
      id: 'm-electro-1', noteId: null, subject: '化学', chapter: '电化学', title: '原电池正负极与电子流向',
      question: '铜锌原电池（稀硫酸介质）中，下列说法正确的是（　）A．电子由铜电极经导线流向锌电极　B．铜电极发生氧化反应　C．锌电极是负极，质量逐渐减小　D．溶液中 H⁺ 向负极移动',
      myAnswer: 'A', correctAnswer: 'C', reason: '混淆电子流向与电流方向：电子从负极（Zn）经导线流向正极（Cu）；溶液中阳离子向正极移动。',
      masteryStars: 3, errorCount: 1, consecutiveWrong: 0, stability: 4.2, difficulty: 4.8, reps: 1, lapses: 0, lastRating: 4,
      lastReviewAt: now - 3 * DAY, dueAt: now - 10 * 60000, intervalDays: 4, createdAt: iso(now - 4 * DAY), updatedAt: iso(now - 3 * DAY),
      history: []
    },
    {
      id: 'm-struct-1', noteId: n4.id, subject: '化学', chapter: '物质结构', title: '量子数组合是否合理',
      question: '下列各组量子数中，不合理的是（　）A．(2, 1, 0, +1/2)　B．(3, 2, −2, −1/2)　C．(4, 0, 0, +1/2)　D．(3, 3, 1, +1/2)',
      myAnswer: 'D', correctAnswer: 'B', reason: '没有先检查 l < n：n = 3 时 l 最大为 2，D 项 l = 3 不合法；B 项 (3,2,−2) 完全合理。',
      masteryStars: 3, errorCount: 1, consecutiveWrong: 0, stability: 2.9, difficulty: 5.0, reps: 1, lapses: 0, lastRating: 2,
      lastReviewAt: now - 1 * DAY, dueAt: now - 20 * 60000, intervalDays: 1, createdAt: iso(now - 5 * DAY), updatedAt: iso(now - 1 * DAY),
      history: []
    }
  ]

  const inbox = [
    { id: 'inbox-1', title: 'WPS 截图 · 配位场分裂', text: '在八面体场中，d 轨道分裂为能量较低的 t2g 和能量较高的 eg……', subject: '化学', createdAt: iso(now - 40 * 60000), shots: [{ rel: 'assets/demo-question.png', kind: 'image', text: '在八面体场中，d 轨道分裂为能量较低的 t2g 和能量较高的 eg……' }] },
    { id: 'inbox-2', title: '阅读摘录 · 光谱化学序列', text: '光谱化学序列：I⁻ < Br⁻ < Cl⁻ < F⁻ < OH⁻ < H2O < NH3 < en < NO2⁻ < CN⁻ ≈ CO', subject: '化学', createdAt: iso(now - 3 * 3600000), shots: [{ rel: null, kind: 'text', text: '光谱化学序列：I⁻ < Br⁻ < Cl⁻ < F⁻ < OH⁻ < H2O < NH3 < en < NO2⁻ < CN⁻ ≈ CO' }] }
  ]

  return {
    notes: [n1, n2, n3, n4, n5, n6, n7],
    folders, mistakes, inbox,
    settings: { shortcuts: { capture: 'Alt+Q', selection: 'Alt+Shift+S' }, dailyReviewLimit: 20, animations: true, theme: 'dark' },
    ai: {
      mode: 'offline', modeTitle: '离线（本地整理）', editProvider: null,
      modes: [
        { id: 'auto', name: '自动（推荐）' }, { id: 'gpt', name: 'GPT（本机代理）' }, { id: 'ark', name: '豆包 · 火山方舟' },
        { id: 'manual', name: '豆包工作（复制桥接）' }, { id: 'deepseek', name: 'DeepSeek' }, { id: 'ollama', name: 'Ollama 本地' },
        { id: 'lmstudio', name: 'LM Studio 本地' }, { id: 'custom', name: '自定义接口' }, { id: 'offline', name: '离线（只用本地整理）' }
      ],
      providers: {}
    },
    paths: { dataDir: 'LocalAppData/StudyTrackerV2/notes', legacy: true },
    study: createDemoStudy(new Date(now)),
    migration: { count: 12, migratedAt: iso(now - 3 * DAY), backup: 'backups/v8_backup' },
    firstRun: false, demo: true
  }
}