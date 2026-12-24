# StudyMoon V12.1.0 安全说明

## 1. 安全加固清单

| 领域 | 措施 | 相关实现 |
|---|---|---|
| 密钥存储 | AI 提供方 `apiKey` 写入 SQLite 前使用 Windows DPAPI（CurrentUser）加密，标记为 `dpapi:`；读取时解密供运行时使用；旧明文自动迁移 | `Security.cs` `SecretProtector`、`Store.cs` `LoadAi/SaveAi/ProtectSecretsAtRest` |
| WebView2 能力 | 禁用 DevTools、浏览器快捷键、自动填充、密码保存、手势缩放、Host Objects；V11.1.0 起恢复 WebView2 右键事件（`AreDefaultContextMenusEnabled=true`），由页面统一自定义菜单调用 `preventDefault()` 接管，不弹系统默认菜单；宿主提供按需 `readClipboard` 纯文本读取；拒绝所有权限请求；阻止下载与证书错误绕过；发布版不开启远程调试端口 | `WebCore.cs` `InitAsync`、`App.cs` `ReadClipboardSafe` |
| 学习场景识别 | 仅在本机读取前台窗口进程名 / 标题，以及浏览器窗口地址栏当前 URL（Windows UI Automation `ValuePattern`，3.5 秒内存缓存）；不读取网页正文、输入内容、浏览历史、Cookie 或密码，不监听键盘，不向任何服务器上传识别结果；可随时在 设置 → 学习检测 关闭对应场景计时 | `StudyClassifier.cs`、`BrowserUrlReader.cs`、`StudyDetector.cs` |
| 识别调试钩子 | `debug_foreground.txt` / `debug_idle.txt` 仅在进程环境变量 `STUDYMOON_DEBUG=1` 时读取，正式启动与发布包默认环境完全不启用、不读取 | `StudyDetector.cs` `GetIdleSeconds`、`Tick` |
| 导航边界 | 主框架只允许 `https://app.studymoon.local`；子框架只允许应用与媒体虚拟主机；外链仅允许 `https://` 且通过系统浏览器打开 | `Security.cs` `UrlPolicy`、`WebCore.cs` |
| 消息来源 | `WebMessageReceived` 只接受来自应用页面来源的消息，其他来源直接丢弃 | `WebCore.cs` `ReadMessage` |
| 内容策略 | 发布构建注入严格 CSP：`default-src 'self'`、`script-src 'self'`、`object-src 'none'`、`frame-src 'none'`、`base-uri 'none'`、`form-action 'none'`；图片仅允许 self/data/blob/媒体虚拟主机 | `source/web/vite.config.js` |
| 本地网关 | 每次启动生成随机 32 字节令牌，仅宿主携带；校验 Origin；CORS 限定 `https://app.studymoon.local`；未授权返回 403；响应加 `nosniff`/`no-store` | `LocalEngineGateway.cs`、`EngineClient.cs` |
| 网络请求 | 远程接口强制 HTTPS（仅回环地址允许 HTTP）；禁止 URL 内嵌用户名密码；禁止自动重定向；启用 TLS 1.2；限制模型/引擎响应体大小 | `Security.cs` `UrlPolicy`、`AiBridge.cs`、`EngineClient.cs` |
| 文件写入 | 资源图片扩展名白名单（png/jpg/webp/gif/bmp）与 64 MB 上限，防止 `ext` 路径穿越 | `App.cs` `SaveDataUrl` |
| 备份恢复 | 安全 ZIP 解压：拒绝 `../`/绝对路径越界、文件数 > 40000、单文件 > 1 GB、总解压 > 4 GB | `Security.cs` `SafeZip`、`Store.cs` `RestoreBackup` |
| 题图检测边界 | 仅在本机内存对扫描页 / 页面图做亮度二值化、OCR 文字框遮罩与墨迹带分析；只在 `preferSpread=true` 的 PDF 扫描页启用；输出仅为归一化矩形坐标，不上传图片、不调用任何外部网络 | `Ocr.cs` `FindFigures`、`OcrPayload` |
| 发布元数据 | 程序集/文件版本 12.1.0.0、产品版本 V12.1.0、产品描述与清单同步（`app.manifest` assemblyIdentity 沿用 11.0.0.0 打包口径） | `AssemblyInfo.cs`、`app.manifest` |

## 2. 行为变化与兼容性

1. **远程接口必须 HTTPS**：DeepSeek、火山方舟等云端地址不受影响；如果之前配置了远程明文 `http://` 接口，会在请求时收到安全提示并拒绝发送。本机 `http://127.0.0.1` / `localhost` 仍然可用（Ollama、LM Studio、外部识别服务）。
2. **禁止跨域重定向**：接口返回 301/302 不再自动跟随，避免 Authorization 头被重定向到其他主机；请直接填写最终 HTTPS 地址。
3. **API Key 换机/换用户**：DPAPI 密文绑定当前 Windows 用户；在不同用户或电脑恢复备份后，密文会按空密钥处理，需要重新输入 API Key。
4. **剪贴板读取权限被拒绝**：应用内“复制”使用宿主 `copyText` / `navigator.clipboard.writeText`；输入框右键粘贴 / 剪切通过宿主 `readClipboard` 仅读取纯文本（2,000,000 字符上限，必须由用户主动点击菜单项触发），不读取图片或文件；宿主接口不可用时回退 `navigator.clipboard.readText()`，权限被拒时静默提示且不影响其他功能。
5. **下载与弹窗**：网页内触发的下载被阻止；PDF 导出走宿主 `PrintToPdfAsync` 保存对话框。V11.3.0 起确认 / 输入操作统一使用应用内弹窗，不调用浏览器原生 confirm / prompt。
6. **外部链接**：只有 `https://` 外链会用默认浏览器打开；`http://`、`file://`、`ms-msdt:` 等协议会被忽略。
7. **学习识别范围**：V11.2.0 通过 UI Automation 读取浏览器地址栏仅用于分类当前学习 / 非学习场景，数据只保存在本机 `study-v9.json`（分类标签、秒数、诊断说明与用户自定义规则），不写入数据库正文也不联网；不读取页面正文或输入内容。若不想记录某类场景，可在 设置 → 学习检测 关闭「AI 学习问答」「学习网页 / 在线课程」等开关或添加「忽略（浏览）」规则；非学习场景停留仅统计秒数且不计入学习时长。
8. **OCR 真实行框与题图数据范围**：V11.3.5 的逐行划区与题图检测全部在本机内存中完成，只使用页面位图与已有 OCR 检测框坐标；不新增网络请求、不上传页面图片。外部 OCR 服务仍按用户已配置的本地地址（如 `127.0.0.1:8767`）使用。旧资料回填会重新读取已保存在本机的 OCR 页面图并调用现有 OCR 配置，只把结果写回本机 `docs/index.json` 的 `rect` / `figures` / `lines` 字段，不修改笔记、错题、作答进度与 API Key。
9. **题图裁切写入**：裁出的题图通过既有 `saveDataUrl` 写入数据目录 `assets`，遵守扩展名白名单与 64 MB 上限，不写入数据目录之外。

## 3. 验证结果（2026-12-22）

- V11.3.5 真实试卷隔离实例验收（独立数据目录 + `STUDYMOON_DEBUG=1` + 独立 WebView2 CDP 端口，不触碰主窗口与真实用户数据）：
  - 旧版数据无感回填：《2025大物二期末考试题》22 个内容块全部为栏内划区，宽度均 ≤ 303pt（页面宽 595pt），0 个整页宽横条；第 1 题 `rect=8,138,292,96`，第 2 题 `rect=7,316,295,101`。
  - 题图检测：第 1 页提取 2 张题图，分别归属第 1、2 题；标题横线、公式碎片、浅灰水印与跨栏误检均被过滤；第 1 页第 1、2 题在刷题模式直接展示题图；阅读模式「查看原文」只高亮左栏第 2 题范围。
  - 全新重新解析（关闭 AI 切题、本地规则 + 外部 OCR）：约 4 秒得到 21 道题 + 1 个知识点，22 块全部栏内划区，第 1、2 题题图正常关联裁切。
- 前端 `npm run build` 成功；宿主 `Build.ps1` 编译成功（x64，0 error）；版本统一为 V11.3.5（FileVersion 11.3.5.0 / ProductVersion V11.3.5）。
- 既有回归：星月助手动作引擎单元测试 25/25 通过；V11.3.1 缺陷修复回归 ALL PASS；搜索 13/13 通过；本地切题解析脚本通过。
- 安全单元测试 `_verify/test_security_v109.cs`：**17/17 通过**（DPAPI 往返与明文检测、AI 配置加解密、URL 策略、回环判定、来源校验、外链协议限制、ZIP 正常解压与路径穿越拦截）。
- 宿主集成测试 `_verify/test_host_v109.cs`：**7/7 通过**（内置网关启动、宿主携带令牌探活成功、未授权请求 403、SaveAi 落库为 DPAPI 密文、LoadAi 运行时明文、旧明文迁移、迁移后解密）。
- 学习分类器单元测试 `_verify/classifier_test.cs`：**70/70 通过**（AI / 学习网页 / PDF / 聊天 / 办公 / 娱乐 / 自定义规则 / 优先级与误判防护）。
- 免重装热补丁脚本在隔离沙箱（覆盖 `LOCALAPPDATA` 指向临时目录 + `-ExePath` 指向沙箱副本）验证通过，未触碰真实数据目录与主程序。

## 4. 仍需注意

- 发布包本身不携带任何 API Key；首次使用云端模型需在 设置 → AI 模型 中自行填写。
- 外部识别服务（如本地 8767 端口）为用户本机服务，应用会按设置调用；如不需要可切回内置系统 OCR。
- 学术扫描件中公式密集、清晰度有限的选项区域（如本卷第 3、5 题），OCR 仍可能漏字，请以原卷图片为准；本版已修复跨栏阅读顺序、真实坐标划区、题图提取与渲染并发崩溃。
- 题图检测依赖深色墨迹（亮度阈值 `<150`）；极淡的铅笔手绘图或照片类页面不会强行裁图，可继续使用「对照原题截图」或阅读模式「查看原文」。

## 3. V11.6.0 新增说明

- **桌宠数据与养成/专注**：心情、精力、饱腹、亲密度、喂饭计数与番茄钟进度保存在本机数据目录（meta），仅本机读写与展示，不上传服务器；番茄钟「计入学习时长」只写入本机学习统计。
- **自定义台词与敏感词**：所有自定义寄语保存在本机设置；保存时的敏感词检查完全离线（本地正则 + 占位词表），不发送任何外部请求，仅提示不改写用户输入。
- **本地皮肤包**：仅支持手动选择本地 .zip 导入（无在线商店、无远程拉取代码）；导入时用安全 ZIP 解压并限制 ≤8MB 原始包 / ≤24MB 解压总量 / ≤200 个文件 / 仅 json、png、jpg、jpeg、webp、txt；路径穿越、非法 id、越界扩展名与缺失引用文件均被拒绝，导入后可随时卸载。
- **气泡与账本**：气泡余额、今日用量与花费来自用户已配置的模型服务端点与本机账本，不新增第三方请求；气泡自绘按钮仅在桌宠窗内响应鼠标。
- **交互窗口**：拖拽/甩飞/磁吸与全屏自动隐藏只读取前台窗口是否全屏的状态，不读取窗口内容；不改动既有导航、消息来源、DPAPI 与网络边界策略。

## 4. V11.7.0 修复说明

- 仅调整宿主桌宠窗体与气泡的本地绘制几何（按系统 DPI 等比缩放）、窗口轮廓并集与物理阈值缩放；不新增网络请求、不新增数据采集、不改变任何存储位置或权限边界。

## 5. V11.8.0 新增说明（鲸鱼娘功能对齐）

- **天气查询**：仅当用户在桌宠右键菜单点击「查看天气（鲸鱼娘）」时，才由后台线程向 `https://wttr.in/{城市}?format=j1` 发起一次 HTTPS GET（8 秒超时，TLS 1.2，User-Agent Mozilla/5.0）；只发送用户设置的城市名，不发送任何本机数据、账号或文件；响应仅解析 `temp_C` 与 `weatherDesc`，失败统一显示「天气获取失败」。天气城市保存在本机 `settings.pet.weatherCity`。
- **硬件状态巡检**：仅在 whale 形态且「硬件状态提醒」开启时运行，全部在本机完成——`GetSystemTimes` 取 CPU、`GlobalMemoryStatusEx` 取内存、调用本机 `nvidia-smi.exe --query-gpu=temperature.gpu` 取 NVIDIA 温度（1.5 秒超时、无该程序则静默跳过）；不采集、不上传任何硬件信息，不写入数据库，仅触发一句本地气泡提醒（各类 5 分钟冷却）。
- **台词气泡 / 零食盘 / 输入框**：均为本地 WinForms 无边框置顶窗，不联网、不读取剪贴板；气泡窗口 `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT`，不抢焦点、点击穿透、不进任务栏。零食盘与城市输入仅写本机 `settings.pet`。
- **新增偏好字段**：`whaleMode / sysMonitor / weatherCity` 保存在本机 SQLite `kv(settings)` 的 `settings.pet` 中（schema version 3），不上传；旧 `roam` 字段保留兼容。
- **台词与玩法来源**：台词与交互玩法改写/移植自 MIT 许可项目 `1190fasheqi/dafeiyu-pet`，已做粗口/低俗语句清理；许可与改动说明随包分发（`THIRD_PARTY_NOTICES.md`、`LICENSE-dafeiyu-pet.txt`、`WHALE_FEATURE_MATRIX.md`）。
- **未新增**：未新增遥测、未开放新的 WebView2 权限或宿主 RPC 边界、未改动 DPAPI / 导航 / CSP / 本地网关 / 数据目录策略。

## 6. V11.9.0 变更说明（皮肤与菜单对齐）

- **皮肤资源**：新增 `resources/skins/{original,sakura,mint,amber}` 与 4 张前端缩略图，全部内嵌/随包分发，不联网下载；`sakura/mint/amber` 为基于上游 MIT 原画的本地换色衍生。
- **移除旧信息气泡**：删除 `PetBubble.cs`/`PetBubbleModel.cs` 及其后台余额/用量轮询与显示；台词仅走 `PetSpeechBubble`（`WM_NCHITTEST` 返回 `HTTRANSPARENT`，不拦截鼠标）。
- **鼠标穿透**：仅作用于桌宠窗口，切换 `WS_EX_TRANSPARENT | WS_EX_LAYERED`，不修改全局鼠标钩子；托盘菜单可随时解除，偏好存本机 `settings.pet.passThrough`。
- **开机自启**：仅写/删当前用户 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\StudyMoon`（值为当前 exe 路径），不写系统级启动项、不需要管理员权限；偏好存 `settings.pet.autoStart`。
- **未新增**：未新增遥测、网络请求或 WebView2 权限；旧形态/头像/气泡 UI 与冗余右键项移除后，RPC 白名单保持原边界。

## 7. V11.10.0 变更说明（13 皮肤 / 帧动画 / 行为学习 / 分层窗口）

- **皮肤与帧素材全部内嵌**：13 套皮肤（original；Gjs9178U/dsh-pet-indesktop 8 套 BSD-3-Clause；zhu1090093659/dsh-pet 的 jyn 3 套与 jyn-foxtail Apache-2.0 / MIT）与 23 张 5×5 帧图集随 exe 内嵌分发，运行时不联网下载、不执行外部素材脚本；4 份许可原文与同人非商业声明随包分发。
- **分层窗口（ULW）**：`LayeredSurface.UpdateLayeredWindow` 显式传入 `pptDst = GetWindowRect()` 左上角与 `pptSrc = {0,0}`（P/Invoke `ref POINT`），修复源 DC 坐标传 NULL 导致的本机不可见问题；未改透明度、样式、命中逻辑或渲染器。透明像素 `WM_NCHITTEST` 返回 `HTTRANSPARENT`，不拦截点击。
- **诊断输出清理**：移除 `LayeredSurface.cs` 中 `STUDYMOON_DEBUG` 相关的 `ulw_debug.txt / ulw_back.png / ulw_save.flag` 写入与位图保存代码；正式 exe 不生成上述临时文件。`StudyDetector.cs` / `FormulaOcr.cs` 既有调试钩子仍仅在显式设置 `STUDYMOON_DEBUG=1` 时读取，发布启动不启用。
- **鼠标穿透启动恢复**：`passThrough=true` 在窗口 `Shown` 后再次应用 `WS_EX_TRANSPARENT`，与 `WM_NCHITTEST` 的 `HTTRANSPARENT` 叠加；仅作用于桌宠窗口，不安装全局鼠标钩子，托盘菜单可随时解除。
- **行为学习数据**：连点躺平、叫法计数（大肥鱼/鲸鲸）、首见/久别/冷暖问候、触摸分区、打工/睡觉轻量数值、10 分钟闲置漂移与 jyn 点击动作概率均在本地实现；仅写本机 meta `pet.behavior`（JSON），不新增网络请求、不新增数据采集或权限。
- **未新增**：未新增遥测、WebView2 权限、RPC 边界或联网行为；正式数据 `%LOCALAPPDATA%\StudyMoonV9` 与开机自启注册表策略不变。

## 8. V11.11.0 变更说明（总结图文核对 / 提问浮窗 / 桌宠喂食冷却）

- **总结/整理图文核对**：`aiStudy.js` 纯函数链路（长文分段、题目切块、截图合并、结果合并、图文一致性核对、消息构造、文档组装）全部在本机完成；图片随 AI 请求发送的逻辑在前端内存内拼装，不新增上传通道、不读取网页正文或剪贴板；图文核对标签（已结合原题截图 / 图文核对通过 / 主题待核对）仅为本地结论展示。
- **提问浮窗本地 UI**：`QuickAsk` 的 normal / collapsed / mini / maximized 四态、用量条折叠与拖动/缩放记忆均为前端视图状态管理；不新增宿主 RPC、不新增 WebView2 权限、不采集窗口内容。
- **喂食冷却与库存**：冷却期内喂食由本地成长逻辑拒绝，不进入进食状态；零食库存（treats）仅写本机 `pet.behavior` JSON，消耗不为负；未新增网络请求或数据采集。
- **未新增**：未新增遥测、WebView2 权限、RPC 边界、联网行为或第三方素材；DPAPI 密钥存储、导航边界、CSP、本地网关、备份解压与题图检测边界策略与 V11.10.0 一致；正式数据目录与开机自启注册表策略不变。

## 9. V12.0.0 变更说明（导入性能 / 本地 PP-OCRv6 / 解题原图收起 / pdf.js WASM）

- **本地 OCR 离线执行**：新增 PaddleOCRSharp 6.2.0 + Paddle.Runtime.win_x64 3.3.0.1（均为 Apache-2.0）与 PP-OCRv6_medium / small、PP-OCRv4 mobile 兼容回退、方向分类器与字典，全部内置在完整版 `inference\` 与运行目录；识别在本机进程内完成，不上传题目图片，不新增网络端口或远程服务。
- **DeepSeek 文本纠错 / LaTeX**：仅在用户已配置外部 AI 模型时，把扫描页 OCR 识别出的**文本**分批发往既有已链接的 AI 接口（默认 DeepSeek，沿用既有 HTTPS、密钥 DPAPI 存储与用户配置）；不外发原图、不新增网络通道；离线 / 失败 / 超时 / 取消 / 结果过短时回退原文；未配置则直接跳过。
- **pdf.js WASM 资源本地化**：`wasm\` 图像解码模块随前端包内置，仅从 `app.studymoon.local` 加载，无 CDN / 外链请求；CSP 策略不变（`script-src 'self'`）。
- **解题原题收起**：纯前端视图状态与按需截图；展开/放大只读取本机已导入的原图 / 截图，不改变数据落盘、备份与 AI 视觉输入边界。
- **未新增**：未新增遥测、自启项、键盘钩子、浏览器内容读取或第三方素材；桌面宠物皮肤、行为与数据目录策略不变。

## 10. V12.1.0 变更说明（本地 PP-OCRv6 全入口主引擎 / 外部 OCR 降为对照兜底）

- **本地优先**：所有 OCR 入口（截图 / Alt+Q 摘录 / 拍照 / PDF 单页 / 资料库扫描 PDF）统一先在本机执行 PaddleOCRSharp + PP-OCRv6；图像与识别文本不离开本机，不新增网络端口或远程服务。
- **外部 OCR 调用收紧**：`ExternalOcrPriority` 默认改为 `false`；PP-OCRv6 识别正常时默认不调用外部 OCR。仅当本地 PP-OCRv6 失败 / 空 / 乱码率超阈值，或用户手动点击「外部增强重识别」/ 显式开启「外部 OCR 对照」时才通过既有已配置 HTTPS 端点调用外部 OCR；外部结果仅作可切换对照候选，不自动覆盖主结果。
- **DeepSeek 文本纠错 / LaTeX 不变**：仅在用户已配置外部文本模型时发送 OCR 识别文本（不外发原图），沿用既有 HTTPS、DPAPI 密钥存储与离线回退策略。
- **未新增**：未新增遥测、自启项、键盘钩子、权限、第三方素材或数据采集；正式数据目录与开机自启注册表策略不变。
