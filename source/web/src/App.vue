<template>
  <!-- 启动加载 -->
  <div v-if="state.booting" class="boot-screen">
    <div class="boot-orb"><Moon :size="34" /></div>
    <div class="boot-ring"><LoaderCircle :size="16" class="spin" /></div>
    <h1>正在唤醒星月学习工作台</h1>
    <p>{{ APP_VERSION }} · 载入本地数据、恢复学习检测与本地 AI 桥接…</p>
    <div class="boot-dots"><i></i><i></i><i></i></div>
  </div>

  <!-- 启动失败 -->
  <div v-else-if="state.bootError" class="boot-error">
    <div class="be-card card">
      <div class="be-ico"><TriangleAlert :size="26" /></div>
      <h1>工作台启动遇到问题</h1>
      <p class="be-msg">{{ state.bootError }}</p>
      <p class="be-tip">你的 V8 原始笔记与学习记录不会被修改。可以先重试；如果仍然失败，请检查数据目录权限或把上面的错误信息反馈给开发者。</p>
      <div class="be-actions">
        <button class="btn primary" @click="retry"><RotateCcw :size="14" />重新加载</button>
        <button class="btn" @click="openDataDir"><FolderOpen :size="14" />打开数据目录</button>
      </div>
    </div>
  </div>

  <!-- 工作台 -->
  <div v-else class="app" :class="[`mode-${state.ui.mode}`, `theme-${state.ui.theme}`, { 'left-collapsed': state.ui.leftCollapsed }]">
    <TitleBar />
    <TopBar />
    <div class="app-body" :class="{ focus: state.ui.mode === 'focus' }">
      <div class="left-slot"><Sidebar /></div>
      <div class="main-slot"><EditorPane /></div>
      <div class="right-slot"><AiPanel /></div>
    </div>
    <StatusBar />
    <ToastHost />
    <AppDialog />
    <GlobalContextMenu />

    <!-- 全局面板与弹窗 -->
    <CommandPalette />
    <SettingsModal />
    <FormulaModal />
    <OrbitalModal />
    <MistakeModal />
    <HistoryModal />
    <CanvasStudio />
    <StudyMiniWindow />
    <QuickAsk />
    <ImageLightbox />
    <ReviewSession />
    <OnboardingWizard />
    <ChangelogModal />
    <StudyTabModal />
    <ImportReportDialog />
    <NoteBackfillDialog />
    <FeatureTour />

    <!-- V11.0 资料库：拖入 PDF / Word 全屏遮罩 -->
    <div v-if="state.docDragOver" class="doc-drop-overlay">
      <div class="ddo-card">
        <div class="ddo-ico"><Upload :size="30" /></div>
        <h2>松开鼠标，导入照片、PDF 或 Word</h2>
        <p>支持 <b>JPG / PNG / BMP / WebP</b>、<b>.pdf</b>、<b>.docx</b>（旧版 <b>.doc</b> 会自动检测本机 Word / WPS 转换）。导入后可直接阅读、刷题、整理成笔记与错题。</p>
      </div>
    </div>
  </div>
</template>

<script setup>
import { onMounted, onBeforeUnmount } from 'vue'
import { Moon, LoaderCircle, TriangleAlert, RotateCcw, FolderOpen, Upload } from 'lucide-vue-next'
import {
  state, bootstrap, newNote, flushSave, setMode, openDataDir, applyTheme, updateUi, copyText, closeAnnouncement,
  importDroppedDocuments, toast, flushWorkspaceMemory, flushDocSaves, readClipboardText
} from './store.js'
import TitleBar from './components/TitleBar.vue'
import TopBar from './components/TopBar.vue'
import Sidebar from './components/Sidebar.vue'
import EditorPane from './components/EditorPane.vue'
import AiPanel from './components/AiPanel.vue'
import StatusBar from './components/StatusBar.vue'
import ToastHost from './components/ToastHost.vue'
import CommandPalette from './components/CommandPalette.vue'
import SettingsModal from './components/SettingsModal.vue'
import FormulaModal from './components/FormulaModal.vue'
import OrbitalModal from './components/OrbitalModal.vue'
import MistakeModal from './components/MistakeModal.vue'
import HistoryModal from './components/HistoryModal.vue'
import CanvasStudio from './components/CanvasStudio.vue'
import QuickAsk from './components/QuickAsk.vue'
import StudyMiniWindow from './components/StudyMiniWindow.vue'
import ImageLightbox from './components/ImageLightbox.vue'
import ReviewSession from './components/ReviewSession.vue'
import OnboardingWizard from './components/OnboardingWizard.vue'
import ChangelogModal from './components/ChangelogModal.vue'
import StudyTabModal from './components/StudyTabModal.vue'
import FeatureTour from './components/FeatureTour.vue'
import GlobalContextMenu from './components/GlobalContextMenu.vue'
import AppDialog from './components/AppDialog.vue'
import ImportReportDialog from './components/ImportReportDialog.vue'
import NoteBackfillDialog from './components/NoteBackfillDialog.vue'
import { APP_VERSION } from './lib/stages.js'
import { editableSelection, insertIntoEditable, deleteEditableSelection, selectAllEditable } from './lib/contextMenu.js'

function anyOverlayOpen() {
  if (document.querySelector(".moon-ask")) return true
  const m = state.modals
  return !!(m.canvas || m.review || m.command || m.settings || m.formula || m.orbital || m.mistake || m.history || m.studyTab || state.onboarding.open || state.onboarding.tour || state.announcement.open || state.noteInk.active || (state.dialog && state.dialog.open) || state.backfill.open || state.importReport.open)
}

async function retry() {
  state.bootError = ''
  state.booting = true
  await bootstrap()
}

function onKeydown(e) {
  if (e.isComposing) return
  const mod = e.ctrlKey || e.metaKey
  const k = (e.key || '').toLowerCase()
  if (mod && k === 'k') {
    if (anyOverlayOpen() && !state.modals.command) return
    e.preventDefault()
    state.modals.command = !state.modals.command
    return
  }
  if (mod && k === 'p') {
    if (anyOverlayOpen()) return
    e.preventDefault()
    state.modals.command = true
    return
  }
  if (mod && k === 'n') {
    if (anyOverlayOpen()) return
    e.preventDefault()
    newNote()
    return
  }
  if (mod && k === 's') {
    if (anyOverlayOpen()) return
    e.preventDefault()
    flushSave()
    flushDocSaves()
    return
  }
  if (mod && k === ',') {
    if (anyOverlayOpen()) return
    e.preventDefault()
    state.modals.settings = true
    return
  }
  // V11.1.0：宿主关闭浏览器快捷键后，原生输入框内也补齐 Ctrl+C/X/V/A（配合右键文本菜单）
  if (mod && !e.altKey && (k === 'c' || k === 'x' || k === 'v' || k === 'a')) {
    const ae = document.activeElement
    const tag = ae && ae.tagName ? ae.tagName.toLowerCase() : ''
    if (tag === 'input' || tag === 'textarea') {
      if (ae.disabled) return
      if (k === 'a') { e.preventDefault(); selectAllEditable(ae); return }
      if (k === 'c') { const sel = editableSelection(ae); if (sel) { e.preventDefault(); copyText(sel, { silent: true }) } return }
      if (k === 'x') {
        if (ae.readOnly) return
        const sel = editableSelection(ae)
        if (sel) { e.preventDefault(); copyText(sel, { silent: true }).then(ok => { if (ok) deleteEditableSelection(ae) }) }
        return
      }
      if (k === 'v') {
        if (ae.readOnly) return
        e.preventDefault()
        readClipboardText().then(t => { if (t) insertIntoEditable(ae, t) })
        return
      }
    }
  }
  // V10.9.1：WebView2 禁用了浏览器快捷键时，手动复制页面中已选中的正文（右侧 AI 回答等）
  if (mod && k === 'c') {
    const ae = document.activeElement
    const tag = ae && ae.tagName ? ae.tagName.toLowerCase() : ''
    if (tag === 'input' || tag === 'textarea' || (ae && ae.isContentEditable)) return
    const sel = window.getSelection ? window.getSelection().toString() : ''
    if (!sel) return
    e.preventDefault()
    copyText(sel, { silent: true })
    return
  }
  if (e.key === 'Escape') {
    if (state.announcement.open) { e.preventDefault(); closeAnnouncement(); return }
    if (anyOverlayOpen()) return
    if (state.ui.mode === 'focus') { e.preventDefault(); setMode('normal') }
  }
}

let docDragDepth = 0
function dragHasFiles(e) {
  const dt = e && e.dataTransfer
  if (!dt || !dt.types) return false
  for (let i = 0; i < dt.types.length; i++) if (dt.types[i] === 'Files') return true
  return false
}
function onDocDragEnter(e) {
  if (!dragHasFiles(e)) return
  if (anyOverlayOpen() && !state.docDragOver) return
  docDragDepth++
  state.docDragOver = true
}
function onDocDragOver(e) {
  if (!dragHasFiles(e)) return
  e.preventDefault()
  try { e.dataTransfer.dropEffect = 'copy' } catch (err) {}
  if (!state.docDragOver && (!anyOverlayOpen() || state.docDragOver)) state.docDragOver = true
}
function onDocDragEnd() {
  docDragDepth = 0
  state.docDragOver = false
}
function onDocDragLeave(e) {
  if (!state.docDragOver) return
  // dragleave 事件的 dataTransfer.types 有时为空，不能再用 dragHasFiles 过滤，否则遮罩会卡住
  if (!e || !e.relatedTarget) docDragDepth = 0
  else docDragDepth = Math.max(0, docDragDepth - 1)
  if (!docDragDepth) state.docDragOver = false
}
async function onDocDrop(e) {
  if (e.defaultPrevented) { onDocDragEnd(); return }
  if (!dragHasFiles(e)) return
  e.preventDefault()
  docDragDepth = 0
  state.docDragOver = false
  if (anyOverlayOpen()) return
  const files = Array.from((e.dataTransfer && e.dataTransfer.files) || [])
  if (!files.length) return
  const docs = files.filter(f => /\.(pdf|docx|doc|jpg|jpeg|png|bmp|webp)$/i.test(f.name || ''))
  if (!docs.length) { toast('请拖入照片、PDF 或 Word 文件', 'info'); return }
  await importDroppedDocuments(docs)
}

onMounted(() => {
  try {
    const hasUi = !!localStorage.getItem('studymoon_v9_ui')
    if (!hasUi && window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches) updateUi({ reducedMotion: true })
  } catch (err) { /* 忽略 */ }
  applyTheme()
  window.addEventListener('keydown', onKeydown)
  window.addEventListener('dragenter', onDocDragEnter)
  window.addEventListener('dragover', onDocDragOver)
  window.addEventListener('dragleave', onDocDragLeave)
  window.addEventListener('drop', onDocDrop)
  window.addEventListener('dragend', onDocDragEnd)
  // 退出/切后台/失焦时立即冲刷自动保存，避免 850ms 防抖窗口内关闭窗口丢失最后几行修改
  window.addEventListener('blur', onFlushPending)
  window.addEventListener('pagehide', onFlushPending)
  document.addEventListener('visibilitychange', onVisibilityFlush)
  bootstrap().catch(e => { state.bootError = (e && e.message) || String(e) || '启动失败' })
})
onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKeydown)
  window.removeEventListener('dragenter', onDocDragEnter)
  window.removeEventListener('dragover', onDocDragOver)
  window.removeEventListener('dragleave', onDocDragLeave)
  window.removeEventListener('drop', onDocDrop)
  window.removeEventListener('dragend', onDocDragEnd)
  window.removeEventListener('blur', onFlushPending)
  window.removeEventListener('pagehide', onFlushPending)
  document.removeEventListener('visibilitychange', onVisibilityFlush)
})
function onFlushPending() { try { flushSave() } catch (e) {} try { flushDocSaves() } catch (e) {} try { flushWorkspaceMemory() } catch (e) {} }
function onVisibilityFlush() { if (document.visibilityState === 'hidden') onFlushPending() }
</script>

<style scoped>
.app { position: relative; display: flex; flex-direction: column; height: 100vh; width: 100vw; overflow: hidden; background: var(--bg); color: var(--text); isolation: isolate; }
.app::before { content: ''; position: absolute; inset: 0; z-index: 0; pointer-events: none; background:
  radial-gradient(900px 430px at 84% -10%, rgba(124, 108, 255, .18), transparent 62%),
  radial-gradient(720px 380px at 4% 106%, rgba(102, 217, 183, .09), transparent 62%),
  radial-gradient(1.2px 1.2px at 12% 18%, rgba(255, 255, 255, .38), transparent),
  radial-gradient(1px 1px at 66% 10%, rgba(180, 161, 255, .42), transparent),
  radial-gradient(1px 1px at 38% 6%, rgba(255, 255, 255, .24), transparent); }
.app.theme-light::before { background:
  radial-gradient(900px 430px at 84% -10%, rgba(121, 92, 229, .08), transparent 62%),
  radial-gradient(720px 380px at 4% 106%, rgba(38, 156, 120, .05), transparent 62%); }
.app > :deep(*) { position: relative; z-index: 1; }
.app > :deep(.titlebar), .app > :deep(.topbar) { z-index: 30; }

.app-body { flex: 1; display: flex; min-height: 0; min-width: 0; position: relative; z-index: 1; }
.left-slot { flex-shrink: 0; height: 100%; min-height: 0; display: flex; max-width: 520px; overflow: hidden; transition: max-width 300ms var(--ease), opacity 220ms ease; }
.main-slot { flex: 1; min-width: 0; display: flex; flex-direction: column; position: relative; overflow: hidden; }
.right-slot { flex-shrink: 0; height: 100%; min-height: 0; display: flex; justify-content: flex-end; max-width: 520px; overflow: hidden; transition: max-width 300ms var(--ease), opacity 220ms ease; }
.app-body.focus .left-slot, .app-body.focus .right-slot { max-width: 0 !important; opacity: 0; pointer-events: none; }
.app-body.focus .main-slot { box-shadow: inset 0 0 0 1px color-mix(in srgb, var(--accent) 16%, transparent); }

/* 启动加载 */
.boot-screen { height: 100vh; width: 100vw; display: flex; flex-direction: column; align-items: center; justify-content: center; background: radial-gradient(800px 480px at 50% 20%, #1c1b3d 0%, #10121c 62%, #0b0d17 100%); color: #f1f2f8; position: relative; overflow: hidden; }
.boot-screen::before { content: ''; position: absolute; inset: 0; background-image: radial-gradient(1.4px 1.4px at 18% 22%, rgba(255,255,255,.5), transparent), radial-gradient(1px 1px at 32% 70%, rgba(180,161,255,.55), transparent), radial-gradient(1.2px 1.2px at 68% 16%, rgba(255,255,255,.4), transparent), radial-gradient(1px 1px at 82% 66%, rgba(102,217,183,.45), transparent); pointer-events: none; }
.boot-orb { width: 78px; height: 78px; border-radius: 26px; display: flex; align-items: center; justify-content: center; background: linear-gradient(135deg, #b4a1ff, #66d9b7); color: #14141f; box-shadow: 0 18px 50px rgba(146, 124, 255, .42); margin-bottom: 18px; position: relative; z-index: 1; animation: bootFloat 3.4s ease-in-out infinite; }
.boot-ring { position: relative; z-index: 1; color: #b4a1ff; margin-bottom: 12px; }
.boot-screen h1 { position: relative; z-index: 1; margin: 0 0 8px; font-size: 19px; font-weight: 800; letter-spacing: .01em; }
.boot-screen p { position: relative; z-index: 1; margin: 0; font-size: 12px; color: #9299b3; }
.boot-dots { position: relative; z-index: 1; display: flex; gap: 5px; margin-top: 18px; }
.boot-dots i { width: 5px; height: 5px; border-radius: 50%; background: #b4a1ff; animation: bootDot 1.1s ease-in-out infinite; }
.boot-dots i:nth-child(2) { animation-delay: .15s; background: #8fcaff; }
.boot-dots i:nth-child(3) { animation-delay: .3s; background: #66d9b7; }
@keyframes bootDot { 0%, 100% { opacity: .25; transform: translateY(0); } 50% { opacity: 1; transform: translateY(-4px); } }
@keyframes bootFloat { 0%, 100% { transform: translateY(0); } 50% { transform: translateY(-6px); } }
.spin { animation: spin 1s linear infinite; }
@keyframes spin { to { transform: rotate(360deg); } }
:global(html.reduce-motion) .boot-orb, :global(html.reduce-motion) .boot-dots i { animation: none; }

/* V11.0 资料库拖入遮罩 */
.doc-drop-overlay { position: fixed !important; inset: 0; z-index: 2000 !important; display: flex; align-items: center; justify-content: center; background: rgba(10, 12, 24, .66); backdrop-filter: blur(6px); pointer-events: none; }
.ddo-card { width: min(520px, 88vw); padding: 30px 28px; border-radius: 22px; border: 2px dashed var(--accent); background: var(--card); text-align: center; box-shadow: 0 24px 70px rgba(0,0,0,.45); }
.ddo-ico { width: 64px; height: 64px; margin: 0 auto 14px; border-radius: 20px; display: flex; align-items: center; justify-content: center; background: linear-gradient(135deg, var(--accent-soft), var(--accent-softer)); color: var(--accent); }
.ddo-card h2 { margin: 0 0 8px; font-size: 19px; color: var(--text); }
.ddo-card p { margin: 0; font-size: 12.5px; line-height: 1.75; color: var(--muted); }

.boot-error { height: 100vh; width: 100vw; display: flex; align-items: center; justify-content: center; padding: 24px; background: var(--bg); }
.be-card { width: min(500px, 100%); padding: 28px 28px 24px; border-radius: 20px; text-align: center; box-shadow: var(--shadow-lg); }
.be-ico { width: 58px; height: 58px; border-radius: 18px; margin: 0 auto 14px; display: flex; align-items: center; justify-content: center; background: var(--pink-soft); color: var(--pink); }
.be-card h1 { margin: 0 0 10px; font-size: 19px; font-weight: 800; color: var(--text); }
.be-msg { margin: 0 0 10px; padding: 10px 12px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); font-size: 12px; line-height: 1.65; color: var(--danger, var(--pink)); word-break: break-word; text-align: left; font-family: ui-monospace, "Cascadia Code", monospace; max-height: 140px; overflow: auto; }
.be-tip { margin: 0 0 18px; font-size: 12px; line-height: 1.7; color: var(--muted); }
.be-actions { display: flex; justify-content: center; gap: 8px; flex-wrap: wrap; }

@media (max-width: 820px) {
  .left-slot { max-width: 260px; }
}
</style>