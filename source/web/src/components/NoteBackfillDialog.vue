<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="open" class="bf-mask" data-testid="note-backfill" @mousedown.self="closeBackfill">
        <div ref="panelRef" class="bf-panel" role="dialog" aria-modal="true" aria-label="回填笔记结构" @mousedown.stop>
          <header class="bf-head">
            <span class="bf-logo"><Wand2 :size="18" /></span>
            <div class="bf-head-main">
              <span class="bf-kicker">结构回填</span>
              <h3>补齐这篇笔记缺失的标题、学科与知识点</h3>
            </div>
            <button class="bf-close" title="关闭" data-testid="backfill-close" @click="closeBackfill"><X :size="16" /></button>
          </header>

          <div class="bf-body">
            <!-- 加载态 -->
            <div v-if="busy" class="bf-state">
              <span class="spinner"></span>
              <p>正在分析笔记结构与字段完整性…</p>
            </div>

            <!-- 失败态 -->
            <div v-else-if="error" class="bf-state bf-error-state">
              <AlertTriangle :size="22" />
              <p>{{ error }}</p>
            </div>

            <!-- 空状态：结构已完整 -->
            <div v-else-if="empty" class="bf-state bf-empty-state">
              <CheckCircle2 :size="22" />
              <p>当前笔记标题、学科等结构字段已就位，没有需要回填的内容。</p>
            </div>

            <template v-else-if="proposed">
              <div class="bf-proposed">
                <div class="bf-row">
                  <span class="bf-label">标题</span>
                  <span class="bf-value">{{ proposed.title || '—' }}</span>
                </div>
                <div class="bf-row">
                  <span class="bf-label">学科</span>
                  <span class="bf-value">{{ proposed.subject || '—' }}</span>
                </div>
                <div class="bf-row">
                  <span class="bf-label">章节</span>
                  <span class="bf-value">{{ proposed.chapter || '未分类' }}</span>
                </div>
                <div class="bf-row" v-if="knowledgePoints.length">
                  <span class="bf-label">知识点</span>
                  <span class="bf-value bf-tags">
                    <span v-for="k in knowledgePoints" :key="k" class="bf-tag">#{{ k }}</span>
                  </span>
                </div>
              </div>

              <div class="bf-validation">
                <div class="bf-vhead">
                  <span class="bf-vtitle">字段校验</span>
                  <span class="bf-completeness" :title="'完整度 ' + Math.round(completeness * 100) + '%'">完整度 {{ Math.round(completeness * 100) }}%</span>
                </div>
                <p v-if="summary" class="bf-summary">{{ summary }}</p>
                <ul v-if="issues.length" class="bf-issues">
                  <li v-for="(it, i) in issues" :key="'e' + i" class="bf-issue bf-issue-error" :data-testid="'backfill-issue-' + i">
                    <AlertTriangle :size="12" /><span>{{ labelOf(it.field) }}：{{ it.message }}</span>
                  </li>
                </ul>
                <ul v-if="warnings.length" class="bf-issues">
                  <li v-for="(it, i) in warnings" :key="'w' + i" class="bf-issue bf-issue-warn">
                    <Info :size="12" /><span>{{ labelOf(it.field) }}：{{ it.message }}</span>
                  </li>
                </ul>
                <p v-if="missingFields.length" class="bf-missing">尚缺字段：{{ missingFields.map(labelOf).join('、') }}</p>
                <p v-if="!issues.length && !warnings.length && !missingFields.length" class="bf-ok">必填字段齐全，未发现公式或重复风险提醒。</p>
              </div>

              <p class="bf-note">仅回填当前为空、且你没有手动填写过的字段；手动改过的标题 / 学科 / 标签会被保留，不会被覆盖。</p>
            </template>
          </div>

          <footer class="bf-foot">
            <button class="btn" data-testid="backfill-cancel" @click="closeBackfill">取消</button>
            <button class="btn primary" data-testid="backfill-apply" :disabled="busy || !proposed || empty" @click="applyBackfill">应用回填</button>
          </footer>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { computed, ref, onMounted, onBeforeUnmount } from 'vue'
import { Wand2, X, AlertTriangle, CheckCircle2, Info } from 'lucide-vue-next'
import { state, closeBackfill, applyBackfill } from '../store.js'
import { useDialogFocusTrap } from '../lib/focusTrap.js'

const open = computed(() => !!state.backfill.open)
const panelRef = ref(null)
useDialogFocusTrap(panelRef, open)
const proposed = computed(() => state.backfill.proposed)
const busy = computed(() => !!state.backfill.busy)
const error = computed(() => state.backfill.error)
const empty = computed(() => !!state.backfill.empty)
const issues = computed(() => state.backfill.issues || [])
const warnings = computed(() => state.backfill.warnings || [])
const missingFields = computed(() => state.backfill.missingFields || [])
const completeness = computed(() => Number(state.backfill.completeness) || 0)
const knowledgePoints = computed(() => {
  const kp = proposed.value && proposed.value.knowledge_points
  return Array.isArray(kp) ? kp.map(String).filter(Boolean).slice(0, 8) : []
})

const FIELD_LABELS = {
  title: '标题', subject: '学科', chapter: '章节', original_question: '原题', user_answer: '我的答案',
  correct_answer: '参考答案', knowledge_points: '知识点', reasoning_steps: '推导步骤', common_mistakes: '易错点',
  formulas: '公式', related_notes: '关联笔记', practice_questions: '自测题', sources: '来源', duplicate: '重复检测'
}
function labelOf(f) { return FIELD_LABELS[f] || f || '字段' }

function onKeydown(e) {
  if (!open.value) return
  if (e.isComposing) return
  if (e.key === 'Escape') {
    e.preventDefault(); e.stopImmediatePropagation && e.stopImmediatePropagation()
    closeBackfill()
  }
}
onMounted(() => window.addEventListener('keydown', onKeydown, true))
onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown, true))
</script>

<style scoped>
.bf-mask { position: fixed; inset: 0; z-index: 560; display: flex; align-items: center; justify-content: center; padding: 20px; background: rgba(6, 8, 16, .62); backdrop-filter: blur(7px); }
.bf-panel { width: min(540px, 100%); max-height: calc(100vh - 40px); display: flex; flex-direction: column; overflow: hidden; border-radius: 18px; background: linear-gradient(160deg, var(--card, #181c2d), var(--bg, #111422)); border: 1px solid var(--line-strong, rgba(180, 161, 255, .28)); box-shadow: 0 26px 70px rgba(0, 0, 0, .5); color: var(--text, #eceaf8); }
.bf-head { display: flex; align-items: flex-start; gap: 11px; padding: 16px 18px 12px; border-bottom: 1px solid var(--line, rgba(255, 255, 255, .08)); }
.bf-logo { width: 36px; height: 36px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: var(--accent-soft, rgba(180, 161, 255, .16)); color: var(--accent, #b4a1ff); }
.bf-head-main { flex: 1; min-width: 0; }
.bf-kicker { display: block; font-size: 10px; font-weight: 800; letter-spacing: .1em; color: var(--accent, #b4a1ff); margin-bottom: 2px; }
.bf-head h3 { margin: 0; font-size: 16px; font-weight: 800; letter-spacing: -.01em; }
.bf-close { width: 28px; height: 28px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted, #a9adc7); flex-shrink: 0; }
.bf-close:hover { background: var(--field, rgba(255, 255, 255, .07)); color: var(--text, #fff); }
.bf-body { padding: 14px 18px 6px; overflow-y: auto; display: flex; flex-direction: column; gap: 12px; }
.bf-state { display: flex; flex-direction: column; align-items: center; gap: 9px; padding: 26px 12px; text-align: center; color: var(--muted, #a9adc7); }
.bf-state p { margin: 0; font-size: 12.5px; line-height: 1.65; }
.bf-error-state { color: var(--danger, #f58aa8); }
.bf-empty-state { color: var(--mint, #66d9b7); }
.spinner { width: 22px; height: 22px; border-radius: 50%; border: 2.5px solid var(--line, rgba(255,255,255,.12)); border-top-color: var(--accent, #b4a1ff); animation: bf-spin .8s linear infinite; }
@keyframes bf-spin { to { transform: rotate(360deg); } }
.bf-proposed { display: flex; flex-direction: column; gap: 8px; padding: 11px 12px; border-radius: 12px; background: var(--field, rgba(255, 255, 255, .04)); border: 1px solid var(--line, rgba(255, 255, 255, .1)); }
.bf-row { display: flex; align-items: flex-start; gap: 10px; font-size: 12.5px; }
.bf-label { width: 44px; flex-shrink: 0; color: var(--faint, #8e93ad); }
.bf-value { flex: 1; min-width: 0; color: var(--text, #eceaf8); word-break: break-word; }
.bf-tags { display: flex; flex-wrap: wrap; gap: 5px; }
.bf-tag { padding: 2px 8px; border-radius: 99px; background: var(--accent-softer, rgba(180, 161, 255, .1)); font-size: 11px; color: var(--accent, #b4a1ff); }
.bf-validation { display: flex; flex-direction: column; gap: 7px; }
.bf-vhead { display: flex; align-items: center; justify-content: space-between; }
.bf-vtitle { font-size: 12px; font-weight: 700; color: var(--text-2, #cfd2e6); }
.bf-completeness { font-size: 11px; color: var(--faint, #8e93ad); }
.bf-summary { margin: 0; font-size: 11.5px; color: var(--muted, #a9adc7); }
.bf-issues { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 5px; }
.bf-issue { display: flex; align-items: flex-start; gap: 6px; font-size: 11.5px; line-height: 1.55; }
.bf-issue svg { flex-shrink: 0; margin-top: 2px; }
.bf-issue-error { color: var(--danger, #f58aa8); }
.bf-issue-warn { color: var(--amber, #e8c477); }
.bf-missing { margin: 0; font-size: 11px; color: var(--faint, #8e93ad); }
.bf-ok { margin: 0; font-size: 11.5px; color: var(--mint, #66d9b7); }
.bf-note { margin: 0; font-size: 10.5px; line-height: 1.6; color: var(--faint, #8e93ad); }
.bf-foot { display: flex; justify-content: flex-end; gap: 8px; padding: 12px 18px 15px; border-top: 1px solid var(--line, rgba(255, 255, 255, .07)); }
.bf-foot .btn[disabled] { opacity: .5; cursor: not-allowed; }
</style>
