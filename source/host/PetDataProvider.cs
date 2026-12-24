using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>用量快照（余额/今日 token/次数/花费），纯数据 DTO。</summary>
public sealed class PetUsageSnapshot
{
    /// <summary>取数是否成功。</summary>
    public bool Ok;
    /// <summary>状态 ∈ ok/stale/offline/error/empty。</summary>
    public string Status;
    /// <summary>余额（可解析时为数值，否则 null）。</summary>
    public double? Balance;
    /// <summary>今日估算花费（可解析时为数值，否则 null）。</summary>
    public double? TodayCost;
    /// <summary>今日 token 数。</summary>
    public long TodayTokens;
    /// <summary>今日请求次数。</summary>
    public int Requests;
    /// <summary>服务商名。</summary>
    public string Provider;
    /// <summary>模型名。</summary>
    public string Model;
    /// <summary>余额提示文案。</summary>
    public string BalanceText;
    /// <summary>花费提示文案。</summary>
    public string CostText;
    /// <summary>用量警告（如部分用量未写入数据库）。</summary>
    public string Warning;
    /// <summary>快照时刻（epoch ms）。</summary>
    public long AtMs;
}

/// <summary>学习快照（今日分钟/当前应用/类别/场景/状态徽标），纯数据 DTO。</summary>
public sealed class PetStudySnapshot
{
    /// <summary>今日学习分钟。</summary>
    public int TodayMinutes;
    /// <summary>当前应用标识。</summary>
    public string CurrentApp;
    /// <summary>当前学习类别。</summary>
    public string Category;
    /// <summary>当前场景。</summary>
    public string Scene;
    /// <summary>状态徽标。</summary>
    public string Status;
    /// <summary>快照时刻（epoch ms）。</summary>
    public long AtMs;
}

/// <summary>数据源抽象：后台只读快照，宿主侧实现可引用宿主静态，纯逻辑层不直连。</summary>
public interface IPetDataProvider
{
    /// <summary>取用量快照；refresh=true 表示允许手动刷新余额。</summary>
    PetUsageSnapshot GetUsage(bool refresh);

    /// <summary>取学习快照。</summary>
    PetStudySnapshot GetStudy();

    /// <summary>取当前提醒文案（无则返回空串）。</summary>
    string GetReminder();
}

/// <summary>字典 → 快照容错解析（键名对齐 AiBridge.Usage / StudyStats.Brief.ToMap 真实输出）。</summary>
public static class PetDataUtil
{
    /// <summary>
    /// 从 Usage 字典解析快照；字段缺失/坏类型全部容错。
    /// 真实键名：ok/provider/model/balance/balanceHint/todayTokens/todayRequests/todayCost/costHint/usageWarning。
    /// </summary>
    public static PetUsageSnapshot UsageFromDict(Dictionary<string, object> d, long nowMs)
    {
        var snap = new PetUsageSnapshot
        {
            Ok = false,
            Status = "empty",
            Balance = null,
            TodayCost = null,
            TodayTokens = 0,
            Requests = 0,
            Provider = "",
            Model = "",
            BalanceText = "",
            CostText = "",
            Warning = "",
            AtMs = nowMs
        };
        if (d == null) return snap;

        snap.Ok = AsBool(PetGrowth.GetOr(d, "ok"), false);
        snap.Status = snap.Ok ? "ok" : "error";
        snap.Provider = PetGrowth.AsStr(PetGrowth.GetOr(d, "provider")) ?? "";
        snap.Model = PetGrowth.AsStr(PetGrowth.GetOr(d, "model")) ?? "";
        snap.BalanceText = PetGrowth.AsStr(PetGrowth.GetOr(d, "balanceHint")) ?? "";
        snap.CostText = PetGrowth.AsStr(PetGrowth.GetOr(d, "costHint")) ?? "";
        snap.Warning = PetGrowth.AsStr(PetGrowth.GetOr(d, "usageWarning")) ?? "";
        snap.TodayTokens = PetGrowth.AsLong(PetGrowth.GetOr(d, "todayTokens"), 0);
        snap.Requests = PetGrowth.AsInt(PetGrowth.GetOr(d, "todayRequests"), 0);

        double balance;
        if (TryParseDouble(PetGrowth.GetOr(d, "balance"), out balance)) snap.Balance = balance;
        double cost;
        if (TryParseDouble(PetGrowth.GetOr(d, "todayCost"), out cost)) snap.TodayCost = cost;
        return snap;
    }

    /// <summary>
    /// 从 Study 字典解析快照。
    /// 真实键名：todayMinutes/currentApp/currentCategory/currentScene/detectState。
    /// </summary>
    public static PetStudySnapshot StudyFromMap(Dictionary<string, object> m, long nowMs)
    {
        var snap = new PetStudySnapshot
        {
            TodayMinutes = 0,
            CurrentApp = "",
            Category = "",
            Scene = "",
            Status = "",
            AtMs = nowMs
        };
        if (m == null) return snap;
        snap.TodayMinutes = PetGrowth.AsInt(PetGrowth.GetOr(m, "todayMinutes"), 0);
        snap.CurrentApp = PetGrowth.AsStr(PetGrowth.GetOr(m, "currentApp")) ?? "";
        snap.Category = PetGrowth.AsStr(PetGrowth.GetOr(m, "currentCategory")) ?? "";
        snap.Scene = PetGrowth.AsStr(PetGrowth.GetOr(m, "currentScene")) ?? "";
        snap.Status = PetGrowth.AsStr(PetGrowth.GetOr(m, "detectState")) ?? "";
        return snap;
    }

    private static bool TryParseDouble(object o, out double v)
    {
        v = 0;
        if (o == null) return false;
        if (o is double) { v = (double)o; return true; }
        if (o is long) { v = (long)o; return true; }
        if (o is int) { v = (int)o; return true; }
        if (o is decimal) { v = (double)(decimal)o; return true; }
        string s = o as string;
        if (s != null) return double.TryParse(s.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out v);
        return false;
    }

    private static bool AsBool(object o, bool def)
    {
        if (o == null) return def;
        if (o is bool) return (bool)o;
        string s = o as string;
        if (s != null)
        {
            string t = s.Trim().ToLowerInvariant();
            if (t == "true" || t == "1") return true;
            if (t == "false" || t == "0") return false;
        }
        return def;
    }
}
