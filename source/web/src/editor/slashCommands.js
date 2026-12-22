import {
  Heading1, Heading2, Heading3, Sigma, FlaskConical, PenTool, Image as ImageIcon, Table2, BadgeCheck, TriangleAlert,
  ListCollapse, CircleHelp, ClipboardList, Atom, SquareFunction, Sparkles
} from 'lucide-vue-next'
import { P, card, answerBlock, foldBlock } from '../lib/doc.js'
import { openFormulaModal, openCanvas, openStudyTabModal, toast } from '../store.js'
import { call, assetUrl } from '../lib/bridge.js'

function insertNode(ctx, node) {
  const ed = ctx.editor
  if (!ed) return
  ed.chain().focus().insertContent(node).run()
  ctx.afterInsert && ctx.afterInsert()
}
function insertMath(ctx, latex, display) {
  insertNode(ctx, display ? { type: 'mathBlock', attrs: { latex } } : { type: 'mathInline', attrs: { latex } })
}

export const SLASH_ITEMS = [
  { id: 'h1', label: '一级标题', desc: '笔记或章节的大标题', icon: Heading1, group: '基础块', keywords: '标题 h1 biaoti title heading 一级', run: ctx => ctx.editor.chain().focus().setNode('heading', { level: 1 }).run() },
  { id: 'h2', label: '二级标题', desc: '小节标题', icon: Heading2, group: '基础块', keywords: '标题 h2 biaoti title heading 二级', run: ctx => ctx.editor.chain().focus().setNode('heading', { level: 2 }).run() },
  { id: 'h3', label: '三级标题', desc: '细分要点标题', icon: Heading3, group: '基础块', keywords: '标题 h3 biaoti title heading 三级', run: ctx => ctx.editor.chain().focus().setNode('heading', { level: 3 }).run() },
  { id: 'formula', label: '公式', desc: '行内数学公式（KaTeX）', icon: Sigma, group: '公式与化学', keywords: '公式 数学 katex latex gongshi formula', run: ctx => openFormulaModal({ display: false, title: '插入数学公式', onSave: v => insertMath(ctx, v, false) }) },
  { id: 'formulaBlock', label: '独立公式块', desc: '居中显示的推导或方程', icon: SquareFunction, group: '公式与化学', keywords: '公式块 独立公式 推导 方程 formula block gongshi', run: ctx => openFormulaModal({ display: true, title: '插入独立公式', onSave: v => insertMath(ctx, v, true) }) },
  { id: 'chem', label: '化学式 / 化学方程式', desc: 'mhchem 语法：\\ce{[Ni(CN)4]^{2-}}', icon: FlaskConical, group: '公式与化学', keywords: '化学 化学式 方程式 mhchem 配平 huaxue chem', run: ctx => openFormulaModal({ display: false, title: '插入化学式 / 化学方程式', latex: '\\ce{[Ni(CN)4]^{2-}}', onSave: v => insertMath(ctx, v, false) }) },
  { id: 'orbital', label: '轨道排布图', desc: 'd 轨道电子排布与洪特规则', icon: Atom, group: '公式与化学', keywords: '轨道 电子排布 洪特 轨道图 亚层 guidao orbital', run: ctx => insertNode(ctx, { type: 'orbitalBlock', attrs: { subshell: '3d', electrons: 8 } }) },
  { id: 'canvas', label: '画板', desc: '嵌入手写画板，书写后永久保存', icon: PenTool, group: '内容块', keywords: '画板 手写 书写 绘图 canvas huaban draw', run: ctx => openCanvas({ pages: [], mode: 'handwriting', title: '手写推导', onSave: pages => { if (ctx.editor) ctx.editor.chain().focus().insertContent({ type: 'handwritingBlock', attrs: { pages, title: '手写推导' } }).run(); toast('手写画板已嵌入笔记', 'success') } }) },
  { id: 'image', label: '图片', desc: '插入本地图片，可用于题目截图', icon: ImageIcon, group: '内容块', keywords: '图片 截图 照片 image tupian img', run: async ctx => {
      try {
        const res = await call('pickImage', {})
        if (res && res.rel) insertNode(ctx, { type: 'image', attrs: { src: assetUrl(res.rel), alt: res.name || '图片' } })
      } catch (e) { toast('插入图片失败：' + (e.message || e), 'error') }
    } },
  { id: 'table', label: '表格', desc: '3 × 3 表格，支持表头与增删行列', icon: Table2, group: '内容块', keywords: '表格 对比 行列 table biaoge', run: ctx => ctx.editor.chain().focus().insertTable({ rows: 3, cols: 3, withHeaderRow: true }).run() },
  { id: 'core', label: '重点', desc: '重点知识卡片，复习模式自动遮挡', icon: BadgeCheck, group: '学习卡片', keywords: '重点 知识 核心 卡片 core zhongdian card', run: ctx => insertNode(ctx, card('core', '重点知识', [P('在这里写下需要牢记的核心结论……')])) },
  { id: 'pitfall', label: '易错', desc: '易错提醒卡片，复习模式自动遮挡', icon: TriangleAlert, group: '学习卡片', keywords: '易错 陷阱 提醒 卡片 pitfall yicuo card', run: ctx => insertNode(ctx, card('pitfall', '易错提醒', [P('在这里写下容易出错的地方，以及避坑方法……')])) },
  { id: 'quiz', label: '自测', desc: '隐藏答案的练习题块', icon: CircleHelp, group: '学习卡片', keywords: '自测 练习 测验 隐藏答案 quiz zice card', run: ctx => insertNode(ctx, card('quiz', '自测练习', [P('在这里输入题目……'), answerBlock(P('在这里写下参考答案与解析……'))])) },
  { id: 'question', label: '原题', desc: '题目截图卡片，可手写批注、加入错题本', icon: ClipboardList, group: '学习卡片', keywords: '原题 题目 错题 截图 question yuanti card', run: ctx => insertNode(ctx, card('question', '原始题目', [P('在这里录入或粘贴题目文字……')])) },
  { id: 'fold', label: '折叠', desc: '可折叠内容块，收纳推导或补充', icon: ListCollapse, group: '学习卡片', keywords: '折叠 收起 折叠块 fold zhedie', run: ctx => insertNode(ctx, foldBlock('折叠内容', P('在这里填写折叠起来的内容……'))) },
  { id: 'customTab', label: '自定义选项卡', desc: '新增一张选项卡并自定义 AI 整理时的生成功能', icon: ClipboardList, group: '学习卡片', keywords: '选项卡 自定义 卡片 tab 功能 custom xuanxiangka', run: ctx => { ctx.afterInsert && ctx.afterInsert(); openStudyTabModal() } },
  { id: 'ai', label: 'AI 解析卡片', desc: '以卡片形式保留 AI 解析结果', icon: Sparkles, group: '学习卡片', keywords: 'ai 助手 解析 卡片 bot jiexi', run: ctx => insertNode(ctx, card('ai', 'AI 解析', [P('在这里整理 AI 的解析内容……')])) }
]

export function filterSlash(query) {
  const q = String(query || '').trim().toLowerCase()
  if (!q) return SLASH_ITEMS
  return SLASH_ITEMS.filter(it => (it.label + ' ' + it.id + ' ' + it.desc + ' ' + it.keywords).toLowerCase().includes(q))
}