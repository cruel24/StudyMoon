# StudyMoon V12.0.0 验证记录

日期：2026-12-23
环境：Windows 11 / 2560×1600 @150% / .NET Framework 4.x + Roslyn csc / WebView2
隔离方式：`STUDYMOON_DEBUG=1` + 独立 `STUDYMOON_DATA_DIR`（`_verify\dataV12*` / `dataFinal*` / `dataUI`）。未改动正式 `%LOCALAPPDATA%\StudyMoonV9`，未写入 HKCU Run `StudyMoon`。

> 重要说明：用户在本轮后段明确要求「剩下的不用测试了直接发给我，打包成品」。因此部分优化后实测 / 回归项**未测或跳过**，下文如实区分「已实测」「仅冒烟」「未测/跳过」，未测项不冒充已验证。exe 与三个压缩包的 SHA256 / 大小见包内 `SHA256SUMS.txt` 与根目录 `StudyMoon_V12.0.0_SHA256SUMS.txt`。

## 1. 本版改动范围（相对 V11.11.0）

### 1.1 大文件导入提速
- 前端上传：`store.js` 4MB 切片 + FileReader 异步 base64（不再整文件 `arrayBuffer`）。
- 宿主落盘：`Documents.cs` 1MB FileStream 缓冲，取消逐片 `Flush`，`UploadFinish` 统一释放；`pdfCache.js` 读取分片 2MB→4MB。
- 解析：进度 80ms 节流；学科审计复用同次结果；每 80 块让出主线程；大纲 / 整理清单首屏 120 项渐进加载（`DocumentStudio.vue`，按钮 + 大纲滚动近底加载）；`hasNote` 改为 `activeNoteIds` Set O(1)。
- 扫描 PDF 并发：`docParser.js` `parsePdfDocument` 两阶段，扫描页最多 3 并发 worker；宿主 `ocrAsset` 移入 `Task.Run` 后台队列。

### 1.2 扫描版 PDF OCR（PaddleOCR V6 高精度）
- 宿主引入 **PaddleOCRSharp 6.2.0**（Apache-2.0，https://github.com/raoyutian/PaddleOCRSharp）、**Paddle.Runtime.win_x64 3.3.0.1**（`paddle_inference.dll` 3.3.0.0）、**Newtonsoft.Json 13.0.3**；原生运行时与模型全部随完整版分发。
- 模型优先 **PP-OCRv6_medium**（`inference\PP-OCRv6_medium_det_infer` / `PP-OCRv6_medium_rec_infer`，官方 PaddleOCR 3.7+ / PP-OCRv6）；库自带 PP-OCRv6_small 与 PP-OCRv4 mobile 作为逐级回退；方向分类器 `ch_ppocr_mobile_v2.0_cls_infer` + `ppocr_keys.txt`。
- `PaddleOcr.cs`：MKLDNN、`max_side_len=1280`、`rec_img_h=48`；保留 `OcrTable.FindOptionGroups` 与 `FormulaOcr.RecognizeOptionFormulas` / `FindBlocks` 的公式/LaTeX 链路，按 `RecognitionPolicy.GlobalFormula/NormalizeLatex` 执行，公式环节异常不影响文本结果。
- 前端 `ocrScannedPage`：PDF fast 首轮本地 OCR；若 `selectedSource=paddle` 且正文 ≥30 字，直接采用，不再重复跑对比度/完整链路；文字过少/空结果时再逐级回退；最终兜底 Windows OCR fast。
- **DeepSeek 配合**：`correctOcrPagesWithAi` 在 OCR 后、切题前按 1–3 页 / ≤2600 字分批调用 `aiTaskAsync`（`task:'parse'`，透传 `mode/modelKey`），纠错并把公式统一为 `$...$` / `$$...$$`、保留题号；离线/失败/超时/取消/空返回/结果不足原文 40% 一律回退原文，不阻塞导入；同时强化 `AI_PARSE_SYSTEM_PROMPT` 的 OCR 纠错与 LaTeX 输出约束。
- **OCR 链路边界（不改默认优先级）**：本地 PP-OCRv6 仅在资料库扫描 PDF 批量 fast 链路生效；截图 / Alt+Q 摘录 / 拍照文档走 `ReadBitmapExLayout(fast=false)`，仍是 Windows OCR 多版本 + 外部 OCR 对照（`ExternalOcrPriority` 时 ×1.12 加权择优），未接入本地 v6；外部 8767 OCR 服务为 RapidOCR PP-OCRv4 ONNX / 旧版 PaddleOCR。是否将 PP-OCRv6 扩展到截图/拍照完整链路列为**待用户确认项**，本版未改默认行为。

### 1.3 解题模式原题照片默认收起
- `DocumentStudio.vue`：照片文档原图、PDF 原题截图/题块截图默认 `practiceImageOpen=false`，切题/切模式重置；按钮 `data-testid="doc-practice-image-toggle"`，文案「展开原题照片 / 展开原题截图」；展开时才调用 `ensureBlockImage` 截图（折叠态不再预裁），展开后可点击放大；灯箱标题按文档类型显示「原题照片 / 原题截图」；CSS `.photo-origin` 最大高度 360px。

### 1.4 PDF 扫描图渲染修复（本轮追加）
- 根因：pdfjs-dist 6.5 对 CCITT/JBIG2 扫描图使用 WASM 解码，原构建未提供 `wasm\` 资源，导致真实《大物题库上_波动光学_仅题目.pdf》第 2–31 页只渲染出矢量页眉/页脚、正文空白，OCR 只能识别到页眉。
- 修复：复制 `pdfjs-dist\wasm\*` 到 `public\wasm`；`pdfCache.js` 的 `getDocument` 设置 `wasmUrl` 与 `useWorkerFetch: true`。
- 实测（最终 dist，隔离实例）：真实 PDF 31 页、第 2 页扫描图完整渲染为 1800px 正文图（PNG 约 959 KB，人工查看内容为「波动光学」选择题 1–7 及插图，正确）；第 3 页同为约 909 KB 完整扫描页。

### 1.5 设置 → 模型内核与任务模型对齐（本轮追加）
- `SettingsModal.vue`：总览标题「模型内核总览（V12.0.0）」、说明与 ROADMAP 对齐 V12.0.0（鲸鱼娘桌宠/皮肤/零食与行为模型、图文联合分析、图文一致性校验与重试、长文分段、多题隔离、性能优化、PP-OCRv6 fast 链路 + DeepSeek 纠错/LaTeX、解题原图默认收起）；删除两条已交付的陈旧「后续」占位；「关于 V11」→「关于 V12」；任务模型响应式对象补齐 `parse` 槽位；识别设置卡片新增「OCR 链路边界」说明。
- `AiBridge.cs` 注释补充 `parse` 槽位；`App.cs` / `LocalEngineGateway.cs` 的模型中心陈旧版本串统一到 V12.0.0。
- 任务槽位 6 个：`chat` / `solve` / `parse` / `organize` / `vision`（需支持图片）/ `tag`；`hasVisionModel` 兼容嵌套/扁平 `taskModels`；`aiStudy.js` 分段总结、图文一致性重试、多题隔离链路核对一致，未改架构。

### 1.6 构建产物
- 前端：`npm run build` 通过，主包 `assets/index-lFkaWlyK.js` 2,180.88 kB（gzip 726.10 kB），`assets/pdf-C5rpLIzN.js` 491.54 kB，CSS `assets/style-DDjJ98D5.css` 470.18 kB（gzip 75.92 kB）；`dist\wasm` 含 jbig2/openjpeg/qcms 等。
- 宿主：`Build.ps1 -OutDir E:\StudyMoon\project\V12.0.0\dist` → **BUILD OK**，`StudyMoon_v9.exe` **40,988,160 B**（FileVersion 12.0.0.0）；1 条既有 warning CS0649（`PetWindow.lastUsage` 未赋值），0 error。
- dist 共 53 个文件、538.9 MB；`inference` 含 PP-OCRv6_medium det/rec、PP-OCRv6_small det/rec、PP-OCRv4 mobile det/rec、cls、`ppocr_keys.txt`；Paddle 原生 DLL 齐全（paddle_inference.dll 93.85 MB 等）。

## 2. 已完成的验证（如实记录）

| 项 | 构建 / 数据 | 结果 |
|---|---|---|
| 大 PDF 导入 + 界面（候选 distV12ocr） | `big_pdf_120p_20mb.pdf` 21.15 MB / 120 页 / 400 块 | upload 2.02s / parse 3.00s / total **5.03s**；399 题、1 知识点；大纲首屏 `.ol-item`=120，点击加载更多 120→240，滚动近底 120→240；筛选切换 limit 重置 120；整理列表首屏 120 行 |
| 刷题默认收起（候选 distV12ocr） | 同上 PDF | 默认按钮「展开原题截图」、`aria-expanded=false`、无可见题图；点击展开 100.7 ms 图片出现（1082px）、可开灯箱；切题重置收起；连续 30 题切换 **30/30 均收起**，avg 12.1ms / p50 10.8ms / p95 23.6ms / max 24.3ms；阅读↔刷题 8 轮 avg 85.9ms |
| 整理列表 / 大纲分页（候选 distV12ocr） | 同上 | 整理 `.org-row`=120；分页文案「已显示 120 / 400 · 加载更多」；筛选重置正确 |
| 大 DOCX（候选 / 基线） | `big_docx_900q_b.docx` 900 题 / 1300 块 | 解析 1.46s、长任务峰值 581ms（旧基线 11.87s） |
| PaddleOCR 引擎冒烟（最终依赖） | 临时 harness，随后已删 | PaddleOCRSharp 6.2.0 横幅；PP-OCRv6_medium 与 PP-OCRv6_small 均 `ENGINE OK`；合成中文+数学题图识别 2 文本块，`1. 已知函数 f(x)=sin x，求 f(π/6) 的值。`、`A. 1/2 B. √3/2 C. 1 D. 0` 正确 |
| 真实扫描页渲染（最终 dist） | 真实 31 页光学 PDF，隔离 `dataFinal3` | 修复 pdf.js WASM 后第 2/3 页完整正文图生成（959 KB / 909 KB），人工查看内容正确；文档识别为「共 31 页扫描页，开始并行 OCR（3 页并发）」 |
| SFC 编译检查 | SettingsModal / ChangelogModal / QuickAsk / AiPanel | 0 error / 0 warning |
| `summary_regression.test.mjs` | 纯函数回归 | **16 PASS / 0 FAIL / 0 SKIP** |
| `canvas-regression.mjs` | 前端画布回归 | passed |
| 进程与数据隔离 | 所有隔离实例 | 测试用 V12 StudyMoon 进程已结束；正式数据目录 mtime 未变 |

## 3. 未测 / 跳过项（用户要求直接打包）

- **真实 31 页光学 PDF 完整 OCR / 切题结果**：未测。停止测试时处于「3 页并发 OCR 初始阶段（2%）」，未等到完成，因此最终完成耗时、题数、OCR 文本质量、公式 LaTeX 输出均**无实测结论**；仅确认扫描页渲染已修复、本地 v6 引擎可加载。
- **6 页扫描 PDF 优化后复测**：未测（旧 Windows OCR 链路基线 44.2s）。
- **DeepSeek 实网纠错 / LaTeX 效果**：未测（隔离目录离线；无真实外部模型调用记录）；已做代码路径检查与失败回退。
- **外部公式引擎 / OcrTable 公式实网**：未测；仅保留代码链路与编译通过。
- **最终构建上的大纲/刷题/切题 UI 复测**：未做。候选 distV12ocr 实测通过；最终版新增「展开时才截图」与灯箱标题按类型显示，仅通过前端构建，未再真机点测。
- **PetBehaviorTest_v1111 / PetV1111Test / whale_sheet**：未复测（跳过）；沿用 V11.11.0 基线 56/56、22/22、pass=151 fail=0。
- **13 皮肤逐张目检 / 逐皮肤吃动画 / 多图真机 AI 输出核对 / 低配机吞吐**：未做。
- **真实照片文档（kind=image）导入与刷题照片收起**：未真机导入复测（与 PDF 同一折叠组件；PDF 截图路径已实测）。

## 4. 运行安全与清理
- 正式数据 `%LOCALAPPDATA%\StudyMoonV9` 未写入、未覆盖；所有测试使用 `_verify\data*` 隔离目录。
- 测试结束已停止 V12 隔离 StudyMoon / WebView2 进程；未触碰用户正式 StudyMoon 进程。
- HKCU `Software\Microsoft\Windows\CurrentVersion\Run` 未写入 `StudyMoon`。

## 5. 打包结构校验
- `StudyMoon_V12.0.0_win-x64\`：`StudyMoon.exe` + 全部运行 DLL（WebView2 / SQLite / Paddle 原生运行时）+ `inference\` + README.md / SECURITY.md / SKINS.md / THIRD_PARTY_NOTICES.md / WHALE_FEATURE_MATRIX.md / SKIN_MANIFEST_V1200.md / VERIFY_V1200.md + 8 份 LICENSE + 内部 `SHA256SUMS.txt`（逐文件，排除自身）。
- `StudyMoon_V12.0.0_hotfix\`：`StudyMoon.exe` + `apply-update.ps1/.cmd` + `README.txt` + 文档/许可；仅替换 exe，目标需已含 V12.0.0 OCR 运行时与模型。
- `StudyMoon_V12.0.0_source.zip`：顶层 `source/`，不含 `node_modules` / `dist` / `_verify` / `_deps` / `inference` / 二进制模型。
- 三个 zip 最终 SHA256 与大小见 `StudyMoon_V12.0.0_SHA256SUMS.txt` 与 `StudyMoon_V12.0.0_发布说明.txt`。