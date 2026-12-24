using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// V10.2-M recognition settings center. Maps the user-facing mode (light / balanced / high)
/// to concrete local policies. All settings are stored in SQLite meta["settings"].recognition.
/// </summary>
class RecognitionPolicy
{
    public string Mode = "balanced";
    public string ModeLabel = "均衡模式";
    public int MaxOcrPasses = 3;
    public bool UseExternalOcr = false;      // configured AND allowed by current mode
    public bool UseExternalFormula = false;  // configured AND allowed by current mode; light now also allows external formula when configured
    public bool UseExternalLayout = false;
    public bool ExternalOcrPriority = false;  // V12.1.0：本地 PP-OCRv6 为主引擎；外部 OCR 默认不再优先，仅在 PP-OCRv6 异常/手动重识别或用户显式开启对照时调用
    public bool FormulaReview = true;
    public bool AiCorrection = false;        // only explicit user action may call a paid model
    // V11.5：全局公式 / LaTeX 识别总开关（默认开启）。开启后任何入口（截图、问 AI、PDF 页、文档解析、手写、错题本）
    // 都走同一套策略：自动择优（外部公式引擎 → 本地引擎 → 系统 OCR → 兜底文本合并），任一环失败自动降级并保留已有文本。
    // 调用方传入的 forceExternal / forceFormula / forceEnhance 只能作为额外加成，不能关掉本开关。
    public bool GlobalFormula = true;
    // V11.5：输出统一规范化 LaTeX（分式 \frac、cases、上下标、根号、单位 Å / °、化学式与离子电荷）。
    public bool NormalizeLatex = true;
    public int VisionIntervalMs = 2000;
    public bool ExternalOcrConfigured = false;
    public bool ExternalFormulaConfigured = false;
    public bool ExternalHandwritingConfigured = false;
    public bool ExternalEmbedConfigured = false;
    public bool ExternalLayoutConfigured = false;
    public Dictionary<string, object> Engines = new Dictionary<string, object>();
    public Dictionary<string, object> Raw = new Dictionary<string, object>();

    public static RecognitionPolicy Load(StudyStore store)
    {
        Dictionary<string, object> settings = null;
        try { if (store != null) settings = store.LoadSettings(); } catch { }
        return FromSettings(settings);
    }

    public static RecognitionPolicy FromMap(Dictionary<string, object> settings)
    {
        return FromSettings(settings);
    }

    static string S(Dictionary<string, object> d, string k, string def)
    {
        if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
        return Convert.ToString(d[k], CultureInfo.InvariantCulture);
    }

    static bool B(Dictionary<string, object> d, string k, bool def)
    {
        if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
        object v = d[k];
        if (v is bool) return (bool)v;
        string s = Convert.ToString(v, CultureInfo.InvariantCulture).ToLowerInvariant();
        return s == "true" || s == "1" || s == "yes";
    }

    public static string NormalizeMode(string m)
    {
        string x = (m ?? "").Trim().ToLowerInvariant();
        if (x == "light" || x == "lite" || x == "轻量" || x == "轻量模式") return "light";
        if (x == "high" || x == "precision" || x == "高精度" || x == "高精度模式") return "high";
        return "balanced";
    }

    public static string LabelFor(string mode)
    {
        switch (NormalizeMode(mode))
        {
            case "light": return "轻量模式";
            case "high": return "高精度模式";
            default: return "均衡模式（推荐）";
        }
    }

    static RecognitionPolicy FromSettings(Dictionary<string, object> settings)
    {
        RecognitionPolicy p = new RecognitionPolicy();
        Dictionary<string, object> rec = settings != null && settings.ContainsKey("recognition")
            ? MiniJson.Obj(settings["recognition"]) : null;
        if (rec == null) rec = new Dictionary<string, object>();
        p.Raw = rec;
        p.Mode = NormalizeMode(S(rec, "mode", "balanced"));
        p.ModeLabel = LabelFor(p.Mode);
        Dictionary<string, object> eng = rec.ContainsKey("engines") ? MiniJson.Obj(rec["engines"]) : null;
        if (eng == null) eng = new Dictionary<string, object>();
        p.Engines = eng;
        p.ExternalOcrConfigured = S(eng, "ocr", "").Trim().Length > 0;
        p.ExternalLayoutConfigured = S(eng, "layout", "").Trim().Length > 0;
        p.ExternalFormulaConfigured = S(eng, "formula", "").Trim().Length > 0;
        p.ExternalHandwritingConfigured = S(eng, "handwriting", "").Trim().Length > 0;
        p.ExternalEmbedConfigured = S(eng, "embed", "").Trim().Length > 0;

        bool formulaReview = B(rec, "formulaReview", p.Mode != "light");
        bool aiCorrection = B(rec, "aiCorrection", p.Mode == "high");
        bool extOcrPriority = B(rec, "externalOcrPriority", false);
        // 全局开关默认开启；识别入口与调用方逐次传参都不能覆盖它（只有用户在设置里显式关闭才生效）
        p.GlobalFormula = B(rec, "globalFormula", B(rec, "formulaRecognition", true));
        p.NormalizeLatex = B(rec, "normalizeLatex", true);
        int visionMs = 0;
        if (rec.ContainsKey("visionIntervalMs"))
        {
            try { visionMs = Convert.ToInt32(rec["visionIntervalMs"], CultureInfo.InvariantCulture); } catch { }
        }

        if (p.Mode == "light")
        {
            p.MaxOcrPasses = 1;
            p.UseExternalOcr = false;          // single-engine mode: Windows OCR stays the only active OCR engine
            // V11.5 rec2：轻量档也允许主动调用外部公式引擎（仅在 engines.formula 已配置、且全局公式开关开启时，
            // 调用点仍会复核全局开关；超时 / 空 / 乱码一律走既有降级链）。外部 OCR / 版面引擎在轻量档仍保持关闭。
            p.UseExternalFormula = p.ExternalFormulaConfigured;
            p.UseExternalLayout = false;
            p.ExternalOcrPriority = false;
            p.FormulaReview = false;
            p.AiCorrection = false;
            p.VisionIntervalMs = Clamp(visionMs > 0 ? visionMs : 5000, 3000, 15000);
        }
        else if (p.Mode == "high")
        {
            p.MaxOcrPasses = 3;
            p.UseExternalOcr = p.ExternalOcrConfigured;
            p.UseExternalFormula = p.ExternalFormulaConfigured;
            p.UseExternalLayout = p.ExternalLayoutConfigured;
            p.ExternalOcrPriority = extOcrPriority;
            p.FormulaReview = formulaReview;
            p.AiCorrection = aiCorrection;     // flag allows explicit user-triggered AI review; never auto-calls paid API
            p.VisionIntervalMs = Clamp(visionMs > 0 ? visionMs : 1000, 500, 3000);
        }
        else
        {
            p.MaxOcrPasses = 3;                // actual passes still follow the Q score band
            p.UseExternalOcr = p.ExternalOcrConfigured;
            p.UseExternalFormula = p.ExternalFormulaConfigured;
            p.UseExternalLayout = p.ExternalLayoutConfigured;
            p.ExternalOcrPriority = extOcrPriority;
            p.FormulaReview = formulaReview;
            p.AiCorrection = aiCorrection;
            p.VisionIntervalMs = Clamp(visionMs > 0 ? visionMs : 2000, 1000, 5000);
        }
        return p;
    }

    static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }

    public Dictionary<string, object> Map()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["mode"] = Mode; m["modeLabel"] = ModeLabel;
        m["maxOcrPasses"] = (long)MaxOcrPasses;
        m["useExternalOcr"] = UseExternalOcr; m["useExternalFormula"] = UseExternalFormula; m["useExternalLayout"] = UseExternalLayout;
        m["formulaReview"] = FormulaReview; m["aiCorrection"] = AiCorrection;
        m["globalFormula"] = GlobalFormula; m["normalizeLatex"] = NormalizeLatex;
        m["externalOcrPriority"] = ExternalOcrPriority;
        m["visionIntervalMs"] = (long)VisionIntervalMs;
        m["externalConfigured"] = new Dictionary<string, object> {
            {"ocr", ExternalOcrConfigured}, {"layout", ExternalLayoutConfigured}, {"formula", ExternalFormulaConfigured},
            {"handwriting", ExternalHandwritingConfigured}, {"embed", ExternalEmbedConfigured}
        };
        return m;
    }

    /// <summary>Three-mode matrix shown in the recognition settings center.</summary>
    public static List<object> ModeMatrix()
    {
        List<object> rows = new List<object>();
        rows.Add(Row("图像增强", "基础（原图或轻度缩放）", "按 Q 值自动（1–3 版本）", "多方案多版本增强"));
        rows.Add(Row("OCR", "本地 PP-OCRv6 单遍为主（失败回退 Windows OCR；外部 OCR 默认不调用）", "本地 PP-OCRv6 优先（正常即直接采用）；异常/空/乱码时才回退 Windows OCR 多版本，外部 OCR 仅作按需对照/兜底", "本地 PP-OCRv6 优先 + 异常时 Windows OCR 多版本增强 + 对照融合；外部 OCR 仅作对照/兜底"));
        rows.Add(Row("公式 / LaTeX 识别", "全局检测 + 本地规则；已配置外部公式引擎时自动择优（失败自动降级）", "检测到公式/化学式时自动择优外部公式接口并给出可采用候选，失败自动降级", "自动复核 + 外部 OCR 对照 + 公式候选 + 统一规范化 LaTeX"));
        rows.Add(Row("摄像头检测", "低频（≥5 秒/帧）", "动态频率（约 2 秒/帧）", "较高频率（约 1 秒/帧）"));
        rows.Add(Row("AI 纠错", "关闭", "低置信度时提供手动 AI 复核", "允许全面 AI 复核（仍需用户点击，按量计费）"));
        rows.Add(Row("结果对照", "本地 PP-OCRv6 单结果（失败时 Windows OCR）", "本地 PP-OCRv6 主结果 / Windows OCR 兜底可切换；开启外部 OCR 对照时附带外部候选", "本地 PP-OCRv6 主结果 + Windows OCR / 外部 OCR / 公式版面候选可切换"));
        rows.Add(Row("资源占用", "低", "中", "较高"));
        return rows;
    }

    static Dictionary<string, object> Row(string feature, string light, string balanced, string high)
    {
        Dictionary<string, object> r = new Dictionary<string, object>();
        r["feature"] = feature; r["light"] = light; r["balanced"] = balanced; r["high"] = high;
        return r;
    }
}