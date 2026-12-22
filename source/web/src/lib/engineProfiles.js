// V10.9-M：外部识别库搭配目录（与 source/services/studymoon_engine_service.py 的 ENGINE_CATALOG / ENGINE_PROFILES 对应）
// 外部服务探活成功时优先使用服务端返回的实时 readiness；未连接服务时使用这里的本地清单渲染并提示安装命令。
export const SERVICE_BASE = 'http://127.0.0.1:8767'

export const ENGINE_CATALOG = [
  { group: 'ocr', id: 'rapidocr', name: 'RapidOCR (PP-OCRv4 ONNX)', package: 'rapidocr-onnxruntime', license: 'Apache-2.0', size: '约 85 MB 依赖 + 轻量模型', speed: '快（CPU 可用）', quality: 86, offline: true, stage: 'core', bestFor: '日常题目/讲义截图，默认 OCR 首选', note: '安装最简单、资源占用低，中英混合识别稳定' },
  { group: 'ocr', id: 'paddleocr', name: 'PaddleOCR (PP-OCR 中文)', package: 'paddleocr + paddlepaddle', license: 'Apache-2.0', size: '约 600 MB–1 GB（含框架）', speed: '中', quality: 90, offline: true, stage: 'paddle', bestFor: '复杂版式、密集中文、与 RapidOCR 做双引擎互补', note: 'SM_OCR_BACKEND=fusion 时同时运行两种 OCR，按置信度与文本覆盖选主结果，并补充另一引擎的高置信独立行' },
  { group: 'layout', id: 'layout-heuristic-v3', name: 'StudyMoon 版面启发式 v3', package: '内置（无第三方依赖）', license: '随应用', size: '0 MB', speed: '极快', quality: 84, offline: true, stage: 'builtin', bestFor: '题干/选项/答案/解析拆分，12 学科识别与章节猜测', note: '接收 OCR boxes 时按几何顺序重建阅读顺序' },
  { group: 'formula', id: 'formula-regex', name: '公式规则回退', package: '内置', license: '随应用', size: '0 MB', speed: '极快', quality: 72, offline: true, stage: 'builtin', bestFor: '文本中已有化学式/上下标/方程时快速转 LaTeX', note: '支持 Unicode 上下标、配合物电荷、反应箭头、mhchem 保护' },
  { group: 'formula', id: 'pix2tex', name: 'pix2tex (LaTeX-OCR)', package: 'pix2tex[gui]', license: 'MIT', size: '约 1.1–1.8 GB（PyTorch + 权重）', speed: 'CPU 数秒/图 · NVIDIA 显卡加速 <1 秒/图', quality: 92, offline: true, stage: 'formula', bestFor: '手写/印刷公式截图、复杂分式矩阵识别', note: '输出与规则候选合并，不覆盖原文；RTX 50 系自动启用 CUDA 12.8 加速' },
  { group: 'handwriting', id: 'handwriting-stroke', name: 'StudyMoon 手写 M3 本地模型', package: '内置（笔迹几何特征 + 字符纠错）', license: '随应用', size: '0 MB', speed: '实时', quality: 80, offline: true, stage: 'builtin', bestFor: '画板手写演算、选择题选项识别、离线兜底', note: '不上传原始笔迹；与 TrOCR 结果融合' },
  { group: 'handwriting', id: 'trocr', name: 'TrOCR 手写识别', package: 'torch + transformers', license: 'MIT', size: '约 1.3–2.0 GB（权重 + 运行库）', speed: 'CPU 慢 · NVIDIA 显卡加速秒级', quality: 88, offline: true, stage: 'handwriting', bestFor: '拍照手写笔记、整行英文/数字手写', note: '模型放在 models/trocr-handwritten，或设置 SM_TROCR_MODEL；RTX 50 系自动启用 CUDA 12.8 加速' },
  { group: 'embed', id: 'embed-hash', name: '本地哈希向量 384 维', package: '内置', license: '随应用', size: '0 MB', speed: '极快', quality: 73, offline: true, stage: 'builtin', bestFor: '完全零依赖离线检索与分桶', note: '无模型也能做相似笔记/错题关联' },
  { group: 'embed', id: 'bge', name: 'BGE-small-zh-v1.5', package: 'sentence-transformers', license: 'MIT', size: '约 100–400 MB（含依赖）', speed: '中', quality: 92, offline: true, stage: 'embed', bestFor: '语义检索、关联笔记、错题相似度与 RAG', note: '模型目录 models/bge-small-zh-v1.5' }
]

export const ENGINE_PROFILES = [
  { id: 'lite', name: '极简离线', badge: '零大模型', desc: '只保留内置算法与 RapidOCR，启动快、依赖少，所有识别和整理都在本机完成。', composer: ['rapidocr', 'layout-heuristic-v3', 'formula-regex', 'handwriting-stroke', 'embed-hash'], requires: ['rapidocr'], size: '约 120 MB', bestFor: '轻薄本 / 只想快速收题', setupCommand: 'python service_installer.py --profile lite', envHint: 'SM_OCR_BACKEND=auto', mode: 'light' },
  { id: 'balanced', name: '均衡推荐', badge: '大多数用户', desc: 'RapidOCR + 规则公式 + 本地手写 M3 + BGE 语义向量（未安装时自动回退哈希）。', composer: ['rapidocr', 'layout-heuristic-v3', 'formula-regex', 'handwriting-stroke', 'bge'], requires: ['rapidocr'], optional: ['bge'], size: '约 220 MB–500 MB', bestFor: '理科题目 + 笔记关联 + 语义检索', setupCommand: 'python service_installer.py --profile balanced', envHint: 'SM_OCR_BACKEND=auto', mode: 'balanced' },
  { id: 'formula', name: '公式强化', badge: '理科推荐', desc: '在均衡基础上加入 pix2tex 公式识别与 TrOCR 手写识别；检测到 RTX 50 系 / NVIDIA 独显（驱动 ≥570）会自动下载 CUDA 12.8 显卡加速组件，仅首次，失败自动回退 CPU 不阻断。', composer: ['rapidocr', 'layout-heuristic-v3', 'pix2tex', 'trocr', 'bge'], requires: ['rapidocr', 'pix2tex'], optional: ['trocr', 'bge'], size: '约 2.5 GB（无 N 卡）/ 约 5.5 GB（含 CUDA 12.8 加速）', bestFor: '化学/数学/物理大量公式与手写演算', setupCommand: 'python service_installer.py --profile formula', envHint: 'SM_OCR_BACKEND=auto', mode: 'high' },
  { id: 'full', name: '全量离线融合', badge: '不妥协', desc: 'RapidOCR + PaddleOCR 双引擎融合、pix2tex、TrOCR、BGE 全部启用，识别质量优先、不介意体积与耗时；NVIDIA 独显自动启用 CUDA 12.8 加速。', composer: ['rapidocr', 'paddleocr', 'layout-heuristic-v3', 'pix2tex', 'trocr', 'bge'], requires: ['rapidocr', 'paddleocr', 'pix2tex', 'trocr', 'bge'], size: '约 6–9 GB（含 CUDA 12.8 加速）', bestFor: '离线重度使用 / 复杂版式与手写公式', setupCommand: 'python service_installer.py --profile full', envHint: 'SM_OCR_BACKEND=fusion', mode: 'high' },
  { id: 'custom', name: '自定义当前配置', badge: '高级', desc: '保留你已经配置好的引擎地址与开关；可在上方逐个模块单独启停。', composer: ['current'], requires: [], size: '按已选模型', bestFor: '已有自定义服务或混合部署', setupCommand: '', envHint: '', mode: '' }
]

export const PROFILE_STORAGE_KEY = 'studymoon_engine_profile_v108'

export function catalogById() {
  const m = {}
  for (const c of ENGINE_CATALOG) m[c.id] = c
  return m
}

export function catalogLabel(id) {
  const c = catalogById()[id]
  return c ? c.name : (id === 'current' ? '当前配置' : id)
}

export function catalogGroup(id) {
  if (id === 'ocrFusion') return 'ocr'
  const c = catalogById()[id]
  return c ? c.group : 'other'
}

export function profileById(id) { return ENGINE_PROFILES.find(p => p.id === id) || null }

export function mergeServerProfiles(serverProfiles, readiness) {
  if (!Array.isArray(serverProfiles) || !serverProfiles.length) return ENGINE_PROFILES.map(p => ({ ...p }))
  const localMap = {}
  for (const p of ENGINE_PROFILES) localMap[p.id] = p
  return serverProfiles.map(sp => ({ ...(localMap[sp.id] || {}), ...sp, mode: (localMap[sp.id] || {}).mode || sp.mode || '' }))
}

export function applyProfileTargetUrls(profile) {
  if (!profile || profile.id === 'custom') return null
  return { ocr: SERVICE_BASE, layout: SERVICE_BASE, formula: SERVICE_BASE, handwriting: SERVICE_BASE, embed: SERVICE_BASE }
}

export function profileSetupText(profile) {
  if (!profile || !profile.setupCommand) return ''
  return `cd source/services\n${profile.setupCommand}\npython studymoon_engine_service.py --port 8767`
}

export function loadSavedProfileId() {
  try { return localStorage.getItem(PROFILE_STORAGE_KEY) || '' } catch (e) { return '' }
}
export function saveProfileId(id) { try { localStorage.setItem(PROFILE_STORAGE_KEY, id || '') } catch (e) {} }
