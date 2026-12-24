# StudyMoon V12.1.0 验证记录

日期：2026-12-23
环境：Windows 11 / .NET Framework 4.x + Roslyn csc / WebView2
基线：V12.0.0（`E:\StudyMoon\project\V12.0.0` 未改动）；本版工作副本 `E:\StudyMoon\project\V12.1.0`。
隔离方式：未启动正式数据；OCR 冒烟通过独立 harness 直接加载 `dist\StudyMoon_v9.exe` 并以 `RecognitionPolicy.Load(null)` 默认策略执行；正式数据 `%LOCALAPPDATA%\StudyMoonV9` 未写入。

> 说明：本轮按用户「最小回归（不用全量）」要求执行，已完成项与未测项如下如实标注；完整 V12.0.0 性能与 UI 验证见 `VERIFY_V1200.md`（历史参考，不代表 V12.1.0 重新实测）。

## 1. 本版改动（相对 V12.0.0）

### 1.1 本地 PP-OCRv6 升级为全入口主引擎
- `PaddleOcr.cs`：新增 `TryRead(Bitmap, preferSpread)` 重载，供完整质量链路直接传入已加载位图；模型解析链保持 PP-OCRv6 medium 高精度 → PP-OCRv6 small → PP-OCRv4 server → PP-OCRv4 mobile（当前包内无 v4 server，实际回退到 v4 mobile），方向分类器 `ch_ppocr_mobile_v2.0_cls_infer`。返回结果补充 `Boxes` 与 `SelectedEngine`。
- `Ocr.cs` `ReadBitmapExLayout(fast=false)`：入口先跑 `PaddleOcr.TryRead(src, preferSpread)`；结果非空且乱码率 ≤0.30 时直接作为 `PassResult{paddle=true, source="paddle"}` 采用，**跳过 Windows OCR 多版本循环**；仅 v6 失败 / 空 / 乱码率 >0.30 时才走原有 Windows OCR 多版本、增强与重试兜底。`ReadFileAutoLayout`、截图、Alt+Q、拍照文档、PDF 单页、`ocrAsset` 非 fast 入口均经此链路。
- fast 链路（`ReadFileFastLayout`，资料库扫描 PDF 批量）保持 V12.0.0 的 PP-OCRv6 优先逻辑。
- `ReadBitmapExLayout` 输出 `SelectedSource=paddle`、`SelectedEngine=PP-OCRv6 medium 高精度`、`Chain=[paddleocr]`；模型链路 `Fusion.primaryEngine/paddleUsed` 与 `info` 同步标注本地 PP-OCRv6 主识别。

### 1.2 外部 OCR 降为对照 / 兜底
- `RecognitionPolicy.cs`：`ExternalOcrPriority` 默认值 `true → false`；读取设置时 `externalOcrPriority` 缺省为 `false`。三档矩阵 OCR / 结果对照描述改为「本地 PP-OCRv6 为主引擎，异常回退 Windows OCR，外部 OCR 对照/兜底」。
- `Ocr.cs`：外部 OCR 调用条件收紧：
  - 本地 PP-OCRv6 正常时：仅 `forceExternal`（用户点击「外部增强重识别」）或用户显式开启「外部 OCR 对照」（均衡/高精度）时调用；默认不调用。
  - 本地 PP-OCRv6 失败/空/乱码回退 Windows OCR 时：保留低质量、高精度档、高优先级或手动触发的外部 OCR 兜底。
  - 外部 OCR 结果仍写入 `alternatives` 作为可切换对照候选；本地 PP-OCRv6 正常且非 `forceExternal` 时，即使外部候选分数更高也不会抢占主结果。
- `CaptureWindow.vue`：新增「本地 PP-OCRv6 主识别 · PP-OCRv6 medium 高精度」徽标与「外部 OCR 已对照」提示；`variantLabel` 支持 `paddleocr`；对照切换保留 `paddle` 来源。

### 1.3 设置 / 文案 / 版本号
- `SettingsModal.vue`：模型内核总览标题/说明更新为 V12.1.0；`rec-priority-chip` 改为「OCR 主引擎：本地 PP-OCRv6 · 外部 OCR：按需兜底（默认）/ 对照开启」；开关改名「外部 OCR 对照（默认关闭）」并重写说明；三档模式描述、识别边界说明、保存提示、关于页签、公告与 ROADMAP 同步；`recExternalOcrPriority` 默认 `false`，载入与保存默认值统一为 `=== true`；填入外部模板不再强制开启优先。
- `mock.js`：三档矩阵 OCR/结果对照行、`externalOcrPriority`（默认 false）、模型中心 M1 状态同步。
- `ChangelogModal.vue`：更新公告改为 V12.1.0 四项：全入口 PP-OCRv6、外部 OCR 降级、三档/设置同步、V12.0 能力保留。
- `App.cs`：模型中心版本 `V12.1.0`，M1 状态/模式/备注更新为本地 PP-OCRv6 全入口主引擎，`OcrPayload` 新增 `selectedEngine`；`LocalEngineGateway.cs`、`AssemblyInfo.cs`、`Build.ps1`、`build.rsp`、`AiPanel.vue`、`OnboardingWizard.vue`、`index.html`、`stages.js`、`package.json` / `package-lock.json` 根包版本统一 V12.1.0 / 12.1.0.0。

## 2. 构建结果（最终）

| 项 | 结果 |
|---|---|
| 前端 `npm run build` | 通过；`index-DjCqEDB7.js` 2,183.14 kB（gzip 726.84 kB），`pdf-C5rpLIzN.js` 491.54 kB，`style-DBAg5n_2.css` 470.18 kB（gzip 75.92 kB）；日志 `_verify\web_build_v1210.log` |
| 宿主 `Build.ps1 -OutDir E:\StudyMoon\project\V12.1.0\dist` | **BUILD OK**，`StudyMoon_v9.exe` 40,991,232 B（FileVersion 12.1.0.0）；仅 1 条既有 warning CS0649（`PetWindow.lastUsage` 未赋值），0 error；日志 `_verify\build_v1210.log` |
| 版本号 | 前端 12.1.0 / 宿主 12.1.0.0 / 模型中心 V12.1.0 |

## 3. 最小回归结果

### 3.1 OCR 冒烟（最终 dist，真实扫描页图片）

测试 harness：`_verify\tools\OcrSmokeV1210.cs` 编译为临时 exe 置于 `dist` 运行（已删除）；输入为真实《大学物理习题集一波动光学》扫描页 PNG（实际正文页图）。日志 `_verify\ocr_smoke_v1210.log`。

| 入口链路 | 结果 | 引擎 | 文本 |
|---|---|---|---|
| 完整质量链路 `ReadFileAutoLayout(path, false, false, false, false)`（覆盖截图 / 拍照 / Alt+Q / 普通 ocrAsset） | ok=True，passes=1，`chain=[paddleocr]`（未走 Windows OCR） | `selectedSource=paddle`，`selectedEngine=PP-OCRv6 medium 高精度` | 93 字（大学物理习题集一波动光学 / 选择题 1 / 题干完整可读） |
| 完整质量链路 PDF 跨页 `ReadFileAutoLayout(..., preferSpread=true, ...)` | ok=True，passes=1，`chain=[paddleocr]` | `selectedSource=paddle`，`selectedEngine=PP-OCRv6 medium 高精度` | 93 字 |
| PDF 扫描页 fast `ReadFileFastLayout(path, true, false)` | ok=True，passes=1，`chain=[paddleocr]` | `selectedSource=paddle`，`selectedEngine=PP-OCRv6 medium 高精度` | 93 字 |

补充：`PaddleStatus` 在调用前为未初始化（懒加载）；调用后日志输出 PaddleOCRSharp Free Community Edition 6.2.0 横幅，三次识别复用同一引擎实例，证明 medium 模型加载成功且完整链路确实以 v6 为唯一主识别引擎。

### 3.2 自动化 / 宿主编译
- `summary_regression.test.mjs`：**PASS=16 FAIL=0 SKIP=0**。
- 宿主编译：BUILD OK（见上）。

### 3.3 设置默认值 / 文案静态核对
- `RecognitionPolicy.ExternalOcrPriority` 默认 `false`；`FromSettings` 缺省 `false`。
- `SettingsModal.vue` `recExternalOcrPriority` 初始 `false`，载入/刷新/外部模板均不再默认置 `true`；`rec-priority-chip`、开关说明、保存提示统一为本地 PP-OCRv6 主引擎 + 外部 OCR 对照/兜底。
- `mock.js` `externalOcrPriority` 缺省 `false`，矩阵与模型中心 M1 已同步。

## 4. 未测 / 跳过项（本轮仅最小回归）

- 未做真实 UI 真机点测（设置页保存后 `rec-priority-chip` 实际渲染、截图窗口徽标与对照切换）——仅完成前端构建与源码核对。
- 未做外部 OCR 实网对照/兜底调用与切换测试（无外部服务/隔离离线）；仅按代码路径核对（默认不调用，forceExternal 与显式对照开启才调用，且不抢占 v6 主结果）。
- 未复测真实 31 页光学 PDF 完整 OCR 耗时/切题质量、6 页扫描 PDF 复测、DeepSeek 实网纠错/LaTeX。
- 未复测桌宠行为（PetBehaviorTest / PetV1111Test / whale_sheet）、13 皮肤目检、低配性能采样、大文件导入复测。
- V12.0.0 记录中的候选性能数据（21MB PDF 5.03s、900 题 DOCX 1.46s、刷题默认收起 30/30 等）沿用为历史参考，未在 V12.1.0 重新执行。

## 5. 数据与进程安全
- 正式数据 `%LOCALAPPDATA%\StudyMoonV9` 未写入（文件时间保持 20:39）。
- 未启动正式 StudyMoon；OCR 冒烟 harness 进程已退出；未发现残留 V12 测试 WebView2 / node 进程。
- HKCU Run 无 `StudyMoon`；未修改 `E:\StudyMoon\project\V12.0.0` 与 V11.11.0 历史目录。

## 6. 打包结构（由 `pack_v1210.ps1` 生成）
- `StudyMoon_V12.1.0_win-x64\`：`StudyMoon.exe` + 全部运行时 DLL（WebView2 / SQLite / Paddle 3.3.0.1）+ `inference\` 模型 + README.md / SECURITY.md / SKINS.md / THIRD_PARTY_NOTICES.md / WHALE_FEATURE_MATRIX.md / SKIN_MANIFEST_V1210.md / VERIFY_V1210.md + 8 份 LICENSE + 内部 `SHA256SUMS.txt`。
- `StudyMoon_V12.1.0_hotfix\`：`StudyMoon.exe` + `apply-update.ps1/.cmd` + `README.txt` + 文档/许可；仅替换 exe。
- `StudyMoon_V12.1.0_source.zip`：顶层 `source/`，排除 `node_modules` / `dist` / `_verify` / `_deps` / `inference` / 模型二进制。
- 哈希与大小见根目录 `StudyMoon_V12.1.0_SHA256SUMS.txt` 与 `StudyMoon_V12.1.0_发布说明.txt`。