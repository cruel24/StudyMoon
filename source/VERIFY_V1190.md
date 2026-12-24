# StudyMoon V11.9.0 验证记录

日期：2026-12-23　环境：Windows / 2560×1600 @150% DPI / .NET Framework 4.x + Roslyn csc 4.14.0  
隔离方式：`STUDYMOON_DEBUG=1` + `STUDYMOON_DATA_DIR=E:\StudyMoon\project\V11.9.0\_verify\dataB`（V11.8.0 `dataA` 的副本，未触碰 `%LOCALAPPDATA%\StudyMoonV9` 与历史目录）。截图目录：`E:\StudyMoon\project\V11.9.0\_verify\shots\`。

## 1. 构建产物

| 项 | 结果 |
|---|---|
| 宿主构建 | `BUILD OK`，`dist\StudyMoon_v9.exe` **8,177,664 B** |
| SHA256 | `7b99aa1d8fd5505fa5ef96066812974e50ee3a6c6b01e45b01c56ebc9e68a1e3` |
| 同步位置 | `V11.9.0\run\StudyMoon.exe` / `StudyMoon_v9.exe`、`StudyMoon_V11.9.0_win-x64\StudyMoon.exe`、`StudyMoon_V11.9.0_hotfix\StudyMoon.exe`（四处同 hash） |
| 旧气泡源文件 | `PetBubble.cs`、`PetBubbleModel.cs` 已从 V11.9.0 `source\host` 与 `Build.ps1` 删除 |
| 前端构建 | `vite build` 通过，dist 71 文件 6,445,736 B，主包 `index-DXhWyTRR.js` 2,156,996 B，CSS `style-BR7AABe1.css` 468,000 B |

## 2. Harness（`_verify\tools\sheet_bin\whale_sheet.exe`）

命令：`whale_sheet.exe E:\StudyMoon\project\V11.9.0\_verify\shots`  
结果：**SUMMARY pass=105 fail=0**。

覆盖：
- 偏好 v4 默认：`version=4 / form=whale / skin=original / bubbleOn=false / passThrough=false / autoStart=false`；
- v0/v1/v2/v3 旧档迁移：`form` 统一归一化为 `whale`，旧 `bubbleOn=true` 迁移为 `false`，非法 skin 回退 `original`，`version` 升 4；
- 补丁白名单：`skin=sakura/mint/amber` 生效、非法回退；`passThrough/autoStart` 写入与 `ToDictionary` 输出；`version=1` 补丁不降级；
- 四套皮肤在 `PetWhaleRenderer` 中逐一切换：`SkinIds=4`、`SkinCode`、`HasArt=true`、`BuildRegion` 中心可见、四皮肤绘制联系表 `whale_skins_sheet.png`（1128×354）目检蓝/粉/青/金区分明显；
- 原有：45 条台词随机覆盖、天气中文映射、监控 10s 节流、布局 282×354@150%、12 状态×4 视图交叉淡化与 Region、联系表 `whale_states_sheet.png`（1128×4248）。

## 3. 皮肤切换（隔离真机）

| 检查 | 结果 | 证据 |
|---|---|---|
| 启动默认原版 | 窗口 282×354，鲸鱼娘正常显示，无旧信息气泡 | `v119-a01-start.png` |
| 右键「皮肤」子菜单 | 4 项：原版蓝鲸（✓）/ 樱花粉 / 薄荷青 / 琥珀金 | `v119-a04-skinmenu-crop.png` |
| 选樱花粉 | 立绘变粉；`settings.pet.skin=sakura` 落库 | `v119-a05-sakura.png` |
| 选薄荷青 | 立绘变青绿；`skin=mint` | `v119-a06-mint.png` |
| 选琥珀金 | 立绘变金黄；`skin=amber` | `v119-a07-amber.png` |
| 重启保持 | 切回 `original` 并设 `scale=1.15` 后重启，窗口 324×407（原 282×354 的 1.15 倍） | `petcap` 输出 |

## 4. 旧信息气泡移除

- 可见窗口枚举：仅 `StudyMoon`、`桌宠气泡`（`PetSpeechBubble`，仅在触发台词时出现）、`星月学习工作台`、`星月 · AI 解题与用量`、`喂食`、`星月截图` 等；**不存在**旧 `PetBubble` 窗口。
- 启动截图 `v119-a01-start.png` 四周干净，无「豆包工作 / 余额 / 暂无数据 / 今日已用 ¥0.00 / 时间」等信息气泡。
- 右键菜单截图 `v119-a02-menu-crop.png`：不存在「显示信息气泡」「气泡内容」「形态」「DeepSeek 模型余额」「今日用量与花费」「学习计时状态」「当前提示/错误」「专注倒计时」等项。
- 旧档 `dataA` 迁移后 `settings.pet`：`version=4, form=whale, bubbleOn=false, skin=original, scale=1`（`bubbleItems/bubbleContent` 仅作为旧键容错保留，不驱动任何 UI）。

## 5. 右键菜单（16 项，实测）

截图 `v119-a04-skinmenu-crop.png` / `v119-a08-menu3-crop.png`，菜单窗口 280×470 @150%：

| # | 菜单项 | 动作/子项 | 实测 |
|---|---|---|---|
| 1 | 打开工作台 | `App.MainWin.ShowWorkbench()` | 先最小化工作台（`iconic=True`），菜单点击后 `iconic=False`、前台=星月学习工作台 |
| 2 | 问 AI · 解题 / 用量与余额 | `App.ShowAssistant()` | 单击桌宠后窗口列表出现 `星月 · AI 解题与用量`（`v119-b01-click-crop.png`） |
| 3 | 题目截图（Alt+Q） | `App.ShowCapture()` | 点击后出现 `星月截图 2560×1600`；Esc 关闭 |
| 4 | 模式 ▸ | 自由散步 / 跟随鼠标 / 原地待着 | 子菜单展开正常（`v119-a03-menu2-crop.png`，当时截到大小子菜单；模式结构同构建菜单） |
| 5 | 大小 ▸ | 小 0.9 / 中 1.15 / 大 1.5 | 子菜单「小/中/大」正常；`scale=1.15` → 窗口 324×407 |
| 6 | 皮肤 ▸ | 原版蓝鲸 / 樱花粉 / 薄荷青 / 琥珀金 | 四次切换落库与截图通过 |
| 7 | 设置 Key… | `App.MainWin.ShowWorkbench()` | 菜单存在、可点击 |
| 8 | 查看天气 | `OnCheckWeather()` | V11.8 harness 与天气映射通过；菜单存在 |
| 9 | 设置城市… | `PetTextPrompt` | 菜单存在（V11.8 已验证输入框；本版未改） |
| 10 | 专注 ▸ | 开始 25 分钟 / 停止专注 | 菜单存在；番茄钟 RPC 保留 |
| 11 | 显示/隐藏 | `Hide()` / `Show()` | 菜单存在 |
| 12 | 回到屏幕内 | `MoveBackToScreen()` | 菜单存在 |
| 13 | 鼠标穿透（点不到它） | 切换 `WS_EX_TRANSPARENT` | 点击后 `passThrough=true`，`GetWindowLong(GWL_EXSTYLE)=0x80900A8`（transparent=True, layered=True） |
| 14 | 窗口置顶 | 切换 `TopMost` | 点击切换 `alwaysOnTop false→true` 成功 |
| 15 | 开机自启 | HKCU Run `StudyMoon` | 开启：`autoStart=true`，注册表 `StudyMoon=E:\StudyMoon\project\V11.9.0\dist\StudyMoon_v9.exe`；关闭：`autoStart=false`，注册表值删除 |
| 16 | 退出星月 | `App.Exit()` | 菜单存在 |

> 说明：菜单行坐标按 150% DPI 实测（皮肤行 ~161px、鼠标穿透 ~355px、窗口置顶 ~380/405px、开机自启 ~430px）；`_verify\tools\menupick2.ps1` 为本次新增的可靠菜单点击工具。

## 6. 提问入口逐项确认（用户要求）

| 入口 | 验证方法 | 结果 |
|---|---|---|
| 右键「打开工作台」 | 最小化工作台 → 菜单第 1 项 → 查 `IsIconic` 与前台窗口 | **通过**：`iconic=True → False`，前台 `星月学习工作台` |
| 右键「问 AI · 解题 / 用量与余额」 | 点击后枚举窗口标题 | **通过**：`星月 · AI 解题与用量` 出现 |
| 右键「题目截图（Alt+Q）」 | 点击菜单第 3 项 | **通过**：出现 `星月截图` 2560×1600；Esc 退出后桌宠恢复 |
| 全局热键 Alt+Q | `keybd_event` 发送 Alt+Q | **通过**：同样弹出 `星月截图` 2560×1600；Esc 后恢复 |
| 单击唤起助手面板 | `petact.ps1 -Action click`，等待系统双击间隔 | **通过**：窗口列表出现 `星月 · AI 解题与用量`；截图 `v119-b01-click-crop.png` 显示面板打开，桌宠在左侧蹦跳 |
| 双击零食盘 | `petact.ps1 -Action dblclick` | **通过**：`喂食` 窗口 492×156 出现（V11.8 已验证 5 格名称完整） |

## 7. 前端 / UI

- `PetSettings.vue`：新增「皮肤」四卡、活动模式、鼠标穿透 / 开机自启开关；移除形态 / 头像 / 旧信息气泡全部 UI 与相关 CSS；聚焦环、选中态 accent 双环、≤560px 两列由 UI 对齐子任务打磨并 `vite build` 通过。
- `store.js` / `mock.js`：`normalizePet` 新增 `skin`、`passThrough`、`autoStart`，强制 `form='whale'`、`bubbleOn` 默认 `false`，`version=4`。
- 版本：`package.json 11.9.0`、`stages.js V11.9.0`、`index.html`、SettingsModal / ChangelogModal / OnboardingWizard / AiPanel 均 V11.9.0；实机引导页截图 `v119-c01-workbench.png` 显示「V11.9.0 · 首次使用引导」。
- 打包产物 grep 无 `petGetAvatar/petSetAvatar/petResetAvatar/ps-bubble/pf-capsule/pf-ring/pf-ball/ps-form-grid/ps-avatar`。
- 注：本机自动化对 WebView2 设置面板点击未成功进入截图（业务未报错，前端构建与源码检查通过）；启动引导页、AI 面板、工作台主界面、桌宠皮肤/菜单均已真机截图验证。

## 8. 皮肤素材核对结论

见 `SKINS.md`：上游 `1190fasheqi/dafeiyu-pet` 仅一套鲸鱼娘三视图（无多套官方皮肤）；本版 `original` 为上游原画，`sakura/mint/amber` 为 StudyMoon 在 MIT 许可下基于原画蓝色系做的调色衍生。已写入 `THIRD_PARTY_NOTICES.md`，未把衍生皮肤冒充上游作品。

## 9. 打包校验

- win-x64 目录 13 文件（含 `x64\SQLite.Interop.dll`、`WHALE_FEATURE_MATRIX.md`、`SKINS.md`、README/核验文档）；
- `StudyMoon_V11.9.0_win-x64\SHA256SUMS.txt` 逐文件重算；三个 zip 用 `zipfile` 重建；根 `StudyMoon_V11.9.0_SHA256SUMS.txt` 列出三包 SHA256；详细数字见 `StudyMoon_V11.9.0_发布说明.txt`。