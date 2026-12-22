<template>
  <Teleport to="body">
    <div v-if="r && !showSettings && !state.modals.mistake" class="rs-overlay" data-testid="review-session" @click.self="tryExit">
      <div class="rs-modal" :class="{ done: finished }">
        <!-- top bar -->
        <div class="rs-top">
          <button class="icon-btn" title="返回复习总览（保留本次进度）" data-testid="rs-exit" @click="tryExit"><X :size="17" /></button>
          <div class="rs-progress-wrap">
            <div class="rs-progress-head">
              <span class="rs-progress-label"><b>{{ scopeName }}</b> <template v-if="resumed">· 已恢复上次进度</template> <template v-if="subjectFilter">· {{ subjectFilter }}</template></span>
              <span class="rs-progress-count" data-testid="rs-progress">{{ Math.min(r.index + 1, r.queueIds.length) }} / {{ r.queueIds.length }}<template v-if="r.queueIds.length && r.index < r.queueIds.length"> · 已评 {{ r.results.length }} 题</template></span>
            </div>
            <div class="rs-progress"><span :style="{ width: progressPct + '%' }"></span></div>
          </div>
          <div class="rs-timer" title="本轮用时"><Clock :size="12" /><span>{{ elapsedText }}</span></div>
          <button class="icon-btn" title="暂停并返回总览" @click="tryExit"><Pause :size="15" /></button>
        </div>

        <!-- finished summary -->
        <div v-if="finished" class="rs-done" data-testid="rs-done">
          <div class="rd-orb"><PartyPopper :size="32" /></div>
          <h2>本轮复习完成！</h2>
          <p class="rd-sub">共完成 {{ summary.total }} 次评分，用时 {{ elapsedText }}。{{ summary.again ? '答错的题已按记忆曲线缩短间隔，明天或稍后还会再见到它们。' : '全部记得很稳，继续保持！' }}</p>
          <div class="rd-grid">
            <div class="rd-card red"><b>{{ summary.again }}</b><span>完全不会</span></div>
            <div class="rd-card amber"><b>{{ summary.hard }}</b><span>有点模糊</span></div>
            <div class="rd-card green"><b>{{ summary.easy }}</b><span>已经掌握</span></div>
            <div class="rd-card accent"><b>{{ accuracy }}%</b><span>本轮正确率</span></div>
          </div>
          <div class="rd-note"><Sparkles :size="13" /> 已自动安排下次复习时间：答错约 10 分钟后重来，模糊题 1–3 天后再练，掌握题根据稳定性逐步拉长间隔。{{ dueLeft ? ` 今天还有 ${dueLeft} 道到期题可继续。` : '' }}</div>
          <div class="rd-actions">
            <button class="btn primary" data-testid="rs-finish" @click="finishAndClose"><Check :size="14" />完成并返回总览</button>
            <button class="btn" data-testid="rs-again-weak" :disabled="!hardCount" @click="restart('weak')"><Target :size="14" />再练一轮薄弱题</button>
            <button class="btn" @click="restart('due')"><RotateCcw :size="14" />继续今日到期</button>
          </div>
        </div>

        <!-- active card -->
        <div v-else-if="m" class="rs-body">
          <div class="rs-card-head">
            <div class="rs-tags">
              <span class="rs-subject" :style="{ '--sc': SUBJECT_COLORS[m.subject] || SUBJECT_COLORS['其他'] }">{{ m.subject || '其他' }}</span>
              <span v-if="m.chapter" class="rs-chapter">{{ m.chapter }}</span>
              <span v-for="t in curTags" :key="t" class="rs-tag" :class="{ hot: t === '顽固' || t === '连错', due: /^逾期/.test(t) }">{{ t }}</span>
              <span v-if="m.pinned" class="rs-tag pin"><Pin :size="9" />已置顶</span>
            </div>
            <div class="rs-meta-info">
              <span>优先级 {{ curScore }}</span><span>已复习 {{ m.reps || 0 }} 轮</span><span>{{ masteryText }}</span><span>错 {{ m.errorCount || 1 }} 次</span>
            </div>
          </div>

          <div class="rs-question-row">
            <div class="rs-question-main">
              <MathText :text="m.question || m.title || '（未填写题干）'" class="rs-question" />
              <div v-if="m.image" class="rs-image"><img :src="assetUrl(m.image)" alt="题目截图" /></div>
            </div>
            <div class="rs-side-info">
              <div class="rs-tip-card">
                <div class="rs-tip-title"><Lightbulb :size="13" /> 学科复习提示 · {{ m.subject || '其他' }}</div>
                <p>{{ tips[0] }}</p>
                <p v-if="tips[1]" class="second">{{ tips[1] }}</p>
              </div>
              <div v-if="relatedNote" class="rs-note-card">
                <div class="rs-note-title"><NotebookPen :size="13" /> 关联笔记</div>
                <b>{{ relatedNote.title }}</b>
                <small v-if="relatedNote.chapter">章节：{{ relatedNote.chapter }}</small>
                <button class="btn sm" data-testid="rs-open-note" @click="openRelatedNote"><ExternalLink :size="11" />打开笔记对照</button>
              </div>
            </div>
          </div>

          <!-- confidence before reveal -->
          <div v-if="!r.revealed" class="rs-conf-row">
            <span>先凭第一感觉判断：</span>
            <button class="rs-conf" :class="{ on: confidence === 'sure' }" data-testid="rs-conf-sure" @click="confidence = 'sure'"><Smile :size="13" />有把握</button>
            <button class="rs-conf" :class="{ on: confidence === 'unsure' }" data-testid="rs-conf-unsure" @click="confidence = 'unsure'"><HelpCircle :size="13" />不确定</button>
            <span class="rs-conf-hint">按 <kbd>空格</kbd> 显示参考答案</span>
          </div>

          <!-- answer area -->
          <div class="rs-answer-area" :class="{ revealed: r.revealed }" data-testid="rs-answer">
            <div v-if="!r.revealed" class="rs-reveal-box" @click="reveal">
              <div class="rr-orb"><EyeOff :size="22" /></div>
              <b>参考答案默认收起</b>
              <small>先在心里完整作答或列出关键步骤，再点击显示答案（空格）</small>
              <button class="btn primary" data-testid="rs-reveal" @click.stop="reveal"><Eye :size="14" />显示参考答案与解析</button>
              <div v-if="m.myAnswer" class="rr-my"><span>我的答案</span><b><MathText :text="m.myAnswer" /></b></div>
            </div>
            <div v-else class="rs-answers">
              <div class="rs-ans-row">
                <div class="rs-ans-box my"><span>我的答案</span><b><MathText :text="m.myAnswer || '（未填写）'" /></b></div>
                <div class="rs-ans-box correct"><span>参考答案</span><b><MathText :text="m.correctAnswer || '（未填写参考答案）'" /></b></div>
              </div>
              <div v-if="m.reason" class="rs-reason"><span><AlertTriangle :size="12" /> 我的错因</span><p><MathText :text="m.reason" /></p></div>
              <div v-else class="rs-reason empty"><span><AlertTriangle :size="12" /> 错因记录</span><p>还没有记录错因。复习后在错题详情里补一句“为什么错”，下次复习更有针对性。</p></div>
            </div>
          </div>

          <!-- actions -->
          <div v-if="!r.revealed" class="rs-bottom">
            <button class="btn" @click="tryExit"><ArrowLeft :size="13" />暂存退出</button>
            <button class="btn" data-testid="rs-detail" @click="openDetail"><Edit3 :size="13" />查看/编辑错题</button>
            <button class="btn" data-testid="rs-explain" @click="askAi"><Sparkles :size="13" />让 AI 讲这道题</button>
            <button v-if="lastResult" class="btn sm" data-testid="rs-undo" :disabled="busy" @click="undoLast"><Undo2 :size="12" />撤销上一次评分</button>
            <span class="rs-bottom-space"></span>
            <button class="btn" @click="togglePin"><Pin :size="13" />{{ m.pinned ? '取消置顶' : '置顶优先' }}</button>
            <button class="btn danger-ghost" data-testid="rs-suspend" @click="suspendCurrent"><Ban :size="13" />暂停此题</button>
          </div>
          <div v-else class="rs-bottom rate-row">
            <div class="rs-rate-btns">
              <button class="rate-btn red" data-testid="rs-rate-1" :disabled="busy" @click="rate(1)">
                <span class="rb-key">1</span><span class="rb-main"><b>完全不会</b><small>10 分钟后重来 · 本轮稍后再出现一次</small></span>
              </button>
              <button class="rate-btn amber" data-testid="rs-rate-2" :disabled="busy" @click="rate(2)">
                <span class="rb-key">2</span><span class="rb-main"><b>有点模糊</b><small>1–3 天后再复习 · 仍算未完全掌握</small></span>
              </button>
              <button class="rate-btn green" data-testid="rs-rate-4" :disabled="busy" @click="rate(4)">
                <span class="rb-key">3</span><span class="rb-main"><b>已经掌握</b><small>拉长间隔 · 连续 3 次可解除顽固标记</small></span>
              </button>
            </div>
            <div class="rs-extra-row">
              <button class="btn sm" data-testid="rs-undo" :disabled="!lastResult || busy" @click="undoLast"><Undo2 :size="12" />撤销上一次评分</button>
              <button class="btn sm" data-testid="rs-explain-2" @click="askAi"><Sparkles :size="12" />AI 解析 / 变式</button>
              <button class="btn sm" @click="togglePin"><Pin :size="12" />{{ m.pinned ? '取消置顶' : '置顶' }}</button>
              <button class="btn sm danger-ghost" @click="suspendCurrent"><Ban :size="12" />暂停此题</button>
              <span class="rs-bottom-space"></span>
              <button class="btn sm" @click="openDetail"><Edit3 :size="12" />查看错题详情</button>
            </div>
          </div>
        </div>

        <div v-else class="rs-empty">
          <p>队列里没有可复习的题目了。</p>
          <button class="btn primary" @click="finishAndClose">返回复习总览</button>
        </div>
      </div>
    </div>
  </Teleport>
</template>

<script setup>
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import {
  X, Clock, Pause, PartyPopper, Sparkles, Check, Target, RotateCcw, Pin, Ban, Lightbulb,
  NotebookPen, ExternalLink, Smile, HelpCircle, EyeOff, Eye, AlertTriangle, ArrowLeft, Edit3,
  Undo2, CheckCircle2
} from 'lucide-vue-next'
import {
  state, reviewMistake, suspendMistake, togglePinMistake, openMistakeModal, setView, selectNote,
  toast, askAiAboutMistake, undoReviewResult, persistReviewSession, clearPersistedSession, startReview,
  reviewedToday, reviewSummary, dueCount
} from '../store.js'
import { assetUrl } from '../lib/bridge.js'
import { SUBJECT_COLORS } from '../lib/doc.js'
import { getSubjectProfile } from '../lib/subjects.js'
import { priorityScore, isLeech, masteryLabel, relearnInsertIndex, reviewTipsFor, sessionPlan, lastResultSummary } from '../lib/review.js'
import { schedule, RATINGS } from '../lib/fsrs.js'
import MathText from './MathText.vue'

const r = computed(() => state.modals.review)
const finished = ref(false)
const busy = ref(false)
const confidence = ref('')
const lastResult = ref(null)
const nowTick = ref(Date.now())
const elapsedBase = ref(0)
const resumed = ref(false)
let timer = null

const showSettings = computed(() => state.modals.settings)
const m = computed(() => {
  if (!r.value) return null
  const id = r.value.queueIds[r.value.index]
  return state.mistakes.find(x => x.id === id) || null
})
const finishedCount = computed(() => !!(r.value && r.value.index >= r.value.queueIds.length))
const curEntry = computed(() => {
  if (!m.value) return null
  const score = priorityScore(m.value, Date.now())
  const tags = []
  if (isLeech(m.value)) tags.push('顽固')
  else if ((m.value.consecutiveWrong || 0) >= 2) tags.push('连错')
  if ((m.value.dueAt || 0) <= Date.now()) tags.push('今日到期')
  if ((m.value.reps || 0) === 0) tags.push('新错题')
  return { score, tags }
})
const curTags = computed(() => curEntry.value ? curEntry.value.tags : [])
const curScore = computed(() => curEntry.value ? curEntry.value.score : 0)
const masteryText = computed(() => masteryLabel(m.value))
const tips = computed(() => {
  const prof = m.value ? getSubjectProfile(m.value.subject || '其他') : null
  return reviewTipsFor(m.value, prof)
})
const relatedNote = computed(() => m.value && m.value.noteId ? state.notes.find(n => n.id === m.value.noteId) : null)
const subjectFilter = computed(() => r.value && r.value.plan && r.value.plan.subject ? r.value.plan.subject : '')
const scopeName = computed(() => {
  const s = r.value ? (r.value.scope || r.value.mode || 'due') : 'due'
  return s === 'all' ? '错题复习' : s === 'weak' ? '薄弱攻坚' : '今日到期复习'
})
const progressPct = computed(() => {
  if (!r.value || !r.value.queueIds.length) return 100
  if (finished.value) return 100
  return Math.min(100, Math.round(r.value.index / r.value.queueIds.length * 100))
})
const summary = computed(() => lastResultSummary(r.value))
const accuracy = computed(() => summary.value.total ? Math.round((summary.value.hard + summary.value.easy) / summary.value.total * 100) : 0)
const dueLeft = computed(() => Math.max(0, dueCount.value))
const hardCount = computed(() => (reviewSummary.value && reviewSummary.value.hard) || 0)
const elapsedText = computed(() => {
  const start = (r.value && r.value.startedAt) || Date.now()
  const sec = Math.max(0, Math.floor((nowTick.value - start) / 1000))
  const mm = String(Math.floor(sec / 60)).padStart(2, '0'), ss = String(sec % 60).padStart(2, '0')
  return `${mm}:${ss}`
})

watch(() => r.value && r.value.index, () => {
  confidence.value = ''
  nowTick.value = Date.now()
  if (r.value) {
    resumed.value = !!r.value.resumed
    finished.value = false
    r.value.finished = false
    r.value.responseStartAt = Date.now()
    if (r.value.index >= r.value.queueIds.length) markFinished()
  }
}, { immediate: true })
watch(showSettings, v => { if (!v && r.value && r.value.index >= r.value.queueIds.length) markFinished() })

function markFinished() {
  if (finished.value) return
  finished.value = true
  if (r.value) r.value.finished = true
  clearPersistedSession()
}
function reveal() {
  if (!r.value || r.value.revealed) return
  r.value.revealed = true
  persistReviewSession()
}
async function rate(rating) {
  if (busy.value || !m.value || !r.value || !r.value.revealed) return
  busy.value = true
  try {
    const id = m.value.id
    const idx = r.value.index
    const prev = JSON.parse(JSON.stringify(m.value))
    const started = r.value.responseStartAt || Date.now()
    const responseMs = Math.max(0, Date.now() - started)
    const logAt = Date.now()
    const updated = await reviewMistake(id, rating, { responseMs, confidence: confidence.value || '' })
    if (!updated) throw new Error('保存评分失败')
    const entry = { id, rating, at: logAt, responseMs, confidence: confidence.value || '', prev, logAt, index: idx }
    r.value.results.push(entry)
    lastResult.value = entry
    // 答错/不会：本轮稍后重插一次（每题最多一次），形成提取练习
    if (rating === 1 && m.value && !r.value.relearnCount[id]) {
      const ins = relearnInsertIndex(idx, r.value.queueIds.length)
      if (ins >= 0) {
        r.value.relearnCount[id] = 1
        r.value.queueIds.splice(ins, 0, id)
        toast('这道题会在本轮稍后再次出现，先看完解析再继续', 'info')
      }
    }
    r.value.revealed = false
    r.value.index = idx + 1
    r.value.responseStartAt = Date.now()
    if (r.value.index >= r.value.queueIds.length) markFinished()
    else persistReviewSession()
  } catch (e) {
    toast('评分保存失败，已回滚本题，请重试：' + (e && e.message ? e.message : e), 'error')
  } finally { busy.value = false }
}
async function undoLast() {
  if (!lastResult.value || busy.value || !r.value) return
  busy.value = true
  try {
    const e = lastResult.value
    const ok = await undoReviewResult(e)
    if (!ok) { toast('无法撤销：未找到评分前快照', 'info'); return }
    // 如果刚才因为答错重插了本题，撤销时移除该重插项
    if (e.rating === 1 && r.value.relearnCount[e.id]) {
      const lastIdx = r.value.queueIds.lastIndexOf(e.id)
      const curIdx = r.value.index
      if (lastIdx > curIdx) r.value.queueIds.splice(lastIdx, 1)
      delete r.value.relearnCount[e.id]
    }
    r.value.results.pop()
    lastResult.value = r.value.results[r.value.results.length - 1] || null
    r.value.index = Math.max(0, Math.min(e.index, r.value.queueIds.length - 1))
    r.value.revealed = true
    r.value.responseStartAt = Date.now()
    finished.value = false
    r.value.finished = false
    persistReviewSession()
    toast('已撤销上一次评分，可重新自评', 'success')
  } catch (e) {
    toast('撤销失败，请重试：' + (e && e.message ? e.message : e), 'error')
  } finally { busy.value = false }
}
async function suspendCurrent() {
  if (!m.value || !r.value || busy.value) return
  busy.value = true
  try {
  const id = m.value.id
  const paused = await suspendMistake(id, true)
  if (!paused) return
  const next = r.value.queueIds.findIndex((x, i) => i > r.value.index && x !== id)
  // 从队列里移除所有该题
  r.value.queueIds = r.value.queueIds.filter(x => x !== id)
  if (r.value.results.length) { /* 保留已评记录 */ }
  r.value.revealed = false
  if (r.value.index >= r.value.queueIds.length) markFinished()
  else persistReviewSession()
  toast('已暂停该题，不再出现在每日复习中（可在错题本恢复）', 'success')
  } catch (e) {
    toast('暂停错题失败：' + (e && e.message ? e.message : e), 'error')
  } finally { busy.value = false }
}
async function togglePin() {
  if (!m.value) return
  await togglePinMistake(m.value.id)
}
function askAi() {
  if (!m.value) return
  askAiAboutMistake(m.value.id, 'explain')
  toast('已把这道错题发给星月助手，可继续追问错因或变式', 'info')
}
function openDetail() {
  if (!m.value) return
  openMistakeModal(m.value)
}
function openRelatedNote() {
  if (!relatedNote.value) return
  selectNote(relatedNote.value.id)
  state.modals.review = null
  state.nav.view = 'notes'
  toast('已打开关联笔记，可从错题继续复习', 'info')
}
function tryExit() {
  if (r.value && !finished.value) persistReviewSession()
  state.modals.review = null
  if (state.nav.view === 'review') setView('review')
  toast(finished.value ? '复习完成' : '已暂存本次复习进度，可在复习总览页继续', 'info')
}
function finishAndClose() {
  clearPersistedSession()
  state.modals.review = null
  finished.value = false
  setView('review')
}
function restart(scope) {
  const s = scope === 'weak' ? 'weak' : 'due'
  finished.value = false
  const res = startReview({ scope: s, subject: subjectFilter.value || '' })
  if (!res) setView('review')
}

function onKey(e) {
  if (!r.value || state.modals.settings || state.modals.mistake || state.modals.command) return
  const tag = (e.target && e.target.tagName || '').toLowerCase()
  if (tag === 'input' || tag === 'textarea' || (e.target && e.target.isContentEditable)) return
  if (finished.value) return
  if (e.code === 'Space') { e.preventDefault(); if (!r.value.revealed) reveal(); return }
  if (r.value.revealed) {
    if (e.key === '1') { e.preventDefault(); rate(1) }
    else if (e.key === '2') { e.preventDefault(); rate(2) }
    else if (e.key === '3') { e.preventDefault(); rate(4) }
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z') { e.preventDefault(); undoLast() }
  }
  if (e.key === 'Escape') { e.preventDefault(); tryExit() }
}
onMounted(() => {
  window.addEventListener('keydown', onKey)
  timer = setInterval(() => { nowTick.value = Date.now() }, 1000)
})
onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKey)
  if (timer) clearInterval(timer)
})
</script>

<style scoped>
.rs-overlay { position: fixed; inset: 0; z-index: 220; background: rgba(7, 8, 16, .8); backdrop-filter: blur(10px); display: flex; align-items: center; justify-content: center; padding: 20px; }
.rs-modal { width: min(880px, 100%); max-height: calc(100vh - 36px); overflow-y: auto; border-radius: 20px; border: 1px solid var(--line-strong); background: linear-gradient(180deg, var(--panel), var(--panel-2, var(--panel))); box-shadow: 0 24px 80px rgba(0,0,0,.5), inset 0 1px 0 rgba(255,255,255,.06); display: flex; flex-direction: column; }
.rs-top { position: sticky; top: 0; z-index: 2; display: flex; align-items: center; gap: 10px; padding: 11px 14px; border-bottom: 1px solid var(--line); background: color-mix(in srgb, var(--panel) 94%, transparent); backdrop-filter: blur(12px); border-radius: 20px 20px 0 0; }
.rs-progress-wrap { flex: 1; min-width: 0; }
.rs-progress-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 5px; }
.rs-progress-label { font-size: 11.5px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.rs-progress-label b { color: var(--text); font-weight: 700; }
.rs-progress-count { font-size: 11px; color: var(--muted); font-variant-numeric: tabular-nums; white-space: nowrap; }
.rs-progress { height: 5px; border-radius: 99px; background: var(--line); overflow: hidden; }
.rs-progress span { display: block; height: 100%; border-radius: 99px; background: linear-gradient(90deg, var(--accent), var(--mint)); transition: width 300ms var(--ease); }
.rs-timer { display: flex; align-items: center; gap: 4px; font-size: 11px; color: var(--muted); font-variant-numeric: tabular-nums; padding: 4px 7px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); white-space: nowrap; }
.rs-body { padding: 16px 18px 16px; display: flex; flex-direction: column; gap: 12px; }
.rs-card-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; flex-wrap: wrap; }
.rs-tags { display: flex; align-items: center; gap: 5px; flex-wrap: wrap; }
.rs-subject { font-size: 11px; font-weight: 700; padding: 3px 8px; border-radius: 6px; color: var(--sc, var(--accent)); background: color-mix(in srgb, var(--sc, #b4a1ff) 15%, transparent); }
.rs-chapter { font-size: 11px; color: var(--muted); }
.rs-tag { font-size: 10px; font-weight: 700; padding: 2px 7px; border-radius: 99px; background: var(--field); border: 1px solid var(--line); color: var(--muted); display: inline-flex; align-items: center; gap: 2px; }
.rs-tag.hot { background: var(--pink-soft); color: var(--pink); border-color: transparent; }
.rs-tag.due { background: var(--amber-soft); color: var(--amber); border-color: transparent; }
.rs-tag.pin { background: var(--accent-soft); color: var(--accent); border-color: transparent; }
.rs-meta-info { display: flex; gap: 10px; flex-wrap: wrap; font-size: 10.5px; color: var(--faint); }
.rs-question-row { display: grid; grid-template-columns: minmax(0, 1.55fr) minmax(205px, 1fr); gap: 14px; align-items: start; }
.rs-question-main { min-width: 0; }
.rs-question { font-size: 16px; line-height: 1.8; color: var(--text); font-weight: 560; }
.rs-image { margin-top: 10px; border-radius: 12px; border: 1px solid var(--line); overflow: hidden; background: var(--field); max-width: 100%; }
.rs-image img { display: block; max-width: 100%; max-height: 260px; object-fit: contain; margin: 0 auto; }
.rs-side-info { display: flex; flex-direction: column; gap: 8px; }
.rs-tip-card, .rs-note-card { padding: 10px 11px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); }
.rs-tip-title, .rs-note-title { display: flex; align-items: center; gap: 5px; font-size: 11px; font-weight: 700; color: var(--amber); margin-bottom: 5px; }
.rs-tip-card p { margin: 0; font-size: 11px; line-height: 1.65; color: var(--muted); }
.rs-tip-card p.second { margin-top: 5px; color: var(--faint); }
.rs-note-title { color: var(--accent); }
.rs-note-card b { display: block; font-size: 12px; color: var(--text); line-height: 1.45; margin-bottom: 3px; }
.rs-note-card small { display: block; font-size: 10.5px; color: var(--faint); margin-bottom: 7px; }
.rs-conf-row { display: flex; align-items: center; gap: 7px; flex-wrap: wrap; font-size: 11.5px; color: var(--muted); padding: 6px 0 0; }
.rs-conf { display: inline-flex; align-items: center; gap: 4px; padding: 5px 10px; border-radius: 99px; border: 1px solid var(--line); background: var(--field); font-size: 11.5px; color: var(--text-2); }
.rs-conf:hover { border-color: var(--line-strong); }
.rs-conf.on { border-color: var(--mint); background: var(--mint-soft); color: var(--mint); }
.rs-conf-hint { margin-left: auto; font-size: 10.5px; color: var(--faint); }
.rs-conf-hint kbd { font-size: 10px; padding: 1px 5px; border-radius: 4px; border: 1px solid var(--line); background: var(--panel); }
.rs-answer-area { border-radius: 15px; border: 1px solid var(--line); background: var(--field); overflow: hidden; }
.rs-answer-area.revealed { border-color: color-mix(in srgb, var(--mint) 28%, var(--line)); background: color-mix(in srgb, var(--mint) 4%, var(--field)); }
.rs-reveal-box { display: flex; flex-direction: column; align-items: center; text-align: center; gap: 7px; padding: 24px 16px 20px; }
.rr-orb { width: 46px; height: 46px; border-radius: 15px; display: flex; align-items: center; justify-content: center; color: var(--accent); background: var(--accent-soft); border: 1px solid var(--line); }
.rs-reveal-box b { font-size: 14px; color: var(--text); }
.rs-reveal-box small { font-size: 11.5px; color: var(--faint); line-height: 1.6; max-width: 420px; margin-bottom: 4px; }
.rr-my { display: flex; align-items: center; gap: 6px; margin-top: 3px; font-size: 11.5px; color: var(--muted); }
.rr-my span { font-size: 10px; padding: 1px 6px; border-radius: 5px; background: var(--panel); border: 1px solid var(--line); }
.rr-my b { font-weight: 600; color: var(--text-2); }
.rs-answers { padding: 14px 15px; display: flex; flex-direction: column; gap: 10px; }
.rs-ans-row { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
.rs-ans-box { padding: 10px 12px; border-radius: 11px; border: 1px solid var(--line); background: var(--panel); }
.rs-ans-box span { display: block; font-size: 10px; font-weight: 700; letter-spacing: .03em; margin-bottom: 4px; }
.rs-ans-box b { display: block; font-size: 13px; font-weight: 600; line-height: 1.65; color: var(--text); }
.rs-ans-box.my span { color: var(--muted); }
.rs-ans-box.correct { border-color: color-mix(in srgb, var(--mint) 30%, var(--line)); background: color-mix(in srgb, var(--mint) 6%, var(--panel)); }
.rs-ans-box.correct span { color: var(--mint); }
.rs-reason { padding: 10px 12px; border-radius: 11px; background: color-mix(in srgb, var(--amber) 7%, var(--panel)); border: 1px solid color-mix(in srgb, var(--amber) 24%, var(--line)); }
.rs-reason > span { display: flex; align-items: center; gap: 4px; font-size: 10.5px; font-weight: 700; color: var(--amber); margin-bottom: 4px; }
.rs-reason p { margin: 0; font-size: 12px; line-height: 1.7; color: var(--text-2); }
.rs-reason.empty { background: var(--panel); border-color: var(--line); }
.rs-reason.empty > span { color: var(--muted); }
.rs-bottom { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; padding-top: 2px; }
.rs-bottom-space { flex: 1; }
.rate-row { flex-direction: column; align-items: stretch; gap: 8px; }
.rs-rate-btns { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; }
.rate-btn { display: flex; align-items: center; gap: 9px; text-align: left; padding: 10px 11px; border-radius: 12px; border: 1px solid var(--line); background: var(--panel); transition: all var(--t-fast); }
.rate-btn:hover { transform: translateY(-1px); box-shadow: var(--shadow); }
.rate-btn:disabled { opacity: .55; pointer-events: none; }
.rb-key { width: 24px; height: 24px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; font-size: 11px; font-weight: 800; flex-shrink: 0; }
.rb-main { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
.rb-main b { font-size: 12.5px; color: var(--text); }
.rb-main small { font-size: 10px; color: var(--faint); line-height: 1.4; }
.rate-btn.red { border-color: color-mix(in srgb, var(--pink) 24%, var(--line)); }
.rate-btn.red .rb-key { background: var(--pink-soft); color: var(--pink); }
.rate-btn.red:hover { border-color: var(--pink); background: color-mix(in srgb, var(--pink) 5%, var(--panel)); }
.rate-btn.amber { border-color: color-mix(in srgb, var(--amber) 24%, var(--line)); }
.rate-btn.amber .rb-key { background: var(--amber-soft); color: var(--amber); }
.rate-btn.amber:hover { border-color: var(--amber); background: color-mix(in srgb, var(--amber) 5%, var(--panel)); }
.rate-btn.green { border-color: color-mix(in srgb, var(--mint) 24%, var(--line)); }
.rate-btn.green .rb-key { background: var(--mint-soft); color: var(--mint); }
.rate-btn.green:hover { border-color: var(--mint); background: color-mix(in srgb, var(--mint) 5%, var(--panel)); }
.rs-extra-row { display: flex; align-items: center; gap: 5px; flex-wrap: wrap; }
.rs-done { padding: 34px 28px 28px; text-align: center; display: flex; flex-direction: column; align-items: center; }
.rd-orb { width: 68px; height: 68px; border-radius: 22px; display: flex; align-items: center; justify-content: center; background: linear-gradient(135deg, var(--accent-soft), var(--mint-soft)); color: var(--mint); border: 1px solid var(--line); margin-bottom: 12px; }
.rs-done h2 { margin: 0 0 7px; font-size: 22px; color: var(--text); }
.rd-sub { margin: 0 0 18px; max-width: 560px; font-size: 12.5px; line-height: 1.7; color: var(--muted); }
.rd-grid { display: grid; grid-template-columns: repeat(4, 1fr); gap: 8px; width: 100%; max-width: 600px; margin-bottom: 14px; }
.rd-card { padding: 12px 8px; border-radius: 13px; border: 1px solid var(--line); background: var(--field); display: flex; flex-direction: column; gap: 3px; }
.rd-card b { font-size: 21px; font-weight: 800; }
.rd-card span { font-size: 10.5px; color: var(--muted); }
.rd-card.red b { color: var(--pink); }
.rd-card.amber b { color: var(--amber); }
.rd-card.green b { color: var(--mint); }
.rd-card.accent b { color: var(--accent); }
.rd-note { display: flex; align-items: flex-start; gap: 6px; max-width: 580px; text-align: left; padding: 9px 11px; border-radius: 11px; background: var(--accent-soft); color: var(--muted); font-size: 11.5px; line-height: 1.65; margin-bottom: 16px; }
.rd-note :deep(svg) { flex-shrink: 0; margin-top: 2px; color: var(--accent); }
.rd-actions { display: flex; gap: 7px; flex-wrap: wrap; justify-content: center; }
.rs-empty { padding: 40px 20px; text-align: center; color: var(--muted); }
.rs-empty p { margin: 0 0 12px; }
@media (max-width: 760px) {
  .rs-question-row { grid-template-columns: 1fr; }
  .rs-rate-btns { grid-template-columns: 1fr; }
  .rs-ans-row { grid-template-columns: 1fr; }
  .rd-grid { grid-template-columns: repeat(2, 1fr); }
  .rs-overlay { padding: 8px; }
  .rs-modal { max-height: calc(100vh - 16px); }
}
</style>
