// V10.9-M：本地大模型搭配目录（Ollama / LM Studio OpenAI 兼容接口）
export const LOCAL_LLM_PROFILES = [
  { id: 'qwen7b', name: '日常整理 · Qwen2.5 7B', badge: '轻量本地', model: 'qwen2.5:7b', provider: 'ollama', baseUrl: 'http://127.0.0.1:11434', size: '约 4.7 GB', ram: '8 GB 内存', desc: '响应快、中文稳定，适合截图自动整理、重点/易错/自测生成与日常问答。', tasks: { organize: 'qwen2.5:7b', chat: 'qwen2.5:7b', analyze: 'qwen2.5:7b' } },
  { id: 'qwen14b', name: '均衡全能 · Qwen2.5 14B', badge: '推荐本地', model: 'qwen2.5:14b', provider: 'ollama', baseUrl: 'http://127.0.0.1:11434', size: '约 9.0 GB', ram: '16 GB 内存', desc: '长题、多问、公式与表格结构更稳；适合 12 学科日常归档和错题讲解。', tasks: { organize: 'qwen2.5:14b', chat: 'qwen2.5:14b', analyze: 'qwen2.5:14b' } },
  { id: 'r1_14b', name: '深度推理 · DeepSeek-R1 14B', badge: '理科/错题', model: 'deepseek-r1:14b', provider: 'ollama', baseUrl: 'http://127.0.0.1:11434', size: '约 9.0 GB', ram: '16 GB 内存', desc: '慢思考推理强，适合数学/物理/化学计算与错因链分析；日常整理可另配 7B。', tasks: { organize: 'qwen2.5:7b', chat: 'deepseek-r1:14b', analyze: 'deepseek-r1:14b', explain: 'deepseek-r1:14b' } },
  { id: 'qwen32b', name: '不妥协全量 · Qwen2.5 32B', badge: '大显存/离线主力', model: 'qwen2.5:32b', provider: 'ollama', baseUrl: 'http://127.0.0.1:11434', size: '约 20 GB', ram: '24–32 GB 内存', desc: '不介意体积与速度时的本地主力：复杂教材、长文档、多学科综合推理质量最高。', tasks: { organize: 'qwen2.5:32b', chat: 'qwen2.5:32b', analyze: 'qwen2.5:32b', explain: 'qwen2.5:32b' } },
  { id: 'lmstudio_qwen', name: 'LM Studio · Qwen2.5 Instruct', badge: '图形界面', model: 'qwen2.5-14b-instruct', provider: 'lmstudio', baseUrl: 'http://127.0.0.1:1234', size: '按量化约 6–9 GB', ram: '16 GB 内存', desc: '适合习惯 LM Studio 手动下载 GGUF 的用户；地址默认 127.0.0.1:1234，模型名按本机加载为准。', tasks: { organize: 'qwen2.5-14b-instruct', chat: 'qwen2.5-14b-instruct' } }
]

export const LOCAL_LLM_SETUP = [
  '# Windows（PowerShell，安装 Ollama 后重启终端）',
  'winget install Ollama.Ollama',
  'ollama serve',
  'ollama pull qwen2.5:7b      # 日常整理',
  'ollama pull qwen2.5:14b     # 均衡推荐',
  'ollama pull deepseek-r1:14b # 深度推理',
  'ollama pull qwen2.5:32b     # 不妥协全量（约 20 GB）',
  '',
  '# Linux / macOS',
  'curl -fsSL https://ollama.com/install.sh | sh',
  'ollama serve',
  '',
  '# 也可以运行仓库内安装助手（检查环境 / 生成命令 / 实际拉取）',
  'python source/services/setup_local_llm.py --profile balanced --check',
  'python source/services/setup_local_llm.py --profile full --pull'
].join('\n')

export const LOCAL_LLM_STORAGE_KEY = 'studymoon_local_llm_profile_v108'
export function saveLocalLlmProfile(id) { try { localStorage.setItem(LOCAL_LLM_STORAGE_KEY, id || '') } catch (e) {} }
export function loadLocalLlmProfile() { try { return localStorage.getItem(LOCAL_LLM_STORAGE_KEY) || '' } catch (e) { return '' } }
export function llmProfileById(id) { return LOCAL_LLM_PROFILES.find(p => p.id === id) || null }
