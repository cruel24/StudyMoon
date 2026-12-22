import { Node, mergeAttributes } from '@tiptap/core'
import { VueNodeViewRenderer } from '@tiptap/vue-3'
import StudyCardView from '../components/StudyCardView.vue'
import CardGroupView from '../components/CardGroupView.vue'
import AnswerBlockView from '../components/AnswerBlockView.vue'
import FoldBlockView from '../components/FoldBlockView.vue'
import MathView from '../components/MathView.vue'
import OrbitalView from '../components/OrbitalView.vue'
import HandwritingView from '../components/HandwritingView.vue'

function parseJsonAttr(el, name, fallback) {
  const raw = el.getAttribute(name)
  if (!raw) return fallback
  try { const v = JSON.parse(raw); return v == null ? fallback : v } catch (e) { return fallback }
}
function boolAttr(el, name) { return el.getAttribute(name) === 'true' || el.getAttribute(name) === '' ? true : (el.getAttribute(name) === 'false' ? false : undefined) }

export const StudyCard = Node.create({
  name: 'studyCard',
  group: 'block',
  content: 'block+',
  defining: true,
  isolating: true,
  draggable: true,
  selectable: true,
  addAttributes() {
    return {
      kind: { default: 'note', parseHTML: el => el.getAttribute('data-kind') || 'note', renderHTML: a => ({ 'data-kind': a.kind || 'note' }) },
      title: { default: '', parseHTML: el => el.getAttribute('data-title') || '', renderHTML: a => ({ 'data-title': a.title || '' }) },
      icon: { default: '', parseHTML: el => el.getAttribute('data-icon') || '', renderHTML: a => (a.icon ? { 'data-icon': a.icon } : {}) },
      collapsed: { default: false, parseHTML: el => boolAttr(el, 'data-collapsed') === true, renderHTML: a => ({ 'data-collapsed': a.collapsed ? 'true' : 'false' }) },
      badge: { default: '', parseHTML: el => el.getAttribute('data-badge') || '', renderHTML: a => (a.badge ? { 'data-badge': a.badge } : {}) },
      aiPrompt: { default: '', parseHTML: el => el.getAttribute('data-ai-prompt') || '', renderHTML: a => (a.aiPrompt ? { 'data-ai-prompt': a.aiPrompt } : {}) },
      aiFormat: { default: '', parseHTML: el => el.getAttribute('data-ai-format') || '', renderHTML: a => (a.aiFormat ? { 'data-ai-format': a.aiFormat } : {}) },
      contentType: { default: '', parseHTML: el => el.getAttribute('data-content-type') || '', renderHTML: a => (a.contentType ? { 'data-content-type': a.contentType } : {}) },
      scale: { default: 1, parseHTML: el => { const v = parseFloat(el.getAttribute('data-scale')); return isFinite(v) && v > 0 ? v : 1 }, renderHTML: a => (Number(a.scale) && Number(a.scale) !== 1 ? { 'data-scale': String(a.scale) } : {}) },
      images: { default: null, parseHTML: el => parseJsonAttr(el, 'data-images', []), renderHTML: a => (a.images && a.images.length ? { 'data-images': JSON.stringify(a.images) } : {}) },
      annotationPages: { default: null, parseHTML: el => parseJsonAttr(el, 'data-annotation-pages', []), renderHTML: a => (a.annotationPages && a.annotationPages.length ? { 'data-annotation-pages': JSON.stringify(a.annotationPages) } : {}) },
      source: { default: '', parseHTML: el => el.getAttribute('data-source') || '', renderHTML: a => (a.source ? { 'data-source': a.source } : {}) }
    }
  },
  parseHTML() { return [{ tag: 'div[data-study-card]' }] },
  renderHTML({ HTMLAttributes }) { return ['div', mergeAttributes(HTMLAttributes, { 'data-study-card': '' }), 0] },
  addNodeView() { return VueNodeViewRenderer(StudyCardView) }
})

// 选项卡组合：把多张 studyCard 包成一个可整体移动/折叠/拆分的块，组内卡片仍可单独缩放、移动、移出
export const CardGroup = Node.create({
  name: 'cardGroup',
  group: 'block',
  content: 'studyCard+',
  defining: true,
  isolating: true,
  draggable: true,
  selectable: true,
  addAttributes() {
    return {
      gid: { default: '', parseHTML: el => el.getAttribute('data-gid') || '', renderHTML: a => (a.gid ? { 'data-gid': a.gid } : {}) },
      title: { default: '选项卡组合', parseHTML: el => el.getAttribute('data-group-title') || '选项卡组合', renderHTML: a => ({ 'data-group-title': a.title || '选项卡组合' }) },
      collapsed: { default: false, parseHTML: el => boolAttr(el, 'data-collapsed') === true, renderHTML: a => ({ 'data-collapsed': a.collapsed ? 'true' : 'false' }) }
    }
  },
  parseHTML() { return [{ tag: 'div[data-card-group]' }] },
  renderHTML({ HTMLAttributes }) { return ['div', mergeAttributes(HTMLAttributes, { 'data-card-group': '' }), 0] },
  addNodeView() { return VueNodeViewRenderer(CardGroupView) }
})

export const AnswerBlock = Node.create({
  name: 'answerBlock',
  group: 'block',
  content: 'block+',
  defining: true,
  isolating: true,
  draggable: true,
  addAttributes() {
    return { label: { default: '答案与解析', parseHTML: el => el.getAttribute('data-label') || '答案与解析', renderHTML: a => ({ 'data-label': a.label || '答案与解析' }) } }
  },
  parseHTML() { return [{ tag: 'div[data-answer-block]' }] },
  renderHTML({ HTMLAttributes }) { return ['div', mergeAttributes(HTMLAttributes, { 'data-answer-block': '' }), 0] },
  addNodeView() { return VueNodeViewRenderer(AnswerBlockView) }
})

export const FoldBlock = Node.create({
  name: 'foldBlock',
  group: 'block',
  content: 'block+',
  defining: true,
  isolating: true,
  draggable: true,
  addAttributes() {
    return {
      title: { default: '折叠内容', parseHTML: el => el.getAttribute('data-title') || '', renderHTML: a => ({ 'data-title': a.title || '' }) },
      open: { default: true, parseHTML: el => boolAttr(el, 'data-open') !== false, renderHTML: a => ({ 'data-open': a.open !== false ? 'true' : 'false' }) }
    }
  },
  parseHTML() { return [{ tag: 'div[data-fold-block]' }] },
  renderHTML({ HTMLAttributes }) { return ['div', mergeAttributes(HTMLAttributes, { 'data-fold-block': '' }), 0] },
  addNodeView() { return VueNodeViewRenderer(FoldBlockView) }
})

export const MathInline = Node.create({
  name: 'mathInline',
  group: 'inline',
  inline: true,
  atom: true,
  selectable: true,
  addAttributes() {
    return { latex: { default: '', parseHTML: el => el.getAttribute('data-latex') || el.textContent || '', renderHTML: a => ({ 'data-latex': a.latex || '' }) } }
  },
  parseHTML() { return [{ tag: 'span[data-math-inline]' }] },
  renderHTML({ HTMLAttributes }) { return ['span', mergeAttributes(HTMLAttributes, { 'data-math-inline': '' }), HTMLAttributes['data-latex'] || ''] },
  addNodeView() { return VueNodeViewRenderer(MathView) }
})

export const MathBlock = Node.create({
  name: 'mathBlock',
  group: 'block',
  atom: true,
  selectable: true,
  draggable: true,
  addAttributes() {
    return { latex: { default: '', parseHTML: el => el.getAttribute('data-latex') || el.textContent || '', renderHTML: a => ({ 'data-latex': a.latex || '' }) } }
  },
  parseHTML() { return [{ tag: 'div[data-math-block]' }] },
  renderHTML({ HTMLAttributes }) { return ['div', mergeAttributes(HTMLAttributes, { 'data-math-block': '' }), HTMLAttributes['data-latex'] || ''] },
  addNodeView() { return VueNodeViewRenderer(MathView) }
})

export const OrbitalBlock = Node.create({
  name: 'orbitalBlock',
  group: 'block',
  atom: true,
  selectable: true,
  draggable: true,
  addAttributes() {
    return {
      subshell: { default: '3d', parseHTML: el => el.getAttribute('data-subshell') || '3d', renderHTML: a => ({ 'data-subshell': a.subshell || '3d' }) },
      electrons: { default: 6, parseHTML: el => Number(el.getAttribute('data-electrons') || 6), renderHTML: a => ({ 'data-electrons': String(a.electrons ?? 6) }) }
    }
  },
  parseHTML() { return [{ tag: 'div[data-orbital-block]' }] },
  renderHTML({ HTMLAttributes }) { return ['div', mergeAttributes(HTMLAttributes, { 'data-orbital-block': '' })] },
  addNodeView() { return VueNodeViewRenderer(OrbitalView) }
})

export const HandwritingBlock = Node.create({
  name: 'handwritingBlock',
  group: 'block',
  atom: true,
  selectable: true,
  draggable: true,
  addAttributes() {
    return {
      pages: { default: null, parseHTML: el => parseJsonAttr(el, 'data-pages', []), renderHTML: a => (a.pages && a.pages.length ? { 'data-pages': JSON.stringify(a.pages) } : {}) },
      title: { default: '手写推导', parseHTML: el => el.getAttribute('data-title') || '手写推导', renderHTML: a => ({ 'data-title': a.title || '手写推导' }) }
    }
  },
  parseHTML() { return [{ tag: 'div[data-handwriting-block]' }] },
  renderHTML({ HTMLAttributes }) { return ['div', mergeAttributes(HTMLAttributes, { 'data-handwriting-block': '' })] },
  addNodeView() { return VueNodeViewRenderer(HandwritingView) }
})

export const studyNodes = [CardGroup, StudyCard, AnswerBlock, FoldBlock, MathInline, MathBlock, OrbitalBlock, HandwritingBlock]