using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>四维养成状态（心情/精力/饱腹/亲密度 + 喂饭计数），纯数据结构。</summary>
public sealed class PetGrowthState
{
    /// <summary>心情 0–100。</summary>
    public int Mood;
    /// <summary>精力 0–100。</summary>
    public int Energy;
    /// <summary>饱腹 0–100。</summary>
    public int Fullness;
    /// <summary>亲密度 0–100（累计不衰减）。</summary>
    public int Intimacy;
    /// <summary>今日已喂次数。</summary>
    public int FedToday;
    /// <summary>累计已喂次数。</summary>
    public int FedTotal;
    /// <summary>所在日期 yyyy-MM-dd。</summary>
    public string Day;
    /// <summary>上次 tick 时刻（epoch ms）。</summary>
    public long LastTickAt;
    /// <summary>上次喂饭时刻（epoch ms）。</summary>
    public long LastFedAt;
    /// <summary>上次摸头时刻（epoch ms）。</summary>
    public long LastPetAt;
}

/// <summary>养成规则常量。</summary>
public static class PetGrowthRules
{
    /// <summary>喂饭冷却 30 秒。</summary>
    public const int FeedCooldownMs = 30000;
    /// <summary>摸头冷却 5 秒。</summary>
    public const int PetCooldownMs = 5000;
    /// <summary>离线衰减补算封顶 8 小时。</summary>
    public const double OfflineCapHours = 8.0;
}

/// <summary>四维养成纯逻辑：衰减/跨天/喂饭/摸头/序列化，无 IO、无控件依赖。</summary>
public static class PetGrowth
{
    /// <summary>构造默认状态：70/80/70/0/0/0。</summary>
    public static PetGrowthState Default(long nowMs, string dayStr)
    {
        return new PetGrowthState
        {
            Mood = 70,
            Energy = 80,
            Fullness = 70,
            Intimacy = 0,
            FedToday = 0,
            FedTotal = 0,
            Day = NormalizeDay(dayStr),
            LastTickAt = nowMs,
            LastFedAt = 0,
            LastPetAt = 0
        };
    }

    /// <summary>判断是否深夜（23:00–05:59）。</summary>
    public static bool IsNight(int hourOfDay)
    {
        return hourOfDay >= 23 || hourOfDay < 6;
    }

    /// <summary>
    /// 主 tick 纯函数：按经过时长衰减四维；离线补算封顶 8 小时；跨天清零 FedToday。
    /// 入参不改，返回新状态。
    /// </summary>
    /// <param name="s">当前状态。</param>
    /// <param name="nowMs">当前 epoch ms。</param>
    /// <param name="dtHours">距上次 tick 的小时数（可由调用方按 LastTickAt 计算）。</param>
    /// <param name="studying">当前是否处于学习场景。</param>
    /// <param name="hourOfDay">本地小时 0–23。</param>
    /// <param name="todayStr">今天 yyyy-MM-dd；为空则不做跨天判定。</param>
    public static PetGrowthState Tick(PetGrowthState s, long nowMs, double dtHours, bool studying, int hourOfDay, string todayStr)
    {
        PetGrowthState n = Clone(s);
        if (dtHours < 0) dtHours = 0;
        if (dtHours > PetGrowthRules.OfflineCapHours) dtHours = PetGrowthRules.OfflineCapHours;

        // 跨天先于衰减：FedToday 清零并更新日期。
        if (!string.IsNullOrEmpty(todayStr) && !string.Equals(n.Day, todayStr, StringComparison.Ordinal))
        {
            n.FedToday = 0;
            n.Day = NormalizeDay(todayStr);
        }

        bool night = IsNight(hourOfDay);

        // 精力：清醒 2.5/h；深夜 ×1.5；学习额外 -1.5/h。
        double energyDecay = 2.5 * (night ? 1.5 : 1.0);
        if (studying) energyDecay += 1.5;
        n.Energy = Clamp(n.Energy - (int)Math.Round(energyDecay * dtHours), 0, 100);

        // 饱腹：恒定 3/h。
        n.Fullness = Clamp(n.Fullness - (int)Math.Round(3.0 * dtHours), 0, 100);

        // 心情：缓慢回落 1/h；深夜 -2/h。
        double moodDecay = night ? 2.0 : 1.0;
        n.Mood = Clamp(n.Mood - (int)Math.Round(moodDecay * dtHours), 0, 100);

        n.LastTickAt = nowMs;
        return n;
    }

    /// <summary>Tick 重载（不传日期，不做跨天判定）。</summary>
    public static PetGrowthState Tick(PetGrowthState s, long nowMs, double dtHours, bool studying, int hourOfDay)
    {
        return Tick(s, nowMs, dtHours, studying, hourOfDay, null);
    }

    /// <summary>
    /// 喂饭：30s 冷却内不计次；成功则 FedToday++、FedTotal++、Fullness+18、Mood+4、Intimacy+1。
    /// </summary>
    /// <returns>变体：0=冷却中；1=token 餐；2–6=按累计喂饭轮转的普通餐。</returns>
    public static int Feed(PetGrowthState s, long nowMs, long todayTokens, Random rng)
    {
        if (s != null && s.LastFedAt > 0 && nowMs - s.LastFedAt < PetGrowthRules.FeedCooldownMs)
            return 0;

        PetGrowthState n = Clone(s);
        n.FedToday++;
        n.FedTotal++;
        n.Fullness = Clamp(n.Fullness + 18, 0, 100);
        n.Mood = Clamp(n.Mood + 4, 0, 100);
        n.Intimacy = Clamp(n.Intimacy + 1, 0, 100);
        n.LastFedAt = nowMs;
        n.LastTickAt = nowMs;
        CopyBack(s, n);

        if (todayTokens > 0) return 1;
        // 普通餐 2–6 按 fedTotal 轮转，随机位仅作扰动（确定性回退）。
        int variant = 2 + (n.FedTotal % 5);
        if (rng != null && rng.Next(100) < 20) variant = 2 + rng.Next(5);
        return variant;
    }

    /// <summary>喂饭重载（无今日 token、无随机源）。</summary>
    public static int Feed(PetGrowthState s, long nowMs)
    {
        return Feed(s, nowMs, 0, null);
    }

    /// <summary>五种零食四维增量（Fullness / Mood / Intimacy / Energy），顺序与 PetWhaleLines.FoodIds 对齐。</summary>
    public static readonly IReadOnlyDictionary<string, int[]> FoodDeltas =
        new Dictionary<string, int[]>
        {
            { "fish",     new[] { 18, 4, 1, 0 } },
            { "cake",     new[] { 26, 8, 2, 2 } },
            { "lollipop", new[] { 10, 10, 1, 4 } },
            { "dango",    new[] { 22, 5, 3, 1 } },
            { "diamond",  new[] { 8, 16, 8, 6 } },
        };

    /// <summary>按 foodId 取四维增量；未知 id 回退 fish。</summary>
    public static int[] FoodDelta(string foodId)
    {
        int[] v;
        if (!string.IsNullOrEmpty(foodId) && FoodDeltas.TryGetValue(foodId, out v)) return v;
        return FoodDeltas["fish"];
    }

    /// <summary>喂食结果（按零食）：冷却 / 成功标记 + 变体 + 本次四维增量。</summary>
    public sealed class PetFeedResult
    {
        /// <summary>是否喂食成功（已写入成长与计数）。</summary>
        public bool Ok;
        /// <summary>是否处于 30s 冷却中（未写入任何状态）。</summary>
        public bool Cooldown;
        /// <summary>本次归一后的零食 id。</summary>
        public string FoodId;
        /// <summary>变体：0=冷却；1=token 餐；2–6=普通餐轮转。</summary>
        public int Variant;
        /// <summary>本次饱腹增量。</summary>
        public int Fullness;
        /// <summary>本次心情增量。</summary>
        public int Mood;
        /// <summary>本次亲密度增量。</summary>
        public int Intimacy;
        /// <summary>本次精力增量。</summary>
        public int Energy;
    }

    /// <summary>
    /// 按零食喂食：30s 冷却内返回 <see cref="PetFeedResult.Cooldown"/>（不写状态）；
    /// 成功则计数 +1 并按零食四维增量成长。旧 <see cref="Feed(PetGrowthState,long,long,Random)"/>
    /// 的 fish 兼容语义（+18/+4/+1、不动 Energy）保持不变。
    /// </summary>
    public static PetFeedResult FeedFood(PetGrowthState s, long nowMs, long todayTokens, Random rng, string foodId)
    {
        var r = new PetFeedResult { FoodId = NormalizeFood(foodId) };
        if (s != null && s.LastFedAt > 0 && nowMs - s.LastFedAt < PetGrowthRules.FeedCooldownMs)
        {
            r.Cooldown = true;
            r.Variant = 0;
            return r;
        }

        int[] delta = FoodDelta(r.FoodId);
        PetGrowthState n = Clone(s);
        n.FedToday++;
        n.FedTotal++;
        n.Fullness = Clamp(n.Fullness + delta[0], 0, 100);
        n.Mood = Clamp(n.Mood + delta[1], 0, 100);
        n.Intimacy = Clamp(n.Intimacy + delta[2], 0, 100);
        n.Energy = Clamp(n.Energy + delta[3], 0, 100);
        n.LastFedAt = nowMs;
        n.LastTickAt = nowMs;
        CopyBack(s, n);

        r.Ok = true;
        r.Fullness = delta[0];
        r.Mood = delta[1];
        r.Intimacy = delta[2];
        r.Energy = delta[3];
        if (todayTokens > 0)
        {
            r.Variant = 1;
        }
        else
        {
            int variant = 2 + (n.FedTotal % 5);
            if (rng != null && rng.Next(100) < 20) variant = 2 + rng.Next(5);
            r.Variant = variant;
        }
        return r;
    }

    private static string NormalizeFood(string foodId)
    {
        return string.IsNullOrEmpty(foodId) ? "fish" : foodId;
    }

    /// <summary>摸头：5s 冷却内无效；成功 Mood+6、Intimacy+1。返回是否生效。</summary>
    public static bool Pet(PetGrowthState s, long nowMs)
    {
        if (s != null && s.LastPetAt > 0 && nowMs - s.LastPetAt < PetGrowthRules.PetCooldownMs)
            return false;

        PetGrowthState n = Clone(s);
        n.Mood = Clamp(n.Mood + 6, 0, 100);
        n.Intimacy = Clamp(n.Intimacy + 1, 0, 100);
        n.LastPetAt = nowMs;
        n.LastTickAt = nowMs;
        CopyBack(s, n);
        return true;
    }

    /// <summary>心情标签。</summary>
    public static string MoodLabel(int mood)
    {
        if (mood >= 75) return "开心";
        if (mood >= 50) return "平常";
        if (mood >= 30) return "低落";
        return "难过";
    }

    /// <summary>精力标签。</summary>
    public static string EnergyLabel(int energy)
    {
        if (energy >= 60) return "充沛";
        if (energy >= 30) return "一般";
        return "困倦";
    }

    /// <summary>是否饥饿（饱腹 &lt; 20）。</summary>
    public static bool IsHungry(PetGrowthState s)
    {
        return s != null && s.Fullness < 20;
    }

    /// <summary>是否困倦（精力 &lt; 25）。</summary>
    public static bool IsSleepy(PetGrowthState s)
    {
        return s != null && s.Energy < 25;
    }

    /// <summary>亲密度等级（1–5，floor(intimacy/20)+1）。</summary>
    public static int IntimacyLevel(int intimacy)
    {
        return Clamp(intimacy / 20, 0, 4) + 1;
    }

    /// <summary>序列化为字典（持久化/ RPC 回包用）。</summary>
    public static Dictionary<string, object> ToMap(PetGrowthState s)
    {
        var m = new Dictionary<string, object>();
        if (s == null) return m;
        m["mood"] = s.Mood;
        m["energy"] = s.Energy;
        m["fullness"] = s.Fullness;
        m["intimacy"] = s.Intimacy;
        m["fedToday"] = s.FedToday;
        m["fedTotal"] = s.FedTotal;
        m["day"] = s.Day ?? "";
        m["lastTickAt"] = s.LastTickAt;
        m["lastFedAt"] = s.LastFedAt;
        m["lastPetAt"] = s.LastPetAt;
        return m;
    }

    /// <summary>从字典解析；缺键/坏类型/字符串数字均容错，非法回默认。</summary>
    public static PetGrowthState Parse(Dictionary<string, object> m, long nowMs, string dayStr)
    {
        PetGrowthState d = Default(nowMs, dayStr);
        if (m == null) return d;
        d.Mood = Clamp(AsInt(GetOr(m, "mood"), d.Mood), 0, 100);
        d.Energy = Clamp(AsInt(GetOr(m, "energy"), d.Energy), 0, 100);
        d.Fullness = Clamp(AsInt(GetOr(m, "fullness"), d.Fullness), 0, 100);
        d.Intimacy = Clamp(AsInt(GetOr(m, "intimacy"), d.Intimacy), 0, 100);
        d.FedToday = Math.Max(0, AsInt(GetOr(m, "fedToday"), 0));
        d.FedTotal = Math.Max(0, AsInt(GetOr(m, "fedTotal"), 0));
        string day = AsStr(GetOr(m, "day"));
        d.Day = string.IsNullOrEmpty(day) ? d.Day : day;
        d.LastTickAt = AsLong(GetOr(m, "lastTickAt"), nowMs);
        d.LastFedAt = AsLong(GetOr(m, "lastFedAt"), 0);
        d.LastPetAt = AsLong(GetOr(m, "lastPetAt"), 0);
        return d;
    }

    /// <summary>Parse 别名（与 findings 设计口径对齐）。</summary>
    public static PetGrowthState FromMap(Dictionary<string, object> m, long nowMs, string dayStr)
    {
        return Parse(m, nowMs, dayStr);
    }

    private static PetGrowthState Clone(PetGrowthState s)
    {
        if (s == null) return new PetGrowthState();
        return new PetGrowthState
        {
            Mood = s.Mood,
            Energy = s.Energy,
            Fullness = s.Fullness,
            Intimacy = s.Intimacy,
            FedToday = s.FedToday,
            FedTotal = s.FedTotal,
            Day = s.Day,
            LastTickAt = s.LastTickAt,
            LastFedAt = s.LastFedAt,
            LastPetAt = s.LastPetAt
        };
    }

    private static void CopyBack(PetGrowthState target, PetGrowthState n)
    {
        if (target == null) return;
        target.Mood = n.Mood;
        target.Energy = n.Energy;
        target.Fullness = n.Fullness;
        target.Intimacy = n.Intimacy;
        target.FedToday = n.FedToday;
        target.FedTotal = n.FedTotal;
        target.Day = n.Day;
        target.LastTickAt = n.LastTickAt;
        target.LastFedAt = n.LastFedAt;
        target.LastPetAt = n.LastPetAt;
    }

    private static string NormalizeDay(string day)
    {
        return string.IsNullOrEmpty(day) ? "" : day;
    }

    private static int Clamp(int v, int lo, int hi)
    {
        return v < lo ? lo : (v > hi ? hi : v);
    }

    internal static object GetOr(Dictionary<string, object> d, string key)
    {
        object v;
        if (d != null && d.TryGetValue(key, out v)) return v;
        return null;
    }

    internal static int AsInt(object o, int def)
    {
        long v = AsLong(o, def);
        if (v < int.MinValue) v = int.MinValue;
        if (v > int.MaxValue) v = int.MaxValue;
        return (int)v;
    }

    internal static long AsLong(object o, long def)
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

    internal static string AsStr(object o)
    {
        return o == null ? null : Convert.ToString(o, CultureInfo.InvariantCulture);
    }
}
