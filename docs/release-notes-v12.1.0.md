## 下载说明

| 附件 | 大小 | 说明 |
|---|---|---|
| `StudyMoon_V12.1.0_win-x64.zip` | 291.8 MB | Windows x64 完整可运行发布包：`StudyMoon.exe` + 全部运行时 DLL（WebView2 / SQLite / Paddle 3.3.0.1）+ `inference\` 本地 OCR 模型 + 许可与说明文档。完整解压后双击 `StudyMoon.exe` 即可使用。 |
| `StudyMoon_V12.1.0_hotfix.zip` | 40.6 MB | 免重装热补丁：仅替换 `StudyMoon.exe`，需在已安装含同版本 OCR 运行时的 V12.1.0 完整版目录上使用。 |
| `StudyMoon_V12.1.0_source.zip` | 44.8 MB | V12.1.0 源码包（不含 `node_modules` / `dist` / `inference` 模型二进制）。 |
| `StudyMoon_V12.1.0_SHA256SUMS.txt` | 292 B | 三个压缩包的 SHA256 校验清单。 |
| `StudyMoon_V12.1.0_release-notes.txt` | 2.9 KB | V12.1.0 发布与真机验证说明原文。 |

**SHA256**

```text
941c9d06ab17aa2928de60529c7505f264947ec7816116bacb35afa674790016  StudyMoon_V12.1.0_win-x64.zip
9063022a065f64365fab910771d8965f6ec676c4a096476779f1503488843bff  StudyMoon_V12.1.0_hotfix.zip
3cc956a1a6c39c16fc81bab3cf0bcd2a6c9229e170d618bfd3aa718065a19d86  StudyMoon_V12.1.0_source.zip
64dfc3df760b118cdee6a76405bbb8aa80eb7bfe8266a8884658bc7af8479998  StudyMoon.exe（V12.1.0，40,991,232 B）
```

---

# StudyMoon V12.1.0 · 星月学习工作台（Windows x64）

发布日期：2026-12-23

V12.1.0 的核心变化：**本地 PP-OCRv6 升级为全入口主引擎，外部 OCR 降为对照 / 兜底**。

## 快速开始

1. 将整个 `StudyMoon_V12.1.0_win-x64` 文件夹解压到任意位置（不要只单独复制 `StudyMoon.exe`，其余 DLL、`x64` 文件夹与 `inference` 模型目录必须与它同级）。
2. 关闭正在运行的旧版 StudyMoon，双击本目录的 `StudyMoon.exe` 启动。
3. 本版沿用 `%LOCALAPPDATA%\StudyMoonV9` 的本机资料，升级不会清空笔记、错题与设置；建议升级前先从托盘菜单做一次备份。

## 系统要求

- Windows 10 1809+ / Windows 11，64 位（x64）
- Microsoft Edge WebView2 Runtime（Windows 11 与多数新版 Windows 10 已自带）
- 完整版包内含 Paddle 运行时与 `inference\` 模型，占用约 539 MB 磁盘空间

## 从旧版本升级

- 关闭正在运行的旧版本，使用完整包直接启动即可，数据目录保持一致，无需手工迁移。
- 也可使用热补丁包：仅替换 `StudyMoon.exe`，不更换运行时 DLL 与 `inference\` 模型，适用于已安装 V12.1.0（或已含同版本 OCR 运行时）的完整版目录。

## V12.1.0 更新内容（相对 V12.0.0）

### 1. 本地 PP-OCRv6 升级为全入口主引擎

- **所有 OCR 入口统一先跑本地 PP-OCRv6**：资料库扫描 PDF 批量 fast 链路、截图、Alt+Q 摘录、拍照文档、PDF 单页、完整质量链路均先调用 `PaddleOcr.TryRead`（PP-OCRv6 medium 高精度 → 库自带 v6 small → v4 server → v4 mobile 兼容回退）。
- **单遍正常即直接采用**：完整质量链路（`ReadBitmapExLayout(fast=false)`）先跑 PP-OCRv6 单遍；结果非空且乱码率正常（≤0.30）即直接采用，不再重复跑 Windows OCR 多版本变体；只有 v6 失败 / 空 / 乱码率超阈值时才回退 Windows OCR 多版本对照。
- **后台串行 + 前台并发**：宿主 Paddle 引擎串行推理（MKLDNN、`max_side_len=1280`），前端扫描页 3 并发；保留 OcrTable / FormulaOcr 的选项公式与公式块 LaTeX 链路。
- **PDF 扫描图兼容修复延续**：随包 pdf.js 6.5 WASM 解码模块（`wasm\` 下 jbig2 / openjpeg / qcms 等），修复 CCITT / JBIG2 老题库扫描页正文空白问题。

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

## 最小回归结果

- **OCR 冒烟**：真实扫描页经完整质量链路（截图 / 拍照 / Alt+Q）、完整链路 PDF 跨页、PDF fast 链路三次均 `selectedSource=paddle`、`selectedEngine=PP-OCRv6 medium 高精度`、`chain=[paddleocr]`，识别 93 字正确。
- **自动化**：`summary_regression.test.mjs` 16 PASS / 0 FAIL / 0 SKIP；宿主编译 BUILD OK（1 条既有 CS0649 warning）。
- **未测 / 跳过**：本轮按要求只做最小回归，未复跑真实 31 页光学 PDF 完整 OCR 耗时 / 切题质量、6 页扫描 PDF 复测、DeepSeek 实网纠错 / LaTeX、外部 OCR 实网对照切换与 13 套皮肤目检；详见包内 `VERIFY_V1210.md`。

## 说明与注意

- 完整版包内含 Paddle 运行时 DLL 与 `inference\` 模型目录；热补丁仅替换 `StudyMoon.exe`，不更换运行时与模型。
- 天气依赖 wttr.in 公开接口，网络波动时返回「天气获取失败」；GPU 温度仅在存在 `nvidia-smi` 的 NVIDIA 显卡上可读。
- jyn / jyn-foxtail 为 DeepSeek 鲸鱼娘非官方同人二创，仅限个人非商业使用；相关许可原文随包分发。

