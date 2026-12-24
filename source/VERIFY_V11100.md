# StudyMoon V11.10.0 验证记录

日期：2026-12-23　环境：Windows 11 家庭版 10.0.26300 / 2560×1600 @150% (144 DPI) / .NET Framework 4.x + Roslyn csc 4.14.0  
隔离方式：`STUDYMOON_DEBUG=1` + `STUDYMOON_DATA_DIR=E:\StudyMoon\project\V11.10.0\_verify\dataB`（独立副本；未改动正式 `%LOCALAPPDATA%\StudyMoonV9`，未写入 HKCU Run `StudyMoon`）。截图目录：`E:\StudyMoon\project\V11.10.0\_verify\shots\v1110-final\`。

## 1. 构建产物

| 项 | 结果 |
|---|---|
| 宿主构建 | `BUILD OK`，`dist\StudyMoon_v9.exe` **40,445,440 B**，2026-12-23 13:51:52 |
| 最终 SHA256 | `ffc947d882406cf558f8bde4f17baff9b2fbf17310e5577e15900c3cc33edb90` |
| 构建日志 | `_verify\build_v1110_final.log`（仅保留原有 `PetWindow.lastUsage` 未使用字段警告，0 error） |
| 分层窗口修复 | `LayeredSurface.Present` 显式 `UpdateLayeredWindow(_hWnd, _hdst, ref dst, ref size, _hmem, ref src, ...)`，`dst = GetWindowRect()` 左上、`src = {0,0}`；P/Invoke `ref POINT pptDst, ref POINT pptSrc` |
| 调试清理 | `LayeredSurface.cs` 中 `STUDYMOON_DEBUG` / `ulw_debug.txt` / `ulw_back.png` / `ulw_save.flag` 相关代码已全部移除（`Select-String` 无命中）；`LayeredSurface.cs` 当前 SHA256 `049338b202d19384b2a6d056c41359aff7f1148959842c8e020d82cd57362174` |
| 启动穿透修复 | `PetWindow.cs` `Shown += ... ApplyPassThrough();`，确保 `passThrough=true` 在窗口显示后仍生效 |
| 前端构建 | `vite build` 通过：dist 80 文件 7,730,678 B；主包 `assets/index-LeAbuUsY.js` 2,159,994 B、`style-DeiCWpHI.css` 468,520 B；`package.json version=11.10.0` |

> 构建时间线：清理调试代码后的首个构建 `136ff5f2…`（40,445,440 B）完成了 13 皮肤、帧动画、行为回归等真机截图；随后真机发现 `passThrough=true` 启动时未保留 `WS_EX_TRANSPARENT`，仅在 `PetWindow.Shown` 增加一行 `ApplyPassThrough()` 并重构建为最终 `ffc947d8…`。最终 exe 已重新执行 13 皮肤联系表截图、命中/透明/穿透测试、foxtail 连续帧对比与全部 harness；行为代码在两次构建间未改动，行为真机截图与最终 exe 共用同一 `PetWindow`/`PetBehavior` 逻辑。

## 2. Harness 自检

| 工具 | 结果 | 覆盖 |
|---|---|---|
| `_verify\tools\sheet_bin\whale_sheet.exe <shots>` | **SUMMARY pass=151 fail=0** | 偏好 v4 默认/迁移/补丁、13 皮肤白名单（`amber→caramel`）、`foxtail IsFrameSkin`、`jyn IsJynSkin`、13 皮肤全部 `SkinCode/HasArt/BuildRegion/绘制`、23 张帧图集加载、原有台词/天气/监控/布局/状态联系表 |
| `_handoff\...\host\_behavtest\PetBehaviorTest.exe` | **RESULT: 56 passed, 0 failed** | 连点躺平窗口/触发、大肥鱼/鲸鲸跨日计数与冷暖心、首见/久别/次日常规问候、触摸头/身/腿概率与好感、打工 10s/50%、睡觉 30s/+4、闲置 10 分钟阈值、jyn 点击动作概率、全场景台词非空 |

## 3. 分层窗口可见性与边缘（真机）

- 最终 exe 以 `dataB` 启动，显示蓝鲸/13 皮肤正常；窗口 `rect=2160,200,324×407`（`scale=1.15` @150% DPI），`centerMatchesTitle=True`。
- 证据：`01-deepsea-visible.png`（蓝鲸立绘完整、四周透明背景干净）、`01-fullscreen.png`、`skin-01-original.png` … `skin-13-foxtail.png`、`skins-contact-sheet.png`（13 张最终 exe 重摄，逐张可见：原版蓝发女仆；deepsea/sakura/mint/twilight/caramel/silver/ink/ember Q 版喝奶闭眼笑；jyn-anyejinjin 金发黑金立绘；jyn-lanhainishang 蓝白礼服；jyn-bingjing 冰蓝公主礼裙；foxtail 狗尾草女仆）。
- 透明边缘平滑：ULW 逐像素 alpha 输出，立绘发丝/裙边无锯齿或矩形裁切；无 Region 挖空残留。
- 临时诊断输出清理确认：删除 `%TEMP%\ulw_debug.txt / ulw_back.png / ulw_save.flag` 后启动最终 exe，三文件均未重新生成（`False,False,False`）。

## 4. 命中与点击穿透（真机）

**普通模式（`passThrough=false`，最终 exe）**：`GWL_EXSTYLE=0x08090088`（含 `WS_EX_LAYERED=0x80000`，不含 `WS_EX_TRANSPARENT`）。

| 检查 | 结果 |
|---|---|
| `WM_NCHITTEST` 中心 `(2322,403)`（lParam 屏幕坐标） | `1`（`HTCLIENT`） |
| 透明角/边：`(2162,202)`、`(2321,202)`、`(2322,204)`、`(2162,403)`、`(2322,604)` | 全部 `-1`（`HTTRANSPARENT`） |
| 不透明边缘点 `(2481,403)`、`(2322,383)` | `1`（`HTCLIENT`） |
| `WindowFromPoint` 中心 | 返回 StudyMoon hwnd（`centerIsPet=True`） |
| `WindowFromPoint` 透明角 | 返回底层窗口（`星月学习工作台` 等，不是桌宠） |

**鼠标穿透偏好（`passThrough=true`，最终 exe）**：`GWL_EXSTYLE=0x080900A8`（含 `WS_EX_TRANSPARENT=0x20` 与 `WS_EX_LAYERED`）；`WindowFromPoint` 中心返回底层窗口而非桌宠（`centerHitIsPet=False`）；同时 `passthrough-on.png` 截到桌宠仍正常渲染（穿透不隐藏画面）。此前发现启动未应用的问题已由 `Shown` 补调修复。

## 5. 三视图与活动模式

- `original` 皮肤 `whaleMode=wander`、`roam=true` 时连续 8 帧截图：`walk-original-1..8.png`、`walk-original-montage.png` — 依次看到正面、侧面（多处）、背面，窗口位置从 `(1065,485)` → `(1065,476)` → `(1065,445)` → `(1065,417)` → `(1065,386)` 逐步移动；三视图切换与行走均正常。
- `foxtail` `wander` 轨迹：`walk-fox-a..e.png`，窗口 rect 从 `(1000,233)` → `(1000,202)` → `(1000,175)` → `(1077,278)` → `(1103,253)`，帧差异 `diff>10≈58k–81k`，走路 + 帧动画同步成立。

## 6. 帧动画（最终 exe + 前序同逻辑构建）

| 皮肤 | 验证 | 结果 |
|---|---|---|
| `foxtail` | idle 两帧间隔 260ms（最终 exe 重测） | `diff>10=20,829 px, max=255`（前序构建同类测试 29,167 px） |
| `foxtail` | 双击中心打开「喂食」面板（rect 2068,29,492×156）→ 点第 1 格小鱼干 → 进入 eat | `food-panel-open.png` / `food-panel-crop.png` 可见 5 格食物；`frame-fox-eat-a/b/c.png` 连续帧差异大，`frame-fox-montage.png` 目检端碗筷进食与 idle 明显不同 |
| `jyn-anyejinjin` | idle 两帧间隔 270ms | `diff>10=17,631 px, max=218, mean=6.01` |
| `jyn-anyejinjin` | 10 次单击（间隔约 1.1s，避开 4 连点） | `jyn-click-1..10.png`；`jyn-clicks-montage2.png` 中点击 8–10 出现与待机不同的动作姿态（30% angry 动作轨），其余为待机动画帧 |

## 7. 行为学习项回归（隔离真机）

| 项目 | 验证方法与结果 | 证据 |
|---|---|---|
| 连点躺平 | 对桌宠 hwnd 直接 `WM_LBUTTONDOWN/UP` 4 次（client 162,203，间隔 130ms） | `beh2-liedown.png` 压扁+倾斜、头顶右侧 `z`；再点 `beh2-liedown-click.png` 仍躺平且不弹助手；6.2s 后 `beh2-wake.png` 恢复 normal；位置始终 `2160,200` |
| 叫它 大肥鱼 / 鲸鲸 | 右键菜单（菜单 280×526，18 项）同一命令打开并点第 7 / 第 8 项 | `pet.behavior.fatCount` 0→1、`jingCount` 0→1；`beh-jing.png` 可见星星眼与气泡（气泡顶部被屏幕裁边）；计数后已 `--clear` 重置，再测问候 |
| 触摸分区 | `dataB` intimacy=50 重启；头 y=100 / 身体 y=203 / 腿 y=350 | 55(+5) / 65(+10) / 65(+0，落在 63% 普通分支)；+10/-5 腿部分支由 56 断言 harness 覆盖 |
| 启动问候 | 分别构造 first / reunited / cold（前日 fat≥3）/ warm（前日 jing≥3）后重启并 1.4–2.8s 内截图 | `greet-first.png`「你好……我是鲸鲸，请多关照。」；`greet-reunited.png`「你回来啦！…才没想你。」；`greet-cold.png`「…哼，今天不想理你。」；`greet-warm.png`「你来了～鲸鲸很开心。」；`firstSeenMs/lastSeenMs/greetDate` 落库为 2026-12-23（`greet-montage.png` 为旧聚合图，first 以 `greet-first.png` 为准） |
| 10 分钟闲置漂移 | 设 `lastInteractMs=now-11min` 重启 | 桌宠从 home `2160,200` 跳到右上角 `2218,18`（`drift-corner.png`）；点击后回 `2160,200`（`drift-restored.png`）；DB settings 坐标保持 2160/200 |
| 切皮肤台词 | 右键菜单 → 皮肤子菜单 → 第 3 项 sakura | DB `skin=sakura`；`skin-switch-sakura.png` 粉发皮肤 + 气泡「这套怎么样？」 |
| 打工 / 睡觉轻量数值 | `PetBehaviorTest` 56 断言（`WorkRoll` 50%、`SleepEnergyPerTick=4`、30s tick）；宿主 tick 接入为 10s/30s 累计 | 纯逻辑 PASS；本轮未做 10 分钟真实挂机数值触发 |

## 8. 运行安全与清理

- 正式数据 `%LOCALAPPDATA%\StudyMoonV9` 未写入、未覆盖；隔离数据只在 `_verify\dataB`。
- `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 启动前后均无 `StudyMoon` 值（`runHasStudyMoon=False`）；`dataB autoStart=false`。
- 验证结束后已结束测试进程；`dataB` 皮肤/位置重置为 `original / 2160,200 / scale=1.15 / passThrough=false`，并清理 `pet.behavior` 测试残留。

## 9. 打包校验（结构）

- `StudyMoon_V11.10.0_win-x64\`：`StudyMoon.exe`（最终 exe 同 hash）+ 4 个运行时 DLL + `x64\SQLite.Interop.dll` + `README.md` / `SECURITY.md` / `SKINS.md` / `THIRD_PARTY_NOTICES.md` / `WHALE_FEATURE_MATRIX.md` / `SKIN_MANIFEST_V1110.md` / `VERIFY_V11100.md` + 4 份 LICENSE + `SHA256SUMS.txt`（逐文件校验，排除自身）。
- `StudyMoon_V11.10.0_hotfix\`：`StudyMoon.exe` + `apply-update.ps1/.cmd`（路径指向 V11.10.0）+ `README.txt` + 许可/说明文档。
- `StudyMoon_V11.10.0_source.zip`：`source/`（host / resources / services / web / 文档与许可；不含 `node_modules`、`_verify`、`_handoff`、`_research`）。
- 三个 zip 的最终 SHA256 与大小见 `E:\StudyMoon\安装包\StudyMoon_V11.10.0_SHA256SUMS.txt` 与 `StudyMoon_V11.10.0_发布说明.txt`。