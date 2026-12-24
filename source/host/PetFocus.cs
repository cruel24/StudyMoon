using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>番茄钟状态（纯数据）。</summary>
public sealed class PetFocusState
{
    /// <summary>专注分钟数，5–120。</summary>
    public int Minutes;
    /// <summary>是否运行中。</summary>
    public bool Running;
    /// <summary>结束时刻（epoch ms），0 = 未运行。</summary>
    public long EndsAt;
    /// <summary>完成后是否计入学习时长。</summary>
    public bool CountToStudy;
    /// <summary>本次会话开始时刻（epoch ms）。</summary>
    public long StartedAt;
    /// <summary>是否已完成（一次性置位，幂等）。</summary>
    public bool Completed;
}

/// <summary>Tick 结果快照。</summary>
public sealed class FocusTickResult
{
    /// <summary>本次 tick 是否刚刚完成（幂等：再次 Tick 为 false）。</summary>
    public bool JustCompleted;
    /// <summary>剩余秒数（未运行/已完成 = 0）。</summary>
    public int RemainSec;
    /// <summary>进度 0–1。</summary>
    public double Progress01;
    /// <summary>是否仍在运行。</summary>
    public bool Running;
}

/// <summary>番茄钟状态机纯逻辑：start/stop/set/tick/完成判定/时钟回拨保护/序列化。</summary>
public static class PetFocus
{
    /// <summary>默认 25 分钟、未运行。</summary>
    public static PetFocusState Default()
    {
        return new PetFocusState
        {
            Minutes = 25,
            Running = false,
            EndsAt = 0,
            CountToStudy = false,
            StartedAt = 0,
            Completed = false
        };
    }

    /// <summary>开始专注；minutes clamp 5–120。</summary>
    public static PetFocusState Start(PetFocusState s, long nowMs, int minutes, bool countToStudy)
    {
        PetFocusState n = Clone(s);
        n.Minutes = Clamp(minutes, 5, 120);
        n.Running = true;
        n.Completed = false;
        n.CountToStudy = countToStudy;
        n.StartedAt = nowMs;
        n.EndsAt = nowMs + n.Minutes * 60000L;
        CopyBack(s, n);
        return n;
    }

    /// <summary>停止专注（回到空闲，不记完成）。</summary>
    public static PetFocusState Stop(PetFocusState s, long nowMs)
    {
        PetFocusState n = Clone(s);
        n.Running = false;
        n.EndsAt = 0;
        n.StartedAt = 0;
        n.Completed = false;
        CopyBack(s, n);
        return n;
    }

    /// <summary>修改分钟数；运行中不可改。返回是否生效。</summary>
    public static bool SetMinutes(PetFocusState s, int minutes)
    {
        if (s == null || s.Running) return false;
        s.Minutes = Clamp(minutes, 5, 120);
        return true;
    }

    /// <summary>
    /// 主 tick：判定完成；系统时间回拨（nowMs &lt; StartedAt - 5000）时不完成，按 StartedAt 重算 EndsAt。
    /// </summary>
    public static FocusTickResult Tick(PetFocusState s, long nowMs)
    {
        var r = new FocusTickResult { JustCompleted = false, RemainSec = 0, Progress01 = 0, Running = false };
        if (s == null || !s.Running) return r;

        // 时钟回拨保护：不延长会话、不判完成，按开始时刻重算结束时刻。
        if (s.StartedAt > 0 && nowMs < s.StartedAt - 5000)
        {
            s.EndsAt = s.StartedAt + s.Minutes * 60000L;
        }

        if (nowMs >= s.EndsAt)
        {
            s.Running = false;
            s.Completed = true;
            s.EndsAt = 0;
            r.JustCompleted = true;
            r.Running = false;
            r.Progress01 = 1.0;
            return r;
        }

        r.Running = true;
        r.RemainSec = RemainSec(s, nowMs);
        long total = s.Minutes * 60000L;
        long elapsed = total - (s.EndsAt - nowMs);
        r.Progress01 = total > 0 ? ClampD((double)elapsed / total, 0.0, 1.0) : 0.0;
        return r;
    }

    /// <summary>剩余秒数；未运行或已到期为 0。</summary>
    public static int RemainSec(PetFocusState s, long nowMs)
    {
        if (s == null || !s.Running || s.EndsAt <= nowMs) return 0;
        return (int)Math.Ceiling((s.EndsAt - nowMs) / 1000.0);
    }

    /// <summary>序列化为字典。</summary>
    public static Dictionary<string, object> ToMap(PetFocusState s)
    {
        var m = new Dictionary<string, object>();
        if (s == null) return m;
        m["minutes"] = s.Minutes;
        m["running"] = s.Running;
        m["endsAt"] = s.EndsAt;
        m["countToStudy"] = s.CountToStudy;
        m["startedAt"] = s.StartedAt;
        m["completed"] = s.Completed;
        return m;
    }

    /// <summary>从字典解析；缺键/坏值容错，非法回默认。</summary>
    public static PetFocusState Parse(Dictionary<string, object> m)
    {
        PetFocusState d = Default();
        if (m == null) return d;
        d.Minutes = Clamp(PetGrowth.AsInt(PetGrowth.GetOr(m, "minutes"), 25), 5, 120);
        d.Running = AsBool(PetGrowth.GetOr(m, "running"), false);
        d.EndsAt = PetGrowth.AsLong(PetGrowth.GetOr(m, "endsAt"), 0);
        d.CountToStudy = AsBool(PetGrowth.GetOr(m, "countToStudy"), false);
        d.StartedAt = PetGrowth.AsLong(PetGrowth.GetOr(m, "startedAt"), 0);
        d.Completed = AsBool(PetGrowth.GetOr(m, "completed"), false);
        return d;
    }

    /// <summary>Parse 别名。</summary>
    public static PetFocusState FromMap(Dictionary<string, object> m)
    {
        return Parse(m);
    }

    private static PetFocusState Clone(PetFocusState s)
    {
        if (s == null) return new PetFocusState();
        return new PetFocusState
        {
            Minutes = s.Minutes,
            Running = s.Running,
            EndsAt = s.EndsAt,
            CountToStudy = s.CountToStudy,
            StartedAt = s.StartedAt,
            Completed = s.Completed
        };
    }

    private static void CopyBack(PetFocusState target, PetFocusState n)
    {
        if (target == null) return;
        target.Minutes = n.Minutes;
        target.Running = n.Running;
        target.EndsAt = n.EndsAt;
        target.CountToStudy = n.CountToStudy;
        target.StartedAt = n.StartedAt;
        target.Completed = n.Completed;
    }

    private static int Clamp(int v, int lo, int hi)
    {
        return v < lo ? lo : (v > hi ? hi : v);
    }

    private static double ClampD(double v, double lo, double hi)
    {
        return v < lo ? lo : (v > hi ? hi : v);
    }

    private static bool AsBool(object o, bool def)
    {
        if (o == null) return def;
        if (o is bool) return (bool)o;
        string s = o as string;
        if (s != null)
        {
            string t = s.Trim().ToLowerInvariant();
            if (t == "true" || t == "1" || t == "yes") return true;
            if (t == "false" || t == "0" || t == "no") return false;
        }
        return def;
    }
}
