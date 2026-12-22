using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>前台窗口原始上下文：进程、标题、浏览器地址栏 URL（若可读取）以及调试标记。</summary>
class StudyContext
{
    public string Process = "";
    public string Title = "";
    public string Url = "";
    public string WindowClass = "";
    public bool Own = false;
}

/// <summary>场景识别结果：分类键 + 友好应用名 + 匹配依据，供状态栏、设置页与诊断展示。</summary>
class StudyDecision
{
    public string Category = "other";
    public string AppName = "";
    public string SceneLabel = "其他应用";
    public string Host = "";
    public string PageTitle = "";
    public string MatchSource = "启发式";
    public string MatchedRule = "";
    public string MatchReason = "";
    public double Confidence = 0.5;

    public bool IsStudy
    {
        get
        {
            return Category == "studymoon" || Category == "wps" || Category == "pdf" || Category == "chatgpt" || Category == "web_study";
        }
    }
}

/// <summary>
/// V11.2 多维学习场景识别器：进程身份 + 浏览器域名/路径 + 页面标题/搜索词 + 用户自定义规则。
/// 纯本地判断，不读取页面正文、不访问网络；所有规则均可解释，并可由设置页自定义覆盖。
/// </summary>
static class StudyClassifier
{
    // 强学习信号：出现即可较有把握判断为学习内容（中文学科/考试词，英文按单词边界匹配）
    static readonly string[] StudyStrongZh = {
        "高数", "高等数学", "线性代数", "概率论", "数理统计", "离散数学", "微积分", "微分方程", "复变函数", "数学建模",
        "大学物理", "理论力学", "材料力学", "结构力学", "工程力学", "流体力学", "热力学", "电磁学", "量子力学", "光学",
        "电路", "模拟电子", "数字电子", "模电", "数电", "信号与系统", "自动控制", "有机化学", "无机化学", "物理化学",
        "分析化学", "配位化学", "高分子", "化工原理", "反应工程", "材料科学", "计算机组成", "数据结构", "算法", "操作系统",
        "计算机网络", "编译原理", "数据库", "软件工程", "机器学习", "深度学习", "人工智能", "编程", "大学英语", "四六级",
        "四级真题", "六级真题", "考研", "保研", "复试", "初试", "期末", "期中", "真题", "试卷", "题库", "习题", "讲义",
        "课件", "网课", "公开课", "课程", "课堂", "讲座", "教学", "知识点", "题解", "解题", "公式", "定理", "证明",
        "实验报告", "文献综述", "开题报告", "毕业设计", "课程设计", "论文", "文献", "竞赛", "美赛", "蓝桥杯", "考试",
        "复习", "预习", "辅导", "答疑", "作业", "错题", "单词", "语法", "物理", "化学", "生物", "数学", "英语"
    };
    static readonly string[] StudyStrongEn = {
        "lecture", "course", "syllabus", "homework", "assignment", "problem set", "midterm", "final exam", "exam", "quiz",
        "textbook", "thesis", "dissertation", "journal", "citation", "curriculum", "tutorial", "algorithm",
        "data structure", "machine learning", "deep learning", "calculus", "linear algebra", "probability", "statistics",
        "organic chemistry", "inorganic chemistry", "physical chemistry", "quantum", "thermodynamics", "electromagnetism",
        "mechanics", "circuit", "programming", "python", "javascript", "java", "matlab", "arxiv", "literature review",
        "research paper", "lecture notes", "study guide", "chemistry", "physics", "mathematics", "biology", "english"
    };
    static readonly string[] StudyWeakEn = { "tutorial", "guide", "notes", "docs", "documentation", "learn", "learning", "study", "lesson", "reference" };

    static readonly string[] AiTitleKeys = {
        "chatgpt", "openai", "claude", "gemini", "deepseek", "kimi", "moonshot", "豆包", "doubao", "通义千问", "通义",
        "千问", "文心一言", "腾讯元宝", "元宝", "智谱清言", "chatglm", "讯飞星火", "星火大模型", "perplexity", "copilot",
        "grok", "mistral", "le chat", "meta ai", "huggingface chat", "hugging chat", "lmarena", "openrouter",
        "天工ai", "秘塔", "metaso", "notebooklm", "ai studio", "百度ai搜索"
    };
    static readonly string[] ChatTitleKeys = {
        "微信", "wechat", "企业微信", "飞书", "lark", "钉钉", "dingtalk", "telegram", "discord", "whatsapp", "skype",
        "群聊", "私信", "聊天", "即时通讯"
    };
    static readonly string[] EntertainmentZh = {
        "哔哩哔哩", "抖音", "快手", "腾讯视频", "爱奇艺", "优酷", "芒果tv", "netflix", "直播", "英雄联盟", "王者荣耀",
        "原神", "崩坏", "星穹铁道", "steam", "游戏", "电视剧", "综艺", "电影", "动漫", "番剧", "音乐", "歌单", "热舞",
        "搞笑", "鬼畜", "吃播", "短剧", "电竞", "虎牙", "斗鱼", "网易云音乐", "qq音乐", "酷狗", "酷我"
    };
    static readonly string[] EntertainmentEn = {
        "bilibili", "youtube", "netflix", "twitch", "spotify", "gameplay", "walkthrough", "trailer", "movie", "film",
        "anime", "vlog", "music video", "concert", "funny", "comedy", "esports", "live stream", "gaming"
    };
    static readonly string[] EntertainmentBrandZh = { "王者荣耀", "英雄联盟", "原神", "崩坏", "星穹铁道", "steam", "游戏", "电影", "电视剧", "综艺", "动漫", "番剧", "搞笑", "鬼畜", "吃播", "直播" };
    static readonly string[] EntertainmentTopicEn = { "gameplay", "walkthrough", "trailer", "movie", "film", "anime", "vlog", "music video", "concert", "funny", "comedy", "esports", "gaming" };

    static readonly string[] WorkTitleZh = {
        "简历", "合同", "发票", "报销", "周报", "日报", "月报", "会议纪要", "工作总结", "项目计划", "策划案", "在线文档",
        "腾讯文档", "金山文档", "石墨文档", "语雀", "飞书文档", "收件箱", "邮箱", "表格", "演示文稿", "幻灯片"
    };
    static readonly string[] WorkTitleEn = {
        "resume", "invoice", "contract", "weekly report", "meeting notes", "email", "inbox", "spreadsheet", "presentation", "slide deck", "powerpoint"
    };

    static readonly string[] WpsProcs = { "wps", "et", "wpp" };
    static readonly string[] PdfProcs = { "acrobat", "acrord32", "foxitpdfreader", "foxitreader", "sumatrapdf", "pdfxedit", "nitropro", "mupdf", "pdfium", "cajviewer", "zotero", "endnote", "mendeley", "readcube" };
    static readonly string[] BrowserProcs = { "chrome", "msedge", "firefox", "brave", "opera", "360se", "360chrome", "qqbrowser", "quark", "arc", "safari", "iexplore", "vivaldi", "yandex", "centbrowser", "sogouexplorer", "2345explorer", "liebao", "maxthon", "waterfox", "librewolf", "floorp" };
    static readonly string[] OfficeDocProcs = {
        "winword", "excel", "powerpnt", "onenote", "typora", "obsidian", "notion", "xmind", "marktext", "youdaonote", "wiznote", "zotero" // zotero 在 PDF 表优先命中
    };
    static readonly string[] MeetingProcs = { "zoom", "wemeetapp", "wemeet", "tencentmeeting" };
    static readonly string[] EntertainmentProcs = {
        "cloudmusic", "qqmusic", "kugou", "kuwo", "spotify", "bilibili", "douyin", "kuaishou", "iqiyi", "qqlive",
        "youku", "mgtv", "netflix", "steam", "steamwebhelper", "epicgameslauncher", "wegame", "leagueclient",
        "league of legends", "valorant", "genshinimpact", "yuanshen", "starrail", "huya", "douyu"
    };
    static readonly string[] ChatProcs = {
        "weixin", "wechat", "wechatappex", "wechatbrowser", "wechatweb", "wxwork", "wecom", "qq", "qqnt", "tim",
        "feishu", "lark", "dingtalk", "dingtalkapp", "telegram", "discord", "slack", "ms-teams", "teams", "whatsapp",
        "skype", "line", "signal", "messenger", "zalo"
    };
    static readonly string[] AiProcs = { "chatgpt", "claude", "doubao", "kimi", "deepseek", "yuanbao", "tongyi", "qianwen", "chatglm", "perplexity", "copilot" };

    static readonly string[,] AiDomains = {
        { "chatgpt.com", "ChatGPT" }, { "chat.openai.com", "ChatGPT" }, { "claude.ai", "Claude" },
        { "gemini.google.com", "Gemini" }, { "aistudio.google.com", "Google AI Studio" },
        { "notebooklm.google.com", "NotebookLM" }, { "deepseek.com", "DeepSeek" },
        { "kimi.com", "Kimi" }, { "kimi.moonshot.cn", "Kimi" }, { "moonshot.cn", "Kimi" },
        { "doubao.com", "豆包" }, { "tongyi.com", "通义千问" }, { "tongyi.aliyun.com", "通义千问" },
        { "qianwen.com", "通义千问" }, { "chat.qwen.ai", "通义千问" }, { "chat.qwenlm.ai", "通义千问" },
        { "yiyan.baidu.com", "文心一言" }, { "yuanbao.tencent.com", "腾讯元宝" },
        { "chatglm.cn", "智谱清言" }, { "z.ai", "智谱清言" }, { "chat.z.ai", "智谱清言" },
        { "xinghuo.xfyun.cn", "讯飞星火" }, { "spark.xfyun.cn", "讯飞星火" },
        { "perplexity.ai", "Perplexity" }, { "grok.com", "Grok" }, { "poe.com", "Poe" },
        { "copilot.microsoft.com", "Copilot" }, { "mistral.ai", "Le Chat" }, { "chat.mistral.ai", "Le Chat" },
        { "meta.ai", "Meta AI" }, { "lmarena.ai", "LMArena" }, { "openrouter.ai", "OpenRouter" },
        { "tiangong.cn", "天工AI" }, { "metaso.cn", "秘塔AI搜索" }, { "chat.baidu.com", "百度AI搜索" },
        { "huggingface.co", "Hugging Face" }
    };

    static readonly string[,] ChatDomains = {
        { "web.whatsapp.com", "WhatsApp 网页版" }, { "web.telegram.org", "Telegram 网页版" },
        { "wx.qq.com", "微信网页版" }, { "web.wechat.com", "微信网页版" }, { "discord.com", "Discord" },
        { "slack.com", "Slack" }, { "teams.microsoft.com", "Microsoft Teams" }, { "messenger.com", "Messenger" },
        { "web.skype.com", "Skype 网页版" }, { "chat.whatsapp.com", "WhatsApp" }, { "im.dingtalk.com", "钉钉网页版" }
    };

    static readonly string[,] StudyDomains = {
        { "icourse163.org", "中国大学MOOC" }, { "chaoxing.com", "学习通" }, { "xueyinonline.com", "学习通" },
        { "xuetangx.com", "学堂在线" }, { "zhihuishu.com", "智慧树" }, { "yuketang.cn", "雨课堂" },
        { "mosoteach.cn", "云班课" }, { "coursera.org", "Coursera" }, { "edx.org", "edX" }, { "udemy.com", "Udemy" },
        { "khanacademy.org", "可汗学院" }, { "ocw.mit.edu", "MIT 公开课" }, { "open.163.com", "网易公开课" },
        { "study.163.com", "网易云课堂" }, { "xuexi.cn", "学习强国" }, { "cnki.net", "中国知网" },
        { "cnki.com.cn", "中国知网" }, { "wanfangdata.com.cn", "万方数据" }, { "cqvip.com", "维普" },
        { "duxiu.com", "读秀" }, { "xueshu.baidu.com", "百度学术" }, { "scholar.google.com", "Google 学术" },
        { "arxiv.org", "arXiv" }, { "ncbi.nlm.nih.gov", "PubMed" }, { "pubmed.ncbi.nlm.nih.gov", "PubMed" },
        { "ieeexplore.ieee.org", "IEEE Xplore" }, { "sciencedirect.com", "ScienceDirect" },
        { "link.springer.com", "SpringerLink" }, { "springer.com", "Springer" }, { "nature.com", "Nature" },
        { "science.org", "Science" }, { "pubs.acs.org", "ACS Publications" }, { "pubs.rsc.org", "RSC Publications" },
        { "webofscience.com", "Web of Science" }, { "researchgate.net", "ResearchGate" },
        { "semanticscholar.org", "Semantic Scholar" }, { "zxxk.com", "学科网" }, { "zujuan.com", "组卷网" },
        { "jyeoo.com", "菁优网" }, { "21cnjy.com", "21世纪教育网" }, { "wenku.baidu.com", "百度文库" },
        { "book118.com", "原创力文档" }, { "doc88.com", "道客巴巴" }, { "docin.com", "豆丁网" },
        { "leetcode.cn", "力扣" }, { "leetcode.com", "LeetCode" }, { "nowcoder.com", "牛客网" },
        { "luogu.com.cn", "洛谷" }, { "acwing.com", "AcWing" }, { "lanqiao.cn", "蓝桥云课" },
        { "pintia.cn", "PTA" }, { "pta.patest.cn", "PTA" }, { "runoob.com", "菜鸟教程" },
        { "w3school.com.cn", "W3School" }, { "w3schools.com", "W3School" }, { "developer.mozilla.org", "MDN" },
        { "stackoverflow.com", "Stack Overflow" }, { "stackexchange.com", "Stack Exchange" },
        { "geeksforgeeks.org", "GeeksforGeeks" }, { "cp-algorithms.com", "CP-Algorithms" },
        { "baike.baidu.com", "百度百科" }, { "wikipedia.org", "维基百科" }, { "wikiwand.com", "WikiWand" },
        { "dict.cn", "海词词典" }, { "dict.youdao.com", "有道词典" }, { "youdao.com", "有道" },
        { "iciba.com", "金山词霸" }, { "cambridge.org", "剑桥词典" }, { "merriam-webster.com", "韦氏词典" },
        { "oxfordlearnersdictionaries.com", "牛津词典" }, { "translate.google.com", "Google 翻译" },
        { "deepl.com", "DeepL" }, { "fanyi.baidu.com", "百度翻译" }, { "fanyi.youdao.com", "有道翻译" }
    };

    static readonly string[,] VideoDomains = {
        { "bilibili.com", "哔哩哔哩" }, { "bilibili.tv", "哔哩哔哩" }, { "youtube.com", "YouTube" },
        { "youtu.be", "YouTube" }, { "douyin.com", "抖音" }, { "kuaishou.com", "快手" },
        { "iqiyi.com", "爱奇艺" }, { "v.qq.com", "腾讯视频" }, { "youku.com", "优酷" }, { "mgtv.com", "芒果TV" },
        { "netflix.com", "Netflix" }, { "twitch.tv", "Twitch" }, { "huya.com", "虎牙" }, { "douyu.com", "斗鱼" }
    };
    static readonly string[,] GameMusicDomains = {
        { "spotify.com", "Spotify" }, { "music.163.com", "网易云音乐" }, { "y.qq.com", "QQ音乐" },
        { "kugou.com", "酷狗音乐" }, { "kuwo.cn", "酷我音乐" }, { "steampowered.com", "Steam" },
        { "steamcommunity.com", "Steam" }, { "epicgames.com", "Epic Games" }, { "wegame.com", "WeGame" },
        { "4399.com", "4399" }, { "7k7k.com", "7k7k" }, { "taptap.cn", "TapTap" }, { "taptap.com", "TapTap" }
    };
    static readonly string[,] SocialDomains = {
        { "weibo.com", "微博" }, { "xiaohongshu.com", "小红书" }, { "douban.com", "豆瓣" }, { "tieba.baidu.com", "百度贴吧" },
        { "hupu.com", "虎扑" }, { "facebook.com", "Facebook" }, { "instagram.com", "Instagram" },
        { "x.com", "X" }, { "twitter.com", "X" }, { "reddit.com", "Reddit" }, { "pinterest.com", "Pinterest" }
    };
    static readonly string[,] ShoppingDomains = {
        { "taobao.com", "淘宝" }, { "tmall.com", "天猫" }, { "jd.com", "京东" }, { "pinduoduo.com", "拼多多" },
        { "yangkeduo.com", "拼多多" }, { "amazon.com", "Amazon" }, { "amazon.cn", "亚马逊" },
        { "1688.com", "1688" }, { "vip.com", "唯品会" }, { "suning.com", "苏宁" }
    };
    static readonly string[,] WorkDomains = {
        { "docs.qq.com", "腾讯文档" }, { "docs.google.com", "Google 文档" }, { "sheets.google.com", "Google 表格" },
        { "slides.google.com", "Google 幻灯片" }, { "drive.google.com", "Google 云端硬盘" },
        { "shimo.im", "石墨文档" }, { "kdocs.cn", "金山文档" }, { "yuque.com", "语雀" },
        { "notion.so", "Notion" }, { "notion.site", "Notion" }, { "processon.com", "ProcessOn" },
        { "mail.google.com", "Gmail" }, { "outlook.live.com", "Outlook" }, { "outlook.office.com", "Outlook" },
        { "mail.qq.com", "QQ 邮箱" }, { "mail.163.com", "网易邮箱" }, { "mail.126.com", "网易邮箱" }
    };

    static readonly string[] StudyPathHints = { "/learn", "/course", "/tutorial", "/lecture", "/study", "/notes", "/awesome", "/wiki" };

    // ------------------------------------------------------------------ public API

    public static StudyDecision Classify(StudyContext ctx, Dictionary<string, object> cfg)
    {
        ctx = ctx ?? new StudyContext();
        string p = NormalizeProc(ctx.Process);
        string title = ctx.Title ?? "";
        string tl = title.ToLowerInvariant();
        bool own = ctx.Own || p == "studymoon_v9" || p == "studymoon_v10" || tl.Contains("星月学习工作台") || tl.Contains("studymoon");
        if (own) return Make("studymoon", "StudyMoon", "", title, "进程身份", "StudyMoon 自身窗口", "当前为星月学习工作台窗口", 1.0);

        if (p == "lockapp" || p == "logonui") return Make("locked", "锁屏", "", title, "系统状态", "锁屏进程", "系统处于锁屏 / 登录界面", 1.0);

        string rawUrl = (ctx.Url ?? "").Trim();
        Uri uri = null;
        string host = "", path = "", query = "", scheme = "";
        bool fileUrl = false;
        if (TryParseAddress(rawUrl, out uri, out host, out path, out query, out scheme, out fileUrl))
        {
            // parsed
        }
        else if (rawUrl.Length > 0 && rawUrl.IndexOf(' ') < 0 && rawUrl.IndexOf('.') > 0)
        {
            // 地址栏里只有域名
            Uri tmp;
            if (Uri.TryCreate("https://" + rawUrl, UriKind.Absolute, out tmp)) { uri = tmp; host = CleanHost(tmp.Host); path = (tmp.AbsolutePath ?? "").ToLowerInvariant(); query = tmp.Query ?? ""; }
        }
        string fullTitle = title;
        string queryText = ExtractQueryText(query, rawUrl, uri);

        // 1) 用户自定义规则最高优先级（除自身窗口/锁屏）
        StudyDecision custom = MatchCustomRule(p, host, fullTitle, rawUrl, cfg, title);
        if (custom != null) return custom;

        // 2) WPS / Office / 笔记 / PDF 阅读器
        if (MatchesExact(p, "wpspdf") || p.StartsWith("wpspdf"))
            return Make("pdf", "WPS PDF", host, title, "进程", "WPS PDF", "WPS PDF 阅读器处于前台", 0.98);
        if (MatchesProc(p, WpsProcs) || p.StartsWith("wps"))
            return Make("wps", "WPS", host, title, "进程", "WPS Office", "WPS 文字 / 表格 / 演示窗口处于前台", 0.96);
        if (p == "winword" || p == "excel" || p == "powerpnt" || p == "onenote")
        {
            string lab = p == "winword" ? "Word" : p == "excel" ? "Excel" : p == "powerpnt" ? "PowerPoint" : "OneNote";
            return Make("wps", lab, host, title, "进程", "Microsoft " + lab, "Office 文档窗口处于前台", 0.95);
        }
        if (p == "typora" || p == "obsidian" || p == "notion" || p == "xmind" || p == "marktext" || p == "youdaonote" || p == "wiznote")
        {
            string lab = p == "typora" ? "Typora" : p == "obsidian" ? "Obsidian" : p == "notion" ? "Notion" : p == "xmind" ? "XMind" : p == "marktext" ? "MarkText" : p == "youdaonote" ? "有道云笔记" : "为知笔记";
            return Make("wps", lab, host, title, "进程", lab, "笔记 / 文档编辑窗口处于前台", 0.92);
        }
        if (MatchesProc(p, PdfProcs))
        {
            string lab = PdfFriendly(p);
            return Make("pdf", lab, host, title, "进程", lab, lab + " 文献阅读窗口处于前台", 0.97);
        }

        // 3) 聊天 / 社交通讯进程（标题里出现学习词也仍然是聊天窗口）
        string chatLabel;
        if (TryChatProc(p, out chatLabel))
            return Make("chat", chatLabel, host, title, "进程", "聊天应用 " + chatLabel, "进程 " + p + " 命中聊天 / 社交通讯应用，归为聊天沟通", 0.97);

        // 4) 桌面 AI 客户端
        string aiLabel;
        if (TryAiProc(p, out aiLabel))
            return Make("chatgpt", aiLabel, host, title, "进程", "AI 客户端 " + aiLabel, aiLabel + " 桌面端命中 AI 学习问答", 0.96);

        // 4b) 娱乐 / 游戏 / 音乐客户端（先于标题兜底，避免 QQ 音乐被当成 QQ 聊天）
        if (MatchesProc(p, EntertainmentProcs))
        {
            string entLab = EntertainmentProcLabel(p);
            return Make("entertainment", entLab, host, title, "进程", "娱乐应用 " + entLab, "进程 " + p + " 命中娱乐 / 游戏 / 音乐客户端（" + entLab + "），归为娱乐", 0.95);
        }

        // 5) 在线会议 / 网课客户端
        if (MatchesProc(p, MeetingProcs))
        {
            string lab = p == "zoom" ? "Zoom" : p == "wemeetapp" || p == "wemeet" ? "腾讯会议" : "腾讯会议";
            if (HasStrongStudy(title) || ContainsAny(title.ToLowerInvariant(), new string[] { "课堂", "上课", "课程", "教学", "讲座", "答疑" }))
                return Make("web_study", lab + " · 在线课堂", host, title, "进程", "会议客户端 " + lab, "会议 / 网课窗口标题包含教学信号，归为在线课程", 0.86);
            return Make("work", lab + " · 会议", host, title, "进程", "会议客户端 " + lab, "在线会议窗口，归为工作办公", 0.86);
        }

        // 6) 浏览器：域名 + 路径 + 标题 / 搜索词综合判断
        if (MatchesProc(p, BrowserProcs))
            return ClassifyBrowser(p, title, tl, uri, host, path, query, queryText, fileUrl);

        // 7) 非浏览器未知进程：按窗口标题兜底
        if (IsPdfTitle(tl, path, host))
            return Make("pdf", "PDF 阅读", host, title, "标题", "窗口标题含 PDF 阅读信号", "按窗口标题判断为 PDF 阅读", 0.72);
        string aiByTitle = MatchAiTitle(tl);
        if (aiByTitle.Length > 0)
            return Make("chatgpt", aiByTitle, host, title, "标题", "AI 品牌关键词 " + aiByTitle, "窗口标题命中 AI 助手品牌「" + aiByTitle + "」", 0.78);
        string chatByTitle = MatchChatTitle(tl);
        if (chatByTitle.Length > 0)
            return Make("chat", chatByTitle, host, title, "标题", "聊天关键词 " + chatByTitle, "窗口标题命中聊天 / 社交关键词「" + chatByTitle + "」", 0.78);
        if (HasStrongStudy(title))
            return Make("web_study", p.Length > 0 ? p : "学习窗口", host, title, "标题", "学习学科 / 考试关键词", "窗口标题包含学习关键词，归为网页 / 内容学习", 0.7);
        if (HasEntertainmentTitle(tl, title))
            return Make("entertainment", p.Length > 0 ? p : "娱乐应用", host, title, "标题", "娱乐关键词", "窗口标题命中娱乐 / 游戏关键词", 0.75);
        if (HasWorkTitle(tl, title))
            return Make("work", p.Length > 0 ? p : "办公应用", host, title, "标题", "办公关键词", "窗口标题命中工作 / 办公关键词", 0.7);
        return Make("other", p.Length > 0 ? p : "桌面", host, title, "启发式", "未命中规则", "未命中学习 / 聊天 / 娱乐规则，保持未归类", 0.5);
    }

    static StudyDecision ClassifyBrowser(string p, string title, string tl, Uri uri, string host, string path, string query, string queryText, bool fileUrl)
    {
        // 浏览器内打开 PDF：只认真正的 .pdf 地址 / 文件名，避免把「PDF 阅读器推荐」搜索结果误判为 PDF
        bool browserPdf = path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || tl.IndexOf(".pdf", StringComparison.Ordinal) >= 0;
        if (browserPdf)
        {
            if (host.Length > 0) return Make("pdf", "浏览器 PDF", host, title, "地址 / 标题", "PDF 文件地址 " + (path.Length > 0 ? path : host), "浏览器正在打开 PDF 文件（" + host + path + "），归为 PDF 阅读", 0.96);
            return Make("pdf", "浏览器 PDF", host, title, "标题", "PDF 文件名 / 扩展名", "浏览器标题包含 .pdf 文件名，归为 PDF 阅读", 0.9);
        }

        // 没有读到地址栏（部分浏览器 / 受保护页面）：按标题高可信兜底
        if (host.Length == 0)
        {
            string aiByTitle = MatchAiTitle(tl);
            if (aiByTitle.Length > 0) return Make("chatgpt", aiByTitle, "", title, "标题", "AI 品牌关键词 " + aiByTitle, "未读取到地址栏，标题命中 AI 助手「" + aiByTitle + "」，归为 AI 学习问答", 0.82);
            string chatByTitle = MatchChatTitle(tl);
            if (chatByTitle.Length > 0) return Make("chat", chatByTitle, "", title, "标题", "聊天关键词 " + chatByTitle, "未读取到地址栏，标题命中聊天关键词「" + chatByTitle + "」", 0.8);
            if (HasStrongStudy(title)) return Make("web_study", "浏览器 · 学习页面", "", title, "标题", "学习学科 / 考试关键词", "未读取到地址栏，标题包含学习关键词，归为网页学习", 0.74);
            if (HasEntertainmentTitle(tl, title)) return Make("entertainment", "浏览器 · 娱乐", "", title, "标题", "娱乐关键词", "未读取到地址栏，标题命中娱乐关键词", 0.78);
            if (HasWorkTitle(tl, title)) return Make("work", "浏览器 · 办公", "", title, "标题", "办公关键词", "未读取到地址栏，标题命中办公关键词", 0.74);
            return Make("browse", "浏览器", "", title, "启发式", "未命中规则", "未读取到地址栏，按标题未能确认学习 / 聊天场景，归为普通网页浏览", 0.55);
        }

        // 本地页面：识别常见学习 / AI 工具
        if (host == "localhost" || host == "127.0.0.1" || host == "::1")
        {
            if (tl.Contains("jupyter") || tl.Contains("notebook") || tl.Contains("colab") || tl.Contains("实验") || tl.Contains("lab") || tl.Contains("code server"))
                return Make("web_study", "本地学习服务", host, title, "本地地址", "localhost 页面标题 " + title, "本地 Jupyter / 实验页面，归为网页学习", 0.82);
            if (tl.Contains("open webui") || tl.Contains("ollama") || tl.Contains("lm studio") || tl.Contains("chatbox") || tl.Contains("cherry studio") || tl.Contains("chatgpt"))
                return Make("chatgpt", "本地 AI 助手", host, title, "本地地址", "localhost 页面标题 " + title, "本地 AI 对话页面，归为 AI 学习问答", 0.85);
            return Make("browse", host, host, title, "地址", "localhost", "本地网页，归为普通网页浏览", 0.65);
        }

        // 飞书 / 钉钉 / Lark：按路径区分消息、文档
        if (DomainMatch(host, "feishu.cn") || DomainMatch(host, "larksuite.com") || DomainMatch(host, "dingtalk.com") || DomainMatch(host, "dingtalk.cn"))
        {
            bool isFeishu = DomainMatch(host, "feishu.cn") || DomainMatch(host, "larksuite.com");
            string lab = isFeishu ? "飞书" : "钉钉";
            if (path.Contains("/messenger") || path.Contains("/im/") || path.Contains("/next/messenger") || path.Contains("/message"))
                return Make("chat", lab + " · 消息", host, title, "域名 + 路径", "域名 " + host + " + 路径 " + path, "命中 " + lab + " 消息页面，归为聊天沟通", 0.94);
            if (path.Contains("/docx") || path.Contains("/docs") || path.Contains("/wiki") || path.Contains("/sheets") || path.Contains("/base") || path.Contains("/slides") || path.Contains("/mindnotes"))
            {
                if (HasStrongStudy(title)) return Make("web_study", lab + " · 学习文档", host, title, "域名 + 标题", "域名 " + host + " + 学习标题", "在线文档标题包含学习信号，归为网页学习", 0.85);
                return Make("work", lab + " · 文档", host, title, "域名 + 路径", "域名 " + host + " + 文档路径", "命中 " + lab + " 云文档页面，归为工作办公", 0.9);
            }
            return Make("work", lab, host, title, "域名", "域名 " + host, "命中 " + lab + " 网页，归为工作办公", 0.82);
        }

        // AI 对话域名（覆盖面最广、可信度最高）
        string aiDom;
        if (TryDomain(host, AiDomains, out aiDom))
            return Make("chatgpt", aiDom, host, title, "域名", "AI 助手域名 " + host, "域名 " + host + " 命中 AI 学习问答（" + aiDom + "）", 0.98);

        // 网页版聊天 / 社交通讯
        string chatDom;
        if (TryDomain(host, ChatDomains, out chatDom))
            return Make("chat", chatDom, host, title, "域名", "聊天域名 " + host, "域名 " + host + " 命中网页版聊天 / 社交通讯（" + chatDom + "）", 0.96);

        // 视频平台：先看课程 / 学习信号，避免把 B 站课程一律当娱乐
        string videoDom;
        if (TryDomain(host, VideoDomains, out videoDom))
        {
            bool strongStudy = HasStrongStudy(title) || HasStrongStudy(queryText);
            bool entBrand = ContainsAny(tl, EntertainmentBrandZh) || ContainsAny(tl, EntertainmentTopicEn);
            if (path.StartsWith("/cheese/") || (strongStudy && !entBrand))
                return Make("web_study", videoDom + " · 课程视频", host, title, "域名 + 标题", "视频平台 " + host + " + 学习信号", "视频平台中出现课程 / 学习信号（" + videoDom + "），归为学习网页", 0.86);
            return Make("entertainment", videoDom, host, title, "域名", "视频平台域名 " + host, "域名 " + host + " 为视频 / 直播平台（" + videoDom + "），且无学习信号，归为娱乐", 0.94);
        }

        // 游戏 / 音乐平台
        string gmDom;
        if (TryDomain(host, GameMusicDomains, out gmDom))
            return Make("entertainment", gmDom, host, title, "域名", "游戏 / 音乐平台域名 " + host, "域名 " + host + " 命中游戏 / 音乐平台（" + gmDom + "），归为娱乐", 0.94);

        // 社交 / 购物 / 新闻类网页：归为普通浏览
        string socialDom;
        if (TryDomain(host, SocialDomains, out socialDom))
            return Make("browse", socialDom, host, title, "域名", "社交 / 内容社区域名 " + host, "域名 " + host + " 命中社交 / 内容社区（" + socialDom + "），归为网页浏览", 0.9);
        string shopDom;
        if (TryDomain(host, ShoppingDomains, out shopDom))
            return Make("browse", shopDom + " · 购物", host, title, "域名", "购物平台域名 " + host, "域名 " + host + " 命中购物平台（" + shopDom + "），归为网页浏览", 0.9);

        // 百科：只有标题 / 搜索词含学习信号才计学习，明星 / 游戏 / 影视词条归普通浏览或娱乐
        if (DomainMatch(host, "baike.baidu.com") || DomainMatch(host, "wikipedia.org") || DomainMatch(host, "wikiwand.com"))
        {
            string wikiLab = DomainMatch(host, "baike.baidu.com") ? "百度百科" : (DomainMatch(host, "wikipedia.org") ? "维基百科" : "WikiWand");
            if (HasStrongStudy(title + " " + queryText))
                return Make("web_study", wikiLab + " · 学习词条", host, title, "域名 + 标题", wikiLab + " + 学习信号", "百科词条标题 / 搜索词包含学习关键词，归为网页学习", 0.86);
            if (HasEntertainmentTitle(tl, title))
                return Make("entertainment", wikiLab + " · 娱乐词条", host, title, "域名 + 标题", wikiLab + " + 娱乐关键词", "百科词条标题命中娱乐 / 游戏关键词，归为娱乐", 0.82);
            return Make("browse", wikiLab, host, title, "域名", wikiLab + " 词条", "百科普通词条，未发现学习信号，归为网页浏览", 0.86);
        }

        // 学习 / 学术 / 课程网站
        string studyDom;
        if (TryDomain(host, StudyDomains, out studyDom))
        {
            return Make("web_study", studyDom, host, title, "域名", "学习 / 学术域名 " + host, "域名 " + host + " 命中学习 / 学术 / 课程站点（" + studyDom + "）", 0.95);
        }

        // GitHub / Gitee：仓库、教程、课程、笔记 → 学习；否则工作
        if (DomainMatch(host, "github.com") || DomainMatch(host, "gitee.com"))
        {
            string lab = DomainMatch(host, "github.com") ? "GitHub" : "Gitee";
            string pl = (path + " " + query).ToLowerInvariant();
            bool learn = HasStrongStudy(title) || HasStudyPathHint(pl) || ContainsAny(pl, new string[] { "tutorial", "course", "learn", "study", "notes", "awesome", "lecture" });
            if (learn) return Make("web_study", lab + " · 学习仓库", host, title, "域名 + 路径 / 标题", lab + " + 学习关键词", "代码托管平台页面标题 / 路径命中教程 / 课程 / 笔记信号，归为网页学习", 0.85);
            return Make("work", lab, host, title, "域名", lab + " 仓库页面", "代码托管平台普通仓库 / 工作页面，归为工作办公", 0.82);
        }

        // 在线文档 / 邮箱：默认工作，标题含学习信号则计学习
        string workDom;
        if (TryDomain(host, WorkDomains, out workDom))
        {
            if (HasStrongStudy(title))
                return Make("web_study", workDom + " · 学习文档", host, title, "域名 + 标题", "在线文档 + 学习标题", "在线文档页面标题包含学习信号，归为网页学习", 0.86);
            return Make("work", workDom, host, title, "域名", "在线文档 / 邮箱域名 " + host, "域名 " + host + " 命中在线文档 / 邮箱（" + workDom + "），归为工作办公", 0.9);
        }

        // 知乎：学习问题 / 专栏计学习，其余浏览
        if (DomainMatch(host, "zhihu.com"))
        {
            if (HasStrongStudy(title) || HasStrongStudy(queryText))
                return Make("web_study", "知乎 · 学习内容", host, title, "域名 + 标题", "知乎 + 学习信号", "知乎页面标题 / 搜索词包含学习信号，归为网页学习", 0.86);
            return Make("browse", "知乎", host, title, "域名", "知乎域名", "知乎普通信息流 / 话题页面，归为网页浏览", 0.88);
        }

        // 教育 / 科研机构域名
        if (IsEduHost(host))
            return Make("web_study", "高校 / 教育站点", host, title, "域名", "教育域名 " + host, "域名 " + host + " 为教育 / 科研机构站点，归为网页学习", 0.93);

        // 搜索引擎：按搜索词判断学习检索还是普通检索
        if (IsSearchHost(host))
        {
            if (HasStrongStudy(title + " " + queryText))
                return Make("web_study", "搜索引擎 · 学习检索", host, title, "域名 + 搜索词", "搜索词含学习信号", "搜索引擎页面搜索词包含学习关键词，归为网页学习", 0.8);
            return Make("browse", "搜索引擎", host, title, "域名", "搜索引擎域名 " + host, "搜索引擎普通检索页面，未发现学习信号，归为网页浏览", 0.88);
        }

        // 新闻 / 综合门户
        if (IsNewsHost(host))
            return Make("browse", "新闻资讯", host, title, "域名", "新闻门户域名 " + host, "域名 " + host + " 命中新闻 / 综合门户，归为网页浏览", 0.86);

        // 其他未知网页：标题兜底，默认普通浏览
        if (HasStrongStudy(title + " " + queryText))
            return Make("web_study", ShortHost(host), host, title, "标题 + 地址", "页面标题 / 搜索词含学习信号", "页面标题或搜索词包含学习关键词，归为网页学习", 0.78);
        if (HasEntertainmentTitle(tl, title))
            return Make("entertainment", ShortHost(host), host, title, "标题", "娱乐关键词", "页面标题命中娱乐 / 游戏关键词，归为娱乐", 0.82);
        if (HasWorkTitle(tl, title))
            return Make("work", ShortHost(host), host, title, "标题", "办公关键词", "页面标题命中办公 / 文档关键词，归为工作办公", 0.75);
        return Make("browse", ShortHost(host), host, title, "启发式", "普通网页 " + host, "未命中学习 / 聊天 / 娱乐规则，归为普通网页浏览", 0.65);
    }

    // ------------------------------------------------------------------ custom rules

    static StudyDecision MatchCustomRule(string proc, string host, string title, string rawUrl, Dictionary<string, object> cfg, string displayTitle)
    {
        if (cfg == null || !cfg.ContainsKey("customRules")) return null;
        List<object> rules = cfg["customRules"] as List<object>;
        if (rules == null) return null;
        string tl = (title ?? "").ToLowerInvariant();
        string urlLow = (rawUrl ?? "").ToLowerInvariant();
        foreach (object o in rules)
        {
            Dictionary<string, object> r = o as Dictionary<string, object>;
            if (r == null) continue;
            string type = (GetStr(r, "type") ?? "").Trim().ToLowerInvariant();
            string match = (GetStr(r, "match") ?? "").Trim();
            if (match.Length == 0) continue;
            string ml = match.ToLowerInvariant();
            bool hit = false;
            if (type == "domain")
            {
                ml = ml.Replace("https://", "").Replace("http://", "");
                int slash = ml.IndexOf('/');
                if (slash > 0) ml = ml.Substring(0, slash);
                if (ml.StartsWith("www.")) ml = ml.Substring(4);
                hit = host.Length > 0 && DomainMatch(host, ml);
            }
            else if (type == "keyword" || type == "title")
            {
                hit = tl.IndexOf(ml, StringComparison.Ordinal) >= 0 || urlLow.IndexOf(ml, StringComparison.Ordinal) >= 0;
                type = "keyword";
            }
            else if (type == "process")
            {
                string mproc = NormalizeProc(ml);
                hit = proc.Length > 0 && (proc == mproc || proc.StartsWith(mproc));
            }
            if (!hit) continue;
            string cat = NormalizeRuleCategory(GetStr(r, "category"));
            string label = (GetStr(r, "label") ?? "").Trim();
            string appName = label.Length > 0 ? label : (host.Length > 0 ? ShortHost(host) : proc);
            string typeLabel = type == "domain" ? "域名" : type == "process" ? "进程" : "标题关键词";
            return Make(cat, appName, host, displayTitle, "自定义规则", typeLabel + " " + match, "你添加的自定义规则：" + typeLabel + "「" + match + "」→ " + SceneLabel(cat), 1.0);
        }
        return null;
    }

    // ------------------------------------------------------------------ helpers: decisions

    static StudyDecision Make(string cat, string app, string host, string title, string source, string rule, string reason, double confidence)
    {
        StudyDecision d = new StudyDecision();
        d.Category = string.IsNullOrEmpty(cat) ? "other" : cat;
        d.AppName = app ?? "";
        d.SceneLabel = SceneLabel(d.Category);
        d.Host = host ?? "";
        d.PageTitle = title ?? "";
        d.MatchSource = source ?? "";
        d.MatchedRule = rule ?? "";
        d.MatchReason = reason ?? "";
        d.Confidence = confidence;
        return d;
    }

    public static string SceneLabel(string cat)
    {
        switch (cat)
        {
            case "studymoon": return "StudyMoon 整理笔记";
            case "wps": return "文档 / 笔记整理";
            case "pdf": return "PDF / 文献阅读";
            case "chatgpt": return "AI 学习问答";
            case "web_study": return "学习网页 / 在线课程";
            case "chat": return "聊天沟通";
            case "browse": return "网页浏览";
            case "work": return "工作办公";
            case "entertainment": return "娱乐游戏";
            case "locked": return "锁屏";
            default: return "其他应用";
        }
    }

    public static bool IsKnownStudyCategory(string cat)
    {
        return cat == "studymoon" || cat == "wps" || cat == "pdf" || cat == "chatgpt" || cat == "web_study";
    }

    public static bool IsBrowserProcess(string proc)
    {
        return MatchesProc(NormalizeProc(proc), BrowserProcs);
    }

    public static string NormalizeRuleCategory(string cat)
    {
        string c = (cat ?? "").Trim().ToLowerInvariant();
        if (c == "ignore" || c == "ignored" || c == "none") return "other";
        if (c == "ai" || c == "ai_chat" || c == "aiqa") return "chatgpt";
        if (c == "web" || c == "study" || c == "study_web" || c == "webstudy") return "web_study";
        if (c == "doc" || c == "document" || c == "office") return "wps";
        if (c == "social" || c == "im") return "chat";
        if (c == "browser" || c == "web_browse") return "browse";
        if (c == "ent" || c == "video" || c == "game") return "entertainment";
        if (IsKnownStudyCategory(c) || c == "chat" || c == "browse" || c == "work" || c == "entertainment" || c == "other") return c;
        return "other";
    }

    // ------------------------------------------------------------------ helpers: process / domain / matching

    static string NormalizeProc(string proc)
    {
        string p = (proc ?? "").Trim().ToLowerInvariant();
        if (p.EndsWith(".exe")) p = p.Substring(0, p.Length - 4);
        return p;
    }

    static bool MatchesExact(string p, string name) { return p == name; }

    static bool MatchesProc(string p, string[] list)
    {
        foreach (string k in list) if (p == k) return true;
        return false;
    }

    static bool TryChatProc(string p, out string label)
    {
        label = "";
        switch (p)
        {
            case "weixin": case "wechat": case "wechatappex": case "wechatbrowser": case "wechatweb": label = "微信"; return true;
            case "wxwork": case "wecom": label = "企业微信"; return true;
            case "qq": case "qqnt": label = "QQ"; return true;
            case "tim": label = "TIM"; return true;
            case "feishu": case "lark": label = "飞书"; return true;
            case "dingtalk": case "dingtalkapp": label = "钉钉"; return true;
            case "telegram": label = "Telegram"; return true;
            case "discord": label = "Discord"; return true;
            case "slack": label = "Slack"; return true;
            case "ms-teams": case "teams": label = "Microsoft Teams"; return true;
            case "whatsapp": label = "WhatsApp"; return true;
            case "skype": label = "Skype"; return true;
            case "line": label = "LINE"; return true;
            case "signal": label = "Signal"; return true;
            case "messenger": label = "Messenger"; return true;
            case "zalo": label = "Zalo"; return true;
        }
        return false;
    }

    static bool TryAiProc(string p, out string label)
    {
        label = "";
        switch (p)
        {
            case "chatgpt": label = "ChatGPT"; return true;
            case "claude": label = "Claude"; return true;
            case "doubao": label = "豆包"; return true;
            case "kimi": label = "Kimi"; return true;
            case "deepseek": label = "DeepSeek"; return true;
            case "yuanbao": label = "腾讯元宝"; return true;
            case "tongyi": case "qianwen": label = "通义千问"; return true;
            case "chatglm": label = "智谱清言"; return true;
            case "perplexity": label = "Perplexity"; return true;
            case "copilot": label = "Copilot"; return true;
        }
        return false;
    }

    static string PdfFriendly(string p)
    {
        switch (p)
        {
            case "acrobat": case "acrord32": return "Adobe Acrobat";
            case "foxitpdfreader": case "foxitreader": return "Foxit PDF";
            case "sumatrapdf": return "SumatraPDF";
            case "wpspdf": return "WPS PDF";
            case "cajviewer": return "CAJViewer";
            case "zotero": return "Zotero";
            case "endnote": return "EndNote";
            case "mendeley": return "Mendeley";
            default: return "PDF 阅读器";
        }
    }

    static bool TryDomain(string host, string[,] table, out string label)
    {
        label = "";
        if (host == null || host.Length == 0) return false;
        // 优先匹配更长的域名，避免 baidu.com 抢在 wenku.baidu.com 前面
        string best = "";
        for (int i = 0; i < table.GetLength(0); i++)
        {
            string d = table[i, 0];
            if (DomainMatch(host, d) && d.Length > best.Length) { best = d; label = table[i, 1]; }
        }
        return best.Length > 0;
    }

    static bool DomainMatch(string host, string suffix)
    {
        if (host == null || suffix == null) return false;
        if (host == suffix) return true;
        return host.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsEduHost(string host)
    {
        string[] suffixes = { ".edu.cn", ".ac.cn", ".edu.hk", ".edu.tw", ".edu.mo", ".ac.uk", ".edu.au", ".edu.sg", ".edu" };
        foreach (string s in suffixes) if (host.EndsWith(s, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static bool IsSearchHost(string host)
    {
        if (host.StartsWith("www.google.") || host.StartsWith("google.")) return !host.StartsWith("scholar.google.") && !host.StartsWith("translate.google.");
        return DomainMatch(host, "bing.com") || DomainMatch(host, "baidu.com") || DomainMatch(host, "sogou.com") || DomainMatch(host, "so.com") || DomainMatch(host, "duckduckgo.com") || DomainMatch(host, "yandex.com") || DomainMatch(host, "yandex.ru");
    }

    static bool IsNewsHost(string host)
    {
        string[] hosts = { "news.", "sina.com.cn", "163.com", "qq.com", "toutiao.com", "thepaper.cn", "people.com.cn", "xinhuanet.com", "cctv.com", "chinanews.com", "gmw.cn", "eastmoney.com", "cls.cn", "36kr.com", "huxiu.com", "ifeng.com", "zaobao.com" };
        foreach (string h in hosts)
        {
            if (h.EndsWith(".")) { if (host.StartsWith(h, StringComparison.OrdinalIgnoreCase)) return true; }
            else if (DomainMatch(host, h)) return true;
        }
        return false;
    }

    static string ShortHost(string host)
    {
        if (string.IsNullOrEmpty(host)) return "网页";
        string h = host;
        if (h.StartsWith("www.")) h = h.Substring(4);
        return h;
    }

    static bool HasStudyPathHint(string pathAndQuery)
    {
        foreach (string k in StudyPathHints) if (pathAndQuery.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    // ------------------------------------------------------------------ helpers: address parsing

    static string CleanHost(string host)
    {
        string h = (host ?? "").Trim().ToLowerInvariant();
        if (h.StartsWith("www.")) h = h.Substring(4);
        return h.TrimEnd('.');
    }

    static bool TryParseAddress(string raw, out Uri uri, out string host, out string path, out string query, out string scheme, out bool fileUrl)
    {
        uri = null; host = ""; path = ""; query = ""; scheme = ""; fileUrl = false;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string s = raw.Trim().Trim('"');
        if (s.Length == 0 || s.IndexOf(' ') >= 0) return false;
        if (s.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || s.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)) s = "https://" + s;
        if (s.IndexOf("://", StringComparison.Ordinal) < 0 && !s.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && s.IndexOf('.') > 0 && s.IndexOf('/') > 0)
        {
            string first = s.Substring(0, s.IndexOf('/'));
            if (first.IndexOf('.') > 0) s = "https://" + s;
        }
        Uri u;
        if (!Uri.TryCreate(s, UriKind.Absolute, out u)) return false;
        if (u.Scheme != "http" && u.Scheme != "https" && u.Scheme != "file") return false;
        uri = u; scheme = u.Scheme.ToLowerInvariant();
        fileUrl = scheme == "file";
        if (fileUrl) { host = ""; path = (u.LocalPath ?? "").Replace('\\', '/').ToLowerInvariant(); return true; }
        host = CleanHost(u.Host);
        if (host.Length == 0) return false;
        path = (u.AbsolutePath ?? "").ToLowerInvariant();
        query = u.Query ?? "";
        return true;
    }

    static string ExtractQueryText(string query, string rawUrl, Uri uri)
    {
        StringBuilder sb = new StringBuilder();
        if (!string.IsNullOrEmpty(query))
        {
            string q = query.TrimStart('?');
            string[] parts = q.Split('&');
            foreach (string part in parts)
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq).ToLowerInvariant();
                if (k != "q" && k != "wd" && k != "query" && k != "word" && k != "search_query" && k != "text" && k != "p") continue;
                string v = part.Substring(eq + 1).Replace('+', ' ');
                try { v = Uri.UnescapeDataString(v); } catch { }
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(v);
            }
        }
        // 若地址栏是搜索关键词而非 URL（部分浏览器在输入时会上报文本）
        if (sb.Length == 0 && uri == null && rawUrl != null && rawUrl.IndexOf(' ') > 0) sb.Append(rawUrl);
        return sb.ToString().ToLowerInvariant();
    }

    // ------------------------------------------------------------------ helpers: keyword signals

    public static bool HasStrongStudy(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        string tl = text.ToLowerInvariant();
        foreach (string k in StudyStrongZh) if (tl.IndexOf(k, StringComparison.Ordinal) >= 0) return true;
        foreach (string k in StudyStrongEn) if (ContainsWord(tl, k)) return true;
        return false;
    }

    static bool HasStudySignal(string text)
    {
        if (HasStrongStudy(text)) return true;
        if (string.IsNullOrEmpty(text)) return false;
        string tl = text.ToLowerInvariant();
        foreach (string k in StudyWeakEn) if (ContainsWord(tl, k)) return true;
        return false;
    }

    static string MatchAiTitle(string tl)
    {
        // 用带空格/符号边界的英文品牌，避免 "meta" 之类日常词误判
        foreach (string k in AiTitleKeys)
        {
            if (IsAscii(k))
            {
                if (k == "poe" || k == "z.ai") { if (ContainsWord(tl, k)) return BrandLabelFor(k); }
                else if (ContainsWord(tl, k)) return BrandLabelFor(k);
            }
            else if (tl.IndexOf(k, StringComparison.Ordinal) >= 0) return BrandLabelFor(k);
        }
        return "";
    }

    static string BrandLabelFor(string key)
    {
        switch (key)
        {
            case "chatgpt": case "openai": return "ChatGPT";
            case "claude": return "Claude";
            case "gemini": return "Gemini";
            case "deepseek": return "DeepSeek";
            case "kimi": case "moonshot": return "Kimi";
            case "豆包": case "doubao": return "豆包";
            case "通义千问": case "通义": case "千问": return "通义千问";
            case "文心一言": return "文心一言";
            case "腾讯元宝": case "元宝": return "腾讯元宝";
            case "智谱清言": case "chatglm": return "智谱清言";
            case "讯飞星火": case "星火大模型": return "讯飞星火";
            case "perplexity": return "Perplexity";
            case "copilot": return "Copilot";
            case "grok": return "Grok";
            case "poe": return "Poe";
            case "mistral": case "le chat": return "Le Chat";
            case "meta ai": return "Meta AI";
            case "lmarena": return "LMArena";
            case "openrouter": return "OpenRouter";
            case "天工ai": return "天工AI";
            case "秘塔": case "metaso": return "秘塔AI搜索";
            case "notebooklm": return "NotebookLM";
            case "ai studio": return "Google AI Studio";
            case "huggingface chat": case "hugging chat": return "Hugging Face Chat";
            case "百度ai搜索": return "百度AI搜索";
            default: return key;
        }
    }

    static string MatchChatTitle(string tl)
    {
        foreach (string k in ChatTitleKeys)
        {
            if (IsAscii(k))
            {
                if (ContainsWord(tl, k))
                    return k == "wechat" ? "微信" : k == "dingtalk" ? "钉钉" : k == "lark" ? "飞书" : k == "whatsapp" ? "WhatsApp" : k == "discord" ? "Discord" : k == "telegram" ? "Telegram" : k == "skype" ? "Skype" : k;
            }
            else if (tl.IndexOf(k, StringComparison.Ordinal) >= 0)
            {
                if (k == "微信") return "微信";
                if (k == "企业微信") return "企业微信";
                if (k == "飞书") return "飞书";
                if (k == "钉钉") return "钉钉";
                return k;
            }
        }
        return "";
    }

    static string EntertainmentProcLabel(string p)
    {
        switch (p)
        {
            case "cloudmusic": return "网易云音乐";
            case "qqmusic": return "QQ 音乐";
            case "kugou": return "酷狗音乐";
            case "kuwo": return "酷我音乐";
            case "spotify": return "Spotify";
            case "bilibili": return "哔哩哔哩";
            case "douyin": return "抖音";
            case "kuaishou": return "快手";
            case "iqiyi": return "爱奇艺";
            case "qqlive": return "腾讯视频";
            case "youku": return "优酷";
            case "mgtv": return "芒果TV";
            case "netflix": return "Netflix";
            case "steam": case "steamwebhelper": return "Steam";
            case "epicgameslauncher": return "Epic Games";
            case "wegame": return "WeGame";
            case "leagueclient": case "league of legends": return "英雄联盟";
            case "valorant": return "VALORANT";
            case "genshinimpact": case "yuanshen": return "原神";
            case "starrail": return "崩坏：星穹铁道";
            case "huya": return "虎牙";
            case "douyu": return "斗鱼";
            default: return p;
        }
    }

    static bool HasEntertainmentTitle(string tl, string original)
    {
        foreach (string k in EntertainmentZh) if (tl.IndexOf(k, StringComparison.Ordinal) >= 0) return true;
        foreach (string k in EntertainmentEn) if (ContainsWord(tl, k)) return true;
        return false;
    }

    static bool HasWorkTitle(string tl, string original)
    {
        foreach (string k in WorkTitleZh) if (tl.IndexOf(k, StringComparison.Ordinal) >= 0) return true;
        foreach (string k in WorkTitleEn) if (ContainsWord(tl, k)) return true;
        return false;
    }

    static bool IsPdfTitle(string tl, string path, string host)
    {
        if (tl.IndexOf(".pdf", StringComparison.Ordinal) >= 0) return true;
        if (tl.IndexOf("pdf阅读", StringComparison.Ordinal) >= 0 || tl.IndexOf("pdf 阅读", StringComparison.Ordinal) >= 0 || tl.IndexOf("pdf reader", StringComparison.Ordinal) >= 0) return true;
        if (tl.EndsWith(" - pdf") || tl.StartsWith("pdf - ")) return true;
        if (path != null && path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static bool ContainsAny(string text, string[] list)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (string k in list) if (text.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    static bool IsAscii(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++) if (s[i] > 127) return false;
        return true;
    }

    static bool IsWordChar(char c)
    {
        return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
    }

    static bool ContainsWord(string textLower, string term)
    {
        if (string.IsNullOrEmpty(term)) return false;
        int idx = 0;
        while (idx <= textLower.Length - term.Length)
        {
            int found = textLower.IndexOf(term, idx, StringComparison.Ordinal);
            if (found < 0) return false;
            bool leftOk = found == 0 || !IsWordChar(textLower[found - 1]) || !IsWordChar(term[0]);
            int end = found + term.Length;
            bool rightOk = end >= textLower.Length || !IsWordChar(textLower[end]) || !IsWordChar(term[term.Length - 1]);
            if (leftOk && rightOk) return true;
            idx = found + 1;
        }
        return false;
    }

    static string GetStr(Dictionary<string, object> d, string key)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
        return Convert.ToString(d[key], CultureInfo.InvariantCulture) ?? "";
    }
}