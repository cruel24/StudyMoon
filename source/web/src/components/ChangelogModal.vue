<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="state.announcement.open" class="wn-mask" data-testid="whats-new-modal" @click.self="closeAnnouncement">
        <div class="wn-panel" role="dialog" aria-modal="true" aria-label="StudyMoon V11.3.2 更新公告">
          <div class="wn-glow"></div>
          <header class="wn-head">
            <div class="wn-brand">
              <span class="wn-logo"><Sparkles :size="20" /></span>
              <div>
                <span class="wn-kicker">版本更新公告</span>
                <h2>StudyMoon V11.3.2 分类与学科识别全面升级</h2>
                <p>题目/知识点分类与学科分类引擎全面重做：讲义编号不再被当成题目，30+ 细分方向与自定义学科精确映射到你的学科列表，资料页可直接查看并纠正每个内容块的学科与章节，一键重新分类保留笔记与作答进度</p>
              </div>
            </div>
            <button class="wn-close" title="关闭" @click="closeAnnouncement"><X :size="17" /></button>
          </header>

          <div class="wn-body">
            <div class="wn-grid">
              <div v-for="f in FEATURES" :key="f.title" class="wn-card">
                <span class="wn-ico" :class="f.tone"><component :is="f.icon" :size="18" /></span>
                <div class="wn-card-main">
                  <b>{{ f.title }}</b>
                  <small>{{ f.desc }}</small>
                  <div class="wn-tags"><span v-for="t in f.tags" :key="t">{{ t }}</span></div>
                </div>
              </div>
            </div>
            <div class="wn-tip">
              <Info :size="14" />
              <span>老用户的数据、学科、手绘笔迹与自定义分类都会保留；刷题快捷键仅在刷题模式且未输入文字时生效，不会干扰输入框、按钮、弹窗与右键菜单。可在「设置 → 编辑与布局」随时切换学习阶段，并在「关于 V11」再次查看本公告。资料页顶部学科下拉可切换「自动识别（按题目）」或固定学科，标题栏「重新分类」按最新规则重算，内容块编辑里可手动改学科/章节。</span>
            </div>
          </div>

          <footer class="wn-foot">
            <button class="wn-btn" @click="goStageSettings"><Layers3 :size="14" />去设置学习阶段</button>
            <button class="wn-btn primary" data-testid="whats-new-close" @click="closeAnnouncement"><Check :size="15" />知道了，开始使用</button>
          </footer>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup>
import { Sparkles, X, Info, Check, Layers3, Pencil, PenTool, Tags, FolderTree, GraduationCap, Megaphone, ListChecks, LayoutGrid, FileText, Cpu, NotebookPen, ShieldCheck, MousePointer2, Clock3 } from 'lucide-vue-next'
import { state, closeAnnouncement } from '../store.js'

const FEATURES = [
  { icon: Tags, tone: 'mint', title: 'V11.3.2 分类与学科识别全面升级：题目/知识点更准、学科更懂你的列表', desc: '题目/知识点判断加入带权证据（选项结构、题问指令、括号/横线空位、答案提示、定义/定理/性质/注意/小结/实验原理等讲义标题、长段叙述句号密度、写作任务等），本地规则切题与外部模型切题后都会再复核一次，纯知识点编号章节（如“1. 研究内容”“2. 研究背景”“实验原理”）不再被误判为题目，模型漏判或误判的块也会自动纠正。学科识别扩展至 12 个基础学科与 30+ 细分方向（高数/线代/概率论，物理化学/有机/分析/结构/材料化学，光学/力学/电磁学/热学/近代物理，马原/毛概/习概/近代史/思修，数据结构/网络/操作系统/数据库/计组，电路/机械/信号/自动控制等），支持物理化学、历史唯物主义等易混表述冲突消歧。所有自动识别——资料分块、错题自动识别、截图收集窗口、导入笔记、AI 整理结果——都映射到用户当前学科列表（大学/高中/初中预设与自定义学科），绝不返回列表外学科；旧版“历史”塞进大学列表、“数学”一律归到高等数学等问题已修复，标题/正文出现自定义学科名优先命中，只有一个自定义学科时未知资料也会合理归入。资料页顶部新增「自动识别（按题目）」与固定学科切换，显示资料自动学科，并在左侧大纲、刷题题头与整理清单显示每块学科/章节标签；内容块编辑可手动改学科与章节（留空自动识别），顶部新增「重新分类」按钮按最新规则重算类型、学科与章节，保留块 ID、作答进度、已整理笔记与手动编辑块，资料解析完成后也会立即标注每块学科与章节。', tags: ['题目/知识点证据加权', '本地+AI 双重复核', '讲义编号不再误判题目', '30+ 细分方向', '冲突消歧', '严格映射用户学科列表', '自定义学科优先命中', '块级学科/章节标签', '手动纠正学科/章节', '一键重新分类保留进度'] },
  { icon: ShieldCheck, tone: 'mint', title: 'V11.3.1 全面缺陷排查：数据持久化、解析与输入体验修复', desc: '巡检并修复多类高频真实问题：文件夹拖拽排序改为按树顺序写入宿主数据库并事务落盘，同时同步 data JSON 与排序列，刷新后不再回退；文件夹限制为清晰的两级结构，删除前弹出危险确认，确认后递归处理所有后代并支持完整撤销；资料重新解析前保留旧结果，失败或取消时恢复上次切分且提示原因，解析成功时把结构相同题目的作答进度迁移到新分块（兼容题干末尾「（ ）」括号与标点差异）并清理孤儿进度；资料元数据保存改为同一文档严格串行队列，避免旧快照覆盖新进度，失焦、切后台、关闭、Ctrl+S 与右键保存都会立即冲刷待保存定时器；删除资料会等在途保存结束并校验宿主结果。刷题/判分修复「A、B两项均正确」「A和B都正确」「AB两项均正确」等多选文字被误解析成单选的问题，并加入大量回归用例。自定义学科现已完整支持错题本学科筛选与配色、错题编辑下拉框、首页学科统计、截图收集窗口和 AI 错题归类；收集箱合并保留手动编辑文本、截图批注、学科与文件夹，转笔记保存失败时不再误删原件。此外修复错题评分/更新/删除/批注写入失败却提示成功、历史版本快速切换预览串台、全局右键保存提示不准确、时长 59 分 40 秒显示成「60 分钟 / 60m」、学习模型小时合计漏算，以及全站输入框在中文输入法选词按 Enter 时误触发提交/重命名/发送/跳转的问题；宿主同步修复文档索引原子写入与读取加锁，避免并发读取偶发空资料库。', tags: ['文件夹排序持久化', '重新解析保留旧题与进度迁移', '资料保存串行队列与冲刷', '多选题文字答案解析', '自定义学科全链路', '收集箱合并不丢内容', '输入法 Enter 防误触', '历史预览/复习评分回滚'] },
  { icon: LayoutGrid, tone: 'violet', title: 'V11.3.0 体验全面优化：应用内弹窗、答题卡、键盘刷题与多处细节修复', desc: '全站 20 处浏览器原生 confirm / prompt 全部替换为统一的应用内磨砂弹窗：支持遮罩点击取消、Esc 取消、Enter 确认、Tab 焦点循环、危险操作红色警示与默认聚焦取消按钮，输入弹窗自动聚焦并全选原内容，关闭后焦点回到原控件。刷题页新增「答题卡」：顶部按钮或快捷键区域一键打开，按答对 / 答错 / 待自评 / 待补充 / 未做五色总览全部题目，点击题号立即跳题，Esc 关闭；新增键盘操作：A–H 或 1–8 选择选项（多选可连续切换）、Enter 提交、非选择题 Ctrl+Enter 提交、←/→ 切换上一题下一题、R 或 Space 显示/隐藏参考答案；空答案提交会给出友好提示，提交中加入防重复锁。修复已作答题目点击「隐藏答案」无效的问题（作答后仍可收起参考解析，再次提交或重新整理会重新展开）。全局补齐 Ctrl+, 打开设置；启动页显示当前实际版本号；Toast 错误与带按钮提示停留更久，鼠标悬停或键盘聚焦时暂停倒计时，并加入 role=status 无障碍播报；右键菜单异步操作失败也会弹出错误提示而不是静默失败；修正 V11.2 公告首卡描述串词。', tags: ['统一应用内确认/输入弹窗', 'Enter 确认 / Esc 取消', '危险操作红色警示', '答题卡五色总览与跳题', 'A–H / 1–8 选选项', 'Enter 提交 / 方向键切题', 'R / Space 显隐答案', '修复隐藏答案失效', 'Ctrl+, 打开设置', 'Toast 悬停暂停'] },
  { icon: Clock3, tone: 'mint', title: 'V11.2.0 多维学习场景识别：聊天、网页、AI 学习问答准确区分', desc: '宿主通过 UIAutomation 后台读取 Chrome / Edge / Firefox 等浏览器地址栏（每窗口 3.5 秒缓存，后台线程读取不阻塞定时器），结合进程、标题、域名、路径、搜索词与自定义规则综合分类。AI 对话站点与客户端（ChatGPT / DeepSeek / 豆包 / Kimi / 通义 / 文心 / 元宝 / Claude / Gemini / Perplexity / 秘塔 / NotebookLM 等 35+）归入「AI 学习问答」；学习通、MOOC、知网、arXiv、IEEE、LeetCode、菜鸟教程、词典翻译、教育域名、B 站课堂、YouTube 公开课、GitHub 学习仓库等归入「学习网页 / 在线课程」；微信 / QQ / 飞书 / 钉钉 / WhatsApp 等聊天、网页浏览、工作办公、娱乐游戏、其他应用不计入学习时长，只记录为「今日非学习场景停留」。判断结果带命中方式、规则、原因与置信度，设置页可查看当前窗口识别依据，并按域名 / 关键词 / 进程新增、删除自定义规则或一键把当前窗口设为学习网页 / AI 问答 / 忽略。', tags: ['地址栏域名 + 路径 + 搜索词', 'AI 站点 35+', '学习网页/在线课程', '聊天不再误计时', '自定义规则与一键当前窗口', '识别依据可查看', '非学习场景停留统计', '旧数据兼容'] },
  { icon: MousePointer2, tone: 'violet', title: 'V11.1.0 全站右键菜单：场景化交互与统一 UI', desc: '不再禁用右键：笔记正文支持加粗 / 斜体 / 高亮 / 清除格式 / 解释选中文字 / AI 整理 / 导出 / 历史版本 / 复习与专注模式 / 页面缩放；资料阅读支持复制本页文字、用 AI 解释选区、PDF 上下页与缩放、切换阅读/刷题/整理；刷题题干与选项支持复制、显示/隐藏答案、收进错题本、重新整理、AI 详解、编辑、上一题/下一题与草稿纸；草稿纸支持切换工具、独立调整画笔与橡皮粗细、撤销清空、缩放重置、吸附/拖出与收起；手写画板支持切换全部绘图工具、撤销重做、适应窗口/缩放、全选笔迹、图层、手写识别、导出 PNG/PDF、小窗与保存；错题卡片支持单题复习、置顶/暂停、编辑、复制、原图与批注、AI 解析/错因/变式题、重置进度与删除；侧栏笔记、文件夹、学科、标签分组、资料、AI 回答与所有输入框也都有专属菜单。菜单带图标、说明、快捷键、勾选/禁用/危险态，支持 ↑↓ / Enter / Esc 键盘操作与边缘自动翻转，粘贴走宿主剪贴板并在输入框补齐 Ctrl+C/X/V/A。', tags: ['全站自定义右键菜单', '笔记格式与页面操作', '资料阅读与 PDF 缩放', '刷题题目/选项菜单', '草稿纸与画板菜单', '错题本快捷操作', '输入框剪切复制粘贴', '键盘导航与边缘翻转'] },
  { icon: FileText, tone: 'blue', title: 'V11.0.9 阅读位置记忆：打开笔记与资料回到上次停下的地方', desc: '每篇笔记单独记住阅读滚动位置，切到别的笔记、去资料库或错题本再回来都会回到原位；每份资料记住上次的阅读 / 刷题 / 整理模式、当前页码、PDF 缩放、当前题目或知识点、整理筛选条件、页码筛选、原文文字展开状态以及对应滚动位置，刷题模式下每道题还分别记住自己的滚动位置，切回做过的题直接回到上次看到的地方。左侧栏记住滚动位置、资料区 / 学科 / 文件夹 / 标签区折叠状态与标签分组展开状态；错题本记住学科 / 状态 / 排序 / 搜索词与滚动位置；时间视图记住近 7/14/30 天区间、总览或学习明细模式与滚动位置。工作区自动记住上次所在页面、学科 / 文件夹 / 标签筛选与打开的资料，首页新增「继续上次资料」按钮，重启 / 刷新后直接回到上次停下的地方。', tags: ['笔记阅读位置记忆', '资料模式与页码断点', '刷题按题记忆滚动', '侧栏折叠与滚动', '错题筛选排序记忆', '时间视图模式记忆', '继续上次资料', '重启回到原页面'] },
  { icon: Pencil, tone: 'violet', title: 'V11.0.8 草稿板独立书写面积、缩放与画笔/橡皮分开', desc: '草稿板拖拽放大或吸附变宽时只扩展书写面积，已有笔迹保持原来的屏幕大小与位置（旧版 860×420 逻辑坐标笔迹自动迁移为 1:1 固定坐标）；新增画布缩放 50%–300%：工具栏 − / 百分比 / + 按钮、Ctrl+滚轮（或触控板捏合）围绕指针缩放，点击百分比重置视图；新增「移动」工具与鼠标中键拖动平移，缩放后可用滚轮平移查看。画笔粗细（1–10）与橡皮大小（8–64）改为两个独立滑杆并分别记忆，不再共用一个粗细；撤销 / 清空 / 按题笔迹记忆与位置大小吸附记忆继续保留。', tags: ['放大只增书写面积', '字迹大小不变', '50%–300% 缩放', 'Ctrl+滚轮缩放', '移动工具 / 中键平移', '重置视图', '画笔粗细独立', '橡皮大小独立'] },
  { icon: Pencil, tone: 'violet', title: 'V11.0.7 草稿板自动吸附、拖出悬浮与双击归位', desc: '刷题草稿纸去掉「吸附回原位 / 拖出悬浮 / 回到默认位置」三个按钮：按住顶部标题栏拖动悬浮草稿板时，题目下方会自动出现虚线吸附区；把草稿板拖到吸附区附近，虚线高亮并提示「松手吸附到题目下方」，松手后自动停靠回题目卡片下方。停靠态直接按住顶部标题栏向外拖动即可重新变成悬浮草稿板，不用先点按钮；双击悬浮标题栏可回到右下角默认位置。位置、大小、吸附状态与开合全局记忆，拖动中自动检测吸附，切题空白 / 切回恢复笔迹；答题后结果区左侧「下一题」按钮继续保留。', tags: ['拖到下方自动吸附', '停靠态直接拖出', '双击标题栏归位', '无需吸附按钮', '右下角缩放', '记忆位置与大小', '按题保存笔迹', '答题后下一题按钮'] },
  { icon: Pencil, tone: 'violet', title: 'V11.0.6 悬浮草稿板与答题后下一题', desc: '刷题页草稿纸改为可拖动、可缩放的悬浮窗，支持按题记忆笔迹与全局位置/大小记忆；作答提交后结果区左侧新增醒目的大号「下一题」按钮，不与默认右下角草稿板冲突。', tags: ['拖动悬浮窗', '右下角缩放', '记忆位置与大小', '按题保存笔迹', '答题后下一题按钮'] },
  { icon: ShieldCheck, tone: 'mint', title: 'V11.0.5 刷题判分与重新整理修复', desc: '作答后再点「重新整理本题 / 全部整理」时，AI 不再把长推导写进选择题答案位：选择题答案强制归一为选项字母，无法匹配选项的长文本绝不进入答案位，选项高亮与判分完全按选项字母匹配；整理出新答案后自动按你先前的作答重新判分，错题本同步增删；AI 未返回明确选项字母时会自动单独重问一次选项；旧资料中已写坏的答案与错误进度会在打开资料库时自动修复，无需重新导入。', tags: ['答案只存选项字母', '重新整理自动重判', 'AI 二次确认选项', '旧坏数据自动修复', '错题本同步'] },
  { icon: ShieldCheck, tone: 'mint', title: 'V11.0.4 全面巡检与稳定性修复', desc: '修复存在文件夹时左侧导航无法点击甚至整栏崩溃的问题；自动保存改为串行队列并按笔记版本落盘，保存中继续输入或立刻切换笔记不再丢最后一笔、也不会把 A 笔记内容串写进 B；删除或恢复笔记后标题与当前笔记选择实时同步、重启不再打开已删笔记；删除文件夹后点击「撤销」会完整重建文件夹并恢复学科与笔记的原归属；备份前强制冲刷未保存修改；拖入 PDF / Word 时遮罩不再偶发卡住，失焦 / 切后台 / 关闭前自动保存。另补齐折叠图标导入，巡检笔记、资料库、错题本、学习时间、首页、设置、引导与功能导览均为 0 运行时错误。', tags: ['侧栏崩溃修复', '保存竞态 / 丢字', '删除撤销闭环', '备份前冲刷', '拖拽与失焦保存'] },
  { icon: ListChecks, tone: 'mint', title: 'OCR 扫描页、切题与上下标显示修复', desc: '扫描页不再只看总字数：正文只有页眉/页脚的页面也会自动 OCR；扫描页提升到 2400px 无损 PNG，首次识别偏少自动强制增强 + 灰度对比度重试，配置了支持图片的视觉模型时优先做扫描转写。外部切题按原卷题号回填，并把被误拆的（1）（2）小问强制并回同一道大题；高亮框只沿连续正文延伸，不再盖住下一题或大片空白。刷题页不再自动弹出原题截图，改为默认收起的「对照原题截图」；笔记列表、预览与搜索保留上下标和 LaTeX 渲染。', tags: ['扫描页自动 OCR', '视觉模型转写', '小问并回原题号', '原图默认收起', '上下标保留'] },
  { icon: NotebookPen, tone: 'amber', title: '整份资料整理为 1 张卡片（可选）', desc: '「整理 → 整份资料」新增「合并为 1 张卡片整理」：整份资料只生成 1 篇笔记 + 1 张学习卡片，所有新增题目/知识点按章节汇总在同一张卡片中，适合整卷/整章集中复习。仍然遵守增量规则：只处理未整理的新块、跳过手动保护的内容、不重复消耗 token；后续有新增内容会继续追加到这张卡片，不会改写你已手动编辑的内容。', tags: ['1 篇笔记 + 1 张卡片', '按题/知识点分章节', '增量追加', '保留手改内容'] },
  { icon: Cpu, tone: 'mint', title: '外部模型智能切题：试卷题目识别更准', desc: '导入 PDF / Word 时，可把题目切分交给已配置的外部大模型（如 DeepSeek）：一次识别选择题、填空题、计算题及每题选项，保留计算题小问，并把穿插在卷中的「常用物理常数」等独立成知识点；调用失败或未配置时自动回退本地规则。解析面板实时显示外部模型进度与「AI 智能切题 / 本地规则切题」标识，可在 设置 → AI 模型 → 任务模型 中为「题目识别」单独指定模型。', tags: ['外部大模型切题', '21 题完整还原', '题目 / 知识点区分', '失败自动回退', '题目识别模型槽位'] },
  { icon: PenTool, tone: 'violet', title: '资料库刷题、整理与答案同步增强', desc: '修复整理页无法向下滚动查看的问题；解析得到的答案/解析、以及「整理本题 / 全部整理」由 AI 生成的答案与解析都会自动同步回刷题页并展开参考答案。刷题页新增「整理本题」「全部整理」，已整理的题可原地重新整理、不重复创建笔记；新增草稿画笔（画笔 / 橡皮 / 5 种颜色 / 粗细 / 撤销 / 清空），按题自动保存在本机。同时修复纯知识点报告的编号章节被误判为题目、外部模型空白片段导致整份切题失败的问题。', tags: ['整理页可滚动', '答案/解析同步刷题', '整理本题 / 全部整理', '刷题草稿画笔', '按题保存', '纯知识点不误判'] },
  { icon: FileText, tone: 'blue', title: '资料库：拖入 PDF / Word 直接做题、学习、整理', desc: '把 PDF 或 Word 拖进窗口即可导入：PDF 保留原版式阅读，扫描页自动 OCR（首次识别为空会自动高清重试，可暂停/停止）；Word .docx 流式排版，旧版 .doc 自动调用本机 Word/WPS 转换。自动切分题目与纯知识点，客观题自动判分、主观题对照参考答案自评；错题和笔记都带来源，可一键跳回原文。', tags: ['拖入即用', '自动切题', '扫描页 OCR', '增量整理省 token', '手动修改受保护', '回跳原文'] },
  { icon: Pencil, tone: 'violet', title: '笔记页面直接手绘（原位保存，可擦除）', desc: '工具栏铅笔 / 钢笔入口即可在笔记上直接写画，每一笔自动保存为矢量笔迹——不再单独保存整页 PNG；画在哪就存在哪，重新打开笔记时同一位置还原，之后仍可用橡皮擦除或撤销。手绘时页面自动向下扩展可绘制空白区。', tags: ['每一笔自动保存', '原位还原', '可擦除 / 撤销', '矢量墨迹'] },
  { icon: PenTool, tone: 'blue', title: '独立画板选择 UI + 无限画布修复', desc: '画板入口改成下拉选择：全屏画板 / 画板小窗 / 独立画板；修复无限画布开启后底图固定在顶端的问题，底图现在与笔迹一起随视图缩放、平移，缩放上限扩展到 12 倍。', tags: ['全屏 / 小窗 / 独立', '底图同步缩放'] },
  { icon: Tags, tone: 'mint', title: '题目与纯知识点分清楚', desc: '导入和 AI 整理会自动判断 contentType：题目保留「原始题目」并按题处理；纯知识点/讲义显示「原始知识点」，不硬造错题。也可在编辑器顶部手动切换。', tags: ['自动识别', '手动切换', '不硬造错题'] },
  { icon: FolderTree, tone: 'amber', title: '自定义学科 + 拖拽归类', desc: '左侧「学科」支持新建、重命名、换色、删除；笔记可直接拖到学科完成归类，学科可拖到文件夹（或拖回学科区移出）；被手动改过学科/文件夹的笔记，AI 整理不会再覆盖。', tags: ['笔记→学科', '学科→文件夹', '尊重手动修改'] },
  { icon: GraduationCap, tone: 'pink', title: '按学习阶段默认分类', desc: '首次引导和设置中可选择大一 / 大二 / 大三 / 大四 / 高中 / 初中：大学四年共用一套大学默认学科，高中、初中各自一套；选择后仍可自由自定义，已有笔记用到的学科会保留。', tags: ['大一至大四', '高中', '初中', '可自定义'] },
  { icon: ListChecks, tone: 'blue', title: '选项卡可改名 / 删除 / 自定义功能', desc: '笔记顶栏、编辑器工具栏和正文底部都有「添加选项卡」入口。内置或自定义选项卡都能改名（旧用途完全移除，AI 按新标题重新生成）、删除、改输出形式（要点列表 / 段落推导 / 自测题）和 AI 功能要求；设置面板实时预览 AI 实际收到的要求，可一键恢复默认。AI 结果按 id / 标题智能匹配，漏返回时保留你已写的内容并提示，删除的不会再重建。', tags: ['改名即换用途', '要求预览', '漏返回不清空', '输出形式可选'] },
  { icon: LayoutGrid, tone: 'mint', title: '页面缩放 + 选项卡独立缩放 / 移动 / 组合', desc: '笔记页面支持工具栏 −/+ 与 Ctrl+滚轮缩放（65%–180%，固定 920px 逻辑宽度不跑版）；顶部工具栏自动换行不再与星月助手冲突。每张选项卡的布局面板可单独缩放 70%–150%、上移下移、多选组合成「选项卡组」，组可整体移动/折叠，也可把单张卡片移出组合恢复独立。', tags: ['Ctrl+滚轮缩放', '卡片独立缩放', '组合 / 拆分', '工具栏防冲突'] },
  { icon: Megaphone, tone: 'violet', title: '版本更新公告', desc: '升级后首次启动自动弹出本公告，之后可在「设置 → 关于 V11」随时查看；历史数据无损兼容。', tags: ['首次弹出', '关于页可重看'] }
]

async function goStageSettings() {
  await closeAnnouncement()
  state.settingsTab = 'edit'
  state.modals.settings = true
}
</script>

<style scoped>
.wn-mask { position: fixed; inset: 0; z-index: 520; display: flex; align-items: center; justify-content: center; padding: 22px; background: rgba(6, 8, 16, .68); backdrop-filter: blur(8px); }
.wn-panel { position: relative; width: min(840px, 100%); max-height: calc(100vh - 44px); display: flex; flex-direction: column; overflow: hidden; border-radius: 22px; background: linear-gradient(160deg, #181c2d, #111422 58%, #14192b); border: 1px solid rgba(180, 161, 255, .28); box-shadow: 0 28px 80px rgba(0, 0, 0, .55); color: #eceaf8; }
.wn-glow { position: absolute; width: 360px; height: 360px; right: -110px; top: -150px; border-radius: 50%; background: radial-gradient(circle, rgba(180, 161, 255, .28), transparent 68%); pointer-events: none; }
.wn-head { position: relative; display: flex; align-items: flex-start; justify-content: space-between; gap: 14px; padding: 20px 22px 14px; border-bottom: 1px solid rgba(255, 255, 255, .07); }
.wn-brand { display: flex; align-items: flex-start; gap: 12px; min-width: 0; }
.wn-logo { width: 42px; height: 42px; border-radius: 13px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: linear-gradient(135deg, #b4a1ff, #6fb8ff); color: #12131f; box-shadow: 0 8px 22px rgba(146, 124, 255, .3); }
.wn-kicker { display: inline-block; font-size: 10px; font-weight: 800; letter-spacing: .12em; color: #b4a1ff; margin-bottom: 3px; }
.wn-head h2 { margin: 0 0 4px; font-size: 21px; font-weight: 800; letter-spacing: -.01em; }
.wn-head p { margin: 0; font-size: 12px; line-height: 1.6; color: #a9adc7; }
.wn-close { width: 30px; height: 30px; border-radius: 9px; display: inline-flex; align-items: center; justify-content: center; color: #a9adc7; flex-shrink: 0; transition: all .15s; }
.wn-close:hover { background: rgba(255, 255, 255, .08); color: #fff; }
.wn-body { position: relative; padding: 16px 20px 6px; overflow-y: auto; }
.wn-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
.wn-card { display: flex; align-items: flex-start; gap: 10px; padding: 12px 12px 11px; border-radius: 14px; background: rgba(255, 255, 255, .035); border: 1px solid rgba(255, 255, 255, .07); }
.wn-ico { width: 34px; height: 34px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center; flex-shrink: 0; background: rgba(180, 161, 255, .16); color: #c5b4ff; }
.wn-ico.blue { background: rgba(111, 184, 255, .15); color: #8fcaff; }
.wn-ico.mint { background: rgba(99, 215, 168, .14); color: #74e6cb; }
.wn-ico.amber { background: rgba(245, 183, 101, .15); color: #ffd18b; }
.wn-ico.pink { background: rgba(245, 138, 168, .15); color: #ffadbb; }
.wn-card-main { min-width: 0; }
.wn-card-main b { display: block; font-size: 13px; font-weight: 750; color: #f4f2ff; margin-bottom: 4px; }
.wn-card-main small { display: block; font-size: 11px; line-height: 1.62; color: #a2a6c0; }
.wn-tags { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 7px; }
.wn-tags span { font-size: 9.5px; padding: 2px 6px; border-radius: 5px; background: rgba(180, 161, 255, .1); border: 1px solid rgba(180, 161, 255, .16); color: #c9bfec; }
.wn-tip { display: flex; align-items: flex-start; gap: 8px; margin-top: 12px; padding: 9px 11px; border-radius: 11px; background: rgba(180, 161, 255, .06); border: 1px solid rgba(180, 161, 255, .14); font-size: 10.5px; line-height: 1.6; color: #a9adc7; }
.wn-tip :deep(svg) { flex-shrink: 0; margin-top: 2px; color: #b4a1ff; }
.wn-foot { position: relative; display: flex; align-items: center; justify-content: flex-end; gap: 8px; padding: 13px 20px 16px; flex-wrap: wrap; }
.wn-btn { display: inline-flex; align-items: center; gap: 6px; height: 36px; padding: 0 14px; border-radius: 10px; background: rgba(255, 255, 255, .06); border: 1px solid rgba(255, 255, 255, .1); color: #dcd9ef; font-size: 12.5px; font-weight: 600; transition: all .15s; }
.wn-btn:hover { background: rgba(255, 255, 255, .11); color: #fff; }
.wn-btn.primary { background: linear-gradient(135deg, #b4a1ff, #8b7bff); border-color: transparent; color: #14141f; font-weight: 800; padding: 0 18px; box-shadow: 0 8px 22px rgba(146, 124, 255, .3); }
.wn-btn.primary:hover { filter: brightness(1.07); color: #14141f; }
@media (max-width: 720px) { .wn-grid { grid-template-columns: 1fr; } .wn-mask { padding: 10px; } .wn-head { padding: 16px 16px 12px; } .wn-body { padding: 12px 14px 4px; } .wn-foot { padding: 12px 14px 14px; } }
</style>