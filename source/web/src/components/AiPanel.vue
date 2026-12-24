<template>
  <aside class="ai-panel" :class="{ open: state.ui.rightOpen }" :style="{ width: state.ui.rightOpen ? state.ui.rightWidth + 'px' : '0px' }">
    <div class="ai-inner" :style="{ width: state.ui.rightWidth + 'px' }">
      <div class="ai-head">
        <div class="ai-brand">
          <span class="ai-orb"><Sparkles :size="15" /></span>
          <div>
            <div class="ai-title">星月助手</div>
            <div class="ai-sub">V12.1.0 本地执行 · 学习操作与流式对话</div>
          </div>
        </div>
        <div class="ai-head-actions">
          <button v-if="state.aiChat.thread.length" class="icon-btn" title="清空对话" :disabled="state.aiChat.busy" @click="clearThread"><Eraser :size="14" /></button>
          <button class="icon-btn" title="收起助手" @click="toggleRight()"><PanelRightClose :size="15" /></button>
        </div>
      </div>

      <div class="ai-model-row">
        <span class="am-label"><Cpu :size="12" /> 模型</span>
        <div class="am-select-wrap">
          <select :value="state.ai.mode" :disabled="state.aiChat.busy" @change="onModeChange">
            <option v-for="m in modes" :key="m.id" :value="m.id">{{ m.name }}</option>
          </select>
          <ChevronDown :size="11" />
        </div>
        <button class="am-more" title="打开 AI 模型管理中心" @click="state.modals.settings = true; state.settingsTab = 'ai'"><Settings2 :size="13" /></button>
        <button class="am-more" title="重新检测模型状态" @click="recheck"><RefreshCw :size="12" :class="{ spin: checking }" /></button>
      </div>

      <div class="ai-active-strip" :class="stripTone" :title="stripTitle">
        <span class="aas-dot"></span>
        <span class="aas-text">{{ stripText }}</span>
        <span v-if="activeCost" class="aas-cost" :class="{ paid: activePaid }">{{ activeCost }}</span>
      </div>

      <div class="ai-context">
        <BookOpen :size="12" />
        <span v-if="current">当前笔记：<b><MathText :text="current.title || '未命名笔记'" :break-lines="false" /></b></span>
        <span v-else>还没有打开笔记，可直接在下方输入问题</span>
      </div>

      <div class="ai-ops">
        <span class="ao-caption">直接执行</span>
        <button v-for="op in ACTION_QUICK" :key="op.key" class="ao-btn" :disabled="state.aiChat.busy" :title="op.desc" @click="runActionPreset(op.ask)">
          <span class="ao-ico"><component :is="op.icon" :size="13" /></span>
          <span class="ao-label">{{ op.label }}</span>
        </button>
      </div>

      <div class="ai-quick">
        <button v-for="q in QUICK" :key="q.task" class="aq-btn" :disabled="state.aiChat.busy" @click="runAi(q.task)">
          <span class="aq-ico"><component :is="q.icon" :size="14" /></span>
          <span class="aq-text"><span class="aq-label">{{ q.label }}</span><span class="aq-desc">{{ q.desc }}</span></span>
        </button>
      </div>

      <div class="ai-thread-wrap">
        <div ref="threadEl" class="ai-thread" @scroll.passive="onThreadScroll">
        <div v-if="!state.aiChat.thread.length" class="ai-welcome">
          <div class="aw-orb"><MoonStar :size="24" /></div>
          <h4>今晚想先攻克哪一块？</h4>
          <p>优先使用<strong>本地模型</strong>（Ollama / LM Studio），也支持自定义接口与复制桥接。没有可用模型时会自动使用<strong>本地规则整理</strong>，离线也能用，不会把内容发到未授权的地方。</p>
          <div class="aw-examples">
            <span class="aw-ex-title">现在可以直接让我帮你做：</span>
            <button v-for="ex in EXAMPLES" :key="ex" class="aw-ex" :disabled="state.aiChat.busy" @click="useExample(ex)">{{ ex }}</button>
          </div>
        </div>

        <template v-for="m in state.aiChat.thread" :key="m.id">
          <div v-if="m.role === 'user'" class="msg user">
            <div class="msg-bubble"><MathText :text="m.text" /></div>
          </div>
          <div v-else class="msg assistant">
            <div class="msg-meta">
              <span class="mm-orb"><Sparkles :size="11" :class="{ pulse: m.streaming }" /></span>
              <span class="mm-provider">{{ m.provider || '星月助手' }}</span>
              <span v-if="m.model" class="mm-model">{{ m.model }}</span>
              <span v-if="m.local" class="mm-tag local">{{ m.actionMode ? '本地操作' : '本地整理' }}</span>
              <span v-else-if="m.manual" class="mm-tag manual">复制桥接</span>
              <span v-if="m.cost" class="mm-tag" :class="m.paid ? 'paid' : 'free'">{{ m.cost }}</span>
              <span v-if="m.meta && m.meta.vision" class="mm-tag vision" title="本次回答结合了笔记中的原题截图">
                <Image :size="10" /><span>已结合原题截图</span>
              </span>
              <span v-if="m.meta && m.meta.consistency" class="mm-tag" :class="consistencyOk(m.meta.consistency) ? 'consistency-ok' : 'consistency-warn'" :title="consistencyTitle(m.meta.consistency)">
                <ShieldCheck v-if="consistencyOk(m.meta.consistency)" :size="10" /><CircleAlert v-else :size="10" />
                <span>{{ consistencyOk(m.meta.consistency) ? '图文核对通过' : '主题待核对' }}</span>
              </span>
              <span v-if="m.streaming" class="mm-stream">生成中</span>
            </div>
            <div class="msg-bubble" :class="{ streaming: m.streaming }" @contextmenu.prevent="openMsgMenu($event, m)">
              <div v-if="m.pending && !m.text" class="ai-typing"><span></span><span></span><span></span><em>{{ m.actionMode ? '正在执行学习操作…' : (m.manual ? '正在准备提示词…' : '星月正在连接模型…') }}</em></div>
              <template v-else>
                <div v-if="m.text" class="ai-rich" :class="{ 'is-streaming': m.streaming }" v-html="renderRich(m.text)"></div>
                <div v-else-if="!m.manual && !m.actionMode" class="ai-empty">模型没有返回内容。可以重新生成，或改用本地整理。</div>
                <div v-if="m.actions && m.actions.length && !m.pending" class="msg-action-btns">
                  <button v-for="(a, ai) in m.actions" :key="ai" class="mab-btn" :title="'点击执行：' + a.label" @click="runAssistantAction(a)">
                    <FolderOpen v-if="a.type === 'open-note'" :size="13" />
                    <BookOpen v-else-if="a.type === 'open-doc'" :size="13" />
                    <Eye v-else :size="13" />
                    <span>{{ a.label }}</span>
                  </button>
                </div>
                <div v-if="m.manual && m.prompt" class="ai-manual-box">
                  <div class="amb-head"><span>已为你准备好提示词</span><button class="btn sm" @click="copyText(m.prompt)"><Copy :size="12" />复制提示词</button></div>
                  <pre>{{ m.prompt }}</pre>
                  <div class="amb-note">复制到任意对话模型，把回复内容粘贴回笔记即可。是否收费取决于你使用的工具与服务条款。</div>
                </div>
                <div v-if="m.error" class="ai-err">
                  <CircleAlert :size="12" />
                  <span>{{ m.error }}<template v-if="m.text">（已保留已输出内容）</template></span>
                </div>
                <div v-else-if="m.notice" class="ai-notice"><ShieldCheck :size="12" /> {{ m.notice }}</div>
                <div v-if="consistencyWarn(m) && !m.error && !m.notice" class="ai-consistency-warn">
                  <CircleAlert :size="12" />
                  <span>AI 结果与原始题目主题可能不一致，已保留原文，请核对后重试</span>
                </div>
                <div v-if="m.costHint && !m.local && !m.manual" class="ai-cost-hint"><Coins :size="11" /> {{ m.costHint }}</div>
                <div v-if="!m.streaming && !m.pending" class="msg-actions">
                  <button v-if="m.text" @click="copyText(m.text)"><Copy :size="12" />复制</button>
                  <button v-if="m.text && m.manual && m.prompt" @click="copyText(m.prompt)"><Copy :size="12" />复制提示词</button>
                  <button v-if="current && m.text && !m.actionMode" :disabled="m.inserted" @click="insertAiMessage(m)"><FilePlus2 :size="12" />{{ m.inserted ? '已插入笔记' : '插入笔记' }}</button>
                  <button v-if="!state.aiChat.busy && !m.manual" title="重新生成" @click="regenerateAi(m)"><RotateCcw :size="12" />{{ m.actionMode ? '重新执行' : '重新生成' }}</button>
                  <button v-if="m.error && !m.local" class="fallback-btn" @click="tryLocalForMessage(m)"><WifiOff :size="12" />本地整理</button>
                </div>
                <div v-if="!m.streaming && !m.pending && m.text && current && !m.actionMode" class="msg-migrate">
                  <span class="mm-label"><CornerDownRight :size="11" />迁移到当前笔记：</span>
                  <button v-for="t in AI_MIGRATE_TARGETS" :key="t.key" class="mig-btn" :class="{ done: m.migrated && m.migrated[t.key] }" :title="'把这条回答写入当前笔记的「' + t.label + '」卡片'" @click="migrateAiMessage(m, t.key)">
                    <Check v-if="m.migrated && m.migrated[t.key]" :size="11" />{{ t.label }}
                  </button>
                </div>
              </template>
            </div>
          </div>
        </template>
      </div>
        <button v-if="!atBottom" class="ai-jump-bottom" :class="{ fresh: newBelow }" title="回到底部查看最新回复" @click="jumpToBottom">
          <ArrowDown :size="13" /><span>回到底部</span><i v-if="newBelow"></i>
        </button>
      </div>

      <div class="ai-input-wrap">
        <div class="ai-input-box">
          <textarea ref="composerEl" v-model="followup" rows="2" maxlength="1200" placeholder="问我问题，或让我整理专题档案、统计做题情况、打开笔记…" @keydown.enter.exact="imeEnter($event, sendFollowup)" @keydown.stop></textarea>
          <div class="aib-row">
            <span class="aib-hint">{{ state.aiChat.busy ? '星月正在处理，可随时停止生成' : 'Enter 发送 · Shift+Enter 换行' }}</span>
            <button v-if="state.aiChat.busy" class="aib-send stop" :disabled="state.aiChat.aborting" title="停止生成（保留已输出内容）" @click="abortAi">
              <LoaderCircle v-if="state.aiChat.aborting" :size="15" class="spin" />
              <Square v-else :size="13" fill="currentColor" />
            </button>
            <button v-else class="aib-send" :disabled="!followup.trim()" title="发送追问" @click="sendFollowup">
              <Send :size="14" />
            </button>
          </div>
        </div>
        <div class="ai-foot-note"><ShieldCheck :size="11" /> 仅在你点击后调用当前模型 · 未配置时自动离线整理 · 不向未授权服务发送内容</div>
      </div>
    </div>
    <div v-if="state.ui.rightOpen" class="ai-resizer" @mousedown="startResize"></div>
  </aside>
</template>

<script setup>
import { ref, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import {
  Sparkles, PanelRightClose, Eraser, Cpu, ChevronDown, Settings2, BookOpen, ScrollText, TextSelect, ClipboardList,
  CopyPlus, Lightbulb, MoonStar, Copy, FilePlus2, CircleAlert, LoaderCircle, Send, ShieldCheck, RefreshCw, Square,
  RotateCcw, Coins, WifiOff, ArrowDown, CornerDownRight, Check, FolderPlus, BarChart3, ListChecks, FolderOpen, Eye, Image
} from 'lucide-vue-next'
import {
  state, current, toggleRight, runAi, abortAi, regenerateAi, tryLocalForMessage, insertAiMessage, copyText, saveAiConfig,
  refreshAiStatus, updateUi, toast, migrateAiMessage, AI_MIGRATE_TARGETS, runAssistantAction
} from '../store.js'
import { renderTex, escapeHtml } from '../lib/tex.js'
import { imeEnter } from '../lib/ime.js'
import { renderReadableHtml } from '../lib/readableHtml.js'
import { openContextMenu, selectedTextAt } from '../lib/contextMenu.js'
// DeepSeek 有时在 \[...\] / \(...\) 内再套一层 $...$（如 $\ce{Ag+}$），KaTeX 不允许数学模式出现裸 $；渲染前去掉未转义的 $。
function renderMath(tex, display) {
  const src = String(tex ?? '').replace(/(?<!\\)\$/g, '')
  return renderTex(src, display)
}

const ACTION_QUICK = [
  { key: 'archive', label: '生成专题档案', desc: '按关键词把做过的题整理成独立档案', icon: FolderPlus, ask: '帮我建一个专题档案' },
  { key: 'stats', label: '做题统计', desc: '已做进度、正确率和错题明细', icon: BarChart3, ask: '我的做题情况统计' },
  { key: 'review', label: '今日复习清单', desc: '按到期错题生成复习清单笔记', icon: ListChecks, ask: '帮我生成今日复习清单' }
]
const EXAMPLES = [
  '帮我把做过的「单缝、空气劈尖」单独整理成专题档案',
  '单缝我做了哪些题？',
  '打开单缝、空气劈尖专题档案'
]
const QUICK = [
  { task: 'summarize', label: '总结当前笔记', desc: '梳理结构、提炼要点（有题图时结合原图核对）', icon: ScrollText },
  { task: 'explain', label: '解释选中文字', desc: '先在正文中选中一个片段', icon: TextSelect },
  { task: 'analyze', label: '原题解析', desc: '定位考点、思路与易错点', icon: ClipboardList },
  { task: 'similar', label: '相似题生成', desc: '同考点变式，举一反三', icon: CopyPlus },
  { task: 'extract', label: '知识点提取', desc: '转成可复习的清单', icon: Lightbulb }
]
const FALLBACK_MODES = [
  { id: 'auto', name: '自动（推荐）' }, { id: 'ark', name: '豆包 · 火山方舟' }, { id: 'manual', name: '豆包工作（复制桥接）' },
  { id: 'deepseek', name: 'DeepSeek' }, { id: 'ollama', name: 'Ollama 本地' }, { id: 'lmstudio', name: 'LM Studio 本地' },
  { id: 'custom', name: '自定义接口' }, { id: 'offline', name: '离线（只用本地整理）' }
]
const modes = computed(() => (state.ai.modes && state.ai.modes.length) ? state.ai.modes : FALLBACK_MODES)
// 图文一致性反馈：meta.consistency 形如 { ok, score, issues }；score 可能为 0~1 或 0~100，缺省时仅以 ok 判定
const CONSISTENCY_SCORE_MIN = 0.6
function consistencyScoreValue(c) {
  const s = Number(c && c.score)
  return Number.isFinite(s) ? s : null
}
function consistencyOk(c) {
  if (!c || c.ok !== true) return false
  const s = consistencyScoreValue(c)
  if (s == null) return true
  return s >= (s > 1 ? 60 : CONSISTENCY_SCORE_MIN)
}
function consistencyWarn(m) {
  const c = m.meta && m.meta.consistency
  return !!(c && c.ok === false)
}
function consistencyTitle(c) {
  const issues = Array.isArray(c && c.issues) ? c.issues.filter(Boolean) : []
  const score = c && c.score != null ? ('一致性得分：' + c.score) : ''
  return [score, issues.join('；')].filter(Boolean).join(' · ')
}
const threadEl = ref(null)
const followup = ref('')
const composerEl = ref(null)
const checking = ref(false)

const activeInfo = computed(() => (state.aiStatus && state.aiStatus.active) || null)
const activeCost = computed(() => {
  const a = activeInfo.value
  if (!a) return ''
  if (a.kind === 'manual') return '不产生费用'
  if (a.kind === 'offline') return '离线 · 不产生费用'
  return a.cost || ''
})
const activePaid = computed(() => !!(activeInfo.value && activeInfo.value.paid))
const stripTone = computed(() => {
  const a = activeInfo.value
  if (!a) return 'neutral'
  if (a.paid) return 'warn'
  if (a.kind === 'offline') return 'muted'
  return 'ok'
})
const stripText = computed(() => {
  const a = activeInfo.value
  const s = state.aiStatus
  if (!a) return '正在检测模型状态…'
  if (a.kind === 'manual') return '复制桥接 · 只准备提示词，不自动发送'
  if (a.kind === 'offline') {
    if (state.ai.mode === 'auto') {
      return s && !s.hasLocal ? '未检测到本地模型 · 将使用离线整理' : '当前将使用离线整理'
    }
    return '离线整理 · 不联网，不产生费用'
  }
  return '当前生效：' + a.provider + (a.model ? ' · ' + a.model : ' · 未选择模型')
})
const stripTitle = computed(() => {
  const s = state.aiStatus
  if (!s) return ''
  const o = s.ollama || {}, l = s.lmstudio || {}
  return 'Ollama：' + (o.reachable ? '已连接（' + (o.models || []).length + ' 个模型）' : '未检测到') + ' ｜ LM Studio：' + (l.reachable ? '已连接（' + (l.models || []).length + ' 个模型）' : '未检测到')
})

// 仅当用户停留在底部附近时跟随流式输出；用户上滚阅读后不再抢滚动，改显示「回到底部」
const atBottom = ref(true)
const newBelow = ref(false)
let scrollRaf = 0
function isNearBottom(el) {
  return !el || (el.scrollHeight - el.scrollTop - el.clientHeight) <= 72
}
function onThreadScroll() {
  const el = threadEl.value; if (!el) return
  const near = isNearBottom(el)
  atBottom.value = near
  if (near) newBelow.value = false
}
function scheduleStick(force = false) {
  if (force) { atBottom.value = true; newBelow.value = false }
  if (scrollRaf) cancelAnimationFrame(scrollRaf)
  scrollRaf = requestAnimationFrame(() => {
    scrollRaf = 0
    const el = threadEl.value; if (!el) return
    if (atBottom.value) {
      el.scrollTop = el.scrollHeight
    } else if (state.aiChat.busy || state.aiChat.thread.length) {
      newBelow.value = true
    }
  })
}
function jumpToBottom() {
  const el = threadEl.value; if (!el) return
  atBottom.value = true; newBelow.value = false
  el.scrollTop = el.scrollHeight
}
watch(() => state.aiChat.thread.length, () => { nextTick(() => scheduleStick(true)) })
watch(() => state.aiChat.thread.length ? state.aiChat.thread[state.aiChat.thread.length - 1].text : '', () => { nextTick(() => scheduleStick(false)) })
watch(() => state.aiChat.busy, (busy) => { if (busy) nextTick(() => scheduleStick(true)) })

function openMsgMenu(e, m) {
  if (!m) return
  const sel = selectedTextAt(e.target) || (window.getSelection && window.getSelection().toString()) || ''
  const items = []
  if (sel.trim()) {
    items.push({ group: '选中内容' })
    items.push({ label: '复制选中内容', desc: '只复制高亮的这段文字', icon: Copy, shortcut: 'Ctrl+C', action: () => copyText(sel, { message: '已复制选中内容' }) })
    items.push({ label: '引用选中内容追问', desc: '带入下方输入框，可编辑后再发送', icon: TextSelect, action: () => {
      if (state.aiChat.busy) { toast('助手正在回复，可先点击停止生成', 'info'); return }
      followup.value = '请解释这段内容：\n' + sel.trim().slice(0, 900)
      nextTick(() => { if (composerEl.value) composerEl.value.focus() })
      toast('已填入输入框，可继续编辑后发送', 'info')
    } })
    items.push({ sep: true })
  }
  const pending = !!(m.pending || m.streaming)
  const hasText = !!(m.text && m.text.trim())
  const actionItems = []
  if (hasText) actionItems.push({ label: '复制整条回答', desc: '复制完整文本内容', icon: Copy, shortcut: 'Ctrl+C', action: () => copyText(m.text, { message: '已复制整条回答' }) })
  if (m.manual && m.prompt) actionItems.push({ label: '复制提示词', desc: '复制用于外部模型的提示词', icon: Copy, action: () => copyText(m.prompt, { message: '已复制提示词' }) })
  if (current.value && hasText && !m.actionMode) actionItems.push({ label: m.inserted ? '已插入当前笔记' : '插入当前笔记', desc: m.inserted ? '这条回答已经在笔记末尾' : '追加到当前笔记末尾', icon: FilePlus2, checked: !!m.inserted, disabled: !!m.inserted, action: () => insertAiMessage(m) })
  if (pending) actionItems.push({ label: state.aiChat.aborting ? '正在停止生成…' : '停止生成', desc: '保留已输出内容，结束本次回答', icon: Square, danger: true, disabled: !!state.aiChat.aborting, action: () => abortAi() })
  else if (!state.aiChat.busy && !m.manual) actionItems.push({ label: m.actionMode ? '重新执行' : '重新生成', desc: m.actionMode ? '再执行一次这个本地操作' : '让当前模型重新回答一次', icon: RotateCcw, action: () => regenerateAi(m) })
  if (m.error && !m.local) actionItems.push({ label: '改用本地整理', desc: '模型失败时用本地规则离线整理', icon: WifiOff, action: () => tryLocalForMessage(m) })
  if (actionItems.length) items.push({ group: m.actionMode ? '操作记录' : '回答操作' }, ...actionItems)
  if (hasText && current.value && !m.actionMode) {
    items.push({ sep: true })
    items.push({ group: '迁移到当前笔记' })
    for (const t of AI_MIGRATE_TARGETS) {
      const done = !!(m.migrated && m.migrated[t.key])
      items.push({
        label: '迁移到「' + t.label + '」卡片',
        desc: done ? '已迁移，无需重复写入' : '写入当前笔记的「' + t.title + '」卡片',
        icon: CornerDownRight, checked: done, disabled: done,
        action: () => migrateAiMessage(m, t.key)
      })
    }
  }
  openContextMenu(e, {
    title: '星月助手回答',
    subtitle: [m.provider || '星月助手', m.model || '', m.local ? '本地整理' : (m.manual ? '复制桥接' : '')].filter(Boolean).join(' · '),
    icon: Sparkles, tone: 'violet', items
  })
}

onMounted(() => {
  refreshAiStatus()
})
onBeforeUnmount(() => {
  if (scrollRaf) { cancelAnimationFrame(scrollRaf); scrollRaf = 0 }
})

async function onModeChange(e) {
  const mode = e.target.value
  await saveAiConfig({ mode })
}
async function recheck() {
  if (checking.value) return
  checking.value = true
  try { await refreshAiStatus() } finally { checking.value = false }
}
function clearThread() {
  if (state.aiChat.busy) { toast('请先停止当前生成', 'info'); return }
  state.aiChat.thread = []
}
function sendFollowup() {
  const q = followup.value.trim()
  if (!q) return
  if (state.aiChat.busy) { toast('助手正在回复，可先点击停止生成', 'info'); return }
  followup.value = ''
  runAi('followup', { question: q })
}
function runActionPreset(q) {
  if (state.aiChat.busy) { toast('助手正在回复，可先点击停止生成', 'info'); return }
  runAi('followup', { question: q })
}
function useExample(q) {
  if (state.aiChat.busy) { toast('助手正在回复，可先点击停止生成', 'info'); return }
  followup.value = q
  nextTick(() => {
    if (composerEl.value) { composerEl.value.focus(); composerEl.value.setSelectionRange(q.length, q.length) }
  })
}
function renderInline(src) {
  // 按数学公式切分后再转义：$...$ / $$...$$ / \(...\) / \[...\] 交给 KaTeX + mhchem 渲染，其余保留 Markdown 行内样式
  const parts = String(src ?? '').split(/(\$\$[\s\S]+?\$\$|\$[^$\n]+?\$|\\\([\s\S]+?\\\)|\\\[[\s\S]+?\\\])/g)
  return parts.map(p => {
    if (p.startsWith('$$') && p.endsWith('$$') && p.length > 4) return '<span class="ai-math">' + renderMath(p.slice(2, -2), false) + '</span>'
    if (p.startsWith('\\(') && p.endsWith('\\)') && p.length > 4) return '<span class="ai-math">' + renderMath(p.slice(2, -2), false) + '</span>'
    if (p.startsWith('\\[') && p.endsWith('\\]') && p.length > 4) return '<span class="ai-math">' + renderMath(p.slice(2, -2), false) + '</span>'
    if (p.startsWith('$') && p.endsWith('$') && p.length > 2) return '<span class="ai-math">' + renderMath(p.slice(1, -1), false) + '</span>'
    // 正文中漏写 $ 的裸 \ce{...} 也按公式渲染；已处于 $...$ / \(...\) 内的 \ce 不会被拆开
    const chunks = p.split(/(\\ce\{(?:[^{}]|\{[^{}]*\})*\})/g)
    return chunks.map(q => {
      if (/^\\ce\{/.test(q)) return '<span class="ai-math">' + renderMath(q, false) + '</span>'
      // 全局适配：普通正文同样交给统一的可读文本渲染器，裸化学式/配离子/杂化/电子排布/上下标都能识别
      return renderReadableHtml(q, { breakLines: false }).replace(/\*\*(.+?)\*\*/g, '<strong>$1</strong>').replace(/`([^`]+)`/g, '<code>$1</code>')
    }).join('')
  }).join('')
}
function renderBlocks(src) {
  const lines = String(src || '').split('\n')
  const out = []
  let i = 0
  while (i < lines.length) {
    const line = lines[i]
    // 围栏代码块：公式/LaTeX/Markdown 围栏自动拆开按正文渲染，避免 AI 把公式当代码块输出
    const fence = line.match(/^\s*```([A-Za-z0-9_+-]*)\s*$/)
    if (fence) {
      const lang = (fence[1] || '').toLowerCase()
      const buf = []
      i++
      while (i < lines.length && !/^\s*```\s*$/.test(lines[i])) { buf.push(lines[i]); i++ }
      if (i < lines.length) i++
      const content = buf.join('\n')
      const formulaLike = /^(\s*)\$|\\ce\{|\\frac|\\mathrm|\\text|\\xrightarrow|\\begin\{|\\\[|\\\(/.test(content)
      if (!lang || ['latex', 'tex', 'math', 'markdown', 'md', 'katex', 'mhchem'].includes(lang) || formulaLike) out.push(renderBlocks(content))
      else out.push('<pre class="ai-code"><code>' + escapeHtml(content) + '</code></pre>')
      continue
    }
    // 块级公式 \[ ... \]（DeepSeek 常用此定界符，可跨行）
    if (/^\s*\\\[/.test(line)) {
      let rest = line.replace(/^\s*\\\[/, '')
      let closed = /\\\]\s*$/.test(rest)
      if (closed) rest = rest.replace(/\\\]\s*$/, '')
      const buf = rest.trim() ? [rest] : []
      i++
      while (!closed && i < lines.length) {
        const l = lines[i]
        if (/\\\]\s*$/.test(l)) { buf.push(l.replace(/\\\]\s*$/, '')); closed = true } else buf.push(l)
        i++
      }
      out.push('<div class="ai-display">' + renderMath(buf.join('\n').trim(), true) + '</div>')
      continue
    }
    // 块级公式 $$ ... $$（可跨行）
    if (/^\s*\$\$/.test(line)) {
      let rest = line.trim().slice(2)
      let closed = /\$\$\s*$/.test(rest) && rest.trim().length >= 2
      if (closed) rest = rest.replace(/\$\$\s*$/, '')
      const buf = rest.trim() ? [rest] : []
      i++
      while (!closed && i < lines.length) {
        const l = lines[i]
        if (/\$\$\s*$/.test(l)) { buf.push(l.replace(/\$\$\s*$/, '')); closed = true } else buf.push(l)
        i++
      }
      out.push('<div class="ai-display">' + renderMath(buf.join('\n').trim(), true) + '</div>')
      continue
    }
    if (/^#{1,4}\s+/.test(line)) out.push('<div class="ai-h">' + renderInline(line.replace(/^#{1,4}\s+/, '')) + '</div>')
    else if (/^\s*[-•*]\s+/.test(line)) out.push('<div class="ai-li">' + renderInline(line.replace(/^\s*[-•*]\s+/, '')) + '</div>')
    else if (/^\s*\d+[.、]\s*/.test(line)) out.push('<div class="ai-li num">' + renderInline(line) + '</div>')
    else if (/^\s*---+\s*$/.test(line)) out.push('<div class="ai-sep"></div>')
    else if (!line.trim()) out.push('<div class="ai-gap"></div>')
    else out.push('<div class="ai-p">' + renderInline(line) + '</div>')
    i++
  }
  return out.join('')
}
function renderRich(text) {
  let src = String(text || '').replace(/\r\n/g, '\n').trim()
  // AI 偶尔把整段回答包在单个代码围栏里：直接拆掉外层围栏恢复为正常排版
  const outer = src.match(/^```[A-Za-z0-9_+-]*\n([\s\S]*?)\n```$/)
  if (outer) src = outer[1].trim()
  // 裸 \ce{...} 在 renderInline 的普通文本段内按公式渲染，避免在 $...$ / \(...\) 内部再套一层 $ 破坏切分
  return renderBlocks(src)
}
function startResize(e) {
  const startX = e.clientX, startW = state.ui.rightWidth
  const move = ev => { const w = Math.max(300, Math.min(460, startW - (ev.clientX - startX))); updateUi({ rightWidth: Math.round(w) }) }
  const up = () => { window.removeEventListener('mousemove', move); window.removeEventListener('mouseup', up); document.body.style.cursor = ''; document.body.style.userSelect = '' }
  document.body.style.cursor = 'col-resize'; document.body.style.userSelect = 'none'
  window.addEventListener('mousemove', move); window.addEventListener('mouseup', up)
}
</script>

<style scoped>
.ai-panel { position: relative; flex-shrink: 0; height: 100%; background: linear-gradient(180deg, var(--side), var(--side-2)); border-left: 1px solid var(--line); transition: width var(--t-slow) var(--ease); overflow: visible; z-index: 18; }
.ai-panel:not(.open) { border-left-color: transparent; }
.ai-inner { height: 100%; min-height: 0; display: flex; flex-direction: column; overflow: hidden; opacity: 0; transition: opacity var(--t) var(--ease); }
.ai-panel.open .ai-inner { opacity: 1; }
.ai-resizer { position: absolute; left: -3px; top: 0; width: 6px; height: 100%; cursor: col-resize; z-index: 5; }
.ai-resizer:hover { background: linear-gradient(90deg, transparent, var(--accent-soft)); }

.ai-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 12px 12px 8px 14px; flex-shrink: 0; }
.ai-brand { display: flex; align-items: center; gap: 9px; }
.ai-orb { width: 32px; height: 32px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; color: var(--accent-ink); background: linear-gradient(135deg, var(--accent), var(--accent-2)); box-shadow: 0 5px 16px rgba(146, 124, 255, .28); }
.ai-title { font-size: 13.5px; font-weight: 750; color: var(--text); letter-spacing: .01em; }
.ai-sub { font-size: 10.5px; color: var(--faint); margin-top: 1px; }
.ai-head-actions { display: flex; gap: 2px; }
.icon-btn { width: 28px; height: 28px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--faint); border: 1px solid transparent; }
.icon-btn:hover:not(:disabled) { color: var(--accent); background: var(--accent-soft); }
.icon-btn:disabled { opacity: .4; }
.ai-model-row { display: flex; align-items: center; gap: 5px; padding: 2px 12px 6px 14px; flex-shrink: 0; }
.am-label { display: inline-flex; align-items: center; gap: 4px; font-size: 11px; color: var(--faint); flex-shrink: 0; }
.am-select-wrap { flex: 1; position: relative; display: flex; align-items: center; min-width: 0; }
.am-select-wrap select { appearance: none; width: 100%; height: 29px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); color: var(--text-2); font-size: 12px; padding: 0 24px 0 9px; outline: none; font-family: inherit; cursor: pointer; }
.am-select-wrap select:hover { border-color: var(--line-strong); }
.am-select-wrap select option { background: var(--card); color: var(--text); }
.am-select-wrap :deep(svg) { position: absolute; right: 8px; color: var(--faint); pointer-events: none; }
.am-more { width: 27px; height: 27px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--faint); border: 1px solid transparent; flex-shrink: 0; }
.am-more:hover { color: var(--accent); background: var(--accent-soft); }

.ai-active-strip { display: flex; align-items: center; gap: 6px; margin: 0 12px 7px 14px; padding: 5px 8px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); font-size: 10.5px; color: var(--muted); flex-shrink: 0; min-width: 0; }
.aas-dot { width: 6px; height: 6px; border-radius: 50%; background: var(--faint); flex-shrink: 0; }
.ai-active-strip.ok { border-color: color-mix(in srgb, var(--mint) 35%, var(--line)); background: var(--mint-soft); color: var(--text-2); }
.ai-active-strip.ok .aas-dot { background: var(--mint); box-shadow: 0 0 0 3px color-mix(in srgb, var(--mint) 22%, transparent); }
.ai-active-strip.warn { border-color: color-mix(in srgb, var(--amber) 38%, var(--line)); background: var(--amber-soft); color: var(--text-2); }
.ai-active-strip.warn .aas-dot { background: var(--amber); }
.ai-active-strip.muted .aas-dot { background: var(--faint); }
.aas-text { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-weight: 600; }
.aas-cost { flex-shrink: 0; font-size: 9.5px; padding: 1px 5px; border-radius: 4px; background: var(--mint-soft); color: var(--mint); font-weight: 700; }
.aas-cost.paid { background: var(--amber-soft); color: var(--amber); }

.ai-context { display: flex; align-items: center; gap: 5px; margin: 0 12px 9px 14px; padding: 6px 9px; border-radius: 8px; background: var(--accent-softer); font-size: 11px; color: var(--muted); flex-shrink: 0; }
.ai-context :deep(svg) { color: var(--accent); flex-shrink: 0; }
.ai-context span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ai-context b { color: var(--text-2); font-weight: 600; }

.ai-ops { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 5px; padding: 0 12px 8px; flex-shrink: 0; align-items: center; }
.ao-caption { grid-column: 1 / -1; font-size: 10px; color: var(--faint); font-weight: 650; letter-spacing: .02em; margin-bottom: -1px; }
.ao-btn { display: inline-flex; align-items: center; justify-content: center; gap: 4px; min-width: 0; height: 30px; padding: 0 5px; border-radius: 9px; background: var(--accent-softer); border: 1px solid color-mix(in srgb, var(--accent) 24%, var(--line)); color: var(--text-2); font-size: 11px; font-weight: 650; transition: all var(--t-fast); }
.ao-btn:hover:not(:disabled) { color: var(--accent); border-color: var(--accent); background: var(--accent-soft); transform: translateY(-1px); }
.ao-btn:active:not(:disabled) { transform: scale(.97); }
.ao-btn:disabled { opacity: .48; }
.ao-ico { display: inline-flex; align-items: center; color: var(--accent); flex-shrink: 0; }
.ao-label { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ai-quick { display: grid; grid-template-columns: 1fr 1fr; gap: 5px; padding: 0 12px 10px 12px; flex-shrink: 0; border-bottom: 1px solid var(--line); }
.aq-btn { display: flex; align-items: center; gap: 7px; padding: 7px 7px; border-radius: 10px; background: var(--card); border: 1px solid var(--line); text-align: left; transition: all var(--t-fast); min-width: 0; }
.aq-btn:hover:not(:disabled) { border-color: var(--line-strong); transform: translateY(-1px); box-shadow: var(--shadow); }
.aq-btn:active:not(:disabled) { transform: scale(.97); }
.aq-btn:disabled { opacity: .5; }
.aq-btn:first-child { grid-column: 1 / -1; }
.aq-ico { width: 26px; height: 26px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); flex-shrink: 0; }
.aq-text { display: flex; flex-direction: column; min-width: 0; gap: 1px; }
.aq-label { font-size: 12px; font-weight: 650; color: var(--text); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.aq-desc { font-size: 10px; color: var(--faint); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

.ai-thread-wrap { position: relative; flex: 1; min-height: 0; display: flex; flex-direction: column; }
.ai-thread { flex: 1; min-height: 0; overflow-y: auto; padding: 12px 12px 8px; display: flex; flex-direction: column; gap: 12px; overflow-anchor: none; scroll-behavior: auto; overscroll-behavior: contain; }
.ai-jump-bottom { position: absolute; left: 50%; bottom: 10px; transform: translateX(-50%); display: inline-flex; align-items: center; gap: 5px; height: 28px; padding: 0 11px; border-radius: 99px; background: var(--card); border: 1px solid var(--line-strong); color: var(--text-2); font-size: 11px; font-weight: 650; box-shadow: 0 4px 14px rgba(0,0,0,.22); z-index: 4; transition: all var(--t-fast); }
.ai-jump-bottom:hover { color: var(--accent); border-color: var(--accent); }
.ai-jump-bottom.fresh { color: var(--accent); border-color: var(--accent); }
.ai-jump-bottom i { width: 6px; height: 6px; border-radius: 50%; background: var(--accent); }
.ai-welcome { text-align: center; padding: 20px 10px 12px; }
.aw-orb { width: 54px; height: 54px; margin: 0 auto 12px; border-radius: 18px; display: flex; align-items: center; justify-content: center; color: var(--accent); background: radial-gradient(circle at 30% 25%, var(--accent-soft), var(--field)); border: 1px solid var(--line-strong); box-shadow: var(--shadow); }
.ai-welcome h4 { margin: 0 0 7px; font-size: 13.5px; color: var(--text); }
.ai-welcome p { margin: 0; font-size: 11.5px; line-height: 1.75; color: var(--faint); }
.ai-welcome strong { color: var(--mint); font-weight: 600; }
.aw-examples { display: flex; flex-direction: column; gap: 5px; margin-top: 12px; text-align: left; }
.aw-ex-title { font-size: 10.5px; color: var(--faint); font-weight: 650; margin-bottom: 1px; }
.aw-ex { width: 100%; text-align: left; padding: 6px 9px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); color: var(--text-2); font-size: 11px; line-height: 1.5; transition: all var(--t-fast); }
.aw-ex:hover:not(:disabled) { color: var(--accent); border-color: var(--accent); background: var(--accent-soft); }
.aw-ex:disabled { opacity: .5; }

.msg { display: flex; flex-direction: column; }
.msg.user { align-items: flex-end; }
.msg.user .msg-bubble { max-width: 88%; padding: 8px 11px; border-radius: 12px 12px 4px 12px; background: var(--accent); color: var(--accent-ink); font-size: 12.5px; line-height: 1.55; font-weight: 600; word-break: break-word; user-select: text; -webkit-user-select: text; cursor: text; }
.msg.user .msg-bubble :deep(.mt-inline .katex) { font-size: 1.02em; }
.msg.assistant { align-items: flex-start; }
.msg-meta { display: flex; align-items: center; gap: 5px; margin-bottom: 4px; padding-left: 2px; flex-wrap: wrap; }
.mm-orb { width: 18px; height: 18px; border-radius: 6px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); }
.mm-provider { font-size: 10.5px; font-weight: 600; color: var(--muted); }
.mm-model { font-size: 10px; color: var(--faint); max-width: 150px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.mm-tag { font-size: 9.5px; padding: 1px 5px; border-radius: 4px; font-weight: 700; white-space: nowrap; display: inline-flex; align-items: center; gap: 3px; }
.mm-tag svg { flex-shrink: 0; }
.mm-tag.local, .mm-tag.free { background: var(--mint-soft); color: var(--mint); }
.mm-tag.manual, .mm-tag.paid { background: var(--amber-soft); color: var(--amber); }
.mm-tag.vision { background: var(--accent-softer); color: var(--accent); }
.mm-tag.consistency-ok { background: var(--mint-soft); color: var(--mint); }
.mm-tag.consistency-warn { background: var(--amber-soft); color: var(--amber); }
.mm-stream { font-size: 9.5px; color: var(--accent); font-weight: 650; animation: softPulse 1.2s ease-in-out infinite; }
.msg.assistant .msg-bubble { width: 100%; min-width: 0; max-width: 100%; padding: 10px 12px; border-radius: 4px 13px 13px 13px; background: var(--card); border: 1px solid var(--line); box-shadow: 0 3px 12px rgba(0, 0, 0, .08); overflow-wrap: anywhere; user-select: text; -webkit-user-select: text; }
.msg { min-width: 0; max-width: 100%; }
.msg-bubble { min-width: 0; max-width: 100%; overflow-wrap: anywhere; }
.msg.assistant .msg-bubble.streaming { border-color: color-mix(in srgb, var(--accent) 42%, var(--line)); }
.ai-rich { font-size: 12.5px; line-height: 1.72; color: var(--text-2); word-break: break-word; overflow-wrap: anywhere; min-width: 0; max-width: 100%; user-select: text; -webkit-user-select: text; cursor: text; }
.ai-rich :deep(*), .ai-code, .ai-code code { user-select: text; -webkit-user-select: text; }
.ai-rich.is-streaming::after { content: '▍'; margin-left: 1px; color: var(--accent); animation: caretBlink 1s steps(2) infinite; }
.ai-rich :deep(.ai-h) { font-size: 13px; font-weight: 700; color: var(--text); margin: 7px 0 3px; }
.ai-rich :deep(.ai-h:first-child) { margin-top: 0; }
.ai-rich :deep(.ai-p) { margin: 2px 0; }
.ai-rich :deep(.ai-gap) { height: 5px; }
.ai-rich :deep(.ai-li) { position: relative; padding-left: 12px; margin: 3px 0; }
.ai-rich :deep(.ai-li)::before { content: ''; position: absolute; left: 2px; top: .68em; width: 4px; height: 4px; border-radius: 50%; background: var(--accent); }
.ai-rich :deep(.ai-li.num) { padding-left: 2px; }
.ai-rich :deep(.ai-li.num)::before { display: none; }
.ai-rich :deep(.ai-sep) { height: 1px; background: var(--line); margin: 8px 0; }
.ai-rich :deep(.katex) { font-size: 1.03em; color: var(--text); }
.ai-rich :deep(.katex-display) { margin: 0; overflow-x: auto; overflow-y: hidden; padding: 1px 0; }
.ai-rich :deep(.ai-math) { display: inline; white-space: nowrap; }
.ai-rich :deep(.ai-display) { margin: 6px 0; padding: 6px 8px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); overflow-x: auto; }
.ai-rich :deep(.ai-display .katex-display) { margin: 0; }
.ai-rich :deep(.ai-code) { margin: 5px 0; padding: 7px 9px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); overflow-x: auto; font-family: 'Cascadia Code', Consolas, monospace; font-size: 11.5px; line-height: 1.55; color: var(--text-2); white-space: pre; }
.ai-rich :deep(.ai-code code) { background: none; padding: 0; color: inherit; font-size: inherit; }
.ai-rich :deep(strong) { color: var(--text); font-weight: 700; }
.ai-rich :deep(code) { font-family: 'Cascadia Code', Consolas, monospace; font-size: .9em; color: var(--accent); background: var(--accent-softer); padding: 1px 4px; border-radius: 4px; }
.ai-empty { font-size: 12px; color: var(--faint); line-height: 1.65; }
.ai-typing { display: flex; align-items: center; gap: 4px; font-size: 12px; color: var(--faint); padding: 3px 0; }
.ai-typing span { width: 5px; height: 5px; border-radius: 50%; background: var(--accent); animation: bounce 1.1s infinite ease-in-out; }
.ai-typing span:nth-child(2) { animation-delay: .15s; }
.ai-typing span:nth-child(3) { animation-delay: .3s; }
.ai-typing em { font-style: normal; margin-left: 4px; }
.msg-action-btns { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 9px; padding-top: 8px; border-top: 1px dashed var(--line); user-select: none; }
.mab-btn { display: inline-flex; align-items: center; gap: 5px; min-height: 28px; padding: 0 10px; border-radius: 8px; background: linear-gradient(135deg, var(--accent-soft), var(--field)); border: 1px solid color-mix(in srgb, var(--accent) 38%, var(--line)); color: var(--text-2); font-size: 11px; font-weight: 650; transition: all var(--t-fast); max-width: 100%; }
.mab-btn span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.mab-btn:hover { color: var(--accent); border-color: var(--accent); background: var(--accent-soft); transform: translateY(-1px); box-shadow: 0 3px 10px rgba(0,0,0,.12); }
.mab-btn:active { transform: scale(.97); }
.ai-manual-box { margin-top: 9px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); overflow: hidden; }
.amb-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 7px 9px; font-size: 11px; font-weight: 600; color: var(--amber); border-bottom: 1px solid var(--line); }
.ai-manual-box pre { margin: 0; padding: 9px 10px; max-height: 150px; overflow: auto; white-space: pre-wrap; word-break: break-word; font-family: 'Microsoft YaHei UI', sans-serif; font-size: 11px; line-height: 1.65; color: var(--muted); user-select: text; -webkit-user-select: text; cursor: text; }
.amb-note { padding: 6px 9px 8px; font-size: 10px; line-height: 1.55; color: var(--faint); border-top: 1px dashed var(--line); }
.ai-err { display: flex; align-items: flex-start; gap: 5px; margin-top: 7px; padding: 6px 8px; border-radius: 8px; background: color-mix(in srgb, var(--danger, #ff8a9a) 12%, transparent); font-size: 10.5px; line-height: 1.55; color: var(--danger, #ff8a9a); }
.ai-err :deep(svg) { flex-shrink: 0; margin-top: 2px; }
.ai-notice { display: flex; align-items: flex-start; gap: 5px; margin-top: 7px; font-size: 10.5px; line-height: 1.55; color: var(--faint); }
.ai-notice :deep(svg) { flex-shrink: 0; margin-top: 2px; color: var(--mint); }
.ai-consistency-warn { display: flex; align-items: flex-start; gap: 5px; margin-top: 7px; padding: 6px 8px; border-radius: 8px; background: var(--amber-soft); font-size: 10.5px; line-height: 1.55; color: var(--amber); }
.ai-consistency-warn :deep(svg) { flex-shrink: 0; margin-top: 2px; }
.ai-cost-hint { display: flex; align-items: center; gap: 4px; margin-top: 6px; font-size: 10px; color: var(--faint); }
.msg-actions { display: flex; gap: 4px; margin-top: 8px; padding-top: 7px; border-top: 1px solid var(--line); flex-wrap: wrap; user-select: none; }
.msg-actions button { display: inline-flex; align-items: center; gap: 4px; height: 24px; padding: 0 7px; border-radius: 6px; font-size: 10.5px; color: var(--faint); }
.msg-actions button:hover:not(:disabled) { color: var(--accent); background: var(--accent-soft); }
.msg-actions button.fallback-btn { color: var(--mint); background: var(--mint-soft); }
.msg-actions button:disabled { opacity: .55; }
.msg-migrate { display: flex; flex-wrap: wrap; align-items: center; gap: 4px; margin-top: 6px; padding-top: 6px; border-top: 1px dashed var(--line); user-select: none; }
.mm-label { display: inline-flex; align-items: center; gap: 3px; font-size: 10px; color: var(--faint); margin-right: 2px; }
.mig-btn { display: inline-flex; align-items: center; gap: 2px; height: 22px; padding: 0 7px; border-radius: 6px; border: 1px solid var(--line); background: var(--field); color: var(--muted); font-size: 10px; transition: all var(--t-fast); }
.mig-btn:hover { color: var(--accent); border-color: var(--accent); background: var(--accent-soft); }
.mig-btn.done { color: var(--mint); border-color: color-mix(in srgb, var(--mint) 45%, var(--line)); background: var(--mint-soft); }
.ai-ctx-menu { position: fixed; z-index: 200; min-width: 172px; padding: 4px; border-radius: 10px; background: var(--card); border: 1px solid var(--line-strong); box-shadow: 0 10px 30px rgba(0, 0, 0, .32); display: flex; flex-direction: column; gap: 2px; user-select: none; }
.ai-ctx-menu button { display: flex; align-items: center; gap: 6px; width: 100%; text-align: left; padding: 6px 8px; border-radius: 7px; font-size: 11.5px; color: var(--text-2); }
.ai-ctx-menu button:hover:not(:disabled) { background: var(--accent-soft); color: var(--accent); }
.ai-ctx-menu button:disabled { opacity: .45; }

.ai-input-wrap { flex-shrink: 0; padding: 8px 12px 8px; border-top: 1px solid var(--line); background: var(--side-2); }
.ai-input-box { border-radius: 12px; background: var(--field); border: 1px solid var(--line); padding: 8px 9px 6px; transition: border-color var(--t-fast), box-shadow var(--t-fast); }
.ai-input-box:focus-within { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }
.ai-input-box textarea { width: 100%; resize: none; background: transparent; border: none; outline: none; color: var(--text); font-family: inherit; font-size: 12.5px; line-height: 1.6; min-height: 42px; max-height: 110px; }
.ai-input-box textarea::placeholder { color: var(--faint); }
.aib-row { display: flex; align-items: center; justify-content: space-between; margin-top: 2px; gap: 8px; }
.aib-hint { font-size: 10px; color: var(--faint); }
.aib-send { width: 28px; height: 28px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; background: linear-gradient(135deg, var(--accent), var(--accent-2)); color: var(--accent-ink); transition: transform 120ms, opacity var(--t-fast); flex-shrink: 0; }
.aib-send.stop { background: var(--field); border: 1px solid var(--line-strong); color: var(--text-2); }
.aib-send:active:not(:disabled) { transform: scale(.92); }
.aib-send:disabled { opacity: .35; }
.ai-foot-note { display: flex; align-items: center; justify-content: center; gap: 4px; margin-top: 6px; font-size: 9.5px; line-height: 1.5; color: var(--faint); text-align: center; }
.spin { animation: spin .9s linear infinite; }
.pulse { animation: softPulse 1.2s ease-in-out infinite; }
@keyframes bounce { 0%, 80%, 100% { transform: translateY(0); opacity: .45; } 40% { transform: translateY(-4px); opacity: 1; } }
@keyframes softPulse { 0%, 100% { opacity: .45; } 50% { opacity: 1; } }
@keyframes caretBlink { 0%, 50% { opacity: 1; } 51%, 100% { opacity: 0; } }
</style>
