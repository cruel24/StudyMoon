<template>
  <header class="topbar">
    <div class="topbar-left">
      <div class="crumbs">
        <span class="crumb-root">知识库</span>
        <ChevronRight :size="13" class="crumb-sep" />
        <span class="crumb-now">{{ navTitle }}</span>
        <template v-if="current && ['notes', 'favorites'].includes(state.nav.view)">
          <ChevronRight :size="13" class="crumb-sep" />
          <span class="crumb-title"><MathText :text="current.title || '未命名笔记'" :break-lines="false" /></span>
        </template>
      </div>
    </div>

    <button class="search-trigger" title="搜索笔记与命令（Ctrl + K）" @click="state.modals.command = true">
      <Search :size="14" />
      <span class="st-text">搜索笔记、命令…</span>
      <span class="kbd">Ctrl K</span>
    </button>

    <div class="topbar-actions">
      <button class="tb-btn" data-tour="topbar-capture" title="快速截图（{{ state.settings.shortcuts.capture }}）" @click="doCapture">
        <ScanLine :size="16" /><span class="btn-label">截图</span>
      </button>
      <button class="tb-btn" title="导入图片、文本或表格，多张自动合并为一篇笔记" @click="importFilesAsNote">
        <FolderInput :size="16" /><span class="btn-label">导入</span>
      </button>
      <button class="tb-btn tb-icon-only" data-testid="topbar-study-mini" title="打开 / 收起学习小窗（今日计时 + 分类 + 7 日趋势）" @click="toggleStudyMini(false)">
        <Timer :size="16" /><span class="tb-dot" v-if="state.ui.miniStudyOpen"></span>
      </button>
      <button class="tb-btn tb-icon-only" data-testid="topbar-board-mini" title="打开画板小窗：浮在工作台之上手写演算" @click="openBoardMini">
        <PenTool :size="16" />
      </button>
      <div class="export-wrap">
        <button class="tb-btn" :class="{ active: exportOpen }" title="导出当前笔记" @click.stop="exportOpen = !exportOpen">
          <Download :size="16" /><span class="btn-label">导出</span><ChevronDown :size="11" />
        </button>
        <Transition name="pop">
          <div v-if="exportOpen" class="export-menu" @click.stop>
            <div class="em-title">导出当前笔记</div>
            <button class="em-item" @click="runExport(exportCurrentMd)"><FileText :size="14" /><span>Markdown 文档</span><span class="em-ext">.md</span></button>
            <button class="em-item" @click="runExport(exportPdf)"><Printer :size="14" /><span>PDF（A4 打印）</span><span class="em-ext">.pdf</span></button>
            <button class="em-item" @click="runExport(exportCurrentPlainText)"><FileType :size="14" /><span>纯文本</span><span class="em-ext">.txt</span></button>
            <div class="em-sep"></div>
            <button class="em-item" @click="runExport(exportAllMd)"><Files :size="14" /><span>导出全部笔记</span><span class="em-ext">.md</span></button>
            <button class="em-item" @click="openHistory"><History :size="14" /><span>历史版本</span><span class="em-ext">时光机</span></button>
          </div>
        </Transition>
      </div>
      <div class="tb-sep"></div>
      <button class="ai-toggle" data-tour="topbar-ai" :class="{ active: state.ui.rightOpen }" title="展开 / 收起星月助手" @click="toggleRight()">
        <Sparkles :size="15" /><span>星月助手</span>
        <span v-if="state.aiChat.busy" class="ai-live"></span>
      </button>
      <div class="mode-switch" role="tablist" aria-label="阅读模式">
        <span class="mode-thumb" :style="{ transform: `translateX(${modeIndex * 100}%)` }"></span>
        <button :class="{ active: state.ui.mode === 'normal' }" title="普通模式：三栏布局" @click="setMode('normal')"><PanelsTopLeft :size="14" /><span class="mode-label">普通</span></button>
        <button :class="{ active: state.ui.mode === 'focus' }" title="专注模式：只保留笔记正文" @click="setMode('focus')"><Focus :size="14" /><span class="mode-label">专注</span></button>
        <button :class="{ active: state.ui.mode === 'review' }" title="复习模式：隐藏答案，主动回忆" @click="setMode('review')"><Brain :size="14" /><span class="mode-label">复习</span></button>
      </div>
      <button v-if="state.ui.mode === 'focus'" class="btn sm primary focus-exit" @click="setMode('normal')"><Shrink :size="14" />退出专注</button>
    </div>
  </header>
</template>

<script setup>
import { ref, computed, onMounted, onBeforeUnmount } from 'vue'
import {
  Search, ChevronRight, ScanLine, FolderInput, Download, ChevronDown, FileText, Printer, Files, History, FileType,
  Sparkles, PanelsTopLeft, Focus, Brain, Shrink, Timer, PenTool
} from 'lucide-vue-next'
import {
  state, current, navTitle, setMode, toggleRight, importFilesAsNote, exportCurrentMd, exportPdf, exportAllMd, exportCurrentPlainText,
  loadHistory, toast, toggleStudyMini, openCanvasMini
} from '../store.js'
import { call, isHost } from '../lib/bridge.js'
import MathText from './MathText.vue'

const exportOpen = ref(false)
const modeIndex = computed(() => ({ normal: 0, focus: 1, review: 2 }[state.ui.mode] || 0))

async function doCapture() {
  if (!isHost) { toast('预览模式：在桌面版按 ' + state.settings.shortcuts.capture + ' 即可框选屏幕', 'info'); return }
  try { await call('requestCapture') } catch (e) { toast('无法唤起截图：' + (e.message || e), 'error') }
}
function runExport(fn) { exportOpen.value = false; fn() }
function openBoardMini() { openCanvasMini({ title: '画板小窗', mode: 'handwriting', origin: 'topbar' }) }
async function openHistory() {
  exportOpen.value = false
  if (!current.value) { toast('没有可查看历史版本的笔记', 'info'); return }
  await loadHistory()
  const h = state.modals.history
  if (h && Array.isArray(h.versions) && h.versions.length) state.modals.history = h
  else { state.modals.history = false; toast('暂无历史版本', 'info') }
}
function onDocClick() { exportOpen.value = false }
function onShellKeydown(e) { if (e.isComposing) return; if (e.key === 'Escape' && exportOpen.value) exportOpen.value = false }
onMounted(() => { document.addEventListener('click', onDocClick); window.addEventListener('keydown', onShellKeydown, true) })
onBeforeUnmount(() => { document.removeEventListener('click', onDocClick); window.removeEventListener('keydown', onShellKeydown, true) })
</script>

<style scoped>
.topbar {
  height: 52px; flex-shrink: 0; display: flex; align-items: center; gap: 14px; padding: 0 14px 0 18px;
  background: color-mix(in srgb, var(--bg) 82%, transparent); border-bottom: 1px solid var(--line);
  backdrop-filter: blur(16px); position: relative; z-index: 15;
}
.topbar-left { min-width: 0; flex: 0 1 auto; display: flex; align-items: center; }
.crumbs { display: flex; align-items: center; gap: 7px; font-size: 13px; min-width: 0; white-space: nowrap; }
.crumb-root { color: var(--faint); }
.crumb-sep { color: var(--faint); flex-shrink: 0; }
.crumb-now { color: var(--text); font-weight: 600; }
.crumb-title { color: var(--muted); overflow: hidden; text-overflow: ellipsis; max-width: 240px; }

.search-trigger {
  margin-left: auto; margin-right: auto; flex: 0 1 320px; min-width: 130px; height: 33px; display: flex; align-items: center; gap: 8px;
  padding: 0 8px 0 12px; border-radius: 11px; background: var(--field); border: 1px solid var(--line); color: var(--faint);
  font-size: 12.5px; transition: border-color var(--t-fast), background var(--t-fast), box-shadow var(--t-fast);
}
.search-trigger:hover { border-color: var(--line-strong); background: var(--card-2); color: var(--muted); box-shadow: 0 0 0 3px var(--accent-softer); }
.st-text { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; flex: 1; text-align: left; }
.search-trigger .kbd { flex-shrink: 0; font-size: 10px; height: 19px; }

.topbar-actions { display: flex; align-items: center; gap: 4px; flex-shrink: 0; }
.tb-btn { display: inline-flex; align-items: center; gap: 5px; height: 32px; padding: 0 8px; border-radius: 9px; color: var(--muted); font-size: 12.5px; font-weight: 500; transition: all var(--t-fast); white-space: nowrap; }
.tb-btn:hover, .tb-btn.active { background: var(--accent-soft); color: var(--text); }
.tb-sep { width: 1px; height: 20px; background: var(--line); margin: 0 4px; }
.export-wrap { position: relative; }
.export-menu { position: absolute; right: 0; top: 40px; width: 232px; padding: 7px; background: var(--card); border: 1px solid var(--line-strong); border-radius: 14px; box-shadow: var(--shadow-lg); z-index: 60; }
.em-title { font-size: 11px; color: var(--faint); padding: 5px 9px 6px; letter-spacing: .04em; }
.em-item { display: flex; align-items: center; gap: 9px; width: 100%; height: 34px; padding: 0 9px; border-radius: 8px; font-size: 12.5px; color: var(--text-2); text-align: left; }
.em-item:hover { background: var(--accent-soft); color: var(--text); }
.em-ext { margin-left: auto; font-size: 10.5px; color: var(--faint); }
.em-sep { height: 1px; background: var(--line); margin: 5px 4px; }

.ai-toggle { display: inline-flex; align-items: center; gap: 6px; height: 32px; padding: 0 10px; border-radius: 10px; font-size: 12.5px; font-weight: 600; color: var(--accent); background: var(--accent-soft); border: 1px solid transparent; transition: all var(--t-fast); position: relative; white-space: nowrap; }
.ai-toggle:hover { border-color: var(--line-strong); }
.ai-toggle.active { background: linear-gradient(135deg, var(--accent), var(--accent-2)); color: var(--accent-ink); box-shadow: 0 5px 16px rgba(146, 124, 255, .28); }
.ai-live { width: 6px; height: 6px; border-radius: 50%; background: var(--amber); animation: pulse 1s infinite; }

.mode-switch { position: relative; display: flex; height: 32px; padding: 3px; border-radius: 11px; background: var(--field); border: 1px solid var(--line); margin-left: 4px; }
.mode-switch button { position: relative; z-index: 1; display: inline-flex; align-items: center; gap: 4px; height: 24px; padding: 0 8px; border-radius: 8px; font-size: 12px; color: var(--muted); white-space: nowrap; transition: color var(--t) var(--ease); }
.mode-switch button.active { color: var(--accent); font-weight: 600; }
.mode-thumb { position: absolute; top: 3px; left: 3px; width: calc((100% - 6px) / 3); height: 24px; border-radius: 8px; background: var(--card); box-shadow: 0 2px 8px rgba(0, 0, 0, .18); transition: transform 180ms var(--ease); }
.focus-exit { margin-left: 6px; height: 30px; }

@media (max-width: 1250px) {
  .btn-label { display: none; }
  .mode-label { display: none; }
  .mode-switch button { padding: 0 8px; }
  .ai-toggle span:not(.ai-live) { display: none; }
}
@media (max-width: 1040px) {
  .crumb-root, .topbar-left .crumb-sep:first-of-type { display: none; }
  .search-trigger { margin-left: 10px; }
}

.tb-icon-only { position: relative; padding: 0 8px; }
.tb-dot { position: absolute; right: 4px; top: 4px; width: 6px; height: 6px; border-radius: 50%; background: var(--mint); box-shadow: 0 0 0 2px var(--side); }
</style>