using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// ============================================================================
// Wave 2a · w2-pet-core · PetPreferences.cs
// 桌宠用户偏好 schema v1：默认值 / 字典解析 / 归一化钳制 / 迁移 / 回写 / 逐键补丁。
// 纯逻辑：不引 WinForms / System.Drawing，不引用 App./AiBridge. 静态类型。
// 运行态 growth/focus 不在本偏好块内（宿主权威独立 meta）。
// ============================================================================

/// <summary>台词偏好（lines 嵌套块）。</summary>
public sealed class PetLinesPref
{
    /// <summary>台词开关。</summary>
    public bool Enabled = true;
    /// <summary>模式：shuffle / random。</summary>
    public string Mode = "shuffle";
    /// <summary>分场景自定义台词：scene → 台词数组。</summary>
    public Dictionary<string, string[]> Custom = new Dictionary<string, string[]>();

    /// <summary>合法场景键。</summary>
    public static readonly string[] SceneKeys = { "click", "feed", "idle", "focus", "sleep", "wake", "sit" };
    /// <summary>合法模式。</summary>
    public static readonly string[] ModeIds = { "shuffle", "random" };

    /// <summary>深拷贝。</summary>
    public PetLinesPref Clone()
    {
        var c = new PetLinesPref { Enabled = Enabled, Mode = Mode };
        foreach (var kv in Custom) c.Custom[kv.Key] = kv.Value == null ? Array.Empty<string>() : (string[])kv.Value.Clone();
        return c;
    }
}

/// <summary>待机脚本/小剧场偏好（scripts 嵌套块）。</summary>
public sealed class PetScriptsPref
{
    /// <summary>待机动作开关。</summary>
    public bool Enabled = true;
    /// <summary>小剧场开关。</summary>
    public bool Theater = true;
}

/// <summary>桌宠偏好 schema v1（settings.pet 用户偏好块）。</summary>
public sealed class PetPreferences
{
    // ---- 枚举白名单（供 store/mock/宿主三端对齐）----
    /// <summary>气泡内容项合法 id（旧键保留，v4 起不再驱动 UI 气泡）。</summary>
    public static readonly string[] BubbleContentIds = { "balance", "usage", "study", "message" };
    /// <summary>形态合法 id（v4 起仅 whale 生效；旧 classic/capsule/full/ring 仅作旧档解析兼容）。</summary>
    public static readonly string[] FormIds = { "whale", "classic", "capsule", "full", "ring" };
    /// <summary>省电模式合法 id。</summary>
    public static readonly string[] PowerSaveIds = { "auto", "on", "off" };
    /// <summary>环样式合法 id。</summary>
    public static readonly string[] RingStyleIds = { "none", "avatar", "progress", "level" };
    /// <summary>主题合法 id。</summary>
    public static readonly string[] ThemeIds = { "auto", "dark", "light" };
    /// <summary>鲸鱼娘活动模式合法 id：自由散步 / 跟随鼠标 / 原地待着。</summary>
    public static readonly string[] WhaleModeIds = { "wander", "follow", "still" };
    /// <summary>皮肤合法 id（V11.10.0 契约 13 套，顺序即 SkinCode；旧 amber 迁移为 caramel）。</summary>
    public static readonly string[] SkinIds =
    {
        "original", "deepsea", "sakura", "mint", "twilight", "caramel",
        "silver", "ink", "ember", "jyn-anyejinjin", "jyn-lanhainishang",
        "jyn-bingjing", "foxtail"
    };

    /// <summary>
    /// 本 schema 版本号。v2：新增 whale 形态与 roam 自由散步；
    /// v3：新增鲸鱼娘三模式（whaleMode）、硬件状态提醒（sysMonitor）、天气城市（weatherCity）；
    /// v4：形态统一归一化为 whale，旧信息气泡停用（bubbleOn 默认 false），新增皮肤（skin）。
    /// </summary>
    public const int CurrentVersion = 4;

    /// <summary>允许经 petApplyPatch 写入的偏好键白名单（不含 growth/focus 运行态）。</summary>
    public static readonly string[] PrefKeys =
    {
        "version", "bubbleOn", "bubbleContent", "bubbleRefreshSec", "bubbleItems",
        "form", "scale", "opacity", "alwaysOnTop", "animations", "x", "y",
        "lines", "scripts", "pack", "autoHide", "powerSave",
        "ringStyle", "showLevelBadge", "theme", "roam",
        "whaleMode", "sysMonitor", "weatherCity", "skin", "passThrough", "autoStart"
    };

    // ---- 字段（默认值 = 现状外观，向后兼容）----
    /// <summary>schema 版本。</summary>
    public int Version = CurrentVersion;
    /// <summary>气泡总开关（旧键保留；v4 起不再驱动 UI 信息气泡，默认 false）。</summary>
    public bool BubbleOn = false;
    /// <summary>气泡主内容（旧键保留）：balance/usage/study/message。</summary>
    public string BubbleContent = "balance";
    /// <summary>气泡刷新间隔（秒），clamp 5–300。</summary>
    public int BubbleRefreshSec = 15;
    /// <summary>气泡事项多选+排序；缺省由 BubbleContent 映射。</summary>
    public string[] BubbleItems = { "balance" };
    /// <summary>形态：v4 起恒为 whale；旧 classic/capsule/full/ring 仅解析兼容。</summary>
    public string Form = "whale";
    /// <summary>皮肤：13 套契约 id 之一，非法 / 缺失回退 original（旧 amber 迁移 caramel）。</summary>
    public string Skin = "original";
    /// <summary>
    /// 自由散步（仅 whale 形态生效）：待机时在桌面缓慢走动，三视图随方向切换。
    /// 兼容旧字段：作为 <see cref="WhaleMode"/> 的派生只读语义保留（still 时 false，其余 true），
    /// 前端旧调用点仍可读写；归一化阶段以 WhaleMode 为准同步回写。
    /// </summary>
    public bool Roam = true;
    /// <summary>鲸鱼娘活动模式：wander 自由散步 / follow 跟随鼠标 / still 原地待着。</summary>
    public string WhaleMode = "wander";
    /// <summary>硬件状态提醒（CPU / 内存 / GPU 温度后台巡检）开关。</summary>
    public bool SysMonitor = true;
    /// <summary>天气查询城市名（去空白，最长 24 字符；空回退“哈尔滨”）。</summary>
    public string WeatherCity = "哈尔滨";
    /// <summary>缩放，clamp 0.6–1.6（只做 clamp，不做离散化）。</summary>
    public double Scale = 1.0;
    /// <summary>不透明度，clamp 0.30–1.00。</summary>
    public double Opacity = 1.0;
    /// <summary>始终置顶。</summary>
    public bool AlwaysOnTop = true;
    /// <summary>桌宠动画开关（pet 级，勿与顶层 animations 混淆）。</summary>
    public bool Animations = true;
    /// <summary>记忆位置 X（null = 默认右下角）。</summary>
    public int? X = null;
    /// <summary>记忆位置 Y（null = 默认右下角）。</summary>
    public int? Y = null;
    /// <summary>台词块。</summary>
    public PetLinesPref Lines = new PetLinesPref();
    /// <summary>脚本/小剧场块。</summary>
    public PetScriptsPref Scripts = new PetScriptsPref();
    /// <summary>已启用皮肤包 id（空 = 内置）。</summary>
    public string Pack = "";
    /// <summary>全屏前台自动隐藏。</summary>
    public bool AutoHide = true;
    /// <summary>鼠标穿透：开启后桌宠不响应鼠标点击（WS_EX_TRANSPARENT）。</summary>
    public bool PassThrough = false;
    /// <summary>开机自启：写 HKCU Run 键，默认 false。</summary>
    public bool AutoStart = false;
    /// <summary>省电模式：auto/on/off。</summary>
    public string PowerSave = "auto";
    /// <summary>头像环样式。</summary>
    public string RingStyle = "avatar";
    /// <summary>等级徽标开关。</summary>
    public bool ShowLevelBadge = false;
    /// <summary>主题：auto/dark/light。</summary>
    public string Theme = "auto";

    /// <summary>未识别键原样保留（不参与渲染，向前兼容）。</summary>
    public Dictionary<string, object> Extra = new Dictionary<string, object>();

    /// <summary>返回全默认偏好（= 现状外观）。</summary>
    public static PetPreferences Defaults()
    {
        return new PetPreferences();
    }

    // ------------------------------------------------------------------ 解析

    private static bool GetBool(Dictionary<string, object> d, string key, bool def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        object v = d[key];
        if (v is bool) return (bool)v;
        return string.Equals(Convert.ToString(v, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetStr(Dictionary<string, object> d, string key, string def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        return MiniJson.Str(d, key, def);
    }

    private static int GetInt(Dictionary<string, object> d, string key, int def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        long n;
        return long.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? (int)n : def;
    }

    private static double GetDouble(Dictionary<string, object> d, string key, double def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        double n;
        return double.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture),
            NumberStyles.Float, CultureInfo.InvariantCulture, out n) ? n : def;
    }

    private static int? GetIntNull(Dictionary<string, object> d, string key)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return null;
        long n;
        return long.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? (int?)n : null;
    }

    private static string ValidateEnum(string value, string[] ids, string def)
    {
        if (string.IsNullOrWhiteSpace(value)) return def;
        string t = value.Trim();
        foreach (string id in ids) { if (string.Equals(id, t, StringComparison.OrdinalIgnoreCase)) return id; }
        return def;
    }

    /// <summary>皮肤 id 归一化：旧存档 `amber` 一次性迁移为 `caramel`；其余原样返回。</summary>
    private static string NormalizeSkin(string value)
    {
        if (string.Equals(value, "amber", StringComparison.OrdinalIgnoreCase)) return "caramel";
        return value;
    }

    /// <summary>
    /// 从存档字典解析偏好。null/非 dict → 全默认；缺键补默；非法枚举显式回退默认；
    /// 数值就地钳制；未知键保留进 Extra。
    /// </summary>
    public static PetPreferences Parse(Dictionary<string, object> petDict)
    {
        var pref = new PetPreferences();
        if (petDict == null) return pref;

        // 旧档 version 缺失/0 走迁移阶梯；读到正整数则记录。
        int ver = GetInt(petDict, "version", 0);
        pref.Version = ver <= 0 ? 0 : ver;

        pref.BubbleOn = GetBool(petDict, "bubbleOn", false);
        pref.BubbleContent = ValidateEnum(GetStr(petDict, "bubbleContent", "balance"), BubbleContentIds, "balance");
        pref.BubbleRefreshSec = GetInt(petDict, "bubbleRefreshSec", 15);
        pref.Form = ValidateEnum(GetStr(petDict, "form", "whale"), FormIds, "whale");
        pref.Skin = ValidateEnum(NormalizeSkin(GetStr(petDict, "skin", "original")), SkinIds, "original");
        bool roamOld = GetBool(petDict, "roam", true);
        // v3：whaleMode 显式写入优先；旧档无 whaleMode 时按 roam 映射（roam=false → 原地待着）。
        string modeRaw = GetStr(petDict, "whaleMode", "");
        pref.WhaleMode = ValidateEnum(modeRaw, WhaleModeIds, roamOld ? "wander" : "still");
        pref.SysMonitor = GetBool(petDict, "sysMonitor", true);
        pref.WeatherCity = CleanCity(GetStr(petDict, "weatherCity", "哈尔滨"));
        pref.Roam = roamOld;
        pref.Scale = GetDouble(petDict, "scale", 1.0);
        pref.Opacity = GetDouble(petDict, "opacity", 1.0);
        pref.AlwaysOnTop = GetBool(petDict, "alwaysOnTop", true);
        pref.Animations = GetBool(petDict, "animations", true);
        pref.X = GetIntNull(petDict, "x");
        pref.Y = GetIntNull(petDict, "y");
        pref.Pack = GetStr(petDict, "pack", "");
        pref.AutoHide = GetBool(petDict, "autoHide", true);
        pref.PassThrough = GetBool(petDict, "passThrough", false);
        pref.AutoStart = GetBool(petDict, "autoStart", false);
        pref.PowerSave = ValidateEnum(GetStr(petDict, "powerSave", "auto"), PowerSaveIds, "auto");
        pref.RingStyle = ValidateEnum(GetStr(petDict, "ringStyle", "avatar"), RingStyleIds, "avatar");
        pref.ShowLevelBadge = GetBool(petDict, "showLevelBadge", false);
        pref.Theme = ValidateEnum(GetStr(petDict, "theme", "auto"), ThemeIds, "auto");

        // bubbleItems：过滤未知项/空串；空数组由旧 bubbleContent 种子映射。
        var items = MiniJson.Strings(petDict.ContainsKey("bubbleItems") ? petDict["bubbleItems"] : null);
        var filtered = items.Where(i => BubbleContentIds.Contains(i, StringComparer.OrdinalIgnoreCase)).Distinct().ToList();
        pref.BubbleItems = filtered.Count > 0 ? filtered.ToArray() : new[] { pref.BubbleContent };

        // lines / scripts 嵌套块深合并默认。
        var linesDict = MiniJson.Obj(petDict.ContainsKey("lines") ? petDict["lines"] : null);
        if (linesDict != null)
        {
            pref.Lines.Enabled = GetBool(linesDict, "enabled", true);
            pref.Lines.Mode = ValidateEnum(GetStr(linesDict, "mode", "shuffle"), PetLinesPref.ModeIds, "shuffle");
            var custom = MiniJson.Obj(linesDict.ContainsKey("custom") ? linesDict["custom"] : null);
            if (custom != null)
            {
                foreach (var scene in PetLinesPref.SceneKeys)
                {
                    var arr = MiniJson.Strings(custom.ContainsKey(scene) ? custom[scene] : null);
                    arr = arr.Where(s => s.Length > 0 && s.Length <= 80).Take(20).ToList();
                    if (arr.Count > 0) pref.Lines.Custom[scene] = arr.ToArray();
                }
            }
        }
        var scriptsDict = MiniJson.Obj(petDict.ContainsKey("scripts") ? petDict["scripts"] : null);
        if (scriptsDict != null)
        {
            pref.Scripts.Enabled = GetBool(scriptsDict, "enabled", true);
            pref.Scripts.Theater = GetBool(scriptsDict, "theater", true);
        }

        // 未知键保留（白名单外）。
        var whitelist = new HashSet<string>(PrefKeys, StringComparer.OrdinalIgnoreCase);
        foreach (var kv in petDict)
        {
            if (!whitelist.Contains(kv.Key)) pref.Extra[kv.Key] = kv.Value;
        }

        pref.Normalize();
        pref.Migrate(pref.Version);
        return pref;
    }

    /// <summary>就地钳制数值与枚举（不保留脏值）。</summary>
    public void Normalize()
    {
        Scale = Math.Max(0.6, Math.Min(1.6, Scale));
        Opacity = Math.Max(0.30, Math.Min(1.00, Opacity));
        BubbleRefreshSec = Math.Max(5, Math.Min(300, BubbleRefreshSec <= 0 ? 15 : BubbleRefreshSec));
        BubbleContent = ValidateEnum(BubbleContent, BubbleContentIds, "balance");
        // v4 起形态统一为 whale：旧 classic/capsule/full/ring 不再出现于 UI。
        Form = "whale";
        Skin = ValidateEnum(NormalizeSkin(Skin), SkinIds, "original");
        PowerSave = ValidateEnum(PowerSave, PowerSaveIds, "auto");
        RingStyle = ValidateEnum(RingStyle, RingStyleIds, "avatar");
        Theme = ValidateEnum(Theme, ThemeIds, "auto");
        Lines.Mode = ValidateEnum(Lines.Mode, PetLinesPref.ModeIds, "shuffle");
        if (BubbleItems == null || BubbleItems.Length == 0) BubbleItems = new[] { BubbleContent };
        var kept = BubbleItems.Where(i => BubbleContentIds.Contains(i, StringComparer.OrdinalIgnoreCase)).Distinct().ToList();
        BubbleItems = kept.Count > 0 ? kept.ToArray() : new[] { BubbleContent };
        if (Pack == null) Pack = "";
        WhaleMode = ValidateEnum(WhaleMode, WhaleModeIds, "wander");
        WeatherCity = CleanCity(WeatherCity);
        // Roam 作为派生语义：still 原地待着 → false，其余模式 → true。
        Roam = WhaleMode != "still";
    }

    /// <summary>城市名清理：去首尾空白 / 截断 24 字符；空串回退“哈尔滨”。</summary>
    private static string CleanCity(string city)
    {
        string t = (city ?? "").Trim();
        if (t.Length > 24) t = t.Substring(0, 24);
        return t.Length == 0 ? "哈尔滨" : t;
    }

    /// <summary>
    /// 按旧版本阶梯补键（不破坏已保存值）。v0/旧三键档 → bubbleItems 由 bubbleContent 种子；
    /// v1 → v2：classic 无包迁移为 whale；v3 不再补键，whaleMode/sysMonitor/weatherCity
    /// 已在 Parse 阶段按旧档 roam 映射并归一化；v4：形态统一归一化为 whale，旧信息气泡
    /// 停用（BubbleOn 强制 false），皮肤缺省回退 original。
    /// </summary>
    public void Migrate(int fromVersion)
    {
        if (fromVersion >= CurrentVersion) { Version = CurrentVersion; return; }
        if (BubbleItems == null || BubbleItems.Length == 0) BubbleItems = new[] { BubbleContent };
        if (fromVersion < 2)
        {
            // v1 → v2：旧默认形态 classic（单个圆球）一次性迁移为鲸鱼娘·大肥鱼（whale）；
            // 显式启用过皮肤包的用户保持原样，其余形态选择（capsule/full/ring）不动。
            if (string.Equals(Form, "classic", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(Pack))
                Form = "whale";
        }
        if (fromVersion < 4)
        {
            // v3 → v4：旧形态（含 capsule/full/ring）统一归一化为 whale；旧信息气泡停用。
            Form = "whale";
            BubbleOn = false;
        }
        Version = CurrentVersion;
    }

    /// <summary>回写为 settings.pet 字典（含嵌套块与 Extra 未知键）。</summary>
    public Dictionary<string, object> ToDictionary()
    {
        Normalize();
        var d = new Dictionary<string, object>
        {
            ["version"] = Version,
            ["bubbleOn"] = BubbleOn,
            ["bubbleContent"] = BubbleContent,
            ["bubbleRefreshSec"] = BubbleRefreshSec,
            ["bubbleItems"] = new List<object>(BubbleItems),
            ["form"] = Form,
            ["skin"] = Skin,
            ["roam"] = Roam,
            ["whaleMode"] = WhaleMode,
            ["sysMonitor"] = SysMonitor,
            ["weatherCity"] = WeatherCity,
            ["scale"] = Scale,
            ["opacity"] = Opacity,
            ["alwaysOnTop"] = AlwaysOnTop,
            ["animations"] = Animations,
            ["x"] = (object)X,
            ["y"] = (object)Y,
            ["pack"] = Pack,
            ["autoHide"] = AutoHide,
            ["passThrough"] = PassThrough,
            ["autoStart"] = AutoStart,
            ["powerSave"] = PowerSave,
            ["ringStyle"] = RingStyle,
            ["showLevelBadge"] = ShowLevelBadge,
            ["theme"] = Theme,
            ["lines"] = new Dictionary<string, object>
            {
                ["enabled"] = Lines.Enabled,
                ["mode"] = Lines.Mode,
                ["custom"] = new Dictionary<string, object>()
            },
            ["scripts"] = new Dictionary<string, object>
            {
                ["enabled"] = Scripts.Enabled,
                ["theater"] = Scripts.Theater
            }
        };
        var custom = (Dictionary<string, object>)d["lines"];
        foreach (var kv in Lines.Custom) custom[kv.Key] = new List<object>(kv.Value);

        foreach (var kv in Extra) d[kv.Key] = kv.Value;
        return d;
    }

    /// <summary>
    /// 逐键应用补丁（petApplyPatch 用）：只接受白名单偏好键；growth/focus 运行态被忽略；
    /// lines/scripts 嵌套块深合并。返回同一个 cur 对象。
    /// </summary>
    public static PetPreferences ApplyPatch(PetPreferences cur, Dictionary<string, object> patch)
    {
        if (cur == null) cur = new PetPreferences();
        if (patch == null) return cur;

        var whitelist = new HashSet<string>(PrefKeys, StringComparer.OrdinalIgnoreCase);
        foreach (var kv in patch)
        {
            if (!whitelist.Contains(kv.Key)) continue;
            string key = kv.Key;
            object v = kv.Value;

            switch (key.ToLowerInvariant())
            {
                case "bubbleon": cur.BubbleOn = v is bool ? (bool)v : GetBool(patch, key, cur.BubbleOn); break;
                case "bubblecontent": cur.BubbleContent = ValidateEnum(Convert.ToString(v, CultureInfo.InvariantCulture), BubbleContentIds, cur.BubbleContent); break;
                case "bubblerefreshsec": cur.BubbleRefreshSec = GetInt(patch, key, cur.BubbleRefreshSec); break;
                case "bubbleitems":
                    var items = MiniJson.Strings(v);
                    var kept = items.Where(i => BubbleContentIds.Contains(i, StringComparer.OrdinalIgnoreCase)).Distinct().ToList();
                    cur.BubbleItems = kept.Count > 0 ? kept.ToArray() : new[] { cur.BubbleContent };
                    break;
                case "form": cur.Form = ValidateEnum(Convert.ToString(v, CultureInfo.InvariantCulture), FormIds, cur.Form); break;
                case "skin": cur.Skin = ValidateEnum(NormalizeSkin(Convert.ToString(v, CultureInfo.InvariantCulture)), SkinIds, cur.Skin); break;
                case "roam":
                {
                    // 兼容旧键：roam=false → still；roam=true 且当前 still → wander；其余不动。
                    bool roamPatch = v is bool ? (bool)v : GetBool(patch, key, cur.Roam);
                    if (!roamPatch) cur.WhaleMode = "still";
                    else if (cur.WhaleMode == "still") cur.WhaleMode = "wander";
                    break;
                }
                case "whalemode": cur.WhaleMode = ValidateEnum(Convert.ToString(v, CultureInfo.InvariantCulture), WhaleModeIds, cur.WhaleMode); break;
                case "sysmonitor": cur.SysMonitor = v is bool ? (bool)v : GetBool(patch, key, cur.SysMonitor); break;
                case "weathercity": cur.WeatherCity = CleanCity(Convert.ToString(v, CultureInfo.InvariantCulture)); break;
                case "scale": cur.Scale = GetDouble(patch, key, cur.Scale); break;
                case "opacity": cur.Opacity = GetDouble(patch, key, cur.Opacity); break;
                case "alwaysontop": cur.AlwaysOnTop = v is bool ? (bool)v : GetBool(patch, key, cur.AlwaysOnTop); break;
                case "animations": cur.Animations = v is bool ? (bool)v : GetBool(patch, key, cur.Animations); break;
                case "x": cur.X = GetIntNull(patch, "x"); break;
                case "y": cur.Y = GetIntNull(patch, "y"); break;
                case "pack": cur.Pack = Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""; break;
                case "autohide": cur.AutoHide = v is bool ? (bool)v : GetBool(patch, key, cur.AutoHide); break;
                case "passthrough": cur.PassThrough = v is bool ? (bool)v : GetBool(patch, key, cur.PassThrough); break;
                case "autostart": cur.AutoStart = v is bool ? (bool)v : GetBool(patch, key, cur.AutoStart); break;
                case "powersave": cur.PowerSave = ValidateEnum(Convert.ToString(v, CultureInfo.InvariantCulture), PowerSaveIds, cur.PowerSave); break;
                case "ringstyle": cur.RingStyle = ValidateEnum(Convert.ToString(v, CultureInfo.InvariantCulture), RingStyleIds, cur.RingStyle); break;
                case "showlevelbadge": cur.ShowLevelBadge = v is bool ? (bool)v : GetBool(patch, key, cur.ShowLevelBadge); break;
                case "theme": cur.Theme = ValidateEnum(Convert.ToString(v, CultureInfo.InvariantCulture), ThemeIds, cur.Theme); break;
                // schema 版本由宿主掌控：旧前端默认携带 version:1 的补丁不得把版本号写回 1，
                // 否则每次启动都会重复触发 v1→v2 的 classic→whale 迁移。
                case "version": cur.Version = CurrentVersion; break;
                case "lines":
                    var lp = MiniJson.Obj(v);
                    if (lp != null)
                    {
                        if (lp.ContainsKey("enabled")) cur.Lines.Enabled = GetBool(lp, "enabled", cur.Lines.Enabled);
                        if (lp.ContainsKey("mode")) cur.Lines.Mode = ValidateEnum(GetStr(lp, "mode", cur.Lines.Mode), PetLinesPref.ModeIds, cur.Lines.Mode);
                        var custom = MiniJson.Obj(lp.ContainsKey("custom") ? lp["custom"] : null);
                        if (custom != null)
                        {
                            foreach (var scene in PetLinesPref.SceneKeys)
                            {
                                if (!custom.ContainsKey(scene)) continue;
                                var arr = MiniJson.Strings(custom[scene]);
                                arr = arr.Where(s => s.Length > 0 && s.Length <= 80).Take(20).ToList();
                                if (arr.Count > 0) cur.Lines.Custom[scene] = arr.ToArray();
                            }
                        }
                    }
                    break;
                case "scripts":
                    var sp = MiniJson.Obj(v);
                    if (sp != null)
                    {
                        if (sp.ContainsKey("enabled")) cur.Scripts.Enabled = GetBool(sp, "enabled", cur.Scripts.Enabled);
                        if (sp.ContainsKey("theater")) cur.Scripts.Theater = GetBool(sp, "theater", cur.Scripts.Theater);
                    }
                    break;
            }
        }

        cur.Normalize();
        return cur;
    }
}
