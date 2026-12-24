<template>
  <div class="ps-wrap">
    <h3 class="ps-h">桌宠工作室</h3>
    <p class="ps-p">桌面陪伴形象的皮肤、外观、专注养成、台词与皮肤包：偏好即时保存，养成与专注计数由宿主维护，面板只读回显。</p>

    <!-- 全局错误提示（aria-live） -->
    <p v-if="error" class="ps-error" role="alert" aria-live="assertive">{{ error }}</p>

    <!-- ① 实时预览 -->
    <section class="ps-card" data-testid="pet-preview">
      <div class="ps-card-head">
        <h4 class="ps-card-title">实时预览</h4>
        <button type="button" class="ps-btn ghost" :disabled="busy" :aria-busy="busy" @click="syncHostState">同步宿主当前态</button>
      </div>
      <div class="ps-stage" :style="{ opacity: form.opacity }">
        <div class="ps-pet" :class="{ anim: form.animations }" :style="{ transform: 'scale(' + form.scale + ')' }" role="img" aria-label="桌宠实时预览">
          <img class="pf-whale" :src="stageImage" alt="鲸鱼娘·当前皮肤" />
        </div>
      </div>
    </section>

    <!-- ② 皮肤 -->
    <section class="ps-card" data-testid="pet-skin">
      <h4 class="ps-card-title">皮肤</h4>
      <div class="ps-skin-grid" role="radiogroup" aria-label="皮肤选择">
        <button
          v-for="s in SKINS" :key="s.id" type="button" role="radio"
          :aria-checked="form.skin === s.id" class="ps-skin-card" :class="{ on: form.skin === s.id }"
          @click="selectSkin(s.id)"
        >
          <span class="ps-skin-thumb"><img :src="thumbOf(s.id)" :alt="s.label" /></span>
          <span class="ps-skin-name">{{ s.label }}</span>
          <span class="ps-skin-meta"><span class="ps-skin-badge" :data-kind="s.kind">{{ KIND_LABELS[s.kind] }}</span></span>
          <span class="ps-skin-desc">{{ s.desc }}</span>
        </button>
      </div>
      <p class="ps-tip">原版蓝鲸移植自上游 1190fasheqi/dafeiyu-pet；深海蓝等 8 色独立插画来自 dsh-pet-indesktop（BSD-3-Clause）；三套 jyn 女仆鲸鱼娘与狗尾巴草帧动画为 stushansusu MIT 授权素材。</p>
    </section>

    <!-- ③ 外观 -->
    <section class="ps-card" data-testid="pet-appearance">
      <h4 class="ps-card-title">外观</h4>
      <div class="ps-row">
        <div class="ps-text"><b>缩放</b><small>三档对齐 dafeiyu-pet：小 ≈187px / 中 ≈238px / 大 ≈306px；滑块范围 0.60–1.60</small></div>
        <div class="ps-range-col">
          <div class="ps-seg">
            <button v-for="t in SCALE_TIERS" :key="t[0]" type="button" class="ps-seg-btn" :class="{ on: Number(form.scale) === t[0] }" @click="commitPatch({ scale: t[0] })">{{ t[1] }}</button>
          </div>
          <input type="range" min="0.6" max="1.6" step="0.05" :value="form.scale" aria-label="桌宠缩放" :aria-valuetext="form.scale.toFixed(2)" @input="commitPatch({ scale: clampScale(Number($event.target.value)) })" />
          <span class="ps-num">×{{ Number(form.scale).toFixed(2) }}</span>
        </div>
      </div>
      <div class="ps-row">
        <div class="ps-text"><b>不透明度</b><small>范围 0.30–1.00，步进 0.05</small></div>
        <div class="ps-range-col">
          <input type="range" min="0.3" max="1.0" step="0.05" :value="form.opacity" aria-label="桌宠不透明度" :aria-valuetext="Math.round(form.opacity * 100) + '%'" @input="commitPatch({ opacity: clampOpacity(Number($event.target.value)) })" />
          <span class="ps-num">{{ Math.round(form.opacity * 100) }}%</span>
        </div>
      </div>
      <div class="ps-row">
        <div class="ps-text"><b>窗口置顶</b><small>开启后桌宠保持在普通窗口之上</small></div>
        <label class="ps-switch">
          <input type="checkbox" :checked="form.alwaysOnTop" aria-label="窗口置顶" @change="commitPatch({ alwaysOnTop: $event.target.checked })" />
          <span class="ps-track"><i></i></span>
        </label>
      </div>
      <div class="ps-row">
        <div class="ps-text"><b>桌宠动画</b><small>仅控制桌宠呼吸、悬浮等动作，不影响全局界面动效</small></div>
        <label class="ps-switch">
          <input type="checkbox" :checked="form.animations" aria-label="桌宠动画" @change="commitPatch({ animations: $event.target.checked })" />
          <span class="ps-track"><i></i></span>
        </label>
      </div>
      <div class="ps-row col">
        <div class="ps-text"><b>活动模式</b><small>自由散步：桌面闲逛；跟随鼠标：追随指针；原地待着：停在原位不动</small></div>
        <div class="ps-seg" role="radiogroup" aria-label="活动模式">
          <button v-for="m in WHALE_MODES" :key="m[0]" type="button" role="radio" :aria-checked="form.whaleMode === m[0]" class="ps-seg-btn" :class="{ on: form.whaleMode === m[0] }" @click="selectWhaleMode(m[0])">{{ m[1] }}</button>
        </div>
      </div>
      <div class="ps-row">
        <div class="ps-text"><b>硬件状态提醒</b><small>CPU / 内存 / GPU 温度过高时，鲸鱼娘提醒</small></div>
        <label class="ps-switch">
          <input type="checkbox" :checked="form.sysMonitor" aria-label="硬件状态提醒" @change="commitPatch({ sysMonitor: $event.target.checked })" />
          <span class="ps-track"><i></i></span>
        </label>
      </div>
      <div class="ps-row">
        <div class="ps-text"><b>天气城市</b><small>用于天气查询（wttr.in），≤ 24 字</small></div>
        <div class="ps-city">
          <input type="text" v-model="cityDraft" :maxlength="24" placeholder="哈尔滨" aria-label="天气城市" @blur="commitCity" @keyup.enter="commitCity" />
        </div>
      </div>
    </section>

    <!-- ④ 专注番茄钟 -->
    <section class="ps-card" data-testid="pet-focus">
      <h4 class="ps-card-title">专注番茄钟</h4>
      <div class="ps-row">
        <div class="ps-text"><b>专注时长</b><small>5–120 分钟</small></div>
        <div class="ps-stepper">
          <button type="button" class="ps-icon-btn" aria-label="减少 5 分钟" @click="focusMinutes = clampFocus(focusMinutes - 5)">−</button>
          <input type="number" min="5" max="120" v-model.number="focusMinutes" aria-label="专注时长（分钟）" />
          <button type="button" class="ps-icon-btn" aria-label="增加 5 分钟" @click="focusMinutes = clampFocus(focusMinutes + 5)">+</button>
          <span>分钟</span>
        </div>
      </div>
      <div class="ps-row">
        <div class="ps-text"><b>计入学习时长</b><small>完成一轮专注后累计到本机学习统计</small></div>
        <label class="ps-switch">
          <input type="checkbox" :checked="countToStudy" aria-label="计入学习时长" @change="countToStudy = $event.target.checked" />
          <span class="ps-track"><i></i></span>
        </label>
      </div>
      <div class="ps-row">
        <div class="ps-text">
          <b>当前状态</b>
          <small :aria-live="focus.running ? 'polite' : 'off'">{{ focus.running ? '专注中' : '未开始' }} · 剩余 {{ remainText }}</small>
        </div>
        <div class="ps-btn-row">
          <button v-if="!focus.running" type="button" class="ps-btn" :disabled="!!actionBusy" :aria-busy="!!actionBusy" @click="startFocus">开始</button>
          <button v-else type="button" class="ps-btn ghost" :disabled="!!actionBusy" :aria-busy="!!actionBusy" @click="stopFocus">停止</button>
        </div>
      </div>
    </section>

    <!-- ⑤ 养成面板 -->
    <section class="ps-card" data-testid="pet-growth">
      <h4 class="ps-card-title">养成状态</h4>
      <div class="ps-growth-grid">
        <div v-for="g in GROWTH_ROWS" :key="g[0]" class="ps-growth">
          <div class="ps-growth-label"><b>{{ g[1] }}</b><span>{{ Math.round(growth[g[0]] || 0) }}</span></div>
          <div class="ps-bar" role="progressbar" :aria-valuenow="Math.round(growth[g[0]] || 0)" aria-valuemin="0" aria-valuemax="100" :aria-label="g[1]">
            <i :style="{ width: Math.min(100, Math.max(0, growth[g[0]] || 0)) + '%' }"></i>
          </div>
        </div>
      </div>
      <p class="ps-tip">今日已喂 {{ growth.fedToday || 0 }} 次 · 累计喂养 {{ growth.fedTotal || 0 }} 次</p>
      <div class="ps-btn-row">
        <button type="button" class="ps-btn" :disabled="!!actionBusy" :aria-busy="!!actionBusy" @click="feedPet">喂饭</button>
        <button type="button" class="ps-btn ghost" :disabled="!!actionBusy" :aria-busy="!!actionBusy" @click="petHead">摸头</button>
        <button type="button" class="ps-btn ghost" :disabled="!!actionBusy" :aria-busy="!!actionBusy" @click="sleepPet">哄睡</button>
      </div>
    </section>

    <!-- ⑥ 台词编辑 -->
    <section class="ps-card" data-testid="pet-lines">
      <h4 class="ps-card-title">学习寄语</h4>
      <div class="ps-row">
        <div class="ps-text"><b>启用自定义台词</b><small>关闭后回退内置台词库</small></div>
        <label class="ps-switch">
          <input type="checkbox" :checked="linesDraft.enabled" aria-label="启用自定义台词" @change="linesDraft.enabled = $event.target.checked" />
          <span class="ps-track"><i></i></span>
        </label>
      </div>
      <div class="ps-row">
        <div class="ps-text"><b>抽取方式</b><small>shuffle：队列不重复；random：随机抽取</small></div>
        <div class="ps-seg" role="radiogroup" aria-label="台词抽取方式">
          <button type="button" role="radio" :aria-checked="linesDraft.mode === 'shuffle'" class="ps-seg-btn" :class="{ on: linesDraft.mode === 'shuffle' }" @click="linesDraft.mode = 'shuffle'">shuffle</button>
          <button type="button" role="radio" :aria-checked="linesDraft.mode === 'random'" class="ps-seg-btn" :class="{ on: linesDraft.mode === 'random' }" @click="linesDraft.mode = 'random'">random</button>
        </div>
      </div>
      <div class="ps-tabs" role="tablist" aria-label="台词场景">
        <button v-for="sc in SCENES" :key="sc[0]" type="button" role="tab" :aria-selected="activeScene === sc[0]" class="ps-tab" :class="{ on: activeScene === sc[0] }" @click="activeScene = sc[0]">{{ sc[1] }}</button>
      </div>
      <div role="tabpanel" class="ps-tabpanel" :aria-label="activeSceneLabel + '台词'">
        <ul class="ps-line-list">
          <li v-for="(ln, i) in sceneLines()" :key="i" class="ps-line">
            <span class="ps-line-text">{{ ln }}</span>
            <span class="ps-item-order">
              <button type="button" class="ps-icon-btn" aria-label="上移台词" :disabled="i === 0" @click="moveLine(i, -1)">↑</button>
              <button type="button" class="ps-icon-btn" aria-label="下移台词" :disabled="i === sceneLines().length - 1" @click="moveLine(i, 1)">↓</button>
              <button type="button" class="ps-icon-btn danger" aria-label="删除台词" @click="removeLine(i)">✕</button>
            </span>
          </li>
          <li v-if="!sceneLines().length" class="ps-line empty">该场景暂无自定义台词，将使用内置寄语</li>
        </ul>
        <div class="ps-line-add">
          <input type="text" v-model="newLine" :maxlength="30" :aria-label="'新增' + activeSceneLabel + '台词'" placeholder="输入一句寄语，≤ 30 字" @keyup.enter="addLine" />
          <button type="button" class="ps-btn" :disabled="!newLine.trim()" @click="addLine">添加</button>
          <span class="ps-num">{{ newLine.length }}/30</span>
        </div>
      </div>
      <small v-if="lineError" class="ps-error" role="alert" aria-live="assertive">{{ lineError }}</small>
      <small v-if="lineTest" class="ps-tip" role="status" aria-live="polite">试玩：{{ lineTest }}</small>
      <div class="ps-btn-row">
        <button type="button" class="ps-btn" :disabled="!!actionBusy" :aria-busy="!!actionBusy" @click="saveLines">保存台词</button>
        <button type="button" class="ps-btn ghost" @click="resetLines">恢复默认台词</button>
        <button type="button" class="ps-btn ghost" @click="testLine">试玩当前场景</button>
      </div>
    </section>

    <!-- ⑦ 皮肤包 -->
    <section class="ps-card" data-testid="pet-packs">
      <div class="ps-card-head">
        <h4 class="ps-card-title">皮肤包</h4>
        <button type="button" class="ps-btn" :disabled="busy" :aria-busy="busy" @click="packFile && packFile.click()">导入 .zip 皮肤包</button>
      </div>
      <p class="ps-tip">仅支持本地导入，无在线商店；导入内容不联网上传。</p>
      <ul class="ps-pack-list">
        <li v-for="pk in packs" :key="pk.id" class="ps-pack">
          <div class="ps-pack-main">
            <b>{{ pk.name }}</b>
            <small>{{ pk.builtin ? '内置' : '本地导入' }} · {{ pk.author || '未知作者' }} · v{{ pk.version || '1.0.0' }}</small>
          </div>
          <span class="ps-item-order">
            <button v-if="!pk.builtin" type="button" class="ps-icon-btn" aria-label="'预览 ' + pk.name" @click="previewPack(pk.id)">◉</button>
            <button v-if="form.pack === pk.id" type="button" class="ps-tag on">已启用</button>
            <button v-else type="button" class="ps-btn ghost sm" @click="enablePack(pk.id)">启用</button>
            <button v-if="!pk.builtin" type="button" class="ps-icon-btn danger" aria-label="'卸载 ' + pk.name" @click="removePack(pk.id)">✕</button>
          </span>
        </li>
      </ul>
      <small v-if="packError" class="ps-error" role="alert" aria-live="assertive">{{ packError }}</small>
      <input ref="packFile" type="file" accept=".zip" class="ps-hidden" @change="importPack" />
    </section>

    <!-- ⑧ 行为 -->
    <section class="ps-card" data-testid="pet-behavior">
      <h4 class="ps-card-title">行为与省电</h4>
      <div class="ps-row">
        <div class="ps-text"><b>全屏自动隐藏</b><small>前台处于全屏应用时自动隐藏桌宠，退出后恢复位置</small></div>
        <label class="ps-switch">
          <input type="checkbox" :checked="form.autoHide" aria-label="全屏自动隐藏" @change="commitPatch({ autoHide: $event.target.checked })" />
          <span class="ps-track"><i></i></span>
        </label>
      </div>
      <div class="ps-row">
        <div class="ps-text"><b>鼠标穿透</b><small>开启后点击穿透桌宠窗口，不拦截桌面上的鼠标操作</small></div>
        <label class="ps-switch">
          <input type="checkbox" :checked="form.passThrough" aria-label="鼠标穿透" @change="commitPatch({ passThrough: $event.target.checked })" />
          <span class="ps-track"><i></i></span>
        </label>
      </div>
      <div class="ps-row">
        <div class="ps-text"><b>开机自启</b><small>登录 Windows 时随系统自动启动桌宠</small></div>
        <label class="ps-switch">
          <input type="checkbox" :checked="form.autoStart" aria-label="开机自启" @change="commitPatch({ autoStart: $event.target.checked })" />
          <span class="ps-track"><i></i></span>
        </label>
      </div>
      <div class="ps-row col">
        <div class="ps-text"><b>省电模式</b><small>auto：电池供电时自动降帧；on：常开降帧；off：不降帧</small></div>
        <div class="ps-seg" role="radiogroup" aria-label="省电模式">
          <button type="button" role="radio" :aria-checked="form.powerSave === 'auto'" class="ps-seg-btn" :class="{ on: form.powerSave === 'auto' }" @click="commitPatch({ powerSave: 'auto' })">自动</button>
          <button type="button" role="radio" :aria-checked="form.powerSave === 'on'" class="ps-seg-btn" :class="{ on: form.powerSave === 'on' }" @click="commitPatch({ powerSave: 'on' })">常开</button>
          <button type="button" role="radio" :aria-checked="form.powerSave === 'off'" class="ps-seg-btn" :class="{ on: form.powerSave === 'off' }" @click="commitPatch({ powerSave: 'off' })">关闭</button>
        </div>
      </div>
      <p class="ps-tip">久坐提醒复用学习检测分区的阈值与开关，不在此处另立选项。</p>
    </section>

    <!-- ⑨ 试玩区 -->
    <section class="ps-card" data-testid="pet-play">
      <h4 class="ps-card-title">动作试玩</h4>
      <p class="ps-tip">仅触发一次性动作与状态演示，不写入偏好设置。</p>
      <div class="ps-btn-row wrap">
        <button v-for="a in PLAY_ACTIONS" :key="a[0]" type="button" class="ps-btn ghost" :disabled="!!actionBusy" :aria-busy="!!actionBusy" @click="playAction(a[0])">{{ a[1] }}</button>
      </div>
      <small v-if="playState" class="ps-tip" role="status" aria-live="polite">当前状态：{{ playState }}</small>
    </section>

    <!-- ⑩ 恢复默认 -->
    <section class="ps-card" data-testid="pet-reset">
      <h4 class="ps-card-title">恢复默认</h4>
      <p class="ps-tip">重置外观与偏好为默认值；不会清空养成累计。</p>
      <div class="ps-btn-row">
        <button type="button" class="ps-btn danger" :disabled="!!actionBusy" :aria-busy="!!actionBusy" :class="{ confirm: confirmReset }" @click="resetDefaults">
          {{ confirmReset ? '再次点击确认重置' : '恢复默认外观与偏好' }}
        </button>
      </div>
    </section>
  </div>
</template>

<script setup>
import { ref, reactive, computed, watch, onMounted, onBeforeUnmount } from 'vue'
import {
  state, savePetSettings, normalizePet,
  petResetPetDefaults, petGetState, petAction, petFeed, petSleep,
  petFocus, petListPacks, petImportPack, petRemovePack, petSetPack,
  petGetPackPreview, petGetLines, petSetLines, petTriggerLine
} from '../store.js'
import { onHostEvent } from '../lib/bridge.js'
import skinOriginal from '../assets/skin-original-front.png'

// V11.10.0：13 套真实皮肤。缩略图由素材 agent 写入 src/assets/skin-<id>-front.png；
// 用 import.meta.glob 收集已就位的文件，缺失时回退原版蓝鲸封面，避免构建期硬引用失败。
const skinThumbFiles = import.meta.glob('../assets/skin-*-front.png', { eager: true, query: '?url', import: 'default' })
function thumbOf(id) {
  return skinThumbFiles['../assets/skin-' + id + '-front.png'] || skinOriginal
}

const KIND_LABELS = { triple: '三视图', single: '单图', frames: '帧动画' }
const SKINS = [
  { id: 'original', label: '原版蓝鲸', kind: 'triple', desc: '上游 dafeiyu-pet 原画正 / 侧 / 背三视图，默认形象。' },
  { id: 'deepsea', label: '深海蓝', kind: 'single', desc: 'dsh-pet-indesktop 深海蓝独立插画。' },
  { id: 'sakura', label: '樱花粉', kind: 'single', desc: 'dsh-pet-indesktop 樱花粉真实素材。' },
  { id: 'mint', label: '薄荷绿', kind: 'single', desc: 'dsh-pet-indesktop 薄荷绿真实素材。' },
  { id: 'twilight', label: '暮光紫', kind: 'single', desc: 'dsh-pet-indesktop 暮光紫独立插画。' },
  { id: 'caramel', label: '焦糖金', kind: 'single', desc: 'dsh-pet-indesktop 焦糖金独立插画；旧 amber 存档自动迁移至此。' },
  { id: 'silver', label: '雪白银', kind: 'single', desc: 'dsh-pet-indesktop 雪白银独立插画。' },
  { id: 'ink', label: '墨黑', kind: 'single', desc: 'dsh-pet-indesktop 墨黑独立插画。' },
  { id: 'ember', label: '余烬红', kind: 'single', desc: 'dsh-pet-indesktop 余烬红独立插画。' },
  { id: 'jyn-anyejinjin', label: '女仆·暗夜鎏金', kind: 'single', desc: 'jyn 女仆鲸鱼娘系列 · 暗夜鎏金。' },
  { id: 'jyn-lanhainishang', label: '女仆·蓝海霓裳', kind: 'single', desc: 'jyn 女仆鲸鱼娘系列 · 蓝海霓裳。' },
  { id: 'jyn-bingjing', label: '女仆·冰晶公主', kind: 'single', desc: 'jyn 女仆鲸鱼娘系列 · 冰晶公主。' },
  { id: 'foxtail', label: '狗尾巴草·帧动画', kind: 'frames', desc: '13 轨序列帧动画封面，运行时按状态播放图集。' }
]
const SKIN_IDS = SKINS.map(s => s.id)
const SKIN_MAP = Object.fromEntries(SKINS.map(s => [s.id, thumbOf(s.id)]))
const WHALE_MODES = [['wander', '自由散步'], ['follow', '跟随鼠标'], ['still', '原地待着']]
const SCALE_TIERS = [[0.9, '小'], [1.15, '中'], [1.5, '大']]
const GROWTH_ROWS = [['mood', '心情'], ['energy', '精力'], ['fullness', '饱腹'], ['intimacy', '亲密度']]
const SCENES = [['click', '点击'], ['feed', '喂饭'], ['idle', '待机'], ['focus', '专注'], ['sleep', '睡觉'], ['wake', '叫醒'], ['sit', '久坐']]
const SCENE_IDS = SCENES.map(s => s[0])
const PLAY_ACTIONS = [
  ['happy', '摸头开心'], ['eat', '喂饭'], ['sleep', '睡觉'], ['wake', '叫醒'],
  ['focus', '专注'], ['celebrate', '庆祝'], ['dizzy', '转圈'], ['idle', '回空闲']
]

const form = reactive({
  skin: 'original', whaleMode: 'wander', sysMonitor: true, weatherCity: '哈尔滨',
  scale: 1.0, opacity: 1.0, alwaysOnTop: true, animations: true,
  passThrough: false, autoStart: false,
  lines: { enabled: true, mode: 'shuffle', custom: { click: [], feed: [], idle: [], focus: [], sleep: [], wake: [], sit: [] } },
  scripts: { enabled: true, theater: true }, pack: '', autoHide: true, powerSave: 'auto'
})

const linesDraft = reactive({ enabled: true, mode: 'shuffle', custom: { click: [], feed: [], idle: [], focus: [], sleep: [], wake: [], sit: [] } })

const error = ref('')
const lineError = ref('')
const packError = ref('')
const busy = ref(false)
const actionBusy = ref('')
const packPreviewUrl = ref('')
const cityDraft = ref('哈尔滨')
const newLine = ref('')
const activeScene = ref('idle')
const lineTest = ref('')
const playState = ref('')
const focusMinutes = ref(25)
const countToStudy = ref(false)
const confirmReset = ref(false)
const packFile = ref(null)

const runtime = computed(() => state.petRuntime || {})
const growth = computed(() => runtime.value.growth || {})
const focus = computed(() => runtime.value.focus || { minutes: 25, running: false, remainSec: 0, countToStudy: false })
const packs = computed(() => state.petPacks || [])
const stageImage = computed(() => packPreviewUrl.value || SKIN_MAP[form.skin] || skinOriginal)

const activeSceneLabel = computed(() => (SCENES.find(s => s[0] === activeScene.value) || [])[1] || '')

const remainText = computed(() => {
  const sec = Number(focus.value.remainSec) || 0
  const m = Math.floor(sec / 60), s = sec % 60
  return m + ':' + String(s).padStart(2, '0')
})

function clampScale(v) { return Math.round(Math.min(1.6, Math.max(0.6, Number(v) || 1.0)) * 20) / 20 }
function clampOpacity(v) { return Math.round(Math.min(1.0, Math.max(0.3, Number(v) || 1.0)) * 20) / 20 }
function clampFocus(v) { const n = Math.round(Number(v)); return Number.isFinite(n) ? Math.max(5, Math.min(120, n)) : 25 }

function syncFromStore() {
  const p = normalizePet(state.settings && state.settings.pet)
  form.skin = SKIN_IDS.includes(p.skin) ? p.skin : 'original'
  form.whaleMode = p.whaleMode
  form.sysMonitor = p.sysMonitor
  form.weatherCity = p.weatherCity
  cityDraft.value = p.weatherCity
  form.scale = p.scale
  form.opacity = p.opacity
  form.alwaysOnTop = p.alwaysOnTop
  form.animations = p.animations
  form.passThrough = p.passThrough
  form.autoStart = p.autoStart
  form.pack = p.pack
  form.autoHide = p.autoHide
  form.powerSave = p.powerSave
  form.scripts = { ...p.scripts }
  form.lines = { enabled: p.lines.enabled, mode: p.lines.mode, custom: cloneCustom(p.lines.custom) }
  linesDraft.enabled = p.lines.enabled
  linesDraft.mode = p.lines.mode
  linesDraft.custom = cloneCustom(p.lines.custom)
  if (focus.value.countToStudy != null) countToStudy.value = !!focus.value.countToStudy
}
function cloneCustom(c) {
  const out = {}
  for (const sc of SCENE_IDS) out[sc] = Array.isArray(c && c[sc]) ? [...c[sc]] : []
  return out
}

async function commitPatch(patch) {
  const prev = {}
  for (const k of Object.keys(patch)) { prev[k] = form[k]; form[k] = patch[k] }
  error.value = ''
  try {
    const res = await savePetSettings(patch)
    if (res && res.ok === false) throw new Error(res.error || '保存失败')
  } catch (e) {
    for (const k of Object.keys(prev)) form[k] = prev[k]
    error.value = '保存失败：' + ((e && e.message) || e)
  }
}

function selectSkin(id) {
  if (!SKIN_IDS.includes(id)) return
  packPreviewUrl.value = ''
  commitPatch({ skin: id })
}
function selectWhaleMode(mode) { commitPatch({ whaleMode: mode, roam: mode !== 'still' }) }
function commitCity() {
  const t = (cityDraft.value || '').trim().slice(0, 24)
  const city = t || '哈尔滨'
  cityDraft.value = city
  if (city !== form.weatherCity) commitPatch({ weatherCity: city })
}

// 试玩/动作通用
async function runAction(fn, key) {
  actionBusy.value = key || 'act'
  error.value = ''
  try {
    const res = await fn()
    if (res && res.ok === false) throw new Error(res.error || '操作失败')
    if (res && res.state) playState.value = res.state
  } catch (e) { error.value = '操作失败：' + ((e && e.message) || e) }
  finally { actionBusy.value = '' }
}
function feedPet() { return runAction(petFeed, 'feed') }
function petHead() { return runAction(() => petAction('happy'), 'pet') }
function sleepPet() { return runAction(petSleep, 'sleep') }
function playAction(a) {
  if (a === 'eat') return feedPet()
  if (a === 'sleep') return sleepPet()
  return runAction(() => petAction(a), 'play-' + a)
}

// 番茄钟
async function startFocus() {
  const mins = clampFocus(focusMinutes.value)
  focusMinutes.value = mins
  await runAction(() => petFocus('start', mins, countToStudy.value), 'focus')
}
async function stopFocus() { await runAction(() => petFocus('stop'), 'focus') }

// 台词
function sceneLines() { return linesDraft.custom[activeScene.value] || [] }
function addLine() {
  const t = newLine.value.trim()
  if (!t) return
  if (t.length > 30) { lineError.value = '每条台词不超过 30 字'; return }
  if (sceneLines().length >= 30) { lineError.value = '当前场景最多 30 条台词'; return }
  linesDraft.custom[activeScene.value].push(t)
  newLine.value = ''; lineError.value = ''
}
function removeLine(i) { linesDraft.custom[activeScene.value].splice(i, 1) }
function moveLine(i, dir) {
  const arr = linesDraft.custom[activeScene.value]; const j = i + dir
  if (j < 0 || j >= arr.length) return
  [arr[i], arr[j]] = [arr[j], arr[i]]
}
async function saveLines() {
  for (const sc of SCENE_IDS) {
    const arr = linesDraft.custom[sc] || []
    if (arr.some(x => !x || x.length > 30)) { lineError.value = '存在空台词或超长台词（≤30 字）'; return }
  }
  actionBusy.value = 'lines'
  try {
    const res = await petSetLines({ lines: { enabled: linesDraft.enabled, mode: linesDraft.mode, custom: linesDraft.custom } })
    if (res && res.ok === false) { lineError.value = res.error || '台词保存失败'; return }
    lineError.value = ''
    Object.assign(form.lines, { enabled: linesDraft.enabled, mode: linesDraft.mode, custom: cloneCustom(linesDraft.custom) })
  } finally { actionBusy.value = '' }
}
function resetLines() {
  for (const sc of SCENE_IDS) linesDraft.custom[sc] = []
  linesDraft.mode = 'shuffle'; linesDraft.enabled = true; lineError.value = ''
}
async function testLine() {
  const res = await petTriggerLine(activeScene.value)
  if (res && res.ok) lineTest.value = res.text || '（暂无可用台词）'
}

// 皮肤包
async function refreshPacks() { await petListPacks() }
function readAsDataURL(file) {
  return new Promise((resolve, reject) => {
    const fr = new FileReader()
    fr.onload = () => resolve(fr.result)
    fr.onerror = () => reject(fr.error)
    fr.readAsDataURL(file)
  })
}
async function importPack(e) {
  const file = e.target.files && e.target.files[0]
  e.target.value = ''
  if (!file) return
  if (!/\.zip$/i.test(file.name)) { packError.value = '仅支持 .zip 皮肤包'; return }
  packError.value = ''; busy.value = true
  try {
    const dataUrl = await readAsDataURL(file)
    const res = await petImportPack({ name: file.name, dataBase64: dataUrl })
    if (res && res.ok) { packError.value = ''; await refreshPacks() }
    else packError.value = (res && res.error) || '导入失败'
  } catch (ex) { packError.value = '导入失败：' + ((ex && ex.message) || ex) }
  finally { busy.value = false }
}
async function enablePack(id) {
  const res = await petSetPack(id)
  if (res && res.ok) { form.pack = id; packPreviewUrl.value = ''; packError.value = '' }
  else packError.value = (res && res.error) || '启用失败'
}
async function removePack(id) {
  const res = await petRemovePack(id)
  if (res && res.ok) { packError.value = ''; await refreshPacks() }
  else packError.value = (res && res.error) || '卸载失败'
}
async function previewPack(id) {
  const res = await petGetPackPreview(id)
  if (res && res.ok && res.dataUrl) packPreviewUrl.value = res.dataUrl
}

// 同步宿主态 / 重置
async function syncHostState() {
  busy.value = true
  try { await petGetState() } catch (e) { /* 未就绪降级 CSS 模拟 */ }
  finally { busy.value = false }
}
async function resetDefaults() {
  if (!confirmReset.value) { confirmReset.value = true; return }
  actionBusy.value = 'reset'
  try {
    const res = await petResetPetDefaults()
    if (res && res.ok) { confirmReset.value = false; packPreviewUrl.value = ''; syncFromStore(); resetLines() }
    else error.value = (res && res.error) || '恢复默认失败'
  } finally { actionBusy.value = '' }
}

let offEvent = null
onMounted(async () => {
  syncFromStore()
  offEvent = onHostEvent((evt) => {
    if (evt.event === 'petSettings') syncFromStore()
  })
  busy.value = true
  try {
    await Promise.all([safe(petGetState), safe(petListPacks), safe(petGetLines)]).then(([, , ls]) => {
      if (ls && ls.ok && ls.lines) {
        linesDraft.enabled = ls.lines.enabled !== false
        linesDraft.mode = ['shuffle', 'random'].includes(ls.lines.mode) ? ls.lines.mode : 'shuffle'
        linesDraft.custom = cloneCustom(ls.lines.custom)
      }
    })
  } catch (e) { /* 预览态降级 */ }
  finally { busy.value = false }
})
onBeforeUnmount(() => { if (offEvent) offEvent() })

watch(() => state.settings.pet, syncFromStore, { deep: true })

function safe(p) { return Promise.resolve(p()).catch(() => null) }
</script>

<style scoped>
.ps-wrap { display: flex; flex-direction: column; gap: 16px; }
.ps-h { margin: 0; font-size: 15px; color: var(--text); }
.ps-p { margin: 0; font-size: 12.5px; line-height: 1.7; color: var(--muted); }
.ps-card { padding: 16px; border-radius: var(--radius); background: linear-gradient(180deg, rgba(255, 255, 255, .038) 0%, rgba(255, 255, 255, 0) 46%), var(--card); border: 1px solid var(--line); box-shadow: var(--shadow-sm); display: flex; flex-direction: column; gap: 14px; }
.ps-card-head { display: flex; align-items: center; justify-content: space-between; gap: 12px; }
.ps-card-title { margin: 0; font-size: 13px; font-weight: 700; color: var(--text); }
.ps-row { display: flex; align-items: center; justify-content: space-between; gap: 16px; }
.ps-row.col { flex-direction: column; align-items: stretch; gap: 10px; }
.ps-text { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
.ps-text b { font-size: 12.5px; color: var(--text); }
.ps-text small { font-size: 11px; color: var(--muted); line-height: 1.6; }
.ps-range-col { display: flex; align-items: center; gap: 10px; flex: 1; max-width: 320px; }
.ps-range-col input[type='range'] { flex: 1; accent-color: var(--accent); }
.ps-num { font-size: 11.5px; color: var(--muted); min-width: 44px; text-align: right; }

.ps-btn-row { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
.ps-btn-row.wrap { gap: 8px; }
.ps-btn { padding: 7px 14px; border-radius: var(--radius-sm); border: 1px solid var(--line); background: var(--field); color: var(--text); font-size: 12.5px; cursor: pointer; white-space: nowrap; transition: background var(--t-fast) var(--ease), border-color var(--t-fast) var(--ease), box-shadow var(--t-fast) var(--ease); }
.ps-btn:hover:not(:disabled) { background: var(--card-hover); border-color: var(--line-strong); }
.ps-btn.ghost { background: transparent; border-color: transparent; color: var(--muted); }
.ps-btn.ghost:hover:not(:disabled) { background: var(--accent-soft); border-color: transparent; color: var(--text); }
.ps-btn.sm { padding: 5px 10px; font-size: 11.5px; }
.ps-btn.danger { border-color: var(--danger); color: var(--danger); }
.ps-btn.danger.confirm { background: var(--danger); color: #fff; }
.ps-btn:disabled { opacity: .5; cursor: not-allowed; }
.ps-btn:focus-visible, .ps-icon-btn:focus-visible, .ps-seg-btn:focus-visible, .ps-tab:focus-visible, .ps-skin-card:focus-visible { outline: none; box-shadow: 0 0 0 2px var(--bg), 0 0 0 4px var(--accent); }
.ps-icon-btn { width: 26px; height: 26px; border-radius: 8px; border: 1px solid var(--line); background: var(--field); color: var(--text-2); cursor: pointer; font-size: 12px; transition: border-color var(--t-fast) var(--ease), background var(--t-fast) var(--ease), color var(--t-fast) var(--ease); }
.ps-icon-btn:hover:not(:disabled) { border-color: var(--line-strong); background: var(--accent-soft); color: var(--text); }
.ps-icon-btn:disabled { opacity: .4; cursor: not-allowed; }
.ps-icon-btn.danger { color: var(--danger); }
.ps-tip { font-size: 11px; color: var(--muted); line-height: 1.6; }
.ps-error { font-size: 11.5px; color: var(--danger); }
.ps-hidden { display: none; }

/* 开关 */
.ps-switch { position: relative; display: inline-flex; flex-shrink: 0; cursor: pointer; }
.ps-switch input { position: absolute; width: 1px; height: 1px; opacity: 0; clip-path: inset(50%); pointer-events: none; }
.ps-switch input:focus-visible + .ps-track { outline: 2px solid var(--accent); outline-offset: 2px; }
.ps-track { width: 38px; height: 21px; border-radius: 99px; background: var(--line-strong); position: relative; transition: background .15s ease; display: block; }
.ps-track i { position: absolute; left: 2px; top: 2px; width: 17px; height: 17px; border-radius: 50%; background: #fff; transition: transform .15s ease; box-shadow: 0 1px 3px rgba(0,0,0,.25); }
.ps-switch input:checked + .ps-track { background: var(--accent); }
.ps-switch input:checked + .ps-track i { transform: translateX(17px); }

/* 皮肤卡 */
.ps-skin-grid { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 10px; }
.ps-skin-card { display: flex; flex-direction: column; align-items: stretch; gap: 8px; padding: 10px; border-radius: 13px; border: 1px solid var(--line); background: var(--field); color: var(--text); cursor: pointer; text-align: left; transition: border-color var(--t-fast) var(--ease), background var(--t-fast) var(--ease), box-shadow var(--t-fast) var(--ease), transform var(--t-fast) var(--ease); }
.ps-skin-card:hover:not(:disabled) { border-color: var(--line-strong); transform: translateY(-1px); }
.ps-skin-card.on { border-color: var(--accent); background: var(--accent-soft); box-shadow: 0 0 0 2px var(--accent-soft); }
.ps-skin-card.on .ps-skin-name { color: var(--accent); }
.ps-skin-thumb { width: 100%; height: 82px; border-radius: 10px; background: var(--field-2); border: 1px solid var(--line); display: flex; align-items: center; justify-content: center; overflow: hidden; }
.ps-skin-thumb img { width: 100%; height: 100%; object-fit: contain; filter: drop-shadow(0 2px 3px rgba(0,0,0,.25)); }
.ps-skin-name { font-size: 12px; font-weight: 650; text-align: center; }
.ps-skin-meta { display: flex; justify-content: center; }
.ps-skin-badge { font-size: 10px; line-height: 1; color: var(--muted); background: var(--field-2); border: 1px solid var(--line); border-radius: 99px; padding: 3px 8px; }
.ps-skin-card.on .ps-skin-badge { color: var(--accent); border-color: var(--line-strong); }
.ps-skin-desc { font-size: 10px; line-height: 1.5; color: var(--muted); text-align: center; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }

/* 预览舞台 */
.ps-stage { position: relative; display: flex; align-items: center; justify-content: center; gap: 18px; min-height: 150px; border-radius: 13px; background: var(--field-2); border: 1px solid var(--line); padding: 18px; }
.ps-pet { transition: transform .15s ease; }
.ps-pet.anim .pf-whale { animation: ps-bob 3.6s ease-in-out infinite; }
@keyframes ps-bob { 0%, 100% { transform: translateY(0); } 50% { transform: translateY(-4px); } }
.pf-whale { height: 108px; width: auto; object-fit: contain; filter: drop-shadow(0 6px 10px rgba(0,0,0,.28)); }

.ps-item-order { display: flex; gap: 6px; }

/* 养成 */
.ps-growth-grid { display: grid; grid-template-columns: repeat(2, 1fr); gap: 12px; }
.ps-growth-label { display: flex; justify-content: space-between; font-size: 11.5px; color: var(--text-2); margin-bottom: 5px; }
.ps-bar { height: 10px; border-radius: 99px; background: var(--field-2); overflow: hidden; }
.ps-bar i { display: block; height: 100%; border-radius: 99px; background: var(--accent); }

/* 台词 */
.ps-tabs { display: flex; gap: 6px; flex-wrap: wrap; }
.ps-tab { padding: 6px 12px; border-radius: 99px; border: 1px solid var(--line); background: var(--field); color: var(--text-2); font-size: 11.5px; cursor: pointer; transition: border-color var(--t-fast) var(--ease), background var(--t-fast) var(--ease), color var(--t-fast) var(--ease); }
.ps-tab.on { border-color: var(--accent); color: var(--accent); background: var(--accent-soft); }
.ps-tabpanel { display: flex; flex-direction: column; gap: 10px; }
.ps-line-list { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
.ps-line { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 8px 10px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); }
.ps-line.empty { color: var(--muted); font-size: 11.5px; justify-content: center; }
.ps-line-text { flex: 1; min-width: 0; overflow-wrap: anywhere; font-size: 12px; color: var(--text-2); }
.ps-line-add { display: flex; align-items: center; gap: 8px; }
.ps-line-add input { flex: 1; min-width: 0; height: 32px; border-radius: 9px; border: 1px solid var(--line); background: var(--field); color: var(--text); padding: 0 10px; font-size: 12px; }
.ps-line-add input:focus-visible { outline: none; border-color: var(--line-strong); box-shadow: 0 0 0 3px var(--accent-soft); }

/* 皮肤包 */
.ps-pack-list { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
.ps-pack { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 10px 12px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); }
.ps-pack-main { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
.ps-pack-main b { font-size: 12.5px; color: var(--text); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.ps-pack-main small { font-size: 10.5px; color: var(--muted); }
.ps-tag { font-size: 11px; color: var(--mint); background: var(--mint-soft); border-radius: 8px; padding: 4px 10px; border: none; }

.ps-seg { display: flex; gap: 6px; flex-wrap: wrap; }
.ps-seg-btn { padding: 6px 12px; border-radius: 9px; border: 1px solid var(--line); background: var(--field); color: var(--text-2); font-size: 11.5px; cursor: pointer; white-space: nowrap; transition: border-color var(--t-fast) var(--ease), background var(--t-fast) var(--ease), color var(--t-fast) var(--ease); }
.ps-seg-btn:hover:not(:disabled) { border-color: var(--line-strong); }
.ps-seg-btn.on { border-color: var(--accent); color: var(--accent); background: var(--accent-soft); }
.ps-stepper { display: flex; align-items: center; gap: 8px; }
.ps-stepper input { width: 64px; height: 28px; border-radius: 8px; border: 1px solid var(--line); background: var(--field); color: var(--text); text-align: center; }
.ps-stepper input:focus-visible { outline: none; border-color: var(--line-strong); box-shadow: 0 0 0 3px var(--accent-soft); }
.ps-stepper span { font-size: 11.5px; color: var(--muted); }
.ps-city { display: flex; align-items: center; flex: 1; max-width: 320px; }
.ps-city input { flex: 1; height: 32px; border-radius: 9px; border: 1px solid var(--line); background: var(--field); color: var(--text); padding: 0 10px; font-size: 12px; min-width: 0; }
.ps-city input:focus-visible { outline: none; border-color: var(--line-strong); box-shadow: 0 0 0 3px var(--accent-soft); }

@media (max-width: 560px) {
  .ps-row { flex-direction: column; align-items: stretch; }
  .ps-skin-grid { grid-template-columns: repeat(2, 1fr); }
  .ps-growth-grid { grid-template-columns: 1fr; }
  .ps-stage { flex-direction: column; }
  .ps-range-col, .ps-city { max-width: none; }
}
</style>
