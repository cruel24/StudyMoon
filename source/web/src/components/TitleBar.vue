<template>
  <header class="titlebar" @mousedown="onDown" @dblclick="onDbl">
    <div class="tb-brand" :class="{ 'no-drag': true }">
      <button class="icon-btn sm" :title="state.ui.leftCollapsed ? '展开侧边栏' : '收起侧边栏'" @click="toggleLeft">
        <PanelLeftOpen v-if="state.ui.leftCollapsed" :size="16" />
        <PanelLeftClose v-else :size="16" />
      </button>
      <span class="brand-mark">
        <svg viewBox="0 0 24 24" width="16" height="16" fill="none">
          <path d="M20.4 14.2A8.6 8.6 0 0 1 9.8 3.6 8.8 8.8 0 1 0 20.4 14.2Z" fill="currentColor"/>
          <path d="M17.2 4.3l.7 1.7 1.7.7-1.7.7-.7 1.7-.7-1.7-1.7-.7 1.7-.7.7-1.7Z" fill="currentColor" opacity=".85"/>
        </svg>
      </span>
      <span class="brand-text">星月学习工作台</span>
      <button class="ver-pill" :title="'查看 ' + appVersion + ' 更新公告'" @click="openAnnouncement">{{ appVersion }}</button>
    </div>
    <div class="tb-drag">
      <span class="tb-stars" aria-hidden="true">✦</span>
      <span class="tb-tip">知识不必一次记住，只要每次都能找到</span>
    </div>
    <div class="tb-actions no-drag">
      <span v-if="state.save.status === 'saved'" class="tb-save"><Check :size="12"/> 本地已保存</span>
      <span v-else-if="state.save.status === 'saving'" class="tb-save"><LoaderCircle :size="12" class="spin"/> 保存中</span>
      <span v-else-if="state.save.status === 'dirty'" class="tb-save"><Circle :size="8" fill="currentColor"/> 编辑中</span>
      <span v-else class="tb-save err"><CircleAlert :size="12"/> 未保存</span>
      <button class="win-btn" title="最小化" @click.stop="host.minimize()"><Minus :size="15"/></button>
      <button class="win-btn" title="最大化 / 还原" @click.stop="host.toggleMaximize()"><Square :size="12"/></button>
      <button class="win-btn close" title="关闭" @click.stop="host.closeWindow()"><X :size="16"/></button>
    </div>
  </header>
</template>

<script setup>
import { PanelLeftOpen, PanelLeftClose, Minus, Square, X, Check, LoaderCircle, Circle, CircleAlert } from 'lucide-vue-next'
import { state, toggleLeft, openAnnouncement } from '../store.js'
import { host } from '../lib/bridge.js'
import { APP_VERSION as appVersion } from '../lib/stages.js'

function onDown(e) {
  if (e.button !== 0) return
  if (e.target.closest('button, input, .no-drag, a')) return
  host.dragWindow()
}
function onDbl(e) {
  if (e.target.closest('button, input, .no-drag, a')) return
  host.toggleMaximize()
}
</script>

<style scoped>
.titlebar {
  height: 42px; flex-shrink: 0; display: flex; align-items: center; gap: 10px; padding-left: 10px;
  background: linear-gradient(180deg, var(--side-2), var(--side)); border-bottom: 1px solid var(--line);
  position: relative; z-index: 30; user-select: none;
}
.tb-brand { display: flex; align-items: center; gap: 8px; width: calc(var(--left-w, 256px) - 10px); min-width: 0; transition: width var(--t-slow) var(--ease); }
.brand-mark { display: inline-flex; color: var(--accent); filter: drop-shadow(0 0 8px rgba(180,161,255,.45)); }
.brand-text { font-size: 13px; font-weight: 700; letter-spacing: .02em; white-space: nowrap; color: var(--text); }
.ver-pill { font-size: 10px; padding: 2px 6px; border-radius: 5px; background: var(--accent-soft); color: var(--accent); font-weight: 700; letter-spacing: .02em; cursor: pointer; transition: filter var(--t-fast); }
.ver-pill:hover { filter: brightness(1.12); }
.tb-drag { flex: 1; height: 100%; display: flex; align-items: center; justify-content: center; gap: 8px; min-width: 40px; cursor: default; }
.tb-stars { color: var(--accent); opacity: .55; font-size: 11px; }
.tb-tip { font-size: 11.5px; color: var(--faint); letter-spacing: .04em; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.tb-actions { display: flex; align-items: center; gap: 2px; height: 100%; padding-right: 4px; }
.tb-save { display: inline-flex; align-items: center; gap: 5px; font-size: 11.5px; color: var(--muted); margin-right: 10px; white-space: nowrap; }
.tb-save.err { color: var(--danger); }
.win-btn { width: 40px; height: 30px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted); transition: background var(--t-fast), color var(--t-fast); }
.win-btn:hover { background: var(--accent-soft); color: var(--text); }
.win-btn.close:hover { background: #e5484d; color: #fff; }
@media (max-width: 1080px) { .tb-tip { display: none; } .brand-text { display: none; } .ver-pill { display: none; } }
</style>