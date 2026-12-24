<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="state.onboarding.open" class="ob-mask" data-testid="onboarding-wizard" @click.self="skipAll">
        <div class="ob-panel" role="dialog" aria-modal="true" aria-label="星月学习工作台新手引导">
          <header class="ob-head">
            <div class="ob-brand">
              <span class="ob-logo"><Moon :size="19" /></span>
              <div>
                <b>欢迎使用星月学习工作台</b>
                <small>V12.1.0 · 首次使用引导（约 2 分钟）</small>
              </div>
            </div>
            <button class="ob-close" data-testid="ob-skip-all" title="跳过引导（稍后可在设置中重新打开）" @click="skipAll"><X :size="16" /></button>
          </header>

          <div class="ob-progress">
            <div v-for="(s, i) in STEPS" :key="s" class="ob-pi" :class="{ on: i === step, done: i < step }">
              <span class="ob-pi-dot">{{ i < step ? '✓' : i + 1 }}</span>
              <span>{{ s }}</span>
              <i v-if="i < STEPS.length - 1" class="ob-pi-line"></i>
            </div>
          </div>

          <div class="ob-body">
            <!-- 0 欢迎 -->
            <section v-if="step === 0" class="ob-step" data-testid="ob-step-0">
              <div class="ob-hero">
                <span class="ob-kicker"><Sparkles :size="13" /> 第一次见面，先带你快速上手</span>
                <h2>把题目、课堂和错题，收进一个会自动整理的工作台</h2>
                <p>接下来大约两分钟：选择你的学习阶段与默认学科分类，连接 AI（以 DeepSeek 为例），自动配置好本地识别引擎，再带你认识工作台的新功能。每一步都可以跳过，之后在「设置 → 关于 V11」重新打开。</p>
              </div>
              <div class="ob-stage-box">
                <div class="osb-title"><Layers3 :size="13" /> 选择学习阶段，自动准备默认学科分类</div>
                <div class="ob-stage-grid">
                  <button v-for="st in STUDY_STAGES" :key="st" class="ob-stage-card" :class="{ on: state.settings.stage === st }" @click="pickStage(st)">
                    <b>{{ st }}</b><small>{{ stagePresetPreview(st) }}</small>
                  </button>
                </div>
                <div class="osb-hint">大一至大四共用一套大学默认学科，高中、初中各自一套；选完后可在左侧「学科」随时新增、重命名、换色或拖到文件夹，也可以之后在设置里随时切换阶段。</div>
              </div>
              <div class="ob-agenda">
                <div class="ob-agenda-item"><span>1</span><div><b>连接 AI</b><small>DeepSeek / 自定义接口 / 稍后配置</small></div></div>
                <div class="ob-agenda-item"><span>2</span><div><b>自动配置</b><small>OCR、公式复核、手写、向量 5 引擎</small></div></div>
                <div class="ob-agenda-item"><span>3</span><div><b>新功能速览</b><small>时间可视化、学习小窗、画板小窗</small></div></div>
                <div class="ob-agenda-item"><span>4</span><div><b>学习与隐私</b><small>自动计时、归档节奏与数据边界</small></div></div>
              </div>
              <div class="ob-features ob-features-6">
                <div class="ob-feat">
                  <span class="ob-feat-ico"><ScanLine :size="18" /></span>
                  <b>截图收题</b>
                  <small>按 Alt+Q 框选题目，内容先收进后台不打断屏幕；AI 定时整理重点、关联知识、易错提醒、自测和错题，所有公式自动识别上下标。</small>
                </div>
                <div class="ob-feat">
                  <span class="ob-feat-ico mint"><Sparkles :size="18" /></span>
                  <b>星月助手</b>
                  <small>使用你选择的 AI 总结笔记、解析原题、生成同类题；公式、化学式和上下标会自动渲染。</small>
                </div>
                <div class="ob-feat">
                  <span class="ob-feat-ico amber"><NotebookPen :size="18" /></span>
                  <b>错题本与复习</b>
                  <small>错题自动归档并安排复习；参考答案默认收起，先主动回忆再展开核对。</small>
                </div>
                <div class="ob-feat">
                  <span class="ob-feat-ico blue"><PenTool :size="18" /></span>
                  <b>手写画板与小窗</b>
                  <small>压感笔迹、书写稳定、局部擦除、套索缩放；还能把画板缩成可拖动小窗浮在题目上方演算。</small>
                </div>
                <div class="ob-feat">
                  <span class="ob-feat-ico mint"><Clock3 :size="18" /></span>
                  <b>学习时间可视化</b>
                  <small>自动统计每日 / 分类 / 小时节律，查看趋势、占比和目标完成度；学习小窗可折叠成计时胶囊。</small>
                </div>
                <div class="ob-feat">
                  <span class="ob-feat-ico amber"><ImageIcon :size="18" /></span>
                  <b>图片与画板互动</b>
                  <small>错题、收集箱、学习卡片里的图片都能点开预览，缩略图悬停即可小窗批注或全屏批注，原图始终保留。</small>
                </div>
              </div>
              <div class="ob-note"><ShieldCheck :size="13" /> API Key 与学习数据只保存在本机；不配置 AI 也可以先用离线规则整理。</div>
              <div class="ob-actions">
                <button class="ob-btn primary lg" data-testid="ob-start" @click="goStep(1)">开始配置 AI <ArrowRight :size="15" /></button>
              </div>
            </section>

            <!-- 1 配置 AI -->
            <section v-else-if="step === 1" class="ob-step" data-testid="ob-step-1">
              <div class="ob-hero compact">
                <span class="ob-kicker"><Bot :size="13" /> 第一步 · 连接 AI</span>
                <h2>以 DeepSeek 为例，配置你的 AI API</h2>
                <p>配置一次，截图后的自动整理、错题归档、星月助手和「AI 整理」都会使用这里选择的模型，不需要再逐个填写。</p>
              </div>

              <div class="ob-ai-layout">
                <div class="ob-guide">
                  <div class="ob-guide-title">获取 DeepSeek API Key</div>
                  <ol>
                    <li><span>1</span><div><b>打开 DeepSeek 开放平台</b><small>在浏览器访问下方地址并登录</small><code>https://platform.deepseek.com/api_keys</code><button class="ob-mini" data-testid="ob-copy-url" @click="copyUrl"><Copy :size="11" />复制地址</button></div></li>
                    <li><span>2</span><div><b>创建 API Key</b><small>点击「创建 API key」，复制以 <code>sk-</code> 开头的密钥。</small></div></li>
                    <li><span>3</span><div><b>粘贴并测试连接</b><small>填到右侧，先点「测试连接」，通过后保存。</small></div></li>
                  </ol>
                  <div class="ob-guide-foot"><ShieldCheck :size="12" /> 密钥只写进本机设置，不会上传到除该接口外的任何位置。</div>
                </div>

                <div class="ob-form-card">
                  <div class="ob-modes" role="tablist" aria-label="AI 提供方">
                    <button v-for="m in MODES" :key="m.id" class="ob-mode" :class="{ on: mode === m.id }" :data-testid="'ob-mode-' + m.id" @click="pickMode(m.id)">
                      {{ m.name }}<small>{{ m.desc }}</small>
                    </button>
                  </div>

                  <template v-if="mode !== 'skip'">
                    <label class="ob-field">
                      <span>API Key <em v-if="mode === 'deepseek'">必需</em></span>
                      <div class="ob-key-wrap">
                        <input v-model.trim="form.apiKey" data-testid="ob-api-key" :type="showKey ? 'text' : 'password'" placeholder="sk-..." autocomplete="off" spellcheck="false" @keydown.enter="imeEnter($event, saveAndContinue)" />
                        <button class="ob-eye" type="button" :title="showKey ? '隐藏密钥' : '显示密钥'" @click="showKey = !showKey"><EyeOff v-if="showKey" :size="14" /><Eye v-else :size="14" /></button>
                      </div>
                    </label>
                    <label class="ob-field">
                      <span>接口地址 Base URL</span>
                      <input v-model.trim="form.baseUrl" data-testid="ob-base-url" placeholder="https://api.deepseek.com" autocomplete="off" spellcheck="false" />
                    </label>
                    <label class="ob-field">
                      <span>默认模型</span>
                      <input v-model.trim="form.model" data-testid="ob-model" placeholder="deepseek-flash" autocomplete="off" spellcheck="false" />
                      <small>{{ mode === 'deepseek' ? '当前 DeepSeek 官方默认模型为 deepseek-flash，也可改成账号可用的模型名。' : 'OpenAI 兼容接口的模型名称，例如 qwen2.5:7b、gpt-4o-mini。' }}</small>
                    </label>

                    <div class="ob-test-row">
                      <button class="ob-btn sm" data-testid="ob-test" :disabled="testing || saving" @click="testConnection">
                        <LoaderCircle v-if="testing" :size="13" class="spin" /><PlugZap v-else :size="13" />{{ testing ? '正在测试…' : '测试连接' }}
                      </button>
                      <span v-if="testResult" class="ob-test-result" :class="{ ok: testResult.ok }" data-testid="ob-test-result">
                        <CheckCircle2 v-if="testResult.ok" :size="13" /><X v-else :size="13" />{{ testResult.info }}
                      </span>
                    </div>
                    <div v-if="error" class="ob-error" data-testid="ob-error">{{ error }}</div>
                    <div class="ob-form-actions">
                      <button class="ob-btn" @click="goStep(0)"><ArrowLeft :size="13" />上一步</button>
                      <button class="ob-btn primary" data-testid="ob-save-ai" :disabled="saving || testing" @click="saveAndContinue">
                        <LoaderCircle v-if="saving" :size="13" class="spin" /><Check v-else :size="14" />{{ saving ? '正在保存…' : '保存配置并继续' }}<ArrowRight v-if="!saving" :size="14" />
                      </button>
                    </div>
                    <button class="ob-link-btn" data-testid="ob-skip-ai" @click="skipAi">稍后配置，先用离线规则体验</button>
                  </template>

                  <template v-else>
                    <div class="ob-skip-card">
                      <span class="ob-feat-ico"><Bot :size="18" /></span>
                      <div>
                        <b>先不配置 AI</b>
                        <p>仍然可以使用笔记、公式、画板、错题本和截图收集。AI 整理、星月助手将使用本地规则或离线降级；之后可在「设置 → AI 模型」随时填写 DeepSeek API Key。</p>
                      </div>
                    </div>
                    <div class="ob-form-actions">
                      <button class="ob-btn" @click="goStep(0)"><ArrowLeft :size="13" />上一步</button>
                      <button class="ob-btn primary" data-testid="ob-skip-continue" @click="skipAi">继续，使用离线整理<ArrowRight :size="14" /></button>
                    </div>
                  </template>
                </div>
              </div>

              <div class="ob-faq">
                <div class="ob-faq-item">
                  <b><PlugZap :size="13" />怎么确认配置成功？</b>
                  <small>点「测试连接」出现绿色结果即可；保存后顶部状态栏和 AI 面板都会显示当前模型，截图自动整理与星月助手会直接跟随它。</small>
                </div>
                <div class="ob-faq-item">
                  <b><LockKeyhole :size="13" />密钥安全吗？</b>
                  <small>API Key 只写入本机设置并直连你填写的 Base URL，不会经过星月服务器；换电脑时在设置里重新填写即可。</small>
                </div>
                <div class="ob-faq-item">
                  <b><RefreshCw :size="13" />连接失败 / 限流怎么办？</b>
                  <small>先核对 Base URL（DeepSeek 为 https://api.deepseek.com）、模型名和余额；失败时星月会自动降级到离线整理，已在「AI 模型」里保存的配置不会丢。</small>
                </div>
                <div class="ob-faq-item">
                  <b><Bot :size="13" />用别的模型可以吗？</b>
                  <small>可以。选「自定义接口」填任意 OpenAI 兼容地址，例如通义、硅基流动或本地 Ollama（http://127.0.0.1:11434/v1，可免密钥）。</small>
                </div>
              </div>
            </section>

            <!-- 2 自动配置识别引擎 -->
            <section v-else-if="step === 2" class="ob-step" data-testid="ob-step-2">
              <div class="ob-hero compact">
                <span class="ob-kicker"><Wand2 :size="13" /> 第二步 · 自动配置</span>
                <h2>外部模型与识别引擎，已经自动帮你配好</h2>
                <p>星月启动时会拉起内置本地识别网关，并自动把 OCR、公式复核、版面结构、手写识别和语义向量指向可用服务；你不需要手动填地址，也不用担心旧地址报错。想用更强的真实 RapidOCR / PaddleOCR / BGE，可在识别设置中心一键填入外部服务模板（8767）。</p>
              </div>

              <div class="ob-engine-card" data-testid="ob-engines">
                <div class="ob-engine-head">
                  <div class="ob-engine-status" :class="{ ok: engines.ok, bad: engines.done && !engines.ok }">
                    <LoaderCircle v-if="engines.busy" :size="16" class="spin" />
                    <CheckCircle2 v-else-if="engines.ok" :size="16" />
                    <X v-else :size="16" />
                    <b>{{ engines.busy ? '正在检查并自动配置识别引擎…' : engines.ok ? '自动配置完成' : '自动配置未完成' }}</b>
                  </div>
                  <button class="ob-btn sm" data-testid="ob-run-engines" :disabled="engines.busy" @click="runAutoEngines"><RefreshCw :size="12" :class="{ spin: engines.busy }" />重新检查</button>
                </div>
                <div class="ob-engine-notice" data-testid="ob-engines-notice">{{ engines.notice || '正在连接内置本地识别网关…' }}</div>
                <div class="ob-engine-list">
                  <div v-for="e in ENGINE_ROWS" :key="e.key" class="ob-engine-row">
                    <span class="ob-engine-dot" :class="{ ok: engines.ok }"></span>
                    <div><b>{{ e.label }}</b><small>{{ e.desc }}</small></div>
                    <span class="ob-engine-state">{{ engines.ok ? (engines.gateway && engines.gateway.baseUrl ? engines.gateway.baseUrl.replace(/^https?:\/\//, '') : '已就绪') : (engines.busy ? '配置中…' : '待重试') }}</span>
                  </div>
                </div>
                <div class="ob-engine-ai">
                  <Sparkles :size="14" />
                  <span v-if="aiSaved">AI 已保存：<b>{{ providerLabel }}</b> · {{ form.model || '默认模型' }}；笔记整理、星月助手和 AI 定时归档默认都跟随这个模型。</span>
                  <span v-else>尚未配置 AI：当前使用<b>离线规则整理</b>；随时可在「设置 → AI 模型」里填写 DeepSeek API Key。</span>
                </div>
              </div>

              <div class="ob-check-grid">
                <div class="ob-check"><CheckCircle2 :size="14" /><div><b>已自动填入地址</b><small>5 个引擎全部指向内置本地网关，不会残留失效的旧端口。</small></div></div>
                <div class="ob-check"><CheckCircle2 :size="14" /><div><b>无需手动启动服务</b><small>本地网关随机载调度，截图识别与画板手写识别都有兜底。</small></div></div>
                <div class="ob-check"><CheckCircle2 :size="14" /><div><b>高精度外部引擎可扩展</b><small>需要更强 OCR / 公式时，在识别设置中心点「填入外部服务模板（8767）」。</small></div></div>
                <div class="ob-check"><RefreshCw :size="14" /><div><b>什么时候需要重新检查</b><small>换电脑、改端口，或设置页提示连接失败时，点「一键自动配置」即可修复。</small></div></div>
              </div>
              <div class="ob-note"><ShieldCheck :size="13" /> 以后想改用本地或远程识别服务，可在「设置 → 模型内核 → 识别设置中心」调整，点「填入外部服务模板（8767）」接入真实 OCR，或点「一键自动配置」再次自动修复。</div>
              <div class="ob-actions between">
                <button class="ob-btn" @click="goStep(1)"><ArrowLeft :size="13" />上一步</button>
                <button class="ob-btn primary" data-testid="ob-next" @click="goStep(3)">下一步：新功能速览 <ArrowRight :size="14" /></button>
              </div>
            </section>

            <!-- 3 新功能速览 -->
            <section v-else-if="step === 3" class="ob-step" data-testid="ob-step-3">
              <div class="ob-hero compact">
                <span class="ob-kicker"><Sparkles :size="13" /> 第三步 · 新功能速览</span>
                <h2>学习时间、小窗和画板，都有了更顺手的用法</h2>
                <p>这些功能不需要额外设置，打开即可使用。先认识入口，等一下的界面导览还会带你逐个点一遍。</p>
              </div>

              <div class="ob-new-grid">
                <div class="ob-showcase">
                  <div class="ob-showcase-head"><span class="ob-feat-ico mint"><ChartLine :size="17" /></span><div><b>学习时间可视化</b><small>左侧导航「学习时间」</small></div></div>
                  <div class="ob-mock ob-mock-chart" aria-hidden="true">
                    <div class="ob-mock-ring"><i>72%</i></div>
                    <div class="ob-mock-bars"><span style="height:34%"></span><span style="height:58%"></span><span style="height:46%"></span><span style="height:82%"></span><span style="height:64%"></span><span style="height:92%"></span><span style="height:50%"></span></div>
                  </div>
                  <ul class="ob-bullets">
                    <li>今日大计时、每日目标环，目标可按 15 分钟调整</li>
                    <li>6 大分类占比 + 学习明细（文档 / AI / PDF / 星月）</li>
                    <li>7 / 14 / 30 天堆叠柱趋势，悬停看当天明细</li>
                    <li>24 小时学习节律与最近 7 天记录</li>
                  </ul>
                </div>

                <div class="ob-showcase">
                  <div class="ob-showcase-head"><span class="ob-feat-ico accent"><Minimize2 :size="17" /></span><div><b>学习小窗 &amp; 画板小窗</b><small>顶部栏两个小窗按钮</small></div></div>
                  <div class="ob-mock ob-mock-mini" aria-hidden="true">
                    <div class="ob-mock-win wide"><span class="ob-mock-dot"></span><b>学习小窗</b><i>01:24:35</i><em>展开</em></div>
                    <div class="ob-mock-win"><span class="ob-mock-dot mint"></span><b>画板小窗</b><i>✎ 快速演算</i><em>放大</em></div>
                  </div>
                  <ul class="ob-bullets">
                    <li>学习小窗折叠后是计时胶囊，展开能看分类、7 日趋势与明细</li>
                    <li>画板小窗可拖动、右下角缩放，迷你工具条随时换笔和颜色</li>
                    <li>小窗浮在其他界面之上，按 Esc 先退出小窗不丢内容</li>
                    <li>独立小窗里保存会自动记成一篇新笔记</li>
                  </ul>
                </div>

                <div class="ob-showcase">
                  <div class="ob-showcase-head"><span class="ob-feat-ico amber"><ImageIcon :size="17" /></span><div><b>图片 ↔ 画板 ↔ 笔记</b><small>错题本 / 收集箱 / 学习卡片</small></div></div>
                  <div class="ob-mock ob-mock-thumb" aria-hidden="true">
                    <div class="ob-mock-pic"><span>原题图片</span><i>批注 2 页</i></div>
                    <div class="ob-mock-anno"><i></i><i></i><i></i></div>
                  </div>
                  <ul class="ob-bullets">
                    <li>点击图片打开灯箱：缩放、多图切换、查看批注页</li>
                    <li>缩略图悬停出现「小窗批注 / 全屏批注」，不用先切到画板</li>
                    <li>批注保存回原错题或收集项，原题图片始终保留</li>
                    <li>收集箱转笔记 / 转错题时，批注页一起带过去</li>
                  </ul>
                </div>
              </div>

              <div class="ob-shortcut-row">
                <span><Keyboard :size="13" />常用快捷键</span>
                <b><kbd>Alt</kbd>+<kbd>Q</kbd> 截图收题</b>
                <b><kbd>Ctrl</kbd>+<kbd>N</kbd> 新建笔记</b>
                <b><kbd>Ctrl</kbd>+<kbd>K</kbd> 全局搜索</b>
                <b><kbd>Esc</kbd> 关闭弹层 / 退出小窗</b>
                <b><kbd>空格</kbd>+拖动 平移画布</b>
              </div>
              <div class="ob-actions between">
                <button class="ob-btn" @click="goStep(2)"><ArrowLeft :size="13" />上一步</button>
                <button class="ob-btn primary" data-testid="ob-next" @click="goStep(4)">下一步：学习与隐私 <ArrowRight :size="14" /></button>
              </div>
            </section>

            <!-- 4 学习与隐私 -->
            <section v-else-if="step === 4" class="ob-step" data-testid="ob-step-4">
              <div class="ob-hero compact">
                <span class="ob-kicker"><ShieldCheck :size="13" /> 第四步 · 学习检测与隐私</span>
                <h2>它会怎么陪你学，数据留在哪里</h2>
                <p>星月的自动化和统计都以「不打扰、只留在本机」为原则。以下是默认行为，之后都可以在设置里改。</p>
              </div>

              <div class="ob-privacy-grid">
                <div class="ob-priv"><span class="ob-feat-ico mint"><Timer :size="17" /></span><div><b>自动学习计时</b><small>按你设置的学习分类累计时长；空闲或离开会自动暂停并给补记卡片。行为检测只读窗口标题与键鼠空闲状态，不录屏不录音。</small></div></div>
                <div class="ob-priv"><span class="ob-feat-ico accent"><ScanLine :size="17" /></span><div><b>截图后台整理</b><small>Alt+Q 框选后先收进后台，不立刻跳回主界面；AI 默认每 1 分钟整理一次题目与知识点，重点、关联、易错、自测和错题一起归档。</small></div></div>
                <div class="ob-priv"><span class="ob-feat-ico amber"><BookOpenCheck :size="17" /></span><div><b>公式与参考答案</b><small>重点、关联知识、易错提醒、自测、错题和 AI 回复都会自动识别 LaTeX / 化学式并渲染上下标；自测参考答案默认收起，先思考再展开。</small></div></div>
                <div class="ob-priv"><span class="ob-feat-ico blue"><LockKeyhole :size="17" /></span><div><b>数据与密钥只在本机</b><small>笔记、错题、学习统计保存在本机数据目录；API Key 只存在本机设置且只发送给你配置的接口。视觉离屏检测默认关闭。</small></div></div>
              </div>

              <div class="ob-start-flow">
                <div class="ob-flow-head"><ListChecks :size="14" />推荐的第一天用法</div>
                <div class="ob-flow-steps">
                  <div><span>1</span><b>截一道题</b><small>按 Alt+Q 框选，后台自动接入 AI</small></div>
                  <div><span>2</span><b>看 AI 整理</b><small>在收集箱 / 错题本查看重点与自测</small></div>
                  <div><span>3</span><b>小窗批注</b><small>点错题图片缩略图，直接演算写过程</small></div>
                  <div><span>4</span><b>看时间趋势</b><small>在「学习时间」查看占比与 7 日节律</small></div>
                </div>
              </div>

              <div class="ob-actions between">
                <button class="ob-btn" @click="goStep(3)"><ArrowLeft :size="13" />上一步</button>
                <button class="ob-btn primary" data-testid="ob-next" @click="goStep(5)">下一步：完成设置 <ArrowRight :size="14" /></button>
              </div>
            </section>

            <!-- 5 完成 / 开始导览 -->
            <section v-else class="ob-step" data-testid="ob-step-5">
              <div class="ob-done-hero">
                <span class="ob-done-ring"><CheckCircle2 :size="34" /></span>
                <h2>配置完成，开始熟悉星月工作台</h2>
                <p>最后跟着界面导览点一遍，就能找到截图收题、学习时间、学习小窗、画板小窗、错题图片批注和设置入口。</p>
              </div>
              <div class="ob-summary">
                <div class="ob-sum-row"><CheckCircle2 :size="15" /><span>AI 配置</span><b>{{ aiSaved ? providerLabel + ' · ' + form.model : '已跳过，使用离线规则整理' }}</b></div>
                <div class="ob-sum-row"><CheckCircle2 :size="15" /><span>识别与外部模型</span><b>{{ engines.ok ? '已自动配置 5 个引擎' : '可使用内置本地网关' }}</b></div>
                <div class="ob-sum-row"><CheckCircle2 :size="15" /><span>截图与 AI 归档</span><b>后台收集 · 默认每 1 分钟定时整理</b></div>
                <div class="ob-sum-row"><CheckCircle2 :size="15" /><span>公式与参考答案</span><b>KaTeX 渲染 · 参考答案默认收起</b></div>
                <div class="ob-sum-row"><CheckCircle2 :size="15" /><span>学习时间与小窗</span><b>可视化统计 · 学习小窗 / 画板小窗</b></div>
                <div class="ob-sum-row"><CheckCircle2 :size="15" /><span>图片批注</span><b>错题 / 收集箱 / 学习卡片可直接小窗批注</b></div>
              </div>
              <div class="ob-tour-preview">
                <div><span>①</span>左侧知识库与学习时间</div>
                <div><span>②</span>顶部截图收题</div>
                <div><span>③</span>星月助手</div>
                <div><span>④</span>编辑工具栏与公式</div>
                <div><span>⑤</span>手写画板</div>
                <div><span>⑥</span>学习时间统计</div>
                <div><span>⑦</span>学习小窗</div>
                <div><span>⑧</span>画板小窗与错题批注</div>
                <div><span>⑨</span>状态栏与归档进度</div>
                <div><span>⑩</span>设置与模型管理</div>
              </div>
              <div class="ob-note"><ShieldCheck :size="13" /> 以后可在「设置 → 关于 V11 → 新手引导与界面速览」重新打开本引导。</div>
              <div class="ob-actions between">
                <button class="ob-btn" data-testid="ob-finish" @click="finishPlain">直接开始使用</button>
                <button class="ob-btn primary lg" data-testid="ob-start-tour" @click="beginTour"><Sparkles :size="15" />开始 2 分钟界面导览 <ArrowRight :size="14" /></button>
              </div>
            </section>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { ref, reactive, computed, watch, nextTick, onMounted, onBeforeUnmount } from 'vue'
import {
  Moon, Sparkles, ScanLine, NotebookPen, PenTool, ShieldCheck, CheckCircle2, LoaderCircle, X,
  ArrowRight, ArrowLeft, Check, RefreshCw, Wand2, Copy, Bot, PlugZap, Eye, EyeOff,
  Clock3, ChartLine, Minimize2, Timer, Image as ImageIcon, Keyboard, LockKeyhole, ListChecks,
  Target, Flame, MousePointer2, Layers3, BookOpenCheck
} from 'lucide-vue-next'
import {
  state, saveAiConfig, aiTest, copyText, toast, finishOnboarding, startFeatureTour, setStudyStage
} from '../store.js'
import { STUDY_STAGES, presetForStage, stageGroupOf, STAGE_GROUP_LABELS } from '../lib/stages.js'
import { imeEnter } from '../lib/ime.js'
import { call } from '../lib/bridge.js'

function stagePresetPreview(st) {
  const g = stageGroupOf(st)
  const p = presetForStage(st)
  return (STAGE_GROUP_LABELS[g] ? g + ' · ' : '') + p.slice(0, 4).join(' / ') + ' …'
}
async function pickStage(st) { await setStudyStage(st) }

const STEPS = ['欢迎', '连接 AI', '自动配置', '新功能速览', '学习与隐私', '完成']
const MODES = [
  { id: 'deepseek', name: 'DeepSeek', desc: '官方 API · 推荐' },
  { id: 'custom', name: '自定义接口', desc: 'OpenAI 兼容地址' },
  { id: 'skip', name: '暂不配置', desc: '使用离线规则' }
]
const ENGINE_ROWS = [
  { key: 'ocr', label: 'OCR 文字识别 / 题目截图解析', desc: '识别题目文字、公式与选项结构；本地网关兜底' },
  { key: 'formula', label: '公式复核（LaTeX / 化学式）', desc: '复核化学式与数学公式，输出可渲染 LaTeX' },
  { key: 'layout', label: '版面结构（题干 / 选项 / 答案解析）', desc: '拆分题干、选项、答案与知识点' },
  { key: 'handwriting', label: '手写识别（画板笔迹）', desc: '画板套索或整页笔迹转文字 / LaTeX' },
  { key: 'embed', label: '语义向量（相关笔记 / 去重）', desc: '本地 192 维语义向量，支持相关笔记与主题聚合' }
]
const DEEPSEEK_DEFAULT = { baseUrl: 'https://api.deepseek.com', model: 'deepseek-flash' }

const step = computed({
  get: () => state.onboarding.step || 0,
  set: (v) => { state.onboarding.step = Math.max(0, Math.min(5, Number(v) || 0)) }
})
const mode = ref('deepseek')
const form = reactive({ baseUrl: DEEPSEEK_DEFAULT.baseUrl, apiKey: '', model: DEEPSEEK_DEFAULT.model })
const showKey = ref(false)
const testing = ref(false)
const saving = ref(false)
const testResult = ref(null)
const error = ref('')
const aiSaved = ref(false)
const aiSkipped = ref(false)
const engines = reactive({ busy: false, done: false, ok: false, changed: 0, notice: '', gateway: null })

const providerLabel = computed(() => mode.value === 'deepseek' ? 'DeepSeek' : '自定义接口')

function savedProvider(id) {
  const p = (state.ai && state.ai.providers && state.ai.providers[id]) || {}
  return p && typeof p === 'object' ? p : {}
}
function fillMode(id) {
  const saved = savedProvider(id)
  if (id === 'deepseek') {
    form.baseUrl = saved.baseUrl || DEEPSEEK_DEFAULT.baseUrl
    form.model = saved.model || DEEPSEEK_DEFAULT.model
    form.apiKey = saved.apiKey || ''
  } else if (id === 'custom') {
    form.baseUrl = saved.baseUrl || ''
    form.model = saved.model || ''
    form.apiKey = saved.apiKey || ''
  }
}
function pickMode(id) {
  mode.value = id
  error.value = ''
  testResult.value = null
  if (id !== 'skip') fillMode(id)
}
function loadForms() {
  error.value = ''; testResult.value = null; testing.value = false; saving.value = false
  aiSaved.value = !!(state.ai && state.ai.mode && state.ai.mode !== 'offline' && state.ai.providers && Object.keys(state.ai.providers).length)
  aiSkipped.value = false
  const cur = state.ai && state.ai.mode
  const initial = cur === 'custom' ? 'custom' : 'deepseek'
  mode.value = initial
  fillMode(initial)
  engines.busy = false; engines.done = false; engines.ok = false; engines.changed = 0; engines.notice = ''; engines.gateway = null
}

function goStep(n) {
  error.value = ''
  if (n !== 1) testResult.value = null
  step.value = n
  if (n === 2) nextTick(() => { if (!engines.done && !engines.busy) runAutoEngines() })
}

function copyUrl() {
  copyText('https://platform.deepseek.com/api_keys')
}

function validate() {
  const base = form.baseUrl.trim(), key = form.apiKey.trim(), model = form.model.trim()
  if (!/^https?:\/\//i.test(base)) return '接口地址需要以 http:// 或 https:// 开头'
  if (!model) return '请填写默认模型名称'
  if (mode.value === 'deepseek' && !key) return '请先填写 DeepSeek API Key，或点击下方「稍后配置」先体验离线功能'
  if (mode.value === 'custom' && !/^(https?:\/\/(127\.0\.0\.1|localhost|\[::1\]))/i.test(base) && !key) return '云端自定义接口需要填写 API Key；本地地址可留空'
  return ''
}

async function testConnection() {
  if (testing.value || saving.value) return
  error.value = ''
  const base = form.baseUrl.trim(), key = form.apiKey.trim(), model = form.model.trim()
  if (mode.value === 'deepseek' && !key) { error.value = '请先填写 DeepSeek API Key，再测试连接'; testResult.value = null; return }
  if (!/^https?:\/\//i.test(base)) { error.value = '接口地址需要以 http:// 或 https:// 开头'; return }
  if (!model) { error.value = '请填写默认模型名称'; return }
  testing.value = true
  testResult.value = null
  try {
    const res = await aiTest({ mode: mode.value, providerId: mode.value, baseUrl: base, apiKey: key, model })
    testResult.value = { ok: !!res.ok, info: res.info || res.error || (res.ok ? '连接成功，模型可用' : '连接失败，请检查 API Key、地址或模型名') }
  } catch (e) {
    testResult.value = { ok: false, info: '测试失败：' + (e && e.message ? e.message : String(e)) }
  } finally { testing.value = false }
}

async function saveAndContinue() {
  if (saving.value || testing.value) return
  error.value = ''
  if (mode.value === 'skip') { skipAi(); return }
  const msg = validate()
  if (msg) { error.value = msg; return }
  saving.value = true
  try {
    const cfg = {
      mode: mode.value,
      providerId: mode.value,
      baseUrl: form.baseUrl.trim(),
      apiKey: form.apiKey.trim(),
      model: form.model.trim(),
      // 所有任务槽位清空即跟随默认模型，保证「截图自动整理 / 星月助手 / AI 整理」都用新手引导选择的 AI
      taskModels: { [mode.value]: {} }
    }
    const ok = await saveAiConfig(cfg, { silent: true })
    if (!ok) { error.value = '保存 AI 配置失败，请稍后重试或先跳过'; return }
    aiSaved.value = true
    aiSkipped.value = false
    toast(`AI 配置已保存：${providerLabel.value} · ${form.model.trim()}`, 'success')
    goStep(2)
  } finally { saving.value = false }
}

function skipAi() {
  aiSaved.value = false
  aiSkipped.value = true
  error.value = ''
  testResult.value = null
  goStep(2)
}

async function runAutoEngines() {
  if (engines.busy) return
  engines.busy = true; engines.done = false; engines.ok = false; engines.notice = ''
  try {
    const res = await call('autoConfigureEngines', {}, 20000)
    if (res && res.ok) {
      engines.ok = true
      engines.changed = Number(res.changed || 0)
      engines.gateway = res.gateway || null
      if (res.settings && res.settings.recognition) {
        state.settings = { ...state.settings, recognition: res.settings.recognition, ...(res.settings.onboarding ? { onboarding: res.settings.onboarding } : {}) }
      }
      const gw = engines.gateway && engines.gateway.baseUrl ? engines.gateway.baseUrl : ''
      const changed = engines.changed
      engines.notice = changed > 0
        ? `已自动配置 ${changed} 个识别引擎${gw ? ' → 内置本地网关 ' + gw : ''}${engines.gateway && engines.gateway.version ? ' · ' + engines.gateway.version : ''}`
        : `识别引擎检查完成：${changed} 个需要修改${gw ? ' · 内置本地网关 ' + gw : ' · 本地网关已就绪'}`
    } else {
      engines.ok = false
      engines.notice = '自动配置失败：' + ((res && (res.error || res.info)) || '宿主未返回结果') + '，可稍后在「设置 → 模型内核」重试'
    }
  } catch (e) {
    engines.ok = false
    engines.notice = '自动配置失败：' + (e && e.message ? e.message : String(e)) + '，可稍后在「设置 → 模型内核」重试'
  } finally {
    engines.busy = false
    engines.done = true
  }
}

async function skipAll() {
  await finishOnboarding({ skippedAi: !aiSaved.value })
  toast('已跳过新手引导，可在「设置 → 关于 V10」重新打开', 'info')
}
async function finishPlain() {
  await finishOnboarding({ skippedAi: !aiSaved.value })
  toast('设置完成，开始使用星月学习工作台', 'success')
}
async function beginTour() {
  await finishOnboarding({ skippedAi: !aiSaved.value })
  startFeatureTour()
}

function onKey(e) {
  if (!state.onboarding.open) return
  if (e.isComposing) return
  const tag = e.target && e.target.tagName ? e.target.tagName.toLowerCase() : ''
  if (tag === 'input' || tag === 'textarea' || tag === 'select' || (e.target && e.target.isContentEditable)) return
  if (e.key === 'Escape') { e.preventDefault(); skipAll() }
}

watch(() => state.onboarding.open, (open) => {
  if (open) loadForms()
})
watch(step, (v) => {
  if (v === 2 && state.onboarding.open && !engines.done && !engines.busy) runAutoEngines()
})
onMounted(() => window.addEventListener('keydown', onKey))
onBeforeUnmount(() => window.removeEventListener('keydown', onKey))
</script>

<style scoped>
.ob-mask { position: fixed; inset: 0; z-index: 620; display: flex; align-items: center; justify-content: center; padding: 24px; background: rgba(6, 8, 16, .72); backdrop-filter: blur(12px); }
.ob-panel { width: min(880px, 100%); max-height: min(720px, 92vh); display: flex; flex-direction: column; border-radius: 22px; overflow: hidden; background: linear-gradient(160deg, #171a2c 0%, #111420 58%, #0e111c 100%); border: 1px solid rgba(180, 161, 255, .22); box-shadow: 0 34px 110px rgba(0, 0, 0, .65), 0 0 0 1px rgba(255, 255, 255, .03) inset; color: #ecebf7; }
.ob-head { flex-shrink: 0; display: flex; align-items: center; justify-content: space-between; padding: 14px 18px 12px; border-bottom: 1px solid rgba(255, 255, 255, .08); }
.ob-brand { display: flex; align-items: center; gap: 10px; }
.ob-logo { width: 34px; height: 34px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; color: #14141f; background: linear-gradient(135deg, #b4a1ff, #66d9b7); box-shadow: 0 8px 22px rgba(124, 108, 255, .35); }
.ob-brand b { display: block; font-size: 14px; font-weight: 800; letter-spacing: .01em; }
.ob-brand small { display: block; font-size: 10.5px; color: #8d92ad; margin-top: 2px; }
.ob-close { width: 30px; height: 30px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; color: #979cb6; transition: all .18s; }
.ob-close:hover { background: rgba(255, 255, 255, .08); color: #fff; }
.ob-progress { flex-shrink: 0; display: flex; align-items: center; gap: 4px; padding: 11px 22px 10px; border-bottom: 1px solid rgba(255, 255, 255, .06); background: rgba(255, 255, 255, .018); }
.ob-pi { display: flex; align-items: center; gap: 6px; font-size: 11px; color: #7e839e; white-space: nowrap; }
.ob-pi-dot { width: 20px; height: 20px; border-radius: 50%; display: inline-flex; align-items: center; justify-content: center; font-size: 10px; font-weight: 700; background: rgba(255, 255, 255, .07); color: #9da2bd; }
.ob-pi.on { color: #e9e6ff; font-weight: 700; }
.ob-pi.on .ob-pi-dot { background: #b4a1ff; color: #14141f; box-shadow: 0 0 0 4px rgba(180, 161, 255, .16); }
.ob-pi.done { color: #8fe2ca; }
.ob-pi.done .ob-pi-dot { background: rgba(102, 217, 183, .2); color: #8fe2ca; }
.ob-pi-line { width: 22px; height: 1px; background: rgba(255, 255, 255, .1); margin: 0 2px; }
.ob-body { flex: 1; min-height: 0; overflow-y: auto; padding: 22px 26px 24px; }
.ob-step { display: flex; flex-direction: column; gap: 16px; }
.ob-kicker { display: inline-flex; align-items: center; gap: 6px; font-size: 11px; font-weight: 700; color: #c9bcff; background: rgba(180, 161, 255, .12); border: 1px solid rgba(180, 161, 255, .22); padding: 4px 10px; border-radius: 99px; width: fit-content; }
.ob-hero h2, .ob-done-hero h2 { margin: 9px 0 7px; font-size: 23px; line-height: 1.3; font-weight: 850; letter-spacing: .01em; }
.ob-hero p, .ob-done-hero p { margin: 0; font-size: 12.5px; color: #a7abc6; line-height: 1.75; max-width: 720px; }
.ob-features { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; margin-top: 2px; }
.ob-feat { display: flex; flex-direction: column; gap: 5px; padding: 13px 14px; border-radius: 14px; background: rgba(255, 255, 255, .035); border: 1px solid rgba(255, 255, 255, .075); }
.ob-feat-ico { width: 34px; height: 34px; border-radius: 11px; display: inline-flex; align-items: center; justify-content: center; background: rgba(180, 161, 255, .16); color: #c9bcff; flex-shrink: 0; }
.ob-feat-ico.mint { background: rgba(102, 217, 183, .14); color: #7fe3c8; }
.ob-feat-ico.amber { background: rgba(255, 209, 139, .13); color: #ffd18b; }
.ob-feat-ico.blue { background: rgba(143, 202, 255, .13); color: #8fcaff; }
.ob-feat b { font-size: 13px; font-weight: 750; color: #f1f0fb; }
.ob-feat small { font-size: 11px; line-height: 1.6; color: #989db7; }
.ob-note { display: flex; align-items: center; gap: 6px; font-size: 11px; color: #8f94af; line-height: 1.55; }
.ob-note :deep(svg) { color: #6fd6bd; flex-shrink: 0; }
.ob-actions { display: flex; justify-content: flex-end; align-items: center; gap: 8px; margin-top: 2px; }
.ob-step > .ob-actions { position: sticky; bottom: -10px; z-index: 3; margin: 0 -10px -10px; padding: 12px 10px 12px; background: linear-gradient(180deg, rgba(17, 20, 32, 0) 0%, #111420 34%); }
.ob-actions.between { justify-content: space-between; }
.ob-btn { display: inline-flex; align-items: center; justify-content: center; gap: 6px; height: 34px; padding: 0 14px; border-radius: 10px; font-size: 12px; font-weight: 650; color: #d5d4ea; background: rgba(255, 255, 255, .06); border: 1px solid rgba(255, 255, 255, .12); transition: all .16s; white-space: nowrap; }
.ob-btn:hover:not(:disabled) { background: rgba(255, 255, 255, .11); color: #fff; border-color: rgba(255, 255, 255, .2); }
.ob-btn:active:not(:disabled) { transform: scale(.97); }
.ob-btn:disabled { opacity: .55; cursor: default; }
.ob-btn.primary { color: #14141f; background: linear-gradient(135deg, #b4a1ff, #7fdcc2); border-color: transparent; font-weight: 750; box-shadow: 0 8px 22px rgba(124, 108, 255, .25); }
.ob-btn.primary:hover:not(:disabled) { color: #14141f; filter: brightness(1.06); }
.ob-btn.lg { height: 40px; padding: 0 20px; font-size: 13px; border-radius: 12px; }
.ob-btn.sm { height: 28px; padding: 0 10px; font-size: 11px; border-radius: 8px; }

.ob-ai-layout { display: grid; grid-template-columns: 0.92fr 1.08fr; gap: 14px; align-items: stretch; }
.ob-guide { padding: 15px 16px; border-radius: 15px; background: rgba(255, 255, 255, .032); border: 1px solid rgba(255, 255, 255, .075); display: flex; flex-direction: column; gap: 10px; }
.ob-guide-title { font-size: 12px; font-weight: 750; color: #e9e6ff; }
.ob-guide ol { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 12px; }
.ob-guide li { display: flex; align-items: flex-start; gap: 9px; }
.ob-guide li > span { width: 21px; height: 21px; flex-shrink: 0; border-radius: 50%; display: inline-flex; align-items: center; justify-content: center; background: rgba(180, 161, 255, .16); color: #c9bcff; font-size: 10.5px; font-weight: 800; margin-top: 1px; }
.ob-guide li b { display: block; font-size: 12px; font-weight: 700; color: #eceaf8; }
.ob-guide li small { display: block; font-size: 10.5px; line-height: 1.55; color: #8f94af; margin-top: 2px; }
.ob-guide code { display: inline-block; margin-top: 4px; padding: 2px 6px; border-radius: 5px; background: rgba(9, 11, 20, .65); border: 1px solid rgba(255, 255, 255, .08); font-family: ui-monospace, Consolas, monospace; font-size: 10px; color: #b8c8ff; word-break: break-all; }
.ob-mini { display: inline-flex; align-items: center; gap: 4px; margin-left: 5px; padding: 2px 6px; border-radius: 6px; font-size: 10px; color: #c9bcff; background: rgba(180, 161, 255, .12); border: 1px solid rgba(180, 161, 255, .24); vertical-align: middle; }
.ob-mini:hover { background: rgba(180, 161, 255, .22); color: #fff; }
.ob-guide-foot { margin-top: auto; display: flex; align-items: center; gap: 5px; font-size: 10px; line-height: 1.5; color: #7f849f; padding-top: 9px; border-top: 1px dashed rgba(255, 255, 255, .085); }
.ob-guide-foot :deep(svg) { color: #6fd6bd; flex-shrink: 0; }
.ob-form-card { padding: 15px 16px; border-radius: 15px; background: rgba(255, 255, 255, .045); border: 1px solid rgba(255, 255, 255, .095); box-shadow: 0 12px 34px rgba(0, 0, 0, .2); display: flex; flex-direction: column; gap: 10px; }
.ob-modes { display: flex; gap: 6px; }
.ob-mode { flex: 1; min-width: 0; padding: 7px 8px; border-radius: 9px; text-align: left; font-size: 11.5px; font-weight: 700; color: #b6b9d0; background: rgba(255, 255, 255, .045); border: 1px solid rgba(255, 255, 255, .08); transition: all .16s; }
.ob-mode small { display: block; margin-top: 2px; font-size: 9.5px; font-weight: 400; color: #7d829d; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.ob-mode:hover { border-color: rgba(180, 161, 255, .38); color: #fff; }
.ob-mode.on { color: #f1efff; border-color: rgba(180, 161, 255, .62); background: rgba(180, 161, 255, .16); box-shadow: 0 0 0 3px rgba(180, 161, 255, .1); }
.ob-mode.on small { color: #c6b9ff; }
.ob-field { display: flex; flex-direction: column; gap: 4px; font-size: 11px; font-weight: 650; color: #c6c7db; }
.ob-field > span em { font-style: normal; font-size: 9.5px; color: #ff9bae; margin-left: 4px; }
.ob-field input { width: 100%; box-sizing: border-box; height: 33px; padding: 0 10px; border-radius: 9px; border: 1px solid rgba(255, 255, 255, .13); background: rgba(8, 10, 19, .55); color: #f1f2fb; font-size: 12px; outline: none; font-family: inherit; }
.ob-field input:focus { border-color: #b4a1ff; box-shadow: 0 0 0 3px rgba(180, 161, 255, .13); }
.ob-field input::placeholder { color: #6e738c; }
.ob-field small { font-size: 10px; font-weight: 400; color: #8186a0; line-height: 1.5; }
.ob-key-wrap { position: relative; }
.ob-key-wrap input { padding-right: 34px; }
.ob-eye { position: absolute; right: 7px; top: 50%; transform: translateY(-50%); width: 24px; height: 24px; border-radius: 6px; display: inline-flex; align-items: center; justify-content: center; color: #8b90ab; }
.ob-eye:hover { color: #fff; background: rgba(255, 255, 255, .09); }
.ob-test-row { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.ob-test-result { display: inline-flex; align-items: center; gap: 4px; font-size: 11px; color: #ff9bae; line-height: 1.45; }
.ob-test-result.ok { color: #8fe2ca; }
.ob-error { padding: 7px 9px; border-radius: 8px; background: rgba(255, 92, 122, .12); border: 1px solid rgba(255, 92, 122, .3); color: #ff9bae; font-size: 11px; line-height: 1.5; }
.ob-form-actions { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-top: 2px; }
.ob-link-btn { align-self: center; font-size: 11px; color: #9b9fba; text-decoration: underline; text-underline-offset: 3px; padding: 2px 4px; }
.ob-link-btn:hover { color: #d8d5f4; }
.ob-skip-card { display: flex; gap: 10px; align-items: flex-start; padding: 14px 13px; border-radius: 12px; background: rgba(255, 255, 255, .035); border: 1px solid rgba(255, 255, 255, .08); }
.ob-skip-card b { font-size: 12.5px; color: #f0eefb; }
.ob-skip-card p { margin: 4px 0 0; font-size: 11px; line-height: 1.65; color: #979cb6; }

.ob-engine-card { padding: 14px 15px; border-radius: 15px; background: rgba(255, 255, 255, .038); border: 1px solid rgba(255, 255, 255, .085); display: flex; flex-direction: column; gap: 10px; }
.ob-engine-head { display: flex; align-items: center; justify-content: space-between; gap: 10px; }
.ob-engine-status { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; color: #ffd18b; }
.ob-engine-status.ok { color: #8fe2ca; }
.ob-engine-status.bad { color: #ff9bae; }
.ob-engine-notice { font-size: 11px; line-height: 1.55; color: #b9bcda; padding: 7px 9px; border-radius: 8px; background: rgba(180, 161, 255, .085); border: 1px solid rgba(180, 161, 255, .16); }
.ob-engine-list { display: flex; flex-direction: column; gap: 5px; }
.ob-engine-row { display: flex; align-items: center; gap: 8px; padding: 6px 8px; border-radius: 8px; background: rgba(255, 255, 255, .025); }
.ob-engine-dot { width: 7px; height: 7px; border-radius: 50%; background: #ffd18b; flex-shrink: 0; }
.ob-engine-dot.ok { background: #66d9b7; box-shadow: 0 0 0 3px rgba(102, 217, 183, .14); }
.ob-engine-row > div { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 1px; }
.ob-engine-row b { font-size: 11.5px; color: #e7e6f5; font-weight: 650; }
.ob-engine-row small { font-size: 9.5px; color: #8388a3; line-height: 1.4; }
.ob-engine-state { font-size: 10px; color: #8fe2ca; font-family: ui-monospace, Consolas, monospace; white-space: nowrap; }
.ob-engine-ai { display: flex; align-items: flex-start; gap: 6px; padding-top: 8px; border-top: 1px dashed rgba(255, 255, 255, .09); font-size: 11px; line-height: 1.55; color: #a9adc9; }
.ob-engine-ai :deep(svg) { color: #c9bcff; flex-shrink: 0; margin-top: 2px; }
.ob-engine-ai b { color: #f0eefb; }

.ob-done-hero { text-align: center; display: flex; flex-direction: column; align-items: center; padding-top: 2px; }
.ob-done-ring { width: 58px; height: 58px; border-radius: 50%; display: inline-flex; align-items: center; justify-content: center; color: #14141f; background: linear-gradient(135deg, #b4a1ff, #66d9b7); box-shadow: 0 12px 30px rgba(124, 108, 255, .3); margin-bottom: 4px; }
.ob-summary { display: flex; flex-direction: column; gap: 6px; padding: 12px 14px; border-radius: 13px; background: rgba(255, 255, 255, .035); border: 1px solid rgba(255, 255, 255, .08); }
.ob-sum-row { display: flex; align-items: center; gap: 7px; font-size: 11.5px; color: #979cb7; }
.ob-sum-row :deep(svg) { color: #66d9b7; flex-shrink: 0; }
.ob-sum-row span { width: 104px; flex-shrink: 0; }
.ob-sum-row b { color: #e9e8f7; font-weight: 600; }
.ob-tour-preview { display: grid; grid-template-columns: repeat(5, 1fr); gap: 6px; }
.ob-tour-preview div { display: flex; flex-direction: column; gap: 4px; padding: 9px 8px; border-radius: 10px; background: rgba(180, 161, 255, .07); border: 1px solid rgba(180, 161, 255, .14); font-size: 10.5px; line-height: 1.45; color: #b9bcda; }
.ob-tour-preview span { font-size: 14px; color: #c9bcff; }

/* V10.9-M: richer onboarding */
.ob-panel { width: min(920px, 100%); max-height: min(780px, 94vh); }
.ob-agenda { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; }
.ob-agenda-item { display: flex; align-items: flex-start; gap: 8px; padding: 9px 10px; border-radius: 11px; background: rgba(180, 161, 255, .065); border: 1px solid rgba(180, 161, 255, .14); }
.ob-agenda-item > span { width: 19px; height: 19px; flex-shrink: 0; border-radius: 50%; display: inline-flex; align-items: center; justify-content: center; font-size: 10px; font-weight: 800; background: rgba(180, 161, 255, .2); color: #d5ccff; margin-top: 1px; }
.ob-agenda-item b { display: block; font-size: 11.5px; color: #eceaf8; }
.ob-agenda-item small { display: block; margin-top: 2px; font-size: 10px; line-height: 1.45; color: #8c91ad; }
.ob-features-6 { grid-template-columns: repeat(3, minmax(0, 1fr)); }
.ob-features-6 .ob-feat { padding: 11px 12px; }
.ob-features-6 .ob-feat small { font-size: 10.5px; line-height: 1.58; }
.ob-faq { grid-column: 1 / -1; display: grid; grid-template-columns: 1fr 1fr; gap: 7px; }
.ob-faq-item { padding: 9px 11px; border-radius: 10px; background: rgba(255, 255, 255, .028); border: 1px solid rgba(255, 255, 255, .07); }
.ob-faq-item b { display: flex; align-items: center; gap: 5px; font-size: 11px; color: #e9e7f8; font-weight: 700; }
.ob-faq-item b :deep(svg) { color: #b4a1ff; flex-shrink: 0; }
.ob-faq-item small { display: block; margin-top: 4px; font-size: 10.5px; line-height: 1.6; color: #8e93af; }
.ob-check-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 7px; }
.ob-check { display: flex; align-items: flex-start; gap: 8px; padding: 9px 11px; border-radius: 10px; background: rgba(102, 217, 183, .055); border: 1px solid rgba(102, 217, 183, .13); }
.ob-check > :deep(svg) { color: #7fe3c8; flex-shrink: 0; margin-top: 2px; }
.ob-check b { display: block; font-size: 11.5px; color: #e9e8f7; }
.ob-check small { display: block; margin-top: 2px; font-size: 10.5px; line-height: 1.5; color: #8d92ad; }
.ob-new-grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
.ob-showcase { display: flex; flex-direction: column; gap: 9px; padding: 12px 13px; border-radius: 14px; background: rgba(255, 255, 255, .035); border: 1px solid rgba(255, 255, 255, .08); }
.ob-showcase-head { display: flex; align-items: center; gap: 8px; }
.ob-showcase-head .ob-feat-ico { width: 30px; height: 30px; border-radius: 9px; }
.ob-showcase-head b { display: block; font-size: 12.5px; color: #f0eefb; }
.ob-showcase-head small { display: block; font-size: 10px; color: #858aa5; margin-top: 1px; }
.ob-mock { height: 82px; border-radius: 11px; background: rgba(8, 10, 19, .55); border: 1px solid rgba(255, 255, 255, .075); padding: 9px; display: flex; align-items: center; gap: 10px; overflow: hidden; }
.ob-mock-chart { justify-content: space-between; }
.ob-mock-ring { width: 54px; height: 54px; flex-shrink: 0; border-radius: 50%; background: conic-gradient(#66d9b7 0 72%, rgba(255, 255, 255, .09) 72% 100%); display: flex; align-items: center; justify-content: center; }
.ob-mock-ring i { width: 40px; height: 40px; border-radius: 50%; background: #111420; display: flex; align-items: center; justify-content: center; font-style: normal; font-size: 10px; font-weight: 800; color: #8fe2ca; }
.ob-mock-bars { flex: 1; height: 58px; display: flex; align-items: flex-end; gap: 4px; }
.ob-mock-bars span { flex: 1; border-radius: 3px 3px 1px 1px; background: linear-gradient(180deg, #b4a1ff, rgba(180, 161, 255, .35)); }
.ob-mock-bars span:nth-child(even) { background: linear-gradient(180deg, #66d9b7, rgba(102, 217, 183, .3)); }
.ob-mock-mini { flex-direction: column; align-items: stretch; justify-content: center; gap: 5px; }
.ob-mock-win { display: flex; align-items: center; gap: 5px; height: 26px; padding: 0 7px; border-radius: 7px; background: rgba(180, 161, 255, .1); border: 1px solid rgba(180, 161, 255, .22); font-size: 9px; color: #c9bcff; }
.ob-mock-win.wide { margin-left: 12px; }
.ob-mock-win b { font-weight: 700; color: #eceaf8; }
.ob-mock-win i { margin-left: auto; font-style: normal; font-variant-numeric: tabular-nums; color: #8fe2ca; }
.ob-mock-win em { font-style: normal; padding: 2px 5px; border-radius: 4px; background: rgba(255, 255, 255, .08); color: #b9bcda; }
.ob-mock-dot { width: 6px; height: 6px; border-radius: 50%; background: #b4a1ff; }
.ob-mock-dot.mint { background: #66d9b7; }
.ob-mock-thumb { justify-content: space-between; }
.ob-mock-pic { position: relative; flex: 1; height: 60px; border-radius: 8px; background: repeating-linear-gradient(135deg, rgba(180, 161, 255, .16) 0 6px, rgba(180, 161, 255, .07) 6px 12px); border: 1px solid rgba(180, 161, 255, .25); display: flex; align-items: flex-start; justify-content: space-between; padding: 5px 6px; font-size: 8.5px; color: #c9bcff; }
.ob-mock-pic i { font-style: normal; padding: 2px 4px; border-radius: 4px; background: rgba(255, 209, 139, .18); color: #ffd18b; font-size: 8px; }
.ob-mock-anno { width: 44px; height: 60px; border-radius: 8px; border: 1px solid rgba(255, 255, 255, .12); background: rgba(255, 255, 255, .04); display: flex; flex-direction: column; justify-content: center; gap: 5px; padding: 0 7px; }
.ob-mock-anno i { height: 2px; border-radius: 2px; background: #8fcaff; transform: rotate(-7deg); }
.ob-mock-anno i:nth-child(2) { width: 72%; background: #ff879d; transform: rotate(5deg); }
.ob-bullets { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 5px; }
.ob-bullets li { position: relative; padding-left: 11px; font-size: 10.5px; line-height: 1.55; color: #9a9fba; }
.ob-bullets li::before { content: ''; position: absolute; left: 0; top: 6px; width: 4px; height: 4px; border-radius: 50%; background: #b4a1ff; }
.ob-shortcut-row { display: flex; align-items: center; flex-wrap: wrap; gap: 6px 10px; padding: 9px 11px; border-radius: 11px; background: rgba(255, 255, 255, .03); border: 1px solid rgba(255, 255, 255, .07); font-size: 10.5px; color: #9398b3; }
.ob-shortcut-row > span { display: inline-flex; align-items: center; gap: 5px; color: #c9bcff; font-weight: 700; }
.ob-shortcut-row b { font-weight: 500; color: #9a9fba; display: inline-flex; align-items: center; gap: 3px; }
.ob-shortcut-row kbd { display: inline-flex; align-items: center; justify-content: center; min-width: 18px; height: 18px; padding: 0 5px; border-radius: 4px; background: rgba(255, 255, 255, .08); border: 1px solid rgba(255, 255, 255, .12); font-family: ui-monospace, Consolas, monospace; font-size: 9.5px; color: #d5d4ea; }
.ob-privacy-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 9px; }
.ob-priv { display: flex; align-items: flex-start; gap: 10px; padding: 12px 13px; border-radius: 13px; background: rgba(255, 255, 255, .035); border: 1px solid rgba(255, 255, 255, .08); }
.ob-priv b { display: block; font-size: 12.5px; color: #f0eefb; }
.ob-priv small { display: block; margin-top: 4px; font-size: 10.5px; line-height: 1.62; color: #9297b2; }
.ob-start-flow { padding: 11px 13px; border-radius: 13px; background: rgba(180, 161, 255, .06); border: 1px solid rgba(180, 161, 255, .14); }
.ob-flow-head { display: flex; align-items: center; gap: 6px; font-size: 11.5px; font-weight: 750; color: #d8d0ff; margin-bottom: 8px; }
.ob-flow-steps { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 8px; }
.ob-flow-steps > div { padding: 8px 9px; border-radius: 9px; background: rgba(8, 10, 19, .35); border: 1px solid rgba(255, 255, 255, .06); }
.ob-flow-steps span { display: inline-flex; align-items: center; justify-content: center; width: 17px; height: 17px; border-radius: 50%; background: #b4a1ff; color: #14141f; font-size: 9.5px; font-weight: 800; margin-bottom: 4px; }
.ob-flow-steps b { display: block; font-size: 11px; color: #eceaf8; }
.ob-flow-steps small { display: block; margin-top: 2px; font-size: 9.5px; line-height: 1.45; color: #8a8fa9; }
.ob-note { display: flex; align-items: center; gap: 7px; padding: 9px 11px; border-radius: 10px; background: rgba(180, 161, 255, .07); border: 1px solid rgba(180, 161, 255, .16); font-size: 10.5px; line-height: 1.5; color: #a9adc7; }
/* V11.0 学习阶段选择 */
.ob-stage-box { padding: 11px 12px; border-radius: 13px; background: rgba(180, 161, 255, .06); border: 1px solid rgba(180, 161, 255, .16); margin: 10px 0 12px; }
.osb-title { display: flex; align-items: center; gap: 6px; font-size: 11.5px; font-weight: 750; color: #d8d0ff; margin-bottom: 8px; }
.ob-stage-grid { display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 6px; }
.ob-stage-card { display: flex; flex-direction: column; align-items: flex-start; gap: 3px; padding: 8px 9px; border-radius: 9px; background: rgba(8, 10, 19, .38); border: 1px solid rgba(255, 255, 255, .08); text-align: left; transition: all .15s; min-width: 0; }
.ob-stage-card b { font-size: 12.5px; color: #eceaf8; font-weight: 750; }
.ob-stage-card small { font-size: 9px; color: #8a8fa9; line-height: 1.35; text-align: left; }
.ob-stage-card:hover { border-color: rgba(180, 161, 255, .45); }
.ob-stage-card.on { border-color: #b4a1ff; background: rgba(180, 161, 255, .2); box-shadow: 0 0 0 2px rgba(180, 161, 255, .16); }
.ob-stage-card.on b { color: #e5dcff; }
.osb-hint { margin-top: 7px; font-size: 9.8px; line-height: 1.55; color: #9297b2; }
@media (max-width: 860px) { .ob-stage-grid { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
.spin { animation: spin 1s linear infinite; }
@keyframes spin { to { transform: rotate(360deg); } }
@media (max-width: 860px) {
  .ob-agenda { grid-template-columns: 1fr 1fr; }
  .ob-features-6 { grid-template-columns: 1fr 1fr; }
  .ob-new-grid { grid-template-columns: 1fr; }
  .ob-flow-steps { grid-template-columns: 1fr 1fr; }
}
@media (max-width: 760px) {
  .ob-mask { padding: 0; }
  .ob-panel { max-height: 100vh; border-radius: 0; height: 100%; width: 100%; }
  .ob-body { padding: 16px; }
  .ob-features, .ob-features-6, .ob-ai-layout, .ob-faq, .ob-privacy-grid, .ob-check-grid { grid-template-columns: 1fr; }
  .ob-agenda { grid-template-columns: 1fr 1fr; }
  .ob-tour-preview { grid-template-columns: 1fr 1fr; }
  .ob-progress { overflow-x: auto; padding: 9px 12px; }
  .ob-pi-line { width: 8px; }
  .ob-hero h2, .ob-done-hero h2 { font-size: 20px; }
}
</style>
