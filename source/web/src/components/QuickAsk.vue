<template>
  <Teleport to="body">
    <div v-if="open" class="moon-ask" :class="{ standalone, collapsed: viewMode==='collapsed', mini: viewMode==='mini', dragging }" @keydown.esc.stop.prevent="close">
      <section ref="winEl" role="dialog" aria-label="星月 AI 解题" :aria-modal="standalone ? 'true' : 'false'" :class="{ standalone, maxed: viewMode==='maximized' }" :style="boxStyle" @pointerdown.stop>
        <header v-if="viewMode!=='mini'" class="qa-head" :title="standalone ? '' : '按住拖动窗口；双击标题栏放大/还原'" @pointerdown="onHeadDown" @dblclick="onHeadDbl">
          <Sparkles :size="18" class="qa-orb"/>
          <div class="qa-title">
            <strong>{{ source }} · 问 AI</strong>
            <small v-if="!standalone">可拖动 · 可缩放 · 浮在画板上不挡操作</small>
          </div>
          <button class="btn sm ghost" :disabled="!!busy" @pointerdown.stop @click="reset">新对话</button>
          <button class="qa-ico" :title="viewMode==='collapsed' ? '展开窗口' : '收起为标题条'" @pointerdown.stop @click="toggleCollapse"><Minus :size="15"/></button>
          <button class="qa-ico" :title="viewMode==='maximized' ? '还原窗口' : '放大窗口'" @pointerdown.stop @click="toggleMaximize"><Minimize2 v-if="viewMode==='maximized'" :size="14"/><Maximize2 v-else :size="14"/></button>
          <button v-if="standalone" class="qa-ico" title="缩为输入栏（迷你模式）" @pointerdown.stop @click="enterMini"><PanelTopClose :size="15"/></button>
          <button class="qa-ico close" title="关闭" @pointerdown.stop @click="close"><X :size="16"/></button>
        </header>
        <template v-if="viewMode!=='mini'">
          <template v-if="viewMode!=='collapsed'">
          <button v-if="!compact" class="usage-toggle" :aria-expanded="usageOpen" @pointerdown.stop @click="usageOpen = !usageOpen">
            <ChevronDown :size="14" :class="{ open: usageOpen }"/>
            <b>用量与余额</b>
            <span>{{ usage.provider || '读取已选模型…' }}<template v-if="usage.provider"> · {{ format(usage.totalTokens) }} Token<template v-if="usage.balance"> · {{ usage.balance }}</template></template></span>
            <small>点击{{ usageOpen ? '收起' : '展开' }}</small>
          </button>
          <div v-if="usageOpen && !compact" class="usage">
            <div class="provider"><b>{{ usage.provider || '读取已选模型…' }}</b><span>{{ usage.model }}</span></div>
            <div class="metrics">
              <div><b>{{ format(usage.totalTokens) }}</b> Token
              <small>输入 {{ format(usage.inputTokens) }} · 输出 {{ format(usage.outputTokens) }}</small></div>
              <div><b>{{ usage.balance || '余额' }}</b>
                <button v-if="usage.balanceSupported" class="link-btn" :disabled="checking || !!busy" @click="refresh(true)"><RefreshCw :size="12" :class="{ spin: checking }"/>{{ checking ? '查询中' : '刷新' }}</button>
                <small>{{ usage.balanceHint || '服务商返回值' }}</small></div>
            </div>
            <small v-if="usage.usageWarning" class="error">{{ usage.usageWarning }}</small>
            <small>本机自 V11.4 起累计 · 当前密钥下全部模型 · {{ usage.requests || 0 }} 次<span v-if="usage.missing"> · {{ usage.missing }} 次未返回用量</span></small>
          </div>
          <main ref="log">
            <div v-if="!thread.length && !busy" class="welcome">
              <MessageCircleQuestion :size="25"/>
              <b>想弄懂哪一步？</b>
              <span>输入题目或选择一张照片。可先识别并修正文字，再让 AI 分步解答。</span>
            </div>
            <article v-for="(msg,i) in thread" :key="i" :class="msg.role">
              <div class="by">{{ msg.role === 'user' ? '我' : msg.model }}
                <button class="link-btn" @click="copy(msg.text)">{{ copied === msg.text ? '已复制' : '复制' }}</button>
              </div>
              <img v-if="msg.image" :src="msg.image" alt="已发送的题图"/>
              <MathText :text="msg.text"/>
            </article>
            <div v-if="busy" class="status">{{ busy }}</div>
          </main>
          <footer>
            <div v-if="error" class="error" role="alert">{{ error }}</div>
            <div v-if="picture" class="photo">
              <img :src="picture" alt="当前题图"/>
              <div><label><input type="checkbox" v-model="withImage" :disabled="!!busy"/> 发送原图给视觉模型</label>
                <small>{{ withImage ? '图文会发送至所选服务' : '只发下方文字，可先识别图片' }}</small></div>
              <button class="btn sm" :disabled="!!busy" @click="recognize">识别</button>
              <button class="btn sm ghost" :disabled="!!busy" title="移除图片" @click="unload"><X :size="14"/></button>
            </div>
            <textarea ref="box" v-model="question" :disabled="!!busy" placeholder="输入问题，Ctrl + Enter 发送" @keydown.ctrl.enter.stop.prevent="send(false)"></textarea>
            <div class="actions">
              <button class="btn sm" :disabled="!!busy" @click="choose"><ImagePlus :size="15"/>照片</button>
              <button v-if="standalone" class="btn sm" :disabled="!!busy" @click="snip">截图</button>
              <span></span>
              <button v-if="busy" class="btn sm stop" title="停止当前回答，保留已输入内容" @click="stop">停止</button>
              <button class="btn sm" :disabled="!ready" @click="send(false)">提问</button>
              <button class="btn sm primary" :disabled="!ready" @click="send(true)"><Sparkles :size="14"/>分步解题</button>
            </div>
          </footer>
          </template>
        </template>
        <div v-if="viewMode==='mini'" class="qa-mini">
          <input ref="miniBox" v-model="question" :disabled="!!busy" class="qa-mini-input" placeholder="输入问题，Enter 发送" @keydown.enter.stop.prevent="send(false)"/>
          <button class="qa-ico" title="展开窗口" @pointerdown.stop @click="exitMini"><PanelTopOpen :size="15"/></button>
          <button class="btn sm" :disabled="!ready" @click="send(false)">提问</button>
          <button class="qa-ico close" title="关闭" @pointerdown.stop @click="close"><X :size="16"/></button>
        </div>
        <span v-if="!standalone && viewMode!=='maximized' && viewMode!=='collapsed' && viewMode!=='mini'" class="qa-resize" title="拖动调整窗口大小" @pointerdown.stop.prevent="onResizeDown"></span>
      </section>
    </div>
  </Teleport>
</template>
<script setup>
import { ref, reactive, computed, onMounted, onBeforeUnmount, nextTick, watch } from 'vue'
import { X, Sparkles, RefreshCw, MessageCircleQuestion, ImagePlus, Minus, Maximize2, Minimize2, ChevronDown, PanelTopClose, PanelTopOpen } from 'lucide-vue-next'
import { call, onHostEvent } from '../lib/bridge.js'
const props = defineProps({ standalone: Boolean })
const open=ref(props.standalone), usage=ref({}), checking=ref(false), source=ref('悬浮球')
const thread=ref([]), question=ref(''), busy=ref(''), error=ref(''), copied=ref('')
const picture=ref(''), rel=ref(''), withImage=ref(false), log=ref(null), box=ref(null), miniBox=ref(null), winEl=ref(null)
const ready=computed(()=> !busy.value && !checking.value && !stopping.value && !!(question.value.trim() || (picture.value && withImage.value)))
const format=v=>v==null?'—':Number(v).toLocaleString('zh-CN')

// ---------- 窗口拖动 / 缩放 / 记忆 ----------
const BOX_KEY='studymoon_v1141_quickask_box'
const win=reactive({ x: 0, y: 64, w: 540, h: 760 })
// 单一互斥视图状态：normal / collapsed（标题条）/ maximized / mini（单行输入栏）
const dragging=ref(false), viewMode=ref('normal'), usageOpen=ref(false), compact=ref(false)
const isNarrow=computed(()=> typeof window!=='undefined' && window.innerWidth < 720)
const boxStyle=computed(()=>{
  if (props.standalone) return {}
  if (viewMode.value==='maximized') return { left: '20px', top: '56px', width: 'calc(100vw - 40px)', height: 'calc(100vh - 96px)' }
  if (viewMode.value==='collapsed') return { left: win.x + 'px', top: win.y + 'px', width: win.w + 'px', height: '48px' }
  return { left: win.x + 'px', top: win.y + 'px', width: win.w + 'px', height: win.h + 'px' }
})
function clamp(v,a,b){ return Math.max(a, Math.min(b, v)) }
function clampBox(){
  if (typeof window==='undefined') return
  const vw=window.innerWidth, vh=window.innerHeight
  win.w=clamp(win.w, 360, Math.max(360, vw - 16))
  win.h=clamp(win.h, 340, Math.max(340, vh - 16))
  win.x=clamp(win.x, -win.w + 170, Math.max(8, vw - 110))
  win.y=clamp(win.y, 6, Math.max(6, vh - 48))
}
function defaultBox(){
  if (typeof window==='undefined') return
  const vw=window.innerWidth, vh=window.innerHeight
  win.w=clamp(540, 360, Math.max(360, vw - 24))
  win.h=clamp(Math.min(760, vh - 80), 380, Math.max(380, vh - 24))
  win.x=Math.max(12, vw - win.w - 34)
  win.y=clamp(72, 8, Math.max(8, (vh - win.h) / 2))
}
function loadBox(){
  if (props.standalone) return
  let saved=null
  try { saved=JSON.parse(localStorage.getItem(BOX_KEY) || 'null') } catch(e) {}
  if (saved && [saved.x,saved.y,saved.w,saved.h].every(v=>Number.isFinite(Number(v)))) {
    win.x=Number(saved.x); win.y=Number(saved.y); win.w=Number(saved.w); win.h=Number(saved.h)
    clampBox()
  } else defaultBox()
}
function saveBox(){
  if (props.standalone) return
  try { localStorage.setItem(BOX_KEY, JSON.stringify({ x: win.x, y: win.y, w: win.w, h: win.h })) } catch(e) {}
}
function onHeadDown(e){
  if (props.standalone || e.button !== 0 || viewMode.value==='maximized') return
  if (e.target.closest('button, input, textarea, a, .no-drag')) return
  e.preventDefault()
  const sx=e.clientX, sy=e.clientY, ox=win.x, oy=win.y
  dragging.value=true
  const move=ev=>{
    win.x=clamp(ox + ev.clientX - sx, -win.w + 170, Math.max(8, window.innerWidth - 110))
    win.y=clamp(oy + ev.clientY - sy, 6, Math.max(6, window.innerHeight - 48))
  }
  const up=()=>{ dragging.value=false; window.removeEventListener('pointermove', move); window.removeEventListener('pointerup', up); window.removeEventListener('pointercancel', up); saveBox() }
  window.addEventListener('pointermove', move)
  window.addEventListener('pointerup', up)
  window.addEventListener('pointercancel', up)
}
const VALID_VIEWS=['normal','mini','collapsed','maximized']
function normalizeMode(m){ return VALID_VIEWS.includes(m) ? m : 'normal' }

// 所有视图切换统一走这里：非 standalone 仅改本地状态；standalone 调宿主 RPC，以回包/事件为准，失败回滚。
async function setView(mode){
  const target=normalizeMode(mode)
  if (!props.standalone){ viewMode.value=target; return }
  const prev=viewMode.value
  viewMode.value=target
  try{
    const r=await call('setAssistantView',{mode:target},10000)
    viewMode.value=normalizeMode(r && r.view)
  }catch(e){
    viewMode.value=prev
    error.value='视图切换失败：'+(e?.message||e)
  }
  await nextTick()
  if(viewMode.value==='mini') miniBox.value?.focus(); else box.value?.focus()
}
function toggleCollapse(){ setView(viewMode.value==='collapsed' ? 'normal' : 'collapsed') }
function toggleMaximize(){ setView(viewMode.value==='maximized' ? 'normal' : 'maximized') }
function enterMini(){ setView('mini') }
function exitMini(){ setView('normal') }
function onHeadDbl(e){
  if (e.target.closest('button, input, textarea, a')) return
  // 互斥状态机：最大化/收起/迷你 → 正常；正常 → 最大化（standalone 同步宿主）
  setView(viewMode.value==='maximized' || viewMode.value==='collapsed' || viewMode.value==='mini' ? 'normal' : 'maximized')
}
function onResizeDown(e){
  if (props.standalone || viewMode.value==='maximized' || e.button !== 0) return
  const sx=e.clientX, sy=e.clientY, ow=win.w, oh=win.h, ox=win.x, oy=win.y
  const move=ev=>{
    const maxW=Math.max(360, window.innerWidth - Math.max(8, ox) - 10)
    const maxH=Math.max(340, window.innerHeight - Math.max(6, oy) - 10)
    win.w=clamp(ow + ev.clientX - sx, 360, maxW)
    win.h=clamp(oh + ev.clientY - sy, 340, maxH)
  }
  const up=()=>{ window.removeEventListener('pointermove', move); window.removeEventListener('pointerup', up); window.removeEventListener('pointercancel', up); saveBox() }
  window.addEventListener('pointermove', move)
  window.addEventListener('pointerup', up)
  window.addEventListener('pointercancel', up)
}
function updateCompact(){ compact.value = typeof window!=='undefined' && window.innerHeight < 360 }
function onViewportResize(){ if (!props.standalone) clampBox(); updateCompact() }

let off, epoch=0, refreshId=0, stoppedEpoch=0, activeTaskId=''
const stopping = ref(false)
async function refresh(remote=false){
  if (checking.value) return
  const seq=++refreshId
  if(remote) checking.value=true
  try {
    const r=await call('aiUsage',{refresh:remote},30000)
    if(seq===refreshId && r?.ok) usage.value=r
  } catch(e){error.value=e.message}
  finally{if(remote) checking.value=false}
}
function unload(){ picture.value=''; rel.value=''; withImage.value=false }
function stop(){
  if (!busy.value || stopping.value) return
  stoppedEpoch = epoch
  epoch++
  stopping.value = true
  busy.value=''
  error.value=''
  if (activeTaskId) call('aiAbort', { requestId: activeTaskId }).catch(()=>{})
  thread.value.push({ role: 'assistant', text: '已停止本次回答。', model: '星月' })
}
function reset(){ epoch++; stopping.value=false; stoppedEpoch=0; activeTaskId=''; thread.value=[]; question.value=''; copied.value=''; error.value=''; busy.value=''; unload() }
function close(){
  if(props.standalone) call('closeAssistant').catch(()=>{})
  else { open.value=false; viewMode.value='normal'; saveBox() }
}
async function bring(e){
  const d=e.detail||{}
  const incoming=!!(d.text || d.rel || d.image)
  if (busy.value && incoming) { epoch++; busy.value='' }
  if(d.source!=='学习小窗' || d.text || d.rel || d.image) reset()
  else { stopping.value=false; stoppedEpoch=0 }
  const n=epoch
  open.value=true; viewMode.value='normal'; source.value=d.source||'学习助手'
  question.value=d.text||''
  await nextTick(); clampBox()
  await refresh()
  if(n!==epoch)return
  if(d.image || d.rel) await attach(d.image,d.rel)
  await nextTick();box.value?.focus()
}
async function attach(image,path){
  const n=epoch
  busy.value='正在读取图片…';error.value=''
  try{
    if(image && !/^data:image\//i.test(image)) {path=decodeURIComponent(image.split('/').pop()); image=''}
    if(!image && path) {
      const r=await call('readAssetBase64',{rel:path})
      if(!r?.dataUrl)throw Error(r?.error||'图片不可用')
      image=r.dataUrl
    }
    if(n!==epoch)return
    picture.value=image||''; rel.value=path||''
    withImage.value=!['deepseek','offline','manual'].includes(usage.value.mode)
  }catch(e){error.value=e.message}
  finally{if(n===epoch)busy.value=''}
  if(n===epoch && picture.value && !withImage.value && !question.value.trim()) await recognize()
}
async function choose(){
  try{const r=await call('pickImage',{},120000);if(r?.rel) await attach('',r.rel);else if(r?.error)error.value=r.error}
  catch(e){error.value=e.message}
}
async function recognize(){
  if(!picture.value || busy.value || stopping.value)return
  const n=++epoch
  busy.value='正在识别，请稍候…';error.value=''
  try{
    if(!rel.value){
      const saved=await call('saveDataUrl',{dataUrl:picture.value})
      if(!saved?.rel)throw Error(saved?.error||'无法保存题图')
      rel.value=saved.rel
    }
    const r=await call('ocrForAsk',{rel:rel.value},120000)
    if(n!==epoch)return
    const t=String(r?.text||'').trim()
    if(!t)throw Error('未读到文字，请补充题干，或选择支持图片的模型。')
    if(!question.value.includes(t)) question.value=[question.value,t].filter(Boolean).join('\n')
  }catch(e){if(n===epoch)error.value=e.message}
  finally{if(n===epoch)busy.value='';else if(n===stoppedEpoch){stopping.value=false;stoppedEpoch=0}}
}
async function copy(text){
  try{const r=await call('copyText',{text});if(!r.ok)throw Error(r.error);copied.value=text}catch{error.value='复制失败'}
}
async function snip(){await call('closeAssistant');await call('requestCapture')}
async function scroll(){await nextTick();if(log.value)log.value.scrollTop=log.value.scrollHeight}
async function send(solve){
  if(!ready.value || stopping.value)return
  if(!usage.value.provider){ await refresh(); if(!usage.value.provider){ error.value='无法确认当前模型，请重新打开问答窗。';return } }
  const text=question.value.trim() || '请分析这张题图。'
  const image=withImage.value?picture.value:''
  const prompt=(solve?'请分步解题，说明依据、计算过程和最后答案，检查易错点。\n':'')+text
  const messages=[{role:'system',content:'你是星月学习助手。用中文回答，公式用 LaTeX。题目如有缺失或识别歧义，先指出并请求补充，不要猜测。'}]
  for(const m of thread.value.slice(-8))messages.push({role:m.role,content:m.text})
  messages.push({role:'user',content:image?[{type:'text',text:prompt},{type:'image_url',image_url:{url:image}}]:prompt})
  const n=++epoch
  activeTaskId='qtask_'+Date.now()+'_'+Math.random().toString(36).slice(2,8)
  busy.value='正在等待所选模型回答…';error.value='';scroll()
  try{
    const r=await call('aiTaskAsync',{task:'followup',mode:usage.value.mode,modelKey:image?'vision':'chat',messages,prompt,requestId:activeTaskId},190000)
    if(n!==epoch)return
    if(r?.manual||r?.offline)throw Error('请在工作台「设置 → 模型内核」选择并保存可直接对话的模型。')
    if(!r?.ok||!r.text)throw Error((r?.error||'模型未返回内容')+(image?'。若模型不支持图片，请点识别并取消发送原图。':''))
    thread.value.push({role:'user',text,image},{role:'assistant',text:r.text,model:r.model||r.provider})
    question.value='';unload()
  }catch(e){if(n===epoch)error.value=e.message}
  finally{
    if(n===epoch){busy.value='';activeTaskId='';refresh();scroll()}
    else if(n===stoppedEpoch){stopping.value=false;stoppedEpoch=0}
  }
}
watch(open, v=>{ if(v) nextTick(()=>{ clampBox(); box.value?.focus() }) })
onMounted(()=>{
  loadBox()
  updateCompact()
  window.addEventListener('studymoon-ask',bring)
  window.addEventListener('resize', onViewportResize)
  off=onHostEvent(({event, payload})=>{
    if(!props.standalone) return
    if(event==='assistantFocus'){ refresh(); nextTick(()=>{ (viewMode.value==='mini'?miniBox.value:box.value)?.focus() }) }
    if(event==='assistantView'){ viewMode.value=normalizeMode(payload && payload.mode) }
    else if(event==='assistantMini'){ viewMode.value=payload && payload.mini ? 'mini' : 'normal' }
  })
  if(props.standalone)refresh()
})
onBeforeUnmount(()=>{
  off?.()
  window.removeEventListener('studymoon-ask',bring)
  window.removeEventListener('resize', onViewportResize)
})
</script>
<style scoped>
.moon-ask{position:fixed;inset:0;z-index:2147483000;pointer-events:none;color:var(--text);font-size:13px;line-height:1.55}
.moon-ask.standalone{pointer-events:auto;background:var(--bg)}
.moon-ask section{position:absolute;display:flex;flex-direction:column;background:var(--bg);border:1px solid var(--line-strong);box-shadow:0 26px 90px rgba(0,0,0,.62),0 0 0 1px rgba(180,161,255,.12);border-radius:20px;overflow:hidden;min-width:360px;min-height:260px;pointer-events:auto}
.moon-ask.standalone section{inset:0;width:100vw;height:100vh;min-width:0;min-height:0;border:0;border-radius:0;box-shadow:none}
.moon-ask.standalone.collapsed section{height:48px;min-height:0}
.moon-ask.standalone.mini section{inset:0;width:100vw;height:70px;min-width:0;min-height:0;border:0;border-radius:0;box-shadow:none}
.moon-ask.collapsed section{min-height:0}
header,.provider,.metrics,.actions,.by,.photo{display:flex;align-items:center;gap:8px}
.qa-head{padding:10px 12px 10px 14px;color:var(--accent);cursor:grab;user-select:none;touch-action:none;border-bottom:1px solid var(--line);background:linear-gradient(180deg,var(--side-2),var(--side));flex-shrink:0}
.moon-ask.dragging .qa-head{cursor:grabbing}
.standalone .qa-head{cursor:default;border-bottom:1px solid var(--line)}
.qa-orb{flex-shrink:0}
.qa-title{flex:1;min-width:0;display:flex;flex-direction:column;gap:1px}
.qa-title strong{font-size:14px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.qa-title small{font-size:10px;color:var(--muted);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.qa-ico{width:28px;height:28px;border-radius:8px;display:inline-flex;align-items:center;justify-content:center;color:var(--muted);flex-shrink:0;transition:all 140ms}
.qa-ico:hover{background:var(--field);color:var(--text)}
.qa-ico.close:hover{background:#e5484d;color:#fff}
.usage-toggle{display:flex;align-items:center;gap:7px;width:100%;padding:7px 14px;border-bottom:1px solid var(--line);background:color-mix(in srgb,var(--field) 55%,transparent);color:var(--muted);font-size:11.5px;text-align:left;flex-shrink:0}
.usage-toggle:hover{background:var(--field);color:var(--text)}
.usage-toggle svg{flex-shrink:0;transition:transform 160ms}
.usage-toggle svg.open{transform:rotate(180deg)}
.usage-toggle b{color:var(--text);font-size:11.5px;flex-shrink:0}
.usage-toggle span{flex:1;min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;color:var(--muted)}
.usage-toggle small{font-size:10px;color:var(--faint);flex-shrink:0}
.usage{margin:0;padding:10px 14px;background:linear-gradient(125deg,var(--accent-soft),var(--mint-soft));border-bottom:1px solid var(--line);flex-shrink:0;max-height:160px;overflow-y:auto}
.provider span{color:var(--muted);overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.metrics{margin:5px 0;align-items:flex-start}
.metrics>div{flex:1;min-width:0}
.metrics b{font-size:16px;font-variant-numeric:tabular-nums}
.metrics button{margin-left:7px;color:var(--mint)}
.metrics .spin{animation:spin 1s linear infinite}
small,.by{display:block;font-size:11px;color:var(--muted)}
main{flex:1;min-height:0;overflow:auto;padding:12px 16px;user-select:text}
.welcome{display:grid;justify-items:center;text-align:center;align-content:center;gap:6px;min-height:100%;padding:10px 12%;color:var(--muted)}
.welcome b{font-size:16px;color:var(--text)}
.welcome svg,.status{color:var(--accent)}
article{margin:7px 0;padding:10px 12px;overflow-wrap:anywhere;border-radius:12px;background:var(--card);line-height:1.75}
.user{background:var(--accent-soft);margin-left:26px}
.by{display:flex;justify-content:space-between;margin-bottom:4px}
article img{display:block;max-height:160px;max-width:100%}
footer{border-top:1px solid var(--line);padding:10px 14px 12px;display:grid;gap:8px;flex-shrink:0}
.photo img{width:60px;height:52px;object-fit:contain;background:white;border-radius:7px}
.photo label{font-size:12px;cursor:pointer}
.photo>div{flex:1;min-width:0}
textarea{resize:vertical;min-height:46px;height:auto;max-height:34vh;padding:9px 11px;background:var(--field);border:1px solid var(--line-strong);border-radius:11px;color:var(--text);font:inherit;user-select:text}
textarea:focus{outline:1px solid var(--accent)}
.qa-mini{display:flex;align-items:center;gap:8px;padding:8px 12px;flex-shrink:0}
.qa-mini-input{flex:1;min-width:0;height:38px;padding:0 12px;background:var(--field);border:1px solid var(--line-strong);border-radius:10px;color:var(--text);font:inherit}
.qa-mini-input:focus{outline:1px solid var(--accent)}
.actions span{flex:1}
.error{color:var(--pink);font-size:12px;max-height:68px;overflow:auto;overflow-wrap:anywhere;user-select:text}
.stop{color:var(--pink);border-color:color-mix(in srgb,var(--pink) 35%,var(--line))}
.qa-resize{position:absolute;right:0;bottom:0;width:20px;height:20px;cursor:nwse-resize;z-index:5;opacity:.6;background:linear-gradient(135deg,transparent 46%,var(--accent) 46%,var(--accent) 54%,transparent 54%,transparent 66%,var(--accent) 66%,var(--accent) 74%,transparent 74%);border-bottom-right-radius:20px}
.qa-resize:hover{opacity:1}
@keyframes spin{to{transform:rotate(360deg)}}
@media(max-height:550px){.qa-head{padding:6px 10px}footer{padding:7px 10px}textarea{min-height:44px}.metrics{margin:0}.usage>small{display:none}}
</style>
