using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

/// <summary>
/// M6 calibrated confidence fusion: C = sum(w_i * p_hat_i), sum(w_i)=1.
/// Each model's raw probability is calibrated with logit-shrinkage from locally stored feedback:
///   p_hat = sigmoid(logit(p) + shrink * (logit(acc) - logit(avgRaw)))
/// where shrink = n / (n + 10). With no feedback, p_hat = p.
/// Result policy: >=0.95 show; 0.85-0.95 mark uncertain; 0.70-0.85 review; <0.70 confirm.
/// High-impact actions additionally require sustained duration or explicit confirmation.
/// </summary>
static class ModelFusion
{
    public const string FeedbackMetaKey = "model_feedback";
    public static readonly double ThresholdShow = 0.95;
    public static readonly double ThresholdMark = 0.85;
    public static readonly double ThresholdReview = 0.70;

    public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

    public static double Sigmoid(double x)
    {
        if (x >= 0) { double e = Math.Exp(-x); return 1.0 / (1.0 + e); }
        double e2 = Math.Exp(x); return e2 / (1.0 + e2);
    }

    public static double Logit(double p)
    {
        p = Clamp(p, 0.001, 0.999);
        return Math.Log(p / (1.0 - p));
    }

    static double Num(Dictionary<string, object> d, string key, double def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        double v;
        if (d[key] is double) return (double)d[key];
        if (d[key] is long) return (double)(long)d[key];
        if (d[key] is int) return (double)(int)d[key];
        if (double.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        return def;
    }
    static string Str(Dictionary<string, object> d, string key, string def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        return Convert.ToString(d[key], CultureInfo.InvariantCulture);
    }

    public static Dictionary<string, object> LoadFeedback(StudyStore store)
    {
        Dictionary<string, object> fb = null;
        try { if (store != null) fb = MiniJson.Obj(MiniJson.TryParse(store.GetMeta(FeedbackMetaKey))); } catch { fb = null; }
        if (fb == null) fb = new Dictionary<string, object>();
        return fb;
    }

    public static void SaveFeedback(StudyStore store, Dictionary<string, object> fb)
    {
        try { if (store != null) store.SetMeta(FeedbackMetaKey, MiniJson.Write(fb ?? new Dictionary<string, object>())); } catch { }
    }

    static Dictionary<string, object> Stat(Dictionary<string, object> fb, string id)
    {
        if (fb == null || string.IsNullOrEmpty(id)) return new Dictionary<string, object>();
        Dictionary<string, object> s = null;
        if (fb.ContainsKey(id)) s = MiniJson.Obj(fb[id]);
        if (s == null) { s = new Dictionary<string, object>(); fb[id] = s; }
        return s;
    }

    /// <summary>Calibrated probability and calibration metadata for one model given stored feedback.</summary>
    public static Dictionary<string, object> CalibrateOne(string id, double rawP, Dictionary<string, object> fb)
    {
        double raw = Clamp(rawP, 0, 1);
        double pHat = raw, delta = 0, shrink = 0, acc = 0.5, avgRaw = 0.5;
        double brier = -1, quality = 0.5, temperature = 1.0;
        int total = 0, correct = 0;
        Dictionary<string, object> s = Stat(fb, id);
        total = (int)Num(s, "total", 0); correct = (int)Num(s, "correct", 0);
        double sumRaw = Num(s, "sumRaw", 0);
        double brierSum = Num(s, "brierSum", -1);
        if (total > 0)
        {
            // Laplace-smoothed empirical accuracy / average raw confidence
            acc = (correct + 2.0 * 0.5) / (total + 2.0);
            avgRaw = (sumRaw + 2.0 * 0.5) / (total + 2.0);
            delta = Logit(acc) - Logit(avgRaw);
            shrink = total / (total + 10.0);
            // V10.8-M：Brier 可靠性温度缩放。反馈越多、历史预测越准，越保留原始置信度；
            // 历史 Brier 较差时把 logit 向 0.5 方向压平，避免“过度自信”继续放大错误。
            if (brierSum >= 0 && total >= 3)
            {
                brier = brierSum / total;
                quality = Clamp(1.0 - brier / 0.25, 0.0, 1.0);
                temperature = Clamp(0.78 + 1.05 * (1.0 - quality), 0.72, 1.85);
                double baseLogit = Logit(raw) + shrink * delta;
                pHat = Sigmoid(baseLogit * temperature);
            }
            else pHat = Sigmoid(Logit(raw) + shrink * delta);
        }
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["p"] = Math.Round(raw, 4); m["pHat"] = Math.Round(Clamp(pHat, 0.001, 0.999), 4);
        m["calibrated"] = total > 0;
        m["delta"] = Math.Round(delta, 4); m["shrink"] = Math.Round(shrink, 4);
        m["brier"] = brier >= 0 ? Math.Round(brier, 4) : 0;
        m["quality"] = Math.Round(quality, 4); m["temperature"] = Math.Round(temperature, 4);
        m["feedback"] = FeedbackMap(total, correct, sumRaw, acc, avgRaw, brier);
        return m;
    }

    public static Dictionary<string, object> FeedbackMap(int total, int correct, double sumRaw, double acc, double avgRaw)
    {
        return FeedbackMap(total, correct, sumRaw, acc, avgRaw, -1);
    }

    public static Dictionary<string, object> FeedbackMap(int total, int correct, double sumRaw, double acc, double avgRaw, double brier)
    {
        Dictionary<string, object> f = new Dictionary<string, object>();
        f["total"] = total; f["correct"] = correct;
        f["accuracy"] = total > 0 ? Math.Round((double)correct / total, 4) : 0;
        f["avgRaw"] = total > 0 ? Math.Round(sumRaw / total, 4) : 0;
        f["smoothedAccuracy"] = Math.Round(acc, 4); f["smoothedAvgRaw"] = Math.Round(avgRaw, 4);
        if (brier >= 0) { f["brier"] = Math.Round(brier, 4); f["reliability"] = Math.Round(Clamp(1.0 - brier / 0.25, 0, 1), 4); }
        return f;
    }

    public static Dictionary<string, object> FeedbackSummary(StudyStore store)
    {
        Dictionary<string, object> fb = LoadFeedback(store);
        Dictionary<string, object> outMap = new Dictionary<string, object>();
        foreach (KeyValuePair<string, object> kv in fb)
        {
            Dictionary<string, object> s = MiniJson.Obj(kv.Value); if (s == null) continue;
            int total = (int)Num(s, "total", 0), correct = (int)Num(s, "correct", 0);
            double sumRaw = Num(s, "sumRaw", 0);
            double acc = total > 0 ? (correct + 1.0) / (total + 2.0) : 0.5;
            double avgRaw = total > 0 ? (sumRaw + 1.0) / (total + 2.0) : 0.5;
            Dictionary<string, object> m = FeedbackMap(total, correct, sumRaw, acc, avgRaw);
            m["delta"] = total > 0 ? Math.Round(Logit(acc) - Logit(avgRaw), 4) : 0;
            m["shrink"] = total > 0 ? Math.Round(total / (total + 10.0), 4) : 0;
            double brierSumF = Num(s, "brierSum", -1);
            if (total > 0 && brierSumF >= 0) { m["brier"] = Math.Round(brierSumF / total, 4); m["reliability"] = Math.Round(Clamp(1.0 - (brierSumF / total) / 0.25, 0, 1), 4); }
            outMap[kv.Key] = m;
        }
        return outMap;
    }

    /// <summary>Records one local correctness observation and returns updated calibration for that model.</summary>
    public static Dictionary<string, object> RecordFeedback(StudyStore store, string modelId, double rawP, bool correct)
    {
        if (string.IsNullOrEmpty(modelId)) modelId = "M1";
        Dictionary<string, object> fb = LoadFeedback(store);
        Dictionary<string, object> s = Stat(fb, modelId);
        int total = (int)Num(s, "total", 0), c = (int)Num(s, "correct", 0);
        double sumRaw = Num(s, "sumRaw", 0);
        double brierSum = Num(s, "brierSum", 0);
        double rawC = Clamp(rawP, 0, 1);
        double outcome = correct ? 1.0 : 0.0;
        brierSum += (rawC - outcome) * (rawC - outcome);
        total += 1; if (correct) c += 1;
        sumRaw += rawC;
        s["total"] = (long)total; s["correct"] = (long)c; s["sumRaw"] = Math.Round(sumRaw, 4);
        s["brierSum"] = Math.Round(brierSum, 4);
        s["brier"] = total > 0 ? Math.Round(brierSum / total, 4) : 0;
        s["updatedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        fb[modelId] = s;
        SaveFeedback(store, fb);
        Dictionary<string, object> res = CalibrateOne(modelId, rawP, fb);
        res["ok"] = true; res["model"] = modelId; res["correct"] = correct;
        return res;
    }

    public static Dictionary<string, object> Fuse(List<Dictionary<string, object>> inputs, Dictionary<string, object> feedback)
    {
        return Fuse(inputs, feedback, false, 9999, false, 0);
    }

    public static Dictionary<string, object> Fuse(List<Dictionary<string, object>> inputs, Dictionary<string, object> feedback, bool highImpact, double durationSec, bool confirmed, double minDurationSec)
    {
        if (inputs == null) inputs = new List<Dictionary<string, object>>();
        double wsum = 0;
        foreach (Dictionary<string, object> inp in inputs)
        {
            double w = Num(inp, "weight", 1.0);
            if (w < 0) w = 0;
            wsum += w;
        }
        if (wsum <= 1e-9) { wsum = inputs.Count; foreach (Dictionary<string, object> inp in inputs) inp["weight"] = 1.0; }
        double C = 0; double sqSum = 0;
        List<object> models = new List<object>();
        foreach (Dictionary<string, object> inp in inputs)
        {
            string id = Str(inp, "id", "M");
            double w = Math.Max(0, Num(inp, "weight", 1.0));
            double wn = w / wsum;
            double raw = Clamp(Num(inp, "p", 0.5), 0, 1);
            Dictionary<string, object> cal = CalibrateOne(id, raw, feedback);
            double pHat = Num(cal, "pHat", raw);
            C += wn * pHat; sqSum += wn * pHat * pHat;
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["id"] = id; m["name"] = Str(inp, "name", id);
            m["weight"] = Math.Round(w, 3); m["normalizedWeight"] = Math.Round(wn, 4);
            m["p"] = Math.Round(raw, 4); m["pHat"] = Math.Round(pHat, 4);
            m["calibrated"] = cal["calibrated"]; m["contribution"] = Math.Round(wn * pHat, 4);
            m["feedback"] = cal["feedback"]; m["delta"] = cal["delta"]; m["shrink"] = cal["shrink"];
            m["temperature"] = cal["temperature"]; m["quality"] = cal["quality"]; m["brier"] = cal["brier"];
            if (cal["calibrated"] is bool && (bool)cal["calibrated"]) m["note"] = "已按本地反馈 + Brier 温度校准";
            models.Add(m);
        }
        int present = inputs.Count;
        C = Clamp(C, 0, 1);
        // 单引擎结果缺少跨引擎对照：置信度向中性 0.5 回退 20%，避免单一引擎（尤其弱引擎）
        // 独占高置信档位；多引擎在场时不打折。折扣因子与在场数随结果暴露，便于前端/审计解释。
        double absenceDiscount = present >= 2 ? 1.0 : (present == 1 ? 0.8 : 1.0);
        if (present == 1) C = Clamp(0.5 + (C - 0.5) * 0.8, 0, 1);
        double disagreement = Math.Sqrt(Math.Max(0, sqSum - C * C));
        double consensus = Clamp(1.0 - disagreement * 1.6, 0, 1);
        string decision, label, action;
        if (C >= ThresholdShow) { decision = "show"; label = "正常展示"; action = "正常展示识别结果"; }
        else if (C >= ThresholdMark) { decision = "mark"; label = "标记不确定区域"; action = "展示结果，并标记少量不确定区域供核对"; }
        else if (C >= ThresholdReview) { decision = "review"; label = "建议复核"; action = "调用备用引擎复核，保留原始结果"; }
        else { decision = "confirm"; label = "需要人工确认"; action = "仅提供候选结果，必须经人工确认后才可写入"; }

        bool gateApplied = false; bool gateBlocked = false;
        if (highImpact)
        {
            bool durationOk = durationSec >= minDurationSec;
            if (!confirmed && (!durationOk || C < ThresholdShow))
            {
                gateApplied = true; gateBlocked = true;
                decision = "confirm"; label = "高影响操作 · 待确认"; action = "学习状态/原文覆盖等高影响操作需要满足持续时长或用户确认，当前不执行";
            }
            else
            {
                gateApplied = true;
                if (confirmed && C < ThresholdShow)
                {
                    decision = "show"; label = "高影响操作 · 已由用户确认"; action = "用户已确认，执行高影响操作";
                }
            }
        }

        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true; res["confidence"] = Math.Round(C, 4);
        res["percent"] = (int)Math.Round(C * 100);
        res["decision"] = decision; res["decisionLabel"] = label; res["action"] = action;
        res["disagreement"] = Math.Round(disagreement, 4); res["consensus"] = Math.Round(consensus, 4);
        res["enginesPresent"] = (long)present; res["singleEngine"] = present == 1;
        res["absenceDiscount"] = Math.Round(absenceDiscount, 2);
        res["models"] = models;
        res["thresholds"] = Thresholds();
        res["highImpact"] = highImpact; res["gateApplied"] = gateApplied; res["gateBlocked"] = gateBlocked;
        res["durationSec"] = Math.Round(durationSec, 1); res["minDurationSec"] = minDurationSec; res["confirmed"] = confirmed;
        return res;
    }

    public static Dictionary<string, object> Thresholds()
    {
        Dictionary<string, object> t = new Dictionary<string, object>();
        t["show"] = ThresholdShow; t["mark"] = ThresholdMark; t["review"] = ThresholdReview;
        return t;
    }

    // ---- compact helpers used by Ocr pipeline ----
    public static Dictionary<string, object> Input(string id, string name, double weight, double p)
    {
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["id"] = id; d["name"] = name; d["weight"] = weight; d["p"] = Clamp(p, 0, 1);
        return d;
    }

    public static string DecisionLabel(string decision)
    {
        switch (decision)
        {
            case "show": return "正常展示";
            case "mark": return "标记不确定区域";
            case "review": return "建议复核";
            case "confirm": return "需要人工确认";
            default: return decision ?? "";
        }
    }
}