# StudyMoon V12.1.0 · Windows x64

退出托盘里的旧版星月，完整解压本目录（推荐放到 `E:\StudyMoon\安装包\StudyMoon_V12.1.0_win-x64`），启动 `StudyMoon.exe`。必须保留全部 DLL、`x64` 文件夹、`inference` 模型目录与许可 / 说明文档。本版沿用 `%LOCALAPPDATA%\StudyMoonV9` 的本机资料，升级不会清空笔记、错题与设置；建议升级前先从托盘菜单做一次备份。

## V12.1.0 更新亮点（相对 V12.0.0）

### 1. 本地 PP-OCRv6 升级为全入口主引擎

- **所有 OCR 入口统一先跑本地 PP-OCRv6**：资料库扫描 PDF 批量 fast 链路、截图、Alt+Q 摘录、拍照文档、PDF 单页、完整质量链路均先调用 `PaddleOcr.TryRead`（PP-OCRv6 medium 高精度 → 库自带 v6 small → v4 server → v4 mobile 兼容回退）。
- **单遍正常即直接采用**：完整质量链路（`ReadBitmapExLayout(fast=false)`）先跑 PP-OCRv6 单遍；结果非空且乱码率正常（≤0.30）即直接采用，不再重复跑 Windows OCR 多版本变体；只有 v6 失败 / 空 / 乱码率超阈值时才回退 Windows OCR 多版本对照。
- **后台串行 + 前台并发**：宿主 Paddle 引擎串行推理（MKLDNN、`max_side_len=1280`），前端扫描页 3 并发；保留 OcrTable / FormulaOcr 的选项公式与公式块 LaTeX 链路。
- **PDF 扫描图兼容修复延续**：随包 pdf.js 6.5 WASM 解码模块（`wasm\` 下 jbig2 / openjpeg / qcms 等），修复 CCITT/JBIG2 老题库扫描页正文空白问题。

### 2. 外部 OCR 降为对照 / 兜底

- **不再优先**：`ExternalOcrPriority` 默认改为 `false`；配置了外部 OCR 也不会抢占本地 PP-OCRv6 主结果。均衡 / 高精度仅在本地 PP-OCRv6 异常、高精度低质量兜底、用户手动点「外部增强重识别」，或用户显式开启「外部 OCR 对照」时调用外部 OCR。
- **保留对照候选**：外部 OCR 调用后结果仍与本地 PP-OCRv6 / Windows OCR 兜底一起保留在「识别结果对照」中，可一键切换，不覆盖主结果；轻量 / 均衡 / 高精度三档均以本地 PP-OCRv6 为主引擎。
- **外部 8767 服务边界**：外部服务为 RapidOCR PP-OCRv4 ONNX / 旧版 PaddleOCR，代际早于本地 PP-OCRv6，仅作对照 / 兜底。

### 3. 设置 / 文案同步

- 识别设置中心：`rec-priority-chip` 显示「OCR 主引擎：本地 PP-OCRv6 · 外部 OCR：按需兜底（默认）/ 对照开启」；开关改名为「外部 OCR 对照（默认关闭）」；保存提示显示「已保存：模式 · 本地 PP-OCRv6 为主引擎 · 外部 OCR 按需兜底/对照开启」。
- 模型内核总览更新为 V12.1.0，M1 状态改为本地 PP-OCRv6 全入口主引擎；三档模式矩阵、更新公告、mock 预览网关、`RecognitionPolicy` 默认值同步为「本地 PP-OCRv6 为主，外部 OCR 为对照/兜底」。

### 4. V12.0.0 已交付能力全部保留

- **大文件导入提速**：4MB 切片异步上传、宿主 1MB FileStream 缓冲落盘、PDF 分片 4MB、解析进度节流 / 学科审计复用 / 主线程让出、大纲与整理清单首屏 120 项渐进加载、笔记状态 O(1)。
- **扫描 PDF 纠错与公式化**：已链接的 DeepSeek 等外部文本模型在 OCR 后分批纠错并统一公式为 `$...$` / `$$...$$`；离线 / 失败严格回退原文。本地 OCR 模型与运行时（PaddleOCRSharp 6.2.0、Paddle.Runtime.win_x64 3.3.0.1、PP-OCRv6_medium/small、PP-OCRv4 mobile、方向分类器、`ppocr_keys.txt`）随完整版分发。
- **解题模式原题照片默认收起**：照片原图 / PDF 原题截图默认收起，保留展开按钮、点击放大与按需懒截图，切题重置。
- **桌宠与学习工作台**：13 套真实皮肤、帧序列动画、分层窗口、提问浮窗四态、总结图文核对等能力不变。

## 版本号与构建

- 版本号全链路 V12.1.0：`package.json` / `package-lock.json` 根包 `12.1.0`、`index.html`、`stages.js` `APP_VERSION`、设置 / 更新日志 / 引导 / 助手面板展示文案；宿主 `AssemblyInfo.cs`（`AssemblyVersion` / `AssemblyFileVersion` `12.1.0.0`、`AssemblyInformationalVersion` `V12.1.0`）；托盘标题 `星月陪学 · V12.1.0`。`app.manifest` 的 `assemblyIdentity version` 保持 `11.0.0.0`（沿用打包口径）。
- 前端 `vite build` 通过：主包 `index-DjCqEDB7.js` 2,183.14 kB（gzip 726.84 kB），CSS `style-DBAg5n_2.css` 470.18 kB（gzip 75.92 kB），pdf 分块 `pdf-C5rpLIzN.js` 491.54 kB。
- 宿主编译通过：最终 `dist\StudyMoon_v9.exe` **40,991,232 B**（版本 12.1.0.0）；仅 1 条既有 warning CS0649（`PetWindow.lastUsage` 未赋值），0 error。
- 包内 `StudyMoon.exe` 与各压缩包 SHA256 见包内 `SHA256SUMS.txt` / 根目录 `StudyMoon_V12.1.0_SHA256SUMS.txt`（.NET SHA256，排除自身）。

## 验证摘要

- **OCR 冒烟（最终构建）**：真实扫描页图片分别走「完整质量链路（截图 / 拍照 / Alt+Q）」「完整质量链路 PDF 跨页」「PDF 扫描页 fast 链路」，三次均 `selectedSource=paddle`、`selectedEngine=PP-OCRv6 medium 高精度`、`chain=[paddleocr]`，未触发 Windows OCR 多版本；识别文本 93 字（含标题、题号与题干）。
- **回归**：`summary_regression.test.mjs` 16 PASS / 0 FAIL / 0 SKIP；宿主编译 BUILD OK；设置 / 公告 / 模型内核文案与默认值检查通过。
- **未测 / 跳过**：本轮按要求只做最小回归，未复跑真实 31 页光学 PDF 完整 OCR 耗时 / 切题质量、6 页扫描 PDF 复测、DeepSeek 实网纠错/LaTeX、外部 OCR 实网对照切换与 13 皮肤目检；详见 `VERIFY_V1210.md`。V12.0.0 已记录的候选构建性能数据继续保留作参考（大 PDF 5.03s、900 题 DOCX 1.46s、刷题默认收起 30/30）。
- **隔离**：正式数据 `%LOCALAPPDATA%\StudyMoonV9` 未写入，HKCU Run 无 `StudyMoon`；测试残留进程已清理。

## 已知限制与注意事项

- jyn / jyn-foxtail 为 DeepSeek 鲸鱼娘非官方同人二创，仅限个人非商业使用；相关许可原文随包分发。
- OCR 模型与 Paddle 原生运行时随完整版分发，体积较大；热补丁仅替换 `StudyMoon.exe`，不更换运行时 DLL 与 `inference\` 模型，需在已安装 V12.1.0（或已含同版本 OCR 运行时）的完整版目录上使用。
- 天气依赖 wttr.in 公开接口，网络波动时返回「天气获取失败」；GPU 温度仅在存在 `nvidia-smi` 的 NVIDIA 显卡上可读。
- 鼠标穿透后无法再右键桌宠，请用托盘菜单勾选「鼠标穿透」解除；开机自启只写当前用户注册表，不改系统级服务。