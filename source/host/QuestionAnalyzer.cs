using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// V10.2-M local question structure analyzer (M5). Splits OCR text / note text into
/// stem, options, user answer, correct answer + analysis, follow-up questions, knowledge
/// points, common mistakes, derived questions, formulas and repeated knowledge points.
/// Purely local and deterministic; original wording is preserved.
/// </summary>
static class QuestionAnalyzer
{
    static readonly string[][] KnowledgeRules = new string[][] {
        new string[] { "配合物结构与杂化", "化学", "配位化学", @"配合物|配位键|配体|中心离子|内轨|外轨|\[[A-Z][a-z]?\([^\]\r\n]{1,24}\)[^\]]*\]" },
        new string[] { "晶体场理论", "化学", "配位化学", @"晶体场|分裂能|高自旋|低自旋|t2g|e_g|eg\b|CFSE|场强" },
        new string[] { "杂化轨道与分子构型", "化学", "物质结构", @"杂化轨道|sp3|sp2|dsp2|d2sp3|sp3d2|VSEPR|价层电子对|几何构型|空间构型|分子构型" },
        new string[] { "分子轨道理论", "化学", "物质结构", @"分子轨道|键级|成键轨道|反键轨道|σ|π|大π键|Π\d|离域" },
        new string[] { "核外电子排布", "化学", "物质结构", @"电子排布|电子构型|洪特|泡利|构造原理|3d\d+|4s\d+|1s2|2p6" },
        new string[] { "化学平衡", "化学", "化学原理", @"化学平衡|平衡常数|勒夏特列|转化率|K°|Ksp|平衡移动" },
        new string[] { "电化学", "化学", "化学原理", @"电化学|电极|原电池|电解池|电动势|能斯特|E°|φ°|阳极|阴极" },
        new string[] { "氧化还原反应", "化学", "化学原理", @"氧化还原|化合价|氧化剂|还原剂|氧化数|歧化" },
        new string[] { "化学键与电负性", "化学", "物质结构", @"化学键|离子键|共价键|电负性|极性|键能|键长" },
        new string[] { "溶液化学", "化学", "化学原理", @"溶液|浓度|pH|缓冲|水解|沉淀溶解|溶度积|滴定" },
        new string[] { "化学热力学", "化学", "化学原理", @"热力学|焓|熵|吉布斯|ΔG|ΔH|ΔS|盖斯定律" },
        new string[] { "化学动力学", "化学", "化学原理", @"动力学|反应速率|速率常数|活化能|阿伦尼乌斯" },
        new string[] { "元素化学", "化学", "元素化学", @"元素周期|主族|过渡金属|镧系|锕系|卤素|碱金属|碱土金属|稀有气体" },
        new string[] { "有机化学", "化学", "有机化学", @"有机|官能团|同分异构|烃|醇|醛|酮|羧酸|酯|苯环" },
        new string[] { "化学实验与表征", "化学", "实验化学", @"实验|误差|光谱|红外|核磁|NMR|质谱|色谱|XRD|滴定管" },
        new string[] { "极限与微积分", "数学", "高等数学", @"极限|导数|微分|积分|级数|泰勒|洛必达|偏导" },
        new string[] { "概率与统计", "数学", "概率统计", @"概率|分布|期望|方差|贝叶斯|假设检验|回归" },
        new string[] { "线性代数", "数学", "线性代数", @"矩阵|特征值|特征向量|行列式|线性方程组|秩" },
        new string[] { "力学与磨损模型", "物理", "力学", @"Archard|磨损|动量|刚体|受力|牛顿|能量守恒|摩擦力|加速度|刚体转动" },
        new string[] { "电磁学", "物理", "电磁学", @"电场|电势|磁场|磁通量|洛伦兹力|安培力|欧姆定律|基尔霍夫|电磁感应|电容|电感" },
        new string[] { "振动与波", "物理", "振动与波", @"简谐运动|振动|波动|干涉|衍射|折射|全反射|波长|多普勒" },
        new string[] { "热学", "物理", "热学", @"热力学|理想气体|卡诺循环|内能|等温|绝热|熵增" },
        new string[] { "近代物理", "物理", "近代物理", @"光子|光电效应|相对论|量子|原子核|衰变|能级跃迁" },
        new string[] { "化学用语", "化学", "化学用语", @"反应方程式|配平|离子方程式|化学方程式|→|->" },
        new string[] { "细胞与代谢", "生物", "细胞与代谢", @"细胞|细胞膜|细胞器|线粒体|叶绿体|酶|ATP|光合作用|呼吸作用|渗透|跨膜运输" },
        new string[] { "遗传与进化", "生物", "遗传与进化", @"DNA|RNA|基因|转录|翻译|染色体|减数分裂|有丝分裂|孟德尔|遗传|突变|进化|自然选择" },
        new string[] { "稳态与调节", "生物", "稳态与调节", @"内环境|稳态|神经调节|反射弧|激素|免疫|抗原|抗体|血糖|体温|水盐" },
        new string[] { "生态学", "生物", "生态学", @"生态|种群|群落|食物链|食物网|能量流动|物质循环|生物多样性" },
        new string[] { "分子生物学技术", "生物", "分子生物学", @"PCR|质粒|限制酶|基因工程|表达载体|启动子|密码子" },
        new string[] { "英语语法与句法", "英语", "语法与句法", @"grammar|clause|sentence|subject clause|relative clause|定语从句|状语从句|宾语从句|主语从句|句子成分" },
        new string[] { "时态与语态", "英语", "时态与语态", @"tense|passive voice|active voice|时态|语态|现在完成|过去完成|进行时|将来时" },
        new string[] { "非谓语与语气", "英语", "非谓语与情态", @"non-finite|infinitive|gerund|participle|subjunctive|modal|非谓语|不定式|动名词|分词|虚拟语气" },
        new string[] { "词汇与阅读", "英语", "词汇与搭配", @"vocabulary|reading comprehension|main idea|inference|完形|阅读理解|词义辨析|固定搭配" },
        new string[] { "写作与翻译", "英语", "写作与翻译", @"writing|composition|translation|essay|写作|作文|翻译" },
        new string[] { "古诗文阅读", "语文", "古诗文阅读", @"文言文|文言|实词|虚词|通假字|古今异义|词类活用|古诗|诗歌|诗词|鉴赏|默写" },
        new string[] { "现代文阅读", "语文", "现代文阅读", @"现代文|散文|小说|记叙文|说明文|主旨|意象|意境|表现手法|段落作用" },
        new string[] { "语言文字运用", "语文", "语言文字运用", @"字音|字形|成语|病句|修辞|标点|句子衔接|词语|排序|仿写" },
        new string[] { "议论文写作", "语文", "写作与论证", @"议论文|论证|论点|论据|材料作文|驳论" },
        new string[] { "经济与社会", "政治", "经济与社会", @"商品|货币|价值规律|市场经济|宏观调控|财政|税收|货币政策|社会保障|消费|企业" },
        new string[] { "政治与法治", "政治", "政治与法治", @"民主|法治|政府|全国人大|政协|政党|公民|权利|义务|依法治国|基层群众自治" },
        new string[] { "哲学与文化", "政治", "哲学与文化", @"哲学|唯物论|辩证法|认识论|历史唯物主义|价值观|文化自信|文化传承|矛盾|规律" },
        new string[] { "当代国际政治", "政治", "当代国际政治与经济", @"国际政治|国际关系|主权|联合国|世界多极化|经济全球化|人类命运共同体|外交" },
        new string[] { "法律与生活", "政治", "法律与生活", @"合同|侵权|诉讼|仲裁|民事|刑事|婚姻|继承|劳动法|法律责任" },
        new string[] { "逻辑与思维", "政治", "逻辑与思维", @"演绎推理|归纳推理|类比推理|三段论|假言|辩证思维|创新思维|形式逻辑" },
        new string[] { "中国古代史", "历史", "中国古代史", @"夏商周|春秋|战国|秦朝|汉朝|唐朝|宋朝|元朝|明朝|清朝|分封制|宗法制|郡县制|科举制|商鞅变法" },
        new string[] { "中国近现代史", "历史", "中国近现代史", @"鸦片战争|辛亥革命|五四运动|抗日战争|改革开放|洋务运动|戊戌变法|新文化运动|民族资本主义|新中国成立" },
        new string[] { "世界史", "历史", "世界近现代史", @"古希腊|罗马|雅典民主|中世纪|工业革命|文艺复兴|新航路|启蒙运动|法国大革命|十月革命|冷战|一战|二战|罗斯福新政" },
        new string[] { "史料实证", "历史", "史料实证", @"史料|文献|考古|出土|碑刻|档案|一手史料|二手史料|实证" },
        new string[] { "自然地理", "地理", "自然地理", @"大气|气压带|风带|气候|季风|洋流|水循环|地貌|板块|地震|火山|等高线|地形|土壤|植被|自然带|热力环流" },
        new string[] { "人文地理", "地理", "人文地理", @"人口|城市|城市化|农业|工业|交通|旅游|区位|服务|文化区" },
        new string[] { "区域地理", "地理", "区域地理", @"区域|区域发展|流域|荒漠化|水土流失|盐碱化|资源|可持续发展|产业转移|西气东输|南水北调" },
        new string[] { "地理信息技术", "地理", "地图与地理信息技术", @"GIS|RS|遥感|卫星导航|GPS|北斗|地图|比例尺|等值线" },
        new string[] { "数据结构与算法", "计算机", "数据结构与算法", @"算法|复杂度|递归|链表|栈|队列|二叉树|哈希|排序|查找|二分|动态规划|贪心" },
        new string[] { "计算机网络", "计算机", "计算机网络", @"TCP|UDP|HTTP|网络协议|路由|子网|拥塞|三次握手|DNS" },
        new string[] { "操作系统", "计算机", "操作系统", @"进程|线程|操作系统|内存管理|死锁|调度|虚拟内存|信号量|文件系统" },
        new string[] { "数据库", "计算机", "数据库", @"数据库|SQL|关系模型|事务|索引|范式|主键|外键|查询优化" },
        new string[] { "计算机组成", "计算机", "计算机组成", @"补码|原码|反码|体系结构|寄存器|指令|cache|流水线|总线" },
        new string[] { "机械与材料", "专业课", "机械与材料", @"机械设计|机械原理|材料力学|理论力学|结构力学|土力学|强度|刚度|应力|应变|齿轮" },
        new string[] { "电子电气与信号", "专业课", "电子电气与信号", @"电路分析|模拟电子|数字电子|信号与系统|自动控制|传递函数|PID|反馈|放大器|逻辑门" },
        new string[] { "经济管理", "专业课", "经济管理", @"微观经济学|宏观经济学|管理学|会计学|财务管理|市场营销|运筹学|供求|弹性|现金流|资产负债表" },
        new string[] { "工程热物理与流体", "专业课", "工程热物理与流体", @"工程热力学|流体力学|传热学|流量|粘度|雷诺数|导热|对流|辐射|热机" }
    };

    public static string[] SubjectCoverage()
    {
        return KnowledgeRules.Select(r => r[1]).Distinct().ToArray();
    }

    public static int RuleCount() { return KnowledgeRules.Length; }

    // 与 Ocr.cs TryOptionAnchor / 选项单元格正则口径对齐：A–H（含 ASCII/全角小写、全角大写）
    static readonly Regex OptionStart = new Regex(@"(?:^|\s)([A-Ha-hＡ-Ｈａ-ｈ])\s*[\.．、:：\)）]\s*", RegexOptions.Compiled);

    static string NormLetter(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        char c = s.Trim()[0];
        if (c >= 'Ａ' && c <= 'Ｈ') return ((char)('A' + (c - 'Ａ'))).ToString();
        return c.ToString().ToUpperInvariant();
    }

    /// <summary>归一化整串答案：全角/小写转半角大写，按出现顺序去重，仅保留 A–H 字母。</summary>
    static string NormalizeAnswer(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        StringBuilder sb = new StringBuilder();
        foreach (char raw in s.Trim())
        {
            char c = raw;
            if (c >= 'ａ' && c <= 'ｈ') c = (char)('A' + (c - 'ａ'));
            else if (c >= 'Ａ' && c <= 'Ｈ') c = (char)('A' + (c - 'Ａ'));
            else c = char.ToUpperInvariant(c);
            if (c >= 'A' && c <= 'H' && sb.ToString().IndexOf(c) < 0) sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>保守判定续行：上一选项括号未闭合 / 以公式连接符结尾，或当前行以公式记号开头。</summary>
    static bool IsOptionContinuation(string prevBody, string line)
    {
        if (string.IsNullOrEmpty(prevBody)) return false;
        string t = (line ?? "").Trim();
        if (t.Length == 0) return false;
        int openP = 0, closeP = 0, openB = 0, closeB = 0;
        foreach (char c in prevBody)
        {
            if (c == '(') openP++; else if (c == ')') closeP++;
            else if (c == '[') openB++; else if (c == ']') closeB++;
        }
        if (openP > closeP || openB > closeB) return true;
        string pb = prevBody.TrimEnd();
        char last = pb[pb.Length - 1];
        if (last == '\\' || last == ',' || last == '=' || last == '+' || last == '/' || last == '^' || last == '_' || last == '{' || last == '$' || last == '&') return true;
        char f = t[0];
        if (f == '\\' || f == '^' || f == '_' || f == '{' || f == '(' || f == '[') return true;
        return false;
    }

    static string CleanLine(string s) { return (s ?? "").Replace("\u3000", " ").Trim(); }

    static bool TryMeta(string line, string prefixPattern, out string rest)
    {
        Match m = Regex.Match(line, @"^\s*(?:" + prefixPattern + @")\s*[:：]?\s*(.*)$", RegexOptions.IgnoreCase);
        if (m.Success) { rest = CleanLine(m.Groups[1].Value); return true; }
        rest = ""; return false;
    }

    static List<KeyValuePair<string, string>> SplitInlineOptions(string line)
    {
        List<KeyValuePair<string, string>> res = new List<KeyValuePair<string, string>>();
        MatchCollection ms = OptionStart.Matches(line);
        if (ms.Count < 2) return res;
        for (int i = 0; i < ms.Count; i++)
        {
            Match m = ms[i];
            int start = m.Index + m.Length;
            int end = i + 1 < ms.Count ? ms[i + 1].Index : line.Length;
            string label = NormLetter(m.Groups[1].Value);
            string body = CleanLine(line.Substring(start, Math.Max(0, end - start)));
            res.Add(new KeyValuePair<string, string>(label, body));
        }
        return res;
    }

    static List<string> SplitSentences(string text)
    {
        List<string> res = new List<string>();
        if (string.IsNullOrEmpty(text)) return res;
        foreach (string raw in Regex.Split(text, @"(?<=[。；;！？!?])\s*|\r?\n"))
        {
            string s = CleanLine(raw).TrimStart('-', '•', '*', ' ');
            if (s.Length >= 4) res.Add(s);
        }
        return res;
    }

    static void AddUnique(List<string> list, string value)
    {
        string v = CleanLine(value);
        if (v.Length == 0) return;
        if (!list.Any(x => string.Equals(x, v, StringComparison.OrdinalIgnoreCase))) list.Add(v);
    }

    static List<string> ExtractFormulas(string text)
    {
        List<string> res = new List<string>();
        try
        {
            Dictionary<string, object> chem = ChemParser.AnalyzeText(text ?? "", 0.75);
            if (chem != null && chem.ContainsKey("segments") && chem["segments"] is List<object>)
            {
                foreach (object o in (List<object>)chem["segments"])
                {
                    Dictionary<string, object> seg = MiniJson.Obj(o);
                    if (seg == null) continue;
                    string orig = seg.ContainsKey("original") ? Convert.ToString(seg["original"], CultureInfo.InvariantCulture) : "";
                    AddUnique(res, orig);
                }
            }
        }
        catch { }
        // configs / hybrid / Greek pi notation that chemistry parser may not classify on its own
        foreach (Match m in Regex.Matches(text ?? "", @"\b(?:1s|2s|2p|3s|3p|3d|4s|4p|4d|4f|5s|5p|6s)(?:\d+[spdf])*\b|\b(?:sp3d2|d2sp3|dsp2|sp3|sp2|sp)\b|t2g\d*\s*eg\d*|Π\d+\^?\d+|\(\s*[πσ]\w*\s*\)\^?\d*"))
        {
            string s = Regex.Replace(m.Value, @"\s+", "");
            if (s.Length >= 2) AddUnique(res, s);
        }
        return res;
    }

    static double ScoreRule(string text, string pattern)
    {
        int n = Regex.Matches(text ?? "", pattern, RegexOptions.IgnoreCase).Count;
        if (n == 0) return 0;
        return Math.Min(1.0, 0.55 + 0.15 * Math.Min(3, n));
    }

    public static Dictionary<string, object> Analyze(string text)
    {
        string raw = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        List<string> lines = raw.Length == 0 ? new List<string>() : raw.Split('\n').Select(CleanLine).ToList();
        List<KeyValuePair<string, string>> options = new List<KeyValuePair<string, string>>();
        List<string> stemLines = new List<string>();
        List<string> userAnswerParts = new List<string>(), correctParts = new List<string>(), analysisParts = new List<string>();
        List<string> followUps = new List<string>(), mistakes = new List<string>(), derived = new List<string>();
        bool inAnalysis = false;
        int firstOptionLine = -1;
        string lastOptionKey = "", lastOptionText = "";

        for (int idx = 0; idx < lines.Count; idx++)
        {
            string line = lines[idx];
            if (line.Length == 0) { lastOptionKey = ""; lastOptionText = ""; continue; }
            string rest;
            if (TryMeta(line, @"我的答案|用户答案|你的答案|我的作答|作答", out rest))
            {
                inAnalysis = false; lastOptionKey = ""; lastOptionText = "";
                if (rest.Length == 0 && idx + 1 < lines.Count && lines[idx + 1].Length > 0) rest = lines[++idx];
                AddUnique(userAnswerParts, rest); continue;
            }
            if (TryMeta(line, @"正确答案|参考答案|标准答案|答案", out rest))
            {
                inAnalysis = false; lastOptionKey = ""; lastOptionText = "";
                if (rest.Length == 0 && idx + 1 < lines.Count && lines[idx + 1].Length > 0) rest = lines[++idx];
                AddUnique(correctParts, rest); continue;
            }
            if (TryMeta(line, @"解析|解答|详解|解题思路|思路", out rest))
            {
                inAnalysis = true; lastOptionKey = ""; lastOptionText = "";
                AddUnique(analysisParts, rest);
                continue;
            }
            if (TryMeta(line, @"追问|我的追问|学生追问", out rest))
            {
                inAnalysis = false; lastOptionKey = ""; lastOptionText = "";
                if (rest.Length == 0 && idx + 1 < lines.Count) rest = lines[++idx];
                AddUnique(followUps, rest); continue;
            }
            if (TryMeta(line, @"易错点|易错|常见错误|误区|注意事项", out rest))
            {
                lastOptionKey = ""; lastOptionText = "";
                if (rest.Length > 0) AddUnique(mistakes, rest);
                continue;
            }
            if (TryMeta(line, @"变式题|变式|拓展题|衍生题|举一反三|练习", out rest))
            {
                lastOptionKey = ""; lastOptionText = "";
                if (rest.Length > 0) AddUnique(derived, rest); continue;
            }
            // inline option line(s): A. xxx B. xxx C. xxx
            List<KeyValuePair<string, string>> inline = SplitInlineOptions(line);
            if (inline.Count >= 2)
            {
                if (firstOptionLine < 0) firstOptionLine = idx;
                inAnalysis = false;
                foreach (KeyValuePair<string, string> kv in inline)
                {
                    AddOption(options, kv.Key, kv.Value);
                    lastOptionKey = kv.Key;
                    KeyValuePair<string, string> lv = options.FirstOrDefault(x => x.Key == kv.Key);
                    lastOptionText = lv.Value;
                }
                continue;
            }
            // single option line: 标号 A–H / 全角 / 小写；支持「（A）括号包裹」与标点两种写法
            Match sm = Regex.Match(line, @"^\s*[（(]?\s*([A-Ha-hＡ-Ｈａ-ｈ])\s*(?:[）)][\s\.．、:：,，]*(?<b>.*)|[\.．、:：,，]\s*(?<b>.*)|$)");
            if (sm.Success)
            {
                if (firstOptionLine < 0) firstOptionLine = idx;
                inAnalysis = false;
                string label = NormLetter(sm.Groups[1].Value);
                AddOption(options, label, sm.Groups["b"].Value);
                lastOptionKey = label;
                KeyValuePair<string, string> lv = options.FirstOrDefault(x => x.Key == label);
                lastOptionText = lv.Value;
                continue;
            }
            if (inAnalysis) { AddUnique(analysisParts, line); continue; }
            if (firstOptionLine < 0) stemLines.Add(line);
            else if (lastOptionKey.Length > 0 && IsOptionContinuation(lastOptionText, line))
            {
                // 公式选项换行续行：并入上一选项，不丢公式片段
                AddOption(options, lastOptionKey, line);
                KeyValuePair<string, string> lv = options.FirstOrDefault(x => x.Key == lastOptionKey);
                lastOptionText = lv.Value;
            }
            else
            {
                lastOptionKey = ""; lastOptionText = "";
                // continuation lines after options: if it looks like a follow-up question keep separately
                if (line.EndsWith("？") || line.EndsWith("?")) AddUnique(followUps, line);
                else if (analysisParts.Count > 0) AddUnique(analysisParts, line);
                else stemLines.Add(line);
            }
        }

        string stem = string.Join("\n", stemLines).Trim();
        string analysis = string.Join("\n", analysisParts).Trim();
        string userAnswer = string.Join("；", userAnswerParts);
        string correctAnswer = string.Join("；", correctParts);
        if (stem.Length == 0 && raw.Length > 0 && options.Count == 0) stem = raw;

        // derive mistakes / steps from option pair when answers are present
        string ua = NormalizeAnswer(userAnswer);
        string ca = NormalizeAnswer(correctAnswer);
        List<string> reasoning = new List<string>();
        if (ua.Length > 0 && ua.Length <= 8 && Regex.IsMatch(ua, "^[A-H]+$"))
        {
            foreach (char c in ua)
            {
                if (ca.Length == 0 || ca.IndexOf(c) < 0)
                {
                    KeyValuePair<string, string> opt = options.FirstOrDefault(x => x.Key == c.ToString());
                    string ot = string.IsNullOrEmpty(opt.Key) ? "" : ("：" + opt.Value);
                    AddUnique(mistakes, "误选 " + c + ot);
                }
            }
        }
        if (ca.Length > 0 && Regex.IsMatch(ca, "^[A-H]+$"))
        {
            foreach (char c in ca)
            {
                KeyValuePair<string, string> opt = options.FirstOrDefault(x => x.Key == c.ToString());
                if (!string.IsNullOrEmpty(opt.Key)) AddUnique(reasoning, "正确选项 " + c + "：" + opt.Value);
            }
        }
        foreach (string s in SplitSentences(analysis))
        {
            if (reasoning.Count < 8) AddUnique(reasoning, s);
            if (Regex.IsMatch(s, @"易错|注意|误区|不能|容易|混淆|切勿")) AddUnique(mistakes, s);
        }
        if (reasoning.Count == 0)
        {
            if (stem.Length > 0) AddUnique(reasoning, "读题干，圈出限定条件与设问对象");
            if (options.Count > 0) AddUnique(reasoning, "逐项核对选项与题干条件，排除不符合项");
            AddUnique(reasoning, "回到定义/公式复算，并检查易错点");
        }

        // Knowledge points
        List<string> kps = new List<string>(), evidences = new List<string>(), chapters = new List<string>(), subjects = new List<string>();
        Dictionary<string, double> scores = new Dictionary<string, double>();
        foreach (string[] rule in KnowledgeRules)
        {
            double sc = ScoreRule(raw, rule[3]);
            if (sc <= 0) continue;
            AddUnique(kps, rule[0]); AddUnique(chapters, rule[2]); AddUnique(subjects, rule[1]);
            scores[rule[0]] = Math.Round(sc, 2);
            Match m = Regex.Match(raw, rule[3], RegexOptions.IgnoreCase);
            if (m.Success) evidences.Add(rule[0] + " · 关键词「" + m.Value + "」");
        }
        string subject = subjects.Count > 0 ? subjects[0] : "其他";
        if (subjects.Count > 1)
        {
            // pick dominant subject by count of matched rules
            Dictionary<string, int> cnt = new Dictionary<string, int>();
            foreach (string[] rule in KnowledgeRules)
            {
                if (scores.ContainsKey(rule[0])) { int n; cnt.TryGetValue(rule[1], out n); cnt[rule[1]] = n + 1; }
            }
            int bestN = 0; foreach (KeyValuePair<string, int> kv in cnt) if (kv.Value > bestN) { bestN = kv.Value; subject = kv.Key; }
        }
        string chapter = chapters.Count > 0 ? chapters[0] : "未分类";
        if (kps.Count == 0 && raw.Length > 0) AddUnique(evidences, "未匹配到内置学科关键词，可按标题手动补充知识点");

        List<string> formulas = ExtractFormulas(raw);
        List<string> dupKps = new List<string>();
        // count repeated occurrences of matched knowledge keywords in same text; flag if a topic appears in multiple separated lines
        foreach (string[] rule in KnowledgeRules)
        {
            if (!kps.Contains(rule[0])) continue;
            int cnt = Regex.Matches(raw, rule[3], RegexOptions.IgnoreCase).Count;
            if (cnt >= 4) dupKps.Add(rule[0] + "（同题重复出现 " + cnt + " 次）");
        }
        if (followUps.Count == 0)
        {
            // Questions embedded on their own line after options are follow-ups, already handled above.
        }

        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true; res["raw"] = raw;
        res["subject"] = subject; res["chapter"] = chapter;
        res["stem"] = stem;
        List<object> optList = new List<object>();
        foreach (KeyValuePair<string, string> kv in options)
        {
            Dictionary<string, object> om = new Dictionary<string, object>();
            om["label"] = kv.Key; om["text"] = kv.Value; optList.Add(om);
        }
        res["options"] = optList; res["optionsCount"] = (long)options.Count;
        res["userAnswer"] = userAnswer; res["correctAnswer"] = correctAnswer; res["analysis"] = analysis;
        res["followUps"] = ToObjList(followUps);
        res["knowledgePoints"] = ToObjList(kps);
        res["knowledgeScores"] = scores;
        res["knowledgeEvidence"] = ToObjList(evidences);
        res["commonMistakes"] = ToObjList(mistakes);
        res["reasoningSteps"] = ToObjList(reasoning);
        res["derivedQuestions"] = ToObjList(derived);
        res["formulas"] = ToObjList(formulas);
        res["duplicateKnowledgePoints"] = ToObjList(dupKps);
        res["sources"] = new List<object>();
        res["practiceQuestions"] = new List<object>();
        res["relatedNotes"] = new List<object>();
        res["fieldCoverage"] = FieldCoverage(stem, options.Count, userAnswer, correctAnswer, analysis, kps.Count);
        res["structureSummary"] = "题干 " + (stem.Length > 0 ? "已分离" : "缺失") + " · 选项 " + options.Count + " 个"
            + (correctAnswer.Length > 0 ? " · 已提取答案" : "") + (analysis.Length > 0 ? " · 已提取解析" : "")
            + (kps.Count > 0 ? " · 知识点 " + kps.Count + " 个" : "");
        return res;
    }

    static void AddOption(List<KeyValuePair<string, string>> options, string label, string text)
    {
        for (int i = 0; i < options.Count; i++)
        {
            if (options[i].Key == label)
            {
                if (CleanLine(text).Length > 0)
                    options[i] = new KeyValuePair<string, string>(label, (options[i].Value + " " + CleanLine(text)).Trim());
                return;
            }
        }
        options.Add(new KeyValuePair<string, string>(label, CleanLine(text)));
    }

    static List<object> ToObjList(List<string> items)
    {
        List<object> res = new List<object>();
        foreach (string s in items) res.Add(s);
        return res;
    }

    static Dictionary<string, object> FieldCoverage(string stem, int options, string ua, string ca, string analysis, int kps)
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["stem"] = stem.Length > 0; m["options"] = options > 0; m["userAnswer"] = ua.Length > 0;
        m["correctAnswer"] = ca.Length > 0; m["analysis"] = analysis.Length > 0; m["knowledgePoints"] = kps > 0;
        return m;
    }

    /// <summary>Compare a question against a list of previous questions; returns shared topic hints for merging.</summary>
    public static Dictionary<string, object> CompareHistory(string text, List<string> history)
    {
        Dictionary<string, object> cur = Analyze(text);
        List<string> curKps = ToStrings(cur, "knowledgePoints");
        List<object> matches = new List<object>();
        List<string> repeated = new List<string>();
        if (history != null)
        {
            for (int i = 0; i < history.Count; i++)
            {
                Dictionary<string, object> h = Analyze(history[i]);
                List<string> hk = ToStrings(h, "knowledgePoints");
                List<string> shared = curKps.Where(x => hk.Contains(x)).ToList();
                double jac = 0;
                if (curKps.Count + hk.Count - shared.Count > 0) jac = (double)shared.Count / (curKps.Count + hk.Count - shared.Count);
                if (shared.Count > 0)
                {
                    foreach (string s in shared) AddUnique(repeated, s);
                    Dictionary<string, object> mm = new Dictionary<string, object>();
                    mm["index"] = (long)i; mm["sharedKnowledgePoints"] = ToObjList(shared); mm["overlap"] = Math.Round(jac, 3);
                    mm["sameTopic"] = shared.Count >= 1 && (jac >= 0.4 || shared.Count >= 2);
                    matches.Add(mm);
                }
            }
        }
        cur["historyMatches"] = matches;
        cur["duplicateKnowledgePoints"] = ToObjList(repeated);
        cur["suggestMerge"] = repeated.Count > 0;
        if (repeated.Count > 0)
            cur["mergeHint"] = "与历史题目共享知识点：" + string.Join("、", repeated.ToArray()) + "，建议合并为同一主题并保留原题";
        else cur["mergeHint"] = "未发现与历史题目重复的知识主题";
        return cur;
    }

    public static List<string> ToStrings(Dictionary<string, object> m, string key)
    {
        List<string> res = new List<string>();
        if (m == null || !m.ContainsKey(key) || !(m[key] is List<object>)) return res;
        foreach (object o in (List<object>)m[key]) if (o != null) res.Add(Convert.ToString(o, CultureInfo.InvariantCulture));
        return res;
    }
}