using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>单条内置台词。</summary>
public sealed class PetLine
{
    /// <summary>台词 id。</summary>
    public string Id;
    /// <summary>场景键。</summary>
    public string Scene;
    /// <summary>台词文本（≤24 字）。</summary>
    public string Text;
    /// <summary>权重（整数档，越大越常出现）。</summary>
    public int Weight;

    /// <summary>构造一条台词。</summary>
    public PetLine(string id, string scene, string text, int weight)
    {
        Id = id;
        Scene = scene;
        Text = text;
        Weight = weight;
    }
}

/// <summary>离线轻量敏感/联系方式规则检查（本地礼貌性过滤，不联网、不上传）。</summary>
public static class SensitiveWords
{
    private const string FixedReason = "该台词包含不适宜内容，请修改";

    // 通用占位词表：以拼音首字母/星号构造，便于后续扩充；不在源码中展开真实样例。
    private static readonly string[] PlaceholderWords =
    {
        "xxx", "***", "TESTBAD"
    };

    private static readonly Regex PhoneRegex = new Regex(@"1[3-9]\d{9}", RegexOptions.Compiled);
    private static readonly Regex UrlRegex = new Regex(@"https?://|www\.", RegexOptions.Compiled);
    private static readonly Regex LongNumberRegex = new Regex(@"\d{10,}", RegexOptions.Compiled);
    private static readonly Regex ImRegex = new Regex(@"微信|wx|vx|qq|扣扣", RegexOptions.Compiled);
    private static readonly Regex RepeatRegex = new Regex(@"(.)\1{3,}", RegexOptions.Compiled);

    /// <summary>检查文本是否命中规则；命中给出固定 reason，不回显命中原串。</summary>
    public static bool Check(string text, out string reason)
    {
        reason = "";
        if (string.IsNullOrEmpty(text)) return true;

        string t = text.Trim().ToLowerInvariant();
        if (PhoneRegex.IsMatch(t) || UrlRegex.IsMatch(t) || LongNumberRegex.IsMatch(t) ||
            ImRegex.IsMatch(t) || RepeatRegex.IsMatch(t))
        {
            reason = FixedReason;
            return false;
        }

        foreach (string w in PlaceholderWords)
        {
            if (t.IndexOf(w.ToLowerInvariant(), StringComparison.Ordinal) >= 0)
            {
                reason = FixedReason;
                return false;
            }
        }
        return true;
    }

    /// <summary>返回中段打码预览（不含命中原串）；空文本返回空串。</summary>
    public static string Mask(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (text.Length <= 4) return new string('*', text.Length);
        int head = Math.Max(1, text.Length / 4);
        int tail = Math.Max(1, text.Length / 4);
        int maskLen = text.Length - head - tail;
        return text.Substring(0, head) + new string('*', maskLen) + text.Substring(text.Length - tail);
    }
}

/// <summary>内置原创台词库 + 自定义校验 + 双模式选取 + 待机小剧场编排。</summary>
public static class PetLines
{
    /// <summary>全部场景键。</summary>
    public static readonly string[] Scenes =
        { "click", "feed", "idle", "focus", "sleep", "wake", "sit", "happy" };

    /// <summary>内置原创台词库（40 条，全原创）。</summary>
    public static readonly PetLine[] All =
    {
        new PetLine("c01", "click", "脑袋给你摸，题可别空着。", 10),
        new PetLine("c02", "click", "再摸我就晃啦。", 10),
        new PetLine("c03", "click", "嗯？月亮还没圆呢。", 10),
        new PetLine("c04", "click", "手放这儿，我先记一笔。", 10),
        new PetLine("c05", "click", "摸一下，换你坐回去看书。", 9),
        new PetLine("c06", "click", "耳朵……哦我没有耳朵。", 8),
        new PetLine("c07", "click", "别揉了，汤圆都要散了。", 10),
        new PetLine("c08", "click", "今天摸我的次数，记账里。", 9),

        new PetLine("f01", "feed", "饭团接住了，趁热吃。", 10),
        new PetLine("f02", "feed", "这口分给你一半。", 10),
        new PetLine("f03", "feed", "肚子圆了，脑瓜也得圆。", 9),
        new PetLine("f04", "feed", "谢谢，我去把那道题看完。", 10),
        new PetLine("f05", "feed", "吃饱啦，书本还摊着呢。", 10),
        new PetLine("f06", "feed", "嗝——下次喂点有劲儿的。", 8),

        new PetLine("i01", "idle", "台灯还亮着，你在写什么？", 10),
        new PetLine("i02", "idle", "月亮爬到窗沿上了。", 10),
        new PetLine("i03", "idle", "我先翻两页，等你回来。", 10),
        new PetLine("i04", "idle", "笔记停在第三行好久了。", 9),
        new PetLine("i05", "idle", "窗外安静得能听见笔尖。", 9),
        new PetLine("i06", "idle", "这页公式，我替你记着。", 10),
        new PetLine("i07", "idle", "云把星星遮了一半。", 8),
        new PetLine("i08", "idle", "椅子空着，人去哪了？", 9),
        new PetLine("i09", "idle", "草稿纸叠了一沓了。", 8),
        new PetLine("i10", "idle", "我在这儿，没睡呢。", 10),

        new PetLine("x01", "focus", "书翻开，手机扣下。", 10),
        new PetLine("x02", "focus", "这段先别打断，我陪着。", 10),
        new PetLine("x03", "focus", "还有半段，笔别停。", 10),
        new PetLine("x04", "focus", "这一段收尾了，喝口水。", 10),

        new PetLine("s01", "sleep", "眼皮沉了……灯帮我留一盏。", 10),
        new PetLine("s02", "sleep", "晚安，题目明天再收。", 10),

        new PetLine("w01", "wake", "嗯……天亮了？", 10),
        new PetLine("w02", "wake", "被子……我是说书页呢。", 9),
        new PetLine("w03", "wake", "刚梦见一道解出来的题。", 10),

        new PetLine("t01", "sit", "坐久了，站起来走两步。", 10),
        new PetLine("t02", "sit", "腰先歇会儿，笔记不会跑。", 10),

        new PetLine("h01", "happy", "挥手！这题我也会呀。", 10),
        new PetLine("h02", "happy", "哇——吓我一跳。", 10),
        new PetLine("h03", "happy", "才、才不是为你开心。", 10),
        new PetLine("h04", "happy", "蹦一下，分值加一。", 10),
        new PetLine("h05", "happy", "咯咯，别挠那儿。", 10)
    };

    private const int MaxCharsPerLine = 30;
    private const int MaxLinesPerScene = 30;
    private const int MaxTotalLines = 200;

    /// <summary>内置库某场景的台词。</summary>
    public static PetLine[] BuiltinForScene(string scene)
    {
        string key = NormalizeScene(scene);
        return All.Where(l => l.Scene == key).ToArray();
    }

    /// <summary>
    /// 校验单场景自定义台词：去空白/去空串/去重/长度/条数/敏感词。
    /// </summary>
    public static bool ValidateCustom(string scene, string[] lines, out string error)
    {
        error = "";
        string key = NormalizeScene(scene);
        if (Array.IndexOf(Scenes, key) < 0)
        {
            error = "未知场景";
            return false;
        }
        List<string> cleaned = CleanLines(lines, out error);
        if (cleaned == null) return false;
        if (cleaned.Count > MaxLinesPerScene)
        {
            error = "单场景台词超出 " + MaxLinesPerScene + " 条上限";
            return false;
        }
        return true;
    }

    /// <summary>校验整包自定义台词（含总数 ≤200 与未知场景丢弃）。返回规范化后的场景→台词数组。</summary>
    public static bool ValidateCustom(Dictionary<string, string[]> all, out string error, out Dictionary<string, string[]> cleaned)
    {
        error = "";
        cleaned = new Dictionary<string, string[]>();
        if (all == null) return true;

        int total = 0;
        foreach (KeyValuePair<string, string[]> kv in all)
        {
            string key = NormalizeScene(kv.Key);
            if (Array.IndexOf(Scenes, key) < 0) continue; // 未知场景键丢弃
            List<string> list = CleanLines(kv.Value, out error);
            if (list == null) return false;
            if (list.Count > MaxLinesPerScene)
            {
                error = "场景 " + key + " 台词超出 " + MaxLinesPerScene + " 条上限";
                return false;
            }
            total += list.Count;
            if (total > MaxTotalLines)
            {
                error = "台词总数超出 " + MaxTotalLines + " 条上限";
                return false;
            }
            cleaned[key] = list.ToArray();
        }
        return true;
    }

    private static List<string> CleanLines(string[] lines, out string error)
    {
        error = "";
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        if (lines == null) return result;

        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            if (raw == null) continue;
            string t = raw.Trim().Replace('\u3000', ' ').Trim();
            if (t.Length == 0) continue;
            if (t.Length > MaxCharsPerLine)
            {
                error = "第 " + (i + 1) + " 条超过 " + MaxCharsPerLine + " 字上限";
                return null;
            }
            string why;
            if (!SensitiveWords.Check(t, out why))
            {
                error = why;
                return null;
            }
            if (seen.Add(t)) result.Add(t);
        }
        return result;
    }

    private static string NormalizeScene(string scene)
    {
        return string.IsNullOrEmpty(scene) ? "idle" : scene.Trim().ToLowerInvariant();
    }

    /// <summary>场景键归一化：空/未知回退 idle（供选取器内部使用）。</summary>
    internal static string ScnKey(string scene)
    {
        return NormalizeScene(scene);
    }
}

/// <summary>台词选取器：shuffle 洗牌袋 / random 加权随机；状态存宿主内存。</summary>
public sealed class LinePicker
{
    private readonly string _mode;
    private readonly Random _rng;
    private readonly List<string> _bag = new List<string>();
    private string _lastId = "";
    private int _repeatCount;

    /// <summary>当前模式（shuffle / random），只读。</summary>
    public string Mode { get { return _mode; } }

    /// <summary>构造选取器；mode ∈ shuffle/random。</summary>
    public LinePicker(string mode, Random rng)
    {
        _mode = string.Equals(mode, "random", StringComparison.Ordinal) ? "random" : "shuffle";
        _rng = rng ?? new Random();
    }

    /// <summary>取一条台词；自定义池非空时只用自定义，否则回落内置库；未知场景回退 idle。</summary>
    public string Pick(string scene, string[] customPool)
    {
        string key = PetLines.ScnKey(scene);
        string[] pool = ResolvePool(key, customPool);
        if (pool == null || pool.Length == 0) return "";

        if (_mode == "random") return PickWeighted(pool);
        return PickShuffle(pool);
    }

    private static string[] ResolvePool(string scene, string[] customPool)
    {
        if (customPool != null && customPool.Length > 0)
        {
            var c = new List<string>();
            foreach (string s in customPool)
            {
                if (!string.IsNullOrWhiteSpace(s)) c.Add(s.Trim());
            }
            if (c.Count > 0) return c.ToArray();
        }
        return PetLines.BuiltinForScene(scene).Select(l => l.Text).ToArray();
    }

    private string PickShuffle(string[] pool)
    {
        if (_bag.Count == 0)
        {
            _bag.AddRange(pool);
            // Fisher–Yates 重洗。
            for (int i = _bag.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                string tmp = _bag[i];
                _bag[i] = _bag[j];
                _bag[j] = tmp;
            }
        }
        int idx = 0;
        string picked = _bag[0];
        // 相邻不重复：袋非空且首条与上次相同，与下一条交换后再取。
        if (picked == _lastId && _bag.Count > 1)
        {
            string tmp = _bag[0];
            _bag[0] = _bag[1];
            _bag[1] = tmp;
            picked = _bag[0];
        }
        _bag.RemoveAt(idx);
        _lastId = picked;
        return picked;
    }

    private string PickWeighted(string[] pool)
    {
        // 纯文本池无权重档：等权加权；连续 3 次同一条强制换条。
        string picked;
        if (pool.Length == 1)
        {
            picked = pool[0];
        }
        else if (_repeatCount >= 2 && pool.Length > 1)
        {
            // 强制从其余候选重抽。
            List<string> others = pool.Where(p => p != _lastId).ToList();
            picked = others[_rng.Next(others.Count)];
        }
        else
        {
            picked = pool[_rng.Next(pool.Length)];
        }

        if (picked == _lastId) _repeatCount++;
        else { _repeatCount = 0; _lastId = picked; }
        return picked;
    }
}

/// <summary>待机小剧场编排段。</summary>
public sealed class TheaterSegment
{
    /// <summary>段 id。</summary>
    public string Id;
    /// <summary>段名称。</summary>
    public string Name;
    /// <summary>时长 ms（10–20s 内）。</summary>
    public int DurationMs;
    /// <summary>动作序列 id。</summary>
    public string[] Steps;
    /// <summary>挂钩台词场景。</summary>
    public string LineScene;
    /// <summary>基础权重。</summary>
    public int Weight;
    /// <summary>可用起始小时（含，跨夜段允许 &gt; MaxHour）。</summary>
    public int MinHour;
    /// <summary>可用结束小时（含）。</summary>
    public int MaxHour;
    /// <summary>能量门：any / low。</summary>
    public string EnergyGate;

    /// <summary>构造剧场段。</summary>
    public TheaterSegment(string id, string name, int durationMs, string[] steps, string lineScene,
        int weight, int minHour, int maxHour, string energyGate)
    {
        Id = id;
        Name = name;
        DurationMs = durationMs;
        Steps = steps;
        LineScene = lineScene;
        Weight = weight;
        MinHour = minHour;
        MaxHour = maxHour;
        EnergyGate = energyGate;
    }
}

/// <summary>小剧场调度：时段/能量门控 + 权重选取。</summary>
public static class TheaterPlanner
{
    /// <summary>10 段原创剧场。</summary>
    public static readonly List<TheaterSegment> All = new List<TheaterSegment>
    {
        new TheaterSegment("th01", "夜读", 6000, new[] { "read-book", "look-moon", "blink" }, "idle", 10, 7, 21, "any"),
        new TheaterSegment("th02", "望月", 4000, new[] { "look-moon", "blink" }, "idle", 10, 7, 23, "any"),
        new TheaterSegment("th03", "伸懒腰", 3500, new[] { "stretch", "sit-up" }, "idle", 8, 7, 21, "any"),
        new TheaterSegment("th04", "打盹", 8000, new[] { "doze", "snooze" }, "sleep", 10, 22, 6, "low"),
        new TheaterSegment("th05", "数星星", 5000, new[] { "gaze", "point-star" }, "idle", 9, 20, 6, "any"),
        new TheaterSegment("th06", "理笔记", 6000, new[] { "flip-notes", "tap-pencil" }, "idle", 10, 7, 21, "any"),
        new TheaterSegment("th07", "发呆晃腿", 4000, new[] { "sway", "blink" }, "idle", 7, 0, 23, "any"),
        new TheaterSegment("th08", "摘星星", 5000, new[] { "reach-star", "hold-star" }, "happy", 6, 7, 21, "any"),
        new TheaterSegment("th09", "揉眼哈欠", 3000, new[] { "rub-eye", "yawn" }, "sleep", 8, 0, 23, "low"),
        new TheaterSegment("th10", "庆祝小跳", 3000, new[] { "jump", "wave" }, "happy", 5, 0, 23, "any")
    };

    /// <summary>按时段/能量/上次段选取一段；无可选段返回 null。</summary>
    public static TheaterSegment Pick(int hourOfDay, float energy01, Random rng, string lastId)
    {
        var eligible = new List<TheaterSegment>();
        var weights = new List<double>();
        bool night = hourOfDay >= 22 || hourOfDay < 7;
        bool lowEnergy = energy01 < 0.35;

        foreach (TheaterSegment seg in All)
        {
            if (!InHour(seg.MinHour, seg.MaxHour, hourOfDay)) continue;
            if (seg.EnergyGate == "low" && !lowEnergy) continue;
            if (seg.Id == lastId) continue;

            double w = seg.Weight;
            if (night) w *= 0.3;
            if (lowEnergy && seg.EnergyGate == "low") w *= 1.5;
            eligible.Add(seg);
            weights.Add(w);
        }

        if (eligible.Count == 0) return null;
        double total = weights.Sum();
        double roll = (rng ?? new Random()).NextDouble() * total;
        for (int i = 0; i < eligible.Count; i++)
        {
            roll -= weights[i];
            if (roll <= 0) return eligible[i];
        }
        return eligible[eligible.Count - 1];
    }

    private static bool InHour(int minHour, int maxHour, int hour)
    {
        if (minHour <= maxHour) return hour >= minHour && hour <= maxHour;
        return hour >= minHour || hour <= maxHour; // 跨夜段（22–6）
    }
}


