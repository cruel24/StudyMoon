<template>
  <Teleport to="body">
    <Transition name="modal">
      <div v-if="m" class="modal-mask" @mousedown.self="closeMistakeModal">
        <div ref="panelRef" class="modal mistake-modal" role="dialog" aria-modal="true" aria-label="错题编辑" @keydown.esc="closeMistakeModal" @keydown.ctrl.enter.prevent="save">
          <div class="modal-head">
            <div>
              <h3><NotebookPen :size="17" /> {{ isEdit ? '编辑错题' : '添加到错题本' }}</h3>
              <div class="sub">保存后按 FSRS 4.5 + 优先级调度安排复习；学科与章节会自动识别，也可手动修正</div>
            </div>
            <button class="icon-btn" @click="closeMistakeModal"><X :size="17" /></button>
          </div>

          <div class="mm-body">
            <div class="mm-field">
              <label>错题标题</label>
              <input v-model="m.title" class="field" maxlength="60" placeholder="例如：配合物的杂化方式判断" />
            </div>

            <div class="mm-grid3">
              <div class="mm-field">
                <label>学科</label>
                <div class="select-wrap"><select v-model="m.subject" class="field"><option v-for="s in subjectOptions" :key="s" :value="s">{{ s }}</option></select><ChevronDown :size="14" /></div>
              </div>
              <div class="mm-field">
                <label>章节 / 知识点 <button class="mm-auto" type="button" title="按题目内容重新识别学科与章节" @click="autoDetect">自动识别</button></label>
                <input v-model="m.chapter" class="field" maxlength="30" list="mm-chapter-list" placeholder="如：配位化学" />
                <datalist id="mm-chapter-list"><option v-for="c in chapterOptions" :key="c" :value="c" /></datalist>
              </div>
              <div class="mm-field">
                <label>掌握程度</label>
                <div class="star-pick">
                  <button v-for="i in 5" :key="i" :title="i + ' 星'" @click="m.masteryStars = i">
                    <Star :size="17" :fill="i <= (m.masteryStars || 1) ? 'currentColor' : 'none'" :class="{ on: i <= (m.masteryStars || 1) }" />
                  </button>
                  <span>{{ ['', '很生疏', '较薄弱', '一般', '较熟练', '很熟练'][m.masteryStars || 1] }}</span>
                </div>
              </div>
            </div>

            <div v-if="profile" class="mm-subject-tip">
              <span class="mm-st-title"><Sparkles :size="12" />{{ m.subject }} · 学科检修提示</span>
              <span v-if="auditChapter" class="mm-st-ch">推断章节：<b>{{ auditChapter }}</b></span>
              <p>{{ profile.tips.review }}</p>
              <small>可选章节：{{ chapterOptions.join(' / ') }}</small>
            </div>

            <div class="mm-field">
              <label>题目内容 <span class="lbl-tip">可以直接粘贴 OCR 文字，或从笔记原题卡片带入；支持 $...$、\ce{}、上下标</span></label>
              <textarea v-model="m.question" class="field mm-ta" rows="4" placeholder="输入或粘贴题目……"></textarea>
              <div v-if="m.question" class="mm-preview"><MathText :text="m.question" /></div>
            </div>

            <div class="mm-field">
              <label>题目截图 <span class="lbl-tip">可选；无截图时仅用文字卡片展示</span></label>
              <div v-if="m.image" class="mm-img-wrap">
                <div class="mm-img">
                  <img :src="assetUrl(m.image)" alt="题目截图" />
                  <div class="mm-img-actions">
                    <button class="btn sm primary" data-testid="mm-mini-annotate" title="浮在弹窗上方手写演算，完成后直接写回错题" @click="annotate(true)"><Minimize2 :size="13" />小窗批注</button>
                    <button class="btn sm" @click="annotate(false)"><PenTool :size="13" />全屏批注</button>
                    <button class="btn sm" @click="pickImage"><ImagePlus :size="13" />更换截图</button>
                    <button class="btn sm danger" @click="m.image = ''"><Trash2 :size="13" />移除</button>
                  </div>
                </div>
                <div v-if="(m.annotationPages || []).length" class="mm-anno">
                  <div class="mm-anno-head"><span><PenTool :size="12" />手写批注 · {{ m.annotationPages.length }} 页（原图保留）</span><button class="btn sm" @click="annotate(true)"><Minimize2 :size="11" />小窗继续</button></div>
                  <div class="mm-anno-pages">
                    <div v-for="(pg, i) in m.annotationPages" :key="pg.id || i" class="mm-anno-page" title="点击继续编辑批注" @click="annotate(m.annotationPages.length > 1 ? true : false)"><CanvasPreview :page="pg" /></div>
                  </div>
                </div>
              </div>
              <button v-else class="mm-upload" @click="pickImage"><ImagePlus :size="16" /><span>选择题目截图（也可按 {{ state.settings.shortcuts.capture }} 截图收集）</span></button>
            </div>

            <div class="mm-grid2">
              <div class="mm-field">
                <label><span class="lbl-dot pink"></span>我的答案</label>
                <input v-model="m.myAnswer" class="field" maxlength="120" placeholder="例如：C 或 $\ce{Zn^2+}$" />
                <div v-if="m.myAnswer" class="mm-preview"><MathText :text="m.myAnswer" /></div>
              </div>
              <div class="mm-field">
                <label><span class="lbl-dot mint"></span>正确答案</label>
                <input v-model="m.correctAnswer" class="field" maxlength="120" placeholder="例如：D 或 $d^2sp^3$" />
                <div v-if="m.correctAnswer" class="mm-preview"><MathText :text="m.correctAnswer" /></div>
              </div>
            </div>

            <div class="mm-field">
              <label>错因分析 <span class="lbl-tip">写下真正卡住自己的那一步，复习时优先看它</span></label>
              <textarea v-model="m.reason" class="field mm-ta small" rows="3" placeholder="例如：看到配位数 4 就直接套用 $sp^3$，忽略了 $\ce{CN-}$ 是强场配体……"></textarea>
              <div v-if="m.reason" class="mm-preview"><MathText :text="m.reason" /></div>
            </div>

            <div v-if="isEdit" class="mm-stats">
              <div class="ms-item"><span>错误次数</span><b>{{ m.errorCount || 1 }} 次</b></div>
              <div class="ms-item"><span>连续做错</span><b :class="{ pink: (m.consecutiveWrong || 0) >= 2 }">{{ m.consecutiveWrong || 0 }} 次</b></div>
              <div class="ms-item"><span>记忆稳定性</span><b>{{ Number(m.stability || 0).toFixed(2) }}</b></div>
              <div class="ms-item"><span>已复习</span><b>{{ m.reps || 0 }} 次</b></div>
              <div class="ms-item"><span>下次复习</span><b>{{ nextDue }}</b></div>
              <div class="ms-item"><span>最近评分</span><b>{{ lastRatingText }}</b></div>
              <div class="ms-item"><span>复习状态</span><b :class="{ pink: isLeech(m) }">{{ masteryLabel(m) }}{{ m.suspended ? ' · 已暂停' : '' }}</b></div>
              <div class="ms-item"><span>累计复习用时</span><b>{{ reviewTimeText }}</b></div>
            </div>
            <div v-if="isEdit" class="mm-review-tools">
              <button type="button" class="btn sm" :class="{ on: m.pinned }" @click="m.pinned = !m.pinned"><Pin :size="12" />{{ m.pinned ? '取消置顶' : '置顶优先' }}</button>
              <button type="button" class="btn sm" @click="m.suspended = !m.suspended"><component :is="m.suspended ? PlayCircle : PauseCircle" :size="12" />{{ m.suspended ? '恢复每日复习' : '暂停每日复习' }}</button>
              <button type="button" class="btn sm danger-ghost" data-testid="mm-reset-progress" @click="resetProgress"><RotateCcw :size="12" />重置复习进度</button>
              <span class="mm-tool-note">修改置顶/暂停后保存即可生效；重置进度会清零稳定性、间隔与历史评分</span>
            </div>
          </div>

          <div class="modal-foot">
            <button v-if="isEdit" class="btn danger mm-del" @click="del"><Trash2 :size="14" />移出错题本</button>
            <span class="foot-note">Ctrl + Enter 保存</span>
            <button class="btn" @click="closeMistakeModal">取消</button>
            <button class="btn primary" :disabled="busy" @click="save"><Save :size="14" />{{ isEdit ? '保存修改' : '加入错题本' }}</button>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, computed, onMounted, onBeforeUnmount } from 'vue'
import { NotebookPen, X, Star, ImagePlus, Trash2, Save, ChevronDown, PenTool, Minimize2, Sparkles, Pin, PlayCircle, PauseCircle, RotateCcw } from 'lucide-vue-next'
import { state, closeMistakeModal, saveMistake, deleteMistake, toast, openCanvas, resetMistakeProgress, confirmDialog, subjectList } from '../store.js'
import { useDialogFocusTrap } from '../lib/focusTrap.js'
import { SUBJECTS, SUBJECT_COLORS } from '../lib/doc.js'
import { getSubjectProfile, subjectAudit, pickSubjectForText, chapterFor } from '../lib/subjects.js'
import { isLeech, masteryLabel } from '../lib/review.js'
import { formatDueDate } from '../lib/fsrs.js'
import { call, assetUrl } from '../lib/bridge.js'
import MathText from './MathText.vue'
import CanvasPreview from './CanvasPreview.vue'

const m = computed(() => state.modals.mistake)
const panelRef = ref(null)
useDialogFocusTrap(panelRef, m)
// 窗口级 Esc 监听：面板本身不可聚焦，仅靠面板 @keydown.esc 在焦点落在外部按钮时收不到事件
// 与焦点陷阱协作：陷阱只拦 Tab 循环；Escape 由此 capture 监听收口，避免重复关闭 / 吞键
function onKey(e) {
  if (!m.value) return
  if (e.isComposing) return
  if (e.key === 'Escape') { e.preventDefault(); e.stopImmediatePropagation(); closeMistakeModal() }
}
onMounted(() => window.addEventListener('keydown', onKey, true))
onBeforeUnmount(() => window.removeEventListener('keydown', onKey, true))
const subjectOptions = computed(() => {
  const names = subjectList.value.map(x => x.name)
  const cur = m.value && m.value.subject
  if (cur && !names.includes(cur)) names.push(cur)
  return names.length ? names : ['其他']
})
const busy = ref(false)
const isEdit = computed(() => !!(m.value && state.mistakes.some(x => x.id === m.value.id) && m.value.updatedAt))
const nextDue = computed(() => m.value ? formatDueDate(m.value.dueAt) : '')
const profile = computed(() => m.value ? getSubjectProfile(m.value.subject || '其他') : null)
const chapterOptions = computed(() => profile.value ? profile.value.chapters.map(c => c.chapter) : [])
const audit = computed(() => subjectAudit((m.value && (m.value.question || m.value.title || '')) || ''))
// subjectAudit 返回的 chapter 是 { chapter, tags, points } 对象，避免直接序列化出 JSON 字符串
const auditChapter = computed(() => {
  const c = audit.value && audit.value.chapter
  if (!c) return ''
  return typeof c === 'string' ? c : (c.chapter || '')
})
const reviewTimeText = computed(() => {
  const ms = Number((m.value && m.value.totalReviewMs) || 0)
  if (!ms) return '0 分'
  const s = Math.round(ms / 1000); return s >= 60 ? `${Math.floor(s / 60)} 分 ${s % 60} 秒` : `${s} 秒`
})
function autoDetect() {
  if (!m.value) return
  const txt = [m.value.question, m.value.title, m.value.reason].filter(Boolean).join('\n')
  const pool = subjectOptions.value
  const picked = pickSubjectForText(txt, pool) || '其他'
  m.value.subject = picked
  const ch = chapterFor(txt, picked)
  if (ch && ch.chapter && ch.chapter !== '未分类') m.value.chapter = ch.chapter
  toast(`已识别：${m.value.subject}${m.value.chapter ? ' · ' + m.value.chapter : ''}`, 'success')
}
async function resetProgress() {
  if (!m.value || !isEdit.value) return
  const ok = await confirmDialog({ title: '重置复习进度', message: '确定重置这道题的复习进度吗？', detail: '会清零稳定性、间隔和历史评分，但保留题目内容与错因。', confirmText: '重置进度' })
  if (!ok) return
  const res = await resetMistakeProgress(m.value.id)
  if (res) {
    Object.assign(m.value, { reps: 0, lapses: 0, stability: 0, difficulty: 0, lastRating: 0, lastReviewAt: null, dueAt: Date.now(), intervalDays: 0, masteryStars: 1, consecutiveWrong: 0, correctStreak: 0, leech: false, history: [], totalReviewMs: 0 })
    toast('已重置复习进度，点击“保存修改”同步弹窗中的其他改动', 'success')
  }
}
const lastRatingText = computed(() => {
  const r = m.value && m.value.lastRating
  return r === 1 ? '🔴 完全不会' : r === 2 ? '🟠 有点模糊' : r === 4 ? '🟢 已经掌握' : '尚未复习'
})
async function pickImage() {
  try {
    const res = await call('pickImage', {})
    if (res && res.rel && m.value) m.value.image = res.rel
  } catch (e) { toast('选择图片失败：' + (e.message || e), 'error') }
}
function annotate(mini = false) {
  if (!m.value || !m.value.image) { toast('请先添加题目截图', 'info'); return }
  openCanvas({
    pages: JSON.parse(JSON.stringify(m.value.annotationPages || [])), mode: 'annotation', background: m.value.image, mini,
    title: '错题批注 · ' + (m.value.title || '未命名'), origin: mini ? 'mistake-modal-mini' : 'mistake-modal',
    onSave: (pages) => {
      if (!m.value) return
      m.value.annotationPages = JSON.parse(JSON.stringify(pages))
      toast(pages.length ? `批注已写回错题（${pages.length} 页），点击“保存修改”完成` : '已清空批注', 'success')
    }
  })
}
async function save() {
  if (!m.value || busy.value) return
  if (!(m.value.question || '').trim() && !(m.value.title || '').trim()) { toast('请至少填写错题标题或题目内容', 'info'); return }
  busy.value = true
  try { await saveMistake(m.value) } finally { busy.value = false }
}
async function del() {
  if (!m.value) return
  const ok = await confirmDialog({ title: '移除错题', message: '确定从错题本移除这道题吗？', danger: true, confirmText: '移除错题' })
  if (!ok) return
  const id = m.value.id
  closeMistakeModal()
  await deleteMistake(id)
}
</script>

<style scoped>
.mistake-modal { width: min(760px, 94vw); }
.mistake-modal h3 { display: flex; align-items: center; gap: 7px; }
.mistake-modal h3 :deep(svg) { color: var(--accent); }
.mm-body { padding: 14px 22px 6px; max-height: 68vh; overflow-y: auto; }
.mm-field { margin-bottom: 12px; }
.mm-field > label { display: flex; align-items: center; gap: 5px; font-size: 11.5px; font-weight: 650; color: var(--muted); margin-bottom: 5px; }
.lbl-tip { font-weight: 400; color: var(--faint); font-size: 10.5px; margin-left: 2px; }
.lbl-dot { width: 6px; height: 6px; border-radius: 50%; }
.lbl-dot.pink { background: var(--pink); }
.lbl-dot.mint { background: var(--mint); }
.mm-field .field { width: 100%; height: 35px; font-size: 13px; }
.mm-field .field:focus { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }
.mm-ta { height: auto !important; resize: vertical; padding: 9px 11px; line-height: 1.7; font-family: inherit; }
.mm-ta.small { min-height: 74px; }
.mm-preview { margin-top: 5px; padding: 6px 9px; border-radius: 9px; background: var(--field); border: 1px dashed var(--line); font-size: 12px; line-height: 1.65; color: var(--text-2); max-height: 150px; overflow: auto; }
.mm-grid3 { display: grid; grid-template-columns: 1.1fr 1.1fr 1.3fr; gap: 10px; }
.mm-grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
.select-wrap { position: relative; display: flex; align-items: center; }
.select-wrap select { appearance: none; padding-right: 28px; cursor: pointer; }
.select-wrap :deep(svg) { position: absolute; right: 10px; color: var(--faint); pointer-events: none; }
.star-pick { display: flex; align-items: center; gap: 1px; height: 35px; padding: 0 9px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); }
.star-pick button { display: inline-flex; padding: 2px; color: var(--faint); transition: transform 100ms; }
.star-pick button:hover { transform: scale(1.18); }
.star-pick button :deep(svg).on { color: var(--amber); }
.star-pick span { margin-left: 6px; font-size: 10.5px; color: var(--faint); white-space: nowrap; }
.mm-img { display: flex; align-items: center; gap: 12px; padding: 9px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); }
.mm-img img { width: 210px; max-height: 120px; object-fit: contain; border-radius: 8px; background: #fff; flex-shrink: 0; }
.mm-img-actions { display: flex; flex-direction: column; gap: 6px; }
.mm-upload { display: flex; align-items: center; justify-content: center; gap: 7px; width: 100%; height: 54px; border-radius: 12px; border: 1px dashed var(--line-strong); background: var(--field); color: var(--muted); font-size: 12px; transition: all var(--t-fast); }
.mm-upload:hover { border-color: var(--accent); color: var(--accent); background: var(--accent-softer); }
.mm-stats { display: grid; grid-template-columns: repeat(6, 1fr); gap: 6px; padding: 10px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); margin-bottom: 10px; }
.ms-item { display: flex; flex-direction: column; gap: 3px; text-align: center; min-width: 0; }
.ms-item span { font-size: 10px; color: var(--faint); white-space: nowrap; }
.ms-item b { font-size: 11.5px; color: var(--text-2); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.ms-item b.pink { color: var(--pink); }
.mm-del { margin-right: auto; }
.foot-note { margin-right: auto; font-size: 11px; color: var(--faint); }
.mm-del + .foot-note { margin-left: 8px; }
@media (max-width: 720px) { .mm-grid3, .mm-grid2 { grid-template-columns: 1fr; } .mm-stats { grid-template-columns: repeat(3, 1fr); } }

/* V10.9-M 错题弹窗内批注 */
.mm-img-wrap { display: flex; flex-direction: column; gap: 8px; }
.mm-img { align-items: flex-start; }
.mm-img-actions { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; flex: 1; }
.mm-img-actions .btn { justify-content: center; }
.mm-anno { padding: 8px 9px; border-radius: 12px; background: var(--field); border: 1px dashed var(--line-strong); }
.mm-anno-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 6px; font-size: 11px; font-weight: 650; color: var(--accent); }
.mm-anno-head span { display: inline-flex; align-items: center; gap: 5px; }
.mm-anno-pages { display: flex; gap: 7px; flex-wrap: wrap; }
.mm-anno-page { width: 126px; height: 78px; border-radius: 8px; overflow: hidden; background: #fff; border: 1px solid var(--line); cursor: pointer; transition: transform 160ms var(--ease), border-color 160ms; }
.mm-anno-page:hover { transform: translateY(-2px); border-color: var(--accent); }
.mm-auto { margin-left: auto; font-size: 10px; color: var(--accent); background: var(--accent-soft); padding: 1px 6px; border-radius: 99px; font-weight: 600; }
.mm-subject-tip { display: flex; flex-direction: column; gap: 3px; padding: 9px 11px; border-radius: 11px; background: var(--accent-softer); border: 1px solid color-mix(in srgb, var(--accent) 24%, var(--line)); margin-bottom: 12px; }
.mm-st-title { display: flex; align-items: center; gap: 5px; font-size: 11px; font-weight: 700; color: var(--accent); }
.mm-st-ch { font-size: 10.5px; color: var(--muted); }
.mm-st-ch b { color: var(--text); }
.mm-subject-tip p { margin: 0; font-size: 11px; line-height: 1.6; color: var(--text-2); }
.mm-subject-tip small { font-size: 10px; color: var(--faint); line-height: 1.5; }
.mm-review-tools { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; padding: 9px 10px; border-radius: 11px; background: var(--field); border: 1px solid var(--line); margin-bottom: 10px; }
.mm-review-tools .btn.on { background: var(--accent-soft); color: var(--accent); }
.mm-tool-note { font-size: 10px; color: var(--faint); line-height: 1.5; flex: 1; min-width: 160px; }
.mm-stats { grid-template-columns: repeat(4, 1fr) !important; }
</style>