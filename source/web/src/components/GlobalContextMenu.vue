<template>
  <Teleport to="body">
    <Transition name="gctx-pop">
      <div
        v-if="contextMenu.open"
        ref="menuEl"
        class="gctx-menu"
        :class="'tone-' + contextMenu.tone"
        :style="{ width: contextMenu.width + 'px', left: pos.left + 'px', top: pos.top + 'px' }"
        role="menu"
        data-testid="global-context-menu"
        @contextmenu.prevent.stop
        @pointerdown.stop
      >
        <div class="gctx-head">
          <span class="gctx-orb"><component :is="contextMenu.icon || MousePointer2" :size="16" /></span>
          <div class="gctx-head-text">
            <b>{{ contextMenu.title }}</b>
            <small v-if="contextMenu.subtitle">{{ contextMenu.subtitle }}</small>
          </div>
          <span class="gctx-head-dot"></span>
        </div>

        <div class="gctx-list" role="none">
          <template v-for="(it, idx) in contextMenu.items" :key="idx">
            <div v-if="it.sep" class="gctx-sep" role="separator"></div>
            <div v-else-if="it.group" class="gctx-group">{{ it.group }}</div>
            <button
              v-else
              type="button"
              class="gctx-item"
              :class="{ active: activeIndex === idx, danger: it.danger, disabled: it.disabled, checked: it.checked }"
              :disabled="!!it.disabled"
              role="menuitem"
              @mouseenter="onItemHover(idx)"
              @mousedown.prevent
              @click="runItem(it)"
            >
              <span class="gctx-ico"><component :is="it.icon" v-if="it.icon" :size="15" /></span>
              <span class="gctx-txt">
                <b>{{ it.label }}</b>
                <small v-if="it.desc">{{ it.desc }}</small>
              </span>
              <span v-if="it.badge" class="gctx-badge">{{ it.badge }}</span>
              <Check v-if="it.checked" :size="14" class="gctx-check" />
              <span v-else-if="it.shortcut" class="gctx-kbd">{{ it.shortcut }}</span>
            </button>
          </template>
        </div>

        <div class="gctx-foot">
          <span class="gctx-foot-brand"><i></i>星月右键菜单</span>
          <span><kbd>↑↓</kbd> 选择 <kbd>Enter</kbd> 确认 <kbd>Esc</kbd> 关闭</span>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, nextTick, watch, onMounted, onBeforeUnmount } from 'vue'
import {
  MousePointer2, Check, Copy, Scissors, ClipboardPaste, TextSelect, Sparkles, Search, House, Command,
  FilePlus2, SunMoon, Save, Settings, FolderOpen, Minus, Square, X, Image as ImageIcon
} from 'lucide-vue-next'
import {
  contextMenu, closeContextMenu, openContextMenu, selectedTextAt, editableTargetAt,
  editableSelection, insertIntoEditable, deleteEditableSelection, selectAllEditable
} from '../lib/contextMenu.js'
import {
  state, copyText, readClipboardText, toast, toggleTheme, flushSave, flushDocSaves, newNote, setView, runAi, toggleRight,
  openImagePreview
} from '../store.js'
import { host } from '../lib/bridge.js'

const menuEl = ref(null)
const pos = ref({ left: 0, top: 0 })
const activeIndex = ref(-1)
let mounted = false

function isSelectable(it) {
  return !!(it && !it.sep && !it.group && !it.disabled)
}

function firstSelectable() {
  return contextMenu.value.items.findIndex(isSelectable)
}

function moveActive(dir) {
  const list = contextMenu.value.items
  if (!list.length) return
  let i = activeIndex.value
  if (!isSelectable(list[i])) i = dir > 0 ? -1 : list.length
  for (let n = 0; n < list.length; n++) {
    i = (i + dir + list.length) % list.length
    if (isSelectable(list[i])) {
      activeIndex.value = i
      nextTick(() => {
        const el = menuEl.value && menuEl.value.querySelectorAll('.gctx-item')[i]
        if (el && el.scrollIntoView) el.scrollIntoView({ block: 'nearest' })
      })
      return
    }
  }
}

function onItemHover(idx) {
  if (isSelectable(contextMenu.value.items[idx])) activeIndex.value = idx
}

function runItem(it) {
  if (!it || it.disabled || typeof it.action !== 'function') return
  const fn = it.action
  closeContextMenu()
  setTimeout(() => {
    try {
      const ret = fn()
      if (ret && typeof ret.then === 'function') {
        ret.catch((e) => { console.error('context menu action failed', e); toast('操作失败：' + (e && e.message ? e.message : e), 'error') })
      }
    } catch (e) { console.error('context menu action failed', e); toast('操作失败：' + (e && e.message ? e.message : e), 'error') }
  }, 0)
}

function clampPosition(x, y) {
  const el = menuEl.value
  const vw = window.innerWidth || 1024
  const vh = window.innerHeight || 768
  const w = (el && el.offsetWidth) || contextMenu.value.width || 286
  const h = (el && el.offsetHeight) || 320
  let left = x
  let top = y
  if (left + w > vw - 8) left = x - w
  if (top + h > vh - 8) top = vh - h - 8
  left = Math.max(8, Math.min(left, vw - w - 8))
  top = Math.max(8, Math.min(top, vh - h - 8))
  pos.value = { left: Math.round(left), top: Math.round(top) }
}

watch(
  () => contextMenu.value.key,
  async () => {
    activeIndex.value = -1
    pos.value = { left: contextMenu.value.x, top: contextMenu.value.y }
    await nextTick()
    clampPosition(contextMenu.value.x, contextMenu.value.y)
  },
  { flush: 'post' }
)

// ---------- 通用文本 / 编辑 / 快速导航菜单 ----------
async function copySelected(text, message = '已复制选中内容') {
  await copyText(text, { message })
}

function askAiExplain(text) {
  const s = String(text || '').trim()
  if (!s) { toast('没有选中的文字', 'info'); return }
  toggleRight(true)
  runAi('followup', {
    selection: s,
    question: '请解释我选中的这段内容：先用一句话说清结论，再分点讲解原理、推导过程和易错提醒。'
  })
}

function searchInNotes(text) {
  const clean = String(text || '').replace(/\s+/g, ' ').trim().slice(0, 80)
  if (!clean) return
  setView('notes')
  state.nav.search = clean
  toast('已在笔记中搜索选中内容', 'info')
}

function maskSelection(text) {
  const s = String(text || '').trim()
  if (!s) return ''
  return s.length > 26 ? s.slice(0, 26) + '…' : s
}

function appendSelectionItems(items, sel) {
  if (!sel || !sel.trim()) return
  items.push({ group: '选中内容 · ' + maskSelection(sel) })
  items.push({ label: '复制选中内容', desc: '复制当前高亮的文字', icon: Copy, shortcut: 'Ctrl+C', action: () => copySelected(sel) })
  items.push({ label: '用星月助手解释', desc: '发送到右侧 AI，讲解原理与易错点', icon: Sparkles, action: () => askAiExplain(sel) })
  items.push({ label: '在笔记中搜索', desc: '用选中文字筛选笔记列表', icon: Search, action: () => searchInNotes(sel) })
}

function buildEditableItems(sel, el) {
  const items = []
  items.push({ group: '文本编辑' })
  items.push({ label: '剪切', desc: sel ? '复制并删除已选中的文字' : '请先选中文字', icon: Scissors, shortcut: 'Ctrl+X', disabled: !sel, action: async () => { const ok = await copyText(sel, { silent: true }); if (ok) deleteEditableSelection(el) } })
  items.push({ label: '复制', desc: sel ? '复制已选中的文字' : '请先选中文字', icon: Copy, shortcut: 'Ctrl+C', disabled: !sel, action: () => copySelected(sel, '已复制文字') })
  items.push({ label: '粘贴', desc: '从剪贴板粘贴到光标位置', icon: ClipboardPaste, shortcut: 'Ctrl+V', action: async () => { const t = await readClipboardText(); if (!t) { toast('剪贴板中没有可粘贴的文字', 'info'); return } insertIntoEditable(el, t) } })
  items.push({ label: '全选文本', desc: '选中输入框中的全部文字', icon: TextSelect, shortcut: 'Ctrl+A', action: () => selectAllEditable(el) })
  if (sel) {
    items.push({ label: '删除选中文字', desc: '只删除选区，不写入剪贴板', icon: X, danger: true, action: () => deleteEditableSelection(el) })
    items.push({ sep: true })
    items.push({ label: '用星月助手解释', desc: '解释选中文字的原理与易错点', icon: Sparkles, action: () => askAiExplain(sel) })
  }
  return items
}

function buildWindowItems() {
  return [
    { group: '窗口' },
    { label: '最小化', icon: Minus, action: () => host.minimize() },
    { label: '最大化 / 还原', icon: Square, action: () => host.toggleMaximize() },
    { label: '关闭窗口', icon: X, danger: true, action: () => host.closeWindow() }
  ]
}

function buildDefaultMenu(e) {
  const target = e.target && e.target.nodeType === 1 ? e.target : (e.target ? e.target.parentElement : null)
  const editable = editableTargetAt(target)
  const sel = editable ? editableSelection(editable) : selectedTextAt(target)
  const inTitlebar = !!(target && target.closest && target.closest('.titlebar'))

  // 图片：系统内资源图片右击可打开灯箱
  const img = target && target.closest ? target.closest('img') : null
  if (img) {
    const src = String(img.currentSrc || img.src || '')
    const m = src.match(/media\.studymoon\.local\/(.+)$/)
    if (m) {
      openContextMenu(e, {
        title: img.alt || '图片预览',
        subtitle: '右键图片 · 可查看大图',
        icon: ImageIcon,
        tone: 'blue',
        items: [
          { group: '图片' },
          { label: '查看大图', desc: '在灯箱中缩放查看原图', icon: ImageIcon, action: () => openImagePreview({ title: img.alt || '图片预览', images: [{ rel: decodeURIComponent(m[1].split('?')[0]), caption: img.alt || '原图' }] }) }
        ]
      })
      return
    }
  }

  let items = []
  let title = '快捷操作'
  let subtitle = '右键菜单 · 常用动作一站直达'
  let icon = MousePointer2
  let tone = 'violet'

  if (inTitlebar) {
    items.push(...buildWindowItems(), { sep: true })
    title = '窗口与快捷操作'
    subtitle = 'StudyMoon 星月学习工作台'
    icon = MousePointer2
  }
  if (editable) {
    items.push(...buildEditableItems(sel, editable), { sep: true })
    title = '文本编辑'
    subtitle = state.nav.view === 'docs' ? '输入框快捷编辑' : '剪切、复制、粘贴与全选'
  } else if (sel && sel.trim()) {
    appendSelectionItems(items, sel)
    items.push({ sep: true })
    title = '选中文本'
    subtitle = maskSelection(sel)
    icon = TextSelect
  }

  items.push(
    { group: '快捷导航' },
    { label: '回到首页', desc: '打开学习总览与继续上次资料', icon: House, action: () => setView('home') },
    { label: '打开命令面板', desc: '搜索笔记、资料、错题与功能', icon: Command, shortcut: 'Ctrl+K', action: () => { state.modals.command = true } },
    { label: '新建笔记', desc: '创建一篇空白笔记', icon: FilePlus2, shortcut: 'Ctrl+N', action: () => newNote() },
    { label: '切换深浅主题', desc: state.ui.theme === 'dark' ? '当前深色 · 切到浅色' : '当前浅色 · 切到深色', icon: SunMoon, action: () => toggleTheme() },
    { label: '保存当前内容', desc: '立即冲刷编辑与资料进度', icon: Save, shortcut: 'Ctrl+S', action: async () => {
      try {
        const [okNote] = await Promise.all([flushSave(), flushDocSaves()])
        if (okNote === false) toast('保存失败：' + (state.save.error || '请检查数据目录权限'), 'error')
        else toast('已保存当前内容', 'success')
      } catch (e) { toast('保存失败：' + (e && e.message ? e.message : e), 'error') }
    } },
    { label: '打开设置', desc: '模型、快捷键、外观与数据', icon: Settings, action: () => { state.modals.settings = true } }
  )
  if (state.nav.view !== 'docs') {
    items.splice(items.findIndex(x => x && x.label === '打开命令面板') + 1, 0, { label: '打开资料库', desc: '回到 PDF / Word 资料与刷题', icon: FolderOpen, action: () => setView('docs') })
  }

  openContextMenu(e, { title, subtitle, icon, tone, items })
}

function onWindowContextMenu(e) {
  if (contextMenu.value.open) closeContextMenu()
  if (e.defaultPrevented) return
  if (e.target && e.target.closest && e.target.closest('.gctx-menu')) return
  buildDefaultMenu(e)
}

function onDocPointerDown(e) {
  if (!contextMenu.value.open) return
  if (menuEl.value && menuEl.value.contains(e.target)) return
  closeContextMenu()
}

function onWindowKeyDown(e) {
  if (!contextMenu.value.open) return
  if (e.isComposing) return
  if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); closeContextMenu(); return }
  if (e.key === 'ArrowDown') { e.preventDefault(); e.stopPropagation(); moveActive(1); return }
  if (e.key === 'ArrowUp') { e.preventDefault(); e.stopPropagation(); moveActive(-1); return }
  if (e.key === 'Enter') {
    const it = contextMenu.value.items[activeIndex.value]
    if (isSelectable(it)) { e.preventDefault(); e.stopPropagation(); runItem(it) }
  }
}

function onWindowBlur() { closeContextMenu() }
function onWindowResize() { closeContextMenu() }
function onWindowScroll(e) {
  if (!contextMenu.value.open) return
  if (menuEl.value && menuEl.value.contains(e.target)) return
  closeContextMenu()
}

onMounted(() => {
  mounted = true
  window.addEventListener('contextmenu', onWindowContextMenu)
  document.addEventListener('pointerdown', onDocPointerDown, true)
  window.addEventListener('keydown', onWindowKeyDown, true)
  window.addEventListener('blur', onWindowBlur)
  window.addEventListener('resize', onWindowResize)
  window.addEventListener('scroll', onWindowScroll, true)
})
onBeforeUnmount(() => {
  mounted = false
  window.removeEventListener('contextmenu', onWindowContextMenu)
  document.removeEventListener('pointerdown', onDocPointerDown, true)
  window.removeEventListener('keydown', onWindowKeyDown, true)
  window.removeEventListener('blur', onWindowBlur)
  window.removeEventListener('resize', onWindowResize)
  window.removeEventListener('scroll', onWindowScroll, true)
})

// 暴露给测试脚本读取当前菜单状态（不影响正常交互）
if (typeof window !== 'undefined') {
  window.__smContextMenu = { state: contextMenu, close: closeContextMenu, mounted: () => mounted }
}
</script>

<style scoped>
.gctx-menu {
  position: fixed; z-index: 700; max-height: calc(100vh - 16px); display: flex; flex-direction: column;
  padding: 6px; border-radius: 16px; border: 1px solid var(--line-strong);
  background: color-mix(in srgb, var(--card) 94%, transparent);
  box-shadow: var(--shadow-lg), 0 0 0 1px rgba(0, 0, 0, .08), inset 0 1px 0 rgba(255, 255, 255, .06);
  backdrop-filter: blur(18px) saturate(1.15); user-select: none; color: var(--text);
  transform-origin: top left; overflow: hidden;
}
.gctx-head { display: flex; align-items: center; gap: 9px; padding: 7px 7px 8px; flex-shrink: 0; }
.gctx-orb {
  width: 32px; height: 32px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center;
  flex-shrink: 0; color: var(--accent); background: linear-gradient(145deg, var(--accent-soft), var(--accent-softer));
  border: 1px solid var(--line-strong); box-shadow: inset 0 1px 0 rgba(255, 255, 255, .08);
}
.gctx-menu.tone-blue .gctx-orb { color: var(--blue); background: var(--blue-soft); }
.gctx-menu.tone-mint .gctx-orb { color: var(--mint); background: var(--mint-soft); }
.gctx-menu.tone-amber .gctx-orb { color: var(--amber); background: var(--amber-soft); }
.gctx-menu.tone-danger .gctx-orb { color: var(--danger); background: var(--pink-soft); }
.gctx-head-text { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 1px; }
.gctx-head-text b { font-size: 12.5px; font-weight: 750; letter-spacing: .01em; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; color: var(--text); }
.gctx-head-text small { font-size: 10.5px; color: var(--faint); line-height: 1.35; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.gctx-head-dot { width: 6px; height: 6px; border-radius: 50%; background: var(--accent); opacity: .55; flex-shrink: 0; box-shadow: 0 0 8px var(--accent); margin-right: 4px; }
.gctx-list { overflow-y: auto; overscroll-behavior: contain; padding: 1px 1px 2px; scrollbar-gutter: stable; }
.gctx-group { padding: 6px 9px 3px; font-size: 10px; font-weight: 750; letter-spacing: .09em; color: var(--faint); text-transform: uppercase; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.gctx-sep { height: 1px; margin: 5px 7px; background: linear-gradient(90deg, transparent, var(--line-strong) 18%, var(--line-strong) 82%, transparent); }
.gctx-item {
  width: 100%; min-height: 36px; display: flex; align-items: center; gap: 10px; padding: 6px 9px; border-radius: 10px;
  text-align: left; color: var(--text-2); border: 1px solid transparent; transition: background var(--t-fast), color var(--t-fast), border-color var(--t-fast), transform 90ms ease;
}
.gctx-item.active:not(:disabled), .gctx-item:hover:not(:disabled) {
  background: linear-gradient(135deg, var(--accent-soft), var(--accent-softer)); color: var(--text); border-color: var(--line);
}
.gctx-item:active:not(:disabled) { transform: scale(.985); }
.gctx-item:disabled { opacity: .42; cursor: default; }
.gctx-item.danger { color: var(--danger); }
.gctx-item.danger.active:not(:disabled), .gctx-item.danger:hover:not(:disabled) { background: var(--pink-soft); border-color: color-mix(in srgb, var(--danger) 25%, transparent); }
.gctx-ico { width: 18px; height: 18px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; color: var(--muted); }
.gctx-item.active:not(:disabled) .gctx-ico, .gctx-item:hover:not(:disabled) .gctx-ico { color: var(--accent); }
.gctx-item.danger .gctx-ico, .gctx-item.danger.active .gctx-ico, .gctx-item.danger:hover .gctx-ico { color: var(--danger); }
.gctx-txt { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 1px; }
.gctx-txt b { font-size: 12.5px; font-weight: 600; line-height: 1.35; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.gctx-txt small { font-size: 10.5px; line-height: 1.35; color: var(--faint); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.gctx-kbd { flex-shrink: 0; font-size: 10px; color: var(--faint); padding: 2px 6px; border-radius: 5px; background: var(--field); border: 1px solid var(--line); font-variant-numeric: tabular-nums; }
.gctx-check { flex-shrink: 0; color: var(--accent); }
.gctx-badge { flex-shrink: 0; font-size: 10px; font-weight: 700; color: var(--accent); background: var(--accent-soft); border-radius: 99px; padding: 2px 7px; }
.gctx-foot { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 6px 8px 3px; margin-top: 2px; border-top: 1px solid var(--line); font-size: 9.5px; color: var(--faint); flex-shrink: 0; white-space: nowrap; }
.gctx-foot-brand { display: inline-flex; align-items: center; gap: 5px; letter-spacing: .03em; }
.gctx-foot-brand i { width: 5px; height: 5px; border-radius: 50%; background: var(--accent); opacity: .65; }
.gctx-foot kbd { font-family: inherit; padding: 1px 4px; border-radius: 4px; background: var(--field); border: 1px solid var(--line); font-size: 9px; margin-right: 1px; }

.gctx-pop-enter-active, .gctx-pop-leave-active { transition: opacity 120ms var(--ease), transform 140ms var(--ease); }
.gctx-pop-enter-from, .gctx-pop-leave-to { opacity: 0; transform: scale(.96) translateY(-4px); }
</style>