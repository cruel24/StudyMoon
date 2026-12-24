<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="open" class="stm-mask" @mousedown.self="closeStudyTabModal">
        <div class="stm-panel" role="dialog" aria-modal="true" aria-label="添加自定义选项卡" @mousedown.stop>
          <header class="stm-head">
            <span class="stm-logo"><Sparkles :size="18" /></span>
            <div class="stm-head-main">
              <span class="stm-kicker">自定义选项卡</span>
              <h3>添加选项卡，并告诉 AI 它要整理什么</h3>
            </div>
            <button class="stm-close" title="关闭" @click="closeStudyTabModal"><X :size="16" /></button>
          </header>

          <div class="stm-body">
            <div class="stm-field">
              <label>选项卡名称</label>
              <input ref="titleEl" v-model="title" class="stm-input" maxlength="20" placeholder="例如：实验现象、公式推导、解题模板、对比辨析" @keydown.enter="imeEnter($event, save)" />
              <div class="stm-count">{{ title.length }}/20</div>
            </div>

            <div class="stm-presets">
              <span>快速套用：</span>
              <button v-for="p in PRESETS" :key="p.title" type="button" class="stm-chip" @click="applyPreset(p)">{{ p.title }}</button>
            </div>

            <div class="stm-field">
              <label>AI 输出形式</label>
              <div class="stm-formats">
                <button v-for="f in AI_TAB_FORMATS" :key="f.id" type="button" class="stm-fmt" :class="{ active: format === f.id }" @click="format = f.id">
                  <span class="stm-fmt-ico"><component :is="fmtIcon(f.id)" :size="15" /></span>
                  <span><b>{{ f.label }}</b><small>{{ f.desc }}</small></span>
                </button>
              </div>
            </div>

            <div class="stm-field">
              <label>这个选项卡在 AI 整理时要生成什么？<span class="stm-optional">（可选，留空按标题自动理解）</span></label>
              <textarea v-model="prompt" class="stm-textarea" rows="3" maxlength="300" spellcheck="false"
                        placeholder="例如：只整理核心公式、适用条件和推导思路，每条公式标注各符号含义；或：整理实验现象、结论与注意事项"></textarea>
              <div class="stm-count">{{ prompt.length }}/300</div>
            </div>

            <div class="stm-tip">
              <Info :size="13" />
              <span>添加后会立刻插入当前笔记末尾，可在卡片里先自己写内容；点「AI 整理」时只按当前实际存在的选项卡生成。内置选项卡也可以直接改标题（改名后 AI 会按新名称重新理解用途，不再套用旧用途），或点右上角 ✎ 修改输出形式与 AI 要求；删除的选项卡不会被 AI 重建。同名选项卡会被拒绝。</span>
            </div>
            <div v-if="error" class="stm-error">{{ error }}</div>
          </div>

          <footer class="stm-foot">
            <button class="btn" @click="closeStudyTabModal">取消</button>
            <button class="btn primary" @click="save"><Plus :size="14" />添加到当前笔记</button>
          </footer>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import { Sparkles, X, Plus, Info, ListChecks, FileText, CircleHelp } from 'lucide-vue-next'
import { state, current, closeStudyTabModal, createStudyTab } from '../store.js'
import { imeEnter } from '../lib/ime.js'
import { AI_TAB_FORMATS, extractStudyTabs } from '../lib/aiStudy.js'

const PRESETS = [
  { title: '实验现象', format: 'list', prompt: '整理本内容涉及的实验现象、结论与注意事项；每条写清反应/操作条件与对应现象' },
  { title: '公式推导', format: 'text', prompt: '只整理核心公式及其推导步骤、适用条件和各符号含义，公式使用 LaTeX' },
  { title: '解题模板', format: 'list', prompt: '总结这类题的解题步骤与通用模板，每一步写清判断依据与注意点' },
  { title: '对比辨析', format: 'list', prompt: '分条对比容易混淆的概念或对象，说明相同点、不同点与快速判断方法' },
  { title: '随堂自测', format: 'quiz', prompt: '围绕本内容生成 3 道难度递进的自测题，每题给出答案与简要解析' },
  { title: '记忆口诀', format: 'list', prompt: '提炼简洁好记的口诀或关键词，并逐句解释它对应的知识点' }
]
const open = computed(() => !!(state.modals.studyTab && state.modals.studyTab.open))
const titleEl = ref(null)
const title = ref('')
const format = ref('list')
const prompt = ref('')
const error = ref('')
function fmtIcon(id) { return id === 'quiz' ? CircleHelp : (id === 'text' ? FileText : ListChecks) }
function applyPreset(p) {
  title.value = p.title
  format.value = p.format
  prompt.value = p.prompt
  error.value = ''
}
function reset() {
  title.value = ''
  format.value = 'list'
  prompt.value = ''
  error.value = ''
}
function save() {
  error.value = ''
  const name = String(title.value || '').replace(/\s+/g, ' ').trim().slice(0, 20)
  if (!name) { error.value = '请先输入选项卡名称'; titleEl.value && titleEl.value.focus(); return }
  const existing = current.value ? extractStudyTabs(current.value.doc, { contentType: current.value.contentType || '' }) : []
  if (existing.some(t => String(t.title || '').trim().toLowerCase() === name.toLowerCase())) {
    error.value = `已存在同名选项卡「${name}」，请换个名称，或直接在已有选项卡右上角点 ✎ 修改它的 AI 要求`
    return
  }
  const ok = createStudyTab({ title: name, prompt: prompt.value, format: format.value })
  if (ok) closeStudyTabModal()
  else error.value = '添加选项卡失败：请确认已打开一篇未删除的笔记后重试'
}
function onKeydown(e) {
  if (!open.value) return
  if (e.isComposing) return
  if (e.key === 'Escape') {
    e.preventDefault()
    if (e.stopImmediatePropagation) e.stopImmediatePropagation(); else e.stopPropagation()
    closeStudyTabModal()
  }
}
watch(open, v => {
  if (v) { reset(); nextTick(() => { titleEl.value && titleEl.value.focus() }) }
})
onMounted(() => window.addEventListener('keydown', onKeydown, true))
onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown, true))
</script>

<style scoped>
.stm-mask { position: fixed; inset: 0; z-index: 560; display: flex; align-items: center; justify-content: center; padding: 20px; background: rgba(6, 8, 16, .62); backdrop-filter: blur(7px); }
.stm-panel { width: min(560px, 100%); max-height: calc(100vh - 40px); display: flex; flex-direction: column; overflow: hidden; border-radius: 18px; background: linear-gradient(160deg, var(--card, #181c2d), var(--bg, #111422)); border: 1px solid var(--line-strong, rgba(180, 161, 255, .28)); box-shadow: 0 26px 70px rgba(0, 0, 0, .5); color: var(--text, #eceaf8); }
.stm-head { display: flex; align-items: flex-start; gap: 11px; padding: 16px 18px 12px; border-bottom: 1px solid var(--line, rgba(255, 255, 255, .08)); }
.stm-logo { width: 36px; height: 36px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: var(--accent-soft, rgba(180, 161, 255, .16)); color: var(--accent, #b4a1ff); }
.stm-head-main { flex: 1; min-width: 0; }
.stm-kicker { display: block; font-size: 10px; font-weight: 800; letter-spacing: .1em; color: var(--accent, #b4a1ff); margin-bottom: 2px; }
.stm-head h3 { margin: 0; font-size: 16px; font-weight: 800; letter-spacing: -.01em; }
.stm-close { width: 28px; height: 28px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted, #a9adc7); flex-shrink: 0; }
.stm-close:hover { background: var(--field, rgba(255, 255, 255, .07)); color: var(--text, #fff); }
.stm-body { padding: 14px 18px 6px; overflow-y: auto; display: flex; flex-direction: column; gap: 12px; }
.stm-field { position: relative; }
.stm-field > label { display: block; font-size: 12px; font-weight: 700; color: var(--text-2, #cfd2e6); margin-bottom: 6px; }
.stm-optional { font-weight: 400; color: var(--faint, #8e93ad); }
.stm-input, .stm-textarea { width: 100%; border-radius: 10px; background: var(--field, rgba(255, 255, 255, .04)); border: 1px solid var(--line, rgba(255, 255, 255, .1)); color: var(--text, #eceaf8); outline: none; font-family: inherit; transition: border-color .15s; }
.stm-input { height: 38px; padding: 0 11px; font-size: 13.5px; }
.stm-textarea { padding: 9px 11px; font-size: 12.5px; line-height: 1.6; resize: vertical; min-height: 72px; }
.stm-input:focus, .stm-textarea:focus { border-color: var(--accent, #b4a1ff); }
.stm-count { position: absolute; right: 8px; bottom: 5px; font-size: 10px; color: var(--faint, #8e93ad); pointer-events: none; }
.stm-presets { display: flex; align-items: center; flex-wrap: wrap; gap: 6px; font-size: 11px; color: var(--faint, #8e93ad); }
.stm-chip { padding: 3px 9px; border-radius: 99px; background: var(--accent-softer, rgba(180, 161, 255, .08)); border: 1px solid var(--line, rgba(255, 255, 255, .1)); color: var(--muted, #c4c7dc); font-size: 11px; transition: all .15s; }
.stm-chip:hover { color: var(--accent, #b4a1ff); border-color: var(--accent, #b4a1ff); background: var(--accent-soft, rgba(180, 161, 255, .16)); }
.stm-formats { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; }
.stm-fmt { display: flex; align-items: flex-start; gap: 8px; padding: 9px 9px; border-radius: 11px; border: 1px solid var(--line, rgba(255, 255, 255, .1)); background: var(--field, rgba(255, 255, 255, .035)); text-align: left; transition: all .15s; }
.stm-fmt:hover { border-color: var(--line-strong, rgba(255, 255, 255, .2)); }
.stm-fmt.active { border-color: var(--accent, #b4a1ff); background: var(--accent-soft, rgba(180, 161, 255, .14)); }
.stm-fmt-ico { width: 26px; height: 26px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: var(--card, rgba(255, 255, 255, .06)); color: var(--accent, #b4a1ff); }
.stm-fmt b { display: block; font-size: 12px; font-weight: 700; color: var(--text, #eceaf8); margin-bottom: 2px; }
.stm-fmt small { display: block; font-size: 10px; line-height: 1.45; color: var(--faint, #8e93ad); }
.stm-tip { display: flex; align-items: flex-start; gap: 7px; padding: 8px 10px; border-radius: 10px; background: var(--accent-softer, rgba(180, 161, 255, .06)); border: 1px solid var(--line, rgba(180, 161, 255, .12)); font-size: 10.5px; line-height: 1.6; color: var(--muted, #a9adc7); }
.stm-tip :deep(svg) { flex-shrink: 0; margin-top: 2px; color: var(--accent, #b4a1ff); }
.stm-error { font-size: 11.5px; color: var(--danger, #f58aa8); padding: 0 2px 4px; }
.stm-foot { display: flex; justify-content: flex-end; gap: 8px; padding: 12px 18px 15px; border-top: 1px solid var(--line, rgba(255, 255, 255, .07)); }
@media (max-width: 600px) { .stm-formats { grid-template-columns: 1fr; } .stm-mask { padding: 10px; } }
</style>
