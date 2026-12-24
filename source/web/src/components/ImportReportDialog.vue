<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="open" class="ir-mask" data-testid="import-report" @mousedown.self="closeImportReport">
        <div ref="panelRef" class="ir-panel" role="dialog" aria-modal="true" aria-label="导入结果报告" @mousedown.stop>
          <header class="ir-head">
            <span class="ir-logo"><AlertTriangle :size="18" /></span>
            <div class="ir-head-main">
              <span class="ir-kicker">导入结果</span>
              <h3>{{ state.importReport.title || '导入失败' }}</h3>
            </div>
            <button class="ir-close" title="关闭" data-testid="import-report-close" @click="closeImportReport"><X :size="16" /></button>
          </header>

          <div class="ir-body">
            <p class="ir-summary">共 {{ state.importReport.items.length }} 个文件未导入成功，下面列出文件名与原因；已成功的资料已整理为笔记，可在列表中查看。</p>
            <div v-if="!state.importReport.items.length" class="ir-empty">没有失败项</div>
            <ul v-else class="ir-list">
              <li v-for="(row, i) in state.importReport.items" :key="i" class="ir-row" :data-testid="'import-report-row-' + i">
                <span class="ir-name" :title="row.name">{{ row.name }}</span>
                <span class="ir-error">{{ row.error }}</span>
              </li>
            </ul>
            <div class="ir-tip">提示：图片可尝试更换更清晰的截图后重新导入；文本文件请确认编码为 UTF-8 或 GBK 且未被占用。</div>
          </div>

          <footer class="ir-foot">
            <button class="btn primary" data-testid="import-report-ok" @click="closeImportReport">知道了</button>
          </footer>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { computed, ref, onMounted, onBeforeUnmount } from 'vue'
import { AlertTriangle, X } from 'lucide-vue-next'
import { state, closeImportReport } from '../store.js'
import { useDialogFocusTrap } from '../lib/focusTrap.js'

const open = computed(() => !!state.importReport.open)
const panelRef = ref(null)
useDialogFocusTrap(panelRef, open)

function onKeydown(e) {
  if (!open.value) return
  if (e.isComposing) return
  if (e.key === 'Escape') {
    e.preventDefault(); e.stopImmediatePropagation && e.stopImmediatePropagation()
    closeImportReport()
  }
}
onMounted(() => window.addEventListener('keydown', onKeydown, true))
onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown, true))
</script>

<style scoped>
.ir-mask { position: fixed; inset: 0; z-index: 560; display: flex; align-items: center; justify-content: center; padding: 20px; background: rgba(6, 8, 16, .62); backdrop-filter: blur(7px); }
.ir-panel { width: min(520px, 100%); max-height: calc(100vh - 40px); display: flex; flex-direction: column; overflow: hidden; border-radius: 18px; background: linear-gradient(160deg, var(--card, #181c2d), var(--bg, #111422)); border: 1px solid var(--line-strong, rgba(180, 161, 255, .28)); box-shadow: 0 26px 70px rgba(0, 0, 0, .5); color: var(--text, #eceaf8); }
.ir-head { display: flex; align-items: flex-start; gap: 11px; padding: 16px 18px 12px; border-bottom: 1px solid var(--line, rgba(255, 255, 255, .08)); }
.ir-logo { width: 36px; height: 36px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: var(--pink-soft, rgba(245, 138, 168, .14)); color: var(--danger, #f58aa8); }
.ir-head-main { flex: 1; min-width: 0; }
.ir-kicker { display: block; font-size: 10px; font-weight: 800; letter-spacing: .1em; color: var(--accent, #b4a1ff); margin-bottom: 2px; }
.ir-head h3 { margin: 0; font-size: 16px; font-weight: 800; letter-spacing: -.01em; }
.ir-close { width: 28px; height: 28px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted, #a9adc7); flex-shrink: 0; }
.ir-close:hover { background: var(--field, rgba(255, 255, 255, .07)); color: var(--text, #fff); }
.ir-body { padding: 14px 18px 6px; overflow-y: auto; display: flex; flex-direction: column; gap: 10px; }
.ir-summary { margin: 0; font-size: 12.5px; line-height: 1.65; color: var(--muted, #a9adc7); }
.ir-empty { padding: 18px 10px; text-align: center; font-size: 12.5px; color: var(--faint, #8e93ad); }
.ir-list { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
.ir-row { display: flex; flex-direction: column; gap: 3px; padding: 9px 11px; border-radius: 11px; background: var(--field, rgba(255, 255, 255, .04)); border: 1px solid var(--line, rgba(255, 255, 255, .1)); }
.ir-name { font-size: 12.5px; font-weight: 700; color: var(--text, #eceaf8); word-break: break-all; }
.ir-error { font-size: 11.5px; line-height: 1.55; color: var(--danger, #f58aa8); word-break: break-word; }
.ir-tip { font-size: 10.5px; line-height: 1.6; color: var(--faint, #8e93ad); }
.ir-foot { display: flex; justify-content: flex-end; gap: 8px; padding: 12px 18px 15px; border-top: 1px solid var(--line, rgba(255, 255, 255, .07)); }
</style>
