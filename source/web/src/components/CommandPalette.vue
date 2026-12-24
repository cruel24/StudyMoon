<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="open" class="cp-mask" @pointerdown.self="close">
        <div class="cp-panel card-glass" role="dialog" aria-label="全局搜索与快捷命令">
          <div class="cp-input-row">
            <Search :size="18" class="cp-search-ico" />
            <input ref="inputRef" v-model="query" class="cp-input" placeholder="搜索笔记标题、正文、标签，或输入命令…" spellcheck="false" @keydown="onKey" />
            <span v-if="loading" class="spinner small"></span>
            <button v-else-if="query" class="cp-clear" title="清空" @click="query = ''"><X :size="14" /></button>
            <span class="cp-esc kbd">Esc</span>
          </div>

          <div class="cp-body">
            <template v-if="flat.length">
              <template v-for="(it, i) in flat" :key="it.key">
                <div v-if="i === 0 || flat[i - 1].group !== it.group" class="cp-group"><span>{{ it.group }}</span><small v-if="it.group === '搜索笔记' && results.length">{{ results.length }} 条结果</small></div>
                <button class="cp-item" :class="{ active: i === activeIndex }" @mouseenter="activeIndex = i" @click="runItem(it)">
                  <span class="ci-ico note" v-if="it.kind === 'note'"><FileText :size="15" /></span>
                  <span class="ci-ico" v-else :class="it.tone || 'accent'"><component :is="it.icon" :size="15" /></span>
                  <span class="ci-main" v-if="it.kind === 'note'">
                    <span class="ci-title"><MathText :text="it.title || '未命名笔记'" :break-lines="false" /></span>
                    <span class="ci-sub">
                      <span class="ci-subject" :style="{ '--sc': SUBJECT_COLORS[it.subject] || SUBJECT_COLORS['其他'] }">{{ it.subject || '其他' }}</span>
                      <span class="ci-snippet"><template v-for="(p, k) in partsOf(it.snippet)" :key="k"><mark v-if="p.hit"><MathText :text="p.t" :break-lines="false" /></mark><MathText v-else :text="p.t" :break-lines="false" /></template></span>
                    </span>
                  </span>
                  <span class="ci-main" v-else>
                    <span class="ci-title">{{ it.label }}</span>
                    <span class="ci-sub"><span class="ci-hint">{{ it.hint }}</span></span>
                  </span>
                  <span v-if="it.kind === 'cmd' && it.kbd" class="kbd">{{ it.kbd }}</span>
                  <CornerDownLeft v-if="i === activeIndex" :size="14" class="ci-enter" />
                </button>
              </template>
            </template>
            <div v-else class="cp-empty">
              <div class="cpe-orb"><SearchX :size="22" /></div>
              <p v-if="query">没有找到与「{{ query }}」相关的笔记或命令</p>
              <p v-else>输入关键词开始搜索</p>
              <small>试试搜索「配位」「杂化」「氧化还原」，或输入「新建」「截图」「复习」</small>
            </div>
          </div>

          <div class="cp-foot">
            <span><span class="kbd">↑</span><span class="kbd">↓</span> 选择</span>
            <span><span class="kbd">Enter</span> 打开</span>
            <span><span class="kbd">Esc</span> 关闭</span>
            <span class="cp-foot-right"><Sparkles :size="11" /> 本地全文检索 · 离线可用</span>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, computed, watch, nextTick } from 'vue'
import {
  Search, X, FileText, SearchX, CornerDownLeft, Sparkles, FilePlus, ScanLine, FileInput, Brain, NotebookPen, Inbox,
  PenTool, SunMoon, Settings, FileDown, Printer, Focus, PanelRightOpen, Star, Clock3, Filter
} from 'lucide-vue-next'
import {
  state, activeNotes, searchNotes, selectNote, newNote, setView, startReview, openNewCanvas, toggleTheme, setMode, toggleRight,
  exportCurrentMd, exportPdf, toast, clearFilters
} from '../store.js'
import { SUBJECT_COLORS } from '../lib/doc.js'
import { call, isHost } from '../lib/bridge.js'
import MathText from './MathText.vue'

const open = computed(() => !!state.modals.command)
const inputRef = ref(null)
const query = ref('')
const results = ref([])
const loading = ref(false)
const activeIndex = ref(0)
let lastActive = null
let searchSeq = 0
let timer = null

const COMMANDS = [
  { id: 'new-note', label: '新建笔记', hint: '创建一篇空白笔记并开始编辑', kbd: 'Ctrl N', icon: FilePlus, tone: 'accent', keys: ['新建', '笔记', 'new'], run: () => newNote() },
  { id: 'screenshot', label: '截图收集', hint: '框选屏幕题目，识别文字后放入收集箱', kbd: 'Alt Q', icon: ScanLine, tone: 'mint', keys: ['截图', '收集', '截屏', 'wps'], run: doCapture },
  { id: 'import', label: '导入图片 / 文本资料', hint: '图片自动 OCR 并整理为结构化笔记', icon: FileInput, tone: 'accent', keys: ['导入', '文件', 'ocr'], run: () => importAndOpen() },
  { id: 'review', label: '开始今日复习', hint: '按 FSRS 记忆曲线复习到期错题', icon: Brain, tone: 'amber', keys: ['复习', '今日', '错题'], run: () => setView('review') },
  { id: 'mistakes', label: '打开错题本', hint: '查看全部错题与掌握情况', icon: NotebookPen, tone: 'pink', keys: ['错题', '错题本'], run: () => setView('mistakes') },
  { id: 'inbox', label: '打开收集箱', hint: '整理截图与摘录', icon: Inbox, tone: 'accent', keys: ['收集箱', '收件箱', '整理'], run: () => setView('inbox') },
  { id: 'canvas', label: '打开手写画板', hint: '无限画布、题目批注、多页与图层', icon: PenTool, tone: 'accent', keys: ['画板', '手写', '批注', 'canvas'], run: () => openNewCanvas() },
  { id: 'focus', label: '进入专注模式', hint: '收起两侧面板，只留下当前笔记', icon: Focus, tone: 'mint', keys: ['专注', 'focus'], run: () => setMode('focus') },
  { id: 'ai', label: '展开星月助手', hint: '总结、解释选中内容、原题解析', icon: PanelRightOpen, tone: 'accent', keys: ['助手', 'ai', '总结'], run: () => toggleRight(true) },
  { id: 'theme', label: '切换浅色 / 深色主题', hint: '星月沉浸式与极简学术风', icon: SunMoon, tone: 'amber', keys: ['主题', '深色', '浅色', '夜间'], run: () => toggleTheme() },
  { id: 'export-md', label: '导出当前笔记为 Markdown', hint: '包含公式、表格、卡片与图片引用', icon: FileDown, tone: 'accent', keys: ['导出', 'markdown', 'md'], run: () => exportCurrentMd() },
  { id: 'export-pdf', label: '打印 / 导出当前笔记 PDF', hint: 'A4 排版，保留标题层级与公式', icon: Printer, tone: 'accent', keys: ['导出', 'pdf', '打印'], run: () => exportPdf() },
  { id: 'settings', label: '打开设置', hint: '主题、动画、快捷键、数据备份与 AI 接口', kbd: 'Ctrl ,', icon: Settings, tone: 'muted', keys: ['设置', '偏好', '备份', '快捷键'], run: () => { state.modals.settings = true } }
]

const recentNotes = computed(() => {
  return activeNotes.value.slice().sort((a, b) => String(b.updatedAt || '').localeCompare(String(a.updatedAt || ''))).slice(0, 5)
})

const commands = computed(() => {
  const q = query.value.trim().toLowerCase()
  if (!q) return COMMANDS
  return COMMANDS.filter(c => {
    const hay = (c.label + ' ' + c.hint + ' ' + (c.keys || []).join(' ')).toLowerCase()
    return q.split(/\s+/).every(w => hay.includes(w))
  })
})

const flat = computed(() => {
  const out = []
  const q = query.value.trim()
  if (q) {
    results.value.forEach(r => out.push({ kind: 'note', key: 'n-' + r.id, group: '搜索笔记', ...r }))
    commands.value.forEach(c => out.push({ kind: 'cmd', key: 'c-' + c.id, group: '快捷操作', ...c }))
  } else {
    commands.value.forEach(c => out.push({ kind: 'cmd', key: 'c-' + c.id, group: '快捷操作', ...c }))
    recentNotes.value.forEach(n => out.push({ kind: 'note', key: 'n-' + n.id, group: '最近笔记', id: n.id, title: n.title, subject: n.subject, snippet: n.preview || '' }))
  }
  return out
})

watch(flat, () => { if (activeIndex.value >= flat.value.length) activeIndex.value = 0 })

watch(open, (v) => {
  if (v) {
    lastActive = document.activeElement
    query.value = ''; results.value = []; loading.value = false; activeIndex.value = 0
    nextTick(() => { if (inputRef.value) inputRef.value.focus() })
  } else {
    const el = lastActive; lastActive = null
    if (el && typeof el.focus === 'function') { try { el.focus() } catch (e) {} }
  }
})

watch(query, (v) => {
  const q = v.trim()
  activeIndex.value = 0
  if (timer) clearTimeout(timer)
  if (!q) { results.value = []; loading.value = false; return }
  loading.value = true
  const seq = ++searchSeq
  timer = setTimeout(async () => {
    try {
      const r = await searchNotes(q)
      if (seq !== searchSeq) return
      results.value = Array.isArray(r) ? r : []
    } catch (e) { if (seq === searchSeq) results.value = [] }
    finally { if (seq === searchSeq) loading.value = false }
  }, 150)
})

function close() { state.modals.command = false }
function partsOf(text) {
  const s = String(text || ''); const q = query.value.trim()
  if (!q) return [{ t: s, hit: false }]
  const out = []; const low = s.toLowerCase(); const ql = q.toLowerCase()
  let i = 0
  while (i < s.length) {
    const j = low.indexOf(ql, i)
    if (j < 0) { out.push({ t: s.slice(i), hit: false }); break }
    if (j > i) out.push({ t: s.slice(i, j), hit: false })
    out.push({ t: s.slice(j, j + q.length), hit: true })
    i = j + q.length
  }
  return out
}
async function runItem(it) {
  if (!it) return
  if (it.kind === 'note') {
    close()
    state.nav.view = 'notes'; state.nav.recent = false; clearFilters()
    await selectNote(it.id)
    return
  }
  close()
  try { await it.run() } catch (e) { toast('执行失败：' + (e.message || e), 'error') }
}
async function doCapture() {
  if (!isHost) { toast('预览模式：桌面版按 ' + state.settings.shortcuts.capture + ' 即可框选屏幕并自动识别题目', 'info'); return }
  try { await call('requestCapture') } catch (e) { toast('无法唤起截图：' + (e.message || e), 'error') }
}
async function importAndOpen() {
  const { importFilesAsNote } = await import('../store.js')
  await importFilesAsNote()
}
function onKey(e) {
  if (e.isComposing || e.keyCode === 229) return
  if (e.key === 'ArrowDown') { e.preventDefault(); if (flat.value.length) activeIndex.value = (activeIndex.value + 1) % flat.value.length; scrollActive() }
  else if (e.key === 'ArrowUp') { e.preventDefault(); if (flat.value.length) activeIndex.value = (activeIndex.value - 1 + flat.value.length) % flat.value.length; scrollActive() }
  else if (e.key === 'Enter') { e.preventDefault(); runItem(flat.value[activeIndex.value]) }
  else if (e.key === 'Escape') { e.preventDefault(); close() }
  else if (e.key === 'Tab') { e.preventDefault() }
}
function scrollActive() {
  nextTick(() => { const el = document.querySelector('.cp-item.active'); if (el && el.scrollIntoView) el.scrollIntoView({ block: 'nearest' }) })
}
</script>

<style scoped>
.cp-mask { position: fixed; inset: 0; z-index: 380; display: flex; align-items: flex-start; justify-content: center; padding: 11vh 20px 24px; background: rgba(8, 10, 20, .55); backdrop-filter: blur(8px); }
.cp-panel { width: min(660px, 100%); max-height: 70vh; display: flex; flex-direction: column; border-radius: 18px; overflow: hidden; box-shadow: 0 30px 90px rgba(0, 0, 0, .55); border: 1px solid var(--line-strong); background: var(--card); }
.cp-input-row { display: flex; align-items: center; gap: 10px; padding: 12px 14px; border-bottom: 1px solid var(--line); flex-shrink: 0; }
.cp-search-ico { color: var(--accent); flex-shrink: 0; }
.cp-input { flex: 1; height: 30px; border: none; outline: none; background: transparent; font-size: 15px; color: var(--text); min-width: 0; }
.cp-input::placeholder { color: var(--faint); font-size: 13.5px; }
.cp-clear { width: 26px; height: 26px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; color: var(--faint); }
.cp-clear:hover { background: var(--field); color: var(--text); }
.cp-esc { flex-shrink: 0; }
.cp-body { overflow-y: auto; padding: 4px 6px 8px; }
.cp-group { display: flex; align-items: baseline; justify-content: space-between; padding: 9px 10px 4px; font-size: 10.5px; font-weight: 700; color: var(--faint); letter-spacing: .04em; }
.cp-group small { font-weight: 500; }
.cp-item { display: flex; align-items: center; gap: 10px; width: 100%; padding: 8px 10px; border-radius: 10px; text-align: left; transition: background var(--t-fast); }
.cp-item.active { background: var(--accent-soft); }
.ci-ico { width: 30px; height: 30px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: var(--field); color: var(--muted); }
.ci-ico.accent { background: var(--accent-soft); color: var(--accent); }
.ci-ico.mint { background: var(--mint-soft); color: var(--mint); }
.ci-ico.amber { background: var(--amber-soft); color: var(--amber); }
.ci-ico.pink { background: var(--pink-soft); color: var(--pink); }
.ci-ico.note { background: linear-gradient(135deg, var(--accent-soft), var(--mint-soft)); color: var(--accent); }
.ci-main { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 2px; }
.ci-title { font-size: 13.5px; font-weight: 650; color: var(--text); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.ci-sub { display: flex; align-items: center; gap: 6px; min-width: 0; font-size: 11px; color: var(--faint); }
.ci-hint, .ci-snippet { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; min-width: 0; }
.ci-snippet mark { background: color-mix(in srgb, var(--accent) 28%, transparent); color: var(--text); border-radius: 3px; padding: 0 1px; }
.ci-subject { font-size: 9.5px; font-weight: 700; padding: 1px 5px; border-radius: 5px; color: var(--sc, var(--accent)); background: color-mix(in srgb, var(--sc, #b4a1ff) 14%, transparent); flex-shrink: 0; }
.ci-enter { color: var(--accent); flex-shrink: 0; }
.cp-empty { display: flex; flex-direction: column; align-items: center; text-align: center; padding: 34px 16px 26px; }
.cpe-orb { width: 48px; height: 48px; border-radius: 15px; display: flex; align-items: center; justify-content: center; color: var(--muted); background: var(--field); margin-bottom: 10px; }
.cp-empty p { margin: 0 0 5px; font-size: 13px; color: var(--text-2); }
.cp-empty small { font-size: 11px; color: var(--faint); line-height: 1.6; }
.cp-foot { display: flex; align-items: center; gap: 12px; padding: 8px 14px; border-top: 1px solid var(--line); font-size: 10.5px; color: var(--faint); flex-shrink: 0; flex-wrap: wrap; }
.cp-foot .kbd { margin-right: 2px; }
.cp-foot-right { margin-left: auto; display: inline-flex; align-items: center; gap: 4px; white-space: nowrap; }
.cp-foot-right :deep(svg) { color: var(--accent); }
.spinner.small { width: 14px; height: 14px; border-width: 2px; flex-shrink: 0; }
@media (max-width: 620px) { .cp-mask { padding: 8vh 10px 14px; } .cp-foot-right { display: none; } }
</style>