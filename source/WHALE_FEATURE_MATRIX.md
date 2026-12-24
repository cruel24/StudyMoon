# StudyMoon 鲸鱼娘·大肥鱼 功能对齐矩阵（V11.8.0 基线 · 当前版本 V12.1.0）

> 上游仓库：MIT 许可 · [1190fasheqi/dafeiyu-pet](https://github.com/1190fasheqi/dafeiyu-pet)（`桌宠.py`、`README.md`、`sprites/`）。
> 对照基线：StudyMoon V11.7.0 已实现源码 `E:\StudyMoon\project\V11.8.0\source\host\`（重点：`PetWhaleRenderer.cs`、`PetWindow.cs`、`PetLines.cs`、`PetBubble.cs`、`PetPreferences.cs`、`App.cs`）。
> 版本说明：本矩阵为 V11.8.0 上游对齐基线，历史条目与其中版本号保留不动；V12.1.0 未新增上游对齐项、未改动皮肤 / 帧素材 / 行为状态机，本版改动（本地 PP-OCRv6 全入口主引擎、外部 OCR 降为对照/兜底、识别设置文案同步）见 `VERIFY_V1210.md` 与 `SKIN_MANIFEST_V1210.md`。
> 状态定义：
> - **已移植**：V11.7.0 已由 StudyMoon 等价承接，本轮无需改动。
> - **本轮移植**：V11.8.0 计划落地（台词库由 `PetWhaleLines.cs` 承接；配套渲染 / 面板 / 监控 / 天气文件见各条备注）。
> - **适配保留**：上游能力由 StudyMoon 既有外壳 / 助手 / 配置体系承接，不按上游实现复刻。
> - **不移植**：与 StudyMoon 交互模型、构建链或凭证体系冲突，或为上游一次性脚本，本轮明确排除。

## 一、功能对齐矩阵

| 上游功能 | 上游实现要点（文件 / 函数） | StudyMoon V11.7.0 现状 | V11.8.0 处置 |
|---|---|---|---|
| 三视图行走（正面 / 侧面 / 背面，侧面自动镜像） | `桌宠.py` `_sprite_key()`、`paintEvent()`；`sprites/正面.png` `侧面.png` `背面.png` | 已移植：`PetWhaleRenderer.ResolveDrawView` / `Draw` 三视图 + `ActiveFlip` 水平镜像；资源内嵌 `whale_front/side/back.png`，轮廓 Region 按 alpha 采样 | 已移植（保留，无需改动） |
| 自由散步模式 | `tick()` wander 分支：随机目标点，到点休息 8–18s | 已移植：`PetWindow.StepWhaleRoam` 8 方向随机、歇脚 1.6–4.2s、工作区边缘反弹 | 已移植 |
| 跟随鼠标模式 | `tick()` follow 分支：距光标 100px 内停下，否则跟随光标移动 | 未实现：仅有 `Roam` 布尔开关，无 follow 模式 | **本轮移植**：模式子菜单增加「跟随鼠标」，散步调度增加 follow 分支（模式字段落 `PetPreferences`，不在本次两文件范围） |
| 原地待着模式 | `tick()` still 分支：不移动，仅待机小动作 | 未实现：关闭 Roam 后停在原地，但无 still 模式语义 | **本轮移植**：模式子菜单增加「原地待着」，仅保留呼吸 / 摇摆 / 待机小动作 |
| 左键拖拽 + 侧身朝向拖拽方向 | `mousePressEvent` / `mouseMoveEvent`；`_set_dir` 随位移换向；松手休息 | 部分已移植：`OnMouseDown/Move/Up` + `UpdateWhaleFacing` 拖拽朝向、甩飞 `PetPhysics.ShouldFling`；松手歇脚已有 | **本轮移植**：松手触发 drag 台词（`PetWhaleLines.Pick("drag")`）；拖拽朝向沿用既有实现 |
| 单击蹦跳 + 回嘴台词 | `_on_single_click()`：70% 蹦跳、60% 播 `REACT_LINES` | 部分已移植：`OnMouseClick` 进入 Happy 蹦跳；回嘴气泡台词未接 | **本轮移植**：单击补 react 气泡台词（`PetWhaleLines.Pick("react")`） |
| 单击弹出聊天面板（🗨️ 图标 → 输入框） | `FunctionPanel` + `ChatDialog`；`_show_chat_dialog()` | 适配保留：单击 / 菜单「问 AI」由 `App.ShowAssistant` 既有助手面板承接，`AiBridge` 走自有模型配置与余额体系 | 适配保留：不移植上游 DeepSeek 直连面板 |
| 双击喂食面板（小鱼干 / 蛋糕 / 棒棒糖 / 团子 / 钻石） | `FoodPanel`；`on_food()`；`FOODS` / `FOOD_LINES` | 部分已移植：菜单「喂饭」`PetFeedAction` 已有成长四维 + 喂饭计数；无 5 零食面板与专属台词 | **本轮移植**：配套 `PetFoodPanel` 落地 5 种零食；台词走 `PetWhaleLines.PickFood(foodId)` |
| 右键完整菜单（模式 / 大小 / 喂食 / 说句话 / 显隐 / 穿透 / 置顶 / 自启 / 退出） | `_build_menu()` | 部分已移植：菜单已有形态 / 大小 / 散步 / 置顶 / 显隐 / 退出 / 工作台；无「说句话」入口 | **本轮移植**：补「说句话」菜单项（触发 idle / react 气泡）；模式子菜单随跟随 / 原地两项落地 |
| 托盘图标 + 同款右键菜单 | `QSystemTrayIcon`；`_on_tray_activated()` | 已移植：`App.BuildTray` `NotifyIcon` + 托盘菜单 | 适配保留（既有外壳承接） |
| 日常随机台词（LINES） | `_maybe_idle_action()` → `LINES`；`say()` | 部分已移植：`PetLines` 内置 idle 库 + `LinePicker` 洗牌 / 加权；鲸鱼娘上游梗台词未接入 | **本轮移植**：`PetWhaleLines.Pick("idle")` 13 条清理后上游梗 |
| 互动回嘴台词（REACT_LINES） | `REACT_LINES`；`_on_single_click()` | 部分已移植：`PetLines` click 场景为原创学习梗；无上游回嘴池 | **本轮移植**：`PetWhaleLines.Pick("react")` 共 9 条（7 条移植 + 2 条原创鲸鱼娘学习梗） |
| 思维链心声（灰色斜体括号气泡，小概率冒出） | `INNER_LINES`；`say(inner=True)`：灰底 `232,232,238`、灰字 `125,125,138`、斜体、全角括号 | 未实现：`PetBubble` 为信息气泡（标题 / 主文 / 徽标 / 时钟），无 inner 斜体心声样式 | **本轮移植**：`PetWhaleLines.Pick("inner")` 8 条；心声样式由配套 `PetSpeechBubble` 以灰色斜体 + 全角括号承接（台词文本层不加括号，由气泡层包裹） |
| 拖拽台词（DRAG_LINES） | `DRAG_LINES`；`mouseReleaseEvent()` 50% 概率播出 | 未实现 | **本轮移植**：`PetWhaleLines.Pick("drag")` 4 条 |
| 五种零食台词（FOOD_LINES，5×2~3） | `FOOD_LINES` 字典；`on_food()` | 未实现（既有喂饭为通用成长台词） | **本轮移植**：`PetWhaleLines.PickFood`，5 种零食各 2–3 条纯文本、无 emoji 前缀 |
| 呼吸 / 摇摆 / 蹦跳 / 进食动画 | `paintEvent()` breath / sway / bob / jump；Eat 状态饭碗 | 已移植：`PetWhaleRenderer` 呼吸缩放、环境轻摆、行走 bob、蹦跳、Eat 饭碗覆盖层 | 已移植 |
| 转向交叉淡化 | `cross_t`：`prev_key` 与 `cur_key` 双精灵按 `1−cross_t` 透明度叠画 | 未实现：视图切换直切，无淡入淡出叠画 | **本轮移植**：渲染器增 crossfade 相位（配套 `PetWhaleRenderer` 改动，不在本次两文件范围） |
| 加减速惯性 | `tick()`：`cur_speed` 向 `target_speed` 按 0.3 系数平滑插值 | 部分已移植：`whaleWalkWeight` 7.0 系数起步 / 停步；本体速度恒定，无上游式速度惯性 | **本轮移植**：散步速度按权重平滑加减速（配套 `StepWhaleRoam` 改动） |
| 待机小动作（跳 / 摇摆 / 伸展） | `_maybe_idle_action()` 1% 概率：jump / sway / stretch | 部分已移植：呼吸摇摆常驻；`TheaterPlanner` 有 stretch / jump / sway 段；上游式随机待机动作未直挂 | **本轮移植**：待机随机触发跳 / 摇摆 / 伸展动作相位（配套状态机 / 时间轴） |
| 散步自动休息 | `tick()` 到点 `rest_until` 8–18s；拖拽松手 6–14s | 已移植：`whalePauseUntilMs` 歇脚 + 拖拽松手休息 | 已移植 |
| 说话冷却 / 相邻不重复 | `say()` `last_line` 去重；`last_speak_tick` 1500ms 冷却 | 部分已移植：`LinePicker` 连续 3 次同条强制换条；无时间冷却 | **本轮移植**：气泡台词接冷却 + 去重（配套 `PetWindow` 调度） |
| 天气查询（wttr.in，城市可配） | `_get_weather()`；`config.json` `city`；`weather_map` 中英对照 | 未实现 | **本轮移植**：配套 `PetWhaleWeather`（HTTP 取 j1、城市偏好、气泡播报）；播报文本走语音气泡 |
| CPU 占用监控提醒（≥90%） | `check_system_status()` `psutil.cpu_percent`，10s 间隔 | 未实现 | **本轮移植**：`PetSystemMonitor` 配套，CPU ≥90% 冒泡提醒 |
| 内存占用监控提醒（≥95%） | `check_system_status()` `psutil.virtual_memory` | 未实现 | **本轮移植**：同上，内存 ≥95% 冒泡提醒 |
| GPU 温度监控提醒（NVIDIA >80°C） | `check_system_status()` `pynvml.nvmlDeviceGetTemperature` | 未实现 | **本轮移植**：`PetSystemMonitor` 可选 NVML / 性能计数读取，读取失败静默降级，不打扰 |
| AI 对话（DeepSeek API，≤25 字，40 条上下文） | `_call_ds()`；`DS_SYSTEM`；`chat_history` 40 条 | 适配保留：StudyMoon 既有 `AiBridge` / 助手面板承接对话与上下文，模型凭证走自有设置体系 | 适配保留：不移植上游直连 DeepSeek 与本地 Key 管理 |
| API Key 设置（菜单输入存 config.json） | `_set_key_dialog()`；`cfg.ds_api_key` | 不移植：StudyMoon 模型凭证由既有设置 / 服务配置承接，无需桌宠内 Key 输入框 | **不移植**（避免双套凭证管理；与既有 AiBridge 配置冲突） |
| 窗口置顶 | `set_topmost()`；`cfg.topmost` 重启恢复 | 已移植：`pref.AlwaysOnTop` + `TopMost`，持久化 | 已移植 |
| 鼠标穿透（WS_EX_TRANSPARENT 全局点击穿透） | `_apply_passthrough()` / `set_passthrough()` | 不移植：StudyMoon 按精灵 alpha 轮廓建 Region，透明处本就点击穿透；全局穿透会破坏摸头 / 拖拽 / 喂食等点击交互，与桌宠交互模型冲突 | **不移植**（交互冲突） |
| 开机自启（Startup 快捷方式） | `set_autostart()` 写 Startup `.lnk` | 适配保留：StudyMoon 既有 `ServiceInstaller.AutoStart` / 外壳启动配置承接 | 适配保留（不移植上游 `.lnk` 写法） |
| 配置记忆（模式 / 大小 / 位置 / 置顶 / 城市重启恢复） | `load_config()` / `quit_app()` 写 `config.json` | 已移植：`PetPreferences` 持久化（Store settings：X/Y、形态、置顶、动画等） | 适配保留；城市字段随天气项落地 |
| 大小三档 | `SIZE_LEVELS` 0.55 / 0.7 / 0.9；`set_size()` | 已移植：`pref.Scale` small / medium / large 三档 | 已移植 |
| 回到屏幕内 | `snap_into_screen()` | 已移植：`PetGeometry.ClampToBounds` / `SnapIfNearEdge` | 已移植 |
| 后台线程 → 主线程队列转发 | `_say_queue` + tick 排空 | 适配保留：StudyMoon 既有 `BeginInvoke` UI 回写模式（`RefreshBubbleData`）承接线程安全 | 适配保留 |
| 聊天期间暂停移动、呼吸摇摆照常 | `chat_paused`；`tick()` 暂停分支 | 适配保留：宠物暂停跟随既有专注 / 隐藏 / 拖拽规则；动画由 `pref.Animations` 控制 | 适配保留 |
| 素材预处理脚本（白底抠图 / 多尺寸精灵） | `preprocess.py` / `preprocess2.py` | 不移植：构建期一次性素材管线；StudyMoon 内嵌资源已完成抠图与缩放 | **不移植**（上游构建脚本，与产品运行无关） |
| PyInstaller 打包（`.spec` / bat / `make_zip.py`） | `桌宠.spec` / `启动桌宠.bat` / `make_zip.py` | 不移植：StudyMoon 自有 `Build.ps1` + Roslyn csc 构建链 | **不移植**（构建链不同） |
| 上游风格气泡（白底圆角 10px、尾巴、11pt、最大宽 240、2.8s 自动消失） | `paintEvent()` 气泡段：白底 `255,255,255,235`、圆角 10、三角尾巴、YaHei 11、`max_w 240`、`bubble_until 2.8s` | 未实现：`PetBubble` 为信息气泡（224 宽、多行栈、徽标时钟、常驻） | **本轮移植**：配套 `PetSpeechBubble` 按上游规格落地单句气泡（白底圆角 10、尾巴、11pt、宽 240、2.8s 消失）；`PetWhaleLines` 提供文本 |

## 二、台词梗来源与合规清理说明

### 1. 梗来源

台词库基于上游 MIT 项目 `1190fasheqi/dafeiyu-pet`（`桌宠.py` 内 `LINES` 13 条、`REACT_LINES` 7 条、`INNER_LINES` 8 条、`DRAG_LINES` 4 条、`FOOD_LINES` 5×2~3 条）逐条移植，梗面取自 DeepSeek / 鲸鱼娘 / 大肥鱼社区整活：「D 指导去吃饭」「吃白饭」「梁文锋会议三连」「才不是大肥鱼」「思维链心声」「亿万万鲸子忍耐」等社区玩梗形象。`react` 类别在 7 条移植之外补了 2 条原创鲸鱼娘学习梗，贴合 StudyMoon 陪学场景。

### 2. 合规清理原则

- **粗口 / 感叹词**：上游「我操，我不思考了」改写为「我不思考了，直接摆烂」，去除脏话。
- **性暗示 / 露骨表述**：上游心声句「用户要的沉浸式……还带点色情……妈呀，好刺激」删去露骨字样，只保留「沉浸式体验……不回避任何细节……好刺激」的安全表述。
- **冒犯称谓**：上游「好的，现在我是你爹了」去除亲属冒犯称谓，改为「好的，现在这题归我指挥了」。
- **辱骂倾向**：上游「要不直接骂他一句？！」改为「要不直接顶他一句？！」，不引导骂人。
- **低俗谐音**：上游「七月中出 ds 正式版」去除低俗谐音，改为「七月底，DS 正式版要来啦！」；「大硬鲸模型」擦边字样改为「大鲸鱼模型」。
- **长度与气泡规格**：单条台词尽量 ≤ 30 个汉字，避免单句气泡过高；`inner` 心声文本不自带全角括号，括号由气泡层统一包裹；`PickFood` 返回纯文本，不带 emoji 前缀（emoji / 名称由 `FoodEmoji` / `FoodName` 另行提供）。
- **条数下限**：`idle` ≥ 12、`react` ≥ 8、`inner` ≥ 7、`drag` = 4、每种零食 ≥ 2，均在 `PetWhaleLines.cs` 内达标并经编译 / 断言测试核验。

### 3. 许可证

上游素材与台词遵循 MIT 许可；本矩阵对应的 `PetWhaleLines.cs` 文件头注释已注明来源与清理说明，第三方许可汇总随产品 `THIRD_PARTY_NOTICES.md` 维护。
