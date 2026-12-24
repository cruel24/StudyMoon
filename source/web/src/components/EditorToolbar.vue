<template>
  <div v-if="editor" class="ed-toolbar" data-tour="editor-toolbar" @mousedown.prevent>
    <div class="tb-group">
      <button class="tbtn" title="撤销（Ctrl+Z）" :disabled="!canUndo" @click="run(c => c.undo())"><Undo2 :size="15" /></button>
      <button class="tbtn" title="重做（Ctrl+Shift+Z）" :disabled="!canRedo" @click="run(c => c.redo())"><Redo2 :size="15" /></button>
    </div>
    <span class="tb-div"></span>

    <div class="tb-group type-wrap">
      <button class="tbtn type-btn" title="段落样式" @mousedown.prevent @click.stop="toggleTypeMenu">
        <span class="type-preview">{{ typeLabel }}</span><ChevronDown :size="12" />
      </button>
      <Teleport to="body">
        <Transition name="pop">
          <div v-if="typeOpen" class="type-menu floating-menu" :style="typeMenuStyle" @mousedown.stop @click.stop>
            <button v-for="t in TYPES" :key="t.id" class="type-item" :class="{ active: currentType === t.id }" @mousedown.prevent @click="setType(t)">
              <span :style="{ fontSize: t.px + 'px', fontWeight: t.weight }">{{ t.sample }}</span>
              <span class="type-desc">{{ t.label }}</span>
              <Check v-if="currentType === t.id" :size="13" />
            </button>
          </div>
        </Transition>
      </Teleport>
    </div>

    <div class="tb-group">
      <button class="tbtn" :class="{ on: isActive('bold') }" title="加粗（Ctrl+B）" @click="run(c => c.toggleBold())"><Bold :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('italic') }" title="斜体（Ctrl+I）" @click="run(c => c.toggleItalic())"><Italic :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('underline') }" title="下划线（Ctrl+U）" @click="run(c => c.toggleUnderline())"><Underline :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('strike') }" title="删除线" @click="run(c => c.toggleStrike())"><Strikethrough :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('highlight') }" title="荧光标记" @click="run(c => c.toggleHighlight())"><Highlighter :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('code') }" title="行内代码" @click="run(c => c.toggleCode())"><Code :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('superscript') }" title="上标" @click="run(c => c.toggleSuperscript())"><Superscript :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('subscript') }" title="下标" @click="run(c => c.toggleSubscript())"><Subscript :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('link') }" title="插入 / 取消链接" @click="editLink"><Link :size="15" /></button>
    </div>
    <span class="tb-div"></span>

    <div class="tb-group">
      <button class="tbtn" :class="{ on: isActive('bulletList') }" title="无序列表" @click="run(c => c.toggleBulletList())"><List :size="16" /></button>
      <button class="tbtn" :class="{ on: isActive('orderedList') }" title="有序列表" @click="run(c => c.toggleOrderedList())"><ListOrdered :size="16" /></button>
      <button class="tbtn" :class="{ on: isActive('taskList') }" title="任务清单" @click="run(c => c.toggleTaskList())"><ListChecks :size="16" /></button>
      <button class="tbtn" :class="{ on: isActive('blockquote') }" title="引用块" @click="run(c => c.toggleBlockquote())"><Quote :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('codeBlock') }" title="代码块" @click="run(c => c.toggleCodeBlock())"><FileCode2 :size="15" /></button>
    </div>
    <span class="tb-div"></span>

    <div class="tb-group">
      <button class="tbtn" :class="{ on: isActive('textAlign', { textAlign: 'left' }) }" title="左对齐" @click="run(c => c.setTextAlign('left'))"><AlignLeft :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('textAlign', { textAlign: 'center' }) }" title="居中" @click="run(c => c.setTextAlign('center'))"><AlignCenter :size="15" /></button>
      <button class="tbtn" :class="{ on: isActive('textAlign', { textAlign: 'right' }) }" title="右对齐" @click="run(c => c.setTextAlign('right'))"><AlignRight :size="15" /></button>
    </div>
    <span class="tb-div"></span>

    <div class="tb-group">
      <button class="tbtn" title="插入行内公式" @click="insertFormula(false)"><Sigma :size="15" /></button>
      <button class="tbtn" title="插入化学式 / 化学方程式" @click="insertChem"><FlaskConical :size="15" /></button>
      <button class="tbtn text smart-math" :disabled="smartBusy" title="识别选中文本 / 当前段落：LaTeX 公式、化学式与上下标（$...$、\(...\)、\ce{...}、x^2、H_2O）" @click="smartFormat"><Sparkles :size="13" /><span>{{ smartBusy ? '识别中…' : '识别公式' }}</span></button>
      <button class="tbtn text ai-study-btn" :disabled="state.aiEnrich.active" title="用当前选择的 AI 重新生成重点、关联知识、易错提醒、自测与错题（公式自动渲染）" @click="enrichCurrentNote()"><Sparkles :size="13" /><span>{{ state.aiEnrich.active ? 'AI 整理中…' : 'AI 整理' }}</span></button>
      <button class="tbtn text add-tab-toolbar" data-testid="toolbar-add-tab" title="添加自定义选项卡：自定义名称、AI 生成要求与输出形式" @mousedown.prevent @click="openStudyTabModal()"><Plus :size="14" /><span>添加选项卡</span></button>
      <button class="tbtn" title="插入表格" @click="run(c => c.insertTable({ rows: 3, cols: 3, withHeaderRow: true }))"><Table2 :size="15" /></button>
      <button class="tbtn" title="插入图片" @click="insertImage"><ImagePlus :size="15" /></button>
    </div>
    <span class="tb-div"></span>

    <!-- V11.0：笔记页面内直接手绘（无需进入画板）+ 独立画板选择 UI -->
    <div class="tb-group">
      <button class="tbtn text ink-btn" data-tour="editor-pencil" :class="{ on: state.noteInk.active && state.noteInk.tool === 'pencil' }" title="在当前笔记页面直接手绘 · 铅笔（不进入画板）" @click="toggleNoteInk('pencil')"><Pencil :size="14" /><span>铅笔</span></button>
      <button class="tbtn text ink-btn" :class="{ on: state.noteInk.active && state.noteInk.tool === 'pen' }" title="在当前笔记页面直接手绘 · 钢笔（不进入画板）" @click="toggleNoteInk('pen')"><PenLine :size="14" /><span>钢笔</span></button>
      <div class="type-wrap">
        <button class="tbtn text board-btn" data-tour="editor-canvas" :class="{ on: boardOpen }" title="打开画板：可选全屏画板 / 画板小窗 / 独立画板" @mousedown.prevent @click.stop="toggleBoardMenu">
          <PenTool :size="14" /><span>画板</span><ChevronDown :size="11" />
        </button>
        <Teleport to="body">
        <Transition name="pop">
          <div v-if="boardOpen" class="type-menu board-menu floating-menu" :style="boardMenuStyle" @mousedown.stop @click.stop>
            <div class="bm-title">选择画板方式</div>
            <button class="bm-item" @mousedown.prevent @click="boardPick('full')">
              <span class="bm-ico"><Monitor :size="17" /></span>
              <span class="bm-text"><b>全屏画板</b><small>打开完整画布，保存后把手写块插入当前笔记</small></span>
            </button>
            <button class="bm-item" @mousedown.prevent @click="boardPick('mini')">
              <span class="bm-ico"><NotebookPen :size="17" /></span>
              <span class="bm-text"><b>画板小窗</b><small>悬浮置顶小窗，边看笔记边打草稿，关闭自动存为新笔记</small></span>
            </button>
            <button class="bm-item" @mousedown.prevent @click="boardPick('independent')">
              <span class="bm-ico"><FileText :size="17" /></span>
              <span class="bm-text"><b>独立画板</b><small>新建一份独立画板笔记，不打断当前笔记内容</small></span>
            </button>
          </div>
        </Transition>
        </Teleport>
      </div>
    </div>
    <span class="tb-div"></span>

    <div class="tb-group zoom-group" title="笔记页面缩放（也可按住 Ctrl + 滚轮）">
      <button class="tbtn" title="缩小笔记页面" @click="zoomStep(-0.1)"><ZoomOut :size="15" /></button>
      <button class="tbtn text zoom-val" title="恢复 100%" @click="setNoteZoom(1)">{{ zoomPct }}%</button>
      <button class="tbtn" title="放大笔记页面" @click="zoomStep(0.1)"><ZoomIn :size="15" /></button>
    </div>
    <span class="tb-div"></span>

    <div class="tb-group">
      <button class="tbtn slash-tip" title="在正文任意位置输入 / 唤出快捷命令" @click="run(c => c.insertContent('/'))"><span class="slash-glyph">/</span><span>命令</span></button>
    </div>

    <template v-if="inTable">
      <span class="tb-div"></span>
      <div class="tb-group table-group">
        <span class="table-tag"><Table2 :size="12" /> 表格</span>
        <button class="tbtn text" title="在下方插入行" @click="run(c => c.addRowAfter())">+ 行</button>
        <button class="tbtn text" title="在右侧插入列" @click="run(c => c.addColumnAfter())">+ 列</button>
        <button class="tbtn text" title="删除当前行" @click="run(c => c.deleteRow())">− 行</button>
        <button class="tbtn text" title="删除当前列" @click="run(c => c.deleteColumn())">− 列</button>
        <button class="tbtn text danger" title="删除整张表格" @click="run(c => c.deleteTable())">删除表格</button>
      </div>
    </template>
  </div>
</template>

<script setup>
import { ref, reactive, computed, onMounted, onBeforeUnmount, onUpdated } from 'vue'
import {
  Undo2, Redo2, ChevronDown, Check, Bold, Italic, Underline, Strikethrough, Highlighter, Code, Superscript, Subscript,
  Link, List, ListOrdered, ListChecks, Quote, FileCode2, AlignLeft, AlignCenter, AlignRight, Sigma, FlaskConical,
  Table2, ImagePlus, PenTool, Sparkles, Pencil, PenLine, Monitor, NotebookPen, FileText, Plus, ZoomIn, ZoomOut
} from 'lucide-vue-next'
import { Editor } from '@tiptap/core'
import { state, openFormulaModal, openCanvas, openCanvasMini, saveCanvasDraftAsNote, toggleNoteInk, toast, enrichCurrentNote, openStudyTabModal, setNoteZoom, promptDialog } from '../store.js'
import { call, assetUrl } from '../lib/bridge.js'
import { smartFormatEditor } from '../editor/mathActions.js'

const props = defineProps({ editor: { type: Object, default: null } })
const tick = ref(0)
const typeOpen = ref(false)
const boardOpen = ref(false)
const menuPos = reactive({ type: { top: 50, left: 40 }, board: { top: 50, left: 40 } })
const typeMenuStyle = computed(() => ({ top: menuPos.type.top + 'px', left: menuPos.type.left + 'px' }))
const boardMenuStyle = computed(() => ({ top: menuPos.board.top + 'px', left: menuPos.board.left + 'px' }))
function placeMenuBelow(e, width) {
  const r = e.currentTarget.getBoundingClientRect()
  return {
    top: Math.max(8, Math.min(window.innerHeight - 60, r.bottom + 6)),
    left: Math.max(8, Math.min(window.innerWidth - width - 10, r.left))
  }
}
function toggleTypeMenu(e) {
  boardOpen.value = false
  if (!typeOpen.value) menuPos.type = placeMenuBelow(e, 182)
  typeOpen.value = !typeOpen.value
}
function toggleBoardMenu(e) {
  typeOpen.value = false
  if (!boardOpen.value) menuPos.board = placeMenuBelow(e, 292)
  boardOpen.value = !boardOpen.value
}
const smartBusy = ref(false)
const zoomPct = computed(() => Math.round((Number(state.ui.noteZoom) || 1) * 100))
function zoomStep(delta) { setNoteZoom((Number(state.ui.noteZoom) || 1) + delta) }

const TYPES = [
  { id: 'paragraph', label: '正文', sample: '正文', px: 14, weight: 400 },
  { id: 'h1', label: '一级标题', sample: '一级标题', px: 19, weight: 700 },
  { id: 'h2', label: '二级标题', sample: '二级标题', px: 17, weight: 700 },
  { id: 'h3', label: '三级标题', sample: '三级标题', px: 15, weight: 700 }
]
const currentType = computed(() => {
  tick.value
  const e = props.editor
  if (!e) return 'paragraph'
  if (e.isActive('heading', { level: 1 })) return 'h1'
  if (e.isActive('heading', { level: 2 })) return 'h2'
  if (e.isActive('heading', { level: 3 })) return 'h3'
  return 'paragraph'
})
const typeLabel = computed(() => (TYPES.find(t => t.id === currentType.value) || TYPES[0]).label)
const canUndo = computed(() => { tick.value; return !!props.editor && props.editor.can().undo() })
const canRedo = computed(() => { tick.value; return !!props.editor && props.editor.can().redo() })
const inTable = computed(() => { tick.value; return !!props.editor && props.editor.isActive('table') })

function isActive(name, attrs) { tick.value; return !!props.editor && props.editor.isActive(name, attrs) }
function run(fn) {
  const e = props.editor; if (!e) return
  fn(e.chain().focus()).run()
}
function setType(t) {
  typeOpen.value = false
  const e = props.editor; if (!e) return
  if (t.id === 'paragraph') e.chain().focus().setParagraph().run()
  else e.chain().focus().setNode('heading', { level: Number(t.id.slice(1)) }).run()
}
async function editLink() {
  const e = props.editor; if (!e) return
  if (e.isActive('link')) { e.chain().focus().unsetLink().run(); return }
  const prev = e.getAttributes('link').href || ''
  const url = await promptDialog({ title: '插入链接', message: '输入链接地址；留空保存可移除当前链接。', inputLabel: '链接地址', value: prev || 'https://', placeholder: 'https://example.com', maxlength: 500, confirmText: '应用链接' })
  if (url === null) return
  if (!url.trim()) { e.chain().focus().unsetLink().run(); return }
  const href = /^(https?:\/\/|mailto:|#)/i.test(url.trim()) ? url.trim() : 'https://' + url.trim()
  e.chain().focus().extendMarkRange('link').setLink({ href }).run()
}
function insertFormula(display = false) {
  openFormulaModal({ display, onSave: v => { if (props.editor) props.editor.chain().focus().insertContent({ type: 'mathInline', attrs: { latex: v } }).run() } })
}
function insertChem() {
  openFormulaModal({ display: false, title: '插入化学式 / 化学方程式', latex: '\\ce{[Ni(CN)4]^{2-}}', onSave: v => { if (props.editor) props.editor.chain().focus().insertContent({ type: 'mathInline', attrs: { latex: v } }).run() } })
}
async function smartFormat() {
  if (smartBusy.value || !props.editor) return
  smartBusy.value = true
  try { await smartFormatEditor(props.editor, toast) }
  catch (e) { toast('识别失败：' + (e.message || e), 'error') }
  finally { smartBusy.value = false }
}
async function insertImage() {
  try {
    const res = await call('pickImage', {})
    if (res && res.rel && props.editor) props.editor.chain().focus().insertContent({ type: 'image', attrs: { src: assetUrl(res.rel), alt: res.name || '图片' } }).run()
  } catch (e) { toast('插入图片失败：' + (e.message || e), 'error') }
}
function insertCanvas() {
  openCanvas({
    pages: [], mode: 'handwriting', title: '手写推导',
    onSave: (pages, title) => {
      if (!props.editor || props.editor.isDestroyed) return false
      const ok = props.editor.chain().focus().insertContent({ type: 'handwritingBlock', attrs: { pages, title: title || '手写推导' } }).run()
      if (ok) toast('手写画板已嵌入笔记', 'success')
      return ok
    }
  })
}
// V11.0：画板入口改为独立选择 UI；笔记内直接手绘由铅笔/钢笔按钮进入
function boardPick(kind) {
  boardOpen.value = false
  if (kind === 'full') { insertCanvas(); return }
  if (kind === 'mini') { openCanvasMini({ pages: [], mode: 'handwriting', title: '画板小窗', origin: 'toolbar' }); return }
  if (kind === 'independent') {
    openCanvas({
      pages: [], mode: 'handwriting', title: '独立画板',
      onSave: (pages, title) => pages?.length ? saveCanvasDraftAsNote(pages, title || '独立画板') : false
    })
  }
}
function onDocClick() { typeOpen.value = false; boardOpen.value = false }
let onTx = null
onMounted(() => {
  onDocClick && document.addEventListener('click', onDocClick)
  const e = props.editor
  if (e) { onTx = () => { tick.value++ }; e.on('transaction', onTx); e.on('selectionUpdate', onTx) }
})
onBeforeUnmount(() => {
  document.removeEventListener('click', onDocClick)
  const e = props.editor
  if (e && onTx) { e.off('transaction', onTx); e.off('selectionUpdate', onTx) }
})
</script>

<style scoped>
.ed-toolbar {
  display: flex; align-items: center; flex-wrap: wrap; gap: 2px 2px; min-height: 42px; padding: 4px 10px; overflow: visible;
  background: color-mix(in srgb, var(--card) 82%, transparent); border-bottom: 1px solid var(--line); position: relative; z-index: 12; backdrop-filter: blur(12px);
  flex-shrink: 0; row-gap: 2px;
}
.ed-toolbar::-webkit-scrollbar { display: none; }
.tb-group { display: flex; align-items: center; gap: 1px; flex-wrap: wrap; flex-shrink: 1; min-width: 0; }
.tb-div { width: 1px; height: 18px; background: var(--line); margin: 0 5px; flex-shrink: 0; }
.tbtn { height: 28px; min-width: 28px; padding: 0 6px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; gap: 4px; color: var(--muted); font-size: 12px; transition: background var(--t-fast), color var(--t-fast), transform 100ms; flex-shrink: 0; }
.tbtn:hover { background: var(--accent-soft); color: var(--text); }
.tbtn:active { transform: scale(0.94); }
.tbtn.on { background: var(--accent-soft); color: var(--accent); }
.tbtn:disabled { opacity: .32; pointer-events: none; }
.tbtn.text { padding: 0 7px; font-size: 11.5px; white-space: nowrap; }
.tbtn.smart-math { color: var(--accent); background: var(--accent-soft); font-weight: 600; }
.tbtn.smart-math:hover { color: var(--text); background: var(--accent-soft); }
.tbtn.text.danger:hover { color: var(--danger); background: var(--pink-soft); }
.type-wrap { position: relative; }
.type-btn { min-width: 82px; justify-content: space-between; padding: 0 7px 0 9px; background: var(--field); border: 1px solid var(--line); color: var(--text-2); }
.type-preview { font-weight: 600; }
.type-menu { position: absolute; top: 34px; left: 0; width: 176px; padding: 5px; background: var(--card); border: 1px solid var(--line-strong); border-radius: 12px; box-shadow: var(--shadow-lg); z-index: 40; }
.type-item { display: flex; align-items: center; gap: 8px; width: 100%; padding: 5px 8px; border-radius: 8px; color: var(--text-2); text-align: left; }
.type-item:hover { background: var(--accent-soft); }
.type-item.active { color: var(--accent); }
.type-desc { font-size: 10.5px; color: var(--faint); margin-left: auto; padding-right: 2px; }
.slash-tip { gap: 4px; color: var(--faint); }
.slash-glyph { display: inline-flex; width: 17px; height: 17px; align-items: center; justify-content: center; border-radius: 5px; background: var(--field); border: 1px solid var(--line); font-weight: 700; color: var(--accent); font-size: 11px; }
.table-tag { display: inline-flex; align-items: center; gap: 4px; font-size: 11px; font-weight: 700; color: var(--accent); padding: 0 5px; white-space: nowrap; }
/* V11.0 笔记内手绘 + 画板选择 */
.ink-btn { gap: 4px; }
.ink-btn.on { background: var(--accent-soft); color: var(--accent); font-weight: 700; }
.add-tab-toolbar { color: var(--accent); background: var(--accent-soft); font-weight: 700; gap: 4px; }
.add-tab-toolbar:hover { background: var(--accent); color: var(--accent-ink); }
.zoom-group { background: var(--field); border: 1px solid var(--line); border-radius: 9px; padding: 1px; gap: 0; }
.zoom-group .tbtn { height: 24px; min-width: 24px; }
.zoom-val { min-width: 46px; justify-content: center; font-variant-numeric: tabular-nums; color: var(--text-2); font-weight: 650; }
.board-btn { gap: 4px; }
.board-btn.on { background: var(--accent-soft); color: var(--accent); }
.board-menu { width: 286px; padding: 6px; }
.floating-menu { position: fixed; z-index: 620; max-height: calc(100vh - 70px); overflow-y: auto; }
.bm-title { padding: 4px 8px 6px; font-size: 10.5px; font-weight: 700; letter-spacing: .06em; color: var(--faint); }
.bm-item { display: flex; align-items: flex-start; gap: 9px; width: 100%; padding: 8px 8px; border-radius: 9px; text-align: left; transition: background var(--t-fast); }
.bm-item:hover { background: var(--accent-soft); }
.bm-ico { width: 30px; height: 30px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; background: var(--field); border: 1px solid var(--line); color: var(--accent); flex-shrink: 0; }
.bm-text { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
.bm-text b { font-size: 12.5px; color: var(--text); font-weight: 700; }
.bm-text small { font-size: 10.5px; color: var(--faint); line-height: 1.45; }
</style>
