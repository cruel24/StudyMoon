<template>
  <div class="cw">
    <header class="cw-head">
      <div class="cw-title">
        <span class="cw-logo"><ScanLine :size="17" /></span>
        <div><b>截图收集</b><small>自动识别 · 关闭保留草稿</small></div>
      </div>
      <button class="btn sm" :disabled="busy" @click="askShot">问 AI / 解题</button>
      <span class="kbd cw-kbd">{{ settings.shortcuts.capture || 'Alt+Q' }}</span>
    </header>

    <div class="cw-body">
      <Transition name="fade">
        <div v-if="done" class="cw-done"><CircleCheck :size="15" /> {{ done }}</div>
      </Transition>
      <div v-if="error" class="cw-error"><TriangleAlert :size="14" /> {{ error }}</div>
      <div v-if="autoPaused" class="cw-pause" data-testid="auto-pause">
        <TriangleAlert :size="14" />
        <span>{{ autoPaused }}</span>
        <button class="btn primary sm" data-testid="auto-pause-confirm" @click="confirmPaused">确认并收进后台</button>
        <button class="link-btn" @click="dismissPause">继续核对</button>
      </div>

      <button class="snip-btn" :disabled="snipBusy" @click="resnip">
        <span class="sb-ico"><ScanLine :size="18" /></span>
        <span class="sb-text"><b>{{ snipBusy ? '正在截取…' : '截取新题目' }}</b><small>隐藏本窗口让你框选屏幕，可连续截图，结果自动累积</small></span>
        <span class="kbd">{{ settings.shortcuts.capture || 'Alt+Q' }}</span>
      </button>

      <template v-if="shots.length">
        <div class="cw-sec-head"><span>已收集 {{ shots.length }} 张截图</span><button class="link-btn" @click="clearAll"><Trash2 :size="11" /> 清空</button></div>
        <div class="cw-shots">
          <div v-for="(sh, i) in shots" :key="shotKey(sh) + '-' + i" class="shot card">
            <div v-if="sh.rel" class="shot-thumb"><img :src="assetUrl(sh.rel)" alt="题目截图" /></div>
            <div class="shot-info">
              <span class="shot-idx"><b>{{ i + 1 }}</b>{{ sh.name || 'WPS 截图' }}<template v-if="sh.text"> · 已识别 {{ sh.text.length }} 字</template></span>
              <div v-if="sh.decision || sh.quality != null" class="shot-badges">
                <span v-if="sh.decision" class="shot-badge" :class="shotTone(sh)">
                  M6 置信度 {{ shotPercent(sh) }}% · {{ sh.decisionLabel || sh.decision }}
                </span>
                <span v-if="sh.quality != null" class="shot-badge muted">
                  图像质量 Q={{ Number(sh.quality).toFixed(2) }} · {{ sh.passes || 1 }} 次识别 · {{ variantLabel(sh.bestVariant) }}
                </span>
                <span v-if="sh.needsReview" class="shot-badge warn">需人工核对</span>
                <span v-if="sh.selectedSource === 'paddle'" class="shot-badge ok">本地 PP-OCRv6 主识别{{ sh.selectedEngine ? ' · ' + shortEngine(sh.selectedEngine) : '' }}</span>
                <span v-if="sh.selectedSource === 'paddle' && sh.externalOcrUsed" class="shot-badge">外部 OCR 已对照</span>
                <span v-else-if="sh.selectedSource === 'external'" class="shot-badge ok">外部 OCR 主识别{{ sh.externalEngine ? ' · ' + shortEngine(sh.externalEngine) : '' }}</span>
                <span v-else-if="sh.externalOcrUsed" class="shot-badge ok">外部 OCR 兜底（系统 OCR 对照）</span>
                <span v-if="externalFormulas(sh).length" class="shot-badge ok">外部公式候选 {{ externalFormulas(sh).length }} 条</span>
                <span v-if="sh.externalLayoutUsed" class="shot-badge ok">外部版面</span>
                <span v-if="sh.externalForced" class="shot-badge">已手动外部复核</span>
                <span v-if="sh.externalOcrError" class="shot-badge warn" :title="sh.externalOcrError">外部 OCR 未返回</span>
                <span v-if="sh.externalFormulaError" class="shot-badge warn" :title="sh.externalFormulaError">外部公式未返回</span>
              </div>
              <p class="shot-summary" data-testid="shot-summary"><MathText :text="sh.text || '（未识别到文字，仅保留截图）'" :break-lines="false" /></p>
              <div v-if="sh.retakeHint" class="shot-warn"><TriangleAlert :size="11" /> {{ sh.retakeHint }}</div>
              <div v-if="sh.rel" class="shot-tools">
                <button class="link-btn tool-btn" :disabled="!!rerunBusy[sh.rel]" @click.stop="rerunExternal(sh)">
                  <RefreshCw :size="11" /> {{ rerunBusy[sh.rel] ? '外部引擎重识别中…' : '外部增强重识别' }}
                </button>
                <small v-if="sh.externalOcrError" class="tool-err" :title="sh.externalOcrError">{{ String(sh.externalOcrError).slice(0, 38) }}</small>
                <small v-else-if="sh.externalEngine" class="tool-ok">{{ shortEngine(sh.externalEngine) }}</small>
              </div>
              <div v-if="shotAlternatives(sh).length > 1" class="shot-alts" data-testid="shot-alts">
                <div class="sa-head"><Layers :size="11" /> 识别结果对照 · {{ shotAlternatives(sh).length }} 个引擎结果，原文不会被覆盖</div>
                <div v-for="(a, ai) in shotAlternatives(sh)" :key="ai" class="shot-alt" :class="{ on: isAltCurrent(sh, a) }" :data-testid="'shot-alt-' + ai">
                  <div class="sa-info">
                    <b>{{ a.label || a.source }}<span v-if="a.selected && isAltCurrent(sh, a)" class="sa-cur">当前</span></b>
                    <small class="sa-text" data-testid="shot-alt-text"><MathText :text="a.text || '（空）'" :break-lines="false" /></small>
                  </div>
                  <span class="sa-conf">{{ Math.round((Number(a.confidence) || 0) * 100) }}%</span>
                  <button class="btn sm" :disabled="isAltCurrent(sh, a)" @click.stop="applyAlternative(sh, a)">{{ isAltCurrent(sh, a) ? '使用中' : '采用此结果' }}</button>
                </div>
              </div>
              <div v-if="shotCandidates(sh).length" class="shot-cands">
                <div v-for="(c, ci) in shotCandidates(sh)" :key="ci" class="shot-cand">
                  <div class="sc-text">
                    <b data-testid="shot-cand-title"><span v-if="c.external" class="cand-tag">外部公式</span>{{ c.external ? '公式候选：' : '疑似误识别：' }}<MathText :text="c.segmentOriginal || c.original || ''" :break-lines="false" /></b>
                    <small data-testid="shot-cand-reason"><MathText :text="(c.reason || '') + ' → 建议改为「' + (c.plain || c.latex || '') + '」'" :break-lines="false" /></small>
                  </div>
                  <button class="btn sm" :disabled="isApplied(sh, c)" @click.stop="applyCandidate(sh, c)">
                    {{ isApplied(sh, c) ? '已采用' : '采用候选' }}
                  </button>
                </div>
              </div>
              <div v-if="sh.decision" class="shot-fb">
                <span>这次识别准确吗？</span>
                <button class="link-btn" :class="{ active: fbState[sh.rel] === true }" @click.stop="feedbackShot(sh, true)">准确</button>
                <button class="link-btn" :class="{ active: fbState[sh.rel] === false }" @click.stop="feedbackShot(sh, false)">有误</button>
                <small v-if="fbState[sh.rel] != null">已记录，用于 M6 校准</small>
              </div>
            </div>
            <button class="shot-del" title="移除这张截图" @click="removeShot(i)"><X :size="14" /></button>
          </div>
        </div>
      </template>
      <div v-else class="cw-empty">
        <div class="ce-ico"><ImagePlus :size="24" /></div>
        <p>还没有截图。把 WPS 或网页里的题目框选下来，星月会自动识别文字并放到这里，多张截图可以合并成一篇笔记。</p>
        <button class="btn primary" @click="resnip"><ScanLine :size="14" />截取第一张题目</button>
      </div>

      <div class="cw-fields">
        <div class="cw-field grow"><label>标题</label><input v-model="title" class="field" placeholder="自动从题目生成，可修改" maxlength="60" @input="titleTouched = true" />
          <div v-if="title.trim() && containsMathSyntax(title)" class="cw-title-preview" data-testid="cw-title-preview"><span>标题预览</span><MathText :text="title" :break-lines="false" /></div>
        </div>
        <div class="cw-field subj"><label>学科</label><select v-model="subject" class="field" @change="subjectTouched = true"><option v-for="s in subjectOptions" :key="s" :value="s">{{ s }}</option></select></div>
      </div>

      <label class="cw-autoai" :class="{ off: !autoAi }">
        <input type="checkbox" v-model="autoAi" />
        <span class="cw-autoai-track"><i></i></span>
        <span class="cw-autoai-text">
          <b>截图后自动收进后台 · 定时 AI 归档</b>
          <small>{{ autoAi ? (autoTimer ? '识别文字已到达，正在自动收进后台（不跳转主窗口）…' : '截图识别完成后自动保存到本地，不打断当前屏幕；AI 按设定周期整理重点、关联知识、易错提醒、自测与错题并归档') : '已关闭自动提交：仍可手动点「转为笔记」，或勾选后享受截图即收集与定时归档' }}</small>
        </span>
      </label>

      <div class="cw-text">
        <div class="cw-text-head"><label>识别文字（可编辑）</label><span>{{ text.length }} 字</span></div>
        <textarea v-model="text" class="field cw-textarea" rows="5" placeholder="OCR 识别结果会出现在这里，可直接输入 $...$、\ce{...}、x^2、H_2O 等公式与上下标…" @input="textTouched = true; cancelAutoTimer()"></textarea>
        <div v-if="text.trim() && containsMathSyntax(text)" class="cw-math-preview">
          <div class="cw-math-head">公式 / 上下标识别预览 <span>实时渲染，不改写上方原文</span></div>
          <div class="cw-math-body"><MathText :text="text" /></div>
        </div>
      </div>
    </div>

    <footer class="cw-foot">
      <button class="btn ghost sm" @click="cancel">取消</button>
      <button class="btn sm" :disabled="busy || (!text.trim() && !shots.length)" @click="commit('inbox')">存收集箱</button>
      <span class="cw-foot-tip">关闭保留草稿</span>
      <button class="btn sm" :disabled="busy || (!text.trim() && !shots.length)" @click="commit('mistake')"><NotebookPen :size="13" />加入错题本</button>
      <button class="btn primary sm" :disabled="busy || (!text.trim() && !shots.length)" @click="commit('note')"><FilePlus :size="13" />{{ busy ? '正在收进后台…' : '转为笔记' }}</button>
    </footer>
    <AppDialog />
    <QuickAsk />
  </div>
</template>

<script setup>
import { ref, computed, watch, onMounted, onBeforeUnmount } from 'vue'
import { ScanLine, CircleCheck, TriangleAlert, ImagePlus, Trash2, X, NotebookPen, FilePlus, RefreshCw, Layers, Wand2 } from 'lucide-vue-next'
import { call, isHost, onHostEvent, assetUrl, host } from '../lib/bridge.js'
import { SUBJECTS, guessSubject, titleFromText, pickSubjectForText } from '../lib/doc.js'
import { containsMathSyntax } from '../lib/mathtext.js'
import MathText from './MathText.vue'
import QuickAsk from './QuickAsk.vue'
import AppDialog from './AppDialog.vue'
import { confirmDialog } from '../store.js'

const settings = ref({ shortcuts: { capture: 'Alt+Q' }, theme: 'dark' })
const shots = ref([])
const text = ref('')
const title = ref('')
const subject = ref('其他')
const subjectOptions = computed(() => {
  const raw = settings.value && settings.value.subjects
  const saved = Array.isArray(raw) ? raw.map(x => (typeof x === 'string' ? x : (x && x.name) || '')).filter(Boolean) : []
  const list = saved.length ? [...saved] : [...SUBJECTS]
  if (subject.value && !list.includes(subject.value)) list.push(subject.value)
  return [...new Set(list)]
})
const textTouched = ref(false)
const titleTouched = ref(false)
const subjectTouched = ref(false)
const busy = ref(false)
const snipBusy = ref(false)
const done = ref('')
const error = ref('')
const fbState = ref({})
const appliedState = ref({})
const rerunBusy = ref({})
const autoPaused = ref('')
const AI_AUTO_KEY = 'studymoon_v9_capture_autoai'
const autoAi = ref((() => { try { return localStorage.getItem(AI_AUTO_KEY) !== '0' } catch (e) { return true } })())
const autoTimer = ref(null)
let offEvent = null
let doneTimer = null
let retryTimer = null
let autoAt = 0
watch(autoAi, (v) => { try { localStorage.setItem(AI_AUTO_KEY, v ? '1' : '0') } catch (e) {} if (!v) cancelAutoTimer() })
function askShot() {
  cancelAutoTimer()
  window.dispatchEvent(new CustomEvent('studymoon-ask', { detail: { source: '截图', text: text.value, rel: shots.value.at(-1)?.rel || '' } }))
}
function cancelAutoTimer() {
  if (autoTimer.value) { clearTimeout(autoTimer.value); autoTimer.value = null }
  autoAt = 0
}
function scheduleAutoCommit() {
  cancelAutoTimer()
  autoPaused.value = ''
  if (!autoAi.value || busy.value || document.querySelector('.moon-ask') || document.hidden) return
  const latest = shots.value && shots.value.length ? shots.value[shots.value.length - 1] : null
  if (hasReviewItems(latest)) {
    autoPaused.value = '识别结果含有待核对项（需人工核对 / 公式候选 / 引擎对照），已暂停自动提交；核对或采用候选后点「确认并收进后台」。'
    return
  }
  autoAt = Date.now() + 1500
  autoTimer.value = setTimeout(async () => {
    autoTimer.value = null; autoAt = 0
    if (!autoAi.value || busy.value || document.querySelector('.moon-ask') || document.hidden) return
    if (!text.value.trim()) return
    done.value = ''
    await commit('note', { auto: true })
  }, 1500)
}
function dismissPause() { autoPaused.value = '' }
async function confirmPaused() { dismissPause(); await commit('note', { auto: true }) }
function hasReviewItems(sh) {
  if (!sh) return false
  return !!sh.needsReview || shotCandidates(sh).length > 0 || shotAlternatives(sh).length > 1 || !!sh.retakeHint
}

function shotPercent(sh) { return sh && sh.confidence != null ? Math.round(Number(sh.confidence) * 100) : 0 }
function shotTone(sh) {
  if (!sh) return 'muted'
  if (sh.decision === 'show') return 'ok'
  if (sh.decision === 'mark' || sh.decision === 'review') return 'warn'
  return 'bad'
}
function variantLabel(v) {
  return v === 'baseline' ? '原图' : v === 'light' ? '轻度增强' : v === 'strong' ? '强增强' : v === 'invert' ? '反色增强' : v === 'paddleocr' ? '本地 PP-OCRv6' : (v || '原图')
}
function externalFormulas(sh) {
  return Array.isArray(sh && sh.externalFormulas) ? sh.externalFormulas.filter(f => f && (f.latex || f.plain)) : []
}
function shotAlternatives(sh) {
  return Array.isArray(sh && sh.alternatives) ? sh.alternatives.filter(a => a && typeof a.text === 'string' && a.text.trim()) : []
}
function shortEngine(name) {
  const s = String(name || '').replace(/^StudyMoon\s*/i, '').replace(/^外部\s*/, '')
  return s.length > 26 ? s.slice(0, 24) + '…' : s
}
function shotCandidates(sh) {
  const out = []
  const seen = new Set()
  const chem = Array.isArray(sh && sh.chemCandidates) ? sh.chemCandidates : []
  for (const c of chem) {
    if (!c || !(c.plain || c.latex)) continue
    const key = String(c.segmentOriginal || c.original || '') + '|' + String(c.plain || c.latex || '')
    if (seen.has(key)) continue
    seen.add(key); out.push(c)
  }
  for (const f of externalFormulas(sh)) {
    const orig = String(f.original || f.segmentOriginal || '').trim()
    const lx = String(f.latex || f.plain || '').trim()
    if (!orig || !lx) continue
    const key = orig + '|' + lx
    if (seen.has(key)) continue
    seen.add(key)
    const eng = sh && sh.externalFormulaEngine ? ' · ' + shortEngine(sh.externalFormulaEngine) : ''
    out.push({
      segmentOriginal: orig, original: orig, plain: lx, latex: lx,
      score: f.confidence != null ? f.confidence : 0.85,
      reason: '外部公式引擎复核候选' + eng, external: true
    })
  }
  return out
}
function isAltCurrent(sh, a) {
  if (!sh || !a) return false
  return String(a.text || '').trim() === String(sh.text || '').trim()
}
function replaceRecognizedText(oldText, newText) {
  const oldV = String(oldText || ''), newV = String(newText || '')
  if (oldV && text.value.includes(oldV)) { text.value = text.value.replace(oldV, newV); return true }
  if (!oldV.trim()) {
    if (newV.trim()) text.value = (text.value ? text.value.replace(/\s+$/, '') + '\n' : '') + newV
    return true
  }
  return text.value.includes(newV.trim())
}
async function applyAlternative(sh, a) {
  const newText = String(a && a.text || '').trim()
  if (!newText) return
  const oldText = String(sh.text || '')
  cancelAutoTimer(); autoPaused.value = ''
  if (!replaceRecognizedText(oldText, newText)) {
    error.value = '识别文字区已被手动修改，未找到原结果；未自动覆盖，可手动粘贴：' + newText.slice(0, 36)
    return
  }
  error.value = ''; textTouched.value = true
  const updated = { ...sh, text: newText, selectedSource: a.source || (String(a.label || '').includes('外部') ? 'external' : 'windows'), selectedLabel: a.label || '', externalForced: true }
  updated.alternatives = shotAlternatives(sh).map(x => ({ ...x, selected: (x.label || '') === (a.label || '') && String(x.text || '').trim() === newText }))
  const idx = shots.value.findIndex(x => (x.rel && x.rel === sh.rel) || shotKey(x) === shotKey(sh))
  if (idx >= 0) shots.value.splice(idx, 1, updated)
  try { await call('captureUpdateShot', { rel: updated.rel, shot: updated }, 8000) } catch (e) {}
  done.value = '已采用「' + (a.label || '对照结果') + '」，识别文字已更新，原截图保留'
  if (doneTimer) clearTimeout(doneTimer)
  doneTimer = setTimeout(() => { done.value = '' }, 3600)
}
async function rerunExternal(sh) {
  if (!sh || !sh.rel || rerunBusy.value[sh.rel]) return
  cancelAutoTimer(); autoPaused.value = ''; error.value = ''
  rerunBusy.value = { ...rerunBusy.value, [sh.rel]: true }
  try {
    const res = await call('ocrAsset', { rel: sh.rel, forceEnhance: true }, 60000)
    if (!res || !res.ok) {
      const msg = res ? (res.externalOcrError || res.info || '未返回有效结果') : '宿主未返回结果'
      error.value = '外部增强识别失败：' + msg + (res && res.text ? '；已保留原识别结果' : '（请检查设置 → 识别设置中心的外部引擎地址，或先点「一键自动配置」）')
      return
    }
    const oldText = String(sh.text || '')
    const newText = String(res.text || '').trim()
    const updated = { ...sh, ...res, kind: sh.kind || 'question', rel: sh.rel, name: sh.name, createdAt: sh.createdAt, width: sh.width, height: sh.height, text: newText, externalForced: true }
    const idx = shots.value.findIndex(x => (x.rel && x.rel === sh.rel) || shotKey(x) === shotKey(sh))
    if (idx >= 0) shots.value.splice(idx, 1, updated)
    const replaced = replaceRecognizedText(oldText, newText)
    textTouched.value = true
    try { await call('captureUpdateShot', { rel: updated.rel, shot: updated }, 8000) } catch (e) {}
    done.value = '外部增强识别完成：' + (res.info || '已更新截图结果')
    if (!replaced) error.value = '截图结果已更新，但识别文字区被手动修改过，未自动覆盖；可复制新结果：' + newText.slice(0, 36)
    if (doneTimer) clearTimeout(doneTimer)
    doneTimer = setTimeout(() => { done.value = '' }, 4200)
  } catch (e) { error.value = '外部增强识别失败：' + (e.message || e) }
  finally { const nb = { ...rerunBusy.value }; delete nb[sh.rel]; rerunBusy.value = nb }
}
function candKey(sh, c) { return (sh.rel || '') + '|' + (c.segmentOriginal || c.original || '') + '|' + (c.plain || c.latex || '') }
function isApplied(sh, c) { return !!appliedState.value[candKey(sh, c)] }
async function applyCandidate(sh, c) {
  const from = String(c.segmentOriginal || c.original || '')
  const to = String(c.plain || c.latex || '')
  if (!from || !to) return
  let replaced = false
  if (text.value.includes(from)) { text.value = text.value.replace(from, to); replaced = true }
  else if ((sh.text || '').includes(from)) {
    // 当前编辑区可能已被改动：仅提示，不强行覆盖用户输入
    error.value = '识别文字区已被修改，未找到原片段「' + from + '」，请手动修改为：' + to
  } else {
    error.value = '未在识别文字中找到「' + from + '」，请手动确认'
  }
  if (!replaced) return
  textTouched.value = true
  appliedState.value = { ...appliedState.value, [candKey(sh, c)]: true }
  error.value = ''
  // V10.6.1-M：同步更新截图自身的识别文本并持久化，避免后续“外部增强重识别”/切换对照时仍拿旧文本比对
  const oldShotText = String(sh.text || '')
  if (oldShotText.includes(from)) {
    const updated = { ...sh, text: oldShotText.replace(from, to) }
    const idx = shots.value.findIndex(x => (x.rel && x.rel === sh.rel) || shotKey(x) === shotKey(sh))
    if (idx >= 0) shots.value.splice(idx, 1, updated)
    try { await call('captureUpdateShot', { rel: updated.rel, shot: updated }, 8000) } catch (e) {}
  }
  done.value = '已采用候选：' + from + ' → ' + to + '（保留原截图，仅修改识别文字）'
  if (doneTimer) clearTimeout(doneTimer)
  doneTimer = setTimeout(() => { done.value = '' }, 3600)
  try { await call('fusionFeedback', { modelId: 'M2', rawP: Number(c.score != null ? c.score : (sh.confidence || 0.8)), correct: true }) } catch (e) { /* 忽略 */ }
}
async function feedbackShot(sh, ok) {
  const rawP = Number(sh.fusion && sh.fusion.m1 != null ? sh.fusion.m1 : (sh.confidence || 0.8))
  fbState.value = { ...fbState.value, [sh.rel]: ok }
  try {
    await call('fusionFeedback', { modelId: 'M1', rawP, correct: !!ok })
    done.value = ok ? '已记录 M1 识别准确，将用于校准置信度' : '已记录 M1 识别有误，将用于校准置信度'
    if (doneTimer) clearTimeout(doneTimer)
    doneTimer = setTimeout(() => { done.value = '' }, 3000)
  } catch (e) { /* 忽略 */ }
}

function shotKey(s) { return (s.rel || '') + '|' + (s.name || '') + '|' + (s.text || '').slice(0, 24) }
const autoRetriedShots = new Set()
function applyShots(list, opts = {}) {
  const prev = shots.value || []
  const prevKeys = new Set(prev.map(shotKey))
  const next = Array.isArray(list) ? list : []
  let added = ''
  const needRetry = []
  for (const s of next) {
    if (!prevKeys.has(shotKey(s))) {
      const t = String(s.text || '').trim()
      if (t && !text.value.includes(t)) added += (added ? '\n' : '') + t
      else if (!t && s.rel && !autoRetriedShots.has(s.rel)) { autoRetriedShots.add(s.rel); needRetry.push(s) }
    }
  }
  shots.value = next
  if (added) text.value = (text.value ? text.value.replace(/\s+$/, '') + '\n' : '') + added
  // 新截图首轮没有文字时不急着自动提交：1.2 秒后自动强制增强重识别一次，成功后再按自动提交规则接收
  if (added && opts.fromNew && autoAi.value) scheduleAutoCommit()
  if (needRetry.length) {
    if (retryTimer) clearTimeout(retryTimer)
    retryTimer = setTimeout(async () => {
      retryTimer = null
      for (const s of needRetry) {
        const cur = shots.value.find(x => x.rel === s.rel)
        if (!cur || String(cur.text || '').trim()) continue
        await rerunExternal(cur)
      }
      if (autoAi.value && text.value.trim()) scheduleAutoCommit()
    }, 1200)
  }
}
watch([text, shots], () => {
  if (!titleTouched.value) title.value = text.value.trim() ? titleFromText(text.value) : ''
  if (!subjectTouched.value) subject.value = pickSubjectForText(text.value, subjectOptions.value) || '其他'
}, { deep: true })

const draftKey = 'studymoon.capture.text.114'
function draftId(list) { return list.map(x=>x.rel).join('|') }
let hydrated=false
watch([text,title,subject,shots],()=>{
  if (!hydrated) return
  try {
    if (!shots.value.length && !text.value) localStorage.removeItem(draftKey)
    else localStorage.setItem(draftKey, JSON.stringify({id:draftId(shots.value),text:text.value,title:title.value,subject:subject.value,manual:subjectTouched.value}))
  } catch {}
},{deep:true})
async function refresh() {
  try {
    const res = await call('getCaptureState')
    if (res && res.settings) settings.value = { ...settings.value, ...res.settings }
    if (res && Array.isArray(res.shots)) {
      applyShots(res.shots)
      if(!hydrated) {
        hydrated=true
        const last=JSON.parse(localStorage.getItem(draftKey)||'null')
        if(last && last.id===draftId(res.shots)){
          cancelAutoTimer()
          textTouched.value=true; titleTouched.value=true; subjectTouched.value=!!last.manual
          text.value=last.text; title.value=last.title; subject.value=last.subject
        }
      }
    }
  } catch (e) { /* 忽略 */ }
}
async function resnip() {
  if (snipBusy.value) return
  snipBusy.value = true
  error.value = ''
  cancelAutoTimer()
  try {
    const res = await call('captureResnip', {}, 30000)
    if (res && res.ok && Array.isArray(res.shots)) applyShots(res.shots, { fromNew: true })
  } catch (e) { error.value = '无法开始截图：' + (e.message || e) }
  finally { snipBusy.value = false }
}
async function removeShot(i) {
  const sh = shots.value[i]; if (!sh) return
  cancelAutoTimer()
  shots.value.splice(i, 1)
  if (sh.text) { text.value = text.value.replace(sh.text, '').replace(/\n{3,}/g, '\n\n').trim() }
  textTouched.value = true
  try { await call('captureRemoveShot', { index: i, rel: sh.rel }) } catch (e) { /* 忽略 */ }
}
async function clearAll() {
  const ok = await confirmDialog({ title: '清空本次收集？', message: '将清空当前收集的全部截图与识别文字。', detail: '收集箱里已保存的内容不会受影响。', danger: true, confirmText: '清空' })
  if (!ok) return
  cancelAutoTimer()
  autoPaused.value = ''
  shots.value = []; text.value = ''
  textTouched.value = false; titleTouched.value = false; subjectTouched.value = false
  try { await call('captureCancel') } catch (e) { /* 忽略 */ }
}
async function commit(action, opts = {}) {
  if (busy.value) return
  cancelAutoTimer()
  error.value = ''
  const payload = {
    action,
    useAi: autoAi.value,
    title: title.value.trim() || (text.value.trim() ? titleFromText(text.value) : '截图收集'),
    subject: subjectTouched.value ? (subject.value || '其他') : (pickSubjectForText(text.value, subjectOptions.value) || '其他'),
    subjectManual: !!subjectTouched.value,
    text: text.value,
    shots: JSON.parse(JSON.stringify(shots.value))
  }
  busy.value = true
  try {
    const res = await call('captureCommit', payload, 60000)
    if (!res || !res.ok) { error.value = (res && res.error) || '保存失败，请重试'; return }
    if (opts.auto) {
      // V10.3.1-M：自动提交后不跳转主应用，也不关闭截图窗口；清空本次草稿，可继续截下一题
      shots.value = []; text.value = ''; title.value = ''; subject.value = '其他'
      autoPaused.value = ''
      textTouched.value = false; titleTouched.value = false; subjectTouched.value = false
      appliedState.value = {}; fbState.value = {}
      done.value = '已收进后台，AI 将按设定周期整理并归档；可继续截下一题，或关闭本窗口'
      if (doneTimer) clearTimeout(doneTimer)
      doneTimer = setTimeout(() => { done.value = '' }, 5200)
      return
    }
    if (isHost) {
      shots.value = []; text.value = ''; title.value = ''; subject.value = '其他'
      textTouched.value = false; titleTouched.value = false; subjectTouched.value = false
      appliedState.value = {}; fbState.value = {}; autoPaused.value = ''
      host.closeCapture()
    } else {
      done.value = action === 'mistake' ? '已发送到错题本（预览模式已保存到本地）' : '已转为笔记（预览模式已保存到本地）'
      shots.value = []; text.value = ''; title.value = ''; subject.value = '其他'
      textTouched.value = false; titleTouched.value = false; subjectTouched.value = false
      if (doneTimer) clearTimeout(doneTimer)
      doneTimer = setTimeout(() => { done.value = '' }, 3600)
    }
  } catch (e) { error.value = '保存失败：' + (e.message || e) }
  finally { busy.value = false }
}
async function cancel() {
  cancelAutoTimer()
  if (shots.value.length || text.value.trim()) {
    const ok = await confirmDialog({ title: '放弃本次收集？', message: '当前还有尚未整理的截图或识别文字，关闭后将丢失。', confirmText: '放弃并关闭', cancelText: '继续整理', danger: true })
    if (!ok) return
  }
  cancelAutoTimer()
  if (retryTimer) { clearTimeout(retryTimer); retryTimer = null }
  try { await call('captureCancel') } catch (e) { /* 忽略 */ }
  shots.value = []; text.value = ''; title.value = ''; subject.value = '其他'
  textTouched.value = false; titleTouched.value = false; subjectTouched.value = false
  if (isHost) host.closeCapture()
}
function onFocus() { refresh() }

onMounted(() => {
  refresh()
  offEvent = onHostEvent((evt) => {
    if (evt?.event === 'capturePaused') { cancelAutoTimer(); return }
    if (evt && evt.event === 'captureUpdate' && evt.payload) {
      if (Array.isArray(evt.payload.shots)) applyShots(evt.payload.shots, { fromNew: true })
      if (evt.payload.settings) settings.value = { ...settings.value, ...evt.payload.settings }
    }
  })
  window.addEventListener('focus', onFocus)
})
onBeforeUnmount(() => {
  cancelAutoTimer()
  if (offEvent) offEvent()
  window.removeEventListener('focus', onFocus)
  if (doneTimer) clearTimeout(doneTimer)
  if (retryTimer) { clearTimeout(retryTimer); retryTimer = null }
})
</script>

<style scoped>
.cw { height: 100vh; display: flex; flex-direction: column; background: var(--bg); color: var(--text); overflow: hidden; }
.cw-head { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 11px 14px; background: var(--side); border-bottom: 1px solid var(--line); flex-shrink: 0; }
.cw-title { display: flex; align-items: center; gap: 9px; min-width: 0; }
.cw-logo { width: 32px; height: 32px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center; background: linear-gradient(135deg, var(--accent), var(--mint)); color: var(--accent-ink); flex-shrink: 0; }
.cw-title b { display: block; font-size: 14px; font-weight: 800; }
.cw-title small { display: block; font-size: 10px; color: var(--faint); margin-top: 1px; }
.cw-kbd { flex-shrink: 0; }
.cw-body { flex: 1; overflow-y: auto; padding: 12px 14px 10px; display: flex; flex-direction: column; gap: 10px; }
.cw-done { display: flex; align-items: center; gap: 6px; padding: 8px 11px; border-radius: 10px; background: var(--mint-soft); color: var(--mint); font-size: 12px; font-weight: 600; }
.cw-error { display: flex; align-items: center; gap: 6px; padding: 8px 11px; border-radius: 10px; background: var(--pink-soft); color: var(--pink); font-size: 12px; }
.cw-pause { display: flex; align-items: center; gap: 7px; padding: 8px 10px; border-radius: 10px; background: var(--amber-soft); color: var(--amber); border: 1px solid color-mix(in srgb, var(--amber) 35%, var(--line)); font-size: 10.5px; line-height: 1.5; flex-wrap: wrap; }
.cw-pause span { flex: 1; min-width: 160px; }
.cw-pause .btn.sm { height: 25px; padding: 0 8px; font-size: 10px; flex-shrink: 0; }
.cw-pause .link-btn { color: var(--amber); flex-shrink: 0; }
.snip-btn { display: flex; align-items: center; gap: 10px; width: 100%; padding: 11px 12px; border-radius: 13px; border: 1.5px dashed color-mix(in srgb, var(--accent) 50%, var(--line)); background: linear-gradient(135deg, var(--accent-soft), color-mix(in srgb, var(--mint) 8%, transparent)); text-align: left; transition: all var(--t-fast); }
.snip-btn:hover:not(:disabled) { border-color: var(--accent); transform: translateY(-1px); box-shadow: var(--shadow); }
.snip-btn:active:not(:disabled) { transform: scale(.99); }
.snip-btn:disabled { opacity: .6; }
.sb-ico { width: 36px; height: 36px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent); color: var(--accent-ink); flex-shrink: 0; }
.sb-text { flex: 1; min-width: 0; }
.sb-text b { display: block; font-size: 13px; font-weight: 750; color: var(--text); margin-bottom: 2px; }
.sb-text small { display: block; font-size: 10px; color: var(--muted); line-height: 1.45; }
.cw-sec-head { display: flex; align-items: center; justify-content: space-between; font-size: 11px; color: var(--faint); padding: 0 2px; }
.link-btn { display: inline-flex; align-items: center; gap: 3px; font-size: 10.5px; color: var(--faint); padding: 2px 5px; border-radius: 6px; }
.link-btn:hover { color: var(--danger); background: var(--pink-soft); }
.cw-shots { display: flex; flex-direction: column; gap: 6px; }
.shot { display: flex; align-items: center; gap: 9px; padding: 7px; border-radius: 11px; background: var(--card); }
.shot-thumb { width: 92px; height: 54px; border-radius: 7px; overflow: hidden; background: #fff; flex-shrink: 0; border: 1px solid var(--line); }
.shot-thumb img { width: 100%; height: 100%; object-fit: cover; display: block; }
.shot-info { flex: 1; min-width: 0; }
.shot-idx { display: flex; align-items: center; gap: 5px; font-size: 10px; color: var(--faint); margin-bottom: 3px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.shot-idx b { width: 15px; height: 15px; border-radius: 5px; background: var(--accent-soft); color: var(--accent); display: inline-flex; align-items: center; justify-content: center; font-size: 9px; flex-shrink: 0; }
.shot-info p { margin: 0; font-size: 11px; line-height: 1.55; color: var(--muted); display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
.shot-badges { display: flex; flex-wrap: wrap; gap: 4px; margin-bottom: 4px; }
.shot-badge { font-size: 9px; font-weight: 650; padding: 1px 6px; border-radius: 5px; background: var(--accent-soft); color: var(--accent); white-space: nowrap; }
.shot-badge.ok { background: var(--mint-soft); color: var(--mint); }
.shot-badge.warn { background: var(--amber-soft); color: var(--amber); }
.shot-badge.bad { background: var(--pink-soft); color: var(--pink); }
.shot-badge.muted { background: var(--field); color: var(--faint); border: 1px solid var(--line); font-weight: 500; }
.shot-warn { display: flex; align-items: flex-start; gap: 4px; margin-top: 4px; font-size: 9.5px; line-height: 1.45; color: var(--amber); }
.shot-tools { display: flex; align-items: center; gap: 6px; margin-top: 5px; flex-wrap: wrap; }
.shot-tools .tool-btn { color: var(--accent); border: 1px solid color-mix(in srgb, var(--accent) 35%, var(--line)); background: var(--accent-soft); padding: 2px 6px; font-size: 9.5px; }
.shot-tools .tool-btn:hover:not(:disabled) { color: var(--accent-ink); background: var(--accent); }
.shot-tools .tool-btn:disabled { opacity: .6; }
.shot-tools .tool-err { color: var(--amber); font-size: 9px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; max-width: 190px; }
.shot-tools .tool-ok { color: var(--mint); font-size: 9px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; max-width: 190px; }
.shot-alts { display: flex; flex-direction: column; gap: 4px; margin-top: 6px; padding: 6px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); }
.sa-head { display: flex; align-items: center; gap: 4px; font-size: 9.5px; font-weight: 650; color: var(--muted); margin-bottom: 1px; }
.shot-alt { display: flex; align-items: center; gap: 6px; padding: 5px 6px; border-radius: 7px; background: var(--card); border: 1px solid transparent; }
.shot-alt.on { border-color: color-mix(in srgb, var(--mint) 45%, var(--line)); background: var(--mint-soft); }
.sa-info { flex: 1; min-width: 0; }
.sa-info b { display: block; font-size: 9.5px; color: var(--text-2); white-space: normal; }
.sa-info small { display: block; font-size: 9px; color: var(--muted); line-height: 1.45; margin-top: 1px; white-space: normal; word-break: break-word; }
.sa-info small.sa-text { display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden; }
.sa-info small.sa-text :deep(.math-text) { display: inline; }
.sa-info small.sa-text :deep(.mt-inline .katex) { font-size: 1em; }
.sa-cur { margin-left: 4px; font-size: 8px; font-weight: 700; padding: 0 4px; border-radius: 4px; background: var(--mint); color: #fff; }
.sa-conf { font-size: 9px; color: var(--faint); flex-shrink: 0; }
.shot-alt .btn { height: 23px; padding: 0 6px; font-size: 9px; flex-shrink: 0; }
.shot-cands { display: flex; flex-direction: column; gap: 4px; margin-top: 6px; }
.shot-cand { display: flex; align-items: center; gap: 6px; padding: 5px 6px; border-radius: 8px; background: var(--amber-soft); border: 1px solid color-mix(in srgb, var(--amber) 30%, var(--line)); }
.sc-text { flex: 1; min-width: 0; }
.sc-text b { display: block; font-size: 10px; color: var(--text-2); white-space: normal; }
.cand-tag { display: inline-block; margin-right: 4px; padding: 0 4px; border-radius: 4px; background: var(--mint-soft); color: var(--mint); font-size: 8px; font-weight: 700; }
.sc-text small { display: block; font-size: 9px; color: var(--muted); line-height: 1.45; margin-top: 1px; }
.sc-text b :deep(.mt-inline .katex), .sc-text small :deep(.mt-inline .katex) { font-size: 1.05em; }
.cw-title-preview { display: flex; align-items: baseline; gap: 6px; padding: 5px 8px; border-radius: 8px; background: var(--field); border: 1px dashed var(--line-strong); font-size: 11.5px; line-height: 1.55; color: var(--text-2); overflow: hidden; }
.cw-title-preview > span { flex-shrink: 0; font-size: 9px; font-weight: 700; color: var(--accent); padding: 1px 5px; border-radius: 5px; background: var(--accent-soft); }
.cw-title-preview :deep(.mt-sup), .cw-title-preview :deep(.mt-sub) { font-size: 0.78em; }
.shot-summary :deep(.math-text) { display: inline; }
.shot-cand .btn { height: 24px; padding: 0 7px; font-size: 9.5px; flex-shrink: 0; }
.shot-fb { display: flex; align-items: center; gap: 5px; margin-top: 5px; font-size: 9px; color: var(--faint); }
.shot-fb .link-btn { color: var(--muted); padding: 1px 5px; border: 1px solid var(--line); border-radius: 5px; }
.shot-fb .link-btn.active { color: var(--mint); border-color: color-mix(in srgb, var(--mint) 40%, var(--line)); background: var(--mint-soft); }
.shot-fb small { color: var(--faint); }
.shot-del { width: 25px; height: 25px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; color: var(--faint); flex-shrink: 0; }
.shot-del:hover { color: var(--danger); background: var(--pink-soft); }
.cw-empty { display: flex; flex-direction: column; align-items: center; text-align: center; padding: 20px 16px 16px; border-radius: 14px; background: var(--field); border: 1px solid var(--line); }
.ce-ico { width: 48px; height: 48px; border-radius: 15px; display: flex; align-items: center; justify-content: center; background: var(--card); color: var(--accent); margin-bottom: 9px; border: 1px solid var(--line); }
.cw-empty p { margin: 0 0 11px; max-width: 330px; font-size: 11.5px; line-height: 1.7; color: var(--muted); }
.cw-fields { display: flex; gap: 8px; }
.cw-field { display: flex; flex-direction: column; gap: 4px; min-width: 0; }
.cw-field.grow { flex: 1; }
.cw-field.subj { width: 104px; flex-shrink: 0; }
.cw-field label, .cw-text-head label { font-size: 10.5px; font-weight: 650; color: var(--muted); }
.cw-field .field { height: 32px; font-size: 12px; }
.cw-autoai { display: flex; align-items: center; gap: 9px; padding: 8px 11px; border-radius: 12px; background: linear-gradient(135deg, var(--accent-soft), color-mix(in srgb, var(--mint) 9%, transparent)); border: 1px solid color-mix(in srgb, var(--accent) 30%, var(--line)); cursor: pointer; user-select: none; }
.cw-autoai.off { background: var(--field); border-color: var(--line); }
.cw-autoai > input { position: absolute; opacity: 0; pointer-events: none; }
.cw-autoai-track { width: 32px; height: 18px; border-radius: 99px; background: var(--line-strong); position: relative; flex-shrink: 0; transition: background var(--t-fast); }
.cw-autoai-track i { position: absolute; top: 2px; left: 2px; width: 14px; height: 14px; border-radius: 50%; background: #fff; box-shadow: 0 1px 3px rgba(0,0,0,.25); transition: transform var(--t-fast); }
.cw-autoai input:checked + .cw-autoai-track { background: var(--accent); }
.cw-autoai input:checked + .cw-autoai-track i { transform: translateX(14px); }
.cw-autoai-text { min-width: 0; }
.cw-autoai-text b { display: block; font-size: 11.5px; color: var(--text); font-weight: 700; }
.cw-autoai-text small { display: block; font-size: 10px; color: var(--muted); line-height: 1.45; margin-top: 1px; }
.cw-text { display: flex; flex-direction: column; gap: 4px; }
.cw-text-head { display: flex; align-items: center; justify-content: space-between; }
.cw-text-head span { font-size: 10px; color: var(--faint); }
.cw-textarea { height: auto !important; font-size: 12.5px; line-height: 1.7; resize: vertical; min-height: 96px; font-family: inherit; padding: 8px 10px; }
.cw-math-preview { margin-top: 7px; padding: 8px 10px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); }
.cw-math-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 5px; font-size: 10px; font-weight: 700; color: var(--accent); }
.cw-math-head span { font-weight: 500; color: var(--faint); }
.cw-math-body { font-size: 12.5px; line-height: 1.8; color: var(--text-2); max-height: 140px; overflow-y: auto; }
.cw-foot { display: flex; align-items: center; gap: 6px; padding: 9px 14px; border-top: 1px solid var(--line); background: var(--side); flex-shrink: 0; }
.cw-foot-tip { flex: 1; min-width: 0; font-size: 9.5px; color: var(--faint); padding: 0 4px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.cw-foot .btn.sm { height: 30px; padding: 0 10px; font-size: 11.5px; }
@media (max-width: 460px) { .cw-foot-tip { display: none; } }
</style>