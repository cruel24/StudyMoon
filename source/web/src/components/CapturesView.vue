<template>
  <div class="cap-scroll">
    <div class="cap">
      <div class="cap-head">
        <div>
          <h1><span class="head-orb"><Inbox :size="19" /></span>收集箱</h1>
          <p>做题时的截图、灵光一现的摘录先全部丢进来，再一键整理成结构化笔记或错题。</p>
        </div>
        <div class="cap-head-actions">
          <button class="btn" :disabled="!state.inbox.length" @click="pickAll">{{ allSelected ? '取消全选' : '全选' }}</button>
          <button class="btn primary" :disabled="!selectedIds.length" @click="mergeSelected"><Layers :size="14" />合并所选为一篇（{{ selectedIds.length }}）</button>
          <button class="btn" @click="doCapture"><ScanLine :size="14" />截图收集 <span class="kbd">{{ state.settings.shortcuts.capture }}</span></button>
        </div>
      </div>

      <!-- annotate banner -->
      <section class="annot-banner card-glass">
        <div class="ab-left">
          <div class="ab-icon"><PenTool :size="20" /></div>
          <div>
            <h3>题目批注模式</h3>
            <div class="ab-steps">
              <span><b>1</b> 选择照片或截图</span><ChevronRight :size="12" />
              <span><b>2</b> 自动放入画板并锁定为底图</span><ChevronRight :size="12" />
              <span><b>3</b> 下方手写 / 拖入参考图一起批注</span><ChevronRight :size="12" />
              <span><b>4</b> 保存到错题本 / 笔记</span>
            </div>
          </div>
        </div>
        <div class="ab-actions">
          <button class="btn" @click="startAnnotate"><ImagePlus :size="14" />选一张题图开始批注</button>
          <button class="btn ghost" @click="doCapture"><Camera :size="14" />框选屏幕</button>
        </div>
      </section>

      <section v-if="isHost" class="cap-history card-glass" aria-label="截图历史">
        <div class="history-head">
          <button class="history-title" :aria-expanded="historyOpen" @click="historyOpen = !historyOpen">
            <ChevronRight :size="14" :class="{ expanded: historyOpen }" />截图历史
            <span>{{ filteredShots.length }} 张</span>
          </button>
          <div class="history-tools">
            <button class="btn sm" :class="{ primary: !otherImages }" :aria-pressed="!otherImages" @click="showHistory(false)">屏幕截图</button>
            <button class="btn sm" :class="{ primary: otherImages }" :aria-pressed="otherImages" @click="showHistory(true)">其他图片</button>
            <button class="btn sm ghost" :disabled="loading" @click="loadHistory">刷新</button>
          </div>
        </div>
        <div v-if="historyOpen">
          <p v-if="loading || historyError" role="status">{{ loading ? '正在读取本机图片…' : historyError }}</p>
          <p v-else-if="!filteredShots.length">没有找到{{ otherImages ? '其他图片' : '屏幕截图' }}，可切换分类或刷新。</p>
          <template v-else>
            <p>点击放大查看。恢复会把原图放回收集箱，已有笔记保持不变。</p>
            <div class="history-grid">
              <article v-for="(it, index) in visibleShots" :key="it.rel">
                <button class="history-image" :title="'放大查看 ' + it.date" @click="previewHistory(index)">
                  <img loading="lazy" decoding="async" :src="assetUrl(it.rel)" :alt="it.date + ' 的题图'" />
                </button>
                <time>{{ it.date }}</time>
                <div class="history-tools">
                  <button class="btn sm" :disabled="inboxRels.has(it.rel)" @click="restoreShot(it)">{{ inboxRels.has(it.rel) ? '已在收集箱' : '恢复到收集箱' }}</button>
                  <button class="btn sm ghost" @click="askShot(it)">问 AI</button>
                </div>
              </article>
            </div>
            <button v-if="visibleShots.length < filteredShots.length" class="btn sm more-history" @click="historyLimit += 16">显示更多（还有 {{ filteredShots.length - visibleShots.length }} 张）</button>
          </template>
        </div>
      </section>

      <template v-if="state.inbox.length">
        <div class="cap-toolbar">
          <span class="ct-info">共 {{ state.inbox.length }} 项待整理<span v-if="selectedIds.length"> · 已选 {{ selectedIds.length }} 项</span></span>
          <div class="ct-actions">
            <button v-if="selectedIds.length" class="link-btn" @click="selectedIds = []"><X :size="12" /> 清空选择</button>
          </div>
        </div>

        <div class="inbox-grid">
          <article
            v-for="it in state.inbox" :key="it.id"
            class="inbox-card card"
            :class="{ selected: selectedIds.includes(it.id) }"
            role="checkbox"
            tabindex="0"
            :aria-checked="selectedIds.includes(it.id)"
            :aria-label="it.title || it.text || '收集项'"
            @click="toggle(it.id)"
            @keydown.enter="toggle(it.id)"
            @keydown.space.prevent="toggle(it.id)"
          >
            <div class="ic-check"><span :class="{ on: selectedIds.includes(it.id) }"><Check v-if="selectedIds.includes(it.id)" :size="12" /></span></div>
            <div class="ic-shots" v-if="it.shots && it.shots.length">
              <template v-for="(sh, i) in it.shots.slice(0, 3)" :key="i">
                <img v-if="sh.rel" :src="assetUrl(sh.rel)" :alt="sh.kind === 'text' ? '摘录' : '截图'" class="ic-shot-img" title="点击预览 / 送入画板批注" @click.stop="previewInboxImage(it, i)" />
                <div v-else class="ic-textshot"><FileText :size="18" /><span><MathText :text="sh.text || ''" :break-lines="false" /></span></div>
              </template>
              <span v-if="it.shots.length > 3" class="ic-more">+{{ it.shots.length - 3 }}</span>
            </div>
            <div v-else class="ic-shots textonly"><div class="ic-textshot"><FileText :size="18" /><span><MathText :text="it.text || ''" :break-lines="false" /></span></div></div>
            <div class="ic-body">
              <div class="ic-meta">
                <span class="ic-subject" :style="{ '--sc': SUBJECT_COLORS[it.subject] || SUBJECT_COLORS['其他'] }">{{ it.subject || '其他' }}</span>
                <span class="ic-time"><Clock3 :size="11" />{{ relTime(it.createdAt) }}</span>
              </div>
              <h3 class="ic-title"><MathText :text="it.title || '未命名收集'" /></h3>
              <p class="ic-text"><MathText :text="it.text || '（没有识别到文字）'" /></p>
              <div v-if="(it.annotationPages || []).length" class="ic-anno" title="点击在画板小窗中继续批注" @click.stop="annotateItem(it, true)">
                <div class="ic-anno-page"><CanvasPreview :page="it.annotationPages[0]" /></div>
                <span><PenTool :size="11" />已批注 {{ it.annotationPages.length }} 页 · 小窗继续<small>转为笔记 / 错题时自动带入</small></span>
              </div>
            </div>
            <div class="ic-actions" @click.stop>
              <button class="btn sm primary" @click="toNote(it)"><CheckCircle2 :size="12" />转为笔记</button>
              <button class="btn sm" @click="toMistake(it)"><NotebookPen :size="12" />加入错题</button>
              <button v-if="firstShotRel(it)" class="btn sm" data-testid="inbox-annotate" title="用画板小窗批注第一张截图；也可点击图片选择全屏批注" @click="annotateItem(it, true)"><PenTool :size="12" />批注</button>
              <button v-if="firstShotRel(it)" class="btn sm" @click="askShot({ rel: firstShotRel(it) })">问 AI</button>
              <button class="btn sm ghost danger" title="移除" @click="remove(it)"><Trash2 :size="12" /></button>
            </div>
          </article>
        </div>
      </template>

      <div v-else class="cap-empty">
        <div class="ce-orb"><Inbox :size="28" /></div>
        <h3>收集箱是空的</h3>
        <p>在 WPS、网页或任意窗口里看到值得留下的题目，按 <span class="kbd">{{ state.settings.shortcuts.capture }}</span> 框选截图，会自动识别文字并放进这里；连续按可以累积多张，再合并成一篇笔记。</p>
        <div class="ce-actions">
          <button class="btn primary" @click="doCapture"><ScanLine :size="14" />开始截图收集</button>
          <button class="btn" @click="setView('notes')"><BookOpen :size="14" />回到笔记</button>
        </div>
      </div>
    </div>
  </div>
</template>

<script setup>
import { ref, computed, watch, onMounted } from 'vue'
import {
  Inbox, Layers, ScanLine, PenTool, ChevronRight, ImagePlus, Camera, Check, FileText, Clock3, CheckCircle2, NotebookPen, Trash2, X, BookOpen
} from 'lucide-vue-next'
import {
  state, deleteInboxItem, mergeInboxItems, consumeCapture, setView, openCanvas, toast, saveInboxItem, openImagePreview, confirmDialog
} from '../store.js'
import { SUBJECT_COLORS, uid } from '../lib/doc.js'
import { localStamp } from '../lib/time.js'
import { call, isHost, assetUrl } from '../lib/bridge.js'
import MathText from './MathText.vue'
import CanvasPreview from './CanvasPreview.vue'

const selectedIds = ref([])
watch(() => state.inbox.map(x => x.id).join('|'), () => { selectedIds.value = selectedIds.value.filter(id => state.inbox.some(x => x.id === id)) })
const allSelected = computed(() => state.inbox.length > 0 && selectedIds.value.length === state.inbox.length)

const historyOpen = ref(true)
const historyItems = ref([])
const otherImages = ref(false)
const historyLimit = ref(16)
const loading = ref(false)
const historyError = ref('')
const filteredShots = computed(() => historyItems.value.filter(it => !!it.snip !== otherImages.value))
const visibleShots = computed(() => filteredShots.value.slice(0, historyLimit.value))
const inboxRels = computed(() => new Set(state.inbox.flatMap(it => (it.shots || []).map(s => s?.rel).filter(Boolean))))
onMounted(() => { if (isHost) loadHistory() })
async function loadHistory() {
  if (loading.value) return
  loading.value = true
  historyError.value = ''
  try {
    const result = await call('captureHistory')
    if (!result?.ok || !Array.isArray(result.items)) throw new Error(result?.error || '未能读取图片列表')
    historyItems.value = result.items.filter(it => it?.rel).sort((a, b) => String(b.date).localeCompare(String(a.date)))
  } catch (e) { historyError.value = '读取截图历史失败，请刷新重试。' + (e.message || '') }
  finally { loading.value = false }
}
function showHistory(other) {
  otherImages.value = other
  historyOpen.value = true
  historyLimit.value = 16
}
function askShot(it) {
  window.dispatchEvent(new CustomEvent('studymoon-ask', { detail: { rel: it.rel, source: '截图历史' } }))
}
function previewHistory(index) {
  openImagePreview({
    title: otherImages.value ? '其他图片' : '截图历史',
    images: filteredShots.value.map(it => ({ ...it, caption: it.date })), index,
    actions: [
      { label: '恢复到收集箱', primary: true, run: restoreShot },
      { label: '问 AI', kind: 'ai', run: askShot }
    ]
  })
}
function imageItem(rel, title) {
  return { id: uid('ib'), title, createdAt: localStamp(), shots: [{ kind: 'image', rel, text: '' }], text: '', contentType: 'question' }
}
async function restoreShot(it) {
  if (inboxRels.value.has(it.rel)) { toast('这张图片已在收集箱中', 'info'); return }
  const item = imageItem(it.rel, (it.snip ? '截图' : '图片') + ' · ' + it.date)
  if (await saveInboxItem(item)) toast('原图已恢复到收集箱，可继续批注或转为笔记', 'success')
}

function toggle(id) {
  const arr = selectedIds.value
  const i = arr.indexOf(id)
  if (i >= 0) arr.splice(i, 1); else arr.push(id)
}
function pickAll() {
  if (allSelected.value) selectedIds.value = []
  else selectedIds.value = state.inbox.map(x => x.id)
}
async function doCapture() {
  if (!isHost) { toast('预览模式：在桌面版按 ' + state.settings.shortcuts.capture + ' 即可框选屏幕，按 ' + state.settings.shortcuts.selection + ' 收集选中文字', 'info'); return }
  try { await call('requestCapture') } catch (e) { toast('无法唤起截图：' + (e.message || e), 'error') }
}
async function mergeSelected() {
  const items = state.inbox.filter(x => selectedIds.value.includes(x.id))
  if (!items.length) return
  try {
    const note = await mergeInboxItems(items)
    if (note) selectedIds.value = []
  } catch (e) { toast('合并失败：' + (e && e.message ? e.message : e), 'error') }
}
async function toNote(it) {
  try {
    const note = await consumeCapture({ shots: it.shots || [], text: it.text || '', title: it.title || '', subject: it.subject || '', folderId: it.folderId || null, contentType: it.contentType || undefined, action: 'note', annotationPages: it.annotationPages || [] })
    if (!note) return
    await deleteInboxItem(it.id)
    const i = selectedIds.value.indexOf(it.id); if (i >= 0) selectedIds.value.splice(i, 1)
  } catch (e) { toast('转为笔记失败：' + (e && e.message ? e.message : e), 'error') }
}
async function toMistake(it) {
  try {
    const note = await consumeCapture({ shots: it.shots || [], text: it.text || '', title: it.title || '', subject: it.subject || '', folderId: it.folderId || null, contentType: it.contentType || undefined, action: 'mistake', annotationPages: it.annotationPages || [] })
    if (!note) return
    await deleteInboxItem(it.id)
    const i = selectedIds.value.indexOf(it.id); if (i >= 0) selectedIds.value.splice(i, 1)
  } catch (e) { toast('转为错题失败：' + (e && e.message ? e.message : e), 'error') }
}
async function remove(it) {
  const ok = await confirmDialog({ title: '移除收集内容', message: `从收集箱移除「${it.title || '未命名收集'}」？`, danger: true, confirmText: '移除' })
  if (!ok) return
  await deleteInboxItem(it.id)
  const i = selectedIds.value.indexOf(it.id); if (i >= 0) selectedIds.value.splice(i, 1)
}
async function startAnnotate() {
  let res
  try { res = await call('pickImage', {}, 300000) } catch (e) { toast('选择图片失败', 'error'); return }
  if (res?.error) { toast('图片导入失败：' + res.error, 'error'); return }
  if (!res || res.canceled || !res.rel) return
  const item = imageItem(res.rel, '题图批注 · ' + localStamp())
  if (!await saveInboxItem(item)) return
  loadHistory()
  annotateItem(item)
}
function firstShotRel(it) {
  const shot = (it && it.shots || []).find(s => s && s.rel)
  return shot ? shot.rel : ''
}
function annotateItem(it, mini = false) {
  const rel = firstShotRel(it)
  if (!rel) { toast('这项收集没有题目截图，无法批注', 'info'); return }
  openCanvas({
    pages: JSON.parse(JSON.stringify(it.annotationPages || [])), mode: 'annotation', background: rel, mini,
    title: '收集批注 · ' + (it.title || '未命名'), origin: mini ? 'inbox-mini' : 'inbox',
    onSave: async (pages) => {
      const live = state.inbox.find(x => x.id === it.id)
      if (!live) { toast('原收集项已移除，请先导出画板保留批注', 'error'); return false }
      const updated = { ...live, annotationPages: JSON.parse(JSON.stringify(pages)) }
      if (!await saveInboxItem(updated)) return false
      toast(pages.length ? `批注已保存到收集项（${pages.length} 页），转为笔记或错题时会自动带入` : '已清空批注', 'success')
      return true
    }
  })
}
function previewInboxImage(it, idx = 0) {
  const rel = it.shots?.[idx]?.rel || firstShotRel(it)
  if (!rel) return
  const list = [{ rel, caption: '题目截图' }]
  for (const [i, pg] of (it.annotationPages || []).entries()) list.push({ page: pg, caption: `手写批注 · 第 ${i + 1} 页` })
  openImagePreview({
    title: it.title || '收集图片', images: list, index: 0,
    actions: [
      { label: '画板小窗批注', kind: 'annotate', primary: true, run: () => annotateItem(it, true) },
      { label: '全屏批注', kind: 'annotate', run: () => annotateItem(it, false) },
      { label: '转为笔记', run: () => toNote(it) }
    ]
  })
}
function relTime(s) {
  if (!s) return ''
  const d = new Date(String(s).replace(' ', 'T')); const diff = Date.now() - d.getTime()
  if (diff < 60000) return '刚刚'
  if (diff < 3600000) return Math.floor(diff / 60000) + ' 分钟前'
  if (diff < 86400000) return Math.floor(diff / 3600000) + ' 小时前'
  return Math.floor(diff / 86400000) + ' 天前'
}
</script>

<style scoped>
.cap-scroll { flex: 1; overflow-y: auto; padding: 22px 26px 60px; }
.cap { max-width: 1100px; margin: 0 auto; }
.cap-head { display: flex; align-items: flex-end; justify-content: space-between; gap: 16px; margin-bottom: 15px; flex-wrap: wrap; }
.cap-head h1 { display: flex; align-items: center; gap: 9px; margin: 0 0 6px; font-size: 23px; font-weight: 800; color: var(--text); letter-spacing: -0.01em; }
.head-orb { width: 36px; height: 36px; border-radius: 12px; display: inline-flex; align-items: center; justify-content: center; background: linear-gradient(135deg, var(--accent-soft), var(--mint-soft)); color: var(--accent); border: 1px solid var(--line); }
.cap-head p { margin: 0; font-size: 12px; color: var(--faint); }
.cap-head-actions { display: flex; gap: 7px; flex-wrap: wrap; align-items: center; }
.cap-history { margin-bottom: 16px; padding: 12px 16px; border-radius: 16px; }
.history-head, .history-tools, .history-title { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
.history-head { justify-content: space-between; }
.history-title { font-size: 14px; font-weight: 700; color: var(--text); }
.history-title .expanded { transform: rotate(90deg); }
.history-title span, .cap-history p, .history-grid time { font-size: 11px; color: var(--muted); font-weight: 400; }
.cap-history p { margin: 7px 0; }
.history-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(195px, 100%), 1fr)); gap: 10px; max-height: min(43vh, 400px); overflow-y: auto; padding-right: 3px; }
.history-grid article { background: var(--field); border: 1px solid var(--line); padding: 7px; border-radius: 12px; }
.history-grid time { display: block; margin: 6px 2px; font-variant-numeric: tabular-nums; }
.history-image, .history-image img { display: block; width: 100%; height: 98px; border-radius: 7px; background: white; object-fit: contain; cursor: zoom-in; }
.history-image:hover { outline: 2px solid var(--accent); }
.more-history { display: flex; margin: 8px auto 0; }

.annot-banner { display: flex; align-items: center; justify-content: space-between; gap: 16px; padding: 15px 18px; border-radius: 17px; margin-bottom: 14px; flex-wrap: wrap; }
.ab-left { display: flex; align-items: center; gap: 12px; min-width: 0; }
.ab-icon { width: 42px; height: 42px; border-radius: 13px; display: inline-flex; align-items: center; justify-content: center; background: linear-gradient(135deg, var(--accent-soft), var(--mint-soft)); color: var(--accent); flex-shrink: 0; }
.ab-left h3 { margin: 0 0 5px; font-size: 13.5px; font-weight: 750; color: var(--text); }
.ab-steps { display: flex; align-items: center; gap: 5px; flex-wrap: wrap; font-size: 11px; color: var(--muted); }
.ab-steps span { display: inline-flex; align-items: center; gap: 4px; white-space: nowrap; }
.ab-steps b { width: 16px; height: 16px; border-radius: 50%; display: inline-flex; align-items: center; justify-content: center; font-size: 9.5px; background: var(--accent-soft); color: var(--accent); font-weight: 800; }
.ab-steps :deep(svg) { color: var(--faint); }
.ab-actions { display: flex; gap: 6px; flex-wrap: wrap; flex-shrink: 0; }

.cap-toolbar { display: flex; align-items: center; justify-content: space-between; margin-bottom: 9px; padding: 0 3px; }
.ct-info { font-size: 11.5px; color: var(--faint); }
.link-btn { display: inline-flex; align-items: center; gap: 3px; font-size: 11.5px; color: var(--muted); padding: 3px 6px; border-radius: 6px; }
.link-btn:hover { color: var(--accent); background: var(--accent-soft); }

.inbox-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; }
.inbox-card { position: relative; display: flex; flex-direction: column; padding: 11px 13px 11px; border-radius: 16px; cursor: pointer; transition: all var(--t-fast); overflow: hidden; }
.inbox-card:hover { border-color: var(--line-strong); box-shadow: var(--shadow); transform: translateY(-1px); }
.inbox-card:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }
.inbox-card.selected { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); background: linear-gradient(150deg, color-mix(in srgb, var(--accent) 7%, var(--card)), var(--card-2)); }
.ic-check { position: absolute; right: 11px; top: 11px; z-index: 2; }
.ic-check span { width: 19px; height: 19px; border-radius: 6px; border: 1.5px solid var(--line-strong); display: inline-flex; align-items: center; justify-content: center; color: var(--accent-ink); background: var(--field); transition: all var(--t-fast); }
.ic-check span.on { background: var(--accent); border-color: var(--accent); }
.ic-shots { display: flex; gap: 6px; height: 112px; margin-bottom: 9px; border-radius: 11px; overflow: hidden; position: relative; }
.ic-shots img { flex: 1; min-width: 0; height: 100%; object-fit: cover; background: #fff; border-radius: 9px; border: 1px solid var(--line); }
.ic-shots.textonly { height: 74px; }
.ic-textshot { flex: 1; min-width: 0; height: 100%; border-radius: 9px; background: linear-gradient(135deg, var(--field), var(--accent-softer)); border: 1px solid var(--line); display: flex; align-items: center; gap: 8px; padding: 0 13px; color: var(--muted); overflow: hidden; }
.ic-textshot :deep(svg) { color: var(--accent); flex-shrink: 0; }
.ic-textshot span { font-size: 11.5px; line-height: 1.55; overflow: hidden; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; }
.ic-more { position: absolute; right: 7px; bottom: 7px; padding: 2px 7px; border-radius: 6px; background: rgba(12, 14, 24, .72); color: #fff; font-size: 10px; font-weight: 700; backdrop-filter: blur(4px); }
.ic-body { flex: 1; min-width: 0; }
.ic-meta { display: flex; align-items: center; gap: 7px; margin-bottom: 4px; padding-right: 26px; }
.ic-subject { font-size: 10px; font-weight: 700; padding: 2px 7px; border-radius: 6px; color: var(--sc, var(--accent)); background: color-mix(in srgb, var(--sc, #b4a1ff) 14%, transparent); }
.ic-time { display: inline-flex; align-items: center; gap: 3px; font-size: 10px; color: var(--faint); }
.ic-title { margin: 0 0 4px; font-size: 14px; font-weight: 750; color: var(--text); line-height: 1.4; }
.ic-text { margin: 0 0 9px; font-size: 12px; line-height: 1.65; color: var(--muted); display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
.ic-actions { display: flex; gap: 5px; flex-wrap: wrap; }
.ic-actions .danger:hover { color: var(--danger); background: var(--pink-soft); }

.cap-empty { display: flex; flex-direction: column; align-items: center; text-align: center; padding: 46px 20px 30px; }
.ce-orb { width: 64px; height: 64px; border-radius: 21px; display: flex; align-items: center; justify-content: center; background: var(--field); border: 1px solid var(--line); color: var(--accent); margin-bottom: 14px; }
.cap-empty h3 { margin: 0 0 7px; font-size: 16px; color: var(--text); }
.cap-empty p { margin: 0 0 16px; max-width: 520px; font-size: 12.5px; line-height: 1.75; color: var(--faint); }
.ce-actions { display: flex; gap: 7px; flex-wrap: wrap; justify-content: center; }
@media (max-width: 820px) { .inbox-grid { grid-template-columns: 1fr; } .cap-scroll { padding: 14px 14px 50px; } }

/* V10.9-M 收集箱图片 ↔ 画板批注 */
.ic-shot-img { cursor: zoom-in; transition: transform 220ms var(--ease), filter 180ms; }
.ic-shot-img:hover { filter: brightness(1.06); transform: scale(1.025); }
.ic-anno { display: flex; align-items: center; gap: 8px; margin-top: 8px; padding: 6px 8px; border-radius: 10px; background: var(--field); border: 1px dashed var(--line-strong); cursor: pointer; transition: all 150ms; }
.ic-anno:hover { border-color: var(--accent); background: var(--accent-softer); }
.ic-anno-page { width: 64px; height: 40px; flex-shrink: 0; border-radius: 6px; overflow: hidden; background: #fff; border: 1px solid var(--line); }
.ic-anno > span { display: flex; flex-direction: column; gap: 1px; font-size: 10.5px; font-weight: 650; color: var(--accent); }
.ic-anno > span :deep(svg) { vertical-align: -2px; margin-right: 3px; }
.ic-anno small { font-size: 9.5px; color: var(--faint); font-weight: 400; }
</style>
