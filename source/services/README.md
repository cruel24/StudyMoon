# StudyMoon 外部识别引擎服务（V10.6-M）

给 StudyMoon「设置 → 模型内核 → 识别设置中心」配套的本地 Python 服务：一个进程监听 5 个端点，和 StudyMoon 的外部引擎协议兼容。**不启动它也不影响内置网关（127.0.0.1:8766）和系统 OCR 的本地识别**；启动后可获得真实开源 OCR / 版面 / 公式 / 手写 / 语义向量能力。

## 0. 应用内一键自动配置（推荐，V10.9-M 热修复）

普通用户不需要手工运行本目录脚本：在 StudyMoon「设置 → 识别设置中心 → 外部库搭配选择」点任意方案的**「一键下载并应用」**，宿主 `ServiceInstaller` 会自动完成：

1. 解包内嵌的 `source/services` 脚本到 `<数据目录>\services\app`，下载 Python 3.11.9 嵌入式运行时并初始化 pip（已有则跳过）；
2. 调用 `service_installer.py --profile <lite|balanced|formula|full>` 增量安装依赖与模型，自动在清华/阿里/PyPI、npmmirror/华为云/python.org、**ModelScope（优先，实测 1.5–3.5MB/s）/hf-mirror/HuggingFace**、gh-proxy.org/ghproxy.net/ghproxy.cfd/GitHub 之间回退并断点续传；
3. 启动 `studymoon_engine_service.py --warmup ocr[,embed,formula]` 并等待健康检查，写入 5 个引擎地址到识别设置；下次启动应用自动拉起服务。
4. 设置页提供进度条、百分比、当前阶段、已下载字节、日志与重试按钮；切换方案复用已安装组件，只补缺口。

命令行等价用法（需先有 Python 3.11+）：

```bash
cd source/services
python service_installer.py --profile balanced   # lite / balanced / formula / full
```

### 0.1 硬件专项优化（RTX 50 系 / Intel 14 代酷睿）

- 宿主 `HardwareProfile` 自动探测 Intel 混合架构 P/E 核与 NVIDIA 显卡，把 `SM_CPU_THREADS`（P 核物理核数，例如 8）、`SM_CPU_P_CORES`、`SM_CPU_E_CORES`、`SM_GPU_NAME`、`SM_GPU_CC`、`SM_NVIDIA_DRIVER`、`SM_DEVICE=auto` 注入安装器与服务；`SM_DEVICE=cpu`、`SM_GPU_TORCH=0` 或 `--no-gpu` 可强制关闭显卡加速。
- 服务在导入 numpy / torch / onnxruntime 之前固定 OpenMP/MKL/ONNX 线程数，RapidOCR 以 `intra_op_num_threads=CPU_THREADS` 运行，PyTorch 限制线程数为 P 核数；Windows 下服务进程提升为高于正常优先级，并按 `SM_CPU_P_MASK` 绑定 P 核逻辑处理器亲和性（i7-14650HX 为 `FFFF`）。
- `formula` / `full` 方案在检测到驱动 ≥570 的 NVIDIA 显卡时自动安装 CUDA 12.8 版 `torch==2.9.1+cu128` 与 `torchvision==0.24.1+cu128`（镜像：南大 → 上海交大 → PyTorch 官方；轮子直链预下载、实时 MB 进度、24 次断点续传、安装后清理 2.8GB 安装包）；安装失败自动继续 CPU 依赖安装。
- BGE / TrOCR / pix2tex 通过 `SM_DEVICE=auto` 自动使用 `cuda:0`，并校验 `torch.cuda.get_arch_list()` 是否支持当前计算能力（如 sm_120），不支持则回退 CPU；探活 `/` 的 `providers.hardware` 返回设备、CUDA 版本、P/E 核与线程数，设置页探活结果直接显示。
- 验证：`python service_installer.py --profile formula` 在 RTX 5060 Laptop（驱动 591.91）+ i7-14650HX 上自动安装 CUDA 版 PyTorch 并启用 GPU。

## 1. 最快上手（开发者手动安装，真实 OCR）

```bash
cd source/services
python setup_service.py                # 默认 core：创建 .venv，安装 rapidocr-onnxruntime（ONNX 真实 OCR）
# Windows 也可以直接：py setup_service.py
python studymoon_engine_service.py --port 8767
# 或：./start_service.sh   /   .\start_service.ps1
```

启动后浏览器打开 `http://127.0.0.1:8767/`，`models.ocr.ready` 应为 `true`、`backend` 为 `rapidocr-onnxruntime`。随后在 StudyMoon → 设置 → 模型内核 → 识别设置中心点**「填入外部服务模板（8767）」**，再点探活即可。设置页每个地址既可以填完整端点（`http://127.0.0.1:8767/ocr`），也可以只填服务根地址 `http://127.0.0.1:8767`——宿主会自动补全 `/ocr`、`/layout`、`/formula`、`/handwriting`、`/embed`（V10.6-M 修复：之前只填根地址会 POST 到 `/` 导致失败）。

## 2. 按需安装更多后端

`setup_service.py` 的档位可以叠加，默认都在 `source/services/.venv` 中安装，不改系统 Python：

| 命令 | 作用 | 说明 |
| --- | --- | --- |
| `python setup_service.py` | 核心：`requirements.txt` | Pillow + numpy + onnxruntime + RapidOCR，真实 OCR（CPU 可跑，首次识别约 3–4 秒，之后模型常驻） |
| `python setup_service.py --profile embed` | 语义向量 | 安装 sentence-transformers 并下载 BGE-small 到 `models/`；未安装时 `/embed` 用 384 维哈希回退 |
| `python setup_service.py --profile formula` | 公式图片识别 | 安装 pix2tex；未安装时 `/formula` 仍提供规则回退 |
| `python setup_service.py --profile handwriting` | 手写识别 | 安装 torch + transformers 并下载 TrOCR（约 1.4GB） |
| `python setup_service.py --profile paddle` | PaddleOCR 后端 | 安装 paddleocr + paddlepaddle；设置 `SM_OCR_BACKEND=paddleocr` 或在自动模式下未装 RapidOCR 时启用 |
| `python setup_service.py --profile full` | 完整后端 | 以上全部依赖 + BGE/TrOCR 模型（体积较大，用户不计较体积时推荐） |
| `--mirror https://pypi.tuna.tsinghua.edu.cn/simple` | pip 镜像 | 国内网络加速 |
| `--hf-mirror https://www.modelscope.cn,https://hf-mirror.com,https://huggingface.co` | 模型下载镜像（脚本内部也强制 ModelScope 优先） | 传给 `download_models.py` |
| `--no-venv` | 装到当前 Python | 不用虚拟环境 |
| `--skip-models` / `--check` | 跳过模型 / 只检查 | 只装依赖或检查当前就绪度 |

`download_models.py --only embed,trocr` 可单独补下模型；OCR 权重由 `rapidocr-onnxruntime` 包自带，PaddleOCR 首次加载时自动下载权重；pix2tex 0.1.4 wheel 不带权重，`service_installer.py` 会预下载 `weights.pth` 与 `image_resizer.pth` 到 `site-packages/pix2tex/model/checkpoints/`（多镜像 + 断点续传 + 精确大小校验）。

## 3. 端点与协议

| 引擎 | 探活 | 调用 | 请求体 | 成功响应（节选） |
| --- | --- | --- | --- | --- |
| OCR | `GET /ocr` | `POST /ocr` | `{imageBase64, mode?, preprocess?, wantLines?}` | `{ok, text, raw, confidence, boxes:[{text,x,y,w,h,line}], lines:[{text,confidence,x,y,w,h,boxCount}], preprocessed:[...], engine, model}` |
| 版面/题目解析 | `GET /layout` | `POST /layout` | `{text?, boxes?}` | `{ok, stem, options:[{label,text}], optionCount, userAnswer, correctAnswer, analysis, knowledgePoints, mistakes, followUps, subject, chapter, readingOrder}` |
| 公式 | `GET /formula` | `POST /formula` | `{imageBase64?, text?}` | `{ok, formulas:[{original, latex, confidence, source, kind}], engine, model}` |
| 手写 | `GET /handwriting` | `POST /handwriting` | `{imageBase64?, strokes?, bounds?}` | `{ok, text, latex, category, confidence, latexCandidates?}` |
| 向量 | `GET /embed` | `POST /embed` | `{text}` | `{ok, vector:[float], model, dim, fallback}` |

`GET /` 返回：

```json
{
  "ok": true, "engine": "StudyMoon 外部引擎服务模板", "version": "V10.6-M",
  "capabilities": {"ocr": "rapidocr-onnxruntime", "layout": "heuristic-v2", "formula": "regex-fallback", "handwriting": "not-ready", "embed": "hash-fallback"},
  "models": {"ocr": {"ready": true, "backend": "rapidocr-onnxruntime", "model": "PP-OCRv4 (ONNX)", "note": ""}},
  "providers": {"ocrPreference": "auto", "device": "cpu", "modelsDir": "..."},
  "endpoints": ["/ocr", "/layout", "/formula", "/handwriting", "/embed"]
}
```

StudyMoon 设置页探活会直接展示后端版本、解析后的实际端点、能力与模型就绪状态，未就绪会给出安装提示。

### V10.6-M 识别增强细节

- **OCR 图像预处理**：长边 < 900 自动放大到约 1600 px（最大 2×），低对比度（5%–95% 分位差 < 95）自动做灰度拉伸与轻度对比度增强；响应 `preprocessed` 会列出实际做的步骤。
- **双 OCR 后端**：`SM_OCR_BACKEND=auto|rapidocr|paddleocr|off`。`rapidocr-onnxruntime` 直接调用，`PaddleOCR` 同时兼容 2.x 的 `[box, (text, score)]` 与 3.x 的 `rec_texts/rec_scores/rec_polys` 返回结构。
- **阅读顺序与行合并**：检测框按 y 中心聚成行、按 x 排序；同一行不同栏位（间距 > 0.55 倍行高）用双空格保留分隔。即使 RapidOCR 把 `A. … B. …` 合成同一行一个框，`/layout` 也能在中文/符号后紧邻的 `B.`/`D.` 处切开选项（V10.6-M 实测修复）。
- **公式规则增强**：支持 Unicode 上下标（H₂O、Fe²⁺）、单原子离子（Fe3+→Fe^{3+}）、多原子离子（NH4+→NH_{4}^{+}、SO42-→SO_{4}^{2-}）、配合物（[Ni(CN)4]2-→[Ni(CN)_{4}]^{2-}）、反应箭头与 `e-`→`e^{-}`，且保护已有 `\ce{}` LaTeX 片段。
- **版面增强**：`/layout` 可接收 OCR `boxes` 按几何顺序重建文本；解析多行解析/知识点/追问、易错分条，并按关键词猜测学科（化学/数学/物理/生物）。
- **宿主联动**：StudyMoon 外部 OCR 优先时会把低质量/强制重识别的**增强图**发给外部引擎；系统 OCR 与外部 OCR 结果同时保留供截图窗口一键对照切换，外部公式候选可直接采用。

## 4. 在 StudyMoon 里的识别策略（V10.6-M）

1. 均衡/高精度模式默认 `externalOcrPriority=true`：只要配置了外部 OCR 就直接调用（不再只在 Q<0.65 或高精度模式才调用），并保留系统 OCR 作为对照候选；设置页可关闭该开关恢复按需调用。
2. 结果不靠“谁字多谁赢”：宿主用 `字数 + 化学式数/分数 + 置信度 + 乱码惩罚 + 外部优先加分` 择优；外部结果与系统结果差异较大时，两边都保存为 `alternatives`，截图窗口显示「识别结果对照」可一键切换。
3. 截图识别含 `needsReview`、外部公式候选或引擎对照时，截图窗口会**暂停自动提交**并提示核对；采用候选或点「确认并收进后台」即可，不再 1.5 秒后直接清空草稿。
4. 每张截图有**「外部增强重识别」**按钮：强制走外部 OCR + 外部公式 + 增强图（即使在轻量模式也允许这一次明确操作），失败保留原识别结果并显示错误原因。
5. 仍保留 V10.5-M 的 15 分钟引擎结果缓存；`/embed` 的 `model` 作为向量分桶键，避免切换模型混用旧向量。

## 5. 环境变量

| 变量 | 默认 | 说明 |
| --- | --- | --- |
| `SM_HOST` / `SM_PORT` | `127.0.0.1` / `8767` | 监听地址与端口；局域网访问改 `SM_HOST=0.0.0.0`（无鉴权，仅限可信网络） |
| `SM_MODELS_DIR` | `source/services/models` | 模型权重目录 |
| `SM_DEVICE` | `cpu` | BGE 设备，可选 `cuda` |
| `SM_OCR_BACKEND` | `auto` | `auto`（优先 RapidOCR，其次 PaddleOCR）、`rapidocr`、`paddleocr`、`off` |
| `SM_FORMULA_BACKEND` / `SM_HANDWRITING_BACKEND` / `SM_EMBED_BACKEND` | `auto` | 设为 `off` 关闭该后端（`embed` 设为 `hash` 强制哈希向量） |
| `SM_TROCR_MODEL` / `SM_EMBED_MODEL` | `models/` 下本地目录或 HF 仓库名 | 自定义模型路径 |
| `SM_DEMO=1` | 空 | 等价 `--demo`，只返回协议样例 |

`python studymoon_engine_service.py --warmup ocr,embed` 可在监听前预热指定后端，避免首次请求超时；`--demo` 只用于协议冒烟，不要日常使用。

## 6. 隐私与已知限制

- 默认只监听 `127.0.0.1`，图片/文本仅本机处理，不上传云端；服务没有鉴权，不要暴露公网。
- 首次加载模型需要下载/初始化权重：RapidOCR 权重随 pip 包安装；BGE-small 约 100MB、TrOCR 约 1.4GB、pix2tex 约 300MB，具体取决于网络。
- TrOCR 主要针对英文/公式手写，中文手写效果有限；`/handwriting` 可以指向自建服务。
- OCR 目前不输出表格结构（`tables: []`），表格仍依赖 StudyMoon 内置表格还原或自建 PP-Structure 服务；`/layout` 是确定性启发式，不替代用户自己配置的大模型做深度题目整理。

## 7. 自测

- `node _verify/test_services_v106.mjs`：`--demo` 协议测试（含新字段 `lines/preprocessed/models`）+ 非 demo 规则/公式单测 + 服务无法连接时错误提示。
- 真实 OCR 已在 Linux + Python 3.12 + rapidocr-onnxruntime 上验证：合成 1100×300 中文化学题截图识别 3 行，置信度 0.95–0.99，正确输出 `[Ni(CN)4]2-`，`/layout` 切出 4 个选项并判定学科为化学（`_verify/test_rapidocr_v106.py` 可复现）。