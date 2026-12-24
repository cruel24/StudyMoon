<template>
  <div class="ro-scroll">
    <div class="ro">
      <div class="ro-head">
        <div>
          <h1><span class="head-orb"><Brain :size="19" /></span>今日复习 <em class="ro-ver">复习 2.0</em></h1>
          <p>基于 FSRS 4.5 + 优先级调度：先攻克薄弱与逾期题，再按学科交错安排，避免在同一章节里疲劳刷题。</p>
        </div>
        <div class="ro-head-actions">
          <button class="btn" data-testid="ro-all" :disabled="!activeMistakes.length" @click="startReview({ scope: 'all', subject: subjectFilter || '' })"><Layers :size="14" />复习全部 {{ subjectFilter || '错题' }}</button>
          <button class="btn primary lg" data-testid="ro-start" :disabled="!todayQueue.length" @click="startReview({ scope: 'due', subject: subjectFilter || '' })"><Play :size="15" />{{ todayQueue.length ? `开始今日复习 · ${todayQueue.length} 题` : (dueCount ? '今日上限已到' : '今日到期已清空') }}</button>
        </div>
      </div>

      <div v-if="resumeInfo" class="ro-resume card-glass" data-testid="ro-resume">
        <div class="rr-left"><History :size="16" /><div><b>上次复习还没结束</b><small>已进行到第 {{ resumeInfo.index + 1 }} / {{ resumeInfo.total }} 题，已评 {{ resumeInfo.results }} 题</small></div></div>
        <div class="rr-actions"><button class="btn sm" @click="dismissResume">忽略</button><button class="btn sm primary" data-testid="ro-resume-go" @click="resumeSession"><Play :size="12" />继续复习</button></div>
      </div>

      <section class="ro-hero card-glass">
        <div class="roh-stars"></div>
        <div class="roh-main">
          <div class="roh-label"><Flame :size="13" /> {{ scopeLabel }}</div>
          <div class="roh-num">{{ planQueue.length }}<small> 道{{ scope === 'all' ? '待复习错题' : scope === 'weak' ? '薄弱题' : '到期错题' }}</small></div>
          <div class="roh-sub" v-if="planQueue.length">
            其中 <b>{{ planSummary.hardCount }}</b> 道为连错/顽固题，<b>{{ planSummary.overdueCount }}</b> 道已逾期；覆盖 {{ Object.keys(planSummary.subjects).length }} 个学科，预计 {{ planSummary.estimatedMin }} 分钟。
            <template v-if="scope === 'due'"> 今日已复习 <b>{{ reviewedToday }}</b> / {{ dailyLimit }} 题。</template>
          </div>
          <div class="roh-sub" v-else-if="dueCount && reviewedToday >= dailyLimit">今天已完成每日 {{ dailyLimit }} 题上限，做得不错。可以只复习薄弱题，或明天继续到期队列；也可在设置里调高每日上限。</div>
          <div class="roh-sub" v-else-if="activeMistakes.length">当前范围内没有待复习错题。可以切换到「薄弱攻坚 / 全部错题」，或到错题本补充新题。</div>
          <div class="roh-sub" v-else>错题本还是空的。做题时把卡住的题收录进来，星月会按记忆曲线和薄弱程度帮你安排复习。</div>
          <div class="roh-actions" v-if="planQueue.length">
            <button class="btn primary" data-testid="ro-start-main" @click="startReview({ scope, subject: subjectFilter || '' })"><Brain :size="14" />开始{{ scopeLabel }}（空格显示答案，1/2/3 评分）</button>
            <button v-if="hardCount" class="btn" data-testid="ro-start-hard" @click="startReview({ scope: 'weak', subject: subjectFilter || '' })"><Target :size="14" />只复习薄弱 {{ hardCount }} 题</button>
          </div>
          <div class="ro-modes" role="tablist" aria-label="复习范围">
            <button v-for="s in REVIEW_SCOPES" :key="s.id" class="ro-mode" :class="{ on: scope === s.id }" :data-testid="'ro-scope-' + s.id" @click="scope = s.id">
              <b>{{ s.name }}</b><small>{{ s.desc }}</small>
            </button>
          </div>
        </div>
        <div class="roh-side">
          <div class="roh-mini"><span>今日已复习</span><b>{{ reviewedToday }} / {{ dailyLimit }} 题</b></div>
          <div class="roh-mini"><span>连续复习</span><b>{{ reviewStreakDays }} 天</b></div>
          <div class="roh-mini"><span>待攻克薄弱</span><b>{{ summary.hard }} 题</b></div>
          <div class="roh-mini"><span>错题总数</span><b>{{ activeMistakes.length }} 题</b></div>
          <div class="roh-side-tip"><Sparkles :size="12" /> 评分后按记忆稳定度安排下次复习；答错题会在本轮稍后再次出现。</div>
        </div>
      </section>

      <section class="ro-subjects card" data-testid="ro-subject-map">
        <div class="rp-head">
          <div class="rp-title"><span class="rp-ico accent"><BookOpen :size="15" /></span><h3>学科复习地图</h3><span class="rp-count">{{ subjectRows.length }} 个学科</span></div>
          <button v-if="subjectFilter" class="link-btn" @click="subjectFilter = ''"><X :size="12" /> 清除学科筛选</button>
        </div>
        <div v-if="subjectRows.length" class="ro-subgrid">
          <button v-for="r in subjectRows" :key="r.subject" class="ro-subcard" :class="{ on: subjectFilter === r.subject }" :data-testid="'ro-subject-' + r.subject" @click="pickSubject(r.subject)">
            <span class="rs-top"><i :style="{ background: r.color }"></i><b>{{ r.subject }}</b><em>{{ r.due }} 到期 / {{ r.total }} 题</em></span>
            <span class="rs-bar"><i :style="{ width: r.duePct + '%', background: r.color }"></i></span>
            <span class="rs-meta">薄弱 {{ r.hard }} · 顽固 {{ r.leech }} · 已掌握 {{ r.mastered }}</span>
            <span class="rs-act">{{ subjectFilter === r.subject ? '正在专攻 · 点击取消' : (r.due ? '专攻本学科' : '全部复习') }}</span>
          </button>
        </div>
        <div v-else class="mc-muted ro-sub-empty">错题本里还没有可按学科统计的题目。</div>
      </section>

      <div class="ro-cols">
        <div class="ro-col-main">
          <section class="ro-panel card">
            <div class="rp-head">
              <div class="rp-title"><span class="rp-ico amber"><ListOrdered :size="15" /></span><h3>智能复习队列</h3><span class="rp-count" v-if="visibleQueue.length">{{ visibleQueue.length }} 题</span></div>
              <button v-if="activeMistakes.length" class="link-btn" @click="openMistakeModal()"><Plus :size="12" /> 添加错题</button>
            </div>
            <div v-if="visibleQueue.length" class="queue">
              <div v-for="(q, i) in visibleQueue" :key="q.id" class="queue-item" :class="{ hard: q.tags.includes('顽固') || q.tags.includes('连错'), pinned: q.mistake.pinned }" :data-testid="'ro-queue-' + q.id">
                <span class="q-index">{{ String(q.priority).padStart(2, '0') }}</span>
                <span class="q-main">
                  <span class="q-top">
                    <span class="q-subject" :style="{ '--sc': SUBJECT_COLORS[q.subject] || SUBJECT_COLORS['其他'] }">{{ q.subject }}</span>
                    <span class="q-chapter">{{ q.chapter }}</span>
                    <span v-for="t in q.tags" :key="t" class="q-tag" :class="{ hot: t === '顽固' || t === '连错', due: /^逾期/.test(t) }">{{ t }}</span>
                    <span v-if="q.mistake.suspended" class="q-tag muted">已暂停</span>
                  </span>
                  <span class="q-title"><MathText :text="q.mistake.title || '未命名错题'" /></span>
                  <span class="q-meta">优先级 {{ q.score }} · 已错 {{ q.mistake.errorCount || 1 }} 次 · 已复习 {{ q.mistake.reps || 0 }} 轮 · 稳定性 {{ Number(q.mistake.stability || 0).toFixed(2) }} · {{ starsText(q.mistake) }} · {{ masteryText(q.mistake) }}</span>
                </span>
                <span class="q-actions">
                  <button class="btn sm" @click="openMistakeModal(q.mistake)"><Edit3 :size="12" />查看</button>
                  <button class="btn sm primary" :data-testid="'ro-single-' + q.id" @click="startReview({ ids: [q.id], scope: 'all' })"><Play :size="11" />单题突破</button>
                </span>
              </div>
              <div v-if="queueMore > 0" class="q-more">还有 {{ queueMore }} 道题在本轮队列中 · 开始复习时按优先级依次出现</div>
            </div>
            <div v-else class="ro-empty small">
              <div class="re-orb"><CircleCheck :size="24" /></div>
              <h4>{{ activeMistakes.length ? '当前范围内的错题已清空' : '还没有错题' }}</h4>
              <p>{{ activeMistakes.length ? '可以切换复习范围，或到错题本查看所有题目与暂停项。' : '去错题本手动添加，或在原题卡片上点击“错题”按钮快速收录。' }}</p>
              <div class="re-actions">
                <button class="btn sm" @click="setView('mistakes')"><NotebookPen :size="13" />打开错题本</button>
                <button v-if="activeMistakes.length" class="btn sm primary" @click="startReview({ scope: 'all', subject: subjectFilter || '' })"><Layers :size="13" />复习全部 {{ activeMistakes.length }} 题</button>
              </div>
            </div>
          </section>
        </div>

        <div class="ro-col-side">
          <section class="ro-panel card">
            <div class="rp-head"><div class="rp-title"><span class="rp-ico accent"><ChartColumn :size="15" /></span><h3>未来 7 天复习量</h3></div></div>
            <div class="forecast">
              <div v-for="f in forecast" :key="f.key" class="fc-col">
                <span class="fc-count">{{ f.count }}</span>
                <div class="fc-bar-wrap"><span class="fc-bar" :class="{ today: f.isToday, empty: !f.count }" :style="{ height: Math.max(4, f.pct) + '%' }"></span></div>
                <span class="fc-label">{{ f.label }}</span>
              </div>
            </div>
            <div class="fc-note">按当前到期时间预测，已暂停的题不计入；逾期题累计到今天。</div>
          </section>

          <section class="ro-panel card fsrs-card">
            <div class="rp-head"><div class="rp-title"><span class="rp-ico mint"><Gauge :size="15" /></span><h3>优先级怎么排？</h3></div></div>
            <div class="rate-explain">
              <div class="re-row red"><span class="re-ico">🔥</span><div><b>顽固 / 连续做错</b><small>lapses≥3、连续错≥3 或累计错≥5：优先安排；连续 3 次「已经掌握」后解除顽固标记</small></div></div>
              <div class="re-row orange"><span class="re-ico">⏰</span><div><b>逾期与可提取度</b><small>逾期越久、按 FSRS 计算的当前可提取概率越低，优先级越高</small></div></div>
              <div class="re-row green"><span class="re-ico">🧭</span><div><b>学科交错</b><small>尽量不连续安排 2 道以上同一学科，同一章节不相邻，减少疲劳与机械记忆</small></div></div>
            </div>
            <div class="fsrs-tip"><Sparkles :size="12" /> 评分说明：1 完全不会（10 分钟后 + 本轮稍后再出现）、2 有点模糊（1–3 天后）、3 已经掌握（按稳定性拉长间隔）。</div>
          </section>

          <section class="ro-panel card fsrs-card">
            <div class="rp-head"><div class="rp-title"><span class="rp-ico amber"><Target :size="15" /></span><h3>本轮节奏建议</h3></div></div>
            <div class="rp-tips">
              <div><b>先难后易</b><small>前 3 题通常是优先级最高的顽固/逾期题，先把注意力留给它们。</small></div>
              <div><b>答不出就如实评分</b><small>选「完全不会」会缩短间隔并把题在当轮再插回来一次，比蒙对更有价值。</small></div>
              <div><b>复习后闭环</b><small>在复习卡片里可直接打开关联笔记、错题详情或让 AI 追问错因。</small></div>
            </div>
          </section>
        </div>
      </div>
      <div style="height: 22px"></div>
    </div>
  </div>
</template>

<script setup>
import { computed, ref } from 'vue'
import {
  Brain, Layers, Play, Flame, Target, ListOrdered, Plus, Edit3, CircleCheck, NotebookPen,
  ChartColumn, Gauge, Sparkles, BookOpen, X, History
} from 'lucide-vue-next'
import {
  state, dueMistakes, dueCount, hardDueCount, startReview, openMistakeModal, setView,
  reviewSummary, reviewedToday, reviewStreakDays, loadPersistedSession, clearPersistedSession
} from '../store.js'
import { SUBJECT_COLORS } from '../lib/doc.js'
import { REVIEW_SCOPES, buildReviewQueue, forecast7, isLeech, masteryLabel, sessionPlan } from '../lib/review.js'
import MathText from './MathText.vue'

const scope = ref('due')
const subjectFilter = ref('')
const dismissedResume = ref(false)
const activeMistakes = computed(() => state.mistakes.filter(m => !m.suspended))
const summary = computed(() => reviewSummary.value || {})
const dailyLimit = computed(() => Number(state.settings.dailyReviewLimit) || 20)
const planQueue = computed(() => buildReviewQueue(state.mistakes, {
  scope: scope.value, subject: subjectFilter.value || '', dailyLimit: dailyLimit.value, reviewedToday: reviewedToday.value, now: Date.now()
}))
const planSummary = computed(() => sessionPlan(planQueue.value))
const todayQueue = computed(() => buildReviewQueue(state.mistakes, {
  scope: 'due', subject: subjectFilter.value || '', dailyLimit: dailyLimit.value, reviewedToday: reviewedToday.value, now: Date.now()
}))
const visibleQueue = computed(() => planQueue.value.slice(0, 8))
const queueMore = computed(() => Math.max(0, planQueue.value.length - visibleQueue.value.length))
const scopeLabel = computed(() => { const s = REVIEW_SCOPES.find(x => x.id === scope.value); return s ? s.name : '今日到期' })
const hardCount = computed(() => (reviewSummary.value && reviewSummary.value.hard) || 0)
const resumeInfo = computed(() => {
  if (state.modals.review) return null
  if (dismissedResume.value) return null
  const s = loadPersistedSession()
  if (!s || !Array.isArray(s.queueIds) || !s.queueIds.length || s.finished) return null
  if (s.index >= s.queueIds.length) return null
  const alive = s.queueIds.filter(id => state.mistakes.some(m => m.id === id))
  if (!alive.length) return null
  return { index: Math.min(s.index, s.queueIds.length - 1), total: s.queueIds.length, results: (s.results || []).length }
})
const subjectRows = computed(() => {
  const map = {}
  for (const m of state.mistakes) {
    const s = m.subject || '其他'
    if (!map[s]) map[s] = { subject: s, total: 0, due: 0, hard: 0, leech: 0, mastered: 0, active: 0 }
    const r = map[s]; r.total++
    if (m.suspended) continue
    r.active++
    if ((m.dueAt || 0) <= Date.now() || m.pinned) r.due++
    if ((m.consecutiveWrong || 0) >= 2) r.hard++
    if (isLeech(m)) r.leech++
    if ((m.masteryStars || 1) >= 4) r.mastered++
  }
  return Object.values(map).map(r => ({ ...r, color: SUBJECT_COLORS[r.subject] || SUBJECT_COLORS['其他'], duePct: r.active ? Math.round(r.due / r.active * 100) : 0 }))
    .sort((a, b) => b.due - a.due || b.hard - a.hard || b.total - a.total)
})
const forecast = computed(() => forecast7(state.mistakes))
function pickSubject(s) { subjectFilter.value = subjectFilter.value === s ? '' : s }
function starsText(m) { const s = m.masteryStars || 1; return '★'.repeat(s) + '☆'.repeat(Math.max(0, 5 - s)) }
function masteryText(m) { return masteryLabel(m) }
function dismissResume() { dismissedResume.value = true }
function resumeSession() {
  const s = loadPersistedSession(); if (!s) return
  const alive = s.queueIds.filter(id => state.mistakes.some(m => m.id === id))
  if (!alive.length) { clearPersistedSession(); return }
  let idx = Math.min(s.index, alive.length - 1)
  state.modals.review = {
    queueIds: alive, index: idx, revealed: !!s.revealed, results: Array.isArray(s.results) ? s.results : [], mode: s.mode || 'due', scope: s.scope || s.mode || 'due',
    startedAt: s.startedAt || Date.now(), plan: s.plan || null, requeues: s.requeues || {}, relearnCount: s.relearnCount || {}, responseStartAt: Date.now(), resumed: true
  }
  state.nav.view = 'review'
}
</script>

<style scoped>
.ro-scroll { flex: 1; overflow-y: auto; padding: 22px 26px 60px; }
.ro { max-width: 1120px; margin: 0 auto; }
.ro-head { display: flex; align-items: flex-end; justify-content: space-between; gap: 16px; margin-bottom: 16px; flex-wrap: wrap; }
.ro-head h1 { display: flex; align-items: center; gap: 9px; margin: 0 0 6px; font-size: 23px; font-weight: 800; color: var(--text); letter-spacing: -0.01em; }
.ro-ver { font-style: normal; font-size: 10px; font-weight: 700; padding: 2px 7px; border-radius: 99px; background: var(--mint-soft); color: var(--mint); }
.head-orb { width: 36px; height: 36px; border-radius: 12px; display: inline-flex; align-items: center; justify-content: center; background: linear-gradient(135deg, var(--accent-soft), var(--mint-soft)); color: var(--accent); border: 1px solid var(--line); }
.ro-head p { margin: 0; font-size: 12px; color: var(--faint); }
.ro-head-actions { display: flex; gap: 7px; flex-wrap: wrap; }
.ro-resume { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 10px 14px; border-radius: 14px; margin-bottom: 12px; flex-wrap: wrap; }
.rr-left { display: flex; align-items: center; gap: 9px; color: var(--amber); }
.rr-left b { display: block; font-size: 12.5px; color: var(--text); }
.rr-left small { display: block; font-size: 11px; color: var(--muted); margin-top: 2px; }
.rr-actions { display: flex; gap: 6px; }

.ro-hero { position: relative; display: flex; align-items: stretch; justify-content: space-between; gap: 22px; padding: 22px 26px; border-radius: 20px; overflow: hidden; margin-bottom: 14px; }
.roh-stars { position: absolute; inset: 0; background-image: radial-gradient(1.2px 1.2px at 14% 24%, rgba(255,255,255,.5), transparent), radial-gradient(1px 1px at 34% 76%, rgba(180,161,255,.55), transparent), radial-gradient(1.4px 1.4px at 58% 20%, rgba(255,255,255,.35), transparent), radial-gradient(1px 1px at 82% 70%, rgba(102,217,183,.45), transparent), radial-gradient(circle at 86% 30%, rgba(146,124,255,.22), transparent 45%); pointer-events: none; }
.roh-main { position: relative; z-index: 1; min-width: 0; flex: 1; }
.roh-label { display: inline-flex; align-items: center; gap: 5px; font-size: 11.5px; font-weight: 700; color: var(--amber); padding: 4px 9px; border-radius: 99px; background: var(--amber-soft); margin-bottom: 9px; }
.roh-num { font-size: 42px; font-weight: 800; color: var(--text); line-height: 1.1; letter-spacing: -0.03em; font-variant-numeric: tabular-nums; margin-bottom: 7px; }
.roh-num small { font-size: 14px; font-weight: 600; color: var(--muted); letter-spacing: 0; margin-left: 4px; }
.roh-sub { max-width: 600px; font-size: 12.5px; line-height: 1.72; color: var(--muted); margin-bottom: 13px; }
.roh-sub b { color: var(--pink); font-weight: 700; }
.roh-actions { display: flex; gap: 7px; flex-wrap: wrap; margin-bottom: 13px; }
.ro-modes { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 6px; max-width: 650px; }
.ro-mode { text-align: left; padding: 8px 10px; border-radius: 11px; border: 1px solid var(--line); background: var(--field); transition: all var(--t-fast); display: flex; flex-direction: column; gap: 2px; }
.ro-mode b { font-size: 11.5px; color: var(--text-2); }
.ro-mode small { font-size: 10px; color: var(--faint); line-height: 1.4; }
.ro-mode:hover { border-color: var(--line-strong); }
.ro-mode.on { border-color: var(--accent); background: var(--accent-soft); box-shadow: 0 0 0 2px var(--accent-soft); }
.ro-mode.on b { color: var(--accent); }
.roh-side { position: relative; z-index: 1; display: flex; flex-direction: column; gap: 6px; flex-shrink: 0; width: 206px; }
.roh-mini { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 7px 10px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); font-size: 11px; color: var(--muted); }
.roh-mini b { color: var(--text); font-size: 12px; white-space: nowrap; }
.roh-side-tip { display: flex; gap: 5px; margin-top: 4px; font-size: 10.5px; line-height: 1.55; color: var(--faint); }
.roh-side-tip :deep(svg) { flex-shrink: 0; margin-top: 3px; color: var(--mint); }

.ro-subjects { padding: 14px 16px 15px; border-radius: 17px; margin-bottom: 14px; }
.ro-subgrid { display: grid; grid-template-columns: repeat(auto-fill, minmax(210px, 1fr)); gap: 8px; }
.ro-subcard { text-align: left; padding: 10px 11px; border-radius: 12px; border: 1px solid var(--line); background: var(--field); display: flex; flex-direction: column; gap: 6px; transition: all var(--t-fast); }
.ro-subcard:hover { transform: translateY(-1px); border-color: var(--line-strong); box-shadow: var(--shadow); }
.ro-subcard.on { border-color: var(--accent); background: var(--accent-soft); }
.rs-top { display: flex; align-items: center; gap: 6px; min-width: 0; }
.rs-top i { width: 7px; height: 7px; border-radius: 50%; flex-shrink: 0; }
.rs-top b { font-size: 12.5px; color: var(--text); }
.rs-top em { margin-left: auto; font-style: normal; font-size: 10px; color: var(--muted); white-space: nowrap; }
.rs-bar { height: 4px; border-radius: 99px; background: var(--line); overflow: hidden; }
.rs-bar i { display: block; height: 100%; border-radius: 99px; }
.rs-meta { font-size: 10.5px; color: var(--faint); }
.rs-act { font-size: 10.5px; font-weight: 700; color: var(--accent); }
.ro-sub-empty { padding: 10px 2px 2px; font-size: 11.5px; }

.ro-cols { display: grid; grid-template-columns: minmax(0, 1.55fr) minmax(280px, 1fr); gap: 14px; align-items: start; }
.ro-col-main, .ro-col-side { display: flex; flex-direction: column; gap: 14px; min-width: 0; }
.ro-panel { padding: 15px 16px 16px; border-radius: 17px; }
.rp-head { display: flex; align-items: center; justify-content: space-between; gap: 10px; margin-bottom: 11px; }
.rp-title { display: flex; align-items: center; gap: 8px; min-width: 0; }
.rp-title h3 { margin: 0; font-size: 14px; font-weight: 750; color: var(--text); }
.rp-ico { width: 27px; height: 27px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; }
.rp-ico.amber { background: var(--amber-soft); color: var(--amber); }
.rp-ico.accent { background: var(--accent-soft); color: var(--accent); }
.rp-ico.mint { background: var(--mint-soft); color: var(--mint); }
.rp-count { font-size: 10.5px; padding: 2px 7px; border-radius: 99px; background: var(--field); color: var(--muted); font-weight: 600; }
.link-btn { display: inline-flex; align-items: center; gap: 3px; font-size: 11.5px; color: var(--muted); padding: 4px 6px; border-radius: 6px; }
.link-btn:hover { color: var(--accent); background: var(--accent-soft); }
.queue { display: flex; flex-direction: column; gap: 5px; }
.queue-item { display: flex; align-items: center; gap: 11px; padding: 10px 10px; border-radius: 12px; border: 1px solid transparent; transition: all var(--t-fast); }
.queue-item:hover { background: var(--field); border-color: var(--line); }
.queue-item.hard { background: color-mix(in srgb, var(--pink) 4%, transparent); }
.queue-item.pinned { border-color: color-mix(in srgb, var(--amber) 30%, transparent); }
.q-index { font-size: 11px; font-weight: 800; color: var(--faint); width: 24px; flex-shrink: 0; font-variant-numeric: tabular-nums; }
.q-main { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 4px; }
.q-top { display: flex; align-items: center; gap: 5px; flex-wrap: wrap; }
.q-subject { font-size: 10px; font-weight: 700; padding: 2px 6px; border-radius: 5px; color: var(--sc, var(--accent)); background: color-mix(in srgb, var(--sc, #b4a1ff) 14%, transparent); }
.q-chapter { font-size: 10.5px; color: var(--muted); }
.q-tag { font-size: 9.5px; font-weight: 700; padding: 1px 6px; border-radius: 99px; background: var(--field); color: var(--muted); border: 1px solid var(--line); }
.q-tag.hot { background: var(--pink-soft); color: var(--pink); border-color: transparent; }
.q-tag.due { background: var(--amber-soft); color: var(--amber); border-color: transparent; }
.q-tag.muted { opacity: .65; }
.q-title { font-size: 13px; font-weight: 650; color: var(--text); line-height: 1.5; }
.q-meta { font-size: 10px; color: var(--faint); line-height: 1.5; }
.q-actions { display: flex; gap: 5px; flex-shrink: 0; }
.q-more { text-align: center; font-size: 11px; color: var(--faint); padding: 7px 0 1px; }

.ro-empty { text-align: center; padding: 30px 16px 24px; }
.ro-empty.small { padding: 24px 16px 18px; }
.re-orb { width: 50px; height: 50px; margin: 0 auto 10px; border-radius: 16px; display: flex; align-items: center; justify-content: center; background: var(--mint-soft); color: var(--mint); }
.ro-empty h4 { margin: 0 0 6px; font-size: 14.5px; color: var(--text); }
.ro-empty p { margin: 0 0 12px; font-size: 11.5px; color: var(--faint); line-height: 1.65; }
.re-actions { display: flex; gap: 6px; justify-content: center; flex-wrap: wrap; }

.forecast { display: flex; align-items: flex-end; gap: 5px; height: 128px; padding: 6px 2px 0; }
.fc-col { flex: 1; display: flex; flex-direction: column; align-items: center; gap: 4px; height: 100%; min-width: 0; }
.fc-count { font-size: 10.5px; font-weight: 700; color: var(--text-2); }
.fc-bar-wrap { flex: 1; width: 100%; max-width: 24px; display: flex; align-items: flex-end; }
.fc-bar { width: 100%; border-radius: 6px 6px 3px 3px; background: linear-gradient(180deg, var(--accent), color-mix(in srgb, var(--accent) 55%, var(--mint))); transition: height 300ms var(--ease); }
.fc-bar.today { background: linear-gradient(180deg, var(--mint), color-mix(in srgb, var(--mint) 55%, var(--accent))); }
.fc-bar.empty { opacity: .22; }
.fc-label { font-size: 9.5px; color: var(--faint); white-space: nowrap; }
.fc-note { margin-top: 7px; font-size: 10.5px; line-height: 1.6; color: var(--faint); }
.rate-explain { display: flex; flex-direction: column; gap: 7px; }
.re-row { display: flex; gap: 9px; align-items: flex-start; padding: 8px 9px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); }
.re-ico { width: 26px; height: 26px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; font-size: 14px; flex-shrink: 0; }
.re-row.red .re-ico { background: var(--pink-soft); }
.re-row.orange .re-ico { background: var(--amber-soft); }
.re-row.green .re-ico { background: var(--mint-soft); }
.re-row b { display: block; font-size: 11.5px; color: var(--text); margin-bottom: 2px; }
.re-row small { display: block; font-size: 10.5px; line-height: 1.55; color: var(--muted); }
.fsrs-tip { display: flex; gap: 6px; margin-top: 9px; font-size: 10.5px; line-height: 1.6; color: var(--faint); }
.fsrs-tip :deep(svg) { flex-shrink: 0; margin-top: 3px; color: var(--mint); }
.rp-tips { display: flex; flex-direction: column; gap: 8px; }
.rp-tips > div { padding: 8px 10px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); }
.rp-tips b { display: block; font-size: 11.5px; color: var(--text-2); margin-bottom: 2px; }
.rp-tips small { display: block; font-size: 10.5px; line-height: 1.55; color: var(--muted); }

@media (max-width: 980px) {
  .ro-cols { grid-template-columns: 1fr; }
  .ro-hero { flex-direction: column; }
  .roh-side { width: 100%; flex-direction: row; flex-wrap: wrap; }
  .roh-mini { flex: 1; min-width: 132px; }
  .roh-side-tip { width: 100%; }
}
@media (max-width: 660px) {
  .ro-modes { grid-template-columns: 1fr; }
  .ro-scroll { padding: 16px 14px 48px; }
  .queue-item { flex-wrap: wrap; }
  .q-actions { width: 100%; justify-content: flex-end; }
}
</style>
