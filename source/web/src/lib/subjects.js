// V10.9-M：12 学科知识画像 —— 统一提供学科识别、章节/知识点推断、学科化学习提示与 AI 约束。
// 纯函数、无 DOM/框架依赖，前端、mock 与 Node 测试共用。

import { canonicalSubjectName, SUBJECT_NAME_ALIASES } from './stages.js'

export const SUBJECT_NAMES = ['化学', '数学', '物理', '生物', '英语', '语文', '政治', '历史', '地理', '计算机', '专业课', '其他']

const P = (name, keywords, chapters, extra = {}) => ({ name, keywords, chapters, ...extra })

export const SUBJECT_PROFILES = {
  '化学': P('化学', [
    '化学', '配合物', '配位', '配体', '杂化', '中心离子', '配离子', '电子排布', '电子构型', '轨道', '分子轨道', '晶体场',
    '化学键', '电负性', '氧化还原', '氧化剂', '还原剂', '原电池', '电解池', '电极', '电动势', '能斯特', '平衡常数',
    '化学平衡', '勒夏特列', '转化率', '溶度积', 'Ksp', 'pH', '水解', '缓冲溶液', '滴定', '热化学', '焓变', '熵变',
    '吉布斯', '活化能', '反应速率', '阿伦尼乌斯', '有机物', '官能团', '同分异构', '苯环', '羧酸', '酯化', '卤素',
    '碱金属', '过渡金属', '元素周期', '摩尔', '阿伏加德罗', '化学方程式', '离子方程式', '沉淀', '气体摩尔体积'
  ], [
    { chapter: '配位化学', tags: ['配位化学'], pattern: /配合物|配位|配体|中心离子|配离子|内轨|外轨|晶体场|分裂能|CFSE/i, points: ['配合物结构与杂化', '晶体场理论'] },
    { chapter: '物质结构', tags: ['物质结构'], pattern: /杂化|电子排布|电子构型|原子轨道|分子轨道|VSEPR|价层电子对|轨道|能级|波函数/i, points: ['杂化轨道与分子构型', '核外电子排布'] },
    { chapter: '化学原理', tags: ['化学反应原理'], pattern: /化学平衡|平衡常数|勒夏特列|转化率|电化学|原电池|电解|电极|能斯特|氧化还原|热化学|焓|熵|吉布斯|反应速率|活化能|pH|水解|溶度积/i, points: ['化学平衡与反应原理'] },
    { chapter: '有机化学', tags: ['有机化学'], pattern: /有机|官能团|同分异构|烃|醇|醛|酮|羧酸|酯|苯|加聚|缩聚/i, points: ['有机反应与官能团'] },
    { chapter: '元素化学', tags: ['元素化学'], pattern: /元素周期|主族|过渡金属|卤素|碱金属|碱土金属|稀有气体|氮族|氧族|碳族/i, points: ['元素化合物性质'] },
    { chapter: '化学实验', tags: ['化学实验'], pattern: /实验|滴定|蒸馏|萃取|除杂|检验|误差|NMR|红外|质谱|XRD|色谱/i, points: ['实验操作与现象'] }
  ], { tips: { review: '先写电子排布/杂化或配平结果，再核对条件与守恒；化学式与电荷要完整。', ai: '化学式、离子电荷、配平系数、电子排布与杂化必须用标准 LaTeX/mhchem；不得漏写上下标、状态符号与电荷。' } }),

  '数学': P('数学', [
    '函数', '极限', '连续', '导数', '微分', '积分', '不定积分', '定积分', '级数', '收敛', '发散', '泰勒', '洛必达',
    '偏导数', '全微分', '重积分', '曲线积分', '矩阵', '行列式', '向量', '特征值', '特征向量', '线性方程组', '秩',
    '概率', '期望', '方差', '分布', '正态分布', '贝叶斯', '条件概率', '统计', '回归', '假设检验', '不等式', '数列',
    '数学归纳法', '解析几何', '圆锥曲线', '椭圆', '双曲线', '抛物线', '微分方程', '通解', '特解', '傅里叶', '拉普拉斯'
  ], [
    { chapter: '极限与微积分', tags: ['微积分'], pattern: /极限|导数|微分|积分|级数|泰勒|洛必达|偏导|连续|中值定理|不定积分|定积分/i, points: ['极限与微积分'] },
    { chapter: '线性代数', tags: ['线性代数'], pattern: /矩阵|行列式|特征值|特征向量|线性方程组|向量空间|秩|正交|相似对角化/i, points: ['矩阵与线性变换'] },
    { chapter: '概率统计', tags: ['概率统计'], pattern: /概率|期望|方差|分布|贝叶斯|条件概率|统计|回归|假设检验|置信区间/i, points: ['随机变量与概率分布'] },
    { chapter: '解析几何', tags: ['解析几何'], pattern: /椭圆|双曲线|抛物线|圆锥曲线|直线方程|圆的方程|轨迹|焦点/i, points: ['曲线与方程'] },
    { chapter: '微分方程', tags: ['微分方程'], pattern: /微分方程|通解|特解|齐次|非齐次|初值问题|特征方程/i, points: ['微分方程求解'] },
    { chapter: '代数与推理', tags: ['代数'], pattern: /不等式|数列|数学归纳法|排列组合|二项式|复数|多项式/i, points: ['代数变形与推理'] }
  ], { tips: { review: '先写出关键公式与适用条件，再独立推导；最后检查定义域、边界与符号。', ai: '所有公式、上下标、分数、根号、矩阵与积分都用标准 LaTeX；推导步骤须逐步给出并说明每步依据。' } }),

  '物理': P('物理', [
    '物理', '质点', '位移', '速度', '加速度', '牛顿', '受力', '动量', '冲量', '能量守恒', '机械能', '动能', '势能',
    '摩擦力', '刚体', '转动', '角动量', '力矩', '电场', '电场强度', '电势', '磁场', '磁通量', '洛伦兹力', '安培力',
    '电阻', '电容', '电感', '欧姆定律', '基尔霍夫', '电磁感应', '波动', '干涉', '衍射', '折射', '全反射', '简谐运动',
    '热力学', '理想气体', '卡诺循环', '光子', '光电效应', '相对论', '量子', 'Archard', '磨损'
  ], [
    { chapter: '力学', tags: ['力学'], pattern: /质点|位移|速度|加速度|牛顿(?!环)|受力|动量|冲量|机械能|动能|势能|摩擦力|刚体|角动量|力矩|Archard|磨损/i, points: ['牛顿定律与力学模型'] },
    { chapter: '电磁学', tags: ['电磁学'], pattern: /电场|电势|磁场|磁通量|洛伦兹力|安培力|电阻|电容|电感|欧姆定律|基尔霍夫|电磁感应/i, points: ['电场与磁场'] },
    { chapter: '振动与波', tags: ['振动与波'], pattern: /简谐运动|振动|波动|干涉|衍射|折射|全反射|波长|频率|多普勒|牛顿环|薄膜干涉|空气薄膜/i, points: ['机械波与光波'] },
    { chapter: '热学', tags: ['热学'], pattern: /热力学|理想气体|卡诺循环|内能|热量|等温|绝热|熵增/i, points: ['热力学定律'] },
    { chapter: '近代物理', tags: ['近代物理'], pattern: /势阱|势垒|量子隧穿|波函数|归一化|德布罗意|物质波|波粒二象性|不确定关系|薛定谔|光子|光电效应|康普顿|黑体辐射|玻尔|氢原子|能级跃迁|相对论|长度收缩|时间膨胀|洛伦兹|质能方程|原子核|衰变|量子|μ子|缪子|介子|固有寿命|固有长度|接近光速|X\s*射线散射|散射光波长改变量/i, points: ['量子与相对论初步'] }
  ], { tips: { review: '先画受力/电路/过程示意图，列原始方程再代入数据；注意单位、方向和正负号。', ai: '公式与单位必须用 LaTeX；矢量方向、正负号、过程条件与边界要明确，计算题给出已知—求—解步骤。' } }),

  '生物': P('生物', [
    '生物', '细胞', '细胞膜', '细胞器', '线粒体', '叶绿体', '蛋白质', '核酸', 'DNA', 'RNA', '基因', '转录', '翻译',
    '复制', '酶', 'ATP', '光合作用', '呼吸作用', '有氧呼吸', '无氧呼吸', '遗传', '染色体', '减数分裂', '有丝分裂',
    '孟德尔', '基因突变', '内环境', '稳态', '神经调节', '反射弧', '激素', '免疫', '抗原', '抗体', '生态', '种群',
    '群落', '生态系统', '食物链', '能量流动', '物质循环', '进化', '自然选择'
  ], [
    { chapter: '细胞与代谢', tags: ['细胞代谢'], pattern: /细胞|细胞膜|细胞器|线粒体|叶绿体|酶|ATP|光合作用|呼吸作用|渗透|跨膜运输/i, points: ['细胞结构与代谢'] },
    { chapter: '遗传与进化', tags: ['遗传进化'], pattern: /DNA|RNA|基因|转录|翻译|复制|染色体|减数分裂|有丝分裂|孟德尔|遗传|突变|重组|进化|自然选择/i, points: ['遗传规律与分子基础'] },
    { chapter: '稳态与调节', tags: ['稳态调节'], pattern: /内环境|稳态|神经调节|反射弧|激素|免疫|抗原|抗体|血糖|体温|水盐/i, points: ['神经—体液—免疫调节'] },
    { chapter: '生态学', tags: ['生态学'], pattern: /生态|种群|群落|食物链|食物网|能量流动|物质循环|生物多样性/i, points: ['生态系统与稳定性'] },
    { chapter: '分子生物学', tags: ['分子生物学'], pattern: /PCR|质粒|限制酶|基因工程|表达载体|启动子|密码子|蛋白质结构/i, points: ['基因工程与分子技术'] }
  ], { tips: { review: '先判断结构、过程或调节层次，再用因果链复述：刺激→感受器→调节→效应；遗传题写出基因型与比例。', ai: '生物物质名、基因型、杂交符号、反应式与上下标正确书写；反应式与化学式用 LaTeX。' } }),

  '英语': P('英语', [
    '英语', 'grammar', 'tense', 'vocabulary', 'clause', 'sentence', 'phrase', 'noun', 'verb', 'adjective', 'adverb',
    'pronoun', 'preposition', 'conjunction', 'subject', 'predicate', 'object', 'attributive', 'object clause', 'subject clause',
    'relative clause', 'non-finite', 'infinitive', 'gerund', 'participle', 'passive voice', 'active voice', 'subjunctive',
    'reading', 'translation', 'writing', 'composition', '完形', '语法', '时态', '语态', '从句', '非谓语', '虚拟语气',
    '定语从句', '主语从句', '宾语从句', '状语从句', '定语', '状语', '单词', '词性', '固定搭配', '阅读理解', '写作', '翻译', '作文', '英语单词'
  ], [
    { chapter: '语法与句法', tags: ['语法'], pattern: /grammar|clause|sentence|subject|predicate|object|attributive|relative clause|名词性从句|定语从句|状语从句|句子成分|从句/i, points: ['英语句子结构'] },
    { chapter: '时态与语态', tags: ['时态'], pattern: /tense|voice|passive|active|时态|语态|现在完成|过去完成|进行时|将来时/i, points: ['动词时态与语态'] },
    { chapter: '非谓语与情态', tags: ['非谓语'], pattern: /non-finite|infinitive|gerund|participle|subjunctive|modal|非谓语|不定式|动名词|分词|虚拟语气|情态动词/i, points: ['非谓语动词与语气'] },
    { chapter: '词汇与搭配', tags: ['词汇'], pattern: /vocabulary|phrase|word|词性|单词|词义|搭配|近义词|辨析/i, points: ['词汇与固定搭配'] },
    { chapter: '阅读理解', tags: ['阅读'], pattern: /reading|reading comprehension|passage|paragraph|main idea|inference|阅读理解|段落|主旨|推理/i, points: ['阅读理解'] },
    { chapter: '写作与翻译', tags: ['写作'], pattern: /writing|composition|translation|essay|letter|写作|作文|翻译/i, points: ['书面表达与翻译'] }
  ], { tips: { review: '先找主谓宾与连接词，再判断时态/语态/非谓语；把错句改写成正确完整句并说明理由。', ai: '英文原文、选项与例句保持原拼写；语法术语中英对照，必要时用 $...$ 包裹结构标记，不要弄乱大小写或标点。' } }),

  '语文': P('语文', [
    '语文', '文言文', '文言', '古诗', '诗歌', '诗词', '鉴赏', '修辞', '成语', '病句', '论证', '议论文', '说明文',
    '记叙文', '散文', '小说', '阅读', '作文', '写作', '字音', '字形', '词语', '标点', '句子衔接', '默写', '翻译',
    '实词', '虚词', '通假字', '古今异义', '词类活用', '作者', '主旨', '意象', '意境', '表现手法', '论证方法'
  ], [
    { chapter: '古诗文阅读', tags: ['古诗文'], pattern: /文言文|文言|实词|虚词|通假字|古今异义|词类活用|翻译|古诗|诗歌|诗词|鉴赏|默写/i, points: ['文言实词与翻译'] },
    { chapter: '现代文阅读', tags: ['现代文阅读'], pattern: /现代文|散文|小说|记叙文|说明文|阅读|主旨|意象|意境|表现手法|段落作用/i, points: ['文本理解与赏析'] },
    { chapter: '语言文字运用', tags: ['语言文字'], pattern: /字音|字形|成语|病句|修辞|标点|句子衔接|词语|排序|仿写/i, points: ['字词语法与表达'] },
    { chapter: '写作与论证', tags: ['写作'], pattern: /议论文|论证|论点|论据|作文|写作|材料作文|驳论/i, points: ['议论文论证结构'] },
    { chapter: '文学常识', tags: ['文学常识'], pattern: /作者|朝代|诗人|文学常识|名著|体裁/i, points: ['文学文化常识'] }
  ], { tips: { review: '先回到原文定位词句，再按“手法—内容—效果—情感/主旨”组织答案；作文素材记清论据与适用范围。', ai: '保留原文引用与标点；诗歌鉴赏、文言翻译按要点分条作答，引用原文用引号，不要改写原句。' } }),

  '政治': P('政治', [
    '政治', '经济生活', '经济与社会', '政治与法治', '哲学', '文化生活', '哲学与文化', '国际政治', '当代国际', '法律',
    '法治', '民主', '政府', '全国人大', '人大', '政协', '政党', '公民', '权利', '义务', '价值观', '唯物论', '辩证法',
    '认识论', '历史唯物主义', '商品', '货币', '价值规律', '市场经济', '宏观调控', '财政', '税收', '财政政策', '货币政策',
    '分配', '社会保障', '文化自信', '文化传承', '逻辑', '演绎推理', '归纳推理', '合同', '侵权', '诉讼', '仲裁'
  ], [
    { chapter: '经济与社会', tags: ['经济'], pattern: /商品|货币|价值规律|市场经济|宏观调控|财政|税收|货币政策|分配|社会保障|经济发展|消费|企业|市场/i, points: ['基本经济制度与市场经济'] },
    { chapter: '政治与法治', tags: ['政治法治'], pattern: /民主|法治|政府|全国人大|人大|政协|政党|公民|权利|义务|依法治国|党的领导|基层群众自治/i, points: ['国家治理与法治建设'] },
    { chapter: '哲学与文化', tags: ['哲学文化'], pattern: /哲学|唯物论|辩证法|认识论|历史唯物主义|价值观|文化自信|文化传承|文化创新|矛盾|规律/i, points: ['马克思主义哲学与文化观'] },
    { chapter: '当代国际政治与经济', tags: ['国际政治'], pattern: /国际政治|国际关系|主权|联合国|世界多极化|经济全球化|人类命运共同体|外交/i, points: ['国际关系与经济全球化'] },
    { chapter: '法律与生活', tags: ['法律生活'], pattern: /合同|侵权|诉讼|仲裁|民事|刑事|婚姻|继承|劳动法|法律责任/i, points: ['民事权利与法律救济'] },
    { chapter: '逻辑与思维', tags: ['逻辑思维'], pattern: /逻辑|演绎推理|归纳推理|类比推理|三段论|假言|概念|辩证思维|创新思维/i, points: ['形式逻辑与辩证思维'] }
  ], { tips: { review: '先判断设问主体与知识模块（经济/政治/文化/哲学/法律），再按“原理+材料+结论”作答，术语要用教材原话。', ai: '政治学科术语要规范准确；主观题答案按要点分条，每条使用“原理表述＋材料分析”结构，不得编造政策或法律条文。' } }),

  '历史': P('历史', [
    '历史', '古代史', '近代史', '现代史', '朝代', '夏商周', '春秋', '战国', '秦朝', '汉朝', '唐朝', '宋朝', '元朝',
    '明朝', '清朝', '鸦片战争', '辛亥革命', '五四运动', '抗日战争', '新中国成立', '改革开放', '工业革命', '文艺复兴',
    '新航路', '启蒙运动', '法国大革命', '十月革命', '冷战', '一战', '二战', '史料', '文献', '考古', '变法', '商鞅变法',
    '科举制', '郡县制', '宗法制', '分封制', '民族资本主义', '洋务运动', '戊戌变法', '新文化运动', '经济大危机', '罗斯福新政'
  ], [
    { chapter: '中国古代史', tags: ['中国古代史'], pattern: /夏商周|春秋|战国|秦朝|汉朝|唐朝|宋朝|元朝|明朝|清朝|分封制|宗法制|郡县制|科举制|商鞅变法|古代/i, points: ['古代政治制度与社会经济'] },
    { chapter: '中国近现代史', tags: ['中国近现代史'], pattern: /鸦片战争|辛亥革命|五四运动|抗日战争|改革开放|洋务运动|戊戌变法|新文化运动|民族资本主义|新中国成立|近代|现代/i, points: ['近代化探索与民族复兴'] },
    { chapter: '世界古代史', tags: ['世界古代史'], pattern: /古希腊|罗马|雅典民主|城邦|中世纪|阿拉伯帝国|古代文明|新航路|文艺复兴/i, points: ['古代文明与交流'] },
    { chapter: '世界近现代史', tags: ['世界近现代史'], pattern: /工业革命|启蒙运动|法国大革命|十月革命|冷战|一战|二战|罗斯福新政|经济大危机|资本主义|社会主义|殖民/iv, points: ['世界现代化进程'] },
    { chapter: '史料实证', tags: ['史料实证'], pattern: /史料|文献|考古|出土|碑刻|档案|实证|一手史料|二手史料/i, points: ['史料解读与史学方法'] }
  ], { tips: { review: '按“时间—背景—事件—影响—评价”梳理，区分直接原因/根本原因与积极/消极影响，做到史论结合。', ai: '时间、人物、事件、条约与历史概念名称必须准确；引用史料时标明出处，不虚构史实或年代。' } }),

  '地理': P('地理', [
    '地理', '地球', '经纬', '经纬网', '大气', '大气环流', '气压带', '风带', '气候', '季风', '洋流', '水循环', '地貌',
    '板块', '地震', '火山', '等高线', '地形', '土壤', '植被', '自然带', '人口', '城市', '城市化', '农业', '工业',
    '交通', '旅游', '区域', '区域发展', '资源', '环境', '可持续发展', '荒漠化', '水土流失', '盐碱化', 'GIS', 'RS',
    '遥感', '卫星导航', '热力环流', '地转偏向力', '太阳高度角'
  ], [
    { chapter: '自然地理', tags: ['自然地理'], pattern: /大气|气压带|风带|气候|季风|洋流|水循环|地貌|板块|地震|火山|等高线|地形|土壤|植被|自然带|热力环流|太阳高度/i, points: ['自然地理过程与要素'] },
    { chapter: '人文地理', tags: ['人文地理'], pattern: /人口|城市|城市化|农业|工业|交通|旅游|区位|服务|文化/i, points: ['人文地理区位与发展'] },
    { chapter: '区域地理', tags: ['区域地理'], pattern: /区域|区域发展|流域|荒漠化|水土流失|盐碱化|资源|可持续发展|产业转移|西气东输|南水北调/i, points: ['区域认识与可持续发展'] },
    { chapter: '地图与地理信息技术', tags: ['地理信息技术'], pattern: /GIS|RS|遥感|卫星导航|GPS|北斗|地图|比例尺|等值线|坐标/i, points: ['地图判读与空间技术'] }
  ], { tips: { review: '先在脑中定位区域/尺度，再按“自然+人文+可持续”多角度分析；因果链用箭头写清，术语要准确。', ai: '地理术语与方向要准确；涉及地图、坐标、气候图表时说明判读步骤，评分要点用分条列表。' } }),

  '计算机': P('计算机', [
    '计算机', '算法', '复杂度', '时间复杂度', '空间复杂度', '指针', '递归', '链表', '栈', '队列', '树', '二叉树',
    '图', '哈希', '排序', '查找', '二分', '动态规划', '贪心', '数据库', 'SQL', '关系模型', '进程', '线程', '操作系统',
    '内存管理', '死锁', 'TCP', 'UDP', 'HTTP', '网络协议', 'IP', '路由', '编码', '补码', '原码', '体系结构', '寄存器',
    '编译原理', '面向对象', 'Java', 'Python', 'C++', '代码', '程序'
  ], [
    { chapter: '数据结构与算法', tags: ['数据结构算法'], pattern: /算法|复杂度|递归|链表|栈|队列|树|二叉树|图|哈希|排序|查找|二分|动态规划|贪心/i, points: ['数据结构与算法分析'] },
    { chapter: '计算机网络', tags: ['计算机网络'], pattern: /TCP|UDP|HTTP|网络协议|IP|路由|子网|拥塞|三次握手|DNS/i, points: ['网络分层与协议'] },
    { chapter: '操作系统', tags: ['操作系统'], pattern: /进程|线程|操作系统|内存管理|死锁|调度|虚拟内存|信号量|文件系统/i, points: ['操作系统原理'] },
    { chapter: '数据库', tags: ['数据库'], pattern: /数据库|SQL|关系模型|事务|索引|范式|主键|外键|查询优化/i, points: ['关系数据库与 SQL'] },
    { chapter: '计算机组成', tags: ['计算机组成'], pattern: /补码|原码|反码|体系结构|寄存器|指令|cache|流水线|总线/i, points: ['数据表示与组成原理'] },
    { chapter: '编程语言', tags: ['编程语言'], pattern: /面向对象|Java|Python|C\+\+|C语言|代码|程序|指针|异常|类与对象|函数/i, points: ['程序设计基础'] }
  ], { tips: { review: '先口述算法/机制的核心不变量与边界条件，再写伪代码或关键步骤；复杂度与异常情况要检查。', ai: '代码使用代码块并标注语言；时间复杂度写为 $O(n\\log n)$ 等 LaTeX；解释每条关键语句和边界条件。' } }),

  '专业课': P('专业课', [
    '专业课', '机械设计', '机械原理', '材料力学', '理论力学', '电工学', '电路分析', '模拟电子', '数字电子', '信号与系统',
    '自动控制', '控制系统', '传递函数', 'PID', '工程热力学', '流体力学', '传热学', '材料科学', '金属材料', '微观经济学',
    '宏观经济学', '管理学', '会计学', '财务管理', '市场营销', '统计学原理', '运筹学', '结构力学', '土力学', '建筑构造'
  ], [
    { chapter: '机械与材料', tags: ['机械材料'], pattern: /机械设计|机械原理|材料力学|理论力学|结构力学|土力学|材料科学|金属材料|强度|刚度|应力|应变|轴|齿轮/i, points: ['工程力学与机械设计'] },
    { chapter: '电子电气与信号', tags: ['电子电气'], pattern: /电工学|电路分析|模拟电子|数字电子|信号与系统|自动控制|传递函数|PID|反馈|放大器|逻辑门|傅里叶变换/i, points: ['电路与控制系统'] },
    { chapter: '经济管理', tags: ['经济管理'], pattern: /微观经济学|宏观经济学|管理学|会计学|财务管理|市场营销|运筹学|供求|弹性|成本|利润|现金流|资产负债表/i, points: ['经济管理基础'] },
    { chapter: '工程热物理与流体', tags: ['热流'], pattern: /工程热力学|流体力学|传热学|流量|粘度|雷诺数|导热|对流|辐射|热机/i, points: ['热流科学基础'] }
  ], { tips: { review: '先画结构/电路/流程框图并列出已知量与假设，再按专业公式推导；注意单位制与工程近似条件。', ai: '按专业课规范书写公式、符号与单位；计算题写清假设、步骤、结果与单位，涉及图表时说明依据。' } }),

  '其他': P('其他', [
    '学习笔记', '通识', '综合', '论文', '研究方法', '文献综述', '实验记录', '读书笔记'
  ], [
    { chapter: '通识与跨学科', tags: ['通识'], pattern: /学习笔记|通识|综合|论文|研究方法|文献综述|实验记录|读书笔记/i, points: ['跨学科学习'] }
  ], { tips: { review: '先用一句话复述核心问题，再写出已知、依据与结论；检查是否有未验证的假设。', ai: '结构清晰、分点作答；将涉及数学或化学的符号统一写成标准 LaTeX。' } }),
}


// V11.3.2：补充高频学科信号词（兼容初高中与大学课程）
const EXTRA_KEYWORDS = {
  '化学': ['化学键', '共价键', '离子键', '金属键', '电负性', '反应热', '燃烧热', '中和热', '盖斯定律', '化学平衡常数', '平衡转化率', '盐类水解', '原电池反应', '电解', '阳极', '阴极', '配离子', '内轨型', '外轨型', '轨道杂化', '价层电子对互斥', '分子极性', '氢键', '范德华力', '晶体类型', '同系物', '同分异构体', '卤代烃', '芳香烃', '醇羟基', '羧基', '酯基', '醛基', '肽键', '纳米材料', '复合材料', '材料化学', '晶体结构', 'XRD', '微观结构', '相变', '合金', '陶瓷', '聚合物', '材料性能', '热处理'],
  '数学': ['极限存在', '导数定义', '切线斜率', '单调区间', '极值点', '拐点', '不定积分表', '定积分应用', '二重积分', '三重积分', '曲线积分', '曲面积分', '幂级数', '收敛半径', '傅里叶级数', '行列式性质', '矩阵乘法', '逆矩阵', '伴随矩阵', '向量组的秩', '基础解系', '正交变换', '随机事件', '古典概型', '全概率公式', '离散型随机变量', '连续型随机变量', '数学期望', '方差性质', '协方差', '总体与样本', '统计量', '参数估计', '假设检验', '回归方程'],
  '物理': ['参考系', '运动学', '匀变速', '平抛运动', '圆周运动', '万有引力', '机械振动', '机械波', '波速', '波函数', '光程差', '相干光', '偏振光', '马吕斯定律', '静电场', '电势能', '电位移', '电容串联', '电容并联', '磁矩', '霍尔效应', '自感', '互感', '磁场能量', 'RC电路', 'RLC电路', '热机效率', '热力学过程', '绝热过程', '麦克斯韦速率分布', '黑体辐射', '康普顿效应', '玻尔理论', '德布罗意波', '不确定关系', '薛定谔方程'],
  '生物': ['细胞呼吸', '酶活性', 'ATP水解', '光合色素', '光反应', '暗反应', '细胞周期', '有丝分裂', '减数分裂', '同源染色体', '等位基因', '基因型', '表现型', '伴性遗传', 'DNA复制', '遗传密码', '中心法则', '基因重组', '染色体变异', '内环境稳态', '神经冲动', '突触', '体液调节', '免疫调节', '特异性免疫', '种群密度', '群落演替', '生态系统稳定性'],
  '英语': ['时态', '语态', '虚拟语气', '非谓语动词', '定语从句', '状语从句', '名词性从句', '宾语从句', '主语从句', '表语从句', '同位语从句', '完形填空', '阅读理解', '语法填空', '短文改错', '书面表达', '七选五', '单词拼写', '固定搭配', '词汇辨析'],
  '语文': ['文言实词', '文言虚词', '通假字', '古今异义', '词类活用', '特殊句式', '文言翻译', '古诗鉴赏', '名句默写', '现代文阅读', '文学类文本', '实用类文本', '论述类文本', '语言文字运用', '成语辨析', '病句修改', '仿写', '压缩语段', '材料作文', '任务驱动型作文'],
  '政治': ['商品', '货币', '价值规律', '市场经济', '宏观调控', '财政', '税收', '货币政策', '社会保障', '新发展理念', '现代化经济体系', '高质量发展', '经济高质量发展', '人民民主', '依法治国', '法治政府', '法治社会', '唯物论', '辩证法', '认识论', '矛盾观', '矛盾分析法', '辩证思维', '历史唯物主义', '唯物史观', '社会存在', '社会意识', '生产力', '生产关系', '文化传承', '文化创新', '国际关系', '经济全球化', '合同', '侵权', '诉讼', '仲裁'],
  '历史': ['分封制', '宗法制', '郡县制', '科举制', '商鞅变法', '百家争鸣', '丝绸之路', '鸦片战争', '洋务运动', '戊戌变法', '辛亥革命', '新文化运动', '五四运动', '抗日战争', '新中国成立', '改革开放', '文艺复兴', '新航路开辟', '启蒙运动', '工业革命', '俄国十月革命', '冷战', '经济大危机', '罗斯福新政'],
  '地理': ['经纬网', '比例尺', '等高线', '等压线', '等温线', '热力环流', '大气环流', '气压带', '风带', '季风', '气候类型', '洋流', '水循环', '板块构造', '地质构造', '地貌', '自然带', '土壤', '人口迁移', '城市化', '农业区位', '工业区位', '交通区位', '区域发展', '荒漠化', '水土流失', '盐碱化', '可持续发展', '遥感', '地理信息系统'],
  '计算机': ['时间复杂度', '空间复杂度', '顺序表', '链表', '栈和队列', '二叉树', '平衡二叉树', '图的遍历', '哈希表', '排序算法', '二分查找', '动态规划', '贪心算法', '回溯算法', '分治算法', '关系模型', 'SQL语句', '事务', '索引', '范式', '进程调度', '线程同步', '死锁', '虚拟内存', '文件系统', 'TCP', 'UDP', 'HTTP', 'DNS', '路由协议', '三次握手', '补码', '指令系统', '流水线', '编译原理', '面向对象'],
  '专业课': ['平面机构', '自由度', '齿轮传动', '轴系', '强度理论', '弯曲应力', '扭转', '拉压', '节点电压法', '戴维南定理', '叠加定理', '正弦稳态', '三极管', '运算放大器', '逻辑门', '时序逻辑', '拉普拉斯变换', '系统函数', '根轨迹', '频域分析', '状态空间', '热力学第一定律', '传热系数', '雷诺数', '伯努利方程', '供求关系', '边际效用', '成本函数', '财务会计', '现金流量', '市场营销', '线性规划', '运输问题', '图解法']
}

// 强特征正则：对学科归属的判定权重远高于单个普通词，且能识别公式/符号/题型结构
const SUBJECT_STRONG = [
  { name: '化学', w: 2.6, pattern: /\\ce\{|(?:^|[^A-Za-z])(?:H2O|CO2|NaCl|NaOH|HCl|H2SO4|HNO3|NH3|CH4|C2H5OH|KMnO4|K2Cr2O7|Fe3\+|Cu2\+|Al3\+|SO4|NO3|CO3|NH4)(?:[^A-Za-z]|$)/i },
  { name: '化学', w: 2.2, pattern: /化学方程式|离子方程式|配平系数|物质的量|摩尔质量|气体摩尔体积|阿伏加德罗常数|元素周期律/ },
  { name: '化学', w: 1.7, pattern: /氧化还原|原电池|电解池|电极电势|能斯特|化学平衡|平衡常数|勒夏特列|溶度积|Ksp|盐类水解|缓冲溶液|滴定|焓变|熵变|吉布斯|活化能|阿伦尼乌斯/ },
  { name: '化学', w: 1.7, pattern: /配合物|配位键|配体|中心离子|配离子|杂化轨道|晶体场|分裂能|CFSE|电子排布|核外电子|同分异构|官能团|有机物|亲电|亲核|消除反应|取代反应|酯化|加聚|缩聚/ },
  { name: '物理', w: 2.3, pattern: /牛顿第?[一二三]定律|受力分析|动量守恒|机械能守恒|动能定理|简谐运动|简谐波|单摆|弹簧振子|转动惯量|角动量|刚体|质点运动|参照系|摩擦力/ },
  { name: '物理', w: 1.9, pattern: /电场强度|电势差|电势能|电容器|电通量|高斯定理|磁感应强度|磁通量|洛伦兹力|安培力|欧姆定律|基尔霍夫|电磁感应|法拉第|楞次定律|麦克斯韦方程组/ },
  { name: '物理', w: 1.8, pattern: /干涉条纹|衍射条纹|双缝干涉|单缝衍射|空气劈尖|光栅|薄膜干涉|牛顿环|折射率|全反射|偏振|焦距|透镜|光程差|狭缝/ },
  { name: '物理', w: 1.7, pattern: /理想气体|卡诺循环|热力学第?[一二三]定律|等温过程|绝热过程|等容过程|等压过程|内能|熵增|分子动理论|热机效率/ },
  { name: '物理', w: 1.9, pattern: /光电效应|光子|康普顿|德布罗意|波粒二象性|相对论|质能方程|长度收缩|时间膨胀|能级跃迁|原子核|放射性衰变|薛定谔|接近光速|X\s*射线散射|散射光波长改变量|康普顿散射|π\+?介子|介子/ },
  { name: '物理', w: 2.1, pattern: /一维无限深势阱|无限深势阱|势阱|势垒|量子隧穿|波函数归一化|归一化常数|德布罗意|物质波|波粒二象性|不确定关系|黑体辐射|玻尔理论|氢原子|μ子|缪子|固有寿命|固有长度/ },
  { name: '物理', w: 2.2, pattern: /μ子|缪子|固有寿命|固有长度|(?:光年.{0,60}(?:参考系|飞船|宇航员|火箭)|(?:参考系|飞船|宇航员|火箭).{0,60}光年)|(?:火箭|飞船|导弹|参考系|钟).{0,40}\d+(?:\.\d+)?\s*c\b|\d+(?:\.\d+)?\s*c\b.{0,40}(?:火箭|飞船|导弹|参考系|钟)/ },
  { name: '数学', w: 1.7, pattern: /极限|导数|微分|不定积分|定积分|重积分|曲线积分|曲面积分|级数|收敛|发散|泰勒|麦克劳林|洛必达|拉格朗日|中值定理|偏导数|全微分|梯度|散度|旋度|微分方程|通解|特解/ },
  { name: '数学', w: 2.3, pattern: /矩阵|行列式|特征值|特征向量|线性方程组|向量空间|线性相关|线性无关|向量组的秩|正交矩阵|相似对角化|二次型|初等变换|逆矩阵/ },
  { name: '数学', w: 2.1, pattern: /随机变量|概率分布|数学期望|方差|标准差|正态分布|二项分布|泊松分布|条件概率|贝叶斯|大数定律|中心极限定理|假设检验|置信区间|参数估计|协方差|相关系数/ },
  { name: '数学', w: 1.4, pattern: /椭圆|双曲线|抛物线|圆锥曲线|轨迹方程|圆的方程|数列|数学归纳法|排列组合|二项式定理|复数|不等式/ },
  { name: '生物', w: 1.9, pattern: /细胞膜|细胞器|线粒体|叶绿体|光合作用|呼吸作用|有氧呼吸|无氧呼吸|酶活性|ATP|DNA|RNA|基因|转录|翻译|染色体|减数分裂|有丝分裂|孟德尔|遗传定律|基因突变|内环境|稳态|反射弧|激素|免疫|抗原|抗体|生态|种群|群落|食物链|食物网|能量流动|物质循环|自然选择/ },
  { name: '英语', w: 2.3, pattern: /\b(?:reading comprehension|choose the (?:best|correct) answer|fill in the blank|according to the passage|grammar|vocabulary|cloze|translation|composition|subjunctive|relative clause|passive voice)\b/i },
  { name: '英语', w: 2.0, pattern: /完形填空|阅读理解|短文改错|语法填空|书面表达|单词拼写|英语作文|定语从句|状语从句|宾语从句|主语从句|非谓语动词|虚拟语气|现在完成时|被动语态/ },
  { name: '语文', w: 2.0, pattern: /文言文|文言实词|文言虚词|通假字|古今异义|词类活用|古诗鉴赏|诗歌鉴赏|意象|意境|表现手法|修辞手法|病句|成语|字音|字形|默写|名篇名句|议论文|记叙文|说明文|散文|小说阅读/ },
  { name: '政治', w: 1.8, pattern: /经济生活|经济与社会|政治与法治|文化生活|哲学与文化|生活与哲学|马克思主义|唯物论|辩证法|认识论|矛盾观|矛盾分析法|高质量发展|新发展理念|历史唯物主义|价值观|文化自信|全国人大|人民民主专政|依法治国|宏观调控|财政政策|货币政策|社会保障|市场经济|价值规律|国际关系|人类命运共同体|合同|侵权责任|诉讼|仲裁|演绎推理|归纳推理/ },
  { name: '历史', w: 1.8, pattern: /鸦片战争|甲午战争|辛亥革命|五四运动|抗日战争|洋务运动|戊戌变法|新文化运动|改革开放|商鞅变法|郡县制|科举制|宗法制|分封制|工业革命|文艺复兴|新航路开辟|启蒙运动|法国大革命|俄国十月革命|冷战|罗斯福新政|经济大危机|史料实证|一手史料|二手史料/ },
  { name: '地理', w: 1.8, pattern: /经纬网|大气环流|气压带|风带|季风|洋流|水循环|等高线|板块构造|地震带|火山|自然带|土壤|植被|热力环流|地转偏向力|太阳高度角|人口迁移|城市化|农业区位|工业区位|区域发展|可持续发展|荒漠化|水土流失|盐碱化|GIS|遥感|卫星导航|比例尺|等值线/ },
  { name: '计算机', w: 1.8, pattern: /时间复杂度|空间复杂度|动态规划|贪心算法|链表|二叉树|哈希表|栈和队列|递归|排序算法|二分查找|数据库|SQL|关系模型|进程调度|线程|死锁|内存管理|操作系统|TCP|UDP|HTTP|DNS|路由协议|三次握手|补码|原码|指令系统|体系结构|寄存器|编译原理|面向对象|Python|Java|C\+\+/i },
  { name: '专业课', w: 1.7, pattern: /机械设计|机械原理|材料力学|理论力学|结构力学|土力学|电工学|电路分析|节点电压法|戴维南定理|叠加定理|模拟电子|数字电子|信号与系统|自动控制|传递函数|PID|反馈控制|根轨迹|工程热力学|流体力学|传热学|雷诺数|伯努利方程|材料科学|金属材料|微观经济学|宏观经济学|管理学|会计学|财务管理|市场营销|运筹学|供求|弹性|现金流|资产负债表|强度理论|弯曲应力|齿轮/ }
]

// 子学科/细分方向画像：用于把宽泛基础学科映射到用户列表里的“线性代数 / 物理化学 / 马原”等具体学科
export const SUBJECT_SUBFIELDS = [
  { key: '线性代数', base: '数学', aliases: ['线性代数', '线代'], pattern: /矩阵|行列式|特征值|特征向量|线性方程组|向量空间|线性相关|线性无关|向量组的秩|初等变换|逆矩阵|伴随矩阵|正交矩阵|相似对角化|二次型|基础解系/ },
  { key: '概率论', base: '数学', aliases: ['概率论', '概率统计', '概率论与数理统计', '数理统计'], pattern: /随机事件|随机变量|概率分布|古典概型|条件概率|全概率公式|贝叶斯|数学期望|方差|标准差|正态分布|二项分布|泊松分布|大数定律|中心极限定理|假设检验|置信区间|参数估计|统计量|回归方程/ },
  { key: '高等数学', base: '数学', aliases: ['高等数学', '高数', '微积分', '数学分析'], pattern: /函数|极限|连续|导数|微分|不定积分|定积分|重积分|曲线积分|曲面积分|级数|泰勒|麦克劳林|洛必达|中值定理|偏导数|全微分|微分方程|傅里叶|拉普拉斯|梯度|散度|旋度/ },
  { key: '物理化学', base: '化学', aliases: ['物理化学', '物化'], pattern: /热力学第[一二三]定律|焓变|熵变|吉布斯|亥姆霍兹|化学势|活度|相律|相平衡|克拉佩龙|反应速率|阿伦尼乌斯|活化能|电导率|电极电势|能斯特|可逆电池|电动势|表面张力|吸附|胶体|分散体系|统计热力学|配分函数/ },
  { key: '有机化学', base: '化学', aliases: ['有机化学'], pattern: /有机物|官能团|同分异构|烃|烷烃|烯烃|炔烃|芳香烃|苯环|卤代烃|醇|酚|醚|醛|酮|羧酸|酯|酰胺|胺|加聚|缩聚|亲核|亲电|消除反应|取代反应|马氏规则|立体化学|手性|对映异构/ },
  { key: '分析化学', base: '化学', aliases: ['分析化学'], pattern: /滴定|容量分析|酸碱滴定|络合滴定|氧化还原滴定|重量分析|分光光度|色谱|质谱|红外光谱|NMR|核磁|原子吸收|标准偏差|有效数字|检出限|定量分析/ },
  { key: '结构化学', base: '化学', aliases: ['结构化学'], pattern: /量子力学|波函数|原子轨道|分子轨道|杂化轨道|VSEPR|价层电子对|晶体场|分裂能|CFSE|点群|对称性|晶胞|晶格|配位场|电子排布/ },
  { key: '无机化学', base: '化学', aliases: ['无机化学'], pattern: /元素周期|主族|副族|过渡金属|卤素|碱金属|碱土金属|稀有气体|配位|配合物|配体|中心离子|氧化还原|原电池|电解池|溶度积|Ksp|沉淀溶解/ },
  { key: '材料化学', base: '化学', aliases: ['材料化学', '材料科学'], pattern: /晶体结构|晶格|XRD|衍射|微观结构|相变|合金|陶瓷|聚合物|纳米材料|复合材料|材料性能|热处理/ },
  { key: '力学', base: '物理', aliases: ['力学', '理论力学', '工程力学'], pattern: /质点|位移|速度|加速度|牛顿|受力分析|动量|冲量|机械能|动能|势能|摩擦力|刚体|转动惯量|角动量|力矩|简谐运动|振动|Archard|磨损|拉格朗日|虚功/ },
  { key: '电磁学', base: '物理', aliases: ['电磁学', '电学'], pattern: /电场强度|电势|电势差|电容|电通量|高斯定理|磁场|磁感应强度|磁通量|洛伦兹力|安培力|电阻|欧姆定律|基尔霍夫|电磁感应|法拉第|楞次定律|麦克斯韦|电感/ },
  { key: '光学', base: '物理', aliases: ['光学', '波动光学'], pattern: /干涉|衍射|折射|全反射|偏振|双缝|光栅|薄膜干涉|牛顿环|空气劈尖|光程|焦距|透镜|狭缝|条纹间距|波长/ },
  { key: '热学', base: '物理', aliases: ['热学', '热力学'], pattern: /理想气体|热力学|卡诺循环|内能|热量|等温|绝热|等容|等压|熵增|分子动理论|麦克斯韦速率|压强/ },
  { key: '近代物理', base: '物理', aliases: ['近代物理', '量子力学', '原子物理'], pattern: /势阱|势垒|量子隧穿|波函数|归一化|光子|光电效应|康普顿|相对论|质能方程|洛伦兹变换|长度收缩|时间膨胀|量子|波粒二象性|德布罗意|物质波|原子核|衰变|能级跃迁|薛定谔|不确定关系|黑体辐射|玻尔|氢原子|μ子|缪子|介子|固有寿命|固有长度|光年|接近光速|X\s*射线散射|散射光波长改变量/ },
  { key: '马原', base: '政治', aliases: ['马原', '马克思主义基本原理'], pattern: /马克思主义|唯物史观|剩余价值|资本论|政治经济学|科学社会主义|辩证唯物主义|历史唯物主义/ },
  { key: '毛概', base: '政治', aliases: ['毛概', '毛泽东思想', '中国特色社会主义理论体系'], pattern: /毛泽东思想|新民主主义革命|社会主义改造|邓小平理论|三个代表|科学发展观|中国特色社会主义/ },
  { key: '习概', base: '政治', aliases: ['习概', '习近平新时代中国特色社会主义思想'], pattern: /习近平新时代中国特色社会主义思想|新时代|中国式现代化|新发展理念|全过程人民民主/ },
  { key: '近代史', base: '历史', aliases: ['近代史', '中国近现代史纲要', '近现代史'], pattern: /鸦片战争|辛亥革命|五四运动|抗日战争|新民主主义革命|洋务运动|戊戌变法|新文化运动|中国共产党成立/ },
  { key: '思修', base: '政治', aliases: ['思修', '思想道德与法治', '思想道德修养'], pattern: /理想信念|人生观|价值观|道德|法治意识|宪法|法律责任|职业道德|社会公德/ },
  { key: '数据结构与算法', base: '计算机', aliases: ['数据结构', '数据结构与算法', '算法'], pattern: /时间复杂度|空间复杂度|链表|栈|队列|二叉树|哈希表|排序|二分查找|动态规划|贪心|图遍历|递归/ },
  { key: '计算机网络', base: '计算机', aliases: ['计算机网络', '网络'], pattern: /TCP|UDP|HTTP|DNS|路由|子网|三次握手|拥塞控制|IP地址|网络协议/ },
  { key: '操作系统', base: '计算机', aliases: ['操作系统'], pattern: /进程|线程|死锁|调度|虚拟内存|信号量|文件系统|内存管理|页面置换/ },
  { key: '数据库', base: '计算机', aliases: ['数据库', '数据库原理'], pattern: /SQL|关系模型|事务|索引|范式|主键|外键|查询优化|关系代数/ },
  { key: '计算机组成', base: '计算机', aliases: ['计算机组成', '计算机组成原理', '体系结构'], pattern: /补码|原码|反码|体系结构|寄存器|指令|cache|流水线|总线/ },
  { key: '机械设计', base: '专业课', aliases: ['机械设计', '机械原理', '机械设计基础'], pattern: /平面机构|自由度|齿轮|轴系|轴承|机械原理|机械设计|强度理论|弯曲应力|扭转|拉压/ },
  { key: '电路', base: '专业课', aliases: ['电路', '电路分析', '电路原理'], pattern: /节点电压法|网孔电流法|戴维南定理|诺顿定理|叠加定理|正弦稳态|相量|三相电路|耦合电感|基尔霍夫/ },
  { key: '信号与系统', base: '专业课', aliases: ['信号与系统', '信号'], pattern: /傅里叶变换|拉普拉斯变换|Z变换|系统函数|卷积|采样定理|频域分析|系统响应/ },
  { key: '自动控制', base: '专业课', aliases: ['自动控制', '自动控制原理', '自控'], pattern: /传递函数|根轨迹|频域分析|状态空间|反馈控制|PID|稳定性判据|伯德图|奈奎斯特/ },
  { key: '工程热力学', base: '专业课', aliases: ['工程热力学'], pattern: /热力学第一定律|热力学第二定律|卡诺循环|朗肯循环|制冷循环|焓|熵|喷管/ },
  { key: '流体力学', base: '专业课', aliases: ['流体力学'], pattern: /雷诺数|伯努利方程|连续性方程|粘性|层流|湍流|流量|压降|边界层/ },
  { key: '材料力学', base: '专业课', aliases: ['材料力学', '材力'], pattern: /拉压|扭转|弯曲应力|剪切|强度理论|刚度|应变能|超静定|截面惯性矩/ },
  { key: '经济学', base: '专业课', aliases: ['微观经济学', '宏观经济学', '经济学'], pattern: /供求|边际效用|成本函数|完全竞争|垄断|GDP|通货膨胀|财政政策|货币政策|弹性/ },
  { key: '管理学', base: '专业课', aliases: ['管理学', '会计学', '财务管理', '市场营销'], pattern: /管理职能|组织结构|领导|激励|现金流|资产负债表|利润表|营销组合|市场细分/ }
]

// 把补充关键词并入画像（保持原画像对象可被直接访问）
for (const name of SUBJECT_NAMES) {
  const profile = SUBJECT_PROFILES[name]
  if (!profile || !EXTRA_KEYWORDS[name]) continue
  for (const kw of EXTRA_KEYWORDS[name]) if (!profile.keywords.includes(kw)) profile.keywords.push(kw)
}

const WORD_BOUNDARY_SUBJECTS = new Set(['英语', '计算机'])
const GENERIC_KEYWORD_WEIGHTS = { '物理': 0.7, '化学': 0.9, '数学': 0.75, '生物': 0.8, '英语': 0.7, '语文': 0.7, '政治': 0.8, '历史': 0.8, '地理': 0.8, '计算机': 0.8, '专业课': 0.4, '其他': 0.1, '学习笔记': 0.3 }
const compiled = []
for (const name of SUBJECT_NAMES) {
  const profile = SUBJECT_PROFILES[name]
  for (const kw of profile.keywords) {
    const lower = kw.toLowerCase()
    const useBoundary = WORD_BOUNDARY_SUBJECTS.has(name) && /^[a-z0-9 _-]+$/i.test(lower)
    compiled.push({ name, kw: lower, boundary: useBoundary, baseWeight: GENERIC_KEYWORD_WEIGHTS[kw] || 1 })
  }
}

function escapeRe(s) { return String(s).replace(/[.*+?^${}()|[\]\\]/g, '\\$&') }
function countRegex(raw, pattern) {
  try {
    const re = new RegExp(pattern.source, pattern.flags.includes('g') ? pattern.flags : pattern.flags + 'g')
    const m = raw.match(re)
    return m ? m.length : 0
  } catch (e) {
    try { return pattern.test(raw) ? 1 : 0 } catch (e2) { return 0 }
  }
}
function countKeyword(text, lowerText, item) {
  if (!item.kw) return 0
  if (item.kw === '物理') {
    // “物理化学”属于化学，不能给物理重复加分
    try {
      let n = 0, pos = 0
      const re = /物理(?!化学)/g
      let m
      while ((m = re.exec(lowerText)) && n < 3) { n++; if (re.lastIndex <= pos) re.lastIndex++; pos = re.lastIndex }
      return n
    } catch (e) {}
  }
  if (item.boundary) {
    try {
      const re = new RegExp('(^|[^a-z])' + escapeRe(item.kw) + '([^a-z]|$)', 'i')
      const m = lowerText.match(re)
      return m ? 1 : 0
    } catch (e) { return lowerText.includes(item.kw) ? 1 : 0 }
  }
  let n = 0, pos = 0
  while (true) {
    const i = lowerText.indexOf(item.kw, pos)
    if (i < 0) break
    n++; pos = i + item.kw.length
    if (n >= 3) break
  }
  return n
}

export function getSubjectProfile(subject) {
  const raw = String(subject || '').trim()
  if (SUBJECT_PROFILES[raw]) return SUBJECT_PROFILES[raw]
  // V11.0：自定义学科/大学学科映射到 12 学科画像（高等数学→数学、大学物理→物理等）
  const canon = canonicalSubjectName(raw)
  return SUBJECT_PROFILES[canon] || SUBJECT_PROFILES['其他']
}

const MODERN_PHYSICS_SIGNAL = /(?:势阱|势垒|量子隧穿|波函数|归一化|德布罗意|物质波|波粒二象性|不确定关系|薛定谔|光子|光电效应|康普顿|黑体辐射|玻尔|氢原子|能级跃迁|原子核|放射性|衰变|相对论|长度收缩|时间膨胀|洛伦兹|质能方程|μ子|缪子|介子|固有寿命|固有长度|光年|接近光速|X\s*射线散射|散射光波长改变量|(?:火箭|飞船|导弹|参考系|钟).{0,40}\d+(?:\.\d+)?\s*c\b|\d+(?:\.\d+)?\s*c\b.{0,40}(?:火箭|飞船|导弹|参考系|钟))/i
function chapterForRaw(raw, subject) {
  const profile = getSubjectProfile(subject)
  // 物理：近代物理信号优先于“波长/速度/能量”等通用词，避免德布罗意波、光电效应、相对论被归到振动与波或力学
  // V11.3.8：OCR 常把“德布罗意”等词在换行处拆开，追加去空白后的紧凑文本一起判断
  const compact = String(raw || '').replace(/\s+/g, '')
  if (profile.name === '物理' && (MODERN_PHYSICS_SIGNAL.test(raw) || MODERN_PHYSICS_SIGNAL.test(compact))) {
    const modern = (profile.chapters || []).find(r => r.chapter === '近代物理')
    if (modern) return { chapter: modern.chapter, tags: [...modern.tags], points: [...modern.points] }
  }
  let best = null, bestScore = 0
  for (let i = 0; i < (profile.chapters || []).length; i++) {
    const rule = profile.chapters[i]
    const n = countRegex(raw, rule.pattern)
    if (!n) continue
    // 命中多个信号词且规则越具体越优先；同分按原有顺序
    const score = n + (rule.pattern.source.length > 60 ? 0.15 : 0)
    if (score > bestScore) { bestScore = score; best = rule }
  }
  if (best) return { chapter: best.chapter, tags: [...best.tags], points: [...best.points] }
  return { chapter: '未分类', tags: [subject === '其他' ? '学习笔记' : subject], points: [] }
}

export function subjectAudit(text, opts = {}) {
  const raw = String(text || '')
  const title = String(opts.title || '')
  const lower = raw.toLowerCase()
  const scores = {}
  const evidence = {}
  const reasons = {}
  const add = (name, w, why) => {
    if (!SUBJECT_NAMES.includes(name)) return
    scores[name] = Math.round(((scores[name] || 0) + w) * 100) / 100
    if (why) {
      if (!reasons[name]) reasons[name] = []
      if (reasons[name].length < 8 && !reasons[name].includes(why)) reasons[name].push(why)
    }
  }
  for (const item of compiled) {
    const hit = countKeyword(raw, lower, item)
    if (!hit) continue
    let w = item.baseWeight * (hit > 1 ? 1 + 0.3 * (hit - 1) : 1)
    if (item.kw.length >= 4) w += 0.2
    add(item.name, w, item.kw)
    if (!evidence[item.name]) evidence[item.name] = []
    if (evidence[item.name].length < 6 && !evidence[item.name].includes(item.kw)) evidence[item.name].push(item.kw)
  }
  for (const rule of SUBJECT_STRONG) {
    const n = countRegex(raw, rule.pattern)
    if (n) {
      const w = rule.w * Math.min(2, 1 + 0.35 * (n - 1))
      add(rule.name, w, '强特征')
      if (!evidence[rule.name]) evidence[rule.name] = []
    }
  }
  // V11.3.2：子学科/细分方向名称本身（如“线性代数”“毛概”“电磁学”）也作为直接学科信号，
  // 避免只有标题或短文本（如“线性代数 矩阵”）时退回到“其他”。
  const aliasHitFields = {}
  for (const rule of SUBJECT_SUBFIELDS) {
    const names = [rule.key, ...(rule.aliases || [])].map(x => String(x || '').trim()).filter(Boolean)
    const hitTitle = names.some(a => a.length >= 2 && title.includes(a))
    const hitRaw = names.some(a => a.length >= 2 && raw.includes(a))
    if (!hitTitle && !hitRaw) continue
    aliasHitFields[rule.key] = true
    add(rule.base, hitTitle ? 2.6 : 1.6, '子学科名')
    if (!evidence[rule.base]) evidence[rule.base] = []
    if (evidence[rule.base].length < 6) evidence[rule.base].push(rule.key)
  }
  // 标题权重：标题中出现学科名/强特征时额外加分
  if (title) {
    const tLower = title.toLowerCase()
    for (const name of SUBJECT_NAMES) {
      if (name === '其他') continue
      if (tLower.includes(name.toLowerCase())) add(name, 2.2, '标题')
    }
    for (const rule of SUBJECT_STRONG) {
      if (rule.pattern.test(title)) add(rule.name, 1.2, '标题特征')
    }
  }
  // 语言/代码启发式
  if (raw.length >= 60) {
    const latin = (raw.match(/[A-Za-z]/g) || []).length
    const cjk = (raw.match(/[\u4e00-\u9fff]/g) || []).length
    if (latin > cjk * 2.5 && /\b(?:the|is|are|of|to|and|in|that|which|with|for)\b/i.test(raw)) add('英语', 1.6, '英文正文')
    if (/```|function\s+\w+\s*\(|def\s+\w+\s*\(|#include\s*<|SELECT\s+.+\s+FROM\s+/i.test(raw)) add('计算机', 2.0, '代码')
  }
  // 冲突消歧：历史唯物主义/政治经济学属于政治；物理化学属于化学
  if (/历史唯物主义|历史唯心主义/.test(raw)) { scores['历史'] = Math.max(0, (scores['历史'] || 0) - 1.5); add('政治', 1.2, '历史唯物主义') }
  if (/物理化学/.test(raw)) { add('化学', 1.2, '物理化学') }

  const ranked = Object.entries(scores).filter(([name]) => name !== '其他' && scores[name] > 0).sort((a, b) => b[1] - a[1] || SUBJECT_NAMES.indexOf(a[0]) - SUBJECT_NAMES.indexOf(b[0]))
  if (!ranked.length) {
    const fallback = '其他'
    return { subject: fallback, profileKey: fallback, confidence: 0.15, score: 0, margin: 0, ranked: [], evidence: [], reasons: [], subfield: null, subfieldKey: '', chapter: chapterForRaw(raw, fallback), profile: getSubjectProfile(fallback) }
  }
  let best = ranked[0][0]
  let score = ranked[0][1]
  // 子学科/细分方向：统计所有子方向证据，若某方向证据很强（或所属基础学科接近领先），以它所属基础学科为准。
  // 这样“XRD 衍射…纳米材料…复合材料…”会归到化学-材料化学，而不是被单个“衍射”带到物理-光学。
  let subfield = null, subfieldScore = 0
  for (const rule of SUBJECT_SUBFIELDS) {
    const n = countRegex(raw, rule.pattern)
    const aliasHit = !!aliasHitFields[rule.key] || (rule.aliases || []).some(a => a && (raw.includes(a) || title.includes(a)))
    let sc = n + (aliasHit ? 2 : 0)
    // 近代物理信号（德布罗意波/势阱/相对论运动学等）优先于“波长/速度/参考系”等通用词命中的光学或力学子方向
    if (rule.key === '近代物理' && (MODERN_PHYSICS_SIGNAL.test(raw) || MODERN_PHYSICS_SIGNAL.test(raw.replace(/\s+/g, '')))) sc += 2
    if (sc <= 0) continue
    if (sc > subfieldScore) { subfieldScore = sc; subfield = rule }
  }
  if (subfield && subfield.base !== best) {
    const baseScore = scores[subfield.base] || 0
    if (baseScore >= score * 0.55 || (subfieldScore >= 4 && subfieldScore >= score * 0.7)) {
      best = subfield.base
      score = Math.max(score, baseScore)
    }
  }
  if (subfield && subfield.base !== best) subfield = null
  const second = Math.max(0, ...ranked.filter(([name]) => name !== best).map(([, sc]) => sc))
  const margin = Math.max(0, score - second)
  const confidence = Math.max(0.3, Math.min(0.99, 0.4 + 0.13 * Math.min(score, 3.5) + 0.12 * Math.min(margin, 2.5)))
  return {
    subject: best,
    profileKey: best,
    confidence: Math.round(confidence * 100) / 100,
    score: Math.round(score * 100) / 100,
    margin: Math.round(margin * 100) / 100,
    ranked: ranked.slice(0, 5).map(([name, sc]) => [name, Math.round(sc * 100) / 100]),
    evidence: (evidence[best] || []).slice(0, 6),
    reasons: reasons[best] || [],
    subfield,
    subfieldKey: subfield ? subfield.key : '',
    chapter: chapterForRaw(raw, best),
    profile: getSubjectProfile(best)
  }
}

export function guessSubject(text, opts = {}) {
  return subjectAudit(text, opts).subject
}

export function chapterFor(text, subject) {
  const sub = subject || guessSubject(text)
  return chapterForRaw(String(text || ''), sub)
}

export function guessChapter(text, subject) {
  const sub = subject || guessSubject(text)
  return chapterForRaw(String(text || ''), sub).chapter
}

export function guessTags(text, subject) {
  const sub = subject || guessSubject(text)
  const profile = getSubjectProfile(sub)
  const raw = String(text || '')
  const scored = (profile.chapters || []).map((rule, i) => ({ rule, i, n: countRegex(raw, rule.pattern) })).filter(x => x.n > 0).sort((a, b) => b.n - a.n || a.i - b.i).slice(0, 3)
  const tags = []
  const points = []
  for (const { rule } of scored) {
    for (const tag of rule.tags) if (!tags.includes(tag)) tags.push(tag)
    for (const p of rule.points) if (!points.includes(p)) points.push(p)
  }
  // 保留旧的化学细分标签兼容
  if (sub === '化学') {
    const dict = [
      ['杂化方式', /杂化|dsp|d2sp3|sp3d2|sp3|sp2/i],
      ['电子排布', /电子构型|电子排布|3d\d|4s\d|未成对/i],
      ['氧化还原', /氧化|还原|化合价|电子守恒/i],
      ['电化学', /电极|电势|原电池|电解|能斯特/i],
      ['化学平衡', /勒夏特列|平衡常数|转化率|Ksp/i],
      ['物质结构', /量子数|波函数|原子轨道|电子云/i],
      ['热力学', /焓|熵|吉布斯|热效应/i]
    ]
    for (const [tag, re] of dict) if (re.test(raw) && !tags.includes(tag)) tags.push(tag)
  }
  if (!tags.length) tags.push(sub === '其他' ? '学习笔记' : sub)
  return tags.slice(0, 6)
}

// 把文本的识别结果映射到用户当前学科列表：支持细分方向、别名与自定义学科，且绝不返回列表外学科
export function pickSubjectForText(text, allowed = [], opts = {}) {
  const list = (Array.isArray(allowed) ? allowed : []).map(x => typeof x === 'string' ? x : (x && x.name)).map(x => String(x || '').trim()).filter(Boolean)
  const audit = (opts.audit && typeof opts.audit === 'object') ? opts.audit : subjectAudit(text, { title: opts.title || '' })
  if (!list.length) return audit.subject
  const explicit = String(opts.subject || '').trim()
  if (explicit && list.includes(explicit)) return explicit
  const raw = String(text || '')
  const title = String(opts.title || '')
  const base = audit.subject
  const baseKnown = base !== '其他'
  const sub = audit.subfield
  const subKeys = sub ? [sub.key, ...(sub.aliases || [])].map(x => String(x).trim()).filter(Boolean) : []
  const scores = list.map((name, idx) => {
    let sc = 0
    const tokens = [name, ...(SUBJECT_NAME_ALIASES[name] || [])].map(x => String(x).trim()).filter(Boolean)
    const nameBase = canonicalSubjectName(name)
    // 文本/标题直接出现用户已有学科名或别名（自定义学科也能命中）
    if (name && name !== '其他') {
      if (title.includes(name)) sc += 10
      if (raw.includes(name)) sc += 5
    }
    for (const t of tokens) {
      if (t.length < 2 || t === name) continue
      if (title.includes(t)) sc += 3.5
      if (raw.includes(t)) sc += 1.8
    }
    // 基础学科加分只在识别到真实基础学科时生效，避免“其他”抢走自定义学科或空文本
    if (baseKnown) {
      if (name === base) sc += 8
      else if (nameBase === base && base !== '其他') sc += 4
      if (name === '大学' + base) sc += 1
      if (name === base) sc += 2
    } else if (nameBase === '其他' && name !== '其他') {
      // 完全未知内容 + 唯一自定义学科：作为弱先验，低于任何真实文本命中
      sc += 0.2
    }
    if (sub && baseKnown) {
      if (name === sub.key) sc += 12
      else if (subKeys.some(k => k && (name.includes(k) || (name.length >= 2 && k.includes(name))))) sc += 9
    }
    return { name, idx, sc }
  })
  const best = scores.slice().sort((a, b) => b.sc - a.sc || a.idx - b.idx)[0]
  if (best && best.sc > 0.5) return best.name
  // 文本无信号时，若基础学科能映射到列表内别名，再尝试一次
  if (baseKnown) {
    const fallback = list.find(n => canonicalSubjectName(n) === base)
    if (fallback) return fallback
  }
  // 用户只保留了一个自定义学科（+“其他”）时，没有“其他”明确信号就把资料归到该自定义学科
  const customOnly = list.filter(n => n !== '其他' && canonicalSubjectName(n) === '其他')
  if (customOnly.length === 1 && raw.trim().length >= 6 && !/学习计划|错题复盘|读书笔记|学习笔记|通识|待办|复盘方法/.test(raw)) return customOnly[0]
  return list.includes('其他') ? '其他' : list[0]
}

export function subjectTips(subject) {
  return getSubjectProfile(subject).tips || {}
}

export function subjectPromptHint(subject) {
  const p = getSubjectProfile(subject)
  return `学科：${p.name}。${p.tips.ai} 标签优先使用：${p.chapters.map(c => c.chapter).join('、')} 之一作为 chapter。`
}

export function subjectListSummary() {
  return SUBJECT_NAMES.map(name => ({ name, chapters: SUBJECT_PROFILES[name].chapters.map(c => c.chapter), keywordCount: SUBJECT_PROFILES[name].keywords.length }))
}

export function subjectNameForText(text) { return guessSubject(text) }
