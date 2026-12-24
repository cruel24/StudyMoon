<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="open" class="sm-mask" @pointerdown.self="close">
        <div class="sm-panel card">
          <header class="sm-head">
            <div class="sm-title"><span class="sm-title-ico"><Settings :size="16" /></span><div><h2>设置</h2><p>StudyMoon V12.1.0 · 星月学习工作台</p></div></div>
            <button class="icon-btn" title="关闭 (Esc)" @click="close"><X :size="17" /></button>
          </header>
          <div class="sm-main">
            <nav class="sm-nav">
              <button v-for="t in TABS" :key="t.id" class="sm-tab" :class="{ active: tab === t.id }" @click="tab = t.id">
                <component :is="t.icon" :size="15" /><span>{{ t.label }}</span>
              </button>
              <div class="sm-nav-foot">
                <span class="dot ok"></span>
                <span>本地数据 · 离线可用</span>
              </div>
            </nav>

            <div class="sm-content">
              <!-- 外观 -->
              <section v-if="tab === 'appear'">
                <h3 class="sc-h">主题风格</h3>
                <p class="sc-p">默认使用「星月沉浸式」深蓝紫玻璃主题，也可以随时切换到明亮护眼的极简学术风。桌宠始终保留在工作区之外，不会遮挡笔记。</p>
                <div class="theme-grid">
                  <button class="theme-card dark" :class="{ on: state.ui.theme === 'dark' }" @click="setTheme('dark')">
                    <div class="tc-preview">
                      <div class="tcp-side"><i></i><i></i><i></i><i class="on"></i><i></i></div>
                      <div class="tcp-main"><b></b><span></span><span class="short"></span><em></em><span></span></div>
                      <div class="tcp-glow"></div>
                    </div>
                    <div class="tc-foot"><div><b>星月沉浸式</b><small>深蓝紫 · 玻璃质感 · 推荐</small></div><span class="tc-radio"><Check v-if="state.ui.theme === 'dark'" :size="12" /></span></div>
                  </button>
                  <button class="theme-card light" :class="{ on: state.ui.theme === 'light' }" @click="setTheme('light')">
                    <div class="tc-preview">
                      <div class="tcp-side"><i></i><i></i><i></i><i class="on"></i><i></i></div>
                      <div class="tcp-main"><b></b><span></span><span class="short"></span><em></em><span></span></div>
                    </div>
                    <div class="tc-foot"><div><b>极简学术</b><small>浅色 · 低饱和 · 强调阅读</small></div><span class="tc-radio"><Check v-if="state.ui.theme === 'light'" :size="12" /></span></div>
                  </button>
                </div>
                <div class="theme-swatches">
                  <div class="ts-item"><i style="background:#10121C"></i><span>#10121C</span><small>主背景 · 深</small></div>
                  <div class="ts-item"><i style="background:#161925"></i><span>#161925</span><small>侧边栏 · 深</small></div>
                  <div class="ts-item"><i style="background:#202436"></i><span>#202436</span><small>卡片 · 深</small></div>
                  <div class="ts-item"><i style="background:#B4A1FF"></i><span>#B4A1FF</span><small>主色 · 深</small></div>
                  <div class="ts-item"><i style="background:#F6F7FB"></i><span>#F6F7FB</span><small>主背景 · 浅</small></div>
                  <div class="ts-item"><i style="background:#795CE5"></i><span>#795CE5</span><small>主色 · 浅</small></div>
                </div>

                <h3 class="sc-h">动效与性能</h3>
                <div class="set-row">
                  <div class="sr-text"><b>界面动画</b><small>页面淡入、侧栏伸缩、卡片悬停、工具切换滑动等，统一 120–350ms 缓动，目标 60 FPS</small></div>
                  <label class="switch"><input v-model="animationsOn" type="checkbox" /><span class="sw-track"><i></i></span></label>
                </div>
                <div class="set-row">
                  <div class="sr-text"><b>降级说明</b><small>关闭后立即停用过渡与桌宠呼吸动画，明显降低低配置电脑的 GPU 与 CPU 占用；保存成功等状态改用静态提示。</small></div>
                  <span class="sr-tag" :class="{ off: !animationsOn }">{{ animationsOn ? '动画已开启' : '已关闭动画' }}</span>
                </div>
              </section>

              <!-- 编辑与布局 -->
              <section v-else-if="tab === 'edit'">
                <h3 class="sc-h">学习阶段与默认学科分类（V11.0）</h3>
                <p class="sc-p">先选择你的学习阶段，系统会自动套用对应的默认学科分类：<b>大一至大四共用一套大学默认学科，高中、初中各自一套</b>。所有学科都可以在左侧「学科」中新增、重命名、换色、删除，或直接拖到文件夹归类；应用阶段预设后仍可自由自定义，已有笔记用到的学科会保留在列表末尾，不会消失。</p>
                <div class="stage-pick">
                  <button v-for="st in STUDY_STAGES" :key="st" class="stage-card" :class="{ on: state.settings.stage === st }" @click="applyStage(st)">
                    <b>{{ st }}</b><small>{{ stageHint(st) }}</small>
                  </button>
                </div>
                <div class="stage-now">
                  <span class="sn-label">{{ state.settings.stage ? '当前阶段：' + state.settings.stage : '尚未选择学习阶段（暂用旧版 12 学科）' }} · 当前学科：</span>
                  <span v-for="s in subjectList" :key="s.name" class="stage-sub-chip">{{ s.name }}</span>
                </div>

                <h3 class="sc-h">学习与复习</h3>
                <div class="set-row">
                  <div class="sr-text"><b>每日复习上限</b><small>单次「今日复习」最多安排的错题数量，建议 15–30 道</small></div>
                  <div class="num-stepper"><button @click="stepLimit(-5)">−</button><input v-model.number="dailyLimit" type="number" min="5" max="200" @change="commitLimit" /><button @click="stepLimit(5)">+</button><span>题</span></div>
                </div>
                <div class="set-row">
                  <div class="sr-text"><b>自动保存</b><small>停止输入约 800ms 后自动保存，并合并 2 分钟内的历史版本；删除笔记进入回收站保留 30 天</small></div>
                  <span class="sr-tag">已开启</span>
                </div>
                <div class="set-row">
                  <div class="sr-text"><b>专注模式</b><small>进入后两侧面板平滑收起（300ms），只保留顶部面包屑与当前笔记；按 Esc 或点击顶部按钮退出</small></div>
                  <span class="sr-tag">可用</span>
                </div>

                <h3 class="sc-h">工作区布局</h3>
                <div class="layout-mini">
                  <div class="lm-block"><Layers :size="15" /><b>左侧知识库</b><small>默认 240px，可拖动边缘调整宽度或完全收起。包含首页、最近、收藏、今日复习、错题本、收集箱、全部笔记、学科、文件夹树、标签与回收站。</small></div>
                  <div class="lm-block"><FileText :size="15" /><b>中央编辑区</b><small>连续文档式块编辑，输入「/」唤出标题、公式、化学式、画板、表格、重点、易错、折叠与自测；每个内容块可拖动、复制、删除和重排。</small></div>
                  <div class="lm-block"><Sparkles :size="15" /><b>右侧星月助手</b><small>默认收起，展开约 340px：当前笔记总结、选中解释、原题解析、相似题、知识点提取、多轮追问与模型切换。</small></div>
                </div>
              </section>

              <!-- 学习检测 -->
              <section v-else-if="tab === 'study'">
                <h3 class="sc-h">学习检测与多维场景分类（V11.2）</h3>
                <p class="sc-p">结合前台进程、窗口标题与浏览器地址栏（域名 / 路径 / 搜索词）在本机判断场景：WPS、PDF 阅读、StudyMoon 整理笔记、AI 学习问答与学习网页 / 在线课程计入学习时长；聊天、网页浏览、工作办公、娱乐游戏只记录“非学习场景停留”。地址栏仅在内存中读取用于分类，不上传；锁屏、休眠时自动暂停。</p>
                <div class="study-live card-glass">
                  <div class="sl-now">
                    <span class="sl-dot" :class="studyTone"></span>
                    <div>
                      <b>{{ studyStateLabel }}</b>
                      <small>{{ studyNowDetail }}</small>
                    </div>
                  </div>
                  <div class="sl-stats">
                    <span><b>{{ studyTodayMinutes }}</b> 分钟</span>
                    <small>今日学习（V8 + V9/V10 检测）</small>
                  </div>
                </div>

                <h3 class="sc-h">自动计时场景</h3>
                <div class="set-row">
                  <div class="sr-text"><b>启用学习检测</b><small>总开关；关闭后不再自动计时，桌宠回到空闲状态</small></div>
                  <label class="switch"><input v-model="sd.enabled" type="checkbox" @change="commitStudyDetect" /><span class="sw-track"><i></i></span></label>
                </div>
                <div class="set-row">
                  <div class="sr-text"><b>WPS 文档做题</b><small>前台为 WPS 文字 / 表格 / 演示窗口时自动计时，归类为「WPS 文档做题」</small></div>
                  <label class="switch"><input v-model="sd.wps" type="checkbox" :disabled="!sd.enabled" @change="commitStudyDetect" /><span class="sw-track"><i></i></span></label>
                </div>
                <div class="set-row">
                  <div class="sr-text"><b>PDF 阅读</b><small>WPS PDF、Acrobat、Foxit、SumatraPDF，以及浏览器中打开的 .pdf 页面自动计时</small></div>
                  <label class="switch"><input v-model="sd.pdf" type="checkbox" :disabled="!sd.enabled" @change="commitStudyDetect" /><span class="sw-track"><i></i></span></label>
                </div>
                <div class="set-row">
                  <div class="sr-text"><b>StudyMoon 整理笔记</b><small>星月学习工作台位于前台且未空闲时计时，归类为「StudyMoon 整理笔记」</small></div>
                  <label class="switch"><input v-model="sd.studymoon" type="checkbox" :disabled="!sd.enabled" @change="commitStudyDetect" /><span class="sw-track"><i></i></span></label>
                </div>
                <div class="set-row">
                  <div class="sr-text"><b>AI 学习问答（ChatGPT / DeepSeek / 豆包 / Kimi 等）</b><small>默认开启：识别 35+ AI 对话站点与 DeepSeek、豆包、Kimi 等客户端，归类为「AI 学习问答」</small></div>
                  <label class="switch"><input v-model="sd.aiChat" type="checkbox" :disabled="!sd.enabled" @change="commitStudyDetect" /><span class="sw-track"><i></i></span></label>
                </div>
                <div class="set-row">
                  <div class="sr-text"><b>学习网页 / 在线课程</b><small>结合浏览器地址栏域名、路径和标题判断：学习通、中国大学 MOOC、知网、arXiv、IEEE、LeetCode、菜鸟教程、教育域名、B 站课堂、YouTube 公开课等自动计时</small></div>
                  <label class="switch"><input v-model="sd.webStudy" type="checkbox" :disabled="!sd.enabled" @change="commitStudyDetect" /><span class="sw-track"><i></i></span></label>
                </div>
                <div class="sd-info">
                  <b>多维场景识别说明</b>
                  <p>聊天（微信 / QQ / 飞书 / 钉钉 / WhatsApp 等）、网页浏览、工作办公、娱乐游戏与其他应用不再计入学习时长，只记录为“今日非学习场景停留”。浏览器 URL 仅在本机读取用于分类，不联网、不落盘；PDF 只认地址或标题中的 .pdf，搜索结果与“PDF 阅读器推荐”不会被误判。</p>
                </div>

                <h3 class="sc-h">当前窗口识别依据</h3>
                <div class="sd-diag" data-testid="study-diag">
                  <div class="sd-diag-head"><i class="sd-diag-dot" :class="studyTone"></i><b>{{ studyStateLabel }}</b><span class="sd-diag-scene">{{ state.study.currentScene || state.study.currentCategoryLabel || '等待识别' }}</span></div>
                  <div class="sd-diag-grid">
                    <div><small>进程</small><span>{{ state.study.currentProcess || '—' }}</span></div>
                    <div><small>识别应用</small><span>{{ state.study.currentApp || '—' }}</span></div>
                    <div><small>域名</small><span>{{ state.study.currentHost || '—' }}</span></div>
                    <div><small>命中方式</small><span>{{ state.study.matchSource || '—' }}{{ state.study.matchedRule ? ' · ' + state.study.matchedRule : '' }}</span></div>
                    <div><small>置信度</small><span>{{ Math.round((Number(state.study.matchConfidence) || 0) * 100) }}%</span></div>
                    <div class="wide"><small>窗口标题</small><span>{{ state.study.currentPageTitle || '—' }}</span></div>
                    <div class="wide"><small>判定原因</small><span>{{ state.study.matchReason || '—' }}</span></div>
                  </div>
                </div>

                <h3 class="sc-h">自定义识别规则（优先级最高）</h3>
                <div class="sd-rule-box">
                  <div class="sd-rule-add">
                    <select v-model="ruleForm.type" title="规则类型"><option value="domain">域名</option><option value="keyword">关键词</option><option value="process">进程名</option></select>
                    <input v-model.trim="ruleForm.match" placeholder="如 mooc.example.edu / 慕课 / myapp" maxlength="80" @keydown.enter="imeEnter($event, addRule)" />
                    <select v-model="ruleForm.category" title="识别为"><option v-for="r in RULE_CATS" :key="r[0]" :value="r[0]">{{ r[1] }}</option></select>
                    <input v-model.trim="ruleForm.label" placeholder="显示名称（可选）" maxlength="20" @keydown.enter="imeEnter($event, addRule)" />
                    <button class="btn sm primary" :disabled="!ruleForm.match" @click="addRule"><Plus :size="12" />添加</button>
                  </div>
                  <div class="sd-quick">
                    <span>快速把当前窗口设为：</span>
                    <button class="btn sm" @click="quickRule('web_study')">学习网页</button>
                    <button class="btn sm" @click="quickRule('chatgpt')">AI 问答</button>
                    <button class="btn sm" @click="quickRule('browse')">忽略（浏览）</button>
                    <span v-if="ruleHint" class="sd-rule-hint">{{ ruleHint }}</span>
                  </div>
                  <div v-if="!(sd.customRules || []).length" class="scat-empty">暂无自定义规则。可以按域名 / 关键词 / 进程新增，或用上方按钮直接加载当前窗口。</div>
                  <div v-for="(r, idx) in (sd.customRules || [])" :key="idx" class="sd-rule-row">
                    <span class="sd-rule-type">{{ RULE_TYPES[r.type] || r.type }}</span>
                    <b>{{ r.match }}</b>
                    <span class="sd-rule-cat">{{ ruleCatLabel(r.category) }}</span>
                    <span class="sd-rule-label">{{ r.label || '默认名称' }}</span>
                    <button class="btn sm ghost" title="删除规则" @click="removeRule(idx)"><Trash2 :size="12" /></button>
                  </div>
                </div>

                <h3 class="sc-h">空闲分级策略</h3>
                <div class="sd-thresholds">
                  <div class="sd-th-item"><label>观察状态</label><div class="num-stepper"><button @click="stepSd('idleObserve', -10)">−</button><input v-model.number="sd.idleObserve" type="number" min="5" max="3600" @change="commitStudyDetect" /><button @click="stepSd('idleObserve', 10)">+</button><span>秒</span></div><small>超过后标记为「观察中」，仍然继续计时</small></div>
                  <div class="sd-th-item"><label>桌宠轻提示</label><div class="num-stepper"><button @click="stepSd('idleRemind', -10)">−</button><input v-model.number="sd.idleRemind" type="number" min="10" max="7200" @change="commitStudyDetect" /><button @click="stepSd('idleRemind', 10)">+</button><span>秒</span></div><small>无操作达到该时长，桌宠与托盘提醒一次「还在学习吗？」</small></div>
                  <div class="sd-th-item"><label>暂停并允许补记</label><div class="num-stepper"><button @click="stepSd('idlePause', -10)">−</button><input v-model.number="sd.idlePause" type="number" min="15" max="14400" @change="commitStudyDetect" /><button @click="stepSd('idlePause', 10)">+</button><span>秒</span></div><small>无操作达到该时长，暂停计时并弹出补记入口（默认补记 5 分钟阅读）</small></div>
                </div>
                <div class="set-row">
                  <div class="sr-text"><b>娱乐 / 游戏自动暂停</b><small>识别到 Steam、视频网站、音乐视频客户端或浏览器中的视频/游戏页面时暂停计时，不计入学习时长</small></div>
                  <label class="switch"><input v-model="sd.entertainmentPause" type="checkbox" :disabled="!sd.enabled" @change="commitStudyDetect" /><span class="sw-track"><i></i></span></label>
                </div>
                <div class="set-row">
                  <div class="sr-text"><b>桌宠 / 托盘轻提示</b><small>空闲提醒与暂停时通过桌宠状态和系统托盘气泡提示；不保存影像、不调用摄像头</small></div>
                  <label class="switch"><input v-model="sd.petHints" type="checkbox" :disabled="!sd.enabled" @change="commitStudyDetect" /><span class="sw-track"><i></i></span></label>
                </div>

                <h3 class="sc-h">今日分类计时</h3>
                <div class="study-cats">
                  <div v-for="c in studyCats" :key="c.key" class="scat-row">
                    <span class="scat-name">{{ c.label }}</span>
                    <div class="scat-bar"><i :style="{ width: c.pct + '%' }"></i></div>
                    <span class="scat-val">{{ c.text }}</span>
                  </div>
                  <div v-if="!studyCats.length" class="scat-empty">今天还没有 V9/V10 分类计时记录。打开 WPS 做题或阅读 PDF 后会自动开始统计。</div>
                </div>
                <div class="study-actions">
                  <button class="btn sm" @click="doMakeup"><Clock3 :size="12" />补记 5 分钟阅读时间</button>
                  <span class="sc-p small" style="margin:0">补记会计入最近一次学习场景（默认 PDF 阅读），用于「阅读时没动键鼠」的情况。</span>
                </div>

                <h3 class="sc-h">今日非学习场景停留（不计入学习时长）</h3>
                <div class="study-cats">
                  <div v-for="c in contextRows" :key="c.key" class="scat-row">
                    <span class="scat-name">{{ c.label }}</span>
                    <div class="scat-bar"><i :style="{ width: c.pct + '%', background: c.color }"></i></div>
                    <span class="scat-val">{{ c.text }}</span>
                  </div>
                  <div v-if="!contextRows.length" class="scat-empty">今天还没有聊天 / 浏览 / 工作 / 娱乐等场景停留记录。</div>
                </div>
              </section>

              <!-- 桌宠 / 悬浮球 -->
              <section v-else-if="tab === 'pet'">
                <PetSettings />
              </section>

              <!-- 模型内核 V12.1.0 -->
              <section v-else-if="tab === 'models'" class="mc-tab">
                <h3 class="sc-h">模型内核总览（V12.1.0）</h3>
                <p class="sc-p">当前内核由 M1 文字与版面识别、M2 数学与化学公式识别、M3 手写内容识别、M4 学习行为模型、M5 笔记整理与知识关联、M6 多模型置信度融合构成，下方实时展示模型中心、融合反馈、行为模型、引擎缓存统计与后台任务状态。V12.1.0：本地 PP-OCRv6（PaddleOCRSharp 6.2.0，PP-OCRv6 medium 高精度 → small → v4 回退）升级为全部 OCR 入口的主引擎（资料库扫描 PDF、截图、Alt+Q 摘录、拍照文档、PDF 单页），单遍识别正常即直接采用；仅 v6 失败/空/乱码率超阈值时才回退 Windows OCR 多版本；外部 OCR 降为对照/兜底（默认不再优先，仅在 v6 异常、手动重识别或显式开启对照时调用），三档模式均以本地 PP-OCRv6 为主。V12.0.0 起已具备扫描 PDF 本地 PP-OCRv6、DeepSeek 文本纠错与公式 LaTeX 化、大文件导入提速、界面流畅度优化与解题原题照片默认收起。V11.11 起总结/整理支持图文联合分析、逐题隔离、长文分段与图文一致性校验，不一致结果带提示重试一次，仍不通过则不写入笔记。</p>
                <div class="mc-grid">
                  <div v-for="m in (modelCenter.modules || [])" :key="m.id" class="mc-mod" :class="{ ok: modLive(m) && m.id !== 'M4', partial: m.id === 'M4' }">
                    <div class="mc-mod-head"><span class="mc-id">{{ m.id }}</span><b>{{ m.name }}</b><em>{{ modTag(m) }}</em></div>
                    <p>{{ m.status }}</p>
                    <small>{{ m.mode }} · {{ m.note }}</small>
                  </div>
                </div>
                <div class="mc-note"><ShieldCheck :size="13" /> 摄像头功能默认关闭，视觉信号仅在本机处理，不保存照片或视频；任何化学/公式歧义都不会自动改写原题原文。</div>

                <h3 class="sc-h">识别设置中心 · 三档性能模式（V10.9-M）</h3>
                <div class="mc-grid2 rec-grid">
                  <div class="mc-card">
                    <div class="mc-row"><label>识别性能模式</label><span class="mc-hint">{{ recModeLabel }} · 点击立即保存</span></div>
                    <div class="rec-modes">
                      <button v-for="m in REC_MODES" :key="m.id" class="rec-mode" :class="{ on: rec.mode === m.id }" @click="pickRecMode(m.id)">
                        <b>{{ m.name }}</b><small>{{ m.desc }}</small>
                      </button>
                    </div>
                    <div v-if="modelCenter.recognition && modelCenter.recognition.mode" class="rec-policy">
                      <span class="rec-chip">当前：{{ modelCenter.recognition.modeLabel }}</span>
                      <span class="rec-chip">OCR 最多 {{ modelCenter.recognition.maxOcrPasses }} 次</span>
                      <span class="rec-chip">外部 OCR：{{ modelCenter.recognition.useExternalOcr ? '已配置（仅对照/兜底调用）' : '未配置/关闭' }}</span>
                      <span class="rec-chip" data-testid="rec-priority-chip">OCR 主引擎：本地 PP-OCRv6 · 外部 OCR：{{ modelCenter.recognition.externalOcrPriority === true ? '对照开启' : '按需兜底（默认）' }}</span>
                      <span class="rec-chip">公式复核：{{ modelCenter.recognition.formulaReview ? '启用' : '关闭' }}</span>
                      <span class="rec-chip" data-testid="rec-global-chip">全局公式 / LaTeX：{{ recGlobalFormula ? '开启（自动择优 + 降级）' : '关闭' }}</span>
                      <span class="rec-chip" data-testid="rec-normalize-chip">LaTeX 规范化：{{ recNormalizeLatex ? '开启' : '关闭' }}</span>
                      <span class="rec-chip">AI 纠错：{{ modelCenter.recognition.aiCorrection ? '允许（需手动触发）' : '关闭' }}</span>
                      <span class="rec-chip">视觉间隔：{{ (Number(modelCenter.recognition.visionIntervalMs) || 0) / 1000 }} 秒/帧</span>
                    </div>
                    <table class="mc-table rec-matrix">
                      <thead><tr><th>能力</th><th :class="{ 'rec-col-on': rec.mode === 'light' }">轻量</th><th :class="{ 'rec-col-on': rec.mode === 'balanced' }">均衡</th><th :class="{ 'rec-col-on': rec.mode === 'high' }">高精度</th></tr></thead>
                      <tbody>
                        <tr v-for="r in (modelCenter.modeMatrix || [])" :key="r.feature">
                          <td>{{ r.feature }}</td><td :class="{ 'rec-col-on': rec.mode === 'light' }">{{ r.light }}</td><td :class="{ 'rec-col-on': rec.mode === 'balanced' }">{{ r.balanced }}</td><td :class="{ 'rec-col-on': rec.mode === 'high' }">{{ r.high }}</td>
                        </tr>
                      </tbody>
                    </table>
                    <label class="mc-check rec-priority">
                      <input v-model="recExternalOcrPriority" type="checkbox" data-testid="rec-ext-priority" @change="saveRecognition" />
                      外部 OCR 对照（默认关闭）：本地 PP-OCRv6 始终为主引擎；开启后即使 PP-OCRv6 识别正常，也在均衡/高精度模式调用已配置的外部 OCR 作为可切换对照候选（不抢占主结果）；关闭时仅在 PP-OCRv6 失败/空/乱码率过高，或点击「外部增强重识别」时才调用外部 OCR 作兜底
                    </label>
                    <label class="mc-check rec-priority">
                      <input v-model="recGlobalFormula" type="checkbox" data-testid="rec-global-formula" @change="saveRecognition" />
                      全局公式 / LaTeX 识别（默认开启）：截图、问 AI、PDF 页、文档解析、手写、错题本等任何入口都走同一套策略，按 外部公式引擎 → 本地引擎 → 系统 OCR 自动择优；任一环超时 / 未配置 / 返回空 / 乱码时自动降级并保留已有文本，输出统一规范化 LaTeX（\frac、cases、上下标、单位 Å / °、化学式电荷）。
                    </label>
                    <label class="mc-check rec-priority">
                      <input v-model="recNormalizeLatex" type="checkbox" data-testid="rec-normalize-latex" @change="saveRecognition" />
                      统一 LaTeX 规范化（默认开启）：分式自动转 \frac、分段函数转 cases、上下标、单位 Å / ° 与化学式离子电荷统一规范化；关闭后只做识别，不再对公式 / LaTeX 串做规范化。
                    </label>
                    <div class="mc-muted">三档模式均以本地 PP-OCRv6 为主引擎，只调整异常回退时 Windows OCR 次数、增强力度、外部引擎对照/兜底与视觉/行为检测频率。轻量模式下若已配置外部公式引擎，全局开关开启时也会自动择优调用，失败自动降级并保留已有文本；外部 OCR / 版面引擎在轻量模式仍保持关闭。AI 纠错仅标记“允许用户手动触发复核”，不会自动调用付费接口；原文永不被自动改写。</div>
                  </div>
                  <div class="mc-card">
                    <div class="mc-row"><label>外部识别引擎（本地 HTTP JSON · 可选）</label><span class="mc-hint">内置本地网关自动配置，离线可用</span></div>
                    <div v-if="modelCenter.localGateway && modelCenter.localGateway.running" class="rec-probe ok" data-testid="gateway-status">
                      {{ modelCenter.localGateway.engine || 'StudyMoon 内置本地识别网关' }} 已启动 · {{ modelCenter.localGateway.baseUrl }} · {{ modelCenter.localGateway.version }}；空地址或失效的本机旧地址会自动切到内置网关，你自己填写的远程地址会保留。
                    </div>
                    <div v-else-if="modelCenter.localGateway" class="rec-probe err">{{ modelCenter.localGateway.note || '内置本地识别网关未启动，可点击「一键自动配置」重试' }}</div>
                    <div v-for="e in REC_ENGINES" :key="e.key" class="rec-engine">
                      <div class="rec-engine-head"><b>{{ e.label }}</b><small>{{ e.api }}</small></div>
                      <div class="rec-engine-row">
                        <input v-model.trim="recEngines[e.key]" class="field rec-url" :placeholder="e.placeholder" spellcheck="false" />
                        <button class="tag-btn" :disabled="!!(probeState[e.key] && probeState[e.key].busy)" @click="probeEngine(e.key)">{{ probeState[e.key] && probeState[e.key].busy ? '探测中…' : '探活' }}</button>
                      </div>
                      <div v-if="probeState[e.key] && probeState[e.key].text" class="rec-probe" :class="probeState[e.key].ok ? 'ok' : 'err'">{{ probeState[e.key].text }}</div>
                    </div>
                    <div class="mc-actions">
                      <button class="btn primary sm" :disabled="recSaving" @click="saveRecognition"><Save :size="12" />{{ recSaving ? '保存中…' : '保存识别设置' }}</button>
                      <button class="btn sm" :disabled="recAutoBusy" @click="autoConfigureRecognition"><Wand2 :size="12" />{{ recAutoBusy ? '自动配置中…' : '一键自动配置' }}</button>
                      <button class="btn sm" data-testid="rec-use-template" @click="useExternalTemplate"><Activity :size="12" />填入外部服务模板（8767）</button>
                      <span v-if="recNotice" class="mc-hint" style="color:var(--mint)">{{ recNotice }}</span>
                      <span v-if="recAutoNotice" class="mc-hint" style="color:var(--mint)">{{ recAutoNotice }}</span>
                    </div>
                    <div class="mc-muted">地址可填完整端点（…/ocr），也可只填服务根地址（如 http://127.0.0.1:8767），宿主会自动补全 /ocr、/layout、/formula、/handwriting、/embed。探活会显示引擎版本、能力与模型状态；本地 PP-OCRv6 为主结果，外部 OCR（仅异常/手动/显式开启对照时调用）与 Windows OCR 兜底结果会同时保留为可切换对照候选，外部公式候选也可直接采用。外部服务安装：直接点下方搭配卡片的「一键下载并应用」，会自动下载运行时/依赖/模型并启动服务；高级用户也可在 source/services 运行 <code>python service_installer.py --profile balanced</code>。</div>
                    <div class="mc-muted">识别链路边界：本地 PP-OCRv6 高精度模型（PP-OCRv6 medium，库自带 small / v4 兼容回退）现在是**所有 OCR 入口**的主引擎：资料库扫描 PDF 批量 fast 链路、截图、Alt+Q 摘录、拍照文档、PDF 单页均先跑本地 PP-OCRv6；仅 v6 失败/空/乱码率超阈值时回退 Windows OCR 多版本，再必要时由外部 OCR 兜底。外部 8767 服务的 OCR 为 RapidOCR PP-OCRv4 ONNX / 旧版 PaddleOCR，模型代际早于本地 PP-OCRv6，仅作对照/兜底。</div>
                  </div>
                </div>

                <div class="mc-card rec-combo-card" data-testid="rec-profiles">
                  <div class="mc-row">
                    <label>外部库搭配选择 · 5 套方案（V10.9-M）</label>
                    <span class="mc-hint">选择后自动下载缺少的依赖与模型、启动 8767 服务并写入识别设置；已安装的组件自动跳过，不重复下载</span>
                  </div>
                  <div class="rec-profile-banner" data-testid="rec-profile-banner">
                    <div><b>推荐搭配：{{ recommendedProfileName }}</b><small>{{ recommendedProfileReason }}</small></div>
                    <div class="rec-profile-banner-actions">
                      <span v-if="appliedProfile" class="rec-chip" data-testid="rec-profile-applied">已应用：{{ appliedProfileName }}</span>
                      <button class="btn sm" data-testid="rec-profile-refresh" @click="probeEngine('ocr')"><Activity :size="12" />探活并刷新就绪度</button>
                    </div>
                  </div>
                  <div v-if="profileInstall.active" class="rec-install-panel" :class="{ ok: profileInstall.done && profileInstall.ok, err: profileInstall.done && !profileInstall.ok }" data-testid="rec-install-progress">
                    <div class="rip-head">
                      <b>{{ profileInstall.running ? ('正在配置「' + (profileInstall.profileLabel || '搭配方案') + '」') : (profileInstall.ok ? ('「' + (profileInstall.profileLabel || '搭配方案') + '」配置完成') : ('「' + (profileInstall.profileLabel || '搭配方案') + '」配置失败')) }}</b>
                      <span class="rip-pct" data-testid="rec-install-percent">{{ installPercent }}%</span>
                    </div>
                    <div class="rip-bar"><i :style="{ width: installPercent + '%' }"></i></div>
                    <div class="rip-msg" data-testid="rec-install-message">{{ profileInstall.error || profileInstall.message || '准备中…' }}</div>
                    <div v-if="profileInstall.totalBytes > 0" class="rip-bytes">{{ installBytesText }}</div>
                    <div v-if="profileInstall.done && !profileInstall.ok" class="rip-actions">
                      <button class="btn sm" data-testid="rec-install-retry" @click="retryProfileInstall">重试</button>
                    </div>
                    <div v-if="profileInstall.logs && profileInstall.logs.length && profileInstall.running" class="rip-log"><div v-for="(l, i) in profileInstall.logs.slice(-3)" :key="i">{{ l }}</div></div>
                  </div>
                  <div v-if="profileNotice" class="rec-probe ok" data-testid="rec-profile-notice">{{ profileNotice }}</div>
                  <div class="rec-profile-grid">
                    <div v-for="pf in displayProfiles" :key="pf.id" class="rec-profile-card" :class="{ rec: pf.recommended, on: appliedProfile === pf.id }" :data-testid="'rec-profile-card-' + pf.id">
                      <div class="rpc-head">
                        <b>{{ pf.name }}</b>
                        <span v-if="pf.recommended" class="rpc-badge rec">推荐</span>
                        <span v-if="pf.badge" class="rpc-badge">{{ pf.badge }}</span>
                        <span v-if="appliedProfile === pf.id" class="rpc-badge on">当前使用</span>
                      </div>
                      <p class="rpc-desc">{{ pf.desc }}</p>
                      <div class="rpc-chips">
                        <span v-for="cid in pf.composer" :key="cid" class="rpc-chip" :class="{ miss: pf.missing && pf.missing.includes(cid), ok: serviceReadiness && serviceReadiness[cid] && serviceReadiness[cid].ready }">{{ catalogLabel(cid) }}</span>
                      </div>
                      <div class="rpc-meta"><span>体积：{{ pf.size }}</span><span>适合：{{ pf.bestFor }}</span></div>
                      <div v-if="pf.missing && pf.missing.length" class="rpc-missing">本机缺少：{{ pf.missingLabels && pf.missingLabels.length ? pf.missingLabels.join('、') : pf.missing.join('、') }}（应用后自动下载补齐）</div>
                      <div v-else-if="serviceReadiness && Object.keys(serviceReadiness).length" class="rpc-ready">必需组件已就绪</div>
                      <div v-if="pf.id !== 'custom'" class="rpc-cmd"><code>{{ profileInstallSummary(pf) }}</code></div>
                      <div class="rpc-foot">
                        <small v-if="pf.envHint">启动参数：<code>{{ pf.envHint }}</code></small>
                        <button class="btn sm" :class="{ primary: pf.recommended || pf.id === 'full' || pf.id === 'formula' }" :disabled="profileInstall.running || pf.id === 'custom'" :data-testid="'rec-apply-' + pf.id" @click="applyProfile(pf)">{{ profileInstall.running && profileInstall.profile === pf.id ? ('配置中 ' + installPercent + '%') : (appliedProfile === pf.id ? '重新应用' : (pf.id === 'custom' ? '保持当前配置' : '一键下载并应用')) }}</button>
                      </div>
                    </div>
                  </div>
                  <div class="mc-actions">
                    <button class="btn sm" data-testid="rec-catalog-toggle" @click="showCatalog = !showCatalog">{{ showCatalog ? '收起引擎库清单' : '查看引擎库清单（9 个可选组件）' }}</button>
                    <span class="mc-hint">下载源已配置自动回退：Python 运行时（npmmirror / 华为云 / python.org）、依赖（清华 PyPI / 阿里云 / PyPI）、模型（hf-mirror / Hugging Face）、pix2tex 权重（GitHub / ghproxy）；配置完成后下次启动会自动拉起服务。</span>
                  </div>
                  <div v-if="showCatalog" class="rec-catalog-wrap" data-testid="rec-catalog">
                    <table class="mc-table rec-catalog-table">
                      <thead><tr><th>组件</th><th>分组</th><th>安装包 / 许可</th><th>体积</th><th>速度</th><th>质量分</th><th>适用场景</th></tr></thead>
                      <tbody>
                        <tr v-for="c in catalogRows" :key="c.id">
                          <td><b>{{ c.name }}</b><small class="rc-note">{{ c.note }}</small></td>
                          <td>{{ c.group }}</td>
                          <td><code>{{ c.package }}</code><small class="rc-note">{{ c.license }} · 离线</small></td>
                          <td>{{ c.size }}</td><td>{{ c.speed }}</td><td><b>{{ c.quality }}</b></td><td>{{ c.bestFor }}</td>
                        </tr>
                      </tbody>
                    </table>
                  </div>
                </div>

                <div class="mc-card rec-arch-card" data-testid="rec-cache-card">
                  <div class="mc-row"><label>引擎结果缓存 · 后台任务（V10.9-M）</label><span class="mc-hint">重复识别直接复用 · 耗时识别/索引在后台执行，不阻塞界面</span></div>
                  <div class="rec-policy">
                    <span class="rec-chip" data-testid="rec-cache-entries">缓存 {{ cacheStats.entries || 0 }} 项</span>
                    <span class="rec-chip">命中 {{ cacheStats.hits || 0 }} / 未命中 {{ cacheStats.misses || 0 }}</span>
                    <span class="rec-chip">命中率 {{ Math.round((Number(cacheStats.hitRate) || 0) * 100) }}%</span>
                    <span class="rec-chip">节省 {{ ((Number(cacheStats.savedMs) || 0) / 1000).toFixed(1) }} 秒</span>
                    <span class="rec-chip">占用 {{ cacheStats.usedMB || 0 }} MB · TTL {{ cacheStats.ttlMin || 15 }} 分钟</span>
                  </div>
                  <div class="mc-hint" data-testid="rec-cache-info">{{ cacheStats.info || '正在读取引擎缓存状态…' }}</div>
                  <div class="mc-actions">
                    <button class="btn sm" data-testid="rec-probe-all-bg" @click="probeAllEnginesBg"><Activity :size="12" />后台探活 5 个引擎</button>
                    <button class="btn sm" data-testid="rec-cache-clear" @click="clearEngineCache"><Trash2 :size="12" />清空引擎缓存</button>
                    <span class="mc-hint">缓存仅保存在本机内存，15 分钟过期或清空后自动重算；失败/超时不缓存。</span>
                  </div>
                  <div class="bg-task-list" data-testid="bg-task-list">
                    <div v-if="!bgTasks.length" class="mc-muted" data-testid="bg-task-empty">暂无后台任务。重建语义索引、批量探活等耗时操作会出现在这里，可取消排队任务。</div>
                    <div v-for="t in bgTasks" :key="t.id" class="bg-task-row" :class="'st-' + t.status" :data-testid="'bg-task-row-' + t.status">
                      <span class="bg-task-status">{{ t.statusLabel }}</span>
                      <b class="bg-task-label">{{ t.label }}</b>
                      <span class="bg-task-progress">{{ t.progress || 0 }}%</span>
                      <small class="bg-task-summary">{{ t.summary || '—' }}</small>
                      <button v-if="t.status === 'queued' || t.status === 'running'" class="tag-btn" data-testid="bg-task-cancel" @click="cancelBgTask(t.id)">取消</button>
                    </div>
                  </div>
                </div>

                <h3 class="sc-h">M2 化学表达式解析器 · 测试台</h3>
                <div class="mc-card">
                  <div class="mc-row"><label>输入化学式或 OCR 文本</label><span class="mc-hint">原文永不自动改写，歧义只给候选并要求确认</span></div>
                  <textarea v-model="chemText" class="field mc-textarea" rows="3" placeholder="例如 [Fe(CN)6]4-，或粘贴整行 OCR 文本"></textarea>
                  <div class="mc-quick">
                    <button v-for="q in CHEM_EXAMPLES" :key="q" class="tag-btn" :class="{ on: chemText === q }" @click="chemText = q">{{ q }}</button>
                    <label class="mc-check"><input v-model="chemAnalyze" type="checkbox" />整段扫描（AnalyzeText）</label>
                  </div>
                  <div class="mc-actions">
                    <button class="btn primary sm" :disabled="chemBusy" @click="runChemParse"><FlaskConical :size="12" />{{ chemBusy ? '解析中…' : '解析并评分' }}</button>
                    <span class="mc-formula">S(y) = 0.65·Pv + 0.20·Pg + 0.15·Pc</span>
                    <span v-if="chemError" class="mc-err">{{ chemError }}</span>
                  </div>
                  <div v-if="chemResult" class="mc-result" data-testid="chem-result">
                    <template v-if="chemResult.mode === 'single'">
                      <div class="mc-tex" v-html="chemTexHtml(chemResult.latex)"></div>
                      <div class="mc-kv"><span>类型</span><b>{{ chemResult.kind }}</b><span>化学表达式</span><b>{{ chemResult.isChemistry ? '是' : '否' }}</b><span>综合分</span><b>{{ Number(chemResult.score || 0).toFixed(3) }}</b></div>
                      <div class="mc-scorebar"><i :style="{ width: Math.round((Number(chemResult.score) || 0) * 100) + '%' }"></i></div>
                      <div class="mc-kv"><span>Pv 视觉可信度</span><b>{{ chemResult.visual }}</b><span>Pg 语法匹配</span><b>{{ chemResult.grammar }}</b><span>Pc 上下文匹配</span><b>{{ chemResult.context }}</b></div>
                      <div v-if="chemResult.needsConfirm" class="mc-warn">存在歧义或置信度不足，已标记「待确认」，不会自动修改原文</div>
                      <div v-if="chemResult.issues && chemResult.issues.length" class="mc-list">
                        <div v-for="(it, i) in chemResult.issues" :key="i" class="mc-item warn"><b>{{ it.code }}</b><span>{{ it.message }}</span></div>
                      </div>
                      <div v-if="chemResult.candidates && chemResult.candidates.length" class="mc-list">
                        <div v-for="(c, i) in chemResult.candidates" :key="'c' + i" class="mc-cand">
                          <div><b>候选修正：<MathText :text="c.original || ''" :break-lines="false" /> → <MathText :text="c.plain || c.latex || ''" :break-lines="false" /></b><small><MathText :text="c.reason || ''" :break-lines="false" /> · 候选分 {{ c.score }}</small></div>
                          <span class="mc-tex-mini" v-html="chemTexHtml(c.latex)"></span>
                        </div>
                      </div>
                    </template>
                    <template v-else>
                      <div class="mc-kv"><span>扫描到的化学片段</span><b>{{ (chemResult.summary && chemResult.summary.count) || 0 }}</b><span>最低分</span><b>{{ chemResult.summary && chemResult.summary.minScore }}</b><span>最高分</span><b>{{ chemResult.summary && chemResult.summary.maxScore }}</b></div>
                      <div v-if="!chemResult.segments || !chemResult.segments.length" class="mc-muted">未发现化学表达式</div>
                      <div v-for="(s, i) in (chemResult.segments || [])" :key="i" class="mc-seg">
                        <div class="mc-seg-head"><b><MathText :text="s.original || ''" :break-lines="false" /></b><span class="mc-tag">{{ s.kind }}</span><span class="mc-tag score">{{ s.score }}</span><span v-if="s.needsConfirm" class="mc-tag warn">待确认</span></div>
                        <div class="mc-tex-mini" v-html="chemTexHtml(s.latex)"></div>
                        <div v-for="(c, ci) in (s.candidates || [])" :key="'c' + ci" class="mc-cand"><div><b>候选：<MathText :text="c.original || ''" :break-lines="false" /> → <MathText :text="c.plain || c.latex || ''" :break-lines="false" /></b><small><MathText :text="c.reason || ''" :break-lines="false" /></small></div></div>
                        <div v-for="(it, ii) in (s.issues || [])" :key="'i' + ii" class="mc-issue-mini">{{ it.message }}</div>
                      </div>
                    </template>
                  </div>
                </div>

                <h3 class="sc-h">M6 多模型置信度融合 · 校准测试台</h3>
                <div class="mc-grid2">
                  <div class="mc-card">
                    <div v-for="(inp, i) in fusionInputs" :key="i" class="mc-frow">
                      <select v-model="inp.id" class="field mc-fid" @change="syncInputName(inp)"><option v-for="p in FUSION_PRESETS" :key="p.id" :value="p.id">{{ p.id }}</option></select>
                      <div class="mc-fw"><label>权重 {{ Number(inp.weight).toFixed(2) }}</label><input v-model.number="inp.weight" type="range" min="0" max="1" step="0.05" /></div>
                      <div class="mc-fp"><label>p = {{ Math.round(inp.p * 100) }}%</label><input v-model.number="inp.p" type="range" min="0" max="1" step="0.01" /></div>
                      <button class="icon-btn" title="移除" @click="fusionInputs.splice(i, 1)"><X :size="12" /></button>
                    </div>
                    <div class="mc-actions">
                      <button class="btn sm" @click="addFusionInput"><Cpu :size="12" />添加模型</button>
                      <button class="btn primary sm" :disabled="fusionBusy" @click="runFusion"><GitMerge :size="12" />{{ fusionBusy ? '计算中…' : '融合计算' }}</button>
                      <span class="mc-formula">C = Σ wᵢ·p̂ᵢ，Σwᵢ = 1</span>
                    </div>
                    <div class="mc-gates">
                      <label class="mc-check"><input v-model="fusionHigh" type="checkbox" />高影响操作</label>
                      <span>持续 <input v-model.number="fusionDuration" type="number" class="field mc-mini" min="0" /> 秒 / 至少 <input v-model.number="fusionMinDuration" type="number" class="field mc-mini" min="0" /> 秒</span>
                      <label class="mc-check"><input v-model="fusionConfirmed" type="checkbox" />用户已确认</label>
                    </div>
                    <div v-if="fusionResult" class="mc-result" data-testid="fusion-result">
                      <div class="mc-fusion-big"><b>{{ fusionResult.percent }}%</b><span class="mc-decision" :class="'d-' + fusionResult.decision">{{ fusionResult.decisionLabel }}</span></div>
                      <div class="mc-muted">{{ fusionResult.action }}</div>
                      <div v-if="fusionResult.gateApplied" class="mc-formula">高影响门控：{{ fusionResult.gateBlocked ? '已拦截（未满足持续时长 / 用户确认）' : '已通过' }}</div>
                      <table class="mc-table">
                        <thead><tr><th>模型</th><th>归一权重</th><th>原始 p</th><th>校准 p̂</th><th>贡献</th><th>本地反馈</th></tr></thead>
                        <tbody>
                          <tr v-for="m in fusionResult.models" :key="m.id">
                            <td>{{ m.id }} {{ m.name }}</td><td>{{ m.normalizedWeight }}</td><td>{{ m.p }}</td><td>{{ m.pHat }}</td><td>{{ m.contribution }}</td><td>{{ (m.feedback && m.feedback.correct) || 0 }} / {{ (m.feedback && m.feedback.total) || 0 }}</td>
                          </tr>
                        </tbody>
                      </table>
                      <div class="mc-actions">
                        <span class="mc-hint">记录本次反馈（用于校准 p̂）：</span>
                        <span v-if="fusionNotice" class="mc-hint" style="color:var(--mint)">{{ fusionNotice }}</span>
                        <template v-for="m in fusionResult.models" :key="'fb' + m.id">
                          <button class="tag-btn" @click="sendFusionFeedback(m.id, m.p, true)">{{ m.id }} 正确</button>
                          <button class="tag-btn" @click="sendFusionFeedback(m.id, m.p, false)">{{ m.id }} 有误</button>
                        </template>
                      </div>
                    </div>
                  </div>
                  <div class="mc-card">
                    <div class="mc-row"><label>结果处理机制</label><span class="mc-hint">阈值 95% / 85% / 70%</span></div>
                    <div class="mc-policy"><span class="mc-decision d-show">≥95%</span><small>正常展示识别结果</small></div>
                    <div class="mc-policy"><span class="mc-decision d-mark">85%–95%</span><small>正常展示，但标记少量不确定区域</small></div>
                    <div class="mc-policy"><span class="mc-decision d-review">70%–85%</span><small>建议调用备用引擎复核，保留原始结果</small></div>
                    <div class="mc-policy"><span class="mc-decision d-confirm">&lt;70%</span><small>仅提供候选结果，必须人工确认后才可写入</small></div>
                    <div class="mc-muted" style="margin-top:8px">高影响操作（如暂停学习计时、覆盖原文）还必须满足持续时间或用户确认，否则即使置信度高也会被门控拦截。</div>
                  </div>
                </div>

                <h3 class="sc-h">M5 笔记语义与题目结构分析 · 测试台</h3>
                <div class="mc-card m5-card">
                  <div class="m5-status">
                    <div class="m5-status-info">
                      <b>本地语义向量 / 重复检测 / 主题聚类</b>
                      <span>{{ (modelCenter.semantic && modelCenter.semantic.info) || '正在读取索引状态…' }}</span>
                    </div>
                    <div class="m5-status-actions">
                      <span class="rec-chip">duplicate ≥ 92%</span><span class="rec-chip">merge 80–92%</span><span class="rec-chip">related 65–80%</span><span class="rec-chip">new &lt; 65%</span>
                      <button class="btn sm" :disabled="m5Busy" data-testid="m5-rebuild-bg" @click="rebuildSemantic"><RefreshCw :size="12" :class="{ spin: m5Busy }" />{{ m5Busy ? '后台重建中…' : '后台重建索引' }}</button>
                      <button class="btn sm" :disabled="m5Busy" @click="runTopicClusters"><Layers :size="12" />主题聚类</button>
                    </div>
                  </div>
                  <div v-if="modelCenter.semantic" class="rec-policy" data-testid="semantic-buckets">
                    <span class="rec-chip">当前模型：{{ modelCenter.semantic.model || '—' }}</span>
                    <span class="rec-chip">索引 {{ modelCenter.semantic.indexed || 0 }} / {{ modelCenter.semantic.activeNotes || 0 }} 篇</span>
                    <span class="rec-chip" :class="{ 'chip-warn': (modelCenter.semantic.stale || 0) > 0 }">过期 {{ modelCenter.semantic.stale || 0 }} 篇</span>
                    <span class="rec-chip">{{ modelCenter.semantic.bucketCount || 0 }} 个模型桶</span>
                  </div>
                  <div v-if="modelCenter.semantic && modelCenter.semantic.buckets && modelCenter.semantic.buckets.length" class="mc-hint" data-testid="semantic-bucket-list">
                    模型桶：<template v-for="(b, i) in modelCenter.semantic.buckets" :key="b.model">{{ i ? ' ／ ' : '' }}{{ b.model }}（{{ b.count }} 篇 · {{ b.dim }} 维）</template>
                  </div>
                  <div v-if="m5StatusMsg" class="mc-hint" style="color:var(--mint)" data-testid="m5-status-msg">{{ m5StatusMsg }}</div>
                  <div class="mc-row" style="margin-top:8px"><label>输入一道题目 / 笔记原文</label><span class="mc-hint">只在本地解析结构，不改写原文</span></div>
                  <textarea v-model="m5Text" class="field mc-textarea" rows="6" placeholder="粘贴或输入题目（含题干、选项、我的答案、正确答案、解析、知识点等）"></textarea>
                  <div class="mc-quick">
                    <button class="tag-btn" @click="fillM5Example(0)">示例：配位化学选择题</button>
                    <button class="tag-btn" @click="fillM5Example(1)">示例：原电池选择题</button>
                    <label class="mc-check"><input v-model="m5UseExisting" type="checkbox" />与历史 / 已有笔记比对</label>
                  </div>
                  <div class="mc-actions">
                    <button class="btn primary sm" :disabled="m5Busy" @click="runM5Analyze"><Cpu :size="12" />{{ m5Busy ? '分析中…' : '分析题目结构 + 校验' }}</button>
                    <button class="btn sm" :disabled="m5Busy" @click="runM5Related"><GitMerge :size="12" />相似 / 重复检测</button>
                    <button class="btn sm" :disabled="m5Busy" @click="runM5Validate"><ShieldCheck :size="12" />校验结构化笔记</button>
                    <span v-if="m5Error" class="mc-err">{{ m5Error }}</span>
                  </div>

                  <div v-if="m5Analysis" class="mc-result m5-result" data-testid="m5-analysis">
                    <div class="m5-summary">
                      <span class="mc-tag">{{ m5Analysis.subject || '其他' }}</span><span class="mc-tag">{{ m5Analysis.chapter || '未分类' }}</span>
                      <span class="mc-tag score">{{ m5Analysis.structureSummary }}</span>
                      <span v-if="m5Analysis.suggestMerge" class="mc-tag warn">建议合并</span>
                    </div>
                    <div v-if="m5Analysis.mergeHint" class="mc-warn" :class="{ muted: !m5Analysis.suggestMerge }"><MathText :text="m5Analysis.mergeHint" /></div>
                    <div class="m5-grid">
                      <div><b>题干（原文保留）</b><p class="m5-text"><MathText :text="m5Analysis.stem || '（未分离出题干）'" /></p></div>
                      <div><b>选项（{{ m5Analysis.optionsCount || 0 }}）</b>
                        <div v-if="!(m5Analysis.options || []).length" class="mc-muted">无选项</div>
                        <div v-for="o in (m5Analysis.options || [])" :key="o.label" class="m5-opt">{{ o.label }}. <MathText :text="o.text" /></div>
                      </div>
                      <div><b>答案提取</b><div class="mc-kv"><span>我的答案</span><b><MathText :text="m5Analysis.userAnswer || '—'" :break-lines="false" /></b><span>正确答案</span><b><MathText :text="m5Analysis.correctAnswer || '—'" :break-lines="false" /></b></div></div>
                      <div><b>知识点（{{ (m5Analysis.knowledgePoints || []).length }}）</b>
                        <div class="m5-chips"><span v-for="k in (m5Analysis.knowledgePoints || [])" :key="k" class="mc-tag"><MathText :text="k" /></span><span v-if="!(m5Analysis.knowledgePoints || []).length" class="mc-muted">未提取到知识点</span></div>
                      </div>
                      <div><b>公式（{{ (m5Analysis.formulas || []).length }}）</b><div class="m5-chips"><span v-for="(f, i) in (m5Analysis.formulas || [])" :key="i" class="mc-tag score"><MathText :text="f" /></span><span v-if="!(m5Analysis.formulas || []).length" class="mc-muted">无</span></div></div>
                      <div><b>易错点 / 错误选项</b><div v-if="!(m5Analysis.commonMistakes || []).length" class="mc-muted">未提取</div><div v-for="(m, i) in (m5Analysis.commonMistakes || [])" :key="i" class="m5-line">• <MathText :text="m" /></div></div>
                      <div><b>推理步骤</b><div v-if="!(m5Analysis.reasoningSteps || []).length" class="mc-muted">未提取</div><div v-for="(s, i) in (m5Analysis.reasoningSteps || [])" :key="i" class="m5-line">{{ i + 1 }}. <MathText :text="s" /></div></div>
                      <div><b>追问 / 变式</b><div v-if="!(m5Analysis.followUps || []).length && !(m5Analysis.derivedQuestions || []).length" class="mc-muted">未提取</div><div v-for="(q, i) in (m5Analysis.followUps || [])" :key="'f' + i" class="m5-line">追问：<MathText :text="q" /></div><div v-for="(q, i) in (m5Analysis.derivedQuestions || [])" :key="'d' + i" class="m5-line">变式：<MathText :text="q" /></div></div>
                    </div>
                    <div v-if="m5Analysis.duplicateKnowledgePoints && m5Analysis.duplicateKnowledgePoints.length" class="mc-warn">与历史 / 已有题目重复知识点：{{ m5Analysis.duplicateKnowledgePoints.join('、') }}（建议合并为同一主题并保留原题）</div>
                    <div v-if="m5Analysis.validation" class="m5-validation">
                      <div class="m5-summary"><b>结构化校验：{{ m5Analysis.validation.summary }}</b><span class="mc-tag">完整度 {{ Math.round((Number(m5Analysis.validation.completeness) || 0) * 100) }}%</span><span class="mc-tag">13 字段</span></div>
                      <div v-for="(it, i) in (m5Analysis.validation.issues || [])" :key="'i' + i" class="mc-item warn"><b>{{ it.field }}</b><span>{{ it.message }}</span></div>
                      <div v-for="(it, i) in (m5Analysis.validation.warnings || [])" :key="'w' + i" class="mc-item warn"><b>{{ it.field }}</b><span>{{ it.message }}</span></div>
                    </div>
                    <details class="m5-details"><summary>查看生成的 structuredNote（title / subject / chapter / original_question / user_answer / correct_answer / knowledge_points / reasoning_steps / common_mistakes / formulas / related_notes / practice_questions / sources）</summary><pre>{{ prettyJson(m5Analysis.structuredNote) }}</pre></details>
                  </div>

                  <div v-if="m5Validate" class="mc-result m5-result" data-testid="m5-validate">
                    <div class="m5-summary"><b>独立校验：{{ m5Validate.summary }}</b><span class="mc-tag">完整度 {{ Math.round((Number(m5Validate.completeness) || 0) * 100) }}%</span></div>
                    <div v-for="(it, i) in (m5Validate.issues || [])" :key="'vi' + i" class="mc-item warn"><b>{{ it.field }}</b><span>{{ it.message }}</span></div>
                    <div v-for="(it, i) in (m5Validate.warnings || [])" :key="'vw' + i" class="mc-item warn"><b>{{ it.field }}</b><span>{{ it.message }}</span></div>
                    <div v-if="!(m5Validate.issues || []).length && !(m5Validate.warnings || []).length" class="mc-muted">结构化字段完整、公式括号配对，未发现原文覆盖或重复风险。</div>
                  </div>

                  <div v-if="m5Related" class="mc-result m5-result" data-testid="m5-related">
                    <div class="mc-row"><label>相似 / 重复检测</label><span class="mc-hint">{{ m5Related.info }} · {{ m5Related.model }} · {{ m5Related.dim }} 维</span></div>
                    <div v-if="!(m5Related.matches || []).length" class="mc-muted">暂无可比对的已有笔记，可先保存几篇笔记或点上方「重建索引」</div>
                    <div v-for="m in (m5Related.matches || [])" :key="m.noteId" class="m5-match">
                      <div class="m5-match-main"><b><MathText :text="m.title || ''" :break-lines="false" /></b><small>{{ m.subject || '未分学科' }} · 相似度 {{ Math.round((Number(m.similarity) || 0) * 100) }}% · {{ m.actionLabel }}</small></div>
                      <span class="mc-decision" :class="'d-' + (m.action === 'duplicate' ? 'confirm' : m.action === 'merge' ? 'review' : m.action === 'related' ? 'mark' : 'show')">{{ m.action }}</span>
                      <p><MathText :text="m.recommendation || ''" /></p>
                    </div>
                  </div>

                  <div v-if="m5Clusters" class="mc-result m5-result" data-testid="m5-clusters">
                    <div class="mc-row"><label>主题聚类</label><span class="mc-hint">阈值 {{ m5Clusters.threshold }} · {{ m5Clusters.info }}</span></div>
                    <div v-if="!(m5Clusters.clusters || []).length" class="mc-muted">{{ m5Clusters.info }}</div>
                    <div v-for="(c, i) in (m5Clusters.clusters || [])" :key="i" class="m5-cluster">
                      <b>{{ c.topic }}（{{ c.count }} 篇 · 平均相似度 {{ Math.round((Number(c.avgSimilarity) || 0) * 100) }}%）</b>
                      <small><MathText :text="(c.titles || []).join(' / ')" :break-lines="false" /></small>
                      <p><MathText :text="c.suggestion || ''" /></p>
                    </div>
                  </div>
                </div>

                <h3 class="sc-h">M4 学习行为模型 · 实时状态与个人校准</h3>
                <div class="mc-card mc-m4">
                  <div class="mc-m4-main">
                    <div class="mc-m4-now">
                      <span class="mc-m4-code" :class="'m4-' + (m4.action || 'observe')">{{ m4.code || '—' }}</span>
                      <div class="mc-m4-title"><b>{{ m4.label || '等待宿主上报状态' }}</b><small>{{ m4.reason || '启动学习检测后每秒更新；无视觉信号时自动降级' }}</small></div>
                      <div class="mc-m4-conf"><b>{{ m4Percent }}%</b><small>校准后 · 原始 {{ m4RawPercent }}%</small></div>
                    </div>
                    <div class="mc-kv"><span>计时策略</span><b>{{ m4.actionLabel || '—' }}</b><span>视觉信号</span><b>{{ m4Vision }}</b><span>规则</span><b>S1–S4 计时 / S5 暂存 / S6–S7 暂停 / S8 降级</b></div>
                    <div class="mc-wins">
                      <div v-for="w in ['5s', '30s', '120s']" :key="w" class="mc-win">
                        <b>{{ w }}</b>
                        <span v-for="(val, key) in ((m4.windows && m4.windows[w]) || {})" :key="key" class="mc-wf">{{ key }} {{ Number(val).toFixed(2) }}</span>
                      </div>
                    </div>
                    <div class="mc-actions">
                      <button class="btn sm" @click="doBehavior('continue')">继续学习</button>
                      <button class="btn sm" @click="doBehavior('paper-writing')">纸笔写题</button>
                      <button class="btn sm" @click="doBehavior('calculator')">计算器 / 查资料</button>
                      <button class="btn sm" @click="doBehavior('distracted')">确认分心</button>
                      <button class="btn sm" @click="doBehavior('away')">确认离开</button>
                    </div>
                  </div>
                  <div class="mc-m4-side">
                    <div class="mc-row"><label>行为阈值与视觉接口</label><span class="mc-hint">个人校准</span></div>
                    <div class="mc-set"><label>视觉信号接口</label><label class="switch"><input v-model="bh.visionInput" type="checkbox" @change="commitBehavior" /><span class="sw-track"><i></i></span></label></div>
                    <div class="mc-set"><label>持续关注手机 → 提示/暂停</label><div class="num-stepper"><input v-model.number="bh.phoneRemindSec" type="number" min="5" max="300" @change="commitBehavior" /><span>秒</span></div></div>
                    <div class="mc-set"><label>离开座位 → 暂停延迟</label><div class="num-stepper"><input v-model.number="bh.awayPauseSec" type="number" min="3" max="120" @change="commitBehavior" /><span>秒</span></div></div>
                    <div class="mc-set"><label>疑似分心升级为 S6</label><div class="num-stepper"><input v-model.number="bh.distractPauseSec" type="number" min="15" max="600" @change="commitBehavior" /><span>秒</span></div></div>
                    <small class="mc-muted">摄像头默认关闭，本版本不内置摄像头/姿态/手机检测模型；视觉信号仅从本机 StudyMoonV9\vision_signal.json 读取（要求 6 秒内刷新），未提供时自动降级为窗口 + 键鼠检测，不影响原有 V9.4 空闲分级。个人校准：{{ (m4.calibration && m4.calibration.stillStudying) || 0 }} 次「继续学习」修正 · 手机阈值 +{{ (m4.calibration && m4.calibration.thresholdOffsetPhoneSec) || 0 }} 秒 · 离座 +{{ (m4.calibration && m4.calibration.thresholdOffsetAwaySec) || 0 }} 秒。</small>
                  </div>
                </div>

                <h3 class="sc-h">M6 本地反馈与校准统计</h3>
                <div class="mc-fb-grid">
                  <div v-for="(f, id) in feedbackSummary" :key="id" class="mc-fb-card">
                    <b>{{ id }}</b><span>{{ f.correct }} / {{ f.total }} 正确</span>
                    <small>准确率 {{ Math.round((Number(f.accuracy) || 0) * 100) }}% · 平均原始 {{ Math.round((Number(f.avgRaw) || 0) * 100) }}% · delta {{ f.delta }} · shrink {{ f.shrink }}</small>
                  </div>
                  <div v-if="!Object.keys(feedbackSummary).length" class="mc-muted">暂无反馈记录。可在截图收集窗口点「准确 / 有误」，或在上方 M6 测试台记录反馈；之后同一模型的 p̂ 会按 logit 收缩自动校准。数据全部保存在本机 SQLite meta。</div>
                </div>
              </section>

              <!-- 快捷键 -->
              <section v-else-if="tab === 'shortcuts'">
                <h3 class="sc-h">全局快捷键</h3>
                <p class="sc-p">在任意应用中都可以唤起截图收集或摘录选中文字。快捷键由 C# 原生宿主注册；若与其它软件冲突会在此提示。</p>
                <div class="sc-grid">
                  <div class="sc-card">
                    <div class="scc-head"><ScanLine :size="15" /><div><b>截图收集</b><small>框选题目 → 自动 OCR → 加入收集箱</small></div></div>
                    <input v-model="captureKey" class="field shortcut-input" placeholder="例如 Alt+Q" spellcheck="false" />
                  </div>
                  <div class="sc-card">
                    <div class="scc-head"><ClipboardCopy :size="15" /><div><b>选中文字收集</b><small>在 WPS / 浏览器中划词后按快捷键收集</small></div></div>
                    <input v-model="selectionKey" class="field shortcut-input" placeholder="例如 Alt+Shift+S" spellcheck="false" />
                  </div>
                </div>
                <div class="shortcut-actions">
                  <button class="btn primary" :disabled="savingKeys" @click="applyShortcuts"><Keyboard :size="14" />{{ savingKeys ? '正在注册…' : '保存并注册快捷键' }}</button>
                  <button class="btn ghost" @click="resetKeys">恢复默认</button>
                  <span class="shortcut-status" :class="{ bad: !(state.shortcutsStatus.captureOk && state.shortcutsStatus.selectionOk) }">
                    <span class="dot" :class="state.shortcutsStatus.captureOk && state.shortcutsStatus.selectionOk ? 'ok' : 'bad'"></span>
                    {{ state.shortcutsStatus.message || (state.shortcutsStatus.captureOk && state.shortcutsStatus.selectionOk ? '当前快捷键可用' : '快捷键注册异常') }}
                  </span>
                </div>
                <h3 class="sc-h">应用内快捷键</h3>
                <div class="kbd-list">
                  <div><span>全局搜索 / 命令面板</span><kbd class="kbd">Ctrl K</kbd></div>
                  <div><span>新建笔记</span><kbd class="kbd">Ctrl N</kbd></div>
                  <div><span>快速切换笔记</span><kbd class="kbd">Ctrl P</kbd></div>
                  <div><span>保存当前笔记</span><kbd class="kbd">Ctrl S</kbd></div>
                  <div><span>画板内撤销 / 重做</span><span><kbd class="kbd">Ctrl Z</kbd> <kbd class="kbd">Ctrl Shift Z</kbd></span></div>
                  <div><span>画板内临时拖动画布 / 缩放</span><span><kbd class="kbd">空格拖动</kbd> <kbd class="kbd">右键拖动</kbd> <kbd class="kbd">滚轮</kbd></span></div>
                  <div><span>画板内适应窗口 / 缩放</span><span><kbd class="kbd">0</kbd> <kbd class="kbd">F</kbd> <kbd class="kbd">+</kbd> <kbd class="kbd">-</kbd></span></div>
                  <div><span>画板内触屏缩放 / 平移</span><kbd class="kbd">双指手势</kbd></div>
                  <div><span>画板内切换工具</span><span><kbd class="kbd">1 – 9</kbd> <kbd class="kbd">P / E / L</kbd> <kbd class="kbd">G 抓手</kbd></span></div>
                  <div><span>退出专注 / 关闭弹窗</span><kbd class="kbd">Esc</kbd></div>
                </div>
              </section>

              <!-- AI -->
              <section v-else-if="tab === 'ai'">
                <div class="ob-inline card-glass">
                  <div><b>第一次配置 AI？</b><small>跟着新手引导以 DeepSeek 为例，1 分钟完成 API Key 配置、连接测试和识别引擎自动配置。</small></div>
                  <button class="btn sm primary" data-testid="settings-open-onboarding" @click="replayOnboarding"><Sparkles :size="12" />打开新手引导</button>
                </div>
                <h3 class="sc-h">模型管理中心 · DeepSeek 主用（V10.9-M）</h3>
                <p class="sc-p">V10.9-M 本地模型加强：Ollama / LM Studio 作为本地大模型提供方已完整接入（拉取模型、连接测试、流式对话、任务模型分配），可按下方 5 套本地搭配一键填入配置，不产生 API 费用；DeepSeek 官方 API 仍可作为云端主用；模型不可用时自动回退到增强后的 12 学科离线整理。</p>

                <div class="ai-detect card-glass">
                  <div class="ad-item" :class="{ on: ollamaOn }">
                    <span class="ad-dot"></span>
                    <div><b>Ollama</b><small>{{ ollamaOn ? '已连接 · ' + ollamaCount + ' 个模型' : '未检测到（默认 127.0.0.1:11434）' }}</small></div>
                  </div>
                  <div class="ad-item" :class="{ on: lmOn }">
                    <span class="ad-dot"></span>
                    <div><b>LM Studio</b><small>{{ lmOn ? '已连接 · ' + lmCount + ' 个模型' : '未检测到（默认 127.0.0.1:1234）' }}</small></div>
                  </div>
                  <button class="btn sm ad-refresh" :disabled="aiChecking" @click="recheckLocal"><RefreshCw :size="12" :class="{ spin: aiChecking }" />检测本地服务</button>
                </div>
                <div class="local-llm-card card-glass" data-testid="local-llm-profiles">
                  <div class="llm-head">
                    <div><b>本地大模型搭配（V10.9-M）</b><small>不依赖云端、无 Token 费用；点击卡片填入下方 Base URL / 模型名，再点「保存 AI 配置」与「测试连接」。内存/显存不足会自动降级到离线规则。</small></div>
                    <span class="llm-pill">Ollama · LM Studio 已接入</span>
                  </div>
                  <div class="llm-grid">
                    <button v-for="lp in localLlmProfiles" :key="lp.id" type="button" class="llm-card" :class="{ on: localLlmProfile === lp.id }" :data-testid="'llm-profile-' + lp.id" @click="applyLocalModel(lp)">
                      <span class="llm-top"><b>{{ lp.name }}</b><em>{{ lp.badge }}</em></span>
                      <small class="llm-desc">{{ lp.desc }}</small>
                      <span class="llm-meta">{{ lp.size }} · {{ lp.ram }} · {{ lp.provider === 'ollama' ? 'Ollama' : 'LM Studio' }}</span>
                      <code>{{ lp.model }}</code>
                    </button>
                  </div>
                  <div v-if="localModelNotice" class="rec-probe ok" data-testid="local-model-notice">{{ localModelNotice }}</div>
                  <details class="llm-setup"><summary>本地模型安装与拉取命令（Windows / Linux / macOS）</summary><pre>{{ localLlmSetup }}</pre></details>
                  <div class="llm-hint">离线规则整理已在 V10.9-M 加强：12 学科识别、章节推断、错因链复盘与全学科同类题脚手架，零模型也可用。</div>
                </div>
                <div v-if="activeNow" class="ai-now-card" :class="activeNow.paid ? 'warn' : (activeNow.kind === 'offline' ? 'muted' : 'ok')">
                  <span class="anc-k">当前生效</span>
                  <div class="anc-main"><b>{{ activeNow.provider }}</b><span v-if="activeNow.model"> · {{ activeNow.model }}</span></div>
                  <span class="anc-cost">{{ activeNow.kind === 'offline' ? '离线 · 不产生费用' : activeNow.kind === 'manual' ? '复制桥接 · 不产生费用' : activeNow.cost }}</span>
                </div>

                <h3 class="sc-h">调用方式</h3>
                <div class="ai-modes">
                  <button v-for="m in aiModes" :key="m.id" class="ai-mode" :class="{ on: ai.mode === m.id }" @click="pickMode(m.id)">
                    <span class="am-radio"><Check v-if="ai.mode === m.id" :size="11" /></span><span class="am-name">{{ m.name }}<em class="am-badge" :class="m.id === 'deepseek' ? 'primary' : 'reserved'">{{ MODE_BADGE[m.id] || '预留接口' }}</em></span>
                    <small>{{ MODE_DESC[m.id] || '自定义模型提供方' }}</small>
                  </button>
                </div>
                <div class="ai-form" :class="{ disabled: formDisabled }">
                  <div class="af-row"><label>接口地址 Base URL</label><input v-model.trim="ai.baseUrl" class="field" :placeholder="basePlaceholder" :disabled="formDisabled" spellcheck="false" /></div>
                  <div class="af-row"><label>API Key</label><input v-model.trim="ai.apiKey" class="field" type="password" :placeholder="ai.mode === 'ollama' || ai.mode === 'lmstudio' ? '本地服务通常不需要填写' : '仅保存在本机，不会上传'" :disabled="formDisabled" autocomplete="off" /></div>
                  <div class="af-row"><label>默认模型</label><div class="af-model"><input v-model.trim="ai.model" class="field" placeholder="模型名称，例如 qwen2.5:7b" :disabled="formDisabled" spellcheck="false" /><button class="btn sm" :disabled="aiLoading || formDisabled" @click="fetchModels"><RefreshCw :size="12" :class="{ spin: aiLoading }" />拉取模型</button></div></div>
                  <div v-if="fetchedModels.length" class="af-models"><button v-for="m in fetchedModels" :key="m" :class="{ on: ai.model === m }" @click="ai.model = m">{{ m }}</button></div>
                  <div v-if="ai.mode === 'auto'" class="af-hint">自动模式会依次尝试：Ollama → LM Studio → 自定义接口 → DeepSeek → 火山方舟 → 离线整理。若想填写配置，请先选择对应的具体方式。</div>
                </div>
                <div v-if="ai.mode === 'manual'" class="ai-note"><ClipboardPaste :size="14" /> 复制桥接模式：点击右侧助手的任务后，会把整理好的提示词显示在对话里，复制给任意对话模型，再把结果粘回笔记即可，不自动外发内容。</div>
                <div v-else-if="ai.mode === 'offline'" class="ai-note"><WifiOff :size="14" /> 离线模式：使用内置规则在本地完成总结、知识点提取、错因分析与相似题生成，断网也能用，不产生任何费用。</div>

                <div class="ai-cost-note" :class="costInfo.tone"><Coins :size="13" /><span>{{ costInfo.text }}</span></div>
                <div class="ai-actions">
                  <button class="btn primary" @click="saveAi"><Save :size="14" />保存 AI 配置</button>
                  <button class="btn" :disabled="aiLoading || ai.mode === 'manual' || ai.mode === 'offline'" @click="testAi"><PlugZap :size="14" />测试连接</button>
                  <span class="ai-mode-now">当前生效：<b>{{ activeNow ? activeNow.provider + (activeNow.model ? ' · ' + activeNow.model : '') : (state.ai.modeTitle || ai.mode) }}</b></span>
                </div>
                <div v-if="testResult" class="ai-test-result" :class="{ ok: testResult.ok }"><span class="dot" :class="testResult.ok ? 'ok' : 'bad'"></span>{{ testResult.info || testResult.error }}</div>

                <h3 class="sc-h">任务模型分配</h3>
                <p class="sc-p">同一个提供方下，可以为不同任务指定不同模型（填写模型名称，或从已拉取的模型中选择）；留空则跟随上面的默认模型。适合「日常问答用快速模型、化学题解析用推理模型」这类组合。</p>
                <div class="task-models">
                  <div v-for="t in TASK_SLOTS" :key="t.key" class="tm-row">
                    <div class="tm-label"><b>{{ t.label }}</b><small>{{ t.desc }}</small></div>
                    <input v-model.trim="taskModels[t.key]" class="field tm-input" list="tm-models" :disabled="formDisabled" :placeholder="'跟随默认模型' + (ai.model ? '（' + ai.model + '）' : '')" spellcheck="false" />
                  </div>
                  <datalist id="tm-models"><option v-for="m in allModelOptions" :key="m" :value="m"></option></datalist>
                </div>
                <div v-if="formDisabled" class="af-hint">任务模型分配按具体提供方分别保存；请先选择 Ollama / LM Studio / 自定义接口 / DeepSeek / 火山方舟后再填写。</div>

                <h3 class="sc-h">AI 定时归档</h3>
                <p class="sc-p">截图收进来的题目先保存到本地并进入后台队列，不跳转主窗口、不打断当前屏幕；AI 按设定周期在后台逐题整理重点、关联知识、易错提醒、自测与错题，并按已有文件夹与标签直接归类（仅处理新增且尚未 AI 整理过的笔记，不会重复整理旧笔记，减少 token 消耗；用户手动改过的标题、学科、文件夹、标签不会被 AI 覆盖）。双击或点击题目可随时在笔记里手动「AI 整理」。</p>
                <div class="archive-card card-glass" data-testid="archive-settings">
                  <div class="ar-row">
                    <label class="ar-toggle">
                      <input v-model="archiveForm.enabled" type="checkbox" @change="saveArchiveSettings" />
                      <span><b>开启截图后 AI 定时整理与归档</b><small>关闭后截图不再自动调用 AI；仍可在笔记右上角手动点「AI 整理」</small></span>
                    </label>
                  </div>
                  <div class="ar-row ar-controls">
                    <label class="ar-label">归档周期</label>
                    <select v-model.number="archiveForm.intervalMin" class="field ar-select" data-testid="archive-interval" @change="saveArchiveSettings">
                      <option v-for="m in ARCHIVE_INTERVALS" :key="m" :value="m">每 {{ m }} 分钟</option>
                    </select>
                    <button class="btn sm" data-testid="archive-run-now" :disabled="archiveBusy || !archivePendingCount" @click="archiveNow">
                      <RefreshCw :size="12" :class="{ spin: archiveBusy }" />{{ archiveBusy ? '正在归档…' : '立即归档' }}
                    </button>
                  </div>
                  <div class="ar-status" data-testid="archive-status">
                    <span>待归档 <b>{{ archivePendingCount }}</b> 篇</span>
                    <span>上次归档：{{ archiveLastText }}</span>
                    <span>下次归档：{{ archiveCountdown }}</span>
                    <span v-if="state.aiArchive.processed">累计已归档 {{ state.aiArchive.processed }} 篇</span>
                  </div>
                  <div v-if="state.aiArchive.lastSummary" class="af-hint">最近一次：{{ state.aiArchive.lastSummary }}<template v-if="state.aiArchive.lastError">（{{ state.aiArchive.lastError }}）</template></div>
                  <div v-if="archiveNotice" class="af-hint ar-notice">{{ archiveNotice }}</div>
                </div>
                <div class="ai-note"><ShieldCheck :size="14" /> 关于已有 ChatGPT 订阅：能否通过本地工具调用取决于该工具提供的授权方式及服务条款，不能直接保证免费调用；StudyMoon 不会保存第三方账号密码，也不会绕过任何服务条款。</div>
              </section>

              <!-- 数据 -->
              <section v-else-if="tab === 'data'">
                <h3 class="sc-h">V8 数据迁移</h3>
                <div class="mig-card card-glass">
                  <div class="mig-left">
                    <span class="mig-ico"><ShieldCheck :size="19" /></span>
                    <div>
                      <b v-if="state.migration">已从 V8 迁移 {{ state.migration.count }} 条学习记录</b>
                      <b v-else>首次启动会自动备份并迁移 V8 数据</b>
                      <small v-if="state.migration">迁移时间：{{ state.migration.migratedAt }} · 原文件完整保留 · 备份：{{ state.migration.backup }}</small>
                      <small v-else>旧笔记、图片与 AI 配置会被复制到 V9，原始文件不做任何修改。</small>
                    </div>
                  </div>
                  <div class="mig-stats"><span><b>{{ state.notes.length }}</b> 笔记（含回收站）</span><span><b>{{ state.folders.length }}</b> 文件夹</span><span><b>{{ state.mistakes.length }}</b> 错题</span></div>
                </div>
                <div class="safety-list">
                  <div><CheckCircle2 :size="13" /> 首次启动自动备份 V8 数据，复制迁移旧笔记并保留原文件</div>
                  <div><CheckCircle2 :size="13" /> 停顿后自动保存，连续编辑自动合并历史版本（最多 40 版）</div>
                  <div><CheckCircle2 :size="13" /> 删除的笔记进入回收站，可恢复或彻底删除</div>
                  <div><CheckCircle2 :size="13" /> 支持 Markdown、PDF、图片导出与完整数据备份 / 恢复</div>
                  <div><CheckCircle2 :size="13" /> 不默认开机启动；桌宠、学习计时与笔记模块可独立运行与关闭</div>
                </div>
                <h3 class="sc-h">数据位置</h3>
                <div class="data-path">
                  <FolderOpen :size="15" /><code>{{ state.paths.dataDir || 'LocalAppData\\StudyTrackerV2\\notes' }}</code>
                  <button class="btn sm" @click="openDataDir"><ExternalLink :size="12" />打开数据目录</button>
                </div>
                <h3 class="sc-h">备份与恢复</h3>
                <div class="data-actions">
                  <button class="btn" @click="backupData"><Archive :size="14" />完整备份</button>
                  <button class="btn" @click="doRestore"><RotateCcw :size="14" />从备份恢复</button>
                  <button class="btn" @click="exportAllMd"><FileDown :size="14" />导出全部笔记 Markdown</button>
                </div>
                <p class="sc-p small">完整备份会把 SQLite 数据库、笔记图片、历史版本、错题本与设置打包为 zip；恢复前会再次提示，并自动保留当前数据快照。</p>
              </section>

              <!-- 关于 -->
              <section v-else>
                <div class="about-hero">
                  <div class="ah-logo"><Moon :size="26" /></div>
                  <div><h2>StudyMoon V12.1.0</h2><p>星月陪学 · AI 智能学习工作台（笔记页面直接手绘 · 独立画板选择 · 无限画布底图同步缩放 · 资料库 PDF / Word 与外部模型智能切题 · 题目与纯知识点区分 · 自定义学科与拖拽归类 · 按学习阶段默认分类 · 版本更新公告）</p></div>
                  <span class="ah-ver">12.1.0</span>
                </div>
                <div class="ob-replay card-glass" style="margin-bottom:12px">
                  <div class="ob-replay-item"><div><b>V12.1.0 更新公告</b><small>查看本地 PP-OCRv6 升级为全入口主引擎、外部 OCR 降为对照/兜底、三档识别策略与设置文案同步等更新内容</small></div><button class="btn sm primary" data-testid="settings-open-whatsnew" @click="openAnnouncement"><Sparkles :size="12" />查看公告</button></div>
                </div>
                <h3 class="sc-h">新手引导与界面速览</h3>
                <div class="ob-replay card-glass">
                  <div class="ob-replay-item"><div><b>重新打开新手引导</b><small>6 步详细引导：DeepSeek API 配置、自动配置识别引擎、新功能速览、学习与隐私、完成页</small></div><button class="btn sm" data-testid="settings-replay-onboarding" @click="replayOnboarding"><Sparkles :size="12" />打开引导</button></div>
                  <div class="ob-replay-item"><div><b>观看界面功能导览</b><small>跟随 11 步聚光灯认识侧栏、截图收题、星月助手、编辑器、画板、学习时间、学习/画板小窗、图片批注与设置</small></div><button class="btn sm" data-testid="settings-replay-tour" @click="replayTour"><CircleHelp :size="12" />开始导览</button></div>
                </div>
                <h3 class="sc-h">技术架构</h3>
                <div class="tech-chips">
                  <span>C# 原生宿主</span><span>WebView2</span><span>Vue 3</span><span>Tiptap 块编辑</span><span>Canvas 2D 画板</span><span>KaTeX + mhchem</span><span>SQLite + FTS5</span><span>FSRS 4.5</span><span>本地 AI 桥接（SSE / NDJSON）</span><span>学习检测状态机</span>
                </div>
                <p class="sc-p">所有前端资源随程序本地打包，基础功能无需联网；运行环境依赖 WebView2 Runtime，安装与启动时会自动检测。</p>
                <h3 class="sc-h">开发阶段</h3>
                <div class="roadmap">
                  <div v-for="r in ROADMAP" :key="r.stage" class="rm-row" :class="r.state">
                    <span class="rm-stage">{{ r.stage }}</span>
                    <span class="rm-main"><b>{{ r.title }}</b><small>{{ r.desc }}</small></span>
                    <span class="rm-tag">{{ r.tag }}</span>
                  </div>
                </div>
                <h3 class="sc-h">核心目标</h3>
                <p class="sc-p">保留桌宠陪伴、学习检测与时间统计的原有特色，把学习整理模块重构为「Notion 的编辑体验 + Obsidian 的知识管理 + Goodnotes 的手写体验 + Linear 的界面动画」，让记录、画图、错题复习与搜索在断网环境下依然顺畅。</p>
              </section>
            </div>
          </div>
          <footer class="sm-foot">
            <span class="sm-foot-tip"><Info :size="12" /> 设置会自动保存到本地数据库</span>
            <button class="btn primary" @click="close">完成</button>
          </footer>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, reactive, computed, watch, onMounted, onBeforeUnmount } from 'vue'
import {
  Settings, X, Palette, FileText, Keyboard, Bot, Database, Info, Check, Layers, Sparkles, ScanLine, ClipboardCopy,
  RefreshCw, ClipboardPaste, WifiOff, Save, PlugZap, ShieldCheck, CheckCircle2, FolderOpen, ExternalLink, Archive, RotateCcw,
  FileDown, Moon, CircleHelp, Clock3, Coins, Cpu, FlaskConical, GitMerge, Activity, Wand2, Trash2, Plus
} from 'lucide-vue-next'
import {
  state, updateUi, saveSettings, saveShortcuts, saveAiConfig, aiTest, aiFetchModels, refreshAiStatus, studyMakeup,
  backupData, restoreBackup, openDataDir, exportAllMd, studyBehaviorCorrect, runAiArchiveNow, openOnboarding, startFeatureTour,
  setStudyStage, subjectList, openAnnouncement, confirmDialog
} from '../store.js'
import { STUDY_STAGES, STAGE_GROUP_LABELS, stageGroupOf } from '../lib/stages.js'
import { imeEnter } from '../lib/ime.js'
import { CONTEXT_META } from '../lib/studyTime.js'
import { ENGINE_CATALOG, ENGINE_PROFILES, mergeServerProfiles, catalogById, catalogLabel, applyProfileTargetUrls, profileSetupText, loadSavedProfileId, saveProfileId } from '../lib/engineProfiles.js'
import { LOCAL_LLM_PROFILES, LOCAL_LLM_SETUP, saveLocalLlmProfile, loadLocalLlmProfile } from '../lib/localLlmProfiles.js'
import { call } from '../lib/bridge.js'
import { renderTex } from '../lib/tex.js'
import MathText from './MathText.vue'
import PetSettings from './PetSettings.vue'

const TABS = [
  { id: 'appear', label: '外观与动效', icon: Palette },
  { id: 'edit', label: '编辑与布局', icon: FileText },
  { id: 'study', label: '学习检测', icon: Clock3 },
  { id: 'pet', label: '桌宠 / 悬浮球', icon: Moon },
  { id: 'models', label: '模型内核', icon: Cpu },
  { id: 'shortcuts', label: '快捷键', icon: Keyboard },
  { id: 'ai', label: 'AI 模型', icon: Bot },
  { id: 'data', label: '数据与迁移', icon: Database },
  { id: 'about', label: '关于 V12', icon: Info }
]
function stageHint(st) {
  const g = stageGroupOf(st)
  return STAGE_GROUP_LABELS[g] || g
}
async function applyStage(st) {
  await setStudyStage(st)
}
const MODE_DESC = {
  auto: '优先本地，其次已配置接口', gpt: '本机代理 / OpenAI 兼容', ark: '预留接口 · 火山方舟', manual: '零配置复制提示词', deepseek: '官方接口 · 当前完整接入',
  ollama: '本地已接入 · 本机 Ollama', lmstudio: '本地已接入 · 本机 LM Studio', custom: '兼容接口 · OpenAI 兼容地址', offline: '内置规则 · 断网可用'
}
const MODE_BADGE = { deepseek: '已接入', ark: '预留接口', ollama: '本地已接入', lmstudio: '本地已接入', custom: '兼容接口', auto: '本地优先', manual: '不联网', offline: '不联网' }
const localLlmProfiles = LOCAL_LLM_PROFILES
const localLlmSetup = LOCAL_LLM_SETUP
const localLlmProfile = ref(loadLocalLlmProfile())
const localModelNotice = ref('')
function applyLocalModel(lp) {
  if (!lp) return
  ai.mode = lp.provider
  ai.baseUrl = lp.baseUrl
  ai.model = lp.model
  ai.apiKey = ''
  localLlmProfile.value = lp.id
  saveLocalLlmProfile(lp.id)
  if (lp.tasks) { for (const k of Object.keys(taskModels)) taskModels[k] = lp.tasks[k] !== undefined ? lp.tasks[k] : '' }
  fetchedModels.value = []
  localModelNotice.value = `已填入本地搭配「${lp.name}」：${lp.baseUrl} · ${lp.model}。请确认 Ollama / LM Studio 已启动并已拉取该模型，再点击「保存 AI 配置」和「测试连接」。`
}
const DEFAULTS = {
  auto: { baseUrl: '', model: '' },
  gpt: { baseUrl: 'http://127.0.0.1:8317/v1', model: 'gpt-4o-mini' },
  ark: { baseUrl: 'https://ark.cn-beijing.volces.com/api/v3', model: 'doubao-1-5-pro-32k' },
  deepseek: { baseUrl: 'https://api.deepseek.com', model: 'deepseek-flash' },
  ollama: { baseUrl: 'http://127.0.0.1:11434', model: 'qwen2.5:7b' },
  lmstudio: { baseUrl: 'http://127.0.0.1:1234/v1', model: 'local-model' },
  custom: { baseUrl: '', model: '' },
  manual: { baseUrl: '', model: '' },
  offline: { baseUrl: '', model: '' }
}
const ROADMAP = [
  { stage: 'V9.0', title: '新工作区、三栏布局、主题、动画、富文本编辑、数据迁移', state: 'done', tag: '已完成' },
  { stage: 'V9.1', title: '新画板、手写、图片批注、图形工具、笔迹保存', state: 'done', tag: '已完成' },
  { stage: 'V9.2', title: '公式、化学式、知识卡片、错题本、快捷截图', state: 'done', tag: '已完成' },
  { stage: 'V9.3', title: '全局搜索、版本历史、复习系统、性能优化', state: 'done', tag: '已完成' },
  { stage: 'V9.4', title: '恢复学习检测：WPS / PDF / StudyMoon / ChatGPT 分类计时与空闲分级', state: 'done', tag: '已完成 · V10 先行' },
  { stage: 'V10.0', title: 'B 方案本地 AI 桥接、模型管理中心、流式对话与离线降级', state: 'done', tag: '已完成' },
  { stage: 'V10.1-M', title: '模型内核：M4 学习行为、M6 置信度融合、M2 化学表达式解析器', state: 'done', tag: '已完成' },
  { stage: 'V10.2.1-M', title: '识别设置中心三档模式、外部引擎适配层、M1 版面结构、M2 外部公式复核、M3 画板手写识别、M5 本地语义与题目结构分析', state: 'done', tag: '已完成' },
  { stage: 'V10.3-M', title: '重点/关联/易错/自测/错题全链路公式渲染、截图后 AI 自动整理（按任务模型槽位）、内置本地识别网关自动配置、侧栏滚动与 AI 输出防跳动修复', state: 'done', tag: '已完成' },
  { stage: 'V10.3.1-M', title: '参考答案默认收起、截图提交后台收集不跳转主窗口、AI 定时归档题目与知识点（队列持久化 / 周期可选 / 立即归档 / 状态栏进度）', state: 'done', tag: '已完成' },
  { stage: 'V10.4-M', title: '首次启动新手引导（DeepSeek API 配置与测试、识别引擎自动配置）、聚光灯界面导览与重播入口、画板跟手性与顺手操作优化（压感 / 稳定 / 局部橡皮 / 手势 / 快捷键）', state: 'done', tag: '已完成' },
  { stage: 'V10.5-M', title: '架构升级：外部引擎结果缓存与后台任务管线、向量按模型分桶与过期检测、手写词组/分类校准、自动备份与数据保护、多关键词加权搜索 2.0、外部引擎 Python 服务模板', state: 'done', tag: '已完成' },
  { stage: 'V10.6-M', title: '识别链路与外部库升级：根地址自动补全端点、外部 OCR 优先与增强图、系统/外部 OCR 对照切换、外部公式候选一键采用、外部增强重识别、存疑暂停提交、RapidOCR/PaddleOCR 适配与安装助手', state: 'done', tag: '已完成' },
  { stage: 'V10.6.1-M', title: '全局公式与上下标渲染适配：统一 MathText 渲染管线覆盖截图对照/外部公式候选/AI 正文与消息/侧栏/顶栏/首页/搜索/历史/复习/错题/设置测试台/画板候选/学习卡片，并支持标题输入实时公式预览', state: 'done', tag: '已完成' },
  { stage: 'V10.9-M', title: '安全加固发布版：API Key DPAPI 加密存储、WebView2 禁用 DevTools 与远程调试、导航/消息来源锁定、严格 CSP、本地网关会话令牌与来源校验、ZIP 安全解压、远程接口强制 HTTPS 与 TLS 1.2', state: 'done', tag: '已完成' },
  { stage: 'V12.1.0', title: '本地 PP-OCRv6 升级为全入口主引擎：截图 / Alt+Q 摘录 / 拍照文档 / PDF 单页 / 资料库扫描 PDF 均先跑 PP-OCRv6 medium→small→v4（非空且乱码率正常即直接采用），失败/空/乱码才回退 Windows OCR 多版本；外部 OCR 降为对照/兜底且默认不再优先，保留外部对照候选可切换；三档模式矩阵、识别设置说明与保存提示同步更新', state: 'done', tag: '当前版本' },
  { stage: 'V12.0.0', title: '扫描 PDF 批量 fast 链路接入本地 PaddleOCRSharp 6.2.0（PP-OCRv6 medium 高精度），缺模型/失败自动回退 Windows OCR；已链接外部模型时对 OCR 文本分批纠错并公式 LaTeX 化；大文件导入提速与界面流畅度：4MB 切片异步上传 / 宿主文件缓冲 / 分片读取增大 / 解析进度节流与主线程让出 / 学科审计复用 / 大纲与整理清单渐进渲染；解题模式默认收起原题目照片，保留展开与点击放大入口', state: 'done', tag: '已发布' },
  { stage: 'V11.11.0', title: '总结/整理图文错配 P0 修复（有 OCR 也发原图、原题保护、逐题隔离、长文分段、一致性校验）、提问浮窗迷你/折叠/自适应、喂食冷却失败不播成功、五零食数值与库存闭环、行走转身停步与吃零食动画', state: 'done', tag: '已发布' },
  { stage: 'V11.10.0', title: '真实皮肤移植与分层窗口：13 套桌宠皮肤——原版蓝鲸三视图 + 8 色 dsh-pet-indesktop 独立插画（深海蓝 / 樱花粉 / 薄荷绿 / 暮光紫 / 焦糖金 / 雪白银 / 墨黑 / 余烬红）+ 3 套 jyn 女仆鲸鱼娘 + 狗尾巴草 13 轨帧动画；桌宠窗口升级分层窗口逐像素透明与边缘抗锯齿；旧 amber 存档自动迁移至 caramel，未知皮肤回退原版', state: 'done', tag: '已发布' },
  { stage: 'V11.9.0', title: '桌宠工作室皮肤改版：原版蓝鲸 / 樱花粉 / 薄荷青 / 琥珀金四款配色一键切换并实时预览；移除旧信息气泡（余额 / 用量 / 学习 / 台词轮播与刷新频率）与冗余形态、头像上传 UI；缩放三档对齐 dafeiyu-pet（小 ≈187px / 中 ≈238px / 大 ≈306px），新增鼠标穿透与开机自启；右键菜单对齐上游（模式 / 大小 / 皮肤 / 设置 Key / 查看天气 / 显示隐藏 / 回到屏幕内 / 鼠标穿透 / 窗口置顶 / 开机自启 / 退出）；保留提问入口、专注番茄钟、四维养成、学习寄语与本地皮肤包扩展', state: 'done', tag: '已发布' },
  { stage: 'V11.8.0', title: '鲸鱼娘完整功能对齐 dafeiyu-pet：三模式（自由散步 / 跟随鼠标 / 原地待着）；双击零食盘 5 种食物与专属台词，单击、拖拽、说句话均有对应反应；思维链心声以灰色斜体气泡呈现；上游风格白底圆角 + 尾巴气泡；转向交叉淡化、加减速惯性与待机小动作；接入 wttr.in 天气查询，CPU / 内存 / GPU 温度过高时鲸鱼娘气泡提醒', state: 'done', tag: '已发布' },
  { stage: 'V11.7.0', title: '鲸鱼娘·大肥鱼形态：MIT 许可移植自 GitHub 1190fasheqi/dafeiyu-pet 的正面 / 侧面 / 背面透明三视图，作为默认形态；待机自由散步并按朝向切换三视图，摸头蹦跳、吃白饭、睡觉 Zzz、专注、被甩晕等随状态动作；旧存档 classic 自动迁移到 whale，原经典悬浮球 / 迷你胶囊 / 圆月团子 / 专注进度环四形态仍可手动切换；新增「自由散步」偏好开关（默认开启）', state: 'done', tag: '已发布' },
  { stage: 'V11.6.1', title: '高 DPI 与桌宠轮廓修复：桌宠四形态、信息气泡与命中区域按系统缩放（DeviceDpi / 96）等比放大，修复 150% 等高分屏下桌宠偏小、气泡多行文字重叠的排版问题；修复桌宠窗口轮廓并集计算，消除经典悬浮球 / 圆月团子中心透明空洞、头像不显示与中心点击穿透', state: 'done', tag: '已发布' },
  { stage: 'V11.6.0', title: '桌宠工作室全面升级：四种形态（经典悬浮球 / 迷你胶囊 / 圆月团子 / 专注进度环）与实时预览；摸头、喂饭计数、拎起甩飞与边缘磁吸、专注番茄钟（5–120 分钟）、四维养成（心情 / 精力 / 饱腹 / 亲密度）、全屏自动隐藏与省电降帧、7 场景自定义台词与离线敏感词检查、本地皮肤包导入、多行信息气泡与五态降级；宿主桌宠窗体拆分为 15 个模块并新增 16 个 RPC，414 条纯逻辑断言、37 项界面冒烟与 WinMD 编译全部通过', state: 'done', tag: '已完成' },
  { stage: 'V11.5.0', title: '桌宠信息气泡与全局公式识别：悬浮球气泡显示模型余额 / 今日已用与花费 / 学习计时并支持自定义头像；识别策略全局化（外部公式引擎 → 本地引擎 → 系统 OCR 自动择优与无损降级），LaTeX 归一化覆盖 Å / 分式 / 分段函数 / 离子电荷并修复单位斜杠与日期误伤；全应用全链路审计修复 70+ 处 UI、交互、数据与性能问题', state: 'done', tag: '已完成' },
  { stage: 'V11.4.1', title: '更顺手的 AI 浮窗与批注画板：AI 解题窗可拖动 / 缩放 / 收起 / 停止回答；批注画板长图自适应、原题与书写视图聚焦、直接拖入多张参考图；独立窗口记住位置与大小', state: 'done', tag: '已完成' },
  { stage: 'V11.3.0', title: '全面体验优化：全站原生确认/输入框升级为应用内统一弹窗（键盘可达、危险态、焦点回归）；刷题新增答题卡总览与快速跳题、A–H/1–8 选选项、Enter 提交、方向键切题、R/Space 显隐答案、空答案防护与防重复提交；修复作答后无法隐藏参考答案；补齐 Ctrl+, 设置快捷键、启动页动态版本、Toast 悬停暂停与无障碍播报、右键菜单异步异常提示', state: 'done', tag: '历史版本' },
  { stage: 'V11.2.0', title: '多维学习场景识别：进程 + 浏览器地址栏域名/路径/搜索词 + 标题 + 自定义规则联合判定；AI 对话站点/客户端归入 AI 学习问答，学习通/MOOC/知网/arXiv/IEEE/LeetCode/菜鸟教程/教育域名/B站课堂/公开课归入学习网页，微信/QQ/飞书/钉钉等聊天、网页浏览、工作办公、娱乐游戏不再计入学习时长；设置页新增识别依据诊断、自定义规则与当前窗口快选，时间视图新增学习网页明细与今日非学习场景停留', state: 'done', tag: '历史版本' },
  { stage: 'V11.1.0', title: '全站右键菜单与快捷交互：放开默认右键并重做统一菜单 UI；笔记格式与页面操作、资料阅读/PDF 缩放、刷题题干与选项、草稿纸、手写画板、错题本、侧栏笔记/文件夹/学科/标签、AI 回答及所有输入框均提供场景化菜单；菜单支持图标/说明/快捷键/勾选/禁用/危险态、↑↓ Enter Esc 键盘导航与边缘翻转', state: 'done', tag: '历史版本' },
  { stage: 'V11.0.9', title: '阅读位置记忆：笔记按篇记住滚动位置；资料按份记住阅读/刷题/整理模式、页码、缩放、当前题目与滚动断点，刷题按题分别记忆；左侧栏折叠与滚动、错题本筛选排序搜索、时间视图区间与模式、工作区页面与筛选记忆；首页新增「继续上次资料」', state: 'done', tag: '已完成' },
  { stage: 'V11.0.8', title: '草稿板书写与缩放优化：放大草稿板只增加书写面积，已有笔迹保持原大小与位置；新增 50%–300% 缩放（工具栏按钮 / Ctrl+滚轮 / 重置视图）与画布平移（移动工具 / 鼠标中键）；画笔粗细与橡皮大小拆分为两个独立滑杆并分别记忆', state: 'done', tag: '已完成' },
  { stage: 'V11.0.7', title: '草稿板自动吸附与无按钮交互：拖动悬浮草稿板到题目下方虚线吸附区，松手自动吸附停靠；停靠态按住标题直接拖出悬浮；双击标题栏回到右下角默认位置；移除三个按钮，保留位置/大小/吸附记忆、按题笔迹与作答后「下一题」按钮', state: 'done', tag: '已完成' },
  { stage: 'V11.0.6', title: '悬浮草稿板与刷题流程优化：草稿板可拖动、可缩放，支持吸附回题目下方或拖出悬浮；位置、大小、吸附状态与开合全局记忆；切到下一题停在原位并显示空白草稿，切回上一题恢复该题笔迹；作答完成后结果区左侧提供醒目的「下一题」按钮', state: 'done', tag: '已完成' },
  { stage: 'V11.0.5', title: '刷题判分与重新整理修复：选择题答案强制归一为选项字母，AI 长推导不再写入答案位；作答后重新整理自动按原作答重判并同步错题本；AI 未给出选项字母自动二次追问；旧资料坏答案与错误进度自动修复', state: 'done', tag: '已完成' },
  { stage: 'V11.0.4', title: '全面巡检稳定性修复：存在文件夹时左侧导航崩溃、自动保存竞态与切笔记丢最后一笔 / 串写、删除笔记后标题与重启选中错位、删除文件夹撤销残留、备份漏存未保存内容、拖入资料遮罩卡住、失焦切后台前自动保存；补齐折叠图标导入', state: 'done', tag: '已完成' },
  { stage: 'V11.0', title: '笔记页面直接手绘（铅笔/钢笔/荧光笔/橡皮/撤销/清空）与独立画板选择 UI；修复无限画布+底图随世界坐标缩放平移；资料库 PDF / Word 与外部模型智能切题（失败自动回退本地、题目识别模型槽位）；整理页滚动修复、答案解析同步刷题页、刷题页单题/全部整理与草稿画笔；题目/纯知识点自动识别与手动切换（报告编号章节不误判）；自定义学科、笔记拖入学科、学科拖入文件夹；按大一至大四/高中/初中提供默认学科分类；版本更新公告', state: 'done', tag: '已完成' }
]
const TASK_SLOTS = [
  { key: 'chat', label: '日常问答', desc: '快速模型：追问、快捷提问' },
  { key: 'solve', label: '化学题解析', desc: '推理模型：原题解析、解释、相似题' },
  { key: 'parse', label: '题目识别', desc: '长上下文模型：解析 PDF / Word 试卷，切分题目、选项与知识点（留空则跟随默认模型）' },
  { key: 'organize', label: '笔记整理', desc: '长上下文模型：总结笔记、提取知识点' },
  { key: 'vision', label: '截图识题', desc: '多模态模型：OCR 文本丢失时直接解析题目截图（需支持图片输入）' },
  { key: 'tag', label: '标签与分类', desc: '轻量本地模型：为知识整理与自动分类预留' }
]
const ARCHIVE_INTERVALS = [1, 3, 5, 10, 15, 30]

const open = computed(() => !!state.modals.settings)
const tab = ref('appear')
const animationsOn = computed({
  get() { return !(state.ui.reducedMotion || state.settings.animations === false) },
  // reducedMotion 是启动时回读的持久化键（store.js 启动映射），animations 保留向后兼容；两者一起写，避免设置能存却不生效
  set(v) { updateUi({ reducedMotion: !v }); saveSettings({ reducedMotion: !v, animations: !!v }) }
})
const dailyLimit = ref(state.settings.dailyReviewLimit || 20)
const captureKey = ref(state.settings.shortcuts?.capture || 'Alt+Q')
const selectionKey = ref(state.settings.shortcuts?.selection || 'Alt+Shift+S')
const savingKeys = ref(false)

// ---- study detection settings (V9.4)
const sd = reactive({ enabled: true, wps: true, pdf: true, studymoon: true, aiChat: true, webStudy: true, chatgpt: true, customRules: [], idleObserve: 60, idleRemind: 180, idlePause: 300, entertainmentPause: true, petHints: true })
const RULE_TYPES = { domain: '域名', keyword: '关键词', process: '进程' }
const RULE_CATS = [['web_study', '学习网页 / 在线课程'], ['chatgpt', 'AI 学习问答'], ['chat', '聊天沟通'], ['browse', '网页浏览'], ['work', '工作办公'], ['entertainment', '娱乐游戏'], ['other', '其他应用']]
const ruleForm = reactive({ type: 'domain', match: '', category: 'web_study', label: '' })
const ruleHint = ref('')
function ruleCatLabel(cat) { const hit = RULE_CATS.find(r => r[0] === cat); return hit ? hit[1] : cat }
function cleanRules(arr) {
  return (Array.isArray(arr) ? arr : []).map(r => ({ type: String((r && r.type) || 'domain'), match: String((r && r.match) || '').trim(), category: String((r && r.category) || 'web_study'), label: String((r && r.label) || '').trim() })).filter(r => r.match)
}
function loadStudyForm() {
  const cur = state.settings.studyDetect || {}
  for (const k of Object.keys(sd)) if (cur[k] != null && k !== 'customRules') sd[k] = cur[k]
  sd.aiChat = cur.aiChat != null ? !!cur.aiChat : (cur.chatgpt != null ? !!cur.chatgpt : true)
  sd.chatgpt = sd.aiChat
  sd.customRules = cleanRules(cur.customRules)
}
function clampInt(v, min, max, def) { const n = Math.round(Number(v)); return isFinite(n) ? Math.max(min, Math.min(max, n)) : def }
function commitStudyDetect() {
  const payload = {
    enabled: !!sd.enabled, wps: !!sd.wps, pdf: !!sd.pdf, studymoon: !!sd.studymoon,
    aiChat: !!sd.aiChat, webStudy: !!sd.webStudy, chatgpt: !!sd.aiChat,
    customRules: cleanRules(sd.customRules),
    idleObserve: clampInt(sd.idleObserve, 5, 3600, 60), idleRemind: clampInt(sd.idleRemind, 10, 7200, 180),
    idlePause: clampInt(sd.idlePause, 15, 14400, 300), entertainmentPause: !!sd.entertainmentPause, petHints: !!sd.petHints,
    behavior: { ...((state.settings.studyDetect && state.settings.studyDetect.behavior) || {}) }
  }
  if (payload.idleRemind < payload.idleObserve) payload.idleRemind = payload.idleObserve
  if (payload.idlePause < payload.idleRemind + 5) payload.idlePause = payload.idleRemind + 5
  Object.assign(sd, payload)
  state.settings.studyDetect = { ...(state.settings.studyDetect || {}), ...payload }
  saveSettings({ studyDetect: payload })
}
function addRule() {
  const match = String(ruleForm.match || '').trim()
  if (!match) { ruleHint.value = '请先填写要匹配的域名、关键词或进程名'; return }
  const rule = { type: ruleForm.type, match, category: ruleForm.category, label: String(ruleForm.label || '').trim() }
  if (!Array.isArray(sd.customRules)) sd.customRules = []
  const i = sd.customRules.findIndex(r => r.type === rule.type && String(r.match).toLowerCase() === match.toLowerCase())
  if (i >= 0) sd.customRules.splice(i, 1, rule)
  else sd.customRules.unshift(rule)
  ruleForm.match = ''; ruleForm.label = ''
  ruleHint.value = `已添加规则：${RULE_TYPES[rule.type]}「${rule.match}」→ ${ruleCatLabel(rule.category)}`
  commitStudyDetect()
}
function removeRule(idx) {
  if (!Array.isArray(sd.customRules)) return
  const [r] = sd.customRules.splice(idx, 1)
  ruleHint.value = r ? `已删除规则「${r.match}」` : ''
  commitStudyDetect()
}
function quickRule(cat) {
  const st = state.study || {}
  const host = String(st.currentHost || '').trim()
  const proc = String(st.currentProcess || '').trim()
  const title = String(st.currentPageTitle || '').trim()
  let type = '', match = ''
  const browserProc = /^(chrome|msedge|firefox|brave|opera|360se|360chrome|qqbrowser|quark|arc|safari|iexplore)$/i.test(proc)
  if (host) { type = 'domain'; match = host }
  else if (proc && !browserProc) { type = 'process'; match = proc }
  else if (title) { type = 'keyword'; match = (title.split(/\s[-_|–—]\s/)[0] || title).trim().slice(0, 20) }
  if (!type || !match) { ruleHint.value = '未读到当前窗口信息，请先切到目标窗口停留 1–2 秒再回来'; return }
  ruleForm.type = type; ruleForm.match = match; ruleForm.category = cat; ruleForm.label = cat === 'browse' ? '已忽略' : ruleCatLabel(cat)
  addRule()
  ruleHint.value = `已按当前窗口添加：${RULE_TYPES[type]}「${match}」→ ${ruleCatLabel(cat)}`
}
function stepSd(key, d) { const lim = key === 'idleObserve' ? [5, 3600] : key === 'idleRemind' ? [10, 7200] : [15, 14400]; sd[key] = clampInt((Number(sd[key]) || 0) + d, lim[0], lim[1], 60); commitStudyDetect() }
const STUDY_LABELS = { active: '正在计时', observing: '观察中（暂无操作）', remind: '等待确认（桌宠已提醒）', confirm: '已暂停 · 待确认或补记', 'paused-entertainment': '已暂停 · 娱乐 / 游戏', 'paused-chat': '已暂停 · 聊天沟通', 'paused-browse': '已暂停 · 网页浏览', 'paused-work': '已暂停 · 工作办公', 'paused-other': '已暂停 · 非学习应用', 'paused-chatgpt-disabled': '未启用 AI 学习问答计时', 'paused-web-disabled': '未启用学习网页计时', locked: '已锁屏 · 暂停计时', suspended: '系统休眠 · 暂停计时', disabled: '学习检测已关闭', idle: '待机中' }
const studyStateLabel = computed(() => STUDY_LABELS[state.study.detectState] || '等待检测…')
const studyTone = computed(() => {
  const s = state.study.detectState
  if (s === 'active') return 'ok'
  if (s === 'observing' || s === 'remind') return 'warn'
  if (s === 'disabled') return 'off'
  return 'muted'
})
const studyNowDetail = computed(() => {
  const s = state.study
  if (!s.detectState) return '宿主启动后每秒检测前台应用与最后输入时间'
  const app = s.currentApp || (s.currentCategory ? '学习场景' : '桌面')
  const idle = s.idleSeconds != null ? ` · 已 ${s.idleSeconds} 秒无键鼠输入` : ''
  const src = s.matchSource ? ` · ${s.matchSource}${s.matchReason ? '：' + s.matchReason : ''}` : ''
  const host = s.currentHost ? ` · ${s.currentHost}` : ''
  return `当前场景：${s.currentScene || s.currentCategoryLabel || '无学习场景'}（${app}${host}）${src}${idle}`
})
const studyTodayMinutes = computed(() => Math.round((Number(state.study.todaySeconds) || 0) / 60))
const STUDY_CATS = [['studymoon', 'StudyMoon 整理笔记'], ['wps', 'WPS 文档做题'], ['pdf', 'PDF 阅读'], ['chatgpt', 'AI 学习问答'], ['web_study', '学习网页 / 在线课程']]
const contextRows = computed(() => {
  const ctx = state.study.todayContext || {}
  const rows = CONTEXT_META.map(c => ({ ...c, sec: Math.max(0, Number(ctx[c.key]) || 0) })).filter(c => c.sec > 0)
  const max = Math.max(1, ...rows.map(r => r.sec))
  return rows.sort((a, b) => b.sec - a.sec).map(c => ({ ...c, text: fmtDur(c.sec), pct: Math.max(4, Math.round(c.sec / max * 100)) }))
})
function fmtDur(n) { n = Math.round(Number(n) || 0); const h = Math.floor(n / 3600), m = Math.floor((n % 3600) / 60), s = n % 60; if (h) return `${h} 小时 ${m} 分`; if (m) return `${m} 分 ${s} 秒`; return `${s} 秒` }
const studyCats = computed(() => {
  const cs = state.study.v9CategorySeconds || {}
  const rows = STUDY_CATS.concat(Object.keys(cs).filter(k => !STUDY_CATS.some(x => x[0] === k)).map(k => [k, k]))
  const max = Math.max(1, ...rows.map(r => Number(cs[r[0]]) || 0))
  const total = rows.reduce((a, r) => a + (Number(cs[r[0]]) || 0), 0)
  if (!total) return []
  return rows.filter(r => (Number(cs[r[0]]) || 0) > 0).map(r => ({ key: r[0], label: r[1], text: fmtDur(cs[r[0]]), pct: Math.max(4, Math.round((Number(cs[r[0]]) || 0) / max * 100)) }))
})
async function doMakeup() { await studyMakeup(300, state.study.lastActiveCategory || state.study.currentCategory || 'pdf') }

// ---- V10.2.1-M: model core center (recognition center, M2/M3/M4/M5/M6)
function modLive(m) { return !!m && ['M1', 'M2', 'M3', 'M4', 'M5', 'M6'].includes(m.id) }
function modTag(m) { if (!m) return ''; if (m.id === 'M4') return '已接入 · 视觉接口'; return '已接入' }
const modelCenter = reactive({ modules: [], thresholds: {}, fusionSummary: {}, behavior: null, ocr: {}, recognition: {}, modeMatrix: [], engines: {}, semantic: {}, localGateway: {} })
const cacheStats = reactive({ entries: 0, hits: 0, misses: 0, hitRate: 0, savedMs: 0, usedMB: 0, ttlMin: 15, info: '' })
const bgTasks = ref([])
async function refreshCacheStats() {
  try { const res = await call('engineCacheStats', {}, 5000); if (res && res.ok) Object.assign(cacheStats, res) } catch (e) { /* 忽略 */ }
}
async function refreshBgTasks() {
  try { const res = await call('taskList', { limit: 8 }, 5000); if (res && res.ok) bgTasks.value = res.tasks || [] } catch (e) { /* 忽略 */ }
}
async function clearEngineCache() {
  try {
    const res = await call('engineCacheClear', {}, 5000)
    if (res && res.ok) { await refreshCacheStats(); m5StatusMsg.value = res.info || '已清空引擎缓存' }
  } catch (e) { m5Error.value = '清空缓存失败：' + (e.message || e) }
}
async function submitBgTask(type, params = {}) {
  const res = await call('taskSubmit', { type, params }, 6000)
  if (!res || !res.ok) throw new Error((res && res.error) || '提交后台任务失败')
  await refreshBgTasks()
  return res.task
}
async function cancelBgTask(id) {
  try {
    const res = await call('taskCancel', { id }, 5000)
    await refreshBgTasks()
    if (res && res.info) m5StatusMsg.value = res.info
  } catch (e) { m5Error.value = '取消任务失败：' + (e.message || e) }
}
async function waitBgTask(id, timeoutMs = 60000) {
  const deadline = Date.now() + timeoutMs
  while (Date.now() < deadline) {
    await new Promise(r => setTimeout(r, 350))
    try {
      const res = await call('taskStatus', { id }, 5000)
      await refreshBgTasks()
      if (res && res.ok && res.task && ['done', 'failed', 'cancelled'].includes(res.task.status)) return res.task
    } catch (e) { break }
  }
  return null
}
async function probeAllEnginesBg() {
  m5Error.value = ''
  try {
    const t = await submitBgTask('engineProbeAll', {})
    m5StatusMsg.value = '已提交后台探活任务（' + t.id + '），可继续操作或取消'
  } catch (e) { m5Error.value = e.message || String(e) }
}

// ---- V10.2.1-M: recognition settings center (three modes + external engines)
const REC_MODES = [
  { id: 'light', name: '轻量模式', desc: '本地 PP-OCRv6 单遍为主 · 外部 OCR 默认不调用 · 视觉约 5 秒/帧 · 低占用' },
  { id: 'balanced', name: '均衡模式（推荐）', desc: '本地 PP-OCRv6 优先（正常直接采用）· 异常才回退 Windows OCR · 外部 OCR 仅按需兜底 · 视觉约 2 秒/帧' },
  { id: 'high', name: '高精度模式', desc: '本地 PP-OCRv6 优先 · 异常时多版本增强 + 对照融合 · 外部 OCR/公式/版面仅对照/兜底 · 视觉约 1 秒/帧' }
]
const REC_ENGINES = [
  { key: 'ocr', label: '外部 OCR', api: 'POST imageBase64 + mode → text / boxes / tables / confidence', placeholder: 'http://127.0.0.1:8766/ocr' },
  { key: 'layout', label: '版面结构（PP-Structure）', api: 'POST text → 结构字段（标题/题干/选项/答案等）', placeholder: 'http://127.0.0.1:8766/layout' },
  { key: 'formula', label: '公式复核（PP-FormulaNet / Pix2Tex）', api: 'POST imageBase64 + text → formulas[{original,latex,confidence}]', placeholder: 'http://127.0.0.1:8766/formula' },
  { key: 'handwriting', label: '手写识别（TrOCR 等）', api: 'POST imageBase64 + strokes + bounds → text / latex / category', placeholder: 'http://127.0.0.1:8766/handwriting' },
  { key: 'embed', label: '语义向量（BGE 等）', api: 'POST text → vector + model', placeholder: 'http://127.0.0.1:8766/embed' }
]
const rec = reactive({ mode: 'balanced' })
const recExternalOcrPriority = ref(false)
const recGlobalFormula = ref(true)
const recNormalizeLatex = ref(true)
const recEngines = reactive({ ocr: '', layout: '', formula: '', handwriting: '', embed: '' })
const probeState = reactive({})
const recSaving = ref(false)
let recSaveSeq = 0
const recNotice = ref('')
const recAutoBusy = ref(false)
const recAutoNotice = ref('')
// V10.9-M 外部库搭配选择（全链路自动下载 + 进度条）
const serviceProfiles = ref([])
const serviceCatalog = ref([])
const serviceReadiness = ref({})
const serviceRecommended = ref('')
const serviceRecommendedReason = ref('')
const appliedProfile = ref(loadSavedProfileId())
const profileApplying = ref(false)
const profileNotice = ref('')
const showCatalog = ref(false)
const profileInstall = reactive({ active: false, running: false, done: false, ok: false, profile: '', profileLabel: '', stage: '', message: '', percent: 0, bytes: 0, totalBytes: 0, error: '', startedAt: '', finishedAt: '', logs: [] })
let profilePollTimer = null
let profileWatchSeq = 0
let profileLastRequest = ''
const GROUP_LABEL = { ocr: 'OCR', layout: '版面', formula: '公式', handwriting: '手写', embed: '向量' }
const displayProfiles = computed(() => serviceProfiles.value.length ? mergeServerProfiles(serviceProfiles.value, serviceReadiness.value) : ENGINE_PROFILES.map(p => ({ ...p })))
const recommendedProfileId = computed(() => serviceRecommended.value || (displayProfiles.value.find(p => p.recommended) || {}).id || 'balanced')
const recommendedProfileName = computed(() => { const p = displayProfiles.value.find(x => x.id === recommendedProfileId.value); return p ? p.name : '均衡推荐' })
const recommendedProfileReason = computed(() => serviceRecommendedReason.value || 'RapidOCR + 规则公式 + 本地手写 M3 + BGE（缺失自动回退哈希），体积与识别质量均衡。')
const appliedProfileName = computed(() => { const p = displayProfiles.value.find(x => x.id === appliedProfile.value); return p ? p.name : (appliedProfile.value || '') })
const catalogRows = computed(() => (serviceCatalog.value.length ? serviceCatalog.value : ENGINE_CATALOG).map(c => ({ ...c, group: GROUP_LABEL[c.group] || c.group })))
const installPercent = computed(() => Math.max(0, Math.min(100, Math.round(Number(profileInstall.percent) || 0))))
const installBytesText = computed(() => {
  const mb = n => (Number(n) / 1048576).toFixed(1) + ' MB'
  return '已下载 ' + mb(profileInstall.bytes) + ' / ' + mb(profileInstall.totalBytes)
})
function profileCommand(pf) { return profileSetupText(pf).split('\n').join(' ; ') }
function profileInstallSummary(pf) {
  if (!pf || pf.id === 'custom') return '保留当前配置'
  return '自动下载 Python 3.11 + 依赖 + 模型（约 ' + (pf.size || '按组件') + '）→ 启动识别服务 → 写入配置'
}
function applyInstallStatus(st) {
  if (!st) return
  profileInstall.running = !!st.running
  profileInstall.done = !!st.done
  profileInstall.ok = !!st.ok
  if (st.profile) profileInstall.profile = st.profile
  if (st.profileLabel) profileInstall.profileLabel = st.profileLabel
  else if (st.profile) profileInstall.profileLabel = (displayProfiles.value.find(x => x.id === st.profile) || {}).name || st.profile
  profileInstall.stage = st.stage || ''
  profileInstall.message = st.message || ''
  profileInstall.percent = Number(st.percent) || 0
  profileInstall.bytes = Number(st.bytes) || 0
  profileInstall.totalBytes = Number(st.totalBytes) || 0
  profileInstall.error = st.error || ''
  profileInstall.startedAt = st.startedAt || profileInstall.startedAt
  profileInstall.finishedAt = st.finishedAt || profileInstall.finishedAt
  profileInstall.logs = Array.isArray(st.logs) ? st.logs.map(x => String(x || '')).filter(Boolean) : []
}
function stopProfilePoll() { if (profilePollTimer) { clearTimeout(profilePollTimer); profilePollTimer = null } }
async function finishProfileInstall(profileId, st) {
  profileApplying.value = false
  if (st && st.ok) {
    appliedProfile.value = profileId
    saveProfileId(profileId)
    if (st.mode) rec.mode = st.mode
    const engines = st.engines && typeof st.engines === 'object' ? st.engines : {}
    for (const k of Object.keys(recEngines)) if (engines[k]) recEngines[k] = engines[k]
    const prev = (state.settings && state.settings.recognition) || {}
    state.settings = { ...(state.settings || {}), recognition: { ...prev, mode: rec.mode, engines: Object.fromEntries(Object.keys(recEngines).map(k => [k, recEngines[k]])), externalOcrPriority: false, profileId, profileBaseUrl: st.baseUrl || prev.profileBaseUrl || '' } }
    const name = profileInstall.profileLabel || (displayProfiles.value.find(x => x.id === profileId) || {}).name || profileId
    profileNotice.value = `「${name}」已配置完成：缺少的依赖与模型已自动下载，外部识别服务已启动${st.baseUrl ? '（' + st.baseUrl + '）' : ''}，5 个引擎地址已写入设置。`
    profileInstall.active = true; profileInstall.running = false; profileInstall.done = true; profileInstall.ok = true; profileInstall.percent = 100
    try { await refreshModelCenter() } catch (e) { /* 忽略刷新失败 */ }
    try { await Promise.all(REC_ENGINES.map(e => probeEngine(e.key))) } catch (e) { /* 忽略探活失败 */ }
  } else {
    profileNotice.value = ''
    profileInstall.running = false; profileInstall.done = true; profileInstall.ok = false
    profileInstall.error = (st && st.error) || '配置未完成'
    profileInstall.message = profileInstall.error
  }
}
async function watchProfileInstall(profileId) {
  const seq = ++profileWatchSeq
  stopProfilePoll()
  profileApplying.value = true
  if (profileId) profileLastRequest = profileId
  profileInstall.active = true
  while (seq === profileWatchSeq) {
    let st = null
    try { st = await call('engineProfileStatus', {}, 8000) } catch (e) {
      if (seq !== profileWatchSeq) return
      profileApplying.value = false
      profileInstall.running = false; profileInstall.done = true; profileInstall.ok = false
      profileInstall.error = '读取配置进度失败：' + (e.message || e)
      profileInstall.message = profileInstall.error
      return
    }
    if (seq !== profileWatchSeq) return
    applyInstallStatus(st || {})
    if (!profileInstall.running) { await finishProfileInstall(profileId || profileInstall.profile, st || {}); return }
    await new Promise(resolve => { profilePollTimer = setTimeout(resolve, 550) })
  }
}
async function applyProfile(pf) {
  if (!pf || pf.id === 'custom' || profileInstall.running) return
  profileApplying.value = true; profileNotice.value = ''; profileLastRequest = pf.id
  Object.assign(profileInstall, { active: true, running: true, done: false, ok: false, profile: pf.id, profileLabel: pf.name, stage: 'queued', message: '正在提交配置任务…', percent: 0, bytes: 0, totalBytes: 0, error: '', startedAt: '', finishedAt: '', logs: [] })
  try {
    const res = await call('engineProfileApply', { profile: pf.id }, 20000)
    if (!res || res.ok === false) {
      if (res && res.running) { applyInstallStatus(res) } else throw new Error((res && res.error) || '宿主未接受配置任务')
    } else applyInstallStatus(res)
    await watchProfileInstall(pf.id)
  } catch (e) {
    profileApplying.value = false
    profileInstall.running = false; profileInstall.done = true; profileInstall.ok = false
    profileInstall.error = (e && e.message) ? e.message : String(e)
    profileInstall.message = profileInstall.error
  }
}
function retryProfileInstall() {
  const id = profileLastRequest || profileInstall.profile || appliedProfile.value
  const pf = displayProfiles.value.find(x => x.id === id)
  if (pf) applyProfile(pf)
}
async function resumeProfileWatch() {
  if (profileInstall.running) return
  try {
    const st = await call('engineProfileStatus', {}, 6000)
    if (st && st.running) {
      profileInstall.active = true
      applyInstallStatus(st)
      await watchProfileInstall(st.profile || '')
    }
  } catch (e) { /* 忽略 */ }
}
async function autoConfigureRecognition() {
  if (recAutoBusy.value) return
  recAutoBusy.value = true; recAutoNotice.value = ''
  try {
    const res = await call('autoConfigureEngines', {}, 20000)
    if (!res || !res.ok) { recAutoNotice.value = '自动配置失败：' + ((res && res.error) || '宿主未返回结果'); return }
    if (res.settings && res.settings.recognition) state.settings = { ...state.settings, ...res.settings }
    if (res.gateway) modelCenter.localGateway = res.gateway
    recAutoNotice.value = Number(res.changed || 0) > 0
      ? `已自动配置 ${res.changed} 个识别引擎 → 内置本地网关 ${res.gateway && res.gateway.baseUrl ? res.gateway.baseUrl : ''}`
      : '识别引擎地址均可用，无需改动'
    await refreshModelCenter()
    for (const e of REC_ENGINES) { if (recEngines[e.key]) probeEngine(e.key) }
  } catch (e) { recAutoNotice.value = '自动配置失败：' + (e.message || e) }
  finally { recAutoBusy.value = false }
}
const recModeLabel = computed(() => { const m = REC_MODES.find(x => x.id === rec.mode); return m ? m.name : '均衡模式' })
function loadRecognitionForm() {
  const r = (state.settings && state.settings.recognition) || {}
  const mr = modelCenter.recognition || {}
  rec.mode = ['light', 'balanced', 'high'].includes(r.mode) ? r.mode : (mr.mode || 'balanced')
  if (r.externalOcrPriority !== undefined) recExternalOcrPriority.value = r.externalOcrPriority === true
  else if (mr.externalOcrPriority !== undefined) recExternalOcrPriority.value = mr.externalOcrPriority === true
  else recExternalOcrPriority.value = false
  recGlobalFormula.value = r.globalFormula !== undefined ? r.globalFormula !== false : (mr.globalFormula !== undefined ? mr.globalFormula !== false : true)
  recNormalizeLatex.value = r.normalizeLatex !== undefined ? r.normalizeLatex !== false : (mr.normalizeLatex !== undefined ? mr.normalizeLatex !== false : true)
  const e = r.engines || {}
  for (const k of Object.keys(recEngines)) recEngines[k] = e[k] || ''
  if (!appliedProfile.value) appliedProfile.value = loadSavedProfileId()
  if (!appliedProfile.value && r.profileId) { appliedProfile.value = r.profileId; saveProfileId(r.profileId) }
}
async function saveRecognition() {
  // V10.6.1-M：连续切换开关时以最后一次为准（旧保存完成后不再用过期 refresh 覆盖新值）
  const seq = ++recSaveSeq
  recSaving.value = true; recNotice.value = ''
  try {
    const prev = (state.settings && state.settings.recognition) || {}
    const engines = {}
    for (const k of Object.keys(recEngines)) engines[k] = String(recEngines[k] || '').trim()
    const payload = { ...prev, mode: rec.mode, engines, externalOcrPriority: !!recExternalOcrPriority.value, globalFormula: !!recGlobalFormula.value, normalizeLatex: !!recNormalizeLatex.value }
    state.settings = { ...state.settings, recognition: payload }
    await saveSettings({ recognition: payload })
    if (seq !== recSaveSeq) return
    recNotice.value = '已保存：' + recModeLabel.value + ' · 本地 PP-OCRv6 为主引擎' + (payload.externalOcrPriority ? ' · 外部 OCR 对照开启' : ' · 外部 OCR 按需兜底')
    await refreshModelCenter()
  } catch (e) { if (seq === recSaveSeq) recNotice.value = '保存失败：' + (e.message || e) }
  finally { if (seq === recSaveSeq) recSaving.value = false }
}
async function useExternalTemplate() {
  recAutoBusy.value = true; recAutoNotice.value = ''; recNotice.value = ''
  try {
    const base = 'http://127.0.0.1:8767'
    for (const k of Object.keys(recEngines)) recEngines[k] = base
    await saveRecognition()
    recNotice.value = ''
    recAutoNotice.value = '已填入外部服务模板根地址 http://127.0.0.1:8767（宿主自动补全 /ocr 等路径）；请先启动 source/services 服务，探活结果会显示引擎与模型状态'
    for (const e of REC_ENGINES) probeEngine(e.key)
  } catch (e) { recAutoNotice.value = '填入模板失败：' + (e.message || e) }
  finally { recAutoBusy.value = false }
}
function probeCapSummary(res) {
  if (!res) return ''
  const parts = []
  if (Array.isArray(res.features) && res.features.length) parts.push('能力 ' + res.features.slice(0, 3).join(' / '))
  if (res.capabilities && typeof res.capabilities === 'object' && !Array.isArray(res.capabilities)) {
    const vals = Object.entries(res.capabilities).filter(([, v]) => typeof v === 'string').map(([k, v]) => k + '=' + v)
    if (vals.length) parts.push(vals.slice(0, 2).join(' · '))
  }
  if (res.models && typeof res.models === 'object' && !Array.isArray(res.models)) {
    const ms = Object.entries(res.models).filter(([, v]) => v && typeof v === 'object').map(([k, v]) => k + ':' + (v.ready ? (v.backend || '就绪') : '未就绪'))
    if (ms.length) parts.push(ms.slice(0, 2).join(' · '))
  }
  const hw = res.providers && res.providers.hardware
  if (hw && typeof hw === 'object') {
    const dev = String(hw.device || '')
    const bits = []
    if (dev.startsWith('cuda')) bits.push('加速 GPU ' + String(hw.gpu || dev).replace(/^NVIDIA\s+/i, '') + (hw.cuda ? ' CUDA ' + hw.cuda : ''))
    else if (dev === 'cpu') bits.push('CPU ' + (hw.cpuThreads ? hw.cpuThreads + ' 线程' : '模式'))
    else bits.push('GPU/CPU 检测中')
    if (hw.pCores || hw.eCores) bits.push((hw.pCores || 0) + 'P+' + (hw.eCores || 0) + 'E')
    if (bits.length) parts.push(bits.join(' · '))
  }
  const out = parts.filter(Boolean).join(' · ')
  return out ? ' · ' + (out.length > 110 ? out.slice(0, 108) + '…' : out) : ''
}
function pickRecMode(id) {
  if (rec.mode === id) return
  rec.mode = id
  saveRecognition()
}
async function probeEngine(key) {
  const url = String(recEngines[key] || '').trim()
  probeState[key] = { busy: true, text: '', ok: false }
  try {
    const res = await call('engineProbe', { key, url }, 8000)
    if (res && res.ok) {
      const rawVer = res.engineVersion ? String(res.engineVersion) : ''
      const ver = rawVer ? (/^v/i.test(rawVer) ? ' ' + rawVer : ' v' + rawVer) : ''
      const resolved = res.url && String(res.url) !== url ? ' · 端点 ' + String(res.url).replace(/^https?:\/\//, '') : ''
      if (Array.isArray(res.profiles) && res.profiles.length) {
        serviceProfiles.value = res.profiles
        if (Array.isArray(res.catalog) && res.catalog.length) serviceCatalog.value = res.catalog
        if (res.readiness && typeof res.readiness === 'object') serviceReadiness.value = res.readiness
        if (res.recommendedProfile) serviceRecommended.value = res.recommendedProfile
        if (res.recommendedReason) serviceRecommendedReason.value = res.recommendedReason
      }
      probeState[key] = { busy: false, ok: true, text: '连接成功 · ' + (res.engine || '外部引擎') + ver + (res.latencyMs != null ? ' · ' + res.latencyMs + ' ms' : '') + resolved + probeCapSummary(res) }
    } else probeState[key] = { busy: false, ok: false, text: (res && res.error) || '探活失败：引擎未返回有效响应' }
  } catch (e) { probeState[key] = { busy: false, ok: false, text: '探活失败：' + (e.message || e) } }
}

// ---- V10.2.1-M: M5 note semantics / structure analysis testbench
const M5_EXAMPLES = [
  '1. 下列关于 [Co(NH3)6]3+ 的说法中，正确的是（ ）\nA. 中心离子采取 d2sp3 杂化  B. 中心离子为 sp3d2 杂化\nC. 配合物为外轨型  D. 中心离子有 4 个未成对电子\n我的答案：B\n正确答案：A\n解析：Co3+ 为 3d6，NH3 为强场配体，[Co(NH3)6]3+ 采取 d2sp3 杂化，属于内轨型配合物。\n追问：为什么 NH3 是强场配体？',
  '2. 原电池 Zn - 2e- -> Zn^2+ 与 Cu^2+ + 2e- -> Cu 中，下列说法正确的是（ ）\nA. 锌电极发生还原反应  B. 电子由铜电极经导线流向锌电极\nC. 铜电极质量增加  D. 电解质溶液中阳离子向负极移动\n我的答案：C\n正确答案：C\n解析：锌为负极失电子，铜为正极析出铜，电子由锌经导线流向铜。\n易错：电子流向与电流方向相反。'
]
const m5Text = ref(M5_EXAMPLES[0])
const m5UseExisting = ref(true)
const m5Busy = ref(false)
const m5Error = ref('')
const m5StatusMsg = ref('')
const m5Analysis = ref(null)
const m5Validate = ref(null)
const m5Related = ref(null)
const m5Clusters = ref(null)
function fillM5Example(i) { m5Text.value = M5_EXAMPLES[i] || ''; m5Error.value = ''; m5StatusMsg.value = '' }
function prettyJson(o) { try { return JSON.stringify(o || {}, null, 2) } catch (e) { return String(o) } }
async function refreshSemantic() {
  try {
    const res = await call('noteSemanticStatus', {}, 8000)
    if (res && res.ok) modelCenter.semantic = res
  } catch (e) { /* 宿主未就绪时静默 */ }
}
async function runM5Analyze() {
  if (m5Busy.value) return
  if (!String(m5Text.value || '').trim()) { m5Error.value = '请先输入题目或笔记文本'; return }
  m5Busy.value = true; m5Error.value = ''; m5StatusMsg.value = ''
  try {
    const res = await call('noteAnalyze', { text: m5Text.value, history: [], useExisting: !!m5UseExisting.value }, 15000)
    if (res && res.ok !== false) {
      m5Analysis.value = res; m5Validate.value = null
      m5StatusMsg.value = '已生成结构化笔记（原文未改写），并完成字段 / 公式 / 原文覆盖 / 重复风险校验'
      await refreshSemantic()
    } else m5Error.value = (res && res.error) || '题目结构分析失败'
  } catch (e) { m5Error.value = '题目结构分析失败：' + (e.message || e) }
  finally { m5Busy.value = false }
}
async function runM5Related() {
  if (m5Busy.value) return
  if (!String(m5Text.value || '').trim()) { m5Error.value = '请先输入题目或笔记文本'; return }
  m5Busy.value = true; m5Error.value = ''
  try {
    const res = await call('noteRelated', { text: m5Text.value, limit: 5 }, 10000)
    if (res) { m5Related.value = res; if (res.error) m5Error.value = res.error; else m5StatusMsg.value = res.info || '已完成相似 / 重复检测' }
  } catch (e) { m5Error.value = '相似检测失败：' + (e.message || e) }
  finally { m5Busy.value = false }
}
async function runM5Validate() {
  if (m5Busy.value) return
  if (!String(m5Text.value || '').trim()) { m5Error.value = '请先输入题目或笔记文本'; return }
  m5Busy.value = true; m5Error.value = ''
  try {
    const payload = { text: m5Text.value, sourceText: m5Text.value }
    if (m5Analysis.value && m5Analysis.value.structuredNote) payload.note = m5Analysis.value.structuredNote
    const res = await call('noteValidate', payload, 10000)
    if (res) { m5Validate.value = res; m5StatusMsg.value = res.summary || '校验完成'; if (res.error) m5Error.value = res.error }
  } catch (e) { m5Error.value = '结构化校验失败：' + (e.message || e) }
  finally { m5Busy.value = false }
}
async function rebuildSemantic() {
  if (m5Busy.value) return
  m5Busy.value = true; m5Error.value = ''
  try {
    const task = await submitBgTask('semanticRebuild', {})
    m5StatusMsg.value = '已提交后台重建任务，界面可继续操作…'
    const done = await waitBgTask(task.id)
    if (done && done.status === 'done') {
      m5StatusMsg.value = (done.summary || '已完成后台重建') + '（' + Math.round((done.durationMs || 0)) + ' ms）'
      await refreshSemantic(); await refreshCacheStats()
    } else if (done && done.status === 'cancelled') {
      m5StatusMsg.value = done.summary || '后台重建任务已取消'
      await refreshSemantic()
    } else if (done && done.status === 'failed') {
      m5Error.value = '重建索引失败：' + (done.error || done.summary || '未知错误')
    } else {
      m5Error.value = '后台重建任务超时，可稍后在任务列表查看结果'
    }
  } catch (e) { m5Error.value = '重建索引失败：' + (e.message || e) }
  finally { m5Busy.value = false }
}
async function runTopicClusters() {
  if (m5Busy.value) return
  m5Busy.value = true; m5Error.value = ''
  try {
    const res = await call('noteTopicClusters', { threshold: 0.65 }, 10000)
    if (res) { m5Clusters.value = res; m5StatusMsg.value = res.info || res.error || '主题聚类完成'; if (res.error) m5Error.value = res.error }
  } catch (e) { m5Error.value = '主题聚类失败：' + (e.message || e) }
  finally { m5Busy.value = false }
}
const chemText = ref('[Fe(CN)6]4-')
const chemAnalyze = ref(false)
const chemBusy = ref(false)
const chemError = ref('')
const chemResult = ref(null)
const CHEM_EXAMPLES = ['[Fe(CN)6]4-', '[CO(NH3)6]3+', 'CI', 't2g6eg2', 'd2sp3', 'Π34', 'Zn - 2e- -> Zn^2+', '2H2 + O2 -> 2H2O']
function chemTexHtml(latex) { return renderTex(latex || '', false) }
async function runChemParse() {
  if (chemBusy.value) return
  chemBusy.value = true; chemError.value = ''
  try {
    const text = String(chemText.value || '')
    const res = await call('chemParse', { text, visualHint: 0.92, analyze: !!chemAnalyze.value || text.indexOf('\n') >= 0 }, 10000)
    chemResult.value = res || null
  } catch (e) { chemError.value = '解析失败：' + (e.message || e) }
  finally { chemBusy.value = false }
}
const FUSION_PRESETS = [
  { id: 'M1', name: 'M1 Windows OCR' }, { id: 'M2', name: 'M2 化学表达式解析器' },
  { id: 'M4', name: 'M4 学习行为模型' }, { id: 'M3', name: 'M3 手写识别' }, { id: 'M5', name: 'M5 笔记语义' }
]
const fusionInputs = reactive([
  { id: 'M1', name: 'M1 Windows OCR', weight: 0.30, p: 0.98 },
  { id: 'M2', name: 'M2 化学表达式解析器', weight: 0.25, p: 0.86 }
])
const fusionHigh = ref(false), fusionConfirmed = ref(false)
const fusionDuration = ref(0), fusionMinDuration = ref(10)
const fusionBusy = ref(false), fusionResult = ref(null), fusionNotice = ref('')
function syncInputName(inp) { const p = FUSION_PRESETS.find(x => x.id === inp.id); if (p) inp.name = p.name }
function addFusionInput() {
  const used = new Set(fusionInputs.map(x => x.id))
  const next = FUSION_PRESETS.find(x => !used.has(x.id)) || FUSION_PRESETS[2]
  fusionInputs.push({ id: next.id, name: next.name, weight: 0.20, p: 0.90 })
}
async function runFusion() {
  if (fusionBusy.value) return
  fusionBusy.value = true; fusionNotice.value = ''
  try {
    const inputs = fusionInputs.map(x => ({ id: x.id, name: x.name || (FUSION_PRESETS.find(p => p.id === x.id) || {}).name || x.id, weight: Math.max(0, Number(x.weight) || 0), p: Math.max(0, Math.min(1, Number(x.p) || 0)) }))
    const res = await call('fusionFuse', { inputs, highImpact: !!fusionHigh.value, durationSec: Number(fusionDuration.value) || 0, confirmed: !!fusionConfirmed.value, minDurationSec: Number(fusionMinDuration.value) || 0 }, 10000)
    fusionResult.value = res || null
    if (res && res.feedbackSummary) { modelCenter.fusionSummary = res.feedbackSummary; state.modelFeedback = res.feedbackSummary }
  } catch (e) { fusionNotice.value = '融合失败：' + (e.message || e) }
  finally { fusionBusy.value = false }
}
async function sendFusionFeedback(modelId, rawP, correct) {
  try {
    const res = await call('fusionFeedback', { modelId, rawP: Number(rawP) || 0.5, correct: !!correct }, 8000)
    if (res && res.summary) { modelCenter.fusionSummary = res.summary; state.modelFeedback = res.summary }
    fusionNotice.value = `已记录 ${modelId} 反馈（${correct ? '正确' : '有误'}），已重新校准 p̂`
    await runFusion()
  } catch (e) { fusionNotice.value = '反馈记录失败：' + (e.message || e) }
}
const bh = reactive({ visionInput: false, phoneRemindSec: 45, awayPauseSec: 10, distractPauseSec: 60 })
function loadBehaviorForm() {
  const b = (state.settings.studyDetect && state.settings.studyDetect.behavior) || {}
  bh.visionInput = !!b.visionInput
  bh.phoneRemindSec = clampInt(b.phoneRemindSec != null ? b.phoneRemindSec : 45, 5, 300, 45)
  bh.awayPauseSec = clampInt(b.awayPauseSec != null ? b.awayPauseSec : 10, 3, 120, 10)
  bh.distractPauseSec = clampInt(b.distractPauseSec != null ? b.distractPauseSec : 60, 15, 600, 60)
}
async function commitBehavior() {
  const payload = {
    visionInput: !!bh.visionInput,
    phoneRemindSec: clampInt(bh.phoneRemindSec, 5, 300, 45),
    awayPauseSec: clampInt(bh.awayPauseSec, 3, 120, 10),
    distractPauseSec: clampInt(bh.distractPauseSec, 15, 600, 60)
  }
  Object.assign(bh, payload)
  const sdNew = { ...(state.settings.studyDetect || {}), behavior: payload }
  state.settings.studyDetect = sdNew
  await saveSettings({ studyDetect: sdNew })
}
const m4 = computed(() => state.study.behavior || (modelCenter.behavior && modelCenter.behavior.status) || {})
const m4Percent = computed(() => Math.round((Number(m4.value && m4.value.confidence) || 0) * 100))
const m4RawPercent = computed(() => Math.round((Number(m4.value && m4.value.rawConfidence) || 0) * 100))
const m4Vision = computed(() => {
  const b = m4.value; if (!b) return '—'
  if (b.visionUsed) return '已使用本机视觉信号'
  const info = modelCenter.behavior && modelCenter.behavior.info
  return info && info.visionInput ? '接口已开启 · 等待新鲜信号（当前降级）' : '未开启 / 未提供（降级为窗口+键鼠）'
})
const feedbackSummary = computed(() => {
  const a = state.modelFeedback || {}
  const b = modelCenter.fusionSummary || {}
  return Object.keys(a).length ? a : b
})
async function refreshModelCenter() {
  try {
    const res = await call('modelCenter', {}, 8000)
    if (res && res.ok) {
      modelCenter.modules = res.modules || []
      modelCenter.thresholds = res.thresholds || {}
      modelCenter.fusionSummary = res.fusionSummary || {}
      modelCenter.behavior = res.behavior || null
      modelCenter.ocr = res.ocr || {}
      modelCenter.recognition = res.recognition || {}
      modelCenter.modeMatrix = res.modeMatrix || []
      modelCenter.engines = res.engines || {}
      modelCenter.semantic = res.semantic || {}
      modelCenter.localGateway = res.localGateway || {}
      if (res.engines) {
        const urls = {}
        for (const k of Object.keys(res.engines)) urls[k] = (res.engines[k] && (res.engines[k].configuredUrl || res.engines[k].url)) || ''
        const rr = res.recognition || {}
        const prevRec = (state.settings && state.settings.recognition) || {}
        state.settings = { ...(state.settings || {}), recognition: { ...prevRec, mode: rr.mode || prevRec.mode || 'balanced', engines: urls, externalOcrPriority: rr.externalOcrPriority !== undefined ? rr.externalOcrPriority === true : (prevRec.externalOcrPriority === true), globalFormula: rr.globalFormula !== undefined ? rr.globalFormula !== false : (prevRec.globalFormula !== false), normalizeLatex: rr.normalizeLatex !== undefined ? rr.normalizeLatex !== false : (prevRec.normalizeLatex !== false) } }
      }
      if (res.behavior && res.behavior.status) state.study = { ...state.study, behavior: res.behavior.status }
    }
    loadBehaviorForm()
    loadRecognitionForm()
    refreshCacheStats()
    refreshBgTasks()
  } catch (e) { /* 宿主未就绪时静默 */ }
}
async function refreshBehavior() {
  try {
    const res = await call('behaviorStatus', {}, 6000)
    if (res && res.ok) {
      modelCenter.behavior = res
      if (res.status) {
        const s = res.status
        state.study = { ...state.study, behavior: s, behaviorCode: s.code || '', behaviorLabel: s.label || '', behaviorAction: s.action || '', behaviorConfidence: s.confidence, behaviorReason: s.reason || '' }
      }
    }
  } catch (e) { /* 忽略 */ }
}
async function doBehavior(label) {
  await studyBehaviorCorrect(label)
  await refreshBehavior()
}
let modelPoll = null
let bgPoll = null
let archivePoll = null

// ---- AI 定时归档
const archiveForm = reactive({ enabled: true, intervalMin: 1 })
const archiveNotice = ref('')
const nowTick = ref(Date.now())
const archiveBusy = computed(() => !!state.aiArchive.busy)
const archivePendingCount = computed(() => (state.aiArchive.pending || []).length)
const archiveLastText = computed(() => {
  const ts = Number(state.aiArchive.lastRunAt) || 0
  if (!ts) return '尚未归档'
  const d = new Date(ts)
  return String(d.getHours()).padStart(2, '0') + ':' + String(d.getMinutes()).padStart(2, '0')
})
const archiveCountdown = computed(() => {
  if (state.aiArchive.busy) return 'AI 正在整理…'
  if (!archiveForm.enabled) return '已关闭'
  if (!archivePendingCount.value) return '队列为空'
  const next = Number(state.aiArchive.nextRunAt) || 0
  if (!next) return '等待调度'
  const sec = Math.max(0, Math.ceil((next - nowTick.value) / 1000))
  if (sec <= 0) return '即将开始'
  if (sec >= 60) return `${Math.floor(sec / 60)} 分 ${sec % 60} 秒后`
  return `${sec} 秒后`
})
function loadArchiveForm() {
  const a = state.settings.aiArchive || {}
  archiveForm.enabled = a.enabled !== false
  const n = Number(a.intervalMin)
  archiveForm.intervalMin = ARCHIVE_INTERVALS.includes(n) ? n : 1
  archiveNotice.value = ''
}
async function saveArchiveSettings() {
  const cfg = { enabled: !!archiveForm.enabled, intervalMin: Number(archiveForm.intervalMin) || 1 }
  await saveSettings({ aiArchive: cfg })
  const n = archivePendingCount.value
  if (cfg.enabled && n) {
    const target = Date.now() + cfg.intervalMin * 60000
    if (!state.aiArchive.nextRunAt || state.aiArchive.nextRunAt > target) state.aiArchive.nextRunAt = target
  }
  archiveNotice.value = cfg.enabled
    ? `已保存：每 ${cfg.intervalMin} 分钟自动归档${n ? `（当前待归档 ${n} 篇）` : ''}`
    : '已关闭定时归档：截图默认不再自动调用 AI，仍可在笔记里手动点「AI 整理」'
}
async function archiveNow() {
  archiveNotice.value = ''
  const res = await runAiArchiveNow()
  if (res && res.ok) archiveNotice.value = `已完成归档 ${res.processed || 0} 篇${res.mistakes ? `，新增/更新 ${res.mistakes} 道错题` : ''}`
  else if (res && res.error === 'no-ai') archiveNotice.value = '未找到可用 AI，请先保存并测试 AI 配置'
  else if (res && res.error) archiveNotice.value = '归档失败：' + res.error
}

// ---- AI model center (V10.0)
const aiModes = computed(() => (state.ai.modes && state.ai.modes.length) ? state.ai.modes : Object.keys(MODE_DESC).map(id => ({ id, name: id })))
const ai = reactive({ mode: state.ai.mode, baseUrl: '', apiKey: '', model: '', providerId: '' })
const taskModels = reactive({ chat: '', solve: '', parse: '', organize: '', vision: '', tag: '' })
const fetchedModels = ref([])
const aiLoading = ref(false)
const aiChecking = ref(false)
const testResult = ref(null)

const ollamaOn = computed(() => !!(state.aiStatus && state.aiStatus.ollama && state.aiStatus.ollama.reachable))
const ollamaCount = computed(() => ((state.aiStatus && state.aiStatus.ollama && state.aiStatus.ollama.models) || []).length)
const lmOn = computed(() => !!(state.aiStatus && state.aiStatus.lmstudio && state.aiStatus.lmstudio.reachable))
const lmCount = computed(() => ((state.aiStatus && state.aiStatus.lmstudio && state.aiStatus.lmstudio.models) || []).length)
const activeNow = computed(() => (state.aiStatus && state.aiStatus.active) || null)
const formDisabled = computed(() => ['manual', 'offline', 'auto'].includes(ai.mode))
const basePlaceholder = computed(() => {
  if (ai.mode === 'ollama') return 'http://127.0.0.1:11434'
  if (ai.mode === 'lmstudio') return 'http://127.0.0.1:1234/v1'
  if (ai.mode === 'auto') return '自动模式无需填写地址'
  return 'OpenAI 兼容地址，例如 http://127.0.0.1:8080/v1'
})
const allModelOptions = computed(() => {
  const set = new Set()
  for (const m of fetchedModels.value) set.add(m)
  if (ai.model) set.add(ai.model)
  for (const v of Object.values(taskModels)) if (v) set.add(v)
  const s = state.aiStatus || {}
  for (const m of ((s.ollama && s.ollama.models) || [])) set.add(m)
  for (const m of ((s.lmstudio && s.lmstudio.models) || [])) set.add(m)
  return Array.from(set)
})
const costInfo = computed(() => {
  const m = ai.mode
  if (m === 'offline') return { tone: 'ok', text: '离线：使用内置规则整理，不联网、不产生费用。' }
  if (m === 'manual') return { tone: 'ok', text: '复制桥接：只生成提示词，由你手动复制到其它模型，不自动外发、不产生费用。' }
  if (m === 'auto') {
    const a = activeNow.value
    if (a && a.kind !== 'offline') return { tone: a.paid ? 'warn' : 'ok', text: `自动选择结果：${a.provider}${a.model ? ' · ' + a.model : ''}，${a.cost}。` }
    return { tone: 'muted', text: '自动模式：优先检测本机 Ollama / LM Studio；若都不可用，则依次尝试已配置的自定义接口、DeepSeek、火山方舟；都没有时使用离线整理。' }
  }
  const local = /127\.0\.0\.1|localhost|\[::1\]/.test(ai.baseUrl || '')
  if (m === 'ollama' || m === 'lmstudio') return local ? { tone: 'ok', text: '本地模型：请求只发往本机服务，不联网，不产生额外 API 费用。' } : { tone: 'warn', text: '自定义地址：请求会发往该地址，请确认它属于本机或你信任的服务。' }
  if (m === 'custom') return local ? { tone: 'ok', text: '本地自定义接口：请求只发往本机，不产生费用。' } : { tone: 'warn', text: '自定义接口：请求会发往该地址，是否计费取决于服务方，请自行确认。' }
  if (!ai.apiKey) return { tone: 'warn', text: '云端 API：尚未填写 API Key，连接会失败；填写后才可能产生按量费用。' }
  return { tone: 'warn', text: '云端 API：请求会发送到云端服务，按量计费，可能产生费用。' }
})

function fillFromProvider(mode) {
  const saved = (state.ai.providers && state.ai.providers[mode]) || {}
  const def = DEFAULTS[mode] || DEFAULTS.custom
  ai.baseUrl = saved.baseUrl || def.baseUrl || ''
  ai.model = saved.model || def.model || ''
  ai.apiKey = saved.apiKey || ''
}
function loadTaskModels() {
  const tm = state.ai.taskModels || {}
  const hasFlat = ['chat', 'solve', 'parse', 'organize', 'vision', 'tag'].some(k => typeof tm[k] === 'string' && tm[k])
  const nested = (tm[ai.mode] && typeof tm[ai.mode] === 'object') ? tm[ai.mode] : null
  // 兼容早期扁平结构（仅按 custom 处理）；新结构按提供方分别保存，切换提供方不会串用模型名
  const src = nested || (hasFlat && ai.mode === 'custom' ? tm : {})
  for (const t of TASK_SLOTS) taskModels[t.key] = src[t.key] || ''
}
function loadAiForm() {
  const mode = state.ai.mode || 'offline'
  ai.mode = mode; ai.providerId = mode
  fillFromProvider(mode)
  fetchedModels.value = []
  loadTaskModels()
  testResult.value = null
}
function pickMode(id) {
  ai.mode = id; ai.providerId = id
  fillFromProvider(id)
  loadTaskModels()
  fetchedModels.value = []
  testResult.value = null
}

watch(open, (v) => {
  if (v) {
    const want = state.settingsTab
    tab.value = (want && TABS.some(t => t.id === want)) ? want : 'appear'
    state.settingsTab = ''
    dailyLimit.value = state.settings.dailyReviewLimit || 20
    captureKey.value = state.settings.shortcuts?.capture || 'Alt+Q'
    selectionKey.value = state.settings.shortcuts?.selection || 'Alt+Shift+S'
    loadStudyForm()
    loadAiForm()
    loadArchiveForm()
    refreshAiStatus()
    if (tab.value === 'models') { refreshModelCenter(); refreshBehavior(); refreshCacheStats(); refreshBgTasks(); resumeProfileWatch() }
  }
})
watch(tab, (t) => { if (open.value && t === 'models') { refreshModelCenter(); refreshBehavior(); refreshCacheStats(); refreshBgTasks(); resumeProfileWatch() } })
function close() { state.modals.settings = false }
function replayOnboarding() { close(); setTimeout(() => openOnboarding(0), 80) }
function replayTour() { close(); setTimeout(() => startFeatureTour(), 80) }
function onKey(e) { if (e.isComposing) return; if (open.value && e.key === 'Escape') { e.preventDefault(); close() } }
onMounted(() => {
  window.addEventListener('keydown', onKey)
  modelPoll = setInterval(() => { if (open.value && tab.value === 'models') refreshBehavior() }, 2500)
  bgPoll = setInterval(() => { if (open.value && tab.value === 'models') { refreshBgTasks(); refreshCacheStats() } }, 900)
  archivePoll = setInterval(() => { if (open.value) nowTick.value = Date.now() }, 2000)
})
onBeforeUnmount(() => { window.removeEventListener('keydown', onKey); profileWatchSeq++; stopProfilePoll(); if (modelPoll) clearInterval(modelPoll); if (bgPoll) clearInterval(bgPoll); if (archivePoll) clearInterval(archivePoll) })

function setTheme(t) {
  if (state.ui.theme === t) return
  updateUi({ theme: t }); saveSettings({ theme: t })
}
function stepLimit(d) { dailyLimit.value = Math.min(200, Math.max(5, (Number(dailyLimit.value) || 20) + d)); commitLimit() }
function commitLimit() { const v = Math.min(200, Math.max(5, Number(dailyLimit.value) || 20)); dailyLimit.value = v; saveSettings({ dailyReviewLimit: v }) }
async function applyShortcuts() {
  const c = captureKey.value.trim(), s = selectionKey.value.trim()
  if (!c || !s) return
  savingKeys.value = true
  try { await saveShortcuts({ capture: c, selection: s }) } finally { savingKeys.value = false }
}
function resetKeys() { captureKey.value = 'Alt+Q'; selectionKey.value = 'Alt+Shift+S' }

async function recheckLocal() {
  if (aiChecking.value) return
  aiChecking.value = true
  try { await refreshAiStatus() } finally { aiChecking.value = false }
}
async function saveAi() {
  const cleanTm = {}
  for (const t of TASK_SLOTS) if ((taskModels[t.key] || '').trim()) cleanTm[t.key] = taskModels[t.key].trim()
  const cfg = { mode: ai.mode, providerId: ai.mode, baseUrl: ai.baseUrl, apiKey: ai.apiKey, model: ai.model }
  // 任务模型按提供方分别保存；自动/复制桥接/离线不覆盖已保存的分配
  if (!formDisabled.value) {
    cfg.taskModels = {}
    cfg.taskModels[ai.mode] = cleanTm
  }
  await saveAiConfig(cfg)
}
async function testAi() {
  aiLoading.value = true
  try {
    const res = await aiTest({ mode: ai.mode, providerId: ai.mode, baseUrl: ai.baseUrl, apiKey: ai.apiKey, model: ai.model })
    testResult.value = res
  } finally { aiLoading.value = false }
}
async function fetchModels() {
  aiLoading.value = true
  try {
    const res = await aiFetchModels({ mode: ai.mode, providerId: ai.mode, baseUrl: ai.baseUrl, apiKey: ai.apiKey })
    if (res && res.ok && res.models && res.models.length) {
      fetchedModels.value = res.models
      if (!ai.model) ai.model = res.models[0]
      testResult.value = { ok: true, info: '已拉取 ' + res.models.length + ' 个模型' + (res.provider ? '（' + res.provider + '）' : '') }
    } else {
      fetchedModels.value = []
      testResult.value = { ok: false, info: (res && (res.error || res.info)) || '没有拉取到模型，请检查服务地址或先下载模型' }
    }
  } finally { aiLoading.value = false }
}
async function doRestore() {
  const ok = await confirmDialog({ title: '从备份恢复数据？', message: '从备份恢复会覆盖当前数据。', detail: '恢复前会自动保留一份当前数据快照，便于回退。', danger: true, confirmText: '恢复备份' })
  if (!ok) return
  restoreBackup()
}
</script>

<style scoped>
.sm-mask { position: fixed; inset: 0; z-index: 350; display: flex; align-items: center; justify-content: center; padding: 24px; background: rgba(8, 10, 20, .62); backdrop-filter: blur(10px); }
.sm-panel { width: min(920px, 100%); height: min(640px, 88vh); display: flex; flex-direction: column; border-radius: 20px; overflow: hidden; box-shadow: 0 30px 90px rgba(0, 0, 0, .55); border: 1px solid var(--line-strong); background: var(--card); }
.sm-head { display: flex; align-items: center; justify-content: space-between; padding: 14px 18px; border-bottom: 1px solid var(--line); flex-shrink: 0; }
.sm-title { display: flex; align-items: center; gap: 10px; }
.sm-title-ico { width: 32px; height: 32px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent-soft); color: var(--accent); }
.sm-title h2 { margin: 0 0 2px; font-size: 15px; font-weight: 800; color: var(--text); }
.sm-title p { margin: 0; font-size: 10.5px; color: var(--faint); }
.sm-main { flex: 1; display: flex; min-height: 0; }
.sm-nav { width: 172px; flex-shrink: 0; padding: 12px 8px; border-right: 1px solid var(--line); display: flex; flex-direction: column; gap: 3px; background: var(--side); }
.sm-tab { display: flex; align-items: center; gap: 8px; padding: 8px 10px; border-radius: 9px; font-size: 12.5px; color: var(--muted); text-align: left; transition: all var(--t-fast); }
.sm-tab:hover { background: var(--field); color: var(--text); }
.sm-tab.active { background: var(--accent-soft); color: var(--accent); font-weight: 700; }
.sm-nav-foot { margin-top: auto; display: flex; align-items: center; gap: 6px; padding: 8px 9px; font-size: 10px; color: var(--faint); line-height: 1.4; }
.sm-content { flex: 1; overflow-y: auto; padding: 20px 24px 26px; min-width: 0; }
.sc-h { margin: 0 0 8px; font-size: 13.5px; font-weight: 750; color: var(--text); }
.sm-content section > .sc-h:not(:first-child) { margin-top: 22px; }
.sc-p { margin: 0 0 12px; font-size: 12px; line-height: 1.75; color: var(--muted); }
.sc-p.small { font-size: 11px; color: var(--faint); margin-top: 10px; }

.theme-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; margin-bottom: 12px; }
.theme-card { text-align: left; border-radius: 15px; border: 1.5px solid var(--line); background: var(--field); padding: 8px; transition: all var(--t-fast); }
.theme-card:hover { transform: translateY(-2px); box-shadow: var(--shadow); }
.theme-card.on { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }
.tc-preview { height: 118px; border-radius: 10px; overflow: hidden; display: flex; position: relative; margin-bottom: 9px; }
.theme-card.dark .tc-preview { background: #10121C; }
.theme-card.light .tc-preview { background: #F6F7FB; border: 1px solid #e4e6ef; }
.tcp-side { width: 22%; padding: 10px 6px; display: flex; flex-direction: column; gap: 6px; }
.theme-card.dark .tcp-side { background: #161925; }
.theme-card.light .tcp-side { background: #fff; border-right: 1px solid #eceef5; }
.tcp-side i { display: block; height: 6px; border-radius: 3px; }
.theme-card.dark .tcp-side i { background: #262b42; }
.theme-card.light .tcp-side i { background: #e6e8f1; }
.theme-card.dark .tcp-side i.on { background: #b4a1ff; }
.theme-card.light .tcp-side i.on { background: #795ce5; }
.tcp-side i.on { width: 76%; }
.tcp-main { flex: 1; padding: 14px 12px; display: flex; flex-direction: column; gap: 8px; position: relative; z-index: 1; }
.tcp-main b { display: block; height: 9px; width: 46%; border-radius: 4px; }
.theme-card.dark .tcp-main b { background: #f1f2f8; }
.theme-card.light .tcp-main b { background: #242638; }
.tcp-main span { display: block; height: 5px; border-radius: 3px; }
.theme-card.dark .tcp-main span { background: #2c3149; }
.theme-card.light .tcp-main span { background: #e6e8f1; }
.tcp-main span.short { width: 68%; }
.tcp-main em { display: block; height: 24px; width: 58%; border-radius: 7px; }
.theme-card.dark .tcp-main em { background: linear-gradient(135deg, rgba(180,161,255,.35), rgba(102,217,183,.22)); border: 1px solid rgba(180,161,255,.3); }
.theme-card.light .tcp-main em { background: #fff; border: 1px solid #e2e4ef; box-shadow: 0 2px 8px rgba(36,38,56,.06); }
.tcp-glow { position: absolute; right: -20px; top: -30px; width: 130px; height: 130px; border-radius: 50%; background: radial-gradient(circle, rgba(146,124,255,.36), transparent 68%); }
.tc-foot { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 2px 4px; }
.tc-foot b { display: block; font-size: 12.5px; font-weight: 700; color: var(--text); margin-bottom: 2px; }
.tc-foot small { display: block; font-size: 10px; color: var(--faint); }
.tc-radio { width: 18px; height: 18px; border-radius: 50%; border: 1.5px solid var(--line-strong); display: inline-flex; align-items: center; justify-content: center; color: var(--accent-ink); flex-shrink: 0; }
.theme-card.on .tc-radio { background: var(--accent); border-color: var(--accent); }
.theme-swatches { display: flex; flex-wrap: wrap; gap: 6px; margin-bottom: 4px; }
.ts-item { display: flex; align-items: center; gap: 5px; padding: 4px 8px 4px 5px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); font-size: 10px; color: var(--muted); }
.ts-item i { width: 14px; height: 14px; border-radius: 4px; border: 1px solid var(--line-strong); flex-shrink: 0; }
.ts-item span { font-weight: 650; color: var(--text-2); font-family: ui-monospace, monospace; font-size: 9.5px; }
.ts-item small { color: var(--faint); font-size: 9.5px; }

.set-row { display: flex; align-items: center; justify-content: space-between; gap: 16px; padding: 11px 13px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); margin-bottom: 8px; }
.sr-text b { display: block; font-size: 12.5px; font-weight: 650; color: var(--text); margin-bottom: 3px; }
.sr-text small { display: block; font-size: 10.5px; line-height: 1.6; color: var(--faint); }
.sr-tag { font-size: 10.5px; font-weight: 650; padding: 3px 9px; border-radius: 99px; background: var(--mint-soft); color: var(--mint); white-space: nowrap; flex-shrink: 0; }
.sr-tag.off { background: var(--amber-soft); color: var(--amber); }
.switch { position: relative; display: inline-flex; flex-shrink: 0; cursor: pointer; }
.switch input { position: absolute; width: 1px; height: 1px; opacity: 0; clip-path: inset(50%); pointer-events: none; }
.switch input:focus-visible + .sw-track { outline: 2px solid var(--accent); outline-offset: 2px; }
.sw-track { width: 38px; height: 21px; border-radius: 99px; background: var(--line-strong); position: relative; transition: background var(--t-fast); display: block; }
.sw-track i { position: absolute; left: 2px; top: 2px; width: 17px; height: 17px; border-radius: 50%; background: #fff; transition: transform var(--t-fast); box-shadow: 0 1px 3px rgba(0,0,0,.25); }
.switch input:checked + .sw-track { background: var(--accent); }
.switch input:checked + .sw-track i { transform: translateX(17px); }
.num-stepper { display: flex; align-items: center; gap: 4px; flex-shrink: 0; }
.num-stepper button { width: 26px; height: 28px; border-radius: 7px; background: var(--card); border: 1px solid var(--line); color: var(--text-2); font-size: 14px; }
.num-stepper button:hover { border-color: var(--accent); color: var(--accent); }
.num-stepper input { width: 54px; height: 28px; text-align: center; border-radius: 7px; border: 1px solid var(--line); background: var(--card); color: var(--text); font-size: 12.5px; font-weight: 700; outline: none; }
.num-stepper span { font-size: 11px; color: var(--faint); margin-left: 2px; }
.layout-mini { display: flex; flex-direction: column; gap: 7px; }
.lm-block { display: flex; align-items: flex-start; gap: 9px; padding: 10px 12px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); font-size: 11px; line-height: 1.65; color: var(--faint); flex-wrap: wrap; }
.lm-block :deep(svg) { color: var(--accent); flex-shrink: 0; margin-top: 1px; }
.lm-block b { color: var(--text); font-size: 12px; margin-right: 4px; }

.sc-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; margin-bottom: 12px; }
.sc-card { padding: 12px; border-radius: 13px; background: var(--field); border: 1px solid var(--line); }
.scc-head { display: flex; align-items: flex-start; gap: 8px; margin-bottom: 9px; }
.scc-head :deep(svg) { color: var(--accent); flex-shrink: 0; margin-top: 2px; }
.scc-head b { display: block; font-size: 12.5px; color: var(--text); margin-bottom: 2px; }
.scc-head small { display: block; font-size: 10px; color: var(--faint); line-height: 1.5; }
.shortcut-input { font-family: ui-monospace, "JetBrains Mono", monospace; font-size: 13px !important; font-weight: 650; text-align: center; }
.shortcut-actions { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.shortcut-status { display: inline-flex; align-items: center; gap: 5px; font-size: 11px; color: var(--mint); margin-left: auto; }
.shortcut-status.bad { color: var(--pink); }
.kbd-list { display: grid; grid-template-columns: 1fr 1fr; gap: 5px 18px; }
.kbd-list > div { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 7px 2px; border-bottom: 1px dashed var(--line); font-size: 11.5px; color: var(--muted); }

.ai-modes { display: grid; grid-template-columns: repeat(3, 1fr); gap: 7px; margin-bottom: 13px; }
.ai-mode { position: relative; text-align: left; padding: 10px 10px 9px 28px; border-radius: 11px; border: 1.5px solid var(--line); background: var(--field); transition: all var(--t-fast); }
.ai-mode:hover { border-color: var(--line-strong); }
.ai-mode.on { border-color: var(--accent); background: var(--accent-soft); }
.am-radio { position: absolute; left: 9px; top: 11px; width: 14px; height: 14px; border-radius: 50%; border: 1.5px solid var(--line-strong); display: inline-flex; align-items: center; justify-content: center; color: var(--accent-ink); }
.ai-mode.on .am-radio { background: var(--accent); border-color: var(--accent); }
.am-name { display: flex; align-items: center; flex-wrap: wrap; gap: 4px; font-size: 11.5px; font-weight: 650; color: var(--text); margin-bottom: 2px; }
.am-badge { font-style: normal; font-size: 8.5px; font-weight: 700; line-height: 1; padding: 2px 4px; border-radius: 4px; letter-spacing: .02em; white-space: nowrap; }
.am-badge.primary { color: var(--accent-ink); background: linear-gradient(135deg, var(--accent), var(--accent-2)); }
.am-badge.reserved { color: var(--faint); background: var(--field); border: 1px solid var(--line); }
.ai-mode small { display: block; font-size: 9.5px; color: var(--faint); line-height: 1.4; }
.ai-form { padding: 12px 13px; border-radius: 13px; background: var(--field); border: 1px solid var(--line); display: flex; flex-direction: column; gap: 9px; }
.ai-form.disabled { opacity: .55; }
.af-row { display: grid; grid-template-columns: 124px 1fr; align-items: center; gap: 10px; }
.af-row label { font-size: 11px; color: var(--muted); }
.af-model { display: flex; gap: 6px; align-items: center; }
.af-model .field { flex: 1; }
.af-models { display: flex; flex-wrap: wrap; gap: 5px; padding-left: 134px; }
.af-models button { font-size: 10.5px; padding: 3px 8px; border-radius: 99px; background: var(--card); border: 1px solid var(--line); color: var(--muted); }
.af-models button.on, .af-models button:hover { border-color: var(--accent); color: var(--accent); }
.ai-note { display: flex; align-items: flex-start; gap: 7px; margin-top: 10px; padding: 9px 11px; border-radius: 10px; background: var(--accent-soft); color: var(--text-2); font-size: 11px; line-height: 1.65; }
.ai-note :deep(svg) { color: var(--accent); flex-shrink: 0; margin-top: 2px; }
.ai-actions { display: flex; align-items: center; gap: 8px; margin-top: 13px; flex-wrap: wrap; }
.ai-mode-now { margin-left: auto; font-size: 11px; color: var(--faint); }
.ai-mode-now b { color: var(--accent); }
.spin { animation: spin 1s linear infinite; }
@keyframes spin { to { transform: rotate(360deg); } }

.study-live { display: flex; align-items: center; justify-content: space-between; gap: 14px; padding: 13px 14px; border-radius: 14px; margin-bottom: 16px; flex-wrap: wrap; }
.sl-now { display: flex; align-items: flex-start; gap: 10px; min-width: 0; flex: 1; }
.sl-dot { width: 10px; height: 10px; border-radius: 50%; margin-top: 4px; flex-shrink: 0; background: var(--faint); }
.sl-dot.ok { background: var(--mint); box-shadow: 0 0 0 4px color-mix(in srgb, var(--mint) 20%, transparent); }
.sl-dot.warn { background: var(--amber); box-shadow: 0 0 0 4px color-mix(in srgb, var(--amber) 20%, transparent); }
.sl-dot.muted { background: var(--accent); }
.sl-now b { display: block; font-size: 13px; color: var(--text); margin-bottom: 3px; }
.sl-now small { display: block; font-size: 10.5px; line-height: 1.55; color: var(--faint); }
.sl-stats { text-align: right; flex-shrink: 0; }
.sl-stats span { display: block; font-size: 12px; color: var(--muted); }
.sl-stats b { font-size: 20px; color: var(--accent); font-weight: 800; margin-right: 2px; }
.sl-stats small { display: block; font-size: 10px; color: var(--faint); margin-top: 1px; }
.sd-thresholds { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; margin-bottom: 10px; }
.sd-th-item { padding: 10px 11px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); min-width: 0; }
.sd-th-item label { display: block; font-size: 11.5px; font-weight: 650; color: var(--text); margin-bottom: 7px; }
.sd-th-item .num-stepper { margin-bottom: 6px; }
.sd-th-item .num-stepper input { width: 44px; }
.sd-th-item .num-stepper button { width: 23px; }
.sd-th-item small { display: block; font-size: 10px; line-height: 1.5; color: var(--faint); }
.study-cats { display: flex; flex-direction: column; gap: 7px; margin-bottom: 11px; }
.scat-row { display: flex; align-items: center; gap: 10px; padding: 8px 11px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); }
.scat-name { width: 132px; flex-shrink: 0; font-size: 11.5px; color: var(--text-2); font-weight: 600; }
.scat-bar { flex: 1; height: 6px; border-radius: 99px; background: var(--line); overflow: hidden; }
.scat-bar i { display: block; height: 100%; border-radius: 99px; background: linear-gradient(90deg, var(--accent), var(--mint)); }
.scat-val { width: 86px; text-align: right; flex-shrink: 0; font-size: 11px; color: var(--muted); font-variant-numeric: tabular-nums; }
.scat-empty { padding: 10px 12px; border-radius: 10px; background: var(--field); border: 1px dashed var(--line); font-size: 11px; line-height: 1.6; color: var(--faint); }
.study-actions { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
.sd-info { padding: 10px 12px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); margin-bottom: 4px; }
.sd-info b { display: block; font-size: 11.5px; color: var(--text); margin-bottom: 3px; }
.sd-info p { margin: 0; font-size: 10.5px; line-height: 1.65; color: var(--muted); }
.sd-diag { padding: 11px 12px; border-radius: 12px; background: var(--field); border: 1px solid var(--line); margin-bottom: 6px; }
.sd-diag-head { display: flex; align-items: center; gap: 7px; margin-bottom: 8px; font-size: 12px; }
.sd-diag-head b { color: var(--text); }
.sd-diag-dot { width: 7px; height: 7px; border-radius: 50%; background: var(--faint); flex-shrink: 0; }
.sd-diag-dot.ok { background: var(--mint); box-shadow: 0 0 0 3px var(--mint-soft); }
.sd-diag-dot.warn { background: var(--amber); box-shadow: 0 0 0 3px var(--amber-soft); }
.sd-diag-dot.off { background: var(--faint); }
.sd-diag-scene { margin-left: auto; color: var(--accent); font-weight: 650; }
.sd-diag-grid { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 7px 10px; }
.sd-diag-grid > div { min-width: 0; display: flex; flex-direction: column; gap: 1px; }
.sd-diag-grid > div.wide { grid-column: span 2; }
.sd-diag-grid small { font-size: 9.5px; color: var(--faint); letter-spacing: .02em; }
.sd-diag-grid span { font-size: 11px; color: var(--text-2); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.sd-rule-box { display: flex; flex-direction: column; gap: 8px; margin-bottom: 4px; }
.sd-rule-add { display: grid; grid-template-columns: 86px minmax(0, 1.4fr) minmax(120px, 1fr) minmax(0, .9fr) auto; gap: 6px; align-items: center; }
.sd-rule-add select, .sd-rule-add input { height: 30px; padding: 0 8px; border-radius: 8px; border: 1px solid var(--line); background: var(--bg-2); color: var(--text); font-size: 11px; min-width: 0; }
.sd-quick { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; font-size: 10.5px; color: var(--muted); }
.sd-rule-hint { color: var(--accent); }
.sd-rule-row { display: flex; align-items: center; gap: 8px; padding: 7px 10px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); font-size: 11px; }
.sd-rule-type { padding: 1px 6px; border-radius: 5px; background: var(--accent-soft); color: var(--accent); font-size: 10px; font-weight: 650; flex-shrink: 0; }
.sd-rule-row b { color: var(--text); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.sd-rule-cat { color: var(--text-2); flex-shrink: 0; }
.sd-rule-label { color: var(--faint); flex: 1; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
@media (max-width: 860px) { .sd-rule-add { grid-template-columns: 1fr 1fr; } .sd-diag-grid { grid-template-columns: 1fr 1fr; } }

.ai-detect { display: flex; align-items: center; gap: 10px; padding: 10px 12px; border-radius: 13px; margin-bottom: 9px; flex-wrap: wrap; }
.ad-item { display: flex; align-items: center; gap: 8px; padding: 6px 9px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); flex: 1; min-width: 150px; }
.ad-dot { width: 7px; height: 7px; border-radius: 50%; background: var(--faint); flex-shrink: 0; }
.ad-item.on { border-color: color-mix(in srgb, var(--mint) 35%, var(--line)); background: var(--mint-soft); }
.ad-item.on .ad-dot { background: var(--mint); box-shadow: 0 0 0 3px color-mix(in srgb, var(--mint) 22%, transparent); }
.ad-item b { display: block; font-size: 11.5px; color: var(--text); }
.ad-item small { display: block; font-size: 9.5px; color: var(--faint); margin-top: 1px; }
.ad-refresh { flex-shrink: 0; }
.ai-now-card { display: flex; align-items: center; gap: 8px; padding: 8px 11px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); margin-bottom: 14px; flex-wrap: wrap; }
.ai-now-card.ok { border-color: color-mix(in srgb, var(--mint) 36%, var(--line)); background: var(--mint-soft); }
.ai-now-card.warn { border-color: color-mix(in srgb, var(--amber) 40%, var(--line)); background: var(--amber-soft); }
.anc-k { font-size: 10px; font-weight: 700; padding: 2px 6px; border-radius: 5px; background: var(--card); color: var(--faint); flex-shrink: 0; }
.anc-main { flex: 1; min-width: 0; font-size: 11.5px; color: var(--text-2); font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.anc-cost { font-size: 10.5px; color: var(--muted); flex-shrink: 0; }
.ai-now-card.warn .anc-cost { color: var(--amber); font-weight: 600; }
.ai-now-card.ok .anc-cost { color: var(--mint); font-weight: 600; }
.af-hint { font-size: 10.5px; line-height: 1.6; color: var(--faint); padding-left: 134px; }
.ai-cost-note { display: flex; align-items: flex-start; gap: 7px; margin-top: 10px; padding: 9px 11px; border-radius: 10px; font-size: 11px; line-height: 1.6; background: var(--field); border: 1px solid var(--line); color: var(--muted); }
.ai-cost-note :deep(svg) { flex-shrink: 0; margin-top: 2px; }
.ai-cost-note.ok { background: var(--mint-soft); color: var(--text-2); }
.ai-cost-note.ok :deep(svg) { color: var(--mint); }
.ai-cost-note.warn { background: var(--amber-soft); color: var(--text-2); }
.ai-cost-note.warn :deep(svg) { color: var(--amber); }
.ai-test-result { display: flex; align-items: flex-start; gap: 6px; margin-top: 9px; padding: 8px 10px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); font-size: 11px; line-height: 1.55; color: var(--text-2); word-break: break-word; }
.ai-test-result .dot { width: 7px; height: 7px; border-radius: 50%; margin-top: 4px; flex-shrink: 0; background: var(--pink); }
.ai-test-result.ok .dot { background: var(--mint); }
.task-models { display: flex; flex-direction: column; gap: 6px; margin-bottom: 4px; }
.archive-card { margin-top: 8px; padding: 11px 12px; border-radius: 12px; display: flex; flex-direction: column; gap: 9px; }
.ar-row { display: flex; align-items: center; gap: 9px; flex-wrap: wrap; }
.ar-toggle { display: flex; align-items: flex-start; gap: 8px; cursor: pointer; user-select: none; }
.ar-toggle input { margin-top: 2px; accent-color: var(--accent); }
.ar-toggle b { display: block; font-size: 12px; color: var(--text); }
.ar-toggle small { display: block; margin-top: 2px; font-size: 10.5px; line-height: 1.5; color: var(--faint); }
.ar-controls { padding-top: 8px; border-top: 1px dashed var(--line); }
.ar-label { font-size: 11px; font-weight: 650; color: var(--muted); }
.ar-select { width: 132px; height: 30px; font-size: 11.5px; padding: 0 8px; }
.ar-status { display: flex; flex-wrap: wrap; gap: 6px 14px; font-size: 11px; color: var(--muted); padding: 7px 9px; border-radius: 8px; background: var(--field); border: 1px solid var(--line); }
.ar-status b { color: var(--accent); font-size: 12px; }
.ar-notice { color: var(--mint); }
.tm-row { display: grid; grid-template-columns: 180px 1fr; gap: 10px; align-items: center; padding: 8px 10px; border-radius: 11px; background: var(--field); border: 1px solid var(--line); }
.tm-label b { display: block; font-size: 11.5px; color: var(--text); margin-bottom: 2px; }
.tm-label small { display: block; font-size: 9.5px; line-height: 1.45; color: var(--faint); }
.tm-input { height: 30px !important; font-size: 11.5px !important; }

.mig-card { display: flex; align-items: center; justify-content: space-between; gap: 14px; padding: 14px 15px; border-radius: 14px; margin-bottom: 11px; flex-wrap: wrap; }
.mig-left { display: flex; align-items: flex-start; gap: 10px; min-width: 0; }
.mig-ico { width: 36px; height: 36px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; background: var(--mint-soft); color: var(--mint); flex-shrink: 0; }
.mig-left b { display: block; font-size: 13px; color: var(--text); margin-bottom: 4px; }
.mig-left small { display: block; font-size: 10.5px; color: var(--faint); line-height: 1.55; }
.mig-stats { display: flex; gap: 12px; flex-wrap: wrap; }
.mig-stats span { font-size: 10.5px; color: var(--muted); white-space: nowrap; }
.mig-stats b { color: var(--accent); font-size: 14px; margin-right: 2px; }
.safety-list { display: flex; flex-direction: column; gap: 5px; margin-bottom: 4px; }
.safety-list div { display: flex; align-items: flex-start; gap: 7px; font-size: 11.5px; line-height: 1.6; color: var(--muted); }
.safety-list :deep(svg) { color: var(--mint); flex-shrink: 0; margin-top: 2px; }
.data-path { display: flex; align-items: center; gap: 8px; padding: 9px 11px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); margin-bottom: 4px; flex-wrap: wrap; }
.data-path :deep(svg) { color: var(--accent); flex-shrink: 0; }
.data-path code { flex: 1; min-width: 160px; font-size: 11px; color: var(--text-2); word-break: break-all; }
.data-actions { display: flex; gap: 7px; flex-wrap: wrap; }

.about-hero { display: flex; align-items: center; gap: 12px; padding: 15px 16px; border-radius: 15px; background: linear-gradient(135deg, var(--accent-soft), var(--mint-soft)); border: 1px solid var(--line); margin-bottom: 18px; }
.ah-logo { width: 46px; height: 46px; border-radius: 14px; display: inline-flex; align-items: center; justify-content: center; background: var(--accent); color: var(--accent-ink); flex-shrink: 0; }
.about-hero h2 { margin: 0 0 3px; font-size: 18px; font-weight: 800; color: var(--text); }
.about-hero p { margin: 0; font-size: 11.5px; color: var(--muted); }
.ah-ver { margin-left: auto; font-size: 11px; font-weight: 700; padding: 3px 9px; border-radius: 99px; background: var(--card); border: 1px solid var(--line); color: var(--accent); }
.tech-chips { display: flex; flex-wrap: wrap; gap: 6px; margin-bottom: 10px; }
.tech-chips span { font-size: 10.5px; font-weight: 600; padding: 4px 9px; border-radius: 99px; background: var(--field); border: 1px solid var(--line); color: var(--text-2); }
.roadmap { display: flex; flex-direction: column; gap: 6px; }
.rm-row { display: flex; align-items: center; gap: 10px; padding: 9px 11px; border-radius: 11px; background: var(--field); border: 1px solid var(--line); }
.rm-stage { font-size: 11px; font-weight: 800; color: var(--accent); width: 38px; flex-shrink: 0; }
.rm-main { flex: 1; min-width: 0; }
.rm-main b { display: block; font-size: 11.5px; font-weight: 600; color: var(--text-2); line-height: 1.5; }
.rm-main small { display: none; }
.rm-tag { font-size: 10px; font-weight: 650; padding: 2px 8px; border-radius: 99px; white-space: nowrap; flex-shrink: 0; }
.rm-row.done .rm-tag { background: var(--mint-soft); color: var(--mint); }
.rm-row.next .rm-tag { background: var(--amber-soft); color: var(--amber); }

.sm-foot { display: flex; align-items: center; justify-content: space-between; padding: 10px 18px; border-top: 1px solid var(--line); flex-shrink: 0; background: var(--side); }
.sm-foot-tip { display: inline-flex; align-items: center; gap: 5px; font-size: 10.5px; color: var(--faint); }
.icon-btn { width: 30px; height: 30px; border-radius: 8px; display: inline-flex; align-items: center; justify-content: center; color: var(--muted); }
.icon-btn:hover { background: var(--field); color: var(--text); }

/* ---- V10.1-M model core center ---- */
.mc-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 8px; margin-bottom: 8px; }
.mc-mod { padding: 9px 10px; border-radius: 11px; background: var(--field); border: 1px solid var(--line); }
.mc-mod.ok { border-color: color-mix(in srgb, var(--mint) 30%, var(--line)); background: color-mix(in srgb, var(--mint) 5%, var(--field)); }
.mc-mod.reserve { opacity: .82; border-style: dashed; }
.mc-mod-head { display: flex; align-items: center; gap: 6px; margin-bottom: 4px; }
.mc-id { min-width: 26px; height: 20px; padding: 0 5px; border-radius: 6px; background: var(--accent-soft); color: var(--accent); font-size: 10px; font-weight: 800; display: inline-flex; align-items: center; justify-content: center; }
.mc-mod.ok .mc-id { background: var(--mint-soft); color: var(--mint); }
.mc-mod.partial { border-color: color-mix(in srgb, var(--accent) 30%, var(--line)); }
.mc-mod.partial .mc-id { background: var(--accent-soft); color: var(--accent); }
.mc-mod.partial .mc-mod-head em { background: var(--accent-soft); color: var(--accent); }
.mc-mod-head b { font-size: 11.5px; color: var(--text); margin-right: auto; }
.mc-mod-head em { font-style: normal; font-size: 9px; padding: 1px 5px; border-radius: 5px; background: var(--amber-soft); color: var(--amber); }
.mc-mod.ok .mc-mod-head em { background: var(--mint-soft); color: var(--mint); }
.mc-mod p { margin: 0 0 3px; font-size: 10.5px; line-height: 1.5; color: var(--text-2); }
.mc-mod small { display: block; font-size: 9.5px; line-height: 1.5; color: var(--faint); }
.mc-note { display: flex; align-items: flex-start; gap: 5px; padding: 7px 9px; border-radius: 9px; background: var(--field); border: 1px dashed var(--line); font-size: 10px; line-height: 1.55; color: var(--muted); margin-bottom: 4px; }
.mc-card { padding: 10px; border-radius: 12px; background: var(--card); border: 1px solid var(--line); margin-bottom: 8px; }
.mc-row { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 5px; }
.mc-row label { font-size: 11px; font-weight: 700; color: var(--text-2); }
.mc-hint { font-size: 9.5px; color: var(--faint); }
.mc-textarea { height: auto !important; min-height: 64px; font-size: 12px; line-height: 1.55; resize: vertical; padding: 7px 9px; font-family: ui-monospace, SFMono-Regular, Consolas, monospace; }
.mc-quick { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 6px; align-items: center; }
.tag-btn { font-size: 9.5px; padding: 2px 7px; border-radius: 6px; background: var(--field); border: 1px solid var(--line); color: var(--muted); transition: all var(--t-fast); }
.tag-btn:hover, .tag-btn.on { color: var(--accent); border-color: color-mix(in srgb, var(--accent) 40%, var(--line)); background: var(--accent-soft); }
.mc-check { display: inline-flex; align-items: center; gap: 4px; font-size: 10px; color: var(--muted); margin-left: auto; cursor: pointer; }
.mc-actions { display: flex; align-items: center; flex-wrap: wrap; gap: 6px; margin-top: 7px; }
.mc-actions .btn { height: 27px; font-size: 10.5px; }
.mc-formula { font-size: 9.5px; color: var(--faint); font-family: ui-monospace, SFMono-Regular, Consolas, monospace; }
.mc-err { font-size: 10px; color: var(--danger, var(--pink)); }
.mc-result { margin-top: 8px; padding: 8px 9px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); }
.mc-tex { padding: 8px 6px; margin-bottom: 6px; border-radius: 8px; background: var(--card); text-align: center; overflow-x: auto; font-size: 17px; }
.mc-tex-mini { display: inline-block; font-size: 13px; padding: 1px 4px; overflow-x: auto; max-width: 100%; }
.mc-kv { display: flex; align-items: baseline; flex-wrap: wrap; gap: 4px 8px; font-size: 10px; color: var(--faint); margin: 3px 0; }
.mc-kv b { color: var(--text-2); font-weight: 650; margin-right: 6px; }
.mc-scorebar { height: 5px; border-radius: 4px; background: var(--line); overflow: hidden; margin: 4px 0 5px; }
.mc-scorebar i { display: block; height: 100%; border-radius: 4px; background: linear-gradient(90deg, var(--accent), var(--mint)); }
.mc-warn { margin: 5px 0; padding: 5px 7px; border-radius: 7px; background: var(--amber-soft); color: var(--amber); font-size: 10px; line-height: 1.5; }
.mc-list { display: flex; flex-direction: column; gap: 4px; margin-top: 5px; }
.mc-item { display: flex; gap: 6px; font-size: 10px; color: var(--muted); line-height: 1.45; }
.mc-item b { color: var(--amber); font-family: ui-monospace, Consolas, monospace; font-size: 9px; flex-shrink: 0; }
.mc-cand { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 5px 7px; border-radius: 8px; background: var(--amber-soft); border: 1px solid color-mix(in srgb, var(--amber) 28%, var(--line)); }
.mc-cand b { display: block; font-size: 10.5px; color: var(--text-2); }
.mc-cand small { display: block; font-size: 9px; color: var(--muted); line-height: 1.45; margin-top: 1px; }
.mc-muted { font-size: 10px; color: var(--faint); line-height: 1.55; }
.mc-seg { padding: 6px 7px; border-radius: 8px; background: var(--card); border: 1px solid var(--line); margin-top: 5px; }
.mc-seg-head { display: flex; align-items: center; flex-wrap: wrap; gap: 4px; margin-bottom: 3px; }
.mc-seg-head b { font-size: 11px; color: var(--text); margin-right: 4px; }
.mc-tag { font-size: 9px; padding: 1px 5px; border-radius: 4px; background: var(--accent-soft); color: var(--accent); }
.mc-tag.score { background: var(--mint-soft); color: var(--mint); }
.mc-tag.warn { background: var(--amber-soft); color: var(--amber); }
.mc-issue-mini { font-size: 9.5px; color: var(--amber); line-height: 1.5; margin-top: 2px; }
.mc-grid2 { display: grid; grid-template-columns: minmax(0, 1.35fr) minmax(0, 1fr); gap: 8px; align-items: start; }
.mc-frow { display: flex; align-items: center; gap: 6px; padding: 5px 0; border-bottom: 1px dashed var(--line); }
.mc-fid { width: 76px !important; height: 28px !important; font-size: 10.5px; padding: 0 5px; flex-shrink: 0; }
.mc-fw, .mc-fp { flex: 1; min-width: 0; }
.mc-fw label, .mc-fp label { display: block; font-size: 9.5px; color: var(--muted); margin-bottom: 1px; font-variant-numeric: tabular-nums; }
.mc-fw input[type="range"], .mc-fp input[type="range"] { width: 100%; accent-color: var(--accent); height: 14px; }
.mc-gates { display: flex; align-items: center; flex-wrap: wrap; gap: 6px 10px; margin-top: 6px; font-size: 10px; color: var(--muted); }
.mc-gates .mc-check { margin-left: 0; }
.mc-mini { width: 52px !important; height: 24px !important; font-size: 10px; padding: 0 4px; text-align: center; }
.mc-fusion-big { display: flex; align-items: center; gap: 10px; margin-bottom: 4px; }
.mc-fusion-big > b { font-size: 24px; font-weight: 850; color: var(--text); font-variant-numeric: tabular-nums; }
.mc-decision { display: inline-flex; align-items: center; height: 22px; padding: 0 8px; border-radius: 6px; font-size: 10px; font-weight: 700; }
.mc-decision.d-show { background: var(--mint-soft); color: var(--mint); }
.mc-decision.d-mark { background: var(--accent-soft); color: var(--accent); }
.mc-decision.d-review { background: var(--amber-soft); color: var(--amber); }
.mc-decision.d-confirm { background: var(--pink-soft); color: var(--pink); }
.mc-table { width: 100%; border-collapse: collapse; margin-top: 6px; font-size: 9.5px; font-variant-numeric: tabular-nums; }
.mc-table th { text-align: left; font-weight: 600; color: var(--faint); padding: 3px 4px; border-bottom: 1px solid var(--line); font-size: 9px; white-space: nowrap; }
.mc-table td { padding: 3px 4px; color: var(--muted); border-bottom: 1px dashed var(--line); }
.mc-table tr:last-child td { border-bottom: none; }
.mc-policy { display: flex; align-items: center; gap: 8px; padding: 6px 0; border-bottom: 1px dashed var(--line); }
.mc-policy:last-of-type { border-bottom: none; }
.mc-policy small { font-size: 10px; color: var(--muted); line-height: 1.45; }
.mc-m4 { display: grid; grid-template-columns: minmax(0, 1.5fr) minmax(0, 1fr); gap: 12px; }
.mc-m4-now { display: flex; align-items: center; gap: 9px; margin-bottom: 6px; }
.mc-m4-code { min-width: 42px; height: 34px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center; font-size: 14px; font-weight: 850; background: var(--accent-soft); color: var(--accent); }
.mc-m4-code.m4-count { background: var(--mint-soft); color: var(--mint); }
.mc-m4-code.m4-pause { background: var(--pink-soft); color: var(--pink); }
.mc-m4-code.m4-pending { background: var(--amber-soft); color: var(--amber); }
.mc-m4-title { flex: 1; min-width: 0; }
.mc-m4-title b { display: block; font-size: 12.5px; color: var(--text); }
.mc-m4-title small { display: block; font-size: 10px; color: var(--muted); line-height: 1.45; margin-top: 2px; }
.mc-m4-conf { text-align: right; flex-shrink: 0; }
.mc-m4-conf b { display: block; font-size: 18px; color: var(--text); font-variant-numeric: tabular-nums; }
.mc-m4-conf small { display: block; font-size: 9px; color: var(--faint); }
.mc-wins { display: flex; flex-direction: column; gap: 3px; margin-top: 6px; }
.mc-win { display: flex; align-items: center; flex-wrap: wrap; gap: 3px 7px; padding: 4px 7px; border-radius: 7px; background: var(--field); font-size: 9px; color: var(--faint); }
.mc-win b { color: var(--accent); font-size: 9.5px; min-width: 26px; }
.mc-wf { font-variant-numeric: tabular-nums; color: var(--muted); }
.mc-m4-side { padding-left: 12px; border-left: 1px dashed var(--line); }
.mc-m4-side .mc-muted { display: block; margin-top: 6px; }
.mc-set { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 5px 0; font-size: 10.5px; color: var(--muted); border-bottom: 1px dashed var(--line); }
.mc-set .num-stepper input { width: 44px !important; }
.mc-fb-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); gap: 7px; }
.mc-fb-card { padding: 8px 10px; border-radius: 10px; background: var(--field); border: 1px solid var(--line); }
.mc-fb-card b { display: inline-block; font-size: 11px; color: var(--accent); margin-right: 6px; }
.mc-fb-card span { font-size: 10.5px; color: var(--text-2); font-weight: 650; }
.mc-fb-card small { display: block; margin-top: 3px; font-size: 9.5px; color: var(--faint); line-height: 1.45; }
/* ---- V10.2.1-M recognition center + M5 testbench ---- */
.rec-modes { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 6px; margin: 4px 0 8px; }
.rec-mode { display: flex; flex-direction: column; align-items: flex-start; gap: 3px; padding: 8px 9px; border-radius: 10px; text-align: left; background: var(--field); border: 1px solid var(--line); color: var(--text-2); transition: all var(--t-fast); }
.rec-mode:hover { border-color: color-mix(in srgb, var(--accent) 45%, transparent); }
.rec-mode.on { background: var(--accent-soft); border-color: var(--accent); color: var(--text); box-shadow: inset 0 0 0 1px color-mix(in srgb, var(--accent) 35%, transparent); }
.rec-mode b { font-size: 11.5px; font-weight: 700; }
.rec-mode.on b { color: var(--accent); }
.rec-mode small { font-size: 9.5px; color: var(--faint); line-height: 1.45; }
.rec-policy { display: flex; flex-wrap: wrap; gap: 4px; margin-bottom: 7px; }
.rec-chip { display: inline-flex; align-items: center; padding: 2px 6px; border-radius: 6px; background: var(--field); border: 1px solid var(--line); font-size: 9.5px; color: var(--muted); white-space: nowrap; }
.rec-matrix { margin-top: 4px; font-size: 10px; }
.rec-matrix th { white-space: normal; line-height: 1.35; vertical-align: top; }
.rec-matrix td { white-space: normal; line-height: 1.45; vertical-align: top; font-size: 9.5px; }
.rec-matrix th:first-child, .rec-matrix td:first-child { width: 76px; color: var(--text-2); font-weight: 650; }
.rec-col-on { background: color-mix(in srgb, var(--accent) 11%, transparent) !important; color: var(--text) !important; }
.rec-engine { padding: 7px 0; border-bottom: 1px dashed var(--line); }
.rec-engine-head { display: flex; align-items: baseline; justify-content: space-between; gap: 8px; margin-bottom: 4px; }
.rec-engine-head b { font-size: 11px; color: var(--text-2); }
.rec-engine-head small { font-size: 9px; color: var(--faint); text-align: right; line-height: 1.35; }
.rec-engine-row { display: flex; align-items: center; gap: 5px; }
.rec-url { flex: 1; min-width: 0; height: 27px !important; font-size: 10.5px !important; padding: 0 8px !important; }
.rec-priority { margin-top: 7px; align-items: flex-start; font-size: 10px; line-height: 1.55; color: var(--text-2); }
.rec-priority input { margin-top: 2px; flex-shrink: 0; }
.mc-muted code { font-size: 9.5px; padding: 0 3px; border-radius: 4px; background: var(--field); color: var(--text-2); }
.rec-probe { margin-top: 4px; font-size: 9.5px; line-height: 1.45; padding: 4px 7px; border-radius: 7px; word-break: break-all; }
.rec-probe.ok { color: var(--mint); background: color-mix(in srgb, var(--mint) 10%, transparent); border: 1px solid color-mix(in srgb, var(--mint) 28%, transparent); }
.rec-probe.err { color: #ff9bae; background: rgba(255, 92, 122, .1); border: 1px solid rgba(255, 92, 122, .28); }
.m5-card { display: flex; flex-direction: column; gap: 6px; }
.m5-status { display: flex; align-items: center; justify-content: space-between; gap: 8px; flex-wrap: wrap; padding-bottom: 7px; border-bottom: 1px dashed var(--line); }
.m5-status-info { display: flex; flex-direction: column; gap: 2px; min-width: 180px; }
.m5-status-info b { font-size: 11.5px; color: var(--text-2); }
.m5-status-info span { font-size: 10px; color: var(--muted); line-height: 1.45; }
.m5-status-actions { display: flex; align-items: center; gap: 4px; flex-wrap: wrap; justify-content: flex-end; }
.m5-result { display: flex; flex-direction: column; gap: 8px; }
.m5-summary { display: flex; align-items: center; flex-wrap: wrap; gap: 5px; font-size: 11px; }
.m5-summary b { font-size: 11px; color: var(--text-2); }
.m5-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 8px; }
.m5-grid > div { padding: 8px 9px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); min-width: 0; }
.m5-grid > div > b { display: block; margin-bottom: 4px; font-size: 10px; color: var(--accent); font-weight: 650; }
.m5-text { margin: 0; font-size: 11px; color: var(--text-2); line-height: 1.55; white-space: pre-wrap; word-break: break-word; }
.m5-opt { font-size: 10.5px; color: var(--text-2); line-height: 1.55; }
.m5-chips { display: flex; flex-wrap: wrap; gap: 4px; }
.m5-line { font-size: 10.5px; color: var(--text-2); line-height: 1.55; word-break: break-word; }
.m5-validation { padding: 7px 9px; border-radius: 9px; background: color-mix(in srgb, var(--mint) 6%, transparent); border: 1px solid color-mix(in srgb, var(--mint) 22%, transparent); display: flex; flex-direction: column; gap: 4px; }
.m5-details { border-radius: 9px; background: var(--field); border: 1px solid var(--line); padding: 7px 9px; }
.m5-details summary { font-size: 10.5px; color: var(--muted); cursor: pointer; line-height: 1.45; }
.m5-details pre { margin: 7px 0 0; max-height: 220px; overflow: auto; padding: 8px; border-radius: 7px; background: rgba(0, 0, 0, .22); color: var(--text-2); font-size: 10px; line-height: 1.5; font-family: ui-monospace, SFMono-Regular, Consolas, monospace; white-space: pre-wrap; word-break: break-word; }
.m5-match { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 3px 8px; align-items: center; padding: 7px 9px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); }
.m5-match-main { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
.m5-match-main b { font-size: 11px; color: var(--text-2); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.m5-match-main small { font-size: 9.5px; color: var(--faint); }
.m5-match p { grid-column: 1 / -1; margin: 0; font-size: 10px; color: var(--muted); line-height: 1.45; }
.m5-cluster { padding: 7px 9px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); display: flex; flex-direction: column; gap: 2px; }
.m5-cluster b { font-size: 11px; color: var(--text-2); }
.m5-cluster small { font-size: 9.5px; color: var(--faint); line-height: 1.45; }
.m5-cluster p { margin: 0; font-size: 10px; color: var(--muted); line-height: 1.45; }
@media (max-width: 760px) {
  .rec-modes, .m5-grid { grid-template-columns: 1fr; }
  .mc-grid, .mc-grid2, .mc-m4 { grid-template-columns: 1fr; }
  .mc-m4-side { padding-left: 0; border-left: none; border-top: 1px dashed var(--line); padding-top: 8px; }
}

@media (max-width: 760px) {
  .sm-mask { padding: 10px; }
  .sm-panel { height: 92vh; }
  .sm-nav { width: 54px; padding: 8px 4px; }
  .sm-tab span { display: none; }
  .sm-tab { justify-content: center; padding: 9px 0; }
  .sm-nav-foot { display: none; }
  .sm-content { padding: 14px 14px 20px; }
  .theme-grid, .sc-grid, .kbd-list { grid-template-columns: 1fr; }
  .ai-modes { grid-template-columns: 1fr 1fr; }
  .af-row { grid-template-columns: 1fr; gap: 4px; }
  .af-models { padding-left: 0; }
  .af-hint { padding-left: 0; }
  .sd-thresholds { grid-template-columns: 1fr; }
  .tm-row { grid-template-columns: 1fr; gap: 5px; }
}

.ob-inline { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 11px 13px; margin-bottom: 12px; border-radius: 12px; border: 1px solid rgba(180,161,255,.28); background: linear-gradient(120deg, rgba(180,161,255,.1), rgba(102,217,183,.06)); }
.ob-inline b { display: block; font-size: 12.5px; color: var(--text); }
.ob-inline small { display: block; margin-top: 2px; font-size: 11px; line-height: 1.5; color: var(--muted); }
.ob-inline .btn { flex-shrink: 0; }
.ob-replay { display: flex; flex-direction: column; gap: 8px; padding: 11px 12px; border-radius: 12px; margin-bottom: 12px; }
.ob-replay-item { display: flex; align-items: center; justify-content: space-between; gap: 12px; }
.ob-replay-item b { display: block; font-size: 12px; color: var(--text); }
.ob-replay-item small { display: block; margin-top: 2px; font-size: 10.5px; line-height: 1.45; color: var(--muted); }
.ob-replay-item .btn { flex-shrink: 0; }

/* ---- V10.5-M engine cache & background tasks ---- */
.rec-arch-card { margin-top: 10px; display: flex; flex-direction: column; gap: 6px; }
.chip-warn { color: #ffcf8a !important; border-color: rgba(255, 190, 100, .32) !important; background: rgba(255, 190, 100, .1) !important; }
.bg-task-list { display: flex; flex-direction: column; gap: 5px; margin-top: 2px; }
.bg-task-row { display: grid; grid-template-columns: auto minmax(90px, 1.2fr) auto minmax(120px, 2fr) auto; align-items: center; gap: 8px; padding: 6px 8px; border-radius: 9px; background: var(--field); border: 1px solid var(--line); font-size: 10px; }
.bg-task-status { padding: 1px 6px; border-radius: 5px; font-size: 9.5px; background: var(--accent-soft); color: var(--accent); white-space: nowrap; }
.bg-task-row.st-running .bg-task-status { background: rgba(255, 190, 100, .16); color: #ffcf8a; }
.bg-task-row.st-done .bg-task-status { background: color-mix(in srgb, var(--mint) 16%, transparent); color: var(--mint); }
.bg-task-row.st-failed .bg-task-status, .bg-task-row.st-cancelled .bg-task-status { background: rgba(255, 92, 122, .14); color: #ff9bae; }
.bg-task-label { font-size: 10.5px; color: var(--text-2); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.bg-task-progress { font-size: 9.5px; color: var(--muted); font-variant-numeric: tabular-nums; }
.bg-task-summary { font-size: 9.5px; color: var(--faint); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
@media (max-width: 760px) { .bg-task-row { grid-template-columns: auto 1fr auto; } .bg-task-summary { grid-column: 1 / -1; } }

/* V10.9-M 外部库搭配选择 */
.rec-combo-card { margin-top: 12px; }
.rec-profile-banner { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 9px 11px; border-radius: 11px; background: var(--accent-softer); border: 1px solid color-mix(in srgb, var(--accent) 25%, var(--line)); margin-bottom: 9px; flex-wrap: wrap; }
.rec-profile-banner b { display: block; font-size: 12.5px; color: var(--text); margin-bottom: 2px; }
.rec-profile-banner small { display: block; font-size: 10.5px; line-height: 1.55; color: var(--muted); max-width: 620px; }
.rec-profile-banner-actions { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
.rec-install-panel { margin: 0 0 10px; padding: 10px 12px; border-radius: 11px; border: 1px solid color-mix(in srgb, var(--accent) 32%, var(--line)); background: var(--panel); display: flex; flex-direction: column; gap: 6px; }
.rec-install-panel.ok { border-color: color-mix(in srgb, var(--mint) 50%, var(--line)); background: color-mix(in srgb, var(--mint) 6%, var(--panel)); }
.rec-install-panel.err { border-color: color-mix(in srgb, var(--danger) 45%, var(--line)); background: color-mix(in srgb, var(--danger) 5%, var(--panel)); }
.rip-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; font-size: 12px; color: var(--text); }
.rip-pct { font-variant-numeric: tabular-nums; font-weight: 700; color: var(--accent); }
.rec-install-panel.ok .rip-pct { color: var(--mint); }
.rec-install-panel.err .rip-pct { color: var(--danger); }
.rip-bar { height: 8px; border-radius: 999px; background: var(--field); border: 1px solid var(--line); overflow: hidden; }
.rip-bar i { display: block; height: 100%; border-radius: 999px; background: linear-gradient(90deg, var(--accent), var(--mint)); transition: width .25s ease; }
.rec-install-panel.err .rip-bar i { background: var(--danger); }
.rip-msg { font-size: 11px; line-height: 1.55; color: var(--muted); word-break: break-word; }
.rip-bytes { font-size: 10.5px; color: var(--faint); font-variant-numeric: tabular-nums; }
.rip-actions { display: flex; justify-content: flex-end; }
.rip-log { padding: 6px 8px; border-radius: 8px; background: var(--field); border: 1px dashed var(--line); font-size: 10px; line-height: 1.55; color: var(--faint); max-height: 58px; overflow: hidden; word-break: break-all; }
.rec-profile-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(238px, 1fr)); gap: 8px; margin-bottom: 9px; }
.rec-profile-card { display: flex; flex-direction: column; gap: 6px; padding: 10px 11px; border-radius: 13px; border: 1px solid var(--line); background: var(--field); transition: all var(--t-fast); min-width: 0; }
.rec-profile-card:hover { border-color: var(--line-strong); box-shadow: var(--shadow); }
.rec-profile-card.rec { border-color: color-mix(in srgb, var(--mint) 45%, var(--line)); background: color-mix(in srgb, var(--mint) 4%, var(--field)); }
.rec-profile-card.on { border-color: var(--accent); box-shadow: 0 0 0 2px var(--accent-soft); }
.rpc-head { display: flex; align-items: center; gap: 5px; flex-wrap: wrap; }
.rpc-head b { font-size: 13px; color: var(--text); }
.rpc-badge { font-size: 9.5px; font-weight: 700; padding: 1px 6px; border-radius: 99px; background: var(--panel); border: 1px solid var(--line); color: var(--muted); white-space: nowrap; }
.rpc-badge.rec { background: var(--mint-soft); color: var(--mint); border-color: transparent; }
.rpc-badge.on { background: var(--accent-soft); color: var(--accent); border-color: transparent; }
.rpc-desc { margin: 0; font-size: 11px; line-height: 1.6; color: var(--muted); min-height: 35px; }
.rpc-chips { display: flex; flex-wrap: wrap; gap: 4px; }
.rpc-chip { font-size: 9.5px; font-weight: 600; padding: 2px 6px; border-radius: 6px; background: var(--panel); border: 1px solid var(--line); color: var(--text-2); }
.rpc-chip.ok { border-color: color-mix(in srgb, var(--mint) 35%, var(--line)); color: var(--mint); }
.rpc-chip.miss { border-style: dashed; color: var(--amber); border-color: color-mix(in srgb, var(--amber) 40%, var(--line)); }
.rpc-meta { display: flex; flex-direction: column; gap: 2px; font-size: 10px; color: var(--faint); line-height: 1.5; }
.rpc-missing { font-size: 10.5px; color: var(--amber); line-height: 1.5; }
.rpc-ready { font-size: 10.5px; color: var(--mint); font-weight: 600; }
.rpc-cmd { padding: 5px 7px; border-radius: 7px; background: var(--panel); border: 1px dashed var(--line); overflow-x: auto; }
.rpc-cmd code, .rec-catalog-table code { font-family: ui-monospace, Menlo, Consolas, monospace; font-size: 9.5px; color: var(--muted); white-space: nowrap; }
.rpc-foot { display: flex; align-items: center; justify-content: space-between; gap: 6px; margin-top: auto; flex-wrap: wrap; }
.rpc-foot small { font-size: 9.5px; color: var(--faint); line-height: 1.5; flex: 1; min-width: 100px; }
.rpc-foot code { font-size: 9.5px; color: var(--muted); }
.rec-catalog-wrap { margin-top: 8px; max-height: 300px; overflow: auto; border: 1px solid var(--line); border-radius: 11px; }
.rec-catalog-table { width: 100%; font-size: 10.5px; border-collapse: collapse; }
.rec-catalog-table th { position: sticky; top: 0; background: var(--panel); text-align: left; padding: 7px 8px; color: var(--muted); font-weight: 700; border-bottom: 1px solid var(--line); white-space: nowrap; }
.rec-catalog-table td { padding: 7px 8px; vertical-align: top; border-bottom: 1px solid var(--line); color: var(--muted); line-height: 1.5; }
.rec-catalog-table td b { color: var(--text-2); font-weight: 650; }
.rc-note { display: block; font-size: 9.5px; color: var(--faint); margin-top: 2px; }

/* V10.9-M 本地大模型搭配 */
.local-llm-card { padding: 11px 12px; border-radius: 14px; margin-bottom: 11px; }
.llm-head { display: flex; align-items: flex-start; justify-content: space-between; gap: 10px; margin-bottom: 9px; flex-wrap: wrap; }
.llm-head b { display: block; font-size: 12.5px; color: var(--text); margin-bottom: 3px; }
.llm-head small { display: block; font-size: 10.5px; color: var(--muted); line-height: 1.6; max-width: 660px; }
.llm-pill { font-size: 10px; font-weight: 700; padding: 3px 8px; border-radius: 99px; background: var(--mint-soft); color: var(--mint); white-space: nowrap; }
.llm-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(176px, 1fr)); gap: 7px; }
.llm-card { text-align: left; display: flex; flex-direction: column; gap: 5px; padding: 9px 10px; border-radius: 11px; border: 1px solid var(--line); background: var(--field); transition: all var(--t-fast); min-width: 0; }
.llm-card:hover { transform: translateY(-1px); border-color: var(--line-strong); box-shadow: var(--shadow); }
.llm-card.on { border-color: var(--accent); background: var(--accent-soft); box-shadow: 0 0 0 2px var(--accent-soft); }
.llm-top { display: flex; align-items: center; justify-content: space-between; gap: 5px; }
.llm-top b { font-size: 11.5px; color: var(--text); line-height: 1.35; }
.llm-top em { font-style: normal; font-size: 9px; font-weight: 700; padding: 1px 5px; border-radius: 99px; background: var(--accent-soft); color: var(--accent); white-space: nowrap; }
.llm-desc { font-size: 10px; line-height: 1.55; color: var(--muted); flex: 1; }
.llm-meta { font-size: 9.5px; color: var(--faint); line-height: 1.5; }
.llm-card code { font-size: 9.5px; color: var(--mint); background: var(--panel); padding: 2px 5px; border-radius: 5px; border: 1px solid var(--line); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.llm-setup { margin-top: 8px; font-size: 10.5px; color: var(--muted); }
.llm-setup summary { cursor: pointer; color: var(--accent); font-weight: 600; }
.llm-setup pre { margin: 6px 0 0; padding: 8px 9px; border-radius: 9px; background: var(--panel); border: 1px solid var(--line); overflow-x: auto; font-family: ui-monospace, Menlo, Consolas, monospace; font-size: 10px; line-height: 1.6; color: var(--text-2); }
.llm-hint { margin-top: 7px; font-size: 10px; color: var(--faint); line-height: 1.55; }
/* V11.0 学习阶段默认学科分类 */
.stage-pick { display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 7px; margin: 10px 0 10px; }
.stage-card { display: flex; flex-direction: column; align-items: flex-start; gap: 3px; padding: 9px 10px; border-radius: 11px; background: var(--field); border: 1px solid var(--line); text-align: left; transition: all var(--t-fast); min-width: 0; }
.stage-card b { font-size: 13px; color: var(--text); font-weight: 750; }
.stage-card small { font-size: 9.5px; color: var(--faint); line-height: 1.35; overflow: hidden; text-overflow: ellipsis; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; }
.stage-card:hover { border-color: var(--line-strong); transform: translateY(-1px); }
.stage-card.on { border-color: var(--accent); background: var(--accent-soft); box-shadow: 0 0 0 2px var(--accent-soft); }
.stage-card.on b { color: var(--accent); }
.stage-now { display: flex; flex-wrap: wrap; align-items: center; gap: 5px; margin-bottom: 8px; padding: 8px 10px; border-radius: 10px; background: var(--field); border: 1px dashed var(--line); font-size: 10.5px; color: var(--muted); line-height: 1.5; }
.stage-now .sn-label { width: 100%; color: var(--faint); }
.stage-sub-chip { padding: 2px 7px; border-radius: 6px; background: var(--accent-softer); border: 1px solid var(--line); color: var(--text-2); font-size: 10.5px; }
@media (max-width: 760px) { .stage-pick { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
</style>
