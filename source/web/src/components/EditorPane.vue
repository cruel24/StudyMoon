<template>
  <main class="editor-pane">
    <template v-if="state.nav.view === 'home'">
      <HomeDashboard />
    </template>
    <template v-else-if="state.nav.view === 'mistakes'">
      <MistakeBook />
    </template>
    <template v-else-if="state.nav.view === 'review'">
      <ReviewOverview />
    </template>
    <template v-else-if="state.nav.view === 'inbox'">
      <CapturesView />
    </template>
    <template v-else-if="state.nav.view === 'time'">
      <TimeView />
    </template>
    <template v-else-if="state.nav.view === 'docs'">
      <DocumentStudio />
    </template>

    <template v-else-if="showEditor && current">
      <EditorToolbar v-if="!isTrashed" :key="'tb-' + current.id" :editor="editor" />

      <div v-if="isTrashed" class="trash-banner">
        <div class="tb-left"><Trash2 :size="15" /><span>这篇笔记在回收站中，可查看内容或恢复后继续编辑（保留 30 天）。</span></div>
        <div class="tb-right">
          <button class="btn sm primary" @click="restoreNote(current.id)"><RotateCcw :size="13" />恢复笔记</button>
          <button class="btn sm danger" @click="purgeCurrent"><Trash2 :size="13" />彻底删除</button>
        </div>
      </div>

      <div ref="scrollEl" class="editor-scroll" @scroll="onEditorScroll" @wheel="onScrollWheel" @contextmenu.prevent.stop="onEditorContextMenu">
        <div class="doc-wrap" :class="{ 'focus-mode': state.ui.mode === 'focus', 'ink-active': state.noteInk.active, 'has-ink': !!storedInkHeight }" :style="[docStyle, { '--doc-accent': subjectColor }]" :data-page-zoom="pageZoom">
          <div v-if="state.ui.mode === 'review'" class="review-banner">
            <div class="rb-left"><Brain :size="15" /><span><b>复习模式</b>：重点、易错与答案已自动隐藏，先在心里回忆，再点击对应区域揭晓。</span></div>
            <button class="btn sm" @click="setMode('normal')">退出复习</button>
          </div>

          <div v-if="state.aiEnrich.active && state.aiEnrich.noteId === current.id" class="ai-enrich-banner">
            <span class="aeb-spinner"></span>
            <div><b>AI 正在整理「<MathText :text="state.aiEnrich.title || current.title" :break-lines="false" />」</b><small>{{ state.aiEnrich.detail }}，完成后会自动替换为可渲染公式的学习卡片。</small></div>
          </div>

          <div class="doc-topline">
            <div class="subject-pill" :style="{ '--sc': subjectColor }">
              <span class="sp-dot"></span>
              <select :value="current.subject || '其他'" :disabled="isTrashed" @change="onSubjectChange">
                <option v-if="!subjectList.some(s => s.name === (current.subject || '其他'))" :value="current.subject || '其他'">{{ current.subject || '其他' }}</option>
                <option v-for="s in subjectList" :key="s.name" :value="s.name">{{ s.name }}</option>
              </select>
              <ChevronDown :size="11" />
            </div>
            <div class="content-kind" title="区分题目与纯知识点：影响「原始题目/原始知识点」标题、AI 整理与错题收录">
              <button :class="{ active: current.contentType !== 'knowledge' }" :disabled="isTrashed" @click="setContentKind('question')">题目</button>
              <button :class="{ active: current.contentType === 'knowledge' }" :disabled="isTrashed" @click="setContentKind('knowledge')">知识点</button>
            </div>
            <button v-if="!isTrashed" class="add-tab-btn" title="添加自定义选项卡，并告诉 AI 整理时该生成什么内容" @click="openStudyTabModal">
              <Plus :size="13" /><span>添加选项卡</span>
            </button>
            <button class="fav-btn" :class="{ on: current.favorite }" :title="current.favorite ? '取消收藏' : '加入收藏'" @click="toggleFavorite(current.id)">
              <Star :size="14" :fill="current.favorite ? 'currentColor' : 'none'" />
              <span>{{ current.favorite ? '已收藏' : '收藏' }}</span>
            </button>
            <span class="doc-time"><Clock3 :size="12" />更新于 {{ prettyTime(current.updatedAt) }}</span>
            <span class="doc-source" v-if="current.source">{{ current.source }}</span>
            <button v-if="current.sourceDocId" class="doc-hist doc-source-link" title="回到原资料对应位置" @click="openDocument(current.sourceDocId, { blockId: current.sourceBlockId, page: current.sourcePage })"><FileText :size="12" /><span>查看原文</span></button>
            <button class="doc-hist" title="查看历史版本" @click="openHistory"><History :size="13" /><span>历史版本</span></button>
          </div>

          <textarea class="title-input" ref="titleEl" :value="state.titleDraft" rows="1" maxlength="100" placeholder="无标题笔记" spellcheck="false"
                    :readonly="isTrashed" @input="onTitleInput" @keydown.enter="imeBlur($event)" @blur="onTitleBlur" @keydown.stop></textarea>
          <div v-if="!isTrashed && state.titleDraft && containsMathSyntax(state.titleDraft)" class="title-math-preview" data-testid="title-math-preview">
            <span>标题公式预览</span><MathText :text="state.titleDraft" :break-lines="false" />
          </div>

          <div class="tag-row">
            <span v-for="t in current.tags || []" :key="t" class="doc-tag" @click="filterTag(t)">
              <span>#{{ t }}</span>
              <button v-if="!isTrashed" title="移除标签" @click.stop="removeTagFromCurrent(t)"><X :size="10" /></button>
            </span>
            <div v-if="!isTrashed" class="tag-add">
              <Plus :size="11" />
              <input v-model="tagDraft" placeholder="标签" maxlength="14" @keydown.enter="imeEnter($event, commitTag)" @blur="commitTag" @keydown.stop />
            </div>
            <span class="doc-words"><span>{{ current.wordCount || 0 }}</span> 字</span>
          </div>

          <div class="editor-host" @keydown.capture="onSlashKeydown">
            <EditorContent :editor="editor" />
          </div>

          <div v-if="!isTrashed && !state.noteInk.active" class="doc-add-tab-wrap">
            <button class="doc-add-tab" data-testid="add-study-tab" title="新增一张自定义选项卡：可设置名称、AI 功能要求与输出形式" @click="openStudyTabModal">
              <span class="dat-ico"><Plus :size="17" /></span>
              <span class="dat-text"><b>添加选项卡</b><small>自定义名称、AI 生成要求与输出形式（要点列表 / 段落推导 / 自测题）</small></span>
            </button>
          </div>

          <div class="doc-end">
            <span class="de-line"></span>
            <span class="de-text"><Moon :size="12" /> 星月为证 · 每一次整理都在把知识变成自己的</span>
            <span class="de-line"></span>
          </div>

          <NoteInkLayer v-if="!isTrashed" />
        </div>
      </div>

      <Teleport to="body">
        <Transition name="pop">
          <div v-if="slash.open" class="slash-menu" :style="{ left: slash.left + 'px', top: slash.top + 'px' }" @mousedown.prevent>
            <div class="slash-head">
              <span class="slash-badge">/</span>
              <span class="slash-query">{{ slash.query ? '“' + slash.query + '”' : '快捷命令' }}</span>
              <span class="slash-count">{{ slash.items.length }} 项</span>
            </div>
            <div class="slash-list">
              <template v-for="(it, i) in slash.items" :key="it.id">
                <div v-if="i === 0 || slash.items[i - 1].group !== it.group" class="slash-group">{{ it.group }}</div>
                <button class="slash-item" :class="{ active: i === slash.index }" @mouseenter="slash.index = i" @mousedown.prevent @click="executeSlash(it)">
                  <span class="slash-ico"><component :is="it.icon" :size="16" /></span>
                  <span class="slash-text">
                    <span class="slash-label">{{ it.label }}</span>
                    <span class="slash-desc">{{ it.desc }}</span>
                  </span>
                  <span v-if="i === slash.index" class="slash-enter">↵</span>
                </button>
              </template>
              <div v-if="!slash.items.length" class="slash-empty">没有匹配的命令，按 Esc 关闭</div>
            </div>
            <div class="slash-foot"><span class="kbd">↑</span><span class="kbd">↓</span> 选择 <span class="kbd">Enter</span> 确认 <span class="kbd">Esc</span> 关闭</div>
          </div>
        </Transition>
      </Teleport>
    </template>

    <template v-else>
      <div class="empty-state">
        <div class="empty-glow"></div>
        <div class="empty-icon"><component :is="emptyInfo.icon" :size="28" /></div>
        <h2>{{ emptyInfo.title }}</h2>
        <p>{{ emptyInfo.desc }}</p>
        <div class="empty-actions">
          <button v-if="emptyInfo.clear" class="btn" @click="clearFilters"><X :size="14" />清除筛选</button>
          <button class="btn primary" @click="newNote()"><PenLine :size="14" />新建笔记</button>
          <button class="btn" @click="setView('home')"><House :size="14" />回到首页</button>
        </div>
      </div>
    </template>
  </main>
</template>

<script setup>
import MathText from './MathText.vue'
import { ref, reactive, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import { EditorContent, useEditor } from '@tiptap/vue-3'
import StarterKit from '@tiptap/starter-kit'
import Highlight from '@tiptap/extension-highlight'
import ImageExt from '@tiptap/extension-image'
import Subscript from '@tiptap/extension-subscript'
import Superscript from '@tiptap/extension-superscript'
import TextAlign from '@tiptap/extension-text-align'
import TaskList from '@tiptap/extension-task-list'
import TaskItem from '@tiptap/extension-task-item'
import { Table, TableRow, TableHeader, TableCell } from '@tiptap/extension-table'
import Placeholder from '@tiptap/extension-placeholder'
import {
  Brain, Star, Clock3, History, X, Plus, Moon, Trash2, RotateCcw, PenLine, House, Files, Search, FolderOpen, FileText, ChevronDown,
  Copy, Scissors, ClipboardPaste, TextSelect, Bold, Italic, Highlighter, RemoveFormatting, Sparkles, Download, ZoomIn, ZoomOut, Maximize2, BookOpen, Wand2, FileType
} from 'lucide-vue-next'
import EditorToolbar from './EditorToolbar.vue'
import NoteInkLayer from './NoteInkLayer.vue'
import HomeDashboard from './HomeDashboard.vue'
import TimeView from './TimeView.vue'
import MistakeBook from './MistakeBook.vue'
import ReviewOverview from './ReviewOverview.vue'
import CapturesView from './CapturesView.vue'
import DocumentStudio from './DocumentStudio.vue'
import { studyNodes } from '../editor/extensions.js'
import { MathInput } from '../editor/mathInput.js'
import { fetchChemSegments, buildSmartNodes } from '../editor/mathActions.js'
import { filterSlash } from '../editor/slashCommands.js'
import { containsMathSyntax, countRichTransforms } from '../lib/mathtext.js'
import { imeEnter, imeBlur } from '../lib/ime.js'
import {
  state, current, activeNotes, trashedNotes, showEditor, isTrashed, loadHistory, restoreNote, purgeNote, toggleFavorite, filterTag,
  removeTagFromCurrent, addTagToCurrent, updateCurrentMeta, flushSave, onDocUpdate, registerEditor, newNote, setView, clearFilters,
  setMode, selectNote, toast, subjectList, subjectColors, stopNoteInk, openStudyTabModal, setNoteZoom, openDocument,
  copyText, readClipboardText, openImagePreview, runAi, toggleRight, enrichCurrentNote, exportCurrentMd, confirmDialog,
  backfillCurrentNote, exportCurrentPlainText
} from '../store.js'
import { normalizeDocDeep, card, isPlaceholderText } from '../lib/doc.js'
import { call, assetUrl } from '../lib/bridge.js'
import { loadMemory, saveMemory } from '../lib/memory.js'
import { openContextMenu, selectedTextAt, editableTargetAt, editableSelection, insertIntoEditable, deleteEditableSelection, selectAllEditable } from '../lib/contextMenu.js'

const EMPTY_DOC = { type: 'doc', content: [{ type: 'paragraph' }] }
const scrollEl = ref(null)
const titleEl = ref(null)
const tagDraft = ref('')
let loading = false
let fileSeq = 0
let loadedNoteId = ''
let noteScrollTimer = null
let pendingNoteScrollId = ''
let pendingNoteScrollTop = 0
let noteRestoreTimer = null
let noteRestoreToken = 0
let noteRestore = { active: false, id: '', target: 0, applied: 0 }
function flushNoteScrollMemory() {
  if (noteScrollTimer) { clearTimeout(noteScrollTimer); noteScrollTimer = null }
  if (!pendingNoteScrollId) return
  saveMemory('note_scroll:' + pendingNoteScrollId, pendingNoteScrollTop)
  pendingNoteScrollId = ''
}
function cancelNoteRestore() {
  noteRestoreToken++
  noteRestore.active = false
  if (noteRestoreTimer) { clearTimeout(noteRestoreTimer); noteRestoreTimer = null }
}
function scrollEditorInstant(top) {
  const el = scrollEl.value
  if (!el) return
  const y = Math.max(0, Math.round(Number(top) || 0))
  try { el.scrollTo({ top: y, behavior: 'instant' }) } catch (e) { el.scrollTop = y }
}
// 笔记里的图片 / 公式加载后高度会变，首次设置可能被浏览器夹紧；短暂重试直到到达目标位置，用户滚动则立刻停止
function restoreNoteScroll(id, top) {
  cancelNoteRestore()
  const token = ++noteRestoreToken
  noteRestore = { active: true, id, target: Math.max(0, Math.round(Number(top) || 0)), applied: 0 }
  if (!id) { noteRestore.active = false; return }
  const applyNow = () => {
    if (token !== noteRestoreToken || loadedNoteId !== id || !scrollEl.value) return false
    scrollEditorInstant(noteRestore.target)
    noteRestore.applied = scrollEl.value.scrollTop
    return true
  }
  applyNow()
  let tries = 0
  const schedule = () => {
    if (token !== noteRestoreToken) return
    noteRestoreTimer = setTimeout(() => {
      noteRestoreTimer = null
      if (token !== noteRestoreToken || loadedNoteId !== id || !scrollEl.value) return
      const el = scrollEl.value
      if (Math.abs(el.scrollTop - noteRestore.applied) > 8) { cancelNoteRestore(); return }
      const max = Math.max(0, el.scrollHeight - el.clientHeight)
      const desired = Math.min(noteRestore.target, max)
      if (Math.abs(el.scrollTop - desired) > 2 && (noteRestore.target <= max || el.scrollTop < max - 2)) {
        scrollEditorInstant(noteRestore.target)
        noteRestore.applied = el.scrollTop
      }
      if (++tries < 7) schedule()
      else noteRestore.active = false
    }, tries < 2 ? 70 : 180)
  }
  schedule()
}

const subjectColor = computed(() => subjectColors.value[current.value?.subject] || subjectColors.value['其他'] || '#b4a1ff')
const pageZoom = computed(() => Math.max(0.65, Math.min(1.8, Number(state.ui.noteZoom) || 1)))
// ---------- V11.1.0 笔记右键菜单 ----------
function explainSelection(sel) {
  const text = String(sel || '').trim()
  if (!text) { toast('没有选中的文字', 'info'); return }
  toggleRight(true)
  const title = current.value ? (current.value.title || '当前笔记') : '当前笔记'
  runAi('followup', {
    selection: text,
    question: `请解释我在笔记《${title}》中选中的这段内容：先用一句话说清结论，再分点说明原理、推导过程与易错提醒。`
  })
}
function openFieldEditMenu(e, el) {
  const sel = editableSelection(el)
  openContextMenu(e, {
    title: '输入框编辑', subtitle: '剪切、复制、粘贴与全选', icon: Copy, tone: 'blue',
    items: [
      { group: '文本编辑' },
      { label: '剪切', icon: Scissors, shortcut: 'Ctrl+X', disabled: !sel, action: async () => { const ok = await copyText(sel, { silent: true }); if (ok) deleteEditableSelection(el) } },
      { label: '复制', icon: Copy, shortcut: 'Ctrl+C', disabled: !sel, action: () => copyText(sel, { message: '已复制文字' }) },
      { label: '粘贴', desc: '从剪贴板粘贴到光标位置', icon: ClipboardPaste, shortcut: 'Ctrl+V', action: async () => { const t = await readClipboardText(); if (!t) { toast('剪贴板中没有可粘贴的文字', 'info'); return } insertIntoEditable(el, t) } },
      { label: '全选文本', icon: TextSelect, shortcut: 'Ctrl+A', action: () => selectAllEditable(el) },
      { sep: true },
      { label: '用星月助手解释选中内容', icon: Sparkles, disabled: !sel, action: () => explainSelection(sel) }
    ]
  })
}
function runFormat(fn) {
  const e = editor.value
  if (!e || isTrashed.value) return
  try { fn(e.chain().focus()).run() } catch (err) { console.warn('格式操作失败', err) }
}
function onEditorContextMenu(e) {
  const target = e.target && e.target.nodeType === 1 ? e.target : (e.target ? e.target.parentElement : null)
  if (!current.value) return
  // 标题、标签等原生输入框：提供剪切/复制/粘贴/全选
  const nativeEd = editableTargetAt(target)
  if (nativeEd && !(nativeEd.classList && nativeEd.classList.contains('ProseMirror'))) {
    openFieldEditMenu(e, nativeEd)
    return
  }
  const ed = editor.value
  let sel = selectedTextAt(target)
  if (!sel && ed && target && target.closest && target.closest('.ProseMirror')) {
    try {
      const { from, to } = ed.state.selection
      if (from !== to) sel = ed.state.doc.textBetween(from, to, '\n')
    } catch (err) {}
  }
  const items = []
  const img = target && target.closest ? target.closest('img') : null
  if (img) {
    const src = String(img.currentSrc || img.src || '')
    const m = src.match(/media\.studymoon\.local\/(.+)$/)
    if (m) {
      items.push({ group: '图片' })
      items.push({ label: '查看大图', desc: '在灯箱中缩放查看图片', icon: FileText, action: () => openImagePreview({ title: img.alt || '笔记图片', images: [{ rel: decodeURIComponent(m[1].split('?')[0]), caption: img.alt || '原图' }] }) })
      items.push({ sep: true })
    }
  }
  if (sel && sel.trim()) {
    items.push({ group: '选中文字 · ' + (sel.trim().length > 20 ? sel.trim().slice(0, 20) + '…' : sel.trim()) })
    items.push({ label: '复制选中内容', desc: '复制高亮文字', icon: Copy, shortcut: 'Ctrl+C', action: () => copyText(sel, { message: '已复制选中内容' }) })
    items.push({ label: '用星月助手解释', desc: '发送到右侧 AI 讲解这段内容', icon: Sparkles, action: () => explainSelection(sel) })
    items.push({ sep: true })
  }
  if (ed && !isTrashed.value) {
    items.push({ group: '文字格式' })
    items.push({ label: '加粗', desc: sel ? '加粗选中的文字' : '切换后续输入加粗', icon: Bold, shortcut: 'Ctrl+B', checked: !!ed.isActive('bold'), action: () => runFormat(c => c.toggleBold()) })
    items.push({ label: '斜体', desc: sel ? '斜体显示选中的文字' : '切换斜体', icon: Italic, shortcut: 'Ctrl+I', checked: !!ed.isActive('italic'), action: () => runFormat(c => c.toggleItalic()) })
    items.push({ label: '高亮', desc: sel ? '为选中文字添加高亮底色' : '切换输入高亮', icon: Highlighter, shortcut: 'Ctrl+Shift+H', checked: !!ed.isActive('highlight'), action: () => runFormat(c => c.toggleHighlight()) })
    items.push({ label: '清除所选格式', desc: '去掉加粗、斜体、高亮等行内格式', icon: RemoveFormatting, disabled: !sel, action: () => runFormat(c => c.unsetAllMarks()) })
    if (sel) {
      items.push({ label: '删除选中文字', desc: '删除当前高亮内容', icon: Scissors, shortcut: 'Delete', danger: true, action: () => { try { ed.chain().focus().deleteSelection().run() } catch (err) {} } })
    }
    items.push({ sep: true })
  }
  items.push({ group: '当前笔记' })
  items.push({ label: current.value.favorite ? '取消收藏' : '加入收藏', desc: current.value.favorite ? '从收藏夹移除当前笔记' : '收藏当前笔记，稍后快速找到', icon: Star, checked: !!current.value.favorite, action: () => toggleFavorite(current.value.id) })
  if (current.value.sourceDocId) items.push({ label: '回到资料原文', desc: '打开原资料对应位置', icon: BookOpen, action: () => openDocument(current.value.sourceDocId, { blockId: current.value.sourceBlockId, page: current.value.sourcePage }) })
  items.push({ label: 'AI 整理当前笔记', desc: '按当前笔记内容重新生成学习卡片', icon: Sparkles, disabled: isTrashed.value, action: () => enrichCurrentNote() })
  items.push({ label: '复制笔记纯文本', desc: '复制当前笔记全部文字内容', icon: Copy, action: () => copyText(current.value.plain || '', { message: '已复制笔记纯文本' }) })
  items.push({ label: '导出 Markdown', desc: '导出当前笔记为 .md 文件', icon: Download, action: () => exportCurrentMd() })
  items.push({ label: '另存为纯文本', desc: '把当前笔记正文导出为 .txt 文件', icon: FileType, action: () => exportCurrentPlainText() })
  items.push({ label: '回填缺失结构', desc: '按正文重新分析并补齐标题 / 学科 / 知识点（不覆盖手填字段）', icon: Wand2, disabled: isTrashed.value, action: () => backfillCurrentNote() })
  items.push({ label: '历史版本', desc: '查看并恢复之前的编辑版本', icon: History, action: () => openHistory() })
  items.push({ sep: true })
  items.push({ group: '笔记视图 · 缩放 ' + Math.round(pageZoom.value * 100) + '%' })
  items.push({ label: '专注模式', desc: '隐藏侧栏，专注当前笔记', icon: Maximize2, checked: state.ui.mode === 'focus', action: () => setMode(state.ui.mode === 'focus' ? 'normal' : 'focus') })
  items.push({ label: '复习模式', desc: '自动隐藏重点、易错与答案，点击揭晓', icon: Brain, checked: state.ui.mode === 'review', action: () => setMode(state.ui.mode === 'review' ? 'normal' : 'review') })
  items.push({ label: '放大页面', icon: ZoomIn, action: () => setNoteZoom(pageZoom.value + 0.1) })
  items.push({ label: '缩小页面', icon: ZoomOut, action: () => setNoteZoom(pageZoom.value - 0.1) })
  items.push({ label: '重置页面缩放', desc: '恢复 100% 页面显示', icon: RotateCcw, action: () => setNoteZoom(1) })
  openContextMenu(e, {
    title: current.value.title || '未命名笔记',
    subtitle: (current.value.subject || '其他') + ' · ' + (current.value.contentType === 'knowledge' ? '知识点' : '题目') + (isTrashed.value ? ' · 回收站（只读）' : ''),
    icon: FileText, tone: 'violet', width: 312, items
  })
}

const storedInkHeight = computed(() => {
  const ink = current.value && current.value.ink
  const h = ink && ink.version === 2 ? Number(ink.height || 0) : (ink && ink.height ? Number(ink.height) || 0 : 0)
  return h > 0 ? Math.round(h) : 0
})
// 页面固定 920px 逻辑宽度 + CSS zoom：缩放/改窗口宽度不重排文字，手绘坐标始终与内容同位；手绘时向下扩展可绘制空白区
const docStyle = computed(() => {
  const z = pageZoom.value
  let minH = storedInkHeight.value ? Math.max(760, storedInkHeight.value + 40) : 0
  if (state.noteInk.active) minH = Math.max(1800, Math.round(860 / z + 620), storedInkHeight.value + 200)
  const st = { zoom: String(z) }
  if (minH) st.minHeight = Math.round(minH) + 'px'
  return st
})
function onScrollWheel(e) {
  if (!e.ctrlKey) return
  e.preventDefault()
  const cur = pageZoom.value
  setNoteZoom(cur * (e.deltaY < 0 ? 1.08 : 0.93))
}
const emptyInfo = computed(() => {
  const v = state.nav.view
  if (v === 'trash') return { icon: Trash2, title: trashedNotes.value.length ? '选择一篇回收站笔记' : '回收站是空的', desc: trashedNotes.value.length ? '从左侧列表中点击一篇笔记即可预览、恢复或彻底删除。' : '删除的笔记会在这里保留 30 天，期间随时可以恢复。', clear: false }
  if (v === 'favorites') return { icon: Star, title: activeNotes.value.some(n => n.favorite) ? '选择一篇收藏笔记' : '还没有收藏的笔记', desc: '在笔记右上角点击星标，把最重要的内容收藏到这里，方便随时回顾。', clear: false }
  if (state.nav.search || state.nav.subject || state.nav.folderId || state.nav.tag) return { icon: Search, title: '没有符合条件的笔记', desc: '换个关键词，或者清除筛选条件看看全部笔记。', clear: true }
  return { icon: Moon, title: '开始今天的星月笔记', desc: '选中左侧任意一篇笔记开始阅读，或者新建一篇笔记，用 / 唤出公式、化学式、画板与知识卡片。', clear: false }
})

// ---------- editor ----------
function insertImageFile(file) {
  if (!file) return
  const okType = /^image\//.test(file.type || '')
  if (!okType) { toast('仅支持粘贴或拖入图片文件', 'info'); return }
  const reader = new FileReader()
  reader.onload = async () => {
    try {
      const ext = file.type === 'image/jpeg' ? '.jpg' : file.type === 'image/webp' ? '.webp' : file.type === 'image/gif' ? '.gif' : '.png'
      const res = await call('saveDataUrl', { dataUrl: reader.result, ext }, 60000)
      if (res && res.rel && editor.value) {
        editor.value.chain().focus().insertContent({ type: 'image', attrs: { src: assetUrl(res.rel), alt: file.name || '图片' } }).run()
        toast('图片已插入当前笔记', 'success')
      }
    } catch (e) { toast('保存图片失败：' + (e.message || e), 'error') }
  }
  reader.readAsDataURL(file)
}

// 粘贴文本时自动识别公式 / 化学式 / 上下标（异步调用 M2 化学解析，失败走本地回退）
async function insertSmartPastedText(text) {
  const e = editor.value
  if (!e) return
  try {
    const chem = await fetchChemSegments(text)
    const nodes = buildSmartNodes(text, chem, /\n/.test(text))
    if (!nodes || !nodes.length) { e.chain().focus().insertContent(text).run(); return }
    e.chain().focus().insertContent(nodes).run()
    const st = countRichTransforms(nodes)
    if (st.formulas || st.scripts) toast(`已识别粘贴内容：${st.formulas} 个公式、${st.scripts} 处上下标`, 'success')
  } catch (err) {
    e.chain().focus().insertContent(text).run()
  }
}

const editor = useEditor({
  content: current.value?.doc || EMPTY_DOC,
  editable: !!current.value && !current.value.deletedAt,
  extensions: [
    StarterKit.configure({
      heading: { levels: [1, 2, 3] },
      link: { openOnClick: false, autolink: true, linkOnPaste: true }
    }),
    Highlight.configure({ multicolor: false }),
    ImageExt.configure({ inline: false, allowBase64: true }),
    Subscript, Superscript,
    MathInput,
    TextAlign.configure({ types: ['heading', 'paragraph'] }),
    TaskList, TaskItem.configure({ nested: true }),
    Table.configure({ resizable: true }),
    TableRow, TableHeader, TableCell,
    Placeholder.configure({ placeholder: '从这里开始记录：直接输入 $...$、\\(...\\)、\\ce{...}，或 x^2、H_2O 自动渲染；输入 / 唤出公式、画板、重点卡片…', showOnlyWhenEditable: true }),
    ...studyNodes
  ],
  editorProps: {
    attributes: { class: 'tiptap-doc', spellcheck: 'false', autocomplete: 'off' },
    handlePaste(view, event) {
      const data = event.clipboardData
      if (!data) return false
      const items = Array.from(data.items || [])
      const img = items.find(it => (it.type || '').startsWith('image/'))
      if (img) {
        const file = img.getAsFile()
        if (file) { event.preventDefault(); insertImageFile(file); return true }
      }
      const plain = data.getData('text/plain') || ''
      if (plain && containsMathSyntax(plain)) {
        event.preventDefault()
        insertSmartPastedText(plain)
        return true
      }
      return false
    },
    handleDrop(view, event, slice, moved) {
      if (moved) return false
      const files = Array.from((event.dataTransfer && event.dataTransfer.files) || []).filter(f => (f.type || '').startsWith('image/'))
      if (files.length) { event.preventDefault(); files.slice(0, 4).forEach(insertImageFile); return true }
      return false
    }
  },
  onUpdate({ editor: ed }) {
    if (loading) return
    onDocUpdate(ed.getJSON())
    checkSlash()
  },
  onSelectionUpdate() { checkSlash() }
})

function cardIsPristine(node) {
  if (!node) return true
  const text = node.textBetween ? node.textBetween(0, node.content.size, '\n', ' ') : (node.textContent || '')
  const compact = String(text).replace(/\s+/g, ' ').trim()
  if (!compact) return true
  if (isPlaceholderText(compact)) return true
  const lines = String(text).split('\n').map(s => s.trim()).filter(Boolean)
  if (!lines.length) return true
  return lines.every(l =>
    /^#[^\s#]+(?:\s+#[^\s#]+)*$/.test(l) ||
    /^回顾与「.+」相关的定义、条件和典型例题[。.]?$/.test(l) ||
    /^在这里整理核心知识点/.test(l) ||
    /^记录容易混淆的概念/.test(l) ||
    /^合上笔记，尝试用自己的话复述/.test(l) ||
    /^参考答案可在整理后补充/.test(l) ||
    /^整理后补充与本题相关的概念/.test(l) ||
    /^AI 未返回核心知识点/.test(l) ||
    /^点击工具栏「AI 整理」，将按你的功能要求生成/.test(l) ||
    /^截图已保存/.test(l) ||
    /^旧版笔记图片已保留/.test(l)
  )
}
function toSchemaNodes(e, nodes) {
  const out = []
  for (const n of (nodes || [])) {
    try { out.push(e.schema.nodeFromJSON(normalizeDocDeep(n))) } catch (err) { console.warn('迁移节点失败', err) }
  }
  return out
}

registerEditor({
  getEditor: () => editor.value,
  getSelectionText: () => {
    const e = editor.value; if (!e) return ''
    const { from, to } = e.state.selection
    return from === to ? '' : e.state.doc.textBetween(from, to, '\n')
  },
  appendNodes: (nodes) => {
    const e = editor.value; if (!e) return false
    e.chain().focus('end').insertContent(nodes).run()
    setTimeout(() => { if (scrollEl.value) scrollEl.value.scrollTo({ top: scrollEl.value.scrollHeight, behavior: 'smooth' }) }, 60)
    return true
  },
  insertNodesAtSelection: (nodes) => {
    const e = editor.value; if (!e) return false
    e.chain().focus().insertContent(nodes).run(); return true
  },
  // V11.0.1：在当前笔记末尾插入一张新的自定义选项卡（卡片）
  insertStudyCard: (nodeJson) => {
    const e = editor.value; if (!e) return false
    const schemaNodes = toSchemaNodes(e, [nodeJson])
    if (!schemaNodes.length) return false
    try {
      const pos = e.state.doc.content.size
      e.view.dispatch(e.state.tr.insert(pos, schemaNodes[0]))
      setTimeout(() => { if (scrollEl.value) scrollEl.value.scrollTo({ top: scrollEl.value.scrollHeight, behavior: 'smooth' }) }, 80)
      return true
    } catch (err) { console.warn('插入选项卡失败', err); return false }
  },
  // V10.9.1：把右侧 AI 回答直接迁移到当前笔记的「解析 / 关联知识 / 核心知识点 / 易错提醒 / 自测」卡片
  migrateToCard: (target, nodes) => {
    const e = editor.value
    if (!e || !target) return { ok: false }
    const converted = toSchemaNodes(e, nodes)
    if (!converted.length) return { ok: false }
    const wantKind = target.cardKind || target.key
    let found = null
    e.state.doc.descendants((node, pos) => {
      if (found || node.type.name !== 'studyCard') return
      const nk = node.attrs && node.attrs.kind
      if (target.key === 'analysis') {
        if (nk === 'ai' && /解析/.test(String((node.attrs && node.attrs.title) || ''))) found = { node, pos }
      } else if (nk === wantKind) {
        found = { node, pos }
      }
    })
    try {
      if (found) {
        const pos = found.pos, node = found.node
        const replace = target.key === 'analysis' || cardIsPristine(node)
        if (replace) {
          e.view.dispatch(e.state.tr.replaceWith(pos + 1, pos + node.nodeSize - 1, converted))
          return { ok: true, updated: true, replaced: true, created: false }
        }
        const sep = e.schema.nodes.horizontalRule ? [e.schema.nodes.horizontalRule.create()] : []
        e.view.dispatch(e.state.tr.insert(pos + node.nodeSize - 1, sep.concat(converted)))
        return { ok: true, updated: true, replaced: false, created: false }
      }
      const cardJson = card(wantKind, target.title || target.label || 'AI 解析', nodes, { badge: target.badge || 'AI 生成' })
      const schemaNodes = toSchemaNodes(e, [cardJson])
      if (!schemaNodes.length) return { ok: false }
      let insertPos = null
      if (target.key === 'analysis') {
        e.state.doc.descendants((node, pos) => {
          if (insertPos != null) return
          if (node.type.name === 'studyCard' && node.attrs && node.attrs.kind === 'question') insertPos = pos + node.nodeSize
        })
      }
      const pos = insertPos != null ? insertPos : e.state.doc.content.size
      e.view.dispatch(e.state.tr.insert(pos, schemaNodes[0]))
      return { ok: true, updated: false, replaced: false, created: true }
    } catch (err) { return { ok: false, error: err && err.message ? err.message : String(err) } }
  },
  setDoc: (doc) => {
    const e = editor.value; if (!e) return
    e.commands.setContent(normalizeDocDeep(doc), { emitUpdate: true })
  }
})

function loadFromCurrent() {
  const e = editor.value; if (!e) return
  const n = current.value
  const targetId = n ? n.id : ''
  const sameNote = !!targetId && targetId === loadedNoteId && !!scrollEl.value
  const keepTop = scrollEl.value ? scrollEl.value.scrollTop : 0
  loading = true
  try {
    e.commands.setContent(n && n.doc ? normalizeDocDeep(n.doc) : EMPTY_DOC, { emitUpdate: false })
    e.setEditable(!!n && !n.deletedAt && !state.noteInk.active)
  } catch (err) { console.error('加载笔记失败', err) }
  slash.open = false
  nextTick(() => {
    loading = false
    autoGrowTitle()
    if (!scrollEl.value) return
    if (sameNote) {
      if (noteRestore.active && noteRestore.id === targetId) restoreNoteScroll(targetId, noteRestore.target)
      else { cancelNoteRestore(); scrollEditorInstant(keepTop) }
      return
    }
    loadedNoteId = targetId
    const savedTop = targetId ? Number(loadMemory('note_scroll:' + targetId, 0)) || 0 : 0
    // V11.0.9：切回某篇笔记时回到上次阅读位置，而不是每次都从顶部重新翻
    restoreNoteScroll(targetId, savedTop)
  })
}

watch(() => [state.currentId, state.notes], loadFromCurrent)
watch(() => state.docRevision, () => {
  const top = scrollEl.value ? scrollEl.value.scrollTop : 0
  loadFromCurrent()
  nextTick(() => { if (scrollEl.value) scrollEl.value.scrollTop = top })
})
watch(() => current.value && current.value.deletedAt, (d) => { if (d && state.noteInk.active) stopNoteInk(); if (editor.value) editor.value.setEditable(!d && !!current.value && !state.noteInk.active) })
// V11.0：进入手绘模式时锁定正文编辑，退出后恢复
watch(() => state.noteInk.active, (on) => {
  const e = editor.value
  if (!e) return
  const n = current.value
  if (on) e.setEditable(false)
  else e.setEditable(!!n && !n.deletedAt)
})
watch(() => state.currentId, (id, old) => {
  if (id !== old) { flushNoteScrollMemory(); cancelNoteRestore() }
  if (state.noteInk.active && id !== old) stopNoteInk()
})

// 进入收藏 / 回收站时自动选中第一篇可用笔记
watch(() => state.nav.view, (v) => {
  if (v === 'favorites' && (!current.value || !current.value.favorite)) {
    const f = activeNotes.value.find(n => n.favorite); if (f) selectNote(f.id)
  } else if (v === 'trash' && (!current.value || !current.value.deletedAt)) {
    const t = trashedNotes.value[0]; if (t) selectNote(t.id)
  } else if (['notes', 'favorites', 'trash'].includes(v) && current.value && showEditor.value) {
    // 从资料库 / 复习页切回笔记时，恢复这篇笔记上次的阅读位置
    loadedNoteId = current.value.id
    const id = current.value.id
    nextTick(() => restoreNoteScroll(id, Number(loadMemory('note_scroll:' + id, 0)) || 0))
  }
})

// ---------- title / meta ----------
function autoGrowTitle() {
  const el = titleEl.value; if (!el) return
  el.style.height = 'auto'; el.style.height = Math.min(240, Math.max(42, el.scrollHeight)) + 'px'
}
watch(() => state.titleDraft, () => nextTick(autoGrowTitle))
function onTitleInput(e) {
  updateCurrentMeta({ title: e.target.value })
  autoGrowTitle()
}
function onTitleBlur() { flushSave() }
function onSubjectChange(e) { updateCurrentMeta({ subject: e.target.value }, true) }
// V11.0：手动切换“题目 / 知识点”，同步更新原始卡片标题与 AI 归类约束
function setContentKind(kind) {
  const n = current.value
  if (!n || n.deletedAt) return
  const k = kind === 'knowledge' ? 'knowledge' : 'question'
  if ((n.contentType || 'question') === k) return
  const e = editor.value
  if (e) {
    try {
      const fallbackTitle = k === 'knowledge' ? '原始知识点' : '原始题目'
      let tr = e.state.tr
      let changed = false
      e.state.doc.descendants((node, pos) => {
        if (node.type.name !== 'studyCard' || !node.attrs || node.attrs.kind !== 'question') return
        const curTitle = String(node.attrs.title || '').trim()
        // 用户已重命名的选项卡保留自定义名称；只自动切换默认标题
        const title = (curTitle && curTitle !== '原始题目' && curTitle !== '原始知识点') ? curTitle : fallbackTitle
        if (node.attrs.title === title && node.attrs.contentType === k) return
        tr = tr.setNodeMarkup(pos, undefined, { ...node.attrs, title, contentType: k })
        changed = true
      })
      if (changed) e.view.dispatch(tr)
    } catch (err) { console.warn('更新卡片类型失败', err) }
  }
  updateCurrentMeta({ contentType: k }, true)
  toast(k === 'knowledge' ? '已标记为纯知识点：AI 整理时不会硬造错题' : '已标记为题目：AI 整理会按题目处理', 'info')
}
function commitTag() {
  const t = (tagDraft.value || '').trim(); tagDraft.value = ''
  if (t) addTagToCurrent(t)
}
function prettyTime(s) {
  if (!s) return '刚刚'
  const d = new Date(String(s).replace(' ', 'T')); if (isNaN(d.getTime())) return ''
  const now = new Date()
  const pad = n => String(n).padStart(2, '0')
  const hm = pad(d.getHours()) + ':' + pad(d.getMinutes())
  const day0 = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime()
  const dd = new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime()
  if (dd === day0) return '今天 ' + hm
  if (dd === day0 - 86400000) return '昨天 ' + hm
  if (d.getFullYear() === now.getFullYear()) return (d.getMonth() + 1) + '月' + d.getDate() + '日 ' + hm
  return d.getFullYear() + '年' + (d.getMonth() + 1) + '月' + d.getDate() + '日'
}
async function openHistory() {
  if (!current.value) return
  await loadHistory()
}
async function purgeCurrent() {
  const n = current.value; if (!n) return
  const ok = await confirmDialog({ title: '彻底删除笔记', message: `彻底删除《${n.title || '未命名笔记'}》后无法恢复，确定继续吗？`, danger: true, confirmText: '彻底删除' })
  if (ok) purgeNote(n.id)
}

// ---------- slash menu ----------
const slash = reactive({ open: false, from: 0, to: 0, query: '', items: [], index: 0, left: 0, top: 0 })

function checkSlash() {
  const e = editor.value
  if (!e || loading || (current.value && current.value.deletedAt)) { slash.open = false; return }
  const sel = e.state.selection
  if (!sel.empty) { slash.open = false; return }
  const $from = sel.$from
  const parent = $from.parent
  if (!parent || parent.type.name !== 'paragraph') { slash.open = false; return }
  const before = parent.textBetween(0, $from.parentOffset, null, '\ufffc')
  const m = /(?:^|[\s\u3000])\/([^\s\/]*)$/.exec(before)
  if (!m) { slash.open = false; return }
  const q = m[1] || ''
  const items = filterSlash(q)
  if (!items.length) { slash.open = false; return }
  const from = sel.from - (1 + q.length)
  if (!slash.open || slash.from !== from) slash.index = 0
  const coords = e.view.coordsAtPos(sel.from)
  const width = 286
  const height = 384
  const left = Math.max(10, Math.min(coords.left, window.innerWidth - width - 12))
  let top = coords.bottom + 8
  if (top + height > window.innerHeight - 10) top = Math.max(10, coords.top - height - 6)
  Object.assign(slash, { open: true, from, to: sel.from, query: q, items, left, top })
}
function closeSlash() { if (slash.open) slash.open = false }
function executeSlash(item) {
  if (!item || !editor.value) return
  const e = editor.value
  const range = { from: slash.from, to: slash.to }
  slash.open = false
  e.chain().focus().deleteRange(range).run()
  try {
    const ret = item.run({ editor: e, afterInsert: () => checkSlash() })
    if (ret && typeof ret.catch === 'function') ret.catch(err => toast('命令执行失败：' + (err.message || err), 'error'))
  } catch (err) { toast('命令执行失败：' + (err.message || err), 'error') }
}
function onSlashKeydown(e) {
  if (!slash.open) return
  if (e.isComposing || e.keyCode === 229) return
  if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); slash.open = false; return }
  if (e.key === 'ArrowDown') { e.preventDefault(); e.stopPropagation(); slash.index = (slash.index + 1) % slash.items.length; scrollSlashIntoView(); return }
  if (e.key === 'ArrowUp') { e.preventDefault(); e.stopPropagation(); slash.index = (slash.index - 1 + slash.items.length) % slash.items.length; scrollSlashIntoView(); return }
  if (e.key === 'Enter' || e.key === 'Tab') { e.preventDefault(); e.stopPropagation(); executeSlash(slash.items[slash.index]); return }
}
function scrollSlashIntoView() {
  nextTick(() => { const el = document.querySelector('.slash-item.active'); if (el && el.scrollIntoView) el.scrollIntoView({ block: 'nearest' }) })
}
function onEditorScroll() {
  closeSlash()
  if (loading || !state.currentId || !scrollEl.value) return
  const top = Math.max(0, Math.round(scrollEl.value.scrollTop))
  if (noteRestore.active) {
    if (Math.abs(top - noteRestore.applied) <= 8) return
    cancelNoteRestore()
  }
  pendingNoteScrollId = state.currentId
  pendingNoteScrollTop = top
  if (noteScrollTimer) clearTimeout(noteScrollTimer)
  noteScrollTimer = setTimeout(flushNoteScrollMemory, 160)
}
function onWindowDown(e) {
  if (!slash.open) return
  const t = e.target
  if (t && t.closest && t.closest('.slash-menu')) return
  slash.open = false
}
let onWinScroll = null

onMounted(() => {
  window.addEventListener('mousedown', onWindowDown, true)
  window.addEventListener('pagehide', flushNoteScrollMemory)
  window.addEventListener('blur', flushNoteScrollMemory)
  onWinScroll = () => { if (slash.open) slash.open = false }
  window.addEventListener('scroll', onWinScroll, true)
  autoGrowTitle()
  nextTick(() => {
    if (state.nav.view === 'favorites' && current.value && !current.value.favorite) { const f = activeNotes.value.find(n => n.favorite); if (f) selectNote(f.id); return }
    if (state.nav.view === 'trash' && (!current.value || !current.value.deletedAt)) { const t = trashedNotes.value[0]; if (t) selectNote(t.id); return }
    if (current.value && showEditor.value) {
      loadedNoteId = current.value.id
      restoreNoteScroll(current.value.id, Number(loadMemory('note_scroll:' + current.value.id, 0)) || 0)
    }
  })
})
onBeforeUnmount(() => {
  flushNoteScrollMemory()
  cancelNoteRestore()
  window.removeEventListener('mousedown', onWindowDown, true)
  window.removeEventListener('pagehide', flushNoteScrollMemory)
  window.removeEventListener('blur', flushNoteScrollMemory)
  if (onWinScroll) window.removeEventListener('scroll', onWinScroll, true)
  registerEditor(null)
})
</script>

<style scoped>
.editor-pane { flex: 1; min-width: 0; display: flex; flex-direction: column; position: relative; overflow: hidden; background: transparent; }
.editor-scroll { flex: 1; overflow: auto; position: relative; scroll-behavior: smooth; }
.doc-wrap { width: 920px; max-width: none; margin: 0 auto; padding: 22px 48px 130px; position: relative; transition: background-color 180ms var(--ease); }
.doc-wrap.focus-mode { padding-top: 34px; }
.doc-wrap.ink-active { min-height: 1800px; border-radius: 18px; background-image: radial-gradient(circle, color-mix(in srgb, var(--line-strong) 52%, transparent) 1px, transparent 1.2px); background-size: 22px 22px; background-position: 10px 10px; box-shadow: inset 0 0 0 1px var(--line), 0 18px 60px rgba(0, 0, 0, .12); }
.doc-wrap.ink-active .editor-host, .doc-wrap.ink-active .title-input, .doc-wrap.ink-active .tag-row, .doc-wrap.ink-active .doc-topline, .doc-wrap.ink-active .doc-add-tab-wrap, .doc-wrap.ink-active .doc-end { pointer-events: none; user-select: none; }
.doc-wrap.ink-active .editor-host :deep(.tiptap-doc) { pointer-events: none; caret-color: transparent; }
.doc-wrap.ink-active .study-card { pointer-events: none; }

.trash-banner { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 9px 16px; background: var(--pink-soft); border-bottom: 1px solid color-mix(in srgb, var(--pink) 25%, transparent); flex-shrink: 0; flex-wrap: wrap; }
.tb-left { display: flex; align-items: center; gap: 8px; font-size: 12.5px; color: var(--text-2); }
.tb-left :deep(svg) { color: var(--pink); flex-shrink: 0; }
.tb-right { display: flex; gap: 6px; }

.review-banner { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 10px 14px; margin-bottom: 16px; border-radius: 13px; background: linear-gradient(135deg, var(--accent-soft), var(--mint-soft)); border: 1px solid var(--line-strong); }
.ai-enrich-banner { display: flex; align-items: center; gap: 11px; padding: 10px 14px; margin-bottom: 14px; border-radius: 13px; background: linear-gradient(135deg, var(--accent-soft), var(--amber-soft)); border: 1px solid var(--line-strong); position: sticky; top: 0; z-index: 6; }
.ai-enrich-banner b { display: block; font-size: 12.5px; color: var(--text); }
.ai-enrich-banner small { display: block; font-size: 11px; color: var(--muted); margin-top: 2px; line-height: 1.5; }
.aeb-spinner { width: 18px; height: 18px; border-radius: 50%; border: 2px solid color-mix(in srgb, var(--accent) 24%, transparent); border-top-color: var(--accent); animation: aeb-spin .8s linear infinite; flex-shrink: 0; }
@keyframes aeb-spin { to { transform: rotate(360deg); } }
.rb-left { display: flex; align-items: flex-start; gap: 8px; font-size: 12.5px; line-height: 1.55; color: var(--text-2); }
.rb-left :deep(svg) { color: var(--accent); flex-shrink: 0; margin-top: 2px; }
.rb-left b { color: var(--accent); }

.doc-topline { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; margin-bottom: 12px; }
.subject-pill { position: relative; display: inline-flex; align-items: center; gap: 5px; height: 26px; padding: 0 8px 0 9px; border-radius: 8px; background: color-mix(in srgb, var(--sc, #b4a1ff) 14%, transparent); color: var(--sc, #b4a1ff); font-size: 12px; font-weight: 700; }
.sp-dot { width: 6px; height: 6px; border-radius: 50%; background: var(--sc, #b4a1ff); }
.subject-pill select { appearance: none; background: transparent; border: none; color: inherit; font-weight: 700; font-size: 12px; outline: none; cursor: pointer; padding-right: 2px; font-family: inherit; }
.subject-pill select option { background: var(--card); color: var(--text); }
.content-kind { display: inline-flex; align-items: center; height: 26px; padding: 2px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); gap: 2px; }
.content-kind button { height: 20px; padding: 0 8px; border-radius: 6px; font-size: 11px; font-weight: 600; color: var(--faint); transition: all var(--t-fast); }
.content-kind button:hover:not(:disabled) { color: var(--text); }
.content-kind button.active { background: var(--accent-soft); color: var(--accent); }
.content-kind button.active:last-child { background: color-mix(in srgb, #63d7a8 16%, transparent); color: #63d7a8; }
.content-kind button:disabled { opacity: .55; cursor: not-allowed; }
.add-tab-btn { display: inline-flex; align-items: center; gap: 4px; height: 26px; padding: 0 9px; border-radius: 8px; background: var(--field); border: 1px dashed var(--line-strong); font-size: 11px; font-weight: 650; color: var(--muted); transition: all var(--t-fast); }
.add-tab-btn:hover { color: var(--accent); border-color: var(--accent); background: var(--accent-soft); }
.fav-btn { display: inline-flex; align-items: center; gap: 4px; height: 26px; padding: 0 8px; border-radius: 8px; font-size: 12px; color: var(--muted); border: 1px solid transparent; transition: all var(--t-fast); }
.fav-btn:hover { background: var(--field); color: var(--text); }
.fav-btn.on { color: var(--amber); background: var(--amber-soft); }
.doc-time { display: inline-flex; align-items: center; gap: 4px; font-size: 11.5px; color: var(--faint); }
.doc-source { font-size: 11px; color: var(--faint); padding: 2px 7px; border-radius: 6px; background: var(--field); border: 1px solid var(--line); }
.doc-hist { margin-left: auto; display: inline-flex; align-items: center; gap: 4px; height: 26px; padding: 0 8px; border-radius: 8px; font-size: 11.5px; color: var(--faint); transition: all var(--t-fast); }
.doc-hist:hover { color: var(--accent); background: var(--accent-soft); }

.title-input { display: block; width: 100%; resize: none; overflow: hidden; background: transparent; border: none; outline: none; color: var(--text); font-family: inherit; font-size: 31px; line-height: 1.32; font-weight: 800; letter-spacing: -0.02em; padding: 0; margin: 0 0 10px; min-height: 42px; }
.title-input::placeholder { color: var(--faint); opacity: .65; }
.doc-wrap.focus-mode .title-input { font-size: 35px; }

.tag-row { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; margin-bottom: 8px; }
.doc-tag { display: inline-flex; align-items: center; gap: 3px; height: 24px; padding: 0 7px 0 9px; border-radius: 7px; background: var(--accent-softer); border: 1px solid var(--line); color: var(--muted); font-size: 11.5px; cursor: pointer; transition: all var(--t-fast); }
.doc-tag:hover { color: var(--accent); border-color: var(--line-strong); }
.doc-tag button { display: inline-flex; align-items: center; justify-content: center; width: 16px; height: 16px; border-radius: 4px; color: var(--faint); }
.doc-tag button:hover { background: var(--pink-soft); color: var(--danger); }
.tag-add { display: inline-flex; align-items: center; gap: 2px; height: 24px; padding: 0 6px; border-radius: 7px; border: 1px dashed var(--line-strong); color: var(--faint); transition: border-color var(--t-fast), color var(--t-fast); }
.tag-add:focus-within { border-color: var(--accent); color: var(--accent); }
.tag-add input { width: 52px; background: transparent; border: none; outline: none; font-size: 11.5px; color: var(--text); font-family: inherit; }
.tag-add input::placeholder { color: var(--faint); }
.doc-words { margin-left: auto; font-size: 11.5px; color: var(--faint); }
.doc-words span { font-variant-numeric: tabular-nums; }

.editor-host { position: relative; margin-top: 6px; }

.doc-end { display: flex; align-items: center; gap: 12px; margin-top: 46px; padding: 0 4px; color: var(--faint); user-select: none; }
.doc-add-tab-wrap { margin-top: 26px; display: flex; justify-content: center; }
.doc-add-tab { display: flex; align-items: center; gap: 11px; width: 100%; padding: 12px 16px; border-radius: 15px; border: 1.5px dashed var(--line-strong); background: color-mix(in srgb, var(--field) 70%, transparent); color: var(--muted); text-align: left; transition: all var(--t-fast); }
.doc-add-tab:hover { border-color: var(--accent); background: var(--accent-soft); color: var(--text); box-shadow: 0 6px 20px rgba(0, 0, 0, .12); }
.dat-ico { width: 34px; height: 34px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: var(--accent-soft); color: var(--accent); }
.dat-text { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
.dat-text b { font-size: 13px; font-weight: 750; color: var(--text); }
.dat-text small { font-size: 11px; line-height: 1.5; color: var(--faint); }
.doc-add-tab:hover .dat-text b { color: var(--accent); }
.de-line { flex: 1; height: 1px; background: linear-gradient(90deg, transparent, var(--line)); }
.de-line:last-child { background: linear-gradient(90deg, var(--line), transparent); }
.de-text { display: inline-flex; align-items: center; gap: 5px; font-size: 11px; letter-spacing: .03em; white-space: nowrap; }

/* ---------- ProseMirror typography ---------- */
.editor-host :deep(.tiptap-doc) { outline: none; min-height: 320px; font-size: 15.5px; line-height: 1.85; color: var(--text-2); word-break: break-word; caret-color: var(--accent); padding-bottom: 8px; }
.editor-host :deep(.tiptap-doc > :first-child) { margin-top: 4px; }
.editor-host :deep(.tiptap-doc p) { margin: 9px 0; }
.editor-host :deep(.tiptap-doc p.is-editor-empty:first-child::before) { content: attr(data-placeholder); float: left; height: 0; pointer-events: none; color: var(--faint); opacity: .78; }
.editor-host :deep(.tiptap-doc h1) { font-size: 26px; line-height: 1.35; font-weight: 800; color: var(--text); margin: 26px 0 10px; letter-spacing: -0.015em; }
.editor-host :deep(.tiptap-doc h2) { font-size: 21px; line-height: 1.4; font-weight: 750; color: var(--text); margin: 22px 0 8px; }
.editor-host :deep(.tiptap-doc h3) { font-size: 17.5px; line-height: 1.45; font-weight: 700; color: var(--text); margin: 18px 0 6px; }
.editor-host :deep(.tiptap-doc strong) { color: var(--text); font-weight: 700; }
.editor-host :deep(.tiptap-doc em) { color: var(--accent); font-style: normal; }
.editor-host :deep(.tiptap-doc u) { text-decoration-color: var(--accent); text-underline-offset: 3px; }
.editor-host :deep(.tiptap-doc s) { color: var(--faint); }
.editor-host :deep(.tiptap-doc mark) { background: rgba(255, 209, 139, .32); color: inherit; border-radius: 4px; padding: 0 3px; }
.editor-host :deep(.tiptap-doc code) { font-family: 'Cascadia Code', 'JetBrains Mono', Consolas, monospace; font-size: .88em; color: var(--accent); background: var(--accent-softer); border: 1px solid var(--line); border-radius: 5px; padding: 1px 5px; }
.editor-host :deep(.tiptap-doc pre) { margin: 12px 0; padding: 14px 16px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); overflow-x: auto; }
.editor-host :deep(.tiptap-doc pre code) { background: transparent; border: none; padding: 0; color: var(--text-2); font-size: 13px; line-height: 1.65; }
.editor-host :deep(.tiptap-doc blockquote) { margin: 12px 0; padding: 9px 16px; border-left: 3px solid var(--accent); background: var(--accent-softer); border-radius: 0 10px 10px 0; color: var(--muted); }
.editor-host :deep(.tiptap-doc a) { color: var(--accent); text-decoration: underline; text-decoration-color: var(--accent-soft); text-underline-offset: 3px; }
.editor-host :deep(.tiptap-doc hr) { border: none; height: 1px; margin: 22px 0; background: linear-gradient(90deg, transparent, var(--line-strong), transparent); }
.editor-host :deep(.tiptap-doc ul), .editor-host :deep(.tiptap-doc ol) { margin: 9px 0; padding-left: 24px; }
.editor-host :deep(.tiptap-doc li) { margin: 4px 0; }
.editor-host :deep(.tiptap-doc li p) { margin: 2px 0; }
.editor-host :deep(.tiptap-doc li::marker) { color: var(--accent); }
.editor-host :deep(.tiptap-doc ul[data-type="taskList"]) { list-style: none; padding-left: 4px; }
.editor-host :deep(.tiptap-doc ul[data-type="taskList"] li) { display: flex; align-items: flex-start; gap: 8px; }
.editor-host :deep(.tiptap-doc ul[data-type="taskList"] li > label) { flex-shrink: 0; margin-top: 5px; user-select: none; }
.editor-host :deep(.tiptap-doc ul[data-type="taskList"] input[type="checkbox"]) { width: 15px; height: 15px; accent-color: var(--accent); cursor: pointer; }
.editor-host :deep(.tiptap-doc ul[data-type="taskList"] li > div) { flex: 1; min-width: 0; }
.editor-host :deep(.tiptap-doc img) { display: block; max-width: 100%; height: auto; margin: 12px 0; border-radius: 12px; border: 1px solid var(--line); }
.editor-host :deep(.tiptap-doc img.ProseMirror-selectednode) { outline: 2px solid var(--accent); outline-offset: 2px; }
.editor-host :deep(.tiptap-doc .tableWrapper) { overflow-x: auto; margin: 14px 0; padding: 2px; }
.editor-host :deep(.tiptap-doc table) { width: 100%; table-layout: fixed; border-collapse: separate; border-spacing: 0; border-radius: 12px; overflow: hidden; border: 1px solid var(--line-strong); margin: 0; }
.editor-host :deep(.tiptap-doc th), .editor-host :deep(.tiptap-doc td) { position: relative; min-width: 60px; padding: 8px 12px; border-right: 1px solid var(--line); border-bottom: 1px solid var(--line); vertical-align: top; text-align: left; font-size: 13.5px; line-height: 1.65; }
.editor-host :deep(.tiptap-doc th) { background: var(--field); color: var(--text); font-weight: 700; }
.editor-host :deep(.tiptap-doc td) { background: color-mix(in srgb, var(--card) 55%, transparent); }
.editor-host :deep(.tiptap-doc tr:last-child td), .editor-host :deep(.tiptap-doc tr:last-child th) { border-bottom: none; }
.editor-host :deep(.tiptap-doc th:last-child), .editor-host :deep(.tiptap-doc td:last-child) { border-right: none; }
.editor-host :deep(.tiptap-doc th p), .editor-host :deep(.tiptap-doc td p) { margin: 0; }
.editor-host :deep(.tiptap-doc .selectedCell::after) { content: ''; position: absolute; inset: 0; background: var(--accent-soft); pointer-events: none; }
.editor-host :deep(.tiptap-doc .column-resize-handle) { position: absolute; right: -2px; top: 0; bottom: 0; width: 4px; background: var(--accent); pointer-events: none; border-radius: 2px; }
.editor-host :deep(.tiptap-doc.resize-cursor) { cursor: col-resize; }
.editor-host :deep(.tiptap-doc .ProseMirror-gapcursor::after) { border-top-color: var(--accent); }
.editor-host :deep(.tiptap-doc .ProseMirror-selectednode) { outline: none; }
.editor-host :deep(.tiptap-doc ::selection) { background: var(--accent-soft); }
.editor-host :deep(.tiptap-doc .katex) { color: var(--text); }
.editor-host :deep(.tiptap-doc .katex-display) { margin: 0; overflow-x: auto; overflow-y: hidden; padding: 2px 0; }

/* ---------- empty state ---------- */
.empty-state { flex: 1; display: flex; flex-direction: column; align-items: center; justify-content: center; text-align: center; padding: 40px; position: relative; overflow: hidden; }
.empty-glow { position: absolute; width: 420px; height: 420px; border-radius: 50%; background: radial-gradient(circle, var(--accent-soft), transparent 68%); filter: blur(10px); pointer-events: none; }
.empty-icon { position: relative; width: 68px; height: 68px; border-radius: 22px; display: flex; align-items: center; justify-content: center; color: var(--accent); background: linear-gradient(145deg, var(--card), var(--card-2)); border: 1px solid var(--line-strong); box-shadow: var(--shadow); margin-bottom: 18px; }
.empty-state h2 { position: relative; margin: 0 0 8px; font-size: 20px; color: var(--text); font-weight: 750; }
.empty-state p { position: relative; margin: 0 0 20px; max-width: 440px; font-size: 13.5px; line-height: 1.75; color: var(--muted); }
.empty-actions { position: relative; display: flex; gap: 8px; flex-wrap: wrap; justify-content: center; }

/* ---------- slash menu ---------- */
.slash-menu { position: fixed; z-index: 300; width: 286px; background: var(--card); border: 1px solid var(--line-strong); border-radius: 15px; box-shadow: var(--shadow-lg); overflow: hidden; transform-origin: top left; }
.slash-head { display: flex; align-items: center; gap: 7px; padding: 9px 11px 8px; border-bottom: 1px solid var(--line); }
.slash-badge { width: 21px; height: 21px; border-radius: 6px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); font-weight: 800; font-size: 12px; }
.slash-query { font-size: 12.5px; font-weight: 700; color: var(--text); }
.slash-count { margin-left: auto; font-size: 10.5px; color: var(--faint); }
.slash-list { max-height: 292px; overflow-y: auto; padding: 5px; }
.slash-group { font-size: 10.5px; font-weight: 700; letter-spacing: .06em; color: var(--faint); padding: 7px 8px 3px; }
.slash-item { display: flex; align-items: center; gap: 9px; width: 100%; padding: 6px 8px; border-radius: 9px; text-align: left; color: var(--text-2); transition: background 100ms; }
.slash-item.active, .slash-item:hover { background: var(--accent-soft); }
.slash-ico { width: 28px; height: 28px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; background: var(--field); border: 1px solid var(--line); color: var(--muted); flex-shrink: 0; }
.slash-item.active .slash-ico { background: var(--accent); color: var(--accent-ink); border-color: transparent; }
.slash-text { display: flex; flex-direction: column; min-width: 0; flex: 1; }
.slash-label { font-size: 12.5px; font-weight: 650; color: var(--text); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.slash-desc { font-size: 10.5px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.slash-item.active .slash-desc { color: var(--muted); }
.slash-enter { font-size: 11px; color: var(--accent); background: var(--card); border-radius: 5px; padding: 1px 5px; flex-shrink: 0; }
.slash-empty { padding: 18px 10px; text-align: center; font-size: 12px; color: var(--faint); }
.slash-foot { display: flex; align-items: center; gap: 5px; padding: 7px 10px; border-top: 1px solid var(--line); font-size: 10.5px; color: var(--faint); background: var(--field); }
.slash-foot .kbd { height: 17px; font-size: 9.5px; padding: 0 4px; }

@media (max-width: 900px) {
  .title-input { font-size: 26px; }
  .doc-hist span { display: none; }
}
.title-math-preview { display: inline-flex; align-items: baseline; gap: 8px; margin: -4px 0 10px; padding: 5px 10px; border-radius: 9px; background: var(--field); border: 1px dashed var(--line-strong); font-size: 14px; line-height: 1.6; color: var(--text-2); max-width: 100%; overflow-x: auto; }
.title-math-preview > span { flex-shrink: 0; font-size: 9.5px; font-weight: 700; color: var(--accent); padding: 1px 6px; border-radius: 5px; background: var(--accent-soft); }
</style>
