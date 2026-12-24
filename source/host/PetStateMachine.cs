using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// ============================================================================
// Wave 2a · w2-pet-core · PetStateMachine.cs
// 纯逻辑状态机：状态枚举、旧名别名归一、迁移/优先级/单次播放回落、动作注册表、
// 待机调度器、热键解析。无 WinForms / System.Drawing 依赖，net8 控制台可直接链接。
// ============================================================================

/// <summary>桌宠动作状态全集（14 个设计态 + 旧名保留枚举值）。</summary>
public enum PetState
{
    /// <summary>待机。</summary>
    Idle,
    /// <summary>鼠标悬停（短态，离开即退）。</summary>
    Hover,
    /// <summary>拖拽中。</summary>
    Drag,
    /// <summary>甩飞（物理积分中）。</summary>
    Fling,
    /// <summary>开心/摸头反应。</summary>
    Happy,
    /// <summary>台词/思考播报。</summary>
    Talk,
    /// <summary>喂饭。</summary>
    Eat,
    /// <summary>睡眠。</summary>
    Sleep,
    /// <summary>叫醒过渡。</summary>
    Wake,
    /// <summary>专注（番茄钟）。</summary>
    Focus,
    /// <summary>久坐提醒脉冲。</summary>
    Remind,
    /// <summary>学习/工作循环。</summary>
    Work,
    /// <summary>旧名保留：思考（variant=thinking）。</summary>
    Think,
    /// <summary>旧名保留：整理（variant=organize）。</summary>
    Organize,
    /// <summary>旧名保留：舒展（variant=stretch）。</summary>
    Stretch,
    /// <summary>甩飞连撞后眩晕。</summary>
    Dizzy,
    /// <summary>庆祝（番茄钟完成/里程碑）。</summary>
    Celebrate
}

/// <summary>动作分组（与注册表 Id/Group 对齐）。</summary>
public static class PetActionGroup
{
    public const string Interact = "interact";
    public const string Feed = "feed";
    public const string Study = "study";
    public const string Rest = "rest";
    public const string Celebrate = "celebrate";
    public const string Micro = "micro";
}

/// <summary>
/// 状态机裁决：别名归一、标签文案、迁移表、优先级、单次播放判定、回落态与到点回落。
/// </summary>
public static class PetMachine
{
    // 旧字符串 → 规范枚举（零回归：study/think/organize/happy/stretch/sleep/remind/idle 全部保留）。
    private static readonly Dictionary<string, PetState> Alias = new Dictionary<string, PetState>(StringComparer.OrdinalIgnoreCase)
    {
        { "idle", PetState.Idle },
        { "study", PetState.Work },
        { "work", PetState.Work },
        { "think", PetState.Think },
        { "organize", PetState.Organize },
        { "happy", PetState.Happy },
        { "stretch", PetState.Stretch },
        { "sleep", PetState.Sleep },
        { "remind", PetState.Remind },
        { "hover", PetState.Hover },
        { "drag", PetState.Drag },
        { "fling", PetState.Fling },
        { "talk", PetState.Talk },
        { "eat", PetState.Eat },
        { "wake", PetState.Wake },
        { "focus", PetState.Focus },
        { "dizzy", PetState.Dizzy },
        { "celebrate", PetState.Celebrate }
    };

    // 旧名 → 进入态时携带的 variant（兼容壳语义，见 pet-action-model §3.1）。
    private static readonly Dictionary<string, string> AliasVariant = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "study", "" },
        { "think", "thinking" },
        { "organize", "organize" },
        { "stretch", "stretch" }
    };

    /// <summary>把任意输入字符串归一到规范状态；空/未知 → Idle。</summary>
    public static bool TryNormalize(string input, out PetState state)
    {
        if (string.IsNullOrWhiteSpace(input)) { state = PetState.Idle; return false; }
        PetState s;
        if (Alias.TryGetValue(input.Trim(), out s)) { state = s; return true; }
        state = PetState.Idle;
        return false;
    }

    /// <summary>返回旧名 variant 提示（think→thinking / organize→organize / stretch→stretch），无则空串。</summary>
    public static string LegacyVariant(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        string v;
        return AliasVariant.TryGetValue(input.Trim(), out v) ? v : "";
    }

    /// <summary>状态中文标签，口径对齐基线 App.cs StateLabel（零回归）。</summary>
    public static string StateLabel(PetState state)
    {
        switch (state)
        {
            case PetState.Work: return "学习中";
            case PetState.Think: return "思考中";
            case PetState.Organize: return "整理中";
            case PetState.Happy: return "答对啦";
            case PetState.Stretch: return "休息一下";
            case PetState.Sleep: return "睡觉中";
            case PetState.Remind: return "还在吗？";
            case PetState.Drag: return "拖动中";
            case PetState.Fling: return "甩飞";
            case PetState.Talk: return "说话中";
            case PetState.Eat: return "吃饭中";
            case PetState.Wake: return "醒来中";
            case PetState.Focus: return "专注中";
            case PetState.Dizzy: return "晕乎乎";
            case PetState.Celebrate: return "庆祝";
            case PetState.Hover: return "空闲";
            default: return "空闲";
        }
    }

    /// <summary>字符串入参中文标签；未知态兜底「空闲」。</summary>
    public static string StateLabel(string state)
    {
        PetState s;
        TryNormalize(state, out s);
        return StateLabel(s);
    }

    /// <summary>优先级（越大越优先）：drag/fling ＞ eat/happy/talk ＞ focus ＞ work ＞ idle ＞ sleep。</summary>
    public static int Priority(PetState state)
    {
        switch (state)
        {
            case PetState.Drag: return 100;
            case PetState.Fling: return 95;
            case PetState.Eat: return 80;
            case PetState.Happy: return 80;
            case PetState.Talk: return 80;
            case PetState.Remind: return 65;
            case PetState.Celebrate: return 65;
            case PetState.Focus: return 60;
            case PetState.Work:
            case PetState.Think:
            case PetState.Organize: return 40;
            case PetState.Wake: return 30;
            case PetState.Dizzy: return 30;
            case PetState.Hover: return 20;
            case PetState.Idle:
            case PetState.Stretch: return 10;
            case PetState.Sleep: return 5;
            default: return 10;
        }
    }

    /// <summary>是否单次播放型（播完回落 underlying）。</summary>
    public static bool IsOneShot(PetState state)
    {
        switch (state)
        {
            case PetState.Happy:
            case PetState.Talk:
            case PetState.Eat:
            case PetState.Remind:
            case PetState.Wake:
            case PetState.Dizzy:
            case PetState.Celebrate:
                return true;
            default:
                return false;
        }
    }

    /// <summary>单次态/短态播完后的回落底层状态；循环态返回自身。</summary>
    public static PetState Fallback(PetState state)
    {
        switch (state)
        {
            case PetState.Happy:
            case PetState.Talk:
            case PetState.Eat:
            case PetState.Remind:
            case PetState.Celebrate:
            case PetState.Dizzy:
            case PetState.Wake:
            case PetState.Hover:
                return PetState.Idle;
            default:
                return state;
        }
    }

    /// <summary>单次播放时长（ms）；循环态返回 0。</summary>
    public static int DurationMs(PetState state)
    {
        switch (state)
        {
            case PetState.Happy: return 1500;
            case PetState.Talk: return 2000;
            case PetState.Eat: return 3000;
            case PetState.Remind: return 5000;
            case PetState.Wake: return 900;
            case PetState.Dizzy: return 1500;
            case PetState.Celebrate: return 2000;
            case PetState.Hover: return 2000;
            default: return 0;
        }
    }

    /// <summary>
    /// 迁移裁决：from → to 是否允许。
    /// 睡眠仅可被叫醒/拖拽/提醒打断；甩飞落地前仅可被拖拽打断；高优先可覆盖低优先。
    /// </summary>
    public static bool CanTransition(PetState from, PetState to)
    {
        if (to == from) return true;

        // 睡眠出口：wake / drag / remind 叠加。
        if (from == PetState.Sleep)
            return to == PetState.Wake || to == PetState.Drag || to == PetState.Remind;

        // 甩飞落地前不可打断，仅鼠标按下可接管为 drag。
        if (from == PetState.Fling)
            return to == PetState.Drag;

        // 拖拽出口：松手按速度落 fling/idle，或被 hover 等覆盖。
        if (from == PetState.Drag)
            return to == PetState.Fling || to == PetState.Idle || to == PetState.Work ||
                   to == PetState.Focus || to == PetState.Sleep || to == PetState.Hover;

        // 叫醒过渡：回到 idle 或被拖拽打断。
        if (from == PetState.Wake)
            return to == PetState.Idle || to == PetState.Drag;

        // 高优先覆盖低优先；同级允许替换（单次态可替换循环态）。
        return Priority(to) >= Priority(from);
    }

    /// <summary>
    /// 请求迁移：按迁移表与优先级裁决下一态。返回是否发生迁移；variant 带回旧名/动作变体。
    /// </summary>
    public static bool Request(PetState current, string requested, long nowMs, out PetState next, out string variant)
    {
        variant = LegacyVariant(requested);
        PetState req;
        TryNormalize(requested, out req);
        if (req == current) { next = current; return false; }
        if (!CanTransition(current, req)) { next = current; return false; }
        next = req;
        return true;
    }

    /// <summary>
    /// 节拍推进：单次态到点自动回落 underlying；其余保持。返回当前应处状态。
    /// </summary>
    public static PetState Tick(PetState current, long stateSinceMs, long nowMs)
    {
        if (!IsOneShot(current)) return current;
        int dur = DurationMs(current);
        if (dur > 0 && nowMs - stateSinceMs >= dur) return Fallback(current);
        return current;
    }
}

/// <summary>动作定义（注册表条目）。</summary>
public sealed class PetActionDef
{
    /// <summary>动作 id（如 happy / eat / idle-theater:spin）。</summary>
    public string Id;
    /// <summary>动作分组（PetActionGroup 常量）。</summary>
    public string Group;
    /// <summary>单次播放时长 ms；循环态为 0。</summary>
    public int DurationMs;
    /// <summary>是否循环。</summary>
    public bool Loop;
    /// <summary>优先级（越大越优先）。</summary>
    public int Priority;
    /// <summary>台词 key（归属 scripts-lines 切片）。</summary>
    public string LinesKey;
    /// <summary>心情/亲密度增量（写入 growth，ledger 切片落库）。</summary>
    public float MoodDelta;
    /// <summary>可随机变体 id。</summary>
    public string[] Variants;

    /// <summary>构造动作定义。</summary>
    public PetActionDef(string id, string group, int durationMs, bool loop, int priority,
        string linesKey, float moodDelta, string[] variants)
    {
        Id = id;
        Group = group;
        DurationMs = durationMs;
        Loop = loop;
        Priority = priority;
        LinesKey = linesKey;
        MoodDelta = moodDelta;
        Variants = variants ?? Array.Empty<string>();
    }
}

/// <summary>内置动作注册表（纯逻辑装配；皮肤包/扩展动作后续追加）。</summary>
public static class PetActionRegistry
{
    private static readonly List<PetActionDef> Builtin = new List<PetActionDef>
    {
        new PetActionDef("idle", PetActionGroup.Rest, 0, true, 10, "idle", 0f, Array.Empty<string>()),
        new PetActionDef("hover", PetActionGroup.Micro, 2000, true, 20, "idle", 0f, Array.Empty<string>()),
        new PetActionDef("drag", PetActionGroup.Interact, 0, true, 100, "", 0f, Array.Empty<string>()),
        new PetActionDef("fling", PetActionGroup.Interact, 0, true, 95, "", 0f, Array.Empty<string>()),
        new PetActionDef("happy", PetActionGroup.Interact, 1500, false, 80, "click", 6f,
            new[] { "wave", "surprised", "tsundere", "bounce", "giggle" }),
        new PetActionDef("talk", PetActionGroup.Interact, 2000, false, 80, "talk", 0f,
            new[] { "thinking", "speaking" }),
        new PetActionDef("eat", PetActionGroup.Feed, 3000, false, 80, "feed", 14f,
            new[] { "gulp", "chew", "sniff", "hide", "share", "lick" }),
        new PetActionDef("sleep", PetActionGroup.Rest, 0, true, 5, "sleep", 0f, Array.Empty<string>()),
        new PetActionDef("wake", PetActionGroup.Rest, 900, false, 30, "wake", 0f, Array.Empty<string>()),
        new PetActionDef("focus", PetActionGroup.Study, 0, true, 60, "focus", 0f, Array.Empty<string>()),
        new PetActionDef("remind", PetActionGroup.Micro, 5000, false, 65, "remind", 0f, Array.Empty<string>()),
        new PetActionDef("work", PetActionGroup.Study, 0, true, 40, "work", 0f,
            new[] { "study", "thinking", "organize" }),
        new PetActionDef("dizzy", PetActionGroup.Micro, 1500, false, 30, "", 0f, Array.Empty<string>()),
        new PetActionDef("celebrate", PetActionGroup.Celebrate, 2000, false, 65, "focusDone", 0f, Array.Empty<string>()),
        // 待机小剧场 10 段（原创几何绘制，见 pet-action-model §3.7）。
        new PetActionDef("theater:spin", PetActionGroup.Rest, 2200, false, 10, "idle", 0f, Array.Empty<string>()),
        new PetActionDef("theater:book", PetActionGroup.Rest, 2600, false, 10, "idle", 0f, Array.Empty<string>()),
        new PetActionDef("theater:stars", PetActionGroup.Rest, 2000, false, 10, "idle", 0f, Array.Empty<string>()),
        new PetActionDef("theater:yawn", PetActionGroup.Rest, 1800, false, 10, "idle", 0f, Array.Empty<string>()),
        new PetActionDef("theater:moon", PetActionGroup.Rest, 2400, false, 10, "idle", 0f, Array.Empty<string>()),
        new PetActionDef("theater:count-stars", PetActionGroup.Rest, 2800, false, 10, "idle", 0f, Array.Empty<string>()),
        new PetActionDef("theater:rub-eyes", PetActionGroup.Rest, 1600, false, 10, "idle", 0f, Array.Empty<string>()),
        new PetActionDef("theater:mini-cheer", PetActionGroup.Rest, 2000, false, 10, "idle", 0f, Array.Empty<string>()),
        new PetActionDef("theater:underline", PetActionGroup.Rest, 2400, false, 10, "work", 0f, Array.Empty<string>()),
        new PetActionDef("theater:page-flip", PetActionGroup.Rest, 2200, false, 10, "work", 0f, Array.Empty<string>())
    };

    /// <summary>全部内置动作定义（只读列表）。</summary>
    public static IReadOnlyList<PetActionDef> All { get { return Builtin; } }

    /// <summary>按 id 查找；未找到返回 null。</summary>
    public static PetActionDef Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        return Builtin.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>按关键字搜索（id/group/linesKey 包含匹配，忽略大小写）。</summary>
    public static IReadOnlyList<PetActionDef> Search(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return Builtin.ToList();
        string k = keyword.Trim();
        return Builtin.Where(a =>
            (a.Id != null && a.Id.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) ||
            (a.Group != null && a.Group.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) ||
            (a.LinesKey != null && a.LinesKey.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
    }

    /// <summary>全部分组名（保序去重）。</summary>
    public static IReadOnlyList<string> Groups()
    {
        return Builtin.Select(a => a.Group).Distinct().ToList();
    }
}

/// <summary>待机子动作调度器：不连续重复；按精力/时段加权；间隔 8–20s。</summary>
public static class IdleScheduler
{
    private const int MinDelayMs = 8000;
    private const int MaxDelayMs = 20000;

    // 剧场候选（id, 白天权重, 夜间权重）。
    private static readonly string[] TheaterIds =
    {
        "theater:spin", "theater:book", "theater:stars", "theater:yawn", "theater:moon",
        "theater:count-stars", "theater:rub-eyes", "theater:mini-cheer", "theater:underline", "theater:page-flip"
    };

    /// <summary>下一次待机动作延迟（ms），落在 8–20s 区间。</summary>
    public static int NextDelayMs(Random rng)
    {
        Random r = rng ?? new Random();
        return r.Next(MinDelayMs, MaxDelayMs + 1);
    }

    /// <summary>
    /// 挑选下一个待机子动作 id。recent 为最近播放列表（末位即上一次，不重复）；
    /// energy01 ∈ [0,1]，低精力减少轻快项；hourOfDay 22–6 偏静态/犯困项。无可选返回 null。
    /// </summary>
    public static string Pick(string[] recent, Random rng, float energy01, int hourOfDay)
    {
        Random r = rng ?? new Random();
        float energy = energy01 < 0 ? 0 : energy01 > 1 ? 1 : energy01;
        string last = recent != null && recent.Length > 0 ? recent[recent.Length - 1] : null;

        bool night = hourOfDay >= 22 || hourOfDay < 6;
        var pool = new List<KeyValuePair<string, int>>();
        foreach (string id in TheaterIds)
        {
            if (id == last) continue;
            int w = night ? 2 : 4;
            // 低精力：轻快/欢呼项降权；夜间：犯困/月亮项加权。
            if (id == "theater:mini-cheer" || id == "theater:stars") w = (int)(w * (0.3f + energy));
            if (id == "theater:yawn" || id == "theater:moon" || id == "theater:rub-eyes") w += night ? 3 : 1;
            pool.Add(new KeyValuePair<string, int>(id, Math.Max(1, w)));
        }
        if (pool.Count == 0) return null;

        int total = pool.Sum(p => p.Value);
        int roll = r.Next(total);
        foreach (var p in pool)
        {
            roll -= p.Value;
            if (roll < 0) return p.Key;
        }
        return pool[pool.Count - 1].Key;
    }
}

/// <summary>热键纯解析（口径对齐基线 App.cs ParseHotkey；不引用 WinForms Keys 枚举）。</summary>
public static class PetHotkey
{
    // Win32 修饰符标志（与 RegisterHotKey 一致）。
    public const int ModAlt = 0x0001;
    public const int ModCtrl = 0x0002;
    public const int ModShift = 0x0004;
    public const int ModWin = 0x0008;
    private const int ModNoRepeat = 0x4000;

    // 功能键 / 常见键名 → VK 码（基线 Enum.Parse(Keys) 的子集，纯逻辑内置表）。
    private static readonly Dictionary<string, int> NamedKeys = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        { "escape", 0x1B }, { "esc", 0x1B },
        { "enter", 0x0D }, { "return", 0x0D }, { "tab", 0x09 },
        { "space", 0x20 }, { "spacebar", 0x20 },
        { "backspace", 0x08 }, { "delete", 0x2E }, { "del", 0x2E },
        { "insert", 0x2D }, { "ins", 0x2D },
        { "home", 0x24 }, { "end", 0x23 },
        { "pageup", 0x21 }, { "prior", 0x21 },
        { "pagedown", 0x22 }, { "next", 0x22 },
        { "up", 0x26 }, { "down", 0x28 }, { "left", 0x25 }, { "right", 0x27 },
        { "f1", 0x70 }, { "f2", 0x71 }, { "f3", 0x72 }, { "f4", 0x73 },
        { "f5", 0x74 }, { "f6", 0x75 }, { "f7", 0x76 }, { "f8", 0x77 },
        { "f9", 0x78 }, { "f10", 0x79 }, { "f11", 0x7A }, { "f12", 0x7B }
    };

    /// <summary>
    /// 解析热键串（如 Alt+Q / Ctrl+Shift+S / Win+F1）。成功返回 true；
    /// modifiers 含 MOD_NOREPEAT 与修饰符位，vk 为虚拟键码。非法键返回 false。
    /// </summary>
    public static bool Parse(string spec, out int modifiers, out int vk)
    {
        modifiers = ModNoRepeat;
        vk = 0;
        if (string.IsNullOrWhiteSpace(spec)) return false;

        string[] parts = spec.Split('+');
        if (parts.Length == 0) return false;

        for (int i = 0; i < parts.Length - 1; i++)
        {
            string m = parts[i].Trim().ToLowerInvariant();
            if (m == "alt") modifiers |= ModAlt;
            else if (m == "ctrl" || m == "control") modifiers |= ModCtrl;
            else if (m == "shift") modifiers |= ModShift;
            else if (m == "win" || m == "windows" || m == "meta") modifiers |= ModWin;
            else return false;
        }

        string key = parts[parts.Length - 1].Trim();
        if (key.Length == 0) return false;

        if (key.Length == 1)
        {
            char c = char.ToUpperInvariant(key[0]);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) { vk = (int)c; return true; }
            return false;
        }

        int named;
        if (NamedKeys.TryGetValue(key, out named)) { vk = named; return vk != 0; }
        return false;
    }
}
