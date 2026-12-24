<template>
  <NodeViewWrapper class="study-card" :class="['kind-' + kind, { collapsed, selected, 'is-masked': shouldMask, 'in-group': inGroup }]" :style="cardStyle" :data-study-card="''" :data-kind="kind">
    <div class="sc-head">
      <span class="sc-grip" data-drag-handle title="按住拖动卡片排序"><GripVertical :size="15" /></span>
      <span class="sc-icon"><component :is="cfg.icon" :size="15" /></span>
      <input class="sc-title" ref="titleInputEl" :value="titleDraft" maxlength="20" placeholder="卡片标题" spellcheck="false"
             data-testid="sc-title-input"
             @input="onTitleInput" @blur="onTitleBlur" @keydown.enter="imeBlur($event)" @keydown.stop @mousedown.stop @click.stop />
      <span v-if="badge" class="sc-badge">{{ badge }}</span>
      <span v-if="cardScale !== 1" class="sc-badge scale-badge" title="卡片已单独缩放">{{ Math.round(cardScale * 100) }}%</span>
      <div class="sc-actions">
        <button v-if="kind === 'question'" class="sc-act ai" title="用所选 AI 提问或解题" @mousedown.prevent.stop @click.stop="askQuestion()"><Bot :size="13" /><span>问 AI</span></button>
        <button v-if="kind === 'question'" class="sc-act ai" title="让星月助手解析这道题" @mousedown.prevent.stop @click.stop="askAi"><Sparkles :size="13" /><span>解析</span></button>
        <button v-if="kind === 'question' && images.length" class="sc-act" :disabled="ocrBusy" title="重新 OCR 识别题目截图并替换题目文字（OCR 文本丢失时使用）" @mousedown.prevent.stop @click.stop="reocrQuestion"><RefreshCw :size="13" :class="{ spin: ocrBusy }" /></button>
        <button v-if="kind === 'question' || kind === 'quiz'" class="sc-act" title="加入错题本" @mousedown.prevent.stop @click.stop="addMistake"><NotebookPen :size="14" /></button>
        <button v-if="kind === 'question' && images.length && !annotationPages.length" class="sc-act" title="在题目截图上手写批注" @mousedown.prevent.stop @click.stop="startAnnotation(false)"><ScanLine :size="14" /></button>
        <button class="sc-act" title="在卡片内嵌入手写画板" @mousedown.prevent.stop @click.stop="addHandwriting"><PenTool :size="14" /></button>
        <button v-if="kind === 'question'" class="sc-act" title="添加题目图片" @mousedown.prevent.stop @click.stop="pickImage"><ImagePlus :size="14" /></button>
        <button v-if="isManagedTab" class="sc-act" :class="{ active: roleOpen }" :title="isCustomTab ? '设置此自定义选项卡的 AI 功能要求与输出形式' : '设置此选项卡在 AI 整理时的生成要求（可配合上方改名）'" @mousedown.prevent.stop @click.stop="toggleRoleEditor"><SquarePen :size="13" /></button>
        <button class="sc-act" :class="{ active: layoutOpen }" title="布局：单独缩放 / 移动 / 与其他选项卡组合 / 移出组合" @mousedown.prevent.stop @click.stop="toggleLayout"><LayoutGrid :size="14" /></button>
        <button class="sc-act" :title="collapsed ? '展开' : '折叠'" @mousedown.prevent.stop @click.stop="toggleCollapse"><ChevronDown :size="15" class="chev" :class="{ closed: collapsed }" /></button>
        <button class="sc-act danger" title="删除选项卡" @mousedown.prevent.stop @click.stop="removeCard"><Trash2 :size="14" /></button>
      </div>
    </div>

    <div v-if="roleOpen && isManagedTab" class="sc-role-edit" data-testid="tab-role-editor" @mousedown.stop @click.stop @keydown.stop>
      <div class="sre-head">
        <b><Sparkles :size="12" /> AI 整理时「{{ titleDraft || cfg.label }}」要生成什么？</b>
        <select v-model="draftFormat" class="sre-select" title="AI 输出形式" data-testid="tab-format-select">
          <option v-for="f in AI_TAB_FORMATS" :key="f.id" :value="f.id">{{ f.label }}</option>
        </select>
      </div>
      <div v-if="renamedBuiltin && !draftPrompt.trim()" class="sre-banner" data-testid="tab-renamed-banner">
        <Info :size="12" />
        <span>已改名为「{{ titleDraft }}」：AI 将按新名称「{{ titleDraft }}」重新理解用途，不再套用「{{ baseDefaultTitle }}」的旧要求。补充一两句具体要求，生成会更稳定。</span>
      </div>
      <textarea v-model="draftPrompt" class="sre-input" rows="2" maxlength="300" spellcheck="false"
                :placeholder="'留空使用默认要求：' + promptDefault"></textarea>
      <div class="sre-effective" data-testid="tab-effective-prompt">
        <span>AI 实际收到的要求</span>
        <p>{{ effectivePrompt }}</p>
      </div>
      <div class="sre-foot">
        <span>保存后点「AI 整理」即按此生成；改名、改要求或改输出形式后，该选项卡会按新用途生成，不会被旧内容顶替。</span>
        <button class="sre-link" type="button" data-testid="tab-role-reset" title="清空自定义要求，输出形式改回默认（标题保持不变，修改后请点保存要求）" @mousedown.prevent.stop @click.stop="resetRoleDraft">恢复默认</button>
        <button class="btn sm" @mousedown.prevent.stop @click.stop="cancelRole">取消</button>
        <button class="btn sm primary" data-testid="tab-role-save" @mousedown.prevent.stop @click.stop="saveRole">保存要求</button>
      </div>
    </div>

    <div v-if="layoutOpen" class="sc-layout" contenteditable="false" @mousedown.stop @click.stop @keydown.stop>
      <div class="scl-head"><b><LayoutGrid :size="12" /> 选项卡布局</b><span>缩放、移动、组合只影响排版，不改变 AI 整理规则；卡片内容仍会自动保存</span></div>
      <div class="scl-row">
        <span class="scl-lab">缩放</span>
        <div class="scl-ctrl">
          <button :disabled="cardScale <= SCALE_MIN" title="缩小 10%" @click="nudgeScale(-0.1)"><Minus :size="13" /></button>
          <b class="scl-val">{{ Math.round(cardScale * 100) }}%</b>
          <button :disabled="cardScale >= SCALE_MAX" title="放大 10%" @click="nudgeScale(0.1)"><Plus :size="13" /></button>
          <button title="恢复 100%" @click="resetScale"><RotateCcw :size="12" />重置</button>
        </div>
        <span class="scl-note">单独缩放当前选项卡（70%–150%），不影响其他卡片</span>
      </div>
      <div class="scl-row">
        <span class="scl-lab">移动</span>
        <div class="scl-ctrl">
          <button title="上移" @click="moveCard(-1)"><ArrowUp :size="13" />上移</button>
          <button title="下移" @click="moveCard(1)"><ArrowDown :size="13" />下移</button>
          <button v-if="inGroup" class="scl-danger" title="从组合中取出，成为独立选项卡" @click="detach"><Unlink :size="13" />移出组合 / 独立拆分</button>
          <template v-if="inGroup">
            <button title="整个组合上移" @click="moveGroup(-1)"><Layers :size="13" />整组上移</button>
            <button title="整个组合下移" @click="moveGroup(1)"><Layers :size="13" />整组下移</button>
          </template>
        </div>
        <span class="scl-note">{{ inGroup ? '当前在选项卡组内：可单独移动/缩放，也可整组移动或折叠' : '可越过相邻段落/卡片调整位置' }}</span>
      </div>
      <div v-if="!inGroup" class="scl-row combo">
        <span class="scl-lab">组合</span>
        <div v-if="otherCards.length" class="scl-combo">
          <label v-for="(c, i) in otherCards" :key="c.kind + '-' + i" class="scl-card-opt" :class="{ on: picked.includes(c.kind) }">
            <input v-model="picked" type="checkbox" :value="c.kind" /><span>{{ c.title || c.kind }}</span>
          </label>
          <button class="btn sm primary" :disabled="!picked.length" title="把当前卡片与勾选的选项卡归到一个可整体移动/拆分的组合" @click="combine">组合所选（{{ picked.length + 1 }} 张）</button>
        </div>
        <span v-else class="scl-note">暂无其他选项卡可组合，可先用工具栏「添加选项卡」新增。</span>
      </div>
      <div v-else class="scl-row combo">
        <span class="scl-lab">组合</span>
        <span class="scl-note">已在选项卡组内：卡片顶部「拆分组合」可恢复独立；上方「移出组合」只拆出当前卡片。</span>
      </div>
    </div>

    <div v-if="titleHasMath" class="sc-title-preview" data-testid="sc-title-preview"><span>标题预览</span><MathText :text="titleDraft" :break-lines="false" /></div>
    <div v-if="!collapsed" class="sc-body-wrap">
      <div v-if="candidate" class="sc-images single">
        <figure class="sc-image">
          <img :src="assetUrl(candidate)" alt="待核对题图" @click.stop="openImagePreview({title:'核对题图',images:[{rel:candidate,caption:'同一秒生成的图片'}],index:0})"/>
          <figcaption><span>与笔记同一秒生成，请核对后关联</span>
            <button v-if="editor.isEditable" style="width:auto;padding:0 8px" @mousedown.prevent.stop @click.stop="acceptCandidate">确认关联</button>
          </figcaption>
        </figure>
      </div>
      <div v-if="images.length" class="sc-images"  :class="{ single: images.length === 1 }">
        <figure v-for="(img, i) in images" :key="i" class="sc-image">
          <img :src="assetUrl(img.rel)" :alt="img.caption || '题目截图'" draggable="false" title="点击预览原图 / 手写批注，或直接送入画板小窗" @click.stop="previewImage(i)" />
          <span class="sc-img-hint" @mousedown.prevent.stop @click.stop="previewImage(i)"><ZoomIn :size="11" />预览 / 批注</span>
          <figcaption>
            <span>{{ img.caption || '题目截图' }}</span>
            <button v-if="kind === 'question'" title="带这张图片问 AI" @mousedown.prevent.stop @click.stop="askQuestion(img.rel)"><Bot :size="13" /></button>
            <button v-if="editor.isEditable" title="移除图片" @mousedown.prevent.stop @click.stop="removeImage(i)"><X :size="12" /></button>
          </figcaption>
        </figure>
      </div>

      <div class="sc-content" :class="{ blurred: shouldMask }">
        <NodeViewContent />
      </div>

      <div v-if="annotationPages.length" class="sc-annotation">
        <div class="sc-ann-head">
          <span><PenTool :size="13" /> 手写批注 · {{ annotationPages.length }} 页</span>
          <div class="sc-ann-actions">
            <button class="btn sm" data-testid="sc-annotation-mini" title="在画板小窗中继续编辑批注" @mousedown.prevent.stop @click.stop="editAnnotation(true)"><Minimize2 :size="12" /> 小窗批注</button>
            <button class="btn sm" @mousedown.prevent.stop @click.stop="editAnnotation(false)"><SquarePen :size="12" /> 编辑批注</button>
          </div>
        </div>
        <div class="sc-ann-grid">
          <div v-for="(p, i) in annotationPages" :key="p.id || i" class="sc-ann-page" title="双击编辑批注" @dblclick.stop="editAnnotation(false)">
            <CanvasPreview :page="p" />
          </div>
        </div>
      </div>

      <Transition name="fade">
        <div v-if="shouldMask" class="sc-mask" @click="revealed = true">
          <EyeOff :size="19" />
          <span>复习模式 · 点击回忆「<MathText :text="titleDraft || cfg.label" :break-lines="false" />」</span>
        </div>
      </Transition>
    </div>
  </NodeViewWrapper>
</template>

<script setup>
import { computed, ref, watch } from 'vue'
import { NodeViewWrapper, NodeViewContent } from '@tiptap/vue-3'
import {
  GripVertical, Sparkles, NotebookPen, PenTool, ImagePlus, ChevronDown, Trash2, X, ScanLine, SquarePen, EyeOff,
  ClipboardList, BadgeCheck, TriangleAlert, Link2, CircleHelp, NotebookPen as NoteIcon, Bot, BookOpen, Minimize2, ZoomIn, RefreshCw,
  LayoutGrid, Minus, Plus, ArrowUp, ArrowDown, Unlink, RotateCcw, Layers, Info
} from 'lucide-vue-next'
import CanvasPreview from './CanvasPreview.vue'
import MathText from './MathText.vue'
import { containsMathSyntax } from '../lib/mathtext.js'
import { imeBlur } from '../lib/ime.js'
import { assetUrl, call } from '../lib/bridge.js'
import { askAboutQuestion } from '../lib/photo.js'
import { richFromText, normalizeDocDeep, cleanQuestionText } from '../lib/doc.js'
import { isManagedTabKind, tabFormatOf, defaultTabPrompt, defaultTabTitle, isRenamedBuiltinTab, AI_TAB_FORMATS } from '../lib/aiStudy.js'
import { groupCardsInEditor, detachCardFromGroup, moveCardInEditor, moveGroupInEditor, listCardsInDoc } from '../lib/cardOps.js'
import {
  state, current, openMistakeModal, prefillMistakeFromNote, toggleRight, runAi, openCanvas, toast, openImagePreview, markTabsCustomized
} from '../store.js'

const props = defineProps(['node', 'editor', 'getPos', 'updateAttributes', 'deleteNode', 'selected'])

const KINDS = {
  question: { label: '原题', badge: '原题', icon: ClipboardList },
  core: { label: '重点知识', badge: '重点', icon: BadgeCheck },
  pitfall: { label: '易错提醒', badge: '高频易错', icon: TriangleAlert },
  related: { label: '关联知识', badge: '关联', icon: Link2 },
  quiz: { label: '自测练习', badge: '自测', icon: CircleHelp },
  note: { label: '笔记', badge: '', icon: NoteIcon },
  ai: { label: 'AI 解析', badge: 'AI 生成', icon: Bot },
  summary: { label: '小结', badge: '小结', icon: BookOpen },
  custom: { label: '自定义选项卡', badge: '自定义', icon: Sparkles }
}
const rawKind = computed(() => String(props.node.attrs.kind || 'note'))
const isManagedTab = computed(() => isManagedTabKind(rawKind.value) && rawKind.value !== 'custom')
const isCustomTab = computed(() => rawKind.value.startsWith('custom_'))
const kind = computed(() => (KINDS[rawKind.value] ? rawKind.value : (isCustomTab.value ? 'custom' : 'note')))
const cfg = computed(() => KINDS[kind.value] || KINDS.note)
const titleInputEl = ref(null)
const titleDraft = ref(props.node.attrs.title || '')
const titleHasMath = computed(() => containsMathSyntax(titleDraft.value))
const collapsed = computed(() => !!props.node.attrs.collapsed)
const images = computed(() => (props.node.attrs.images || []).filter(im=>im?.rel))
const candidate = computed(()=> kind.value==='question' && !images.value.length && props.node.attrs.images?.length === 1 && state.pictureCandidates?.[current.value?.id])
function acceptCandidate() { if(candidate.value) props.updateAttributes({ images: [{rel:candidate.value,caption:'原题截图'}] }) }
const annotationPages = computed(() => props.node.attrs.annotationPages || [])
const badge = computed(() => props.node.attrs.badge || cfg.value.badge)
const revealed = ref(false)
const shouldMask = computed(() => state.ui.mode === 'review' && !revealed.value && (kind.value === 'core' || kind.value === 'pitfall'))
const roleOpen = ref(false)
const draftPrompt = ref('')
const draftFormat = ref('list')
const contentTypeNow = computed(() => (current.value && current.value.contentType) || '')
const baseDefaultTitle = computed(() => defaultTabTitle(rawKind.value, contentTypeNow.value))
function normalizeTabTitle(v) { return String(v || '').replace(/\s+/g, ' ').trim().slice(0, 20) }
const lastValidTitle = ref(normalizeTabTitle(props.node.attrs.title) || defaultTabTitle(rawKind.value, contentTypeNow.value))
const renamedBuiltin = computed(() => isRenamedBuiltinTab(rawKind.value, titleDraft.value.trim(), contentTypeNow.value))
const promptDefault = computed(() => defaultTabPrompt(rawKind.value, {
  contentType: contentTypeNow.value,
  title: titleDraft.value.trim() || baseDefaultTitle.value,
  format: draftFormat.value
}))
const effectivePrompt = computed(() => draftPrompt.value.trim() || promptDefault.value)

// 布局：独立缩放 / 移动 / 组合 / 拆分
const SCALE_MIN = 0.7
const SCALE_MAX = 1.5
const cardScale = computed(() => {
  const v = Number(props.node.attrs.scale)
  return isFinite(v) && v > 0 ? Math.max(SCALE_MIN, Math.min(SCALE_MAX, v)) : 1
})
const cardStyle = computed(() => cardScale.value === 1 ? {} : { zoom: String(cardScale.value), width: 'calc(100% / ' + cardScale.value + ')' })
function readGroupInfo() {
  try {
    const pos = typeof props.getPos === 'function' ? props.getPos() : null
    if (typeof pos !== 'number') return { inGroup: false, gid: '' }
    const $p = props.editor.state.doc.resolve(pos)
    if ($p.parent && $p.parent.type.name === 'cardGroup') return { inGroup: true, gid: ($p.parent.attrs && $p.parent.attrs.gid) || '' }
  } catch (e) {}
  return { inGroup: false, gid: '' }
}
const groupInfo = ref(readGroupInfo())
const inGroup = computed(() => groupInfo.value.inGroup)
const layoutOpen = ref(false)
const picked = ref([])
const otherCards = computed(() => {
  state.docRevision
  const self = rawKind.value
  return listCardsInDoc(props.editor.getJSON()).filter(c => c.kind !== self)
})
function toggleLayout() {
  layoutOpen.value = !layoutOpen.value
  if (layoutOpen.value) { groupInfo.value = readGroupInfo(); picked.value = [] }
}
function nudgeScale(delta) {
  const next = Math.round(Math.max(SCALE_MIN, Math.min(SCALE_MAX, cardScale.value + delta)) * 100) / 100
  props.updateAttributes({ scale: next })
}
function resetScale() { props.updateAttributes({ scale: 1 }) }
function moveCard(dir) {
  if (!moveCardInEditor(props.editor, rawKind.value, dir)) toast(dir < 0 ? '上方已没有可交换的内容' : '下方已没有可交换的内容')
}
function detach() {
  if (detachCardFromGroup(props.editor, rawKind.value)) toast('已移出组合，成为独立选项卡', 'success')
}
function moveGroup(dir) {
  if (!moveGroupInEditor(props.editor, groupInfo.value.gid, dir)) toast(dir < 0 ? '组合已到最上方' : '组合已到最下方')
}
function combine() {
  const kinds = [rawKind.value, ...picked.value]
  if (kinds.length < 2) return
  if (groupCardsInEditor(props.editor, kinds, '选项卡组合')) toast('已组合为一个选项卡组，可整组移动、折叠或拆分', 'success')
}
watch(() => state.ui.mode, m => { if (m !== 'review') revealed.value = false })
watch(() => props.node.attrs.title, v => {
  const val = v || ''
  if (document.activeElement !== titleInputEl.value) {
    titleDraft.value = val
    if (normalizeTabTitle(val)) lastValidTitle.value = normalizeTabTitle(val)
  }
})
watch(() => props.node.attrs.kind, () => { roleOpen.value = false })

function onTitleInput(e) {
  titleDraft.value = e.target.value
  props.updateAttributes({ title: e.target.value })
  if (isManagedTab.value) markTabsCustomized()
}
function onTitleBlur() {
  if (!isManagedTab.value) { titleDraft.value = props.node.attrs.title || ''; return }
  const t = normalizeTabTitle(titleDraft.value)
  if (!t) {
    const fallback = lastValidTitle.value || baseDefaultTitle.value
    titleDraft.value = fallback
    props.updateAttributes({ title: fallback })
    toast(`选项卡名称不能为空，已恢复为「${fallback}」`, 'info')
    return
  }
  const dup = listCardsInDoc(props.editor.getJSON()).find(c => c && isManagedTabKind(c.kind) && c.kind !== rawKind.value && normalizeTabTitle(c.title).toLowerCase() === t.toLowerCase())
  if (dup) {
    const fallback = lastValidTitle.value || baseDefaultTitle.value
    titleDraft.value = fallback
    props.updateAttributes({ title: fallback })
    toast(`已存在同名选项卡「${t}」，已恢复为「${fallback}」，请换一个名称`, 'info')
    return
  }
  if (t !== titleDraft.value) { titleDraft.value = t; props.updateAttributes({ title: t }) }
  lastValidTitle.value = t
}
function toggleRoleEditor() {
  roleOpen.value = !roleOpen.value
  if (roleOpen.value) {
    draftPrompt.value = props.node.attrs.aiPrompt || ''
    draftFormat.value = tabFormatOf(rawKind.value, props.node.attrs)
  }
}
function cancelRole() { roleOpen.value = false }
function resetRoleDraft() {
  draftPrompt.value = ''
  draftFormat.value = tabFormatOf(rawKind.value, {})
}
function saveRole() {
  const validFmt = ['list', 'text', 'quiz'].includes(draftFormat.value) ? draftFormat.value : 'list'
  const baseFmt = tabFormatOf(rawKind.value, {})
  const prompt = String(draftPrompt.value || '').trim().slice(0, 300)
  const patch = { aiPrompt: prompt }
  // 内置选项卡只在输出形式不同于默认时保存 aiFormat；自定义选项卡始终保存
  if (isCustomTab.value) patch.aiFormat = validFmt
  else patch.aiFormat = validFmt === baseFmt ? '' : validFmt
  props.updateAttributes(patch)
  markTabsCustomized()
  roleOpen.value = false
  const name = titleDraft.value.trim() || baseDefaultTitle.value
  if (prompt) toast(`已保存「${name}」的 AI 功能要求，下次 AI 整理按此生成`, 'success')
  else if (renamedBuiltin.value) toast(`已保存：AI 整理将按新名称「${name}」生成，不再套用旧用途`, 'success')
  else toast(`已保存「${name}」的整理设置，下次 AI 整理按此生成`, 'success')
}
function removeCard() {
  if (isManagedTab.value) markTabsCustomized()
  try {
    const pos = typeof props.getPos === 'function' ? props.getPos() : null
    if (typeof pos === 'number') {
      const $p = props.editor.state.doc.resolve(pos)
      if ($p.parent && $p.parent.type.name === 'cardGroup') {
        if ($p.parent.childCount <= 1) {
          // 组内最后一张卡片：连同空组合一起删除，避免 cardGroup 至少一张的限制导致删不掉
          props.editor.chain().focus().deleteRange({ from: $p.before(), to: $p.after() }).run()
          return
        }
      }
    }
  } catch (e) {}
  props.deleteNode()
}
function toggleCollapse() { props.updateAttributes({ collapsed: !collapsed.value }) }
function removeImage(i) {
  const next = images.value.filter((_, idx) => idx !== i)
  props.updateAttributes({ images: next })
}
function addMistake() {
  const pre = current.value ? prefillMistakeFromNote(current.value) : {}
  const text = props.node.textContent || ''
  openMistakeModal(null, {
    ...pre,
    title: (current.value && current.value.title) || titleDraft.value || '错题',
    question: text.slice(0, 800) || titleDraft.value,
    image: images.value[0]?.rel || pre.image || ''
  })
}
async function askQuestion(rel = images.value[0]?.rel || '') {
  const noteId = current.value?.id
  try {
    const text = props.node.textBetween(0, props.node.content.size, '\n', n => n.attrs?.latex || '')
    await askAboutQuestion(text, rel, '题目卡片', () => current.value?.id === noteId)
  } catch (e) { toast(e.message || '打开提问失败', 'error') }
}
function askAi() {
  if (!state.ui.rightOpen) toggleRight()
  runAi('analyze', { selection: (props.node.textContent || '').slice(0, 1400), userLabel: '解析原题：' + (titleDraft.value || '原题') })
}
const ocrBusy = ref(false)
async function reocrQuestion() {
  if (ocrBusy.value) return
  const rel = images.value[0]?.rel
  if (!rel) { toast('当前卡片没有题目截图', 'info'); return }
  ocrBusy.value = true
  try {
    const attempts = [{ rel }, { rel, forceEnhance: true }]
    let text = ''
    for (const a of attempts) {
      const res = await call('ocrAsset', a, 90000)
      const t = res && res.ok ? cleanQuestionText(res.text || '') : ''
      if (t) { text = t; break }
    }
    if (!text) { toast('OCR 仍未识别到文字：请换用更清晰的截图，或直接在卡片中补充题干', 'info'); return }
    const nodes = richFromText(text, { autoChem: true }).map(n => normalizeDocDeep(n))
    const pos = typeof props.getPos === 'function' ? props.getPos() : null
    if (pos == null) { toast('无法定位当前卡片，请重新打开笔记后重试', 'error'); return }
    const node = props.editor.state.doc.nodeAt(pos)
    if (!node) return
    const schemaNodes = nodes.map(j => props.editor.schema.nodeFromJSON(j))
    props.editor.view.dispatch(props.editor.state.tr.replaceWith(pos + 1, pos + node.nodeSize - 1, schemaNodes))
    toast('已重新 OCR 并更新题目文字', 'success')
  } catch (e) {
    toast('重新 OCR 失败：' + (e && e.message ? e.message : e), 'error')
  } finally {
    ocrBusy.value = false
  }
}
async function pickImage() {
  try {
    const res = await call('pickImage', {})
    if (!res || res.canceled || !res.rel) return
    props.updateAttributes({ images: [...images.value, { rel: res.rel, caption: res.name || '题目图片' }] })
  } catch (e) { toast('选择图片失败：' + (e.message || e), 'error') }
}
function insertInside(node) {
  const pos = typeof props.getPos === 'function' ? props.getPos() : null
  if (pos == null || props.editor.isDestroyed) return false
  const end = pos + props.node.nodeSize - 1
  return props.editor.chain().focus().insertContentAt(end, node).run()
}
function addHandwriting() {
  openCanvas({
    pages: [], mode: 'handwriting', title: '手写推导',
    onSave: (pages, title) => {
      const ok = insertInside({ type: 'handwritingBlock', attrs: { pages, title: title || '手写推导' } })
      if (ok) toast('手写内容已嵌入卡片', 'success')
      return ok
    }
  })
}
function startAnnotation(mini = false) {
  const first = images.value[0]?.rel
  if (!first) { toast('请先添加题目图片', 'info'); return }
  openCanvas({
    pages: [], mode: 'annotation', background: first, title: '题目批注', mini,
    onSave: (pages) => {
      props.updateAttributes({ annotationPages: pages })
      toast(mini ? '批注已保存到原题卡片，点击图片可继续小窗编辑' : '批注已保存到原题卡片，双击可再次编辑', 'success')
    }
  })
}
function editAnnotation(mini = false) {
  openCanvas({
    pages: JSON.parse(JSON.stringify(annotationPages.value)),
    mode: 'annotation', background: images.value[0]?.rel || '', title: '题目批注', mini,
    onSave: (pages) => { props.updateAttributes({ annotationPages: pages }) }
  })
}
function previewImage(idx = 0) {
  const list = images.value.map(im => ({ rel: im.rel, caption: im.caption || '题目截图' }))
  for (const [i, pg] of annotationPages.value.entries()) list.push({ page: pg, caption: `手写批注 · 第 ${i + 1} 页` })
  if (!list.length) return
  openImagePreview({
    title: titleDraft.value || '题目图片', images: list, index: idx,
    actions: [
      { label: annotationPages.value.length ? '小窗编辑批注' : '画板小窗批注', kind: 'annotate', primary: true, run: () => annotationPages.value.length ? editAnnotation(true) : startAnnotation(true) },
      { label: '全屏批注', kind: 'annotate', run: () => annotationPages.value.length ? editAnnotation(false) : startAnnotation(false) },
      { label: 'AI 解析', kind: 'ai', run: askAi }
    ]
  })
}
</script>

<style scoped>
.study-card {
  position: relative; margin: 16px 0; padding: 12px 16px 14px; border-radius: 16px;
  background: linear-gradient(160deg, var(--card), var(--card-2)); border: 1px solid var(--line);
  box-shadow: 0 8px 26px rgba(0, 0, 0, .12); transition: border-color var(--t-fast), box-shadow var(--t-fast), transform var(--t-fast);
}
.study-card:hover { border-color: var(--line-strong); }
.study-card.selected { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-softer), 0 8px 26px rgba(0, 0, 0, .14); }
.sc-head { display: flex; align-items: center; gap: 8px; min-height: 30px; margin-bottom: 6px; }
.sc-grip { color: var(--faint); cursor: grab; display: inline-flex; padding: 2px; border-radius: 6px; flex-shrink: 0; opacity: .55; transition: all var(--t-fast); }
.sc-grip:hover { color: var(--accent); background: var(--accent-soft); opacity: 1; }
.sc-grip:active { cursor: grabbing; }
.sc-icon { width: 27px; height: 27px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: var(--accent-soft); color: var(--accent); }
.sc-title { flex: 1; min-width: 60px; height: 28px; background: transparent; border: 1px solid transparent; border-radius: 7px; padding: 0 6px; font-size: 14px; font-weight: 700; color: var(--text); outline: none; transition: background var(--t-fast), border-color var(--t-fast); }
.sc-title:hover { background: var(--field); }
.sc-title:focus { background: var(--field); border-color: var(--line-strong); }
.sc-badge { flex-shrink: 0; height: 20px; padding: 0 8px; display: inline-flex; align-items: center; border-radius: 99px; font-size: 10.5px; font-weight: 700; background: var(--accent-soft); color: var(--accent); letter-spacing: .02em; }
.sc-actions { display: flex; align-items: center; gap: 2px; opacity: .68; transition: opacity var(--t-fast); }
.study-card:hover .sc-actions, .study-card:focus-within .sc-actions { opacity: 1; }
.scale-badge { background: var(--amber-soft); color: var(--amber); }
.sc-act { height: 26px; min-width: 26px; padding: 0 5px; border-radius: 7px; display: inline-flex; align-items: center; justify-content: center; gap: 3px; color: var(--muted); font-size: 11px; transition: all var(--t-fast); }
.sc-act:hover { background: var(--accent-soft); color: var(--accent); }
.sc-act:disabled { opacity: .55; }
.sc-act .spin { animation: spin 1s linear infinite; }
@keyframes spin { to { transform: rotate(360deg); } }
.sc-act.danger:hover { background: var(--pink-soft); color: var(--danger); }
.sc-act.active { background: var(--accent-soft); color: var(--accent); }
.sc-role-edit { margin: 4px 0 10px 35px; padding: 10px 12px; border-radius: 12px; background: var(--field); border: 1px solid var(--line-strong); }
.sre-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; flex-wrap: wrap; margin-bottom: 7px; }
.sre-head b { display: inline-flex; align-items: center; gap: 5px; font-size: 12px; font-weight: 700; color: var(--text); }
.sre-head b :deep(svg) { color: var(--accent); }
.sre-select { height: 26px; padding: 0 8px; border-radius: 7px; background: var(--card); border: 1px solid var(--line); color: var(--text); font-size: 11.5px; outline: none; }
.sre-fmt { font-size: 11px; color: var(--muted); padding: 2px 7px; border-radius: 6px; background: var(--accent-softer); }
.sre-input { width: 100%; resize: vertical; min-height: 52px; padding: 8px 10px; border-radius: 9px; background: var(--card); border: 1px solid var(--line); color: var(--text); font-size: 12.5px; line-height: 1.55; outline: none; font-family: inherit; }
.sre-input:focus { border-color: var(--accent); }
.sre-banner { display: flex; align-items: flex-start; gap: 6px; margin-bottom: 7px; padding: 7px 9px; border-radius: 9px; background: var(--accent-softer); border: 1px solid var(--line-strong); font-size: 11px; line-height: 1.55; color: var(--text-2); }
.sre-banner :deep(svg) { flex-shrink: 0; margin-top: 2px; color: var(--accent); }
.sre-effective { margin-top: 7px; padding: 7px 9px; border-radius: 9px; background: var(--card); border: 1px dashed var(--line); }
.sre-effective > span { display: block; font-size: 9.5px; font-weight: 700; letter-spacing: .04em; color: var(--accent); margin-bottom: 2px; }
.sre-effective > p { margin: 0; font-size: 11.5px; line-height: 1.6; color: var(--text-2); white-space: pre-wrap; word-break: break-word; }
.sre-link { height: 26px; padding: 0 7px; border-radius: 7px; font-size: 11px; color: var(--muted); background: transparent; border: 1px solid transparent; }
.sre-link:hover { color: var(--accent); border-color: var(--line); background: var(--card); }
.sre-foot { display: flex; align-items: center; justify-content: flex-end; gap: 7px; flex-wrap: wrap; margin-top: 7px; }
.sre-foot > span { flex: 1; min-width: 180px; font-size: 10.5px; line-height: 1.5; color: var(--faint); }
.sc-layout { margin: 4px 0 10px 35px; padding: 10px 12px; border-radius: 12px; background: var(--field); border: 1px solid var(--line-strong); display: flex; flex-direction: column; gap: 8px; }
.scl-head { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.scl-head b { display: inline-flex; align-items: center; gap: 5px; font-size: 12px; font-weight: 700; color: var(--text); }
.scl-head b :deep(svg) { color: var(--accent); }
.scl-head > span { flex: 1; min-width: 160px; font-size: 10.5px; color: var(--faint); line-height: 1.5; }
.scl-row { display: flex; align-items: flex-start; gap: 9px; flex-wrap: wrap; }
.scl-lab { flex-shrink: 0; width: 34px; padding-top: 5px; font-size: 11px; font-weight: 700; color: var(--muted); }
.scl-ctrl { display: inline-flex; align-items: center; gap: 4px; flex-wrap: wrap; }
.scl-ctrl button { display: inline-flex; align-items: center; gap: 3px; height: 26px; padding: 0 8px; border-radius: 7px; border: 1px solid var(--line); background: var(--card); color: var(--text-2); font-size: 11px; transition: all var(--t-fast); }
.scl-ctrl button:hover:not(:disabled) { border-color: var(--accent); color: var(--accent); background: var(--accent-softer); }
.scl-ctrl button:disabled { opacity: .4; cursor: not-allowed; }
.scl-ctrl button.scl-danger { color: #e58a8a; border-color: color-mix(in srgb, #ff8a8a 35%, var(--line)); }
.scl-ctrl button.scl-danger:hover { background: rgba(255, 107, 107, .14); border-color: #ff8a8a; color: #ff8a8a; }
.scl-val { min-width: 46px; text-align: center; font-size: 12px; font-variant-numeric: tabular-nums; color: var(--text); }
.scl-note { flex: 1; min-width: 150px; padding-top: 5px; font-size: 10.5px; line-height: 1.5; color: var(--faint); }
.scl-combo { flex: 1; min-width: 200px; display: flex; align-items: center; gap: 5px; flex-wrap: wrap; }
.scl-card-opt { display: inline-flex; align-items: center; gap: 4px; height: 26px; padding: 0 7px; border-radius: 7px; border: 1px solid var(--line); background: var(--card); color: var(--muted); font-size: 11px; cursor: pointer; max-width: 180px; }
.scl-card-opt span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.scl-card-opt input { accent-color: var(--accent); margin: 0; }
.scl-card-opt.on { border-color: var(--accent); color: var(--accent); background: var(--accent-soft); }
.scl-combo .btn { height: 26px; padding: 0 9px; font-size: 11px; }
.sc-act.ai { color: var(--accent); background: var(--accent-softer); padding: 0 8px; font-weight: 600; }
.sc-act.ai:hover { background: var(--accent-soft); }
.chev { transition: transform var(--t) var(--ease); }
.chev.closed { transform: rotate(-90deg); }

.sc-body-wrap { position: relative; }
.sc-images { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 10px; margin: 4px 0 8px; }
.sc-images.single { grid-template-columns: 1fr; }
.sc-image { margin: 0; border-radius: 12px; overflow: hidden; background: var(--field); border: 1px solid var(--line); }
.sc-image img { display: block; width: 100%; max-height: 380px; object-fit: contain; background: #fff; }
.sc-image figcaption { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 5px 10px; font-size: 11px; color: var(--muted); }
.sc-image figcaption button { color: var(--faint); display: inline-flex; padding: 2px; border-radius: 4px; }
.sc-image figcaption button:hover { color: var(--danger); background: var(--pink-soft); }

.sc-content { font-size: 14.5px; line-height: 1.78; color: var(--text-2); transition: filter var(--t) var(--ease); }
.sc-content.blurred { filter: blur(8px); pointer-events: none; user-select: none; }
.sc-content :deep(> :first-child) { margin-top: 2px; }
.sc-content :deep(> :last-child) { margin-bottom: 2px; }
.sc-content :deep(p) { margin: 7px 0; }
.sc-content :deep(h2), .sc-content :deep(h3) { margin: 12px 0 6px; color: var(--text); }
.sc-content :deep(ul), .sc-content :deep(ol) { margin: 7px 0; padding-left: 22px; }
.sc-content :deep(li) { margin: 3px 0; }
.sc-content :deep(strong) { color: var(--text); font-weight: 700; }
.sc-content :deep(blockquote) { margin: 8px 0; padding: 8px 14px; border-left: 3px solid var(--accent); background: var(--accent-softer); border-radius: 0 10px 10px 0; color: var(--muted); }
.sc-content :deep(table) { margin: 10px 0; }
.study-card :deep(.fold-block) { margin: 10px 0 4px; }

.sc-annotation { margin-top: 12px; padding: 10px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); }
.sc-ann-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 8px; font-size: 11.5px; font-weight: 600; color: var(--muted); }
.sc-ann-head span { display: inline-flex; align-items: center; gap: 5px; }
.sc-ann-head :deep(svg) { color: var(--accent); }
.sc-ann-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(240px, 1fr)); gap: 9px; }
.sc-ann-page { cursor: zoom-in; }
.sc-mask { position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 7px; border-radius: 12px; background: color-mix(in srgb, var(--bg) 50%, transparent); color: var(--accent); font-size: 13px; font-weight: 600; cursor: pointer; backdrop-filter: blur(2px); z-index: 2; }

/* kind accents */
.kind-question .sc-icon { background: var(--blue-soft); color: var(--blue); }
.kind-question .sc-badge { background: var(--blue-soft); color: var(--blue); }
.kind-core .sc-icon { background: var(--accent-soft); color: var(--accent); }
.kind-pitfall { border-color: color-mix(in srgb, var(--pink) 24%, var(--line)); }
.kind-pitfall .sc-icon { background: var(--pink-soft); color: var(--pink); }
.kind-pitfall .sc-badge { background: var(--pink-soft); color: var(--pink); }
.kind-pitfall .sc-title { color: var(--pink); }
.kind-related .sc-icon { background: var(--mint-soft); color: var(--mint); }
.kind-related .sc-badge { background: var(--mint-soft); color: var(--mint); }
.kind-quiz .sc-icon { background: var(--amber-soft); color: var(--amber); }
.kind-quiz .sc-badge { background: var(--amber-soft); color: var(--amber); }
.kind-ai .sc-icon { background: var(--accent-soft); color: var(--accent); }
.kind-ai .sc-badge { background: var(--accent-soft); color: var(--accent); }
.kind-summary .sc-icon { background: var(--mint-soft); color: var(--mint); }
.kind-summary .sc-badge { background: var(--mint-soft); color: var(--mint); }
.kind-custom { border-color: color-mix(in srgb, var(--mint) 24%, var(--line)); }
.kind-custom .sc-icon { background: var(--mint-soft); color: var(--mint); }
.kind-custom .sc-badge { background: var(--mint-soft); color: var(--mint); }
.sc-title-preview { display: flex; align-items: baseline; gap: 6px; margin: 0 0 6px 35px; padding: 4px 8px; border-radius: 8px; background: var(--field); border: 1px dashed var(--line-strong); font-size: 12.5px; line-height: 1.55; color: var(--text-2); overflow-x: auto; }
.sc-title-preview > span { flex-shrink: 0; font-size: 9px; font-weight: 700; color: var(--accent); padding: 1px 5px; border-radius: 5px; background: var(--accent-soft); }

/* V10.9-M 原题图片 ↔ 画板批注互动 */
.sc-image { position: relative; }
.sc-image img { cursor: zoom-in; transition: filter 180ms, transform 240ms var(--ease); }
.sc-image:hover img { filter: brightness(1.04); }
.sc-img-hint { position: absolute; right: 8px; top: 8px; display: inline-flex; align-items: center; gap: 4px; padding: 3px 8px; border-radius: 99px; font-size: 10px; font-weight: 650; color: #fff; background: rgba(12, 13, 26, .72); border: 1px solid rgba(255, 255, 255, .15); backdrop-filter: blur(10px); opacity: 0; transform: translateY(-4px); transition: all 160ms var(--ease); cursor: pointer; }
.sc-image:hover .sc-img-hint { opacity: 1; transform: translateY(0); }
.sc-ann-actions { display: flex; gap: 5px; flex-wrap: wrap; }
</style>
