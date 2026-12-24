using System;
using System.Collections.Generic;
using System.Globalization;

// ============================================================================
// V11.10.0 · PetBehavior.cs
// 桌宠轻量行为纯逻辑：连点躺平、叫法计数（跨日重置）、每日问候 / 首见 / 久别 /
// 冷暖问候、触摸分区裁决、打工 roll 与睡觉回能、闲置角落漂移判定。
// 无 WinForms / System.Drawing 依赖，net48 BCL，可被控制台测试直接链接。
// 持久化走 meta `pet.behavior`（App.Store.GetMeta/SetMeta + MiniJson），字段：
// firstSeenMs / lastSeenMs / fatDate / fatCount / jingDate / jingCount /
// greetDate / treats / lastInteractMs / prevFatCount / prevJingCount。
// ============================================================================

/// <summary>行为持久化数据（纯数据结构，字段可被宿主就地改写）。</summary>
public sealed class PetBehaviorData
{
    /// <summary>首次见面时刻（epoch ms；0 = 从未见过）。</summary>
    public long FirstSeenMs;
    /// <summary>上次见面时刻（epoch ms）。</summary>
    public long LastSeenMs;
    /// <summary>今日叫法计数所属日期 yyyy-MM-dd（与 FatCount 配对）。</summary>
    public string FatDate = "";
    /// <summary>今日被叫「大肥鱼」次数。</summary>
    public int FatCount;
    /// <summary>今日叫法计数所属日期（与 JingCount 配对）。</summary>
    public string JingDate = "";
    /// <summary>今日被叫「鲸鲸」次数。</summary>
    public int JingCount;
    /// <summary>已播报问候的日期 yyyy-MM-dd（每天最多一次）。</summary>
    public string GreetDate = "";
    /// <summary>打工累计得到的零食 treats。</summary>
    public int Treats;
    /// <summary>上次交互时刻（epoch ms；用于闲置漂移判定）。</summary>
    public long LastInteractMs;
    /// <summary>跨日留存：前一天 fatCount（次日冷暖问候用）。</summary>
    public int PrevFatCount;
    /// <summary>跨日留存：前一天 jingCount（次日冷暖问候用）。</summary>
    public int PrevJingCount;
}

/// <summary>问候场景裁决结果。</summary>
public enum PetGreetKind
{
    /// <summary>无需播报。</summary>
    None,
    /// <summary>首次见面（shy）。</summary>
    First,
    /// <summary>久别重逢（reunited，&gt;30 分钟）。</summary>
    Reunited,
    /// <summary>次日冷脸（前一天 fatCount &gt;= 3，greet-cold）。</summary>
    Cold,
    /// <summary>次日暖心（前一天 jingCount &gt;= 3，greet-warm）。</summary>
    Warm
}

/// <summary>触摸分区裁决结果。</summary>
public sealed class PetTouchOutcome
{
    /// <summary>分区：head / body / legs。</summary>
    public string Zone;
    /// <summary>亲密度增量（可负，宿主 clamp 0..100）。</summary>
    public int IntimacyDelta;
    /// <summary>台词场景键（归属 PetWhaleLines 场景池）。</summary>
    public string LineScene;
}

/// <summary>桌宠行为纯逻辑（无 IO、无控件依赖）。</summary>
public static class PetBehavior
{
    // ---- 连点躺平 ----
    /// <summary>触发躺平所需点击次数。</summary>
    public const int ClickCountNeeded = 4;
    /// <summary>连点统计窗口 ms。</summary>
    public const long ClickWindowMs = 2600;
    /// <summary>躺平持续 ms。</summary>
    public const long LieDownMs = 6000;

    // ---- 问候 / 闲置 ----
    /// <summary>久别重逢阈值 ms（30 分钟）。</summary>
    public const long ReunitedMs = 30 * 60 * 1000;
    /// <summary>闲置漂移阈值 ms（10 分钟）。</summary>
    public const long IdleCornerMs = 10 * 60 * 1000;

    // ---- 打工 / 睡觉 ----
    /// <summary>新存档初始零食数量（显式存 0 则为 0；喂食成功才扣减）。</summary>
    public const int DefaultTreats = 3;
    /// <summary>打工 tick 间隔 ms（10 秒）。</summary>
    public const long WorkTickMs = 10000;
    /// <summary>打工成功率（50%）。</summary>
    public const double WorkSuccessProbability = 0.5;
    /// <summary>睡觉回能 tick 间隔 ms（30 秒）。</summary>
    public const long SleepTickMs = 30000;
    /// <summary>睡觉每 tick 精力恢复值（cap 100 由宿主钳制）。</summary>
    public const int SleepEnergyPerTick = 4;

    // ---- 触摸分区边界（窗口高度占比）----
    private const double HeadBelow = 0.34;
    private const double BodyBelow = 0.67;
    // 腿部分支概率：30% shy / 7% angry / 63% 普通。
    private const double LegShyRoll = 0.30;
    private const double LegAngryRoll = 0.37;

    // ---------------------------------------------------------------- 连点

    /// <summary>
    /// 登记一次左键单击：先裁掉窗口外的旧点击，再追加当前时刻；返回窗口内点击数。
    /// 入参 clicks 由宿主持有（纯逻辑不新建集合）。
    /// </summary>
    public static int AddClick(List<long> clicks, long nowMs)
    {
        PruneClicks(clicks, nowMs);
        if (clicks == null) return 0;
        clicks.Add(nowMs);
        return clicks.Count;
    }

    /// <summary>裁掉早于连点窗口的点击记录。</summary>
    public static void PruneClicks(List<long> clicks, long nowMs)
    {
        if (clicks == null) return;
        long cutoff = nowMs - ClickWindowMs;
        for (int i = clicks.Count - 1; i >= 0; i--)
        {
            if (clicks[i] < cutoff) clicks.RemoveAt(i);
        }
    }

    /// <summary>窗口内点击数是否达到躺平触发线。</summary>
    public static bool LieDownTriggered(int countInWindow)
    {
        return countInWindow >= ClickCountNeeded;
    }

    // ---------------------------------------------------------------- 叫法计数

    /// <summary>
    /// 记录一次「大肥鱼」叫法：跨日先清零并把旧计数留存到 PrevFatCount，再 +1。
    /// </summary>
    public static void RecordFat(PetBehaviorData d, long nowMs, string todayStr)
    {
        if (d == null) return;
        Rollover(ref d.FatDate, ref d.FatCount, ref d.PrevFatCount, todayStr);
        d.FatCount++;
    }

    /// <summary>记录一次「鲸鲸」叫法：跨日先清零并留存旧计数，再 +1。</summary>
    public static void RecordJing(PetBehaviorData d, long nowMs, string todayStr)
    {
        if (d == null) return;
        Rollover(ref d.JingDate, ref d.JingCount, ref d.PrevJingCount, todayStr);
        d.JingCount++;
    }

    private static void Rollover(ref string date, ref int count, ref int prevCount, string todayStr)
    {
        if (!string.Equals(date, todayStr, StringComparison.Ordinal))
        {
            prevCount = count;
            count = 0;
            date = todayStr ?? "";
        }
    }

    /// <summary>
    /// 加载时按当日归一：跨日的 fat/jing 计数留存到 Prev* 并清零。
    /// 覆盖「前一天叫法、次日未再叫法」的场景，保证次日冷暖问候读得到昨日计数。
    /// </summary>
    public static void NormalizeDaily(PetBehaviorData d, string todayStr)
    {
        if (d == null) return;
        if (!string.Equals(d.FatDate, todayStr, StringComparison.Ordinal))
        {
            d.PrevFatCount = d.FatCount;
            d.FatCount = 0;
            d.FatDate = todayStr ?? "";
        }
        if (!string.Equals(d.JingDate, todayStr, StringComparison.Ordinal))
        {
            d.PrevJingCount = d.JingCount;
            d.JingCount = 0;
            d.JingDate = todayStr ?? "";
        }
    }

    // ---------------------------------------------------------------- 问候裁决

    /// <summary>
    /// 启动问候裁决：首次 → First；否则间隔 &gt;30min → Reunited；
    /// 否则当天尚未播报过时，按前一天计数给 Cold / Warm；都不满足 → None。
    /// 不就地改写数据（是否标记已播报由宿主决定）。
    /// </summary>
    public static PetGreetKind DecideGreeting(PetBehaviorData d, long nowMs, string todayStr)
    {
        if (d == null) return PetGreetKind.None;
        if (d.FirstSeenMs <= 0) return PetGreetKind.First;
        if (d.LastSeenMs > 0 && nowMs - d.LastSeenMs > ReunitedMs) return PetGreetKind.Reunited;
        if (string.Equals(d.GreetDate, todayStr, StringComparison.Ordinal)) return PetGreetKind.None;

        // 冷暖问候只看前一天留存计数（Prev*）；当日计数不参与。
        if (d.PrevFatCount >= 3) return PetGreetKind.Cold;
        if (d.PrevJingCount >= 3) return PetGreetKind.Warm;
        return PetGreetKind.None;
    }

    /// <summary>问候场景 → PetWhaleLines 场景键。</summary>
    public static string GreetScene(PetGreetKind kind)
    {
        switch (kind)
        {
            case PetGreetKind.First: return "shy";
            case PetGreetKind.Reunited: return "reunited";
            case PetGreetKind.Cold: return "greetCold";
            case PetGreetKind.Warm: return "greetWarm";
            default: return "idle";
        }
    }

    // ---------------------------------------------------------------- 触摸分区

    /// <summary>按窗口高度占比 yRatio ∈ [0,1] 裁决分区：head / body / legs。</summary>
    public static string TouchZone(double yRatio)
    {
        if (yRatio < 0) yRatio = 0;
        if (yRatio > 1) yRatio = 1;
        if (yRatio < HeadBelow) return "head";
        if (yRatio < BodyBelow) return "body";
        return "legs";
    }

    /// <summary>
    /// 触摸裁决：头 +5 亲密；身体 +10；腿部 30% shy +10 / 7% 生气 -5 / 63% 普通 +0。
    /// roll ∈ [0,1) 由宿主随机源提供，便于边界测试。
    /// </summary>
    public static PetTouchOutcome ApplyTouch(string zone, double roll)
    {
        var o = new PetTouchOutcome { Zone = zone };
        switch (zone)
        {
            case "head":
                o.IntimacyDelta = 5;
                o.LineScene = "touchHead";
                break;
            case "body":
                o.IntimacyDelta = 10;
                o.LineScene = "touchBody";
                break;
            default:
                o.Zone = "legs";
                if (roll < LegShyRoll) { o.IntimacyDelta = 10; o.LineScene = "legShy"; }
                else if (roll < LegAngryRoll) { o.IntimacyDelta = -5; o.LineScene = "legAngry"; }
                else { o.IntimacyDelta = 0; o.LineScene = "legNormal"; }
                break;
        }
        return o;
    }

    // ---------------------------------------------------------------- 打工 / 睡觉

    /// <summary>打工 roll：roll ∈ [0,1)，小于成功率即成功。</summary>
    public static bool WorkRoll(double roll, double successProbability)
    {
        if (successProbability < 0) successProbability = 0;
        if (successProbability > 1) successProbability = 1;
        return roll < successProbability;
    }

    /// <summary>尝试消耗 1 个零食：库存 >0 才扣减，返回是否成功（冷却 / 缺货不扣）。</summary>
    public static bool TryConsumeTreat(PetBehaviorData d)
    {
        if (d == null || d.Treats <= 0) return false;
        d.Treats--;
        return true;
    }

    /// <summary>
    /// 睡觉回能：按经过秒数折算 30s tick 数，返回精力增量（0..剩余上限由宿主钳制）。
    /// </summary>
    public static int SleepEnergyGain(double elapsedSec)
    {
        if (elapsedSec < 0) elapsedSec = 0;
        int ticks = (int)Math.Floor(elapsedSec / (SleepTickMs / 1000.0));
        return ticks * SleepEnergyPerTick;
    }

    // ---------------------------------------------------------------- jyn 点击动作

    /// <summary>
    /// jyn 皮肤单击动作轨按概率选取；无动作返回空串。
    /// anyejinjin 30% angry；lanhainishang 30% lift_skirt；
    /// bingjing 33.33% staff / 33.33% angry / 33.34% tsundere。
    /// </summary>
    public static string PickJynClickAction(string skinId, double roll)
    {
        if (string.IsNullOrEmpty(skinId)) return "";
        if (skinId.Equals("jyn-anyejinjin", StringComparison.OrdinalIgnoreCase))
            return roll < 0.30 ? "angry" : "";
        if (skinId.Equals("jyn-lanhainishang", StringComparison.OrdinalIgnoreCase))
            return roll < 0.30 ? "lift_skirt" : "";
        if (skinId.Equals("jyn-bingjing", StringComparison.OrdinalIgnoreCase))
        {
            if (roll < 1.0 / 3.0) return "staff";
            if (roll < 2.0 / 3.0) return "angry";
            return "tsundere";
        }
        return "";
    }

    // ---------------------------------------------------------------- 序列化

    /// <summary>序列化为字典（持久化 / RPC 回包用）。</summary>
    public static Dictionary<string, object> ToMap(PetBehaviorData d)
    {
        var m = new Dictionary<string, object>();
        if (d == null) return m;
        m["firstSeenMs"] = d.FirstSeenMs;
        m["lastSeenMs"] = d.LastSeenMs;
        m["fatDate"] = d.FatDate ?? "";
        m["fatCount"] = d.FatCount;
        m["jingDate"] = d.JingDate ?? "";
        m["jingCount"] = d.JingCount;
        m["greetDate"] = d.GreetDate ?? "";
        m["treats"] = d.Treats;
        m["lastInteractMs"] = d.LastInteractMs;
        m["prevFatCount"] = d.PrevFatCount;
        m["prevJingCount"] = d.PrevJingCount;
        return m;
    }

    /// <summary>从字典解析；缺键 / 坏类型容错，非法回默认。</summary>
    public static PetBehaviorData Parse(Dictionary<string, object> m, long nowMs)
    {
        var d = new PetBehaviorData { Treats = DefaultTreats };
        if (m == null) return d;
        d.FirstSeenMs = AsLong(GetOr(m, "firstSeenMs"), 0);
        d.LastSeenMs = AsLong(GetOr(m, "lastSeenMs"), 0);
        d.FatDate = AsStr(GetOr(m, "fatDate")) ?? "";
        d.FatCount = Math.Max(0, AsInt(GetOr(m, "fatCount"), 0));
        d.JingDate = AsStr(GetOr(m, "jingDate")) ?? "";
        d.JingCount = Math.Max(0, AsInt(GetOr(m, "jingCount"), 0));
        d.GreetDate = AsStr(GetOr(m, "greetDate")) ?? "";
        object treatsRaw = GetOr(m, "treats");
        d.Treats = Math.Max(0, treatsRaw == null ? DefaultTreats : AsInt(treatsRaw, DefaultTreats));
        d.LastInteractMs = AsLong(GetOr(m, "lastInteractMs"), 0);
        d.PrevFatCount = Math.Max(0, AsInt(GetOr(m, "prevFatCount"), 0));
        d.PrevJingCount = Math.Max(0, AsInt(GetOr(m, "prevJingCount"), 0));
        if (d.LastInteractMs <= 0) d.LastInteractMs = nowMs;
        return d;
    }

    private static object GetOr(Dictionary<string, object> d, string key)
    {
        object v;
        if (d != null && d.TryGetValue(key, out v)) return v;
        return null;
    }

    private static int AsInt(object o, int def)
    {
        long v = AsLong(o, def);
        if (v < int.MinValue) v = int.MinValue;
        if (v > int.MaxValue) v = int.MaxValue;
        return (int)v;
    }

    private static long AsLong(object o, long def)
    {
        if (o == null) return def;
        if (o is int) return (int)o;
        if (o is long) return (long)o;
        if (o is double) return (long)(double)o;
        if (o is decimal) return (long)(decimal)o;
        if (o is bool) return (bool)o ? 1 : 0;
        string s = o as string;
        if (s != null)
        {
            double v;
            if (double.TryParse(s.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out v)) return (long)v;
        }
        return def;
    }

    private static string AsStr(object o)
    {
        return o == null ? null : Convert.ToString(o, CultureInfo.InvariantCulture);
    }
}
