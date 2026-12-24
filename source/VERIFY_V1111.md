# StudyMoon V11.11.0 验证记录

日期：2026-12-23　环境：Windows 11 10.0.26300 / 2560×1600 @150% (144 DPI) / .NET Framework 4.x + Roslyn csc 4.14.0
隔离方式：`STUDYMOON_DEBUG=1`；桌宠行为隔离数据 `_verify\dataB`，提问浮窗隔离数据 `_verify\dataC`（`distC` 新构建）。未改动正式 `%LOCALAPPDATA%\StudyMoonV9`，未写入 HKCU Run `StudyMoon`。截图目录：`E:\StudyMoon\project\V11.11.0\_verify\shots\`；QA 真机截图在 `v1111-final\`，harness 联系表在 `v1111-harness\`。

## 1. 构建产物

| 项 | 结果 |
|---|---|
| 宿主构建 | `BUILD OK`，`dist\StudyMoon_v9.exe` **40,461,312 B**，日志 `_verify\build_v1111_final.log` |
| 宿主编译警告 | 仅 1 条既有 warning CS0649：`PetWindow.lastUsage` 从未赋值（字段保持默认 null）；0 error |
| 前端构建 | `npm run build`（vite v7.3.8）通过，日志 `_verify\web_build_v1111_c2.log`；`web\dist` 共 80 文件；主包 `assets/index-abdgSyIj.js` 2,174.42 kB，CSS `assets/style-TR8cywYN.css` 469.78 kB（gzip 体积见构建日志） |
| 版本号 | 全链路 V11.11.0：宿主 `AssemblyInfo.cs`（`11.11.0.0` / `V11.11.0`）、托盘标题；前端 `package.json` / `package-lock.json` 根包 `11.11.0`、`index.html`、`stages.js` `APP_VERSION`、SettingsModal / ChangelogModal / OnboardingWizard / AiPanel。`app.manifest` `assemblyIdentity version` 保持 `11.0.0.0`（与 V11.10.0 打包口径一致） |

> 说明：exe 与压缩包 SHA256 由打包脚本在打包阶段用 .NET `System.Security.Cryptography.SHA256` 生成，写入包内 `SHA256SUMS.txt` 与根目录 `StudyMoon_V11.11.0_SHA256SUMS.txt`（排除自身）；本记录不预填哈希。

## 2. 自动化 / 单元测试结果

| 工具 | 结果 | 覆盖 |
|---|---|---|
| `summary_regression.test.mjs`（`_verify\tools\`） | **16 PASS / 0 FAIL** | 总结 / 整理图文错配纯函数回归（`aiStudy.js`：splitLongText / splitQuestionBlocks / mergeCaptureItems / mergeStudyResults / checkStudyConsistency / buildStudyMessages / composeStudyDoc） |
| `PetBehaviorTest_v1111.exe`（`_verify\tools\`） | **56 / 56 PASS** | 连点躺平窗口 / 触发、大肥鱼 / 鲸鲸跨日计数与冷暖心、首见 / 久别 / 次日常规问候、触摸头 / 身 / 腿概率与好感、打工 10s / 50%、睡觉 30s / +4、闲置 10 分钟阈值、jyn 点击动作概率、全场景台词非空 |
| `PetV1111Test.exe`（`_verify\tools\`） | **22 / 22 PASS** | 五零食四维增量互不相同；30s 冷却失败不改状态、不扣库存；库存 0 不扣成负数、空存档迁移初始库存 = 3；`DurationMs(PetState.Eat)=3000`、动作定义 `eat` duration = 3000ms |
| `whale_sheet.exe`（`_verify\tools\sheet_bin\`） | **SUMMARY pass=151 fail=0** | 偏好 v4 默认 / 迁移 / 补丁、13 皮肤白名单（`amber→caramel`）、`foxtail IsFrameSkin`、`jyn IsJynSkin`、13 皮肤全部 SkinCode / HasArt / BuildRegion / 绘制、23 张帧图集加载、台词 / 天气 / 监控 / 布局 / 状态联系表；联系表 `v1111-harness\whale_skins_sheet.png` 1128×1416 |

### 2.1 总结错配回归用例（16 项，`summary_regression.test.mjs`）

| 编号 | 覆盖要点 |
|---|---|
| A1 | `buildStudyMessages`：有文字 + 原图时 user content 同时含 text 与 image_url，原文完整保留 |
| A2 | `buildStudyMessages`：`opts.images` 多图时返回对应多张 image_url |
| B1 | `composeStudyDoc`：错误结果下原题卡片文字仍为原题，不被错误 question 覆盖 |
| B2 | `composeStudyDoc`：错误结果下原图 attrs（rel / caption）保留 |
| B3 | `checkStudyConsistency`：原题干 vs 错误结果 → ok=false，issues 含 title_off_topic / topic_off_topic |
| B4 | `checkStudyConsistency`：原题干 vs 正确三铰拱结果 → ok=true |
| C1 | `mergeCaptureItems`：合并文本按【题目 1】【题目 2】保序，images 带 itemIndex 且 caption 对应各自 OCR |
| C2 | `splitQuestionBlocks`：合并文本拆成 2 块且内容分别对应两题 |
| C3 | `mergeStudyResults`：合并两题结果不丢题 |
| D1 | `splitLongText`：12000 字按 4200 分段 → 块数 ≥3、中间标记保留、无字符丢失（多重集一致） |
| D2 | `buildStudyMessages`：长文不被 4800 截断，user 文本含中间标记 |
| E1 | `store.js`：不再使用「仅当无文字时才读图」的旧条件 |
| E2 | `store.js`：引入并使用 splitLongText / mergeStudyResults / checkStudyConsistency / mergeCaptureItems / splitQuestionBlocks |
| E3 | `store.js`：`buildAiMessages` 中 note.plain 不再 slice(0,6000)、selection 不再 slice(0,2500) |
| E4 | `store.js`：summarize / analyze / explain 路径有读取原图逻辑（vision 输入） |
| F1 | `AiPanel.vue`：含「已结合原题截图」「图文核对通过」「主题待核对」反馈及 vision / consistency 使用 |

## 3. 提问浮窗真机验证（隔离 dataC，150% DPI）

前端组件：`QuickAsk.vue`（normal / collapsed / mini / maximized 四态 + 用量条折叠 + 拖动 / 缩放记忆）。统一 `SetAssistantView` 状态机 + `assistantView` 事件；本版修复：EnterMini 高度 70→168、EnterCollapsed 保持 128、compact 阈值 430→360。

| 状态 | 网页内尺寸（CSS） | 宿主窗口尺寸 | 证据截图 | 判定 |
|---|---|---|---|---|
| normal 常规 | 312×423 | 490×690 | `qa8_normal_usage.png`、`qa7_normal.png` | 通过：输入 / 回答区完整，无裁切，用量条可见 |
| collapsed 折叠 | 312×48 | 490×128 | `qa5_collapsed.png`、`qa5_collapsed_web.png` | 通过：收起为标题条，完整网页 header 可见，不再被裁掉；展开恢复原尺寸 |
| mini 迷你 | 312×75 | 490×168 | `qa6_mini.png`、`qa6_mini_web.png` | 通过：迷你形态输入栏完整 |
| maximized 最大化 | 1707×996 | 2560×1494（工作区） | CDP 实测；最大化后点收起 / 还原均回常规 490×690 | 通过：铺满可用工作区；最大化后收起可回 normal，再还原正常 |
| 用量条折叠 | footerBottom=423，无溢出 | — | `qa8_normal_usage.png` | 通过：用量条默认折叠，normal 可见且可展开；高度贴合内容，footer 不溢出 |

补充：拖动标题条可移动浮窗，右下角拖拽可缩放；尺寸 / 位置记忆，重开浮窗保持；浮在画板上不拦截底层画板操作。

## 4. 桌宠真机验证（隔离 dataB，jyn 皮肤）

| # | 用例 | 结果 | 证据 |
|---|---|---|---|
| C1 | 喂食冷却失败不播动作 | 冷却（30s）期内再次喂食：气泡「刚吃过啦，等一会儿再喂」；**未进入 `eat` 状态、未播吃动画、未扣库存**，成长四维不变 | `food_panel_try.png`、`pet_jyn_before.png`、`pet_food_panel_final.png` |
| C2 | 五零食数值差异 / 面板展示 | 单元测试覆盖：fish / cake / lollipop / dango / diamond 五组四维增量互不相同（`PetV1111Test.exe` 22/22）；真机零食盘 5 格、名称与四维数值标签正常；库存角标由 14→17 logical 并加 NoWrap 后，库存 22 显示为完整「22」而非被裁成「2」 | `pet_food_panel_final.png`、`v1111-final\pet_food_panel_zoom.png` |
| C3 | 库存增耗闭环 | 单元测试覆盖：treats 获取上升、喂食消耗、不为负；空存档迁移初始库存 = 3；库存 0 拒绝扣减 | 测试输出 |
| C4 | eat 3000ms | 单元测试覆盖：`DurationMs(PetState.Eat)=3000`，动作定义 `eat` duration = 3000ms（V11.10.0 为 2300ms） | 测试输出 |
| C5 | 行走 / 转身 / 停步 | 自由散步连续帧位移与帧动画同步；正 / 侧 / 背朝向切换与立绘一致；停步回 idle（行为逻辑由 PetBehaviorTest 56 项与 whale_sheet 151 项覆盖） | `whale_states_sheet.png`、`pet_c.png`、`pet_c2.png` |
| C6 | 13 皮肤联系表 | harness 联系表 `whale_skins_sheet.png` 1128×1416；13 皮肤 SkinCode / HasArt / BuildRegion / 绘制断言全部 PASS | `v1111-harness\whale_skins_sheet.png` |

## 5. 运行安全与清理

- 正式数据 `%LOCALAPPDATA%\StudyMoonV9` 未写入、未覆盖；隔离数据只在 `_verify\dataB` / `_verify\dataC`。
- HKCU `Software\Microsoft\Windows\CurrentVersion\Run` 启动前后均无 `StudyMoon` 值；隔离数据 `autoStart=false`。
- 分层窗口临时诊断输出（`ulw_debug.txt / ulw_back.png / ulw_save.flag`）在正式构建中不生成；调试钩子仅在显式 `STUDYMOON_DEBUG=1` 时读取。
- 验证结束后结束测试进程；隔离数据皮肤 / 位置 / 穿透重置，清理 `pet.behavior` 测试残留（`_verify\tools\set_pet.py` / `set_behavior.py` 已指向本版 `dataB`，`set_pet_c.py` 指向 `dataC`）。

## 6. 已知未覆盖项 / 后续采样

以下细项本轮**未做完整真机视觉采样**，结论以自动化 / 单元测试覆盖与关键路径真机抽查为准，列入后续：

- 逐皮肤吃动画录像：13 套皮肤各自 eat 状态的连续帧 / 蒙太奇未逐一采集。
- foxtail 3s 逐帧截图：未按 3000ms 时长逐帧比对帧序列。
- 总结三铰拱 / 多图真机 AI 输出：未在真机环境对 AI 返回结果做完整图文视觉核对；图文错配逻辑由 `summary_regression.test.mjs` 16 项纯函数回归覆盖。
- 13 皮肤联系表为 harness 渲染联系表，真机逐张目检未全部完成。
- 既有行为边界沿用 V11.10.0 记录：`jyn-lanhainishang` 无 rest 轨（回退 idle）；闲置漂移为直接跳位未做缓动；foxtail 帧动画皮肤未叠加躺平倾斜；打工 / 睡觉 tick 由纯逻辑断言覆盖，未做 10 分钟真实挂机数值触发。

## 7. 打包校验（结构）

- `StudyMoon_V11.11.0_win-x64\`：`StudyMoon.exe` + 4 个运行时 DLL + `x64\SQLite.Interop.dll` + README.md / SECURITY.md / SKINS.md / THIRD_PARTY_NOTICES.md / WHALE_FEATURE_MATRIX.md / SKIN_MANIFEST_V1111.md / VERIFY_V1111.md + 4 份 LICENSE + 内部 `SHA256SUMS.txt`（逐文件校验，排除自身）。
- `StudyMoon_V11.11.0_hotfix\`：`StudyMoon.exe` + `apply-update.ps1/.cmd`（路径指向 V11.11.0）+ `README.txt` + 许可 / 说明文档。
- `StudyMoon_V11.11.0_source.zip`：顶层 `source/`（host / resources / services / web / 文档与许可；不含 `node_modules`、`dist`、`_verify`、`_handoff`、`_research`）。
- 三个 zip 的最终 SHA256 与大小由打包脚本生成，写入 `StudyMoon_V11.11.0_SHA256SUMS.txt` 与发布说明；打包前本目录不预填哈希。
