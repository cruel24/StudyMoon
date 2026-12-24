using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// V10.2-M M3 handwriting recognizer. Uses raw canvas stroke snapshots (order, coordinates,
/// timestamps, optional pressure) for region classification and personal confusion calibration,
/// calls an optional external handwriting service (TrOCR etc.), and falls back to Windows OCR
/// on the white-background crop rendered by the canvas. Arbitrary original strokes are never modified.
/// </summary>
static class HandwritingRecognizer
{
    public const string ConfusionMetaKey = "handwriting_confusions";

    class StrokeStat
    {
        public int points = 0;
        public double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        public double pathLen = 0, tMin = double.MaxValue, tMax = double.MinValue;
        public bool hasT = false, hasPressure = false, closed = false, straight = false, underline = false, closedShape = false, longLine = false, tiny = false;
        public double w { get { return maxX - minX; } }
        public double h { get { return maxY - minY; } }
        public double diag { get { return Math.Sqrt(w * w + h * h); } }
    }

    static List<StrokeStat> AnalyzeStrokes(object strokesObj, out int strokeCount, out int pointCount, out bool pressureAvailable, out double durationMs, out Dictionary<string, object> bounds)
    {
        List<StrokeStat> stats = new List<StrokeStat>();
        strokeCount = 0; pointCount = 0; pressureAvailable = false; durationMs = 0;
        double gMinX = double.MaxValue, gMinY = double.MaxValue, gMaxX = double.MinValue, gMaxY = double.MinValue;
        double globalTMin = double.MaxValue, globalTMax = double.MinValue;
        List<object> strokes = strokesObj as List<object>;
        if (strokes == null) strokes = new List<object>();
        foreach (object so in strokes)
        {
            List<object> pts = null;
            if (so is List<object>) pts = (List<object>)so;
            else
            {
                Dictionary<string, object> sd = MiniJson.Obj(so);
                if (sd != null && sd.ContainsKey("points")) pts = sd["points"] as List<object>;
            }
            if (pts == null) continue;
            List<double[]> parsed = new List<double[]>();
            foreach (object po in pts)
            {
                double x = 0, y = 0, t = 0, pr = 0; bool ok = false;
                if (po is List<object>)
                {
                    List<object> a = (List<object>)po;
                    if (a.Count >= 2) { x = Num(a[0]); y = Num(a[1]); ok = true; }
                    if (a.Count >= 3) t = Num(a[2]);
                    if (a.Count >= 4) { pr = Num(a[3]); if (pr > 0) pressureAvailable = true; }
                }
                else
                {
                    Dictionary<string, object> pd = MiniJson.Obj(po);
                    if (pd != null)
                    {
                        if (pd.ContainsKey("x")) x = Num(pd["x"]); if (pd.ContainsKey("y")) y = Num(pd["y"]);
                        ok = pd.ContainsKey("x") && pd.ContainsKey("y");
                        if (pd.ContainsKey("t")) t = Num(pd["t"]);
                        if (pd.ContainsKey("p")) { pr = Num(pd["p"]); if (pr > 0) pressureAvailable = true; }
                    }
                }
                if (ok) parsed.Add(new double[] { x, y, t, pr });
            }
            if (parsed.Count == 0) continue;
            strokeCount++;
            StrokeStat st = new StrokeStat();
            st.points = parsed.Count; pointCount += parsed.Count;
            for (int i = 0; i < parsed.Count; i++)
            {
                double x = parsed[i][0], y = parsed[i][1], t = parsed[i][2];
                if (x < st.minX) st.minX = x; if (y < st.minY) st.minY = y;
                if (x > st.maxX) st.maxX = x; if (y > st.maxY) st.maxY = y;
                if (x < gMinX) gMinX = x; if (y < gMinY) gMinY = y;
                if (x > gMaxX) gMaxX = x; if (y > gMaxY) gMaxY = y;
                if (t > 0) { st.hasT = true; if (t < st.tMin) st.tMin = t; if (t > st.tMax) st.tMax = t; if (t < globalTMin) globalTMin = t; if (t > globalTMax) globalTMax = t; }
                if (i > 0) st.pathLen += Dist(parsed[i - 1][0], parsed[i - 1][1], x, y);
            }
            if (st.points >= 2)
            {
                double d = Dist(parsed[0][0], parsed[0][1], parsed[parsed.Count - 1][0], parsed[parsed.Count - 1][1]);
                st.closed = d <= Math.Max(3.0, st.diag * 0.22);
                st.straight = st.pathLen <= Math.Max(2.0, st.diag * 1.22);
                st.tiny = st.diag < 9;
                st.underline = st.w > 45 && st.h <= Math.Max(3.5, st.w * 0.09);
                st.longLine = (st.w > 45 && st.w > st.h * 4.5) || (st.h > 45 && st.h > st.w * 4.5);
                if (st.closed && st.points >= 3 && st.w > 16 && st.h > 16) st.closedShape = true;
            }
            stats.Add(st);
        }
        if (globalTMin < globalTMax && globalTMin != double.MaxValue) durationMs = globalTMax - globalTMin;
        bounds = new Dictionary<string, object>();
        if (gMinX == double.MaxValue) { bounds["x"] = 0.0; bounds["y"] = 0.0; bounds["w"] = 0.0; bounds["h"] = 0.0; }
        else { bounds["x"] = Math.Round(gMinX, 1); bounds["y"] = Math.Round(gMinY, 1); bounds["w"] = Math.Round(gMaxX - gMinX, 1); bounds["h"] = Math.Round(gMaxY - gMinY, 1); }
        return stats;
    }

    static double Num(object o)
    {
        try { return Convert.ToDouble(o, CultureInfo.InvariantCulture); } catch { return 0; }
    }
    static double Dist(double x1, double y1, double x2, double y2) { double dx = x2 - x1, dy = y2 - y1; return Math.Sqrt(dx * dx + dy * dy); }

    static string LocalRegionCategory(List<StrokeStat> stats)
    {
        if (stats.Count == 0) return "";
        int closed = 0, longLines = 0, tiny = 0, underlines = 0, veryLong = 0;
        double area = 0;
        foreach (StrokeStat st in stats)
        {
            if (st.closedShape) closed++;
            if (st.longLine) longLines++;
            if (st.tiny) tiny++;
            if (st.underline) underlines++;
            if (st.diag > 180) veryLong++;
            area += st.w * st.h;
        }
        // 2+ closed shapes, or many long straight strokes -> diagram. A single closed loop may be "0"/"O", so it stays text/formula.
        if (closed >= 2) return "diagram";
        if (longLines >= 4) return "diagram";
        if (longLines >= 2 && closed >= 1) return "diagram";
        if (longLines >= 2 && stats.Count <= 4 && veryLong >= 1) return "diagram";
        if (underlines >= 1 && stats.Count <= 2) return "annotation";
        if (tiny >= Math.Max(1, stats.Count / 2) && stats.Count <= 4) return "annotation";
        return "text_or_formula";
    }

    static string CategoryLabel(string cat)
    {
        switch (cat)
        {
            case "formula": return "公式";
            case "diagram": return "图形";
            case "annotation": return "批注";
            case "text": return "文字";
            default: return "未确定";
        }
    }

    static bool LooksFormula(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (Regex.IsMatch(text, @"\[[A-Z][a-z]?\(?[^\]\r\n]{0,24}\)?[^\]]*\][0-9]*[+-]?|->|→|\^|_\{|\\ce|\\frac|[A-Z][a-z]?\d+[A-Z]")) return true;
        try
        {
            Dictionary<string, object> chem = ChemParser.AnalyzeText(text, 0.8);
            Dictionary<string, object> sum = chem != null && chem.ContainsKey("summary") ? MiniJson.Obj(chem["summary"]) : null;
            if (sum != null && sum.ContainsKey("hasChemistry") && (bool)sum["hasChemistry"]) return true;
        }
        catch { }
        return false;
    }

    static Dictionary<string, object> LoadConfusions(StudyStore store)
    {
        if (store == null) return new Dictionary<string, object>();
        try
        {
            string raw = store.GetMeta(ConfusionMetaKey);
            Dictionary<string, object> d = raw != null ? MiniJson.Obj(MiniJson.TryParse(raw)) : null;
            return d ?? new Dictionary<string, object>();
        }
        catch { return new Dictionary<string, object>(); }
    }

    static bool IsPhraseKey(string key, out string wrong, out string right)
    {
        wrong = ""; right = "";
        if (string.IsNullOrEmpty(key) || !key.StartsWith("p|")) return false;
        int k = key.IndexOf("=>", 2, StringComparison.Ordinal);
        if (k < 0) return false;
        wrong = key.Substring(2, k - 2); right = key.Substring(k + 2);
        return wrong.Length > 0 && right.Length > 0;
    }

    static bool IsScopedCharKey(string key, out string category, out char wrong, out char right)
    {
        category = ""; wrong = '\0'; right = '\0';
        if (string.IsNullOrEmpty(key) || !key.StartsWith("c|")) return false;
        int p1 = key.IndexOf('|', 2);
        if (p1 < 2) return false;
        string pair = key.Substring(p1 + 1);
        if (pair.Length != 3 || pair[1] != '>') return false;
        category = key.Substring(2, p1 - 2); wrong = pair[0]; right = pair[2];
        return category.Length > 0 && wrong != right;
    }

    static bool IsGlobalCharKey(string key, out char wrong, out char right)
    {
        wrong = '\0'; right = '\0';
        if (string.IsNullOrEmpty(key) || key.Length != 3 || key[1] != '>') return false;
        wrong = key[0]; right = key[2];
        return wrong != right;
    }

    static string ApplyConfusionMap(string text, Dictionary<string, object> confusions, string categoryHint, out List<object> applied, out string suggested)
    {
        applied = new List<object>();
        suggested = text ?? "";
        string res = text ?? "";
        if (string.IsNullOrEmpty(res) || confusions == null || confusions.Count == 0) return res;

        // 1) 词组级校准（V10.5-M）：如 OCR 固定把 "H2O" 识别成 "H20" 之外的整段替换；累计 ≥2 次后按最长匹配优先应用
        List<KeyValuePair<string, int>> phrases = new List<KeyValuePair<string, int>>();
        foreach (KeyValuePair<string, object> kv in confusions)
        {
            string w, r;
            if (!IsPhraseKey(kv.Key, out w, out r)) continue;
            int n = 0; try { n = Convert.ToInt32(kv.Value, CultureInfo.InvariantCulture); } catch { }
            if (n >= 2) phrases.Add(new KeyValuePair<string, int>(w + "=>" + r, n));
        }
        phrases.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b)
        {
            int c = b.Key.IndexOf("=>", StringComparison.Ordinal).CompareTo(a.Key.IndexOf("=>", StringComparison.Ordinal));
            return c != 0 ? c : b.Value.CompareTo(a.Value);
        });
        foreach (KeyValuePair<string, int> kv in phrases)
        {
            int k = kv.Key.IndexOf("=>", StringComparison.Ordinal);
            string w = kv.Key.Substring(0, k), r = kv.Key.Substring(k + 2);
            if (w.Length == 0 || res.IndexOf(w, StringComparison.Ordinal) < 0) continue;
            int cnt = 0, at = 0;
            while (true)
            {
                int p = res.IndexOf(w, at, StringComparison.Ordinal);
                if (p < 0) break;
                cnt++; at = p + w.Length;
            }
            if (cnt <= 0) continue;
            res = res.Replace(w, r);
            Dictionary<string, object> ap = new Dictionary<string, object>();
            ap["type"] = "phrase"; ap["from"] = w; ap["to"] = r; ap["count"] = (long)cnt; ap["confidence"] = (long)kv.Value;
            applied.Add(ap);
        }

        // 2) 字符级校准：优先使用当前分类（formula/text/diagram/annotation）的专属混淆表，否则使用全局表；
        //    同一轮只应用一次，避免 scoped 与 global 同时命中造成重复替换。
        Dictionary<string, int> globalCounts = new Dictionary<string, int>();
        Dictionary<string, int> scopedCounts = new Dictionary<string, int>();
        foreach (KeyValuePair<string, object> kv in confusions)
        {
            int n = 0; try { n = Convert.ToInt32(kv.Value, CultureInfo.InvariantCulture); } catch { }
            if (n < 1) continue;
            char w, r; string cat;
            if (IsGlobalCharKey(kv.Key, out w, out r))
            {
                string k = w + ">" + r; int prev; globalCounts.TryGetValue(k, out prev); globalCounts[k] = prev + n;
            }
            else if (IsScopedCharKey(kv.Key, out cat, out w, out r))
            {
                if (!string.IsNullOrEmpty(categoryHint) && !cat.Equals(categoryHint, StringComparison.OrdinalIgnoreCase)) continue;
                string k = w + ">" + r; int prev; scopedCounts.TryGetValue(k, out prev); scopedCounts[k] = prev + n;
            }
        }
        Dictionary<string, int> use = new Dictionary<string, int>();
        foreach (KeyValuePair<string, int> kv in scopedCounts) if (kv.Value >= 2) use[kv.Key] = kv.Value;
        foreach (KeyValuePair<string, int> kv in globalCounts) if (kv.Value >= 2 && !use.ContainsKey(kv.Key)) use[kv.Key] = kv.Value;
        List<KeyValuePair<string, int>> chars = new List<KeyValuePair<string, int>>(use);
        chars.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
        foreach (KeyValuePair<string, int> kv in chars)
        {
            char wrong = kv.Key[0], right = kv.Key[2];
            if (res.IndexOf(wrong) >= 0)
            {
                int cnt = 0; StringBuilder sb = new StringBuilder();
                foreach (char c in res) { if (c == wrong) { sb.Append(right); cnt++; } else sb.Append(c); }
                if (cnt > 0)
                {
                    res = sb.ToString();
                    Dictionary<string, object> ap = new Dictionary<string, object>();
                    ap["type"] = "char"; ap["from"] = wrong.ToString(); ap["to"] = right.ToString(); ap["count"] = (long)cnt; ap["confidence"] = (long)kv.Value;
                    applied.Add(ap);
                }
            }
        }
        suggested = res;
        return res;
    }

    static Dictionary<string, object> DecodeImage(string imageBase64)
    {
        if (string.IsNullOrWhiteSpace(imageBase64)) return new Dictionary<string, object> { { "ok", false }, { "error", "缺少手写区域图像" } };
        try
        {
            string b64 = imageBase64.Trim();
            int comma = b64.IndexOf(',');
            if (b64.StartsWith("data:") && comma >= 0) b64 = b64.Substring(comma + 1);
            byte[] bytes = Convert.FromBase64String(b64);
            string tmp = Path.Combine(Path.GetTempPath(), "sm_hw_" + Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllBytes(tmp, bytes);
            Dictionary<string, object> r = new Dictionary<string, object>(); r["ok"] = true; r["path"] = tmp; return r;
        }
        catch (Exception ex) { return new Dictionary<string, object> { { "ok", false }, { "error", "手写图像解码失败：" + ex.Message } }; }
    }

    public static Dictionary<string, object> Recognize(StudyStore store, Dictionary<string, object> p)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        RecognitionPolicy policy = RecognitionPolicy.Load(store);
        string imageBase64 = p != null && p.ContainsKey("imageBase64") ? Convert.ToString(p["imageBase64"], CultureInfo.InvariantCulture) : "";
        object strokesObj = p != null && p.ContainsKey("strokes") ? p["strokes"] : new List<object>();
        int strokeCount, pointCount; bool pressureAvailable; double durationMs; Dictionary<string, object> bounds;
        List<StrokeStat> stats = AnalyzeStrokes(strokesObj, out strokeCount, out pointCount, out pressureAvailable, out durationMs, out bounds);
        string localCat = LocalRegionCategory(stats);

        res["ok"] = false; res["strokeCount"] = (long)strokeCount; res["pointCount"] = (long)pointCount;
        res["durationMs"] = Math.Round(durationMs, 1); res["pressureAvailable"] = pressureAvailable;
        res["strokeBounds"] = bounds; res["selectedOnly"] = p != null && p.ContainsKey("selectedOnly") && p["selectedOnly"] is bool ? (bool)p["selectedOnly"] : false;
        if (strokeCount == 0 && string.IsNullOrWhiteSpace(imageBase64) && (p == null || !p.ContainsKey("imageBase64")))
        {
            res["error"] = "请先在画板上用画笔手写，或圈选已有笔迹后再识别"; return res;
        }

        // 1) external handwriting service (TrOCR / stroke-sequence model) if configured
        Dictionary<string, object> ext = null; string engine = "windows-ocr"; string engineLabel = "Windows OCR 回退"; double rawConf = 0.70;
        string externalCategory = "";
        if (policy.ExternalHandwritingConfigured && EngineClient.Url(policy, "handwriting").Length > 0)
        {
            try
            {
                Dictionary<string, object> er = EngineClient.Handwriting(store, imageBase64, strokesObj as List<object>, bounds, 15000);
                if (er != null && er.ContainsKey("ok") && (bool)er["ok"])
                {
                    ext = er; engine = er.ContainsKey("engine") && Convert.ToString(er["engine"]).Length > 0 ? Convert.ToString(er["engine"]) : "external-handwriting";
                    engineLabel = "外部手写引擎（" + engine + "）";
                    if (er.ContainsKey("category")) externalCategory = Convert.ToString(er["category"], CultureInfo.InvariantCulture);
                }
            }
            catch { ext = null; }
        }

        string text = ""; string rawText = ""; double chemMin = 0; Dictionary<string, object> chem = null;
        List<object> latexCandidates = new List<object>();
        if (ext != null)
        {
            rawText = ext.ContainsKey("text") ? Convert.ToString(ext["text"], CultureInfo.InvariantCulture) : "";
            text = rawText ?? ""; rawConf = ext.ContainsKey("confidence") ? Num(ext["confidence"]) : 0.88;
            if (ext.ContainsKey("latexCandidates") && ext["latexCandidates"] is List<object>)
            {
                foreach (object lc in (List<object>)ext["latexCandidates"])
                {
                    Dictionary<string, object> lm = MiniJson.Obj(lc);
                    if (lm != null)
                    {
                        if (policy.NormalizeLatex && lm.ContainsKey("latex")) lm["latex"] = FormulaNormalizer.Normalize(Convert.ToString(lm["latex"], CultureInfo.InvariantCulture));
                        latexCandidates.Add(lm);
                    }
                }
            }
            if (ext.ContainsKey("latex") && ext["latex"] is string && ((string)ext["latex"]).Trim().Length > 0)
            {
                bool exists = false; string lx = ((string)ext["latex"]).Trim();
                if (policy.NormalizeLatex) lx = FormulaNormalizer.Normalize(lx);
                foreach (object lc in latexCandidates) { Dictionary<string, object> lm = MiniJson.Obj(lc); if (lm != null && lm.ContainsKey("latex") && Convert.ToString(lm["latex"]) == lx) exists = true; }
                if (!exists) { Dictionary<string, object> lm = new Dictionary<string, object>(); lm["original"] = text; lm["latex"] = lx; lm["score"] = Math.Round(Math.Min(0.98, rawConf), 3); lm["kind"] = "formula"; lm["source"] = "external"; lm["needsConfirm"] = rawConf < 0.85; latexCandidates.Insert(0, lm); }
            }
        }
        else
        {
            // 2) built-in fallback: Windows OCR on the crop rendered by the canvas
            Dictionary<string, object> dec = DecodeImage(imageBase64);
            if (!(bool)dec["ok"])
            {
                if (localCat == "diagram" || localCat == "annotation")
                {
                    res["ok"] = true; res["error"] = ""; res["category"] = localCat; res["categoryLabel"] = CategoryLabel(localCat);
                    res["text"] = ""; res["rawText"] = ""; res["resultTitle"] = "本机笔迹特征";
                    res["confidence"] = 0.74; res["decision"] = "mark"; res["decisionLabel"] = "已分类，待确认"; res["needsReview"] = true;
                    res["engine"] = "stroke-geometry"; res["engineLabel"] = "笔迹几何特征（本机）"; res["fallbackUsed"] = true;
                    res["info"] = "已按笔迹几何特征识别为" + CategoryLabel(localCat) + "（未配置外部手写引擎）";
                    return res;
                }
                res["error"] = Convert.ToString(dec["error"]); res["engine"] = "none";
                return res;
            }
            string tmp = Convert.ToString(dec["path"]);
            try
            {
                using (Bitmap bmp = new Bitmap(tmp))
                {
                    OcrDoc doc = OcrReader.ReadBitmap(bmp);
                    if (doc != null && doc.Ok)
                    {
                        rawText = CleanOcrText(doc.Text);
                        text = rawText; rawConf = doc.Confidence > 0 ? Math.Min(0.95, Math.Max(0.35, doc.Confidence)) : 0.70;
                    }
                }
            }
            catch (Exception ex) { res["error"] = "手写识别失败：" + ex.Message; }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        // 3) personal confusion calibration (recorded from previous user corrections)
        Dictionary<string, object> confusions = LoadConfusions(store);
        List<object> applied; string suggested;
        string calCategory = externalCategory;
        if (string.IsNullOrEmpty(calCategory) && !string.IsNullOrWhiteSpace(text)) calCategory = LooksFormula(text) ? "formula" : "text";
        if (string.IsNullOrEmpty(calCategory)) calCategory = localCat == "text_or_formula" ? "text" : localCat;
        string calibrated = ApplyConfusionMap(text, confusions, calCategory, out applied, out suggested);
        string rawBeforeConfusion = text;
        text = calibrated;
        res["appliedConfusions"] = applied; res["calibrationHints"] = confusions;

        // 4) chemistry / math parsing & LaTeX candidates from local M2
        if (!string.IsNullOrWhiteSpace(text))
        {
            try
            {
                chem = ChemParser.AnalyzeText(text, 0.82);
                Dictionary<string, object> csum = chem != null && chem.ContainsKey("summary") ? MiniJson.Obj(chem["summary"]) : null;
                if (csum != null && csum.ContainsKey("minScore")) chemMin = Num(csum["minScore"]);
                if (chem != null && chem.ContainsKey("segments") && chem["segments"] is List<object>)
                {
                    foreach (object so in (List<object>)chem["segments"])
                    {
                        Dictionary<string, object> sm = MiniJson.Obj(so); if (sm == null) continue;
                        string orig = sm.ContainsKey("original") ? Convert.ToString(sm["original"], CultureInfo.InvariantCulture) : "";
                        string lx = sm.ContainsKey("latex") ? Convert.ToString(sm["latex"], CultureInfo.InvariantCulture) : "";
                        if (string.IsNullOrWhiteSpace(lx)) continue;
                        if (policy.NormalizeLatex) lx = FormulaNormalizer.Normalize(lx);
                        Dictionary<string, object> lm = new Dictionary<string, object>();
                        lm["original"] = orig; lm["latex"] = lx;
                        lm["score"] = sm.ContainsKey("score") ? sm["score"] : 0.8;
                        lm["kind"] = sm.ContainsKey("kind") ? sm["kind"] : "chem";
                        lm["source"] = "M2"; lm["needsConfirm"] = sm.ContainsKey("needsConfirm") ? sm["needsConfirm"] : false;
                        latexCandidates.Add(lm);
                    }
                }
            }
            catch { }
        }
        string topLatex = "";
        if (latexCandidates.Count > 0)
        {
            Dictionary<string, object> top = MiniJson.Obj(latexCandidates[0]);
            if (top != null && top.ContainsKey("latex")) topLatex = Convert.ToString(top["latex"], CultureInfo.InvariantCulture);
        }

        // 5) category
        string category = externalCategory;
        if (string.IsNullOrWhiteSpace(text))
        {
            if (localCat == "diagram" || localCat == "annotation") category = localCat;
            else if (stats.Any(s => s.closedShape) || stats.Count(s => s.longLine) >= 2) category = "diagram";
            else if (!string.IsNullOrEmpty(externalCategory)) category = externalCategory;
            else if (string.IsNullOrWhiteSpace(category)) category = "text";
        }
        else
        {
            if (string.IsNullOrEmpty(category)) category = LooksFormula(text) ? "formula" : "text";
            if (localCat == "diagram" && category == "text") category = "diagram";
        }

        // 6) M6 fusion
        List<Dictionary<string, object>> inputs = new List<Dictionary<string, object>>();
        double m3conf = Math.Max(0.2, Math.Min(0.99, rawConf));
        inputs.Add(ModelFusion.Input("M3", engineLabel, 0.35, m3conf));
        if (chemMin > 0 && category == "formula") inputs.Add(ModelFusion.Input("M2", "M2 化学表达式解析器", 0.25, chemMin));
        Dictionary<string, object> fb = null; try { fb = store != null ? ModelFusion.LoadFeedback(store) : new Dictionary<string, object>(); } catch { fb = new Dictionary<string, object>(); }
        Dictionary<string, object> fusion = ModelFusion.Fuse(inputs, fb);
        double conf = fusion.ContainsKey("confidence") ? Num(fusion["confidence"]) : m3conf;
        string decision = fusion.ContainsKey("decision") ? Convert.ToString(fusion["decision"]) : "mark";
        string decisionLabel = fusion.ContainsKey("decisionLabel") ? Convert.ToString(fusion["decisionLabel"]) : "";
        if (string.IsNullOrWhiteSpace(text))
        {
            decision = (category == "diagram" || category == "annotation") ? "mark" : "confirm";
            decisionLabel = decision == "mark" ? "已分类，待确认" : "未识别到文字，需人工确认";
            conf = category == "diagram" || category == "annotation" ? 0.74 : 0.35;
        }

        bool hasError = res.ContainsKey("error") && Convert.ToString(res["error"], CultureInfo.InvariantCulture).Length > 0;
        res["ok"] = !hasError && (!string.IsNullOrWhiteSpace(text) || category == "diagram" || category == "annotation" || category == "text");
        if (!res.ContainsKey("error")) res["error"] = "";
        else if (!hasError) res["error"] = "";
        if (!(bool)res["ok"] && !hasError) res["error"] = "未识别到手写文字，请写得工整一些，或在设置中配置外部手写引擎";
        res["text"] = text; res["rawText"] = rawText; res["preCalibrationText"] = rawBeforeConfusion;
        res["latex"] = topLatex; res["latexCandidates"] = latexCandidates;
        res["category"] = category; res["categoryLabel"] = CategoryLabel(category);
        res["localGeometricCategory"] = localCat == "text_or_formula" ? "text" : localCat;
        res["confidence"] = Math.Round(conf, 4); res["decision"] = decision; res["decisionLabel"] = decisionLabel;
        res["needsReview"] = decision != "show";
        res["engine"] = engine; res["engineLabel"] = engineLabel; res["externalUsed"] = ext != null;
        res["fallbackUsed"] = ext == null; res["mode"] = policy.Mode; res["modeLabel"] = policy.ModeLabel;
        res["globalFormula"] = policy.GlobalFormula; res["normalizeLatex"] = policy.NormalizeLatex;
        res["fusion"] = fusion; res["chem"] = chem;
        res["features"] = new Dictionary<string, object> {
            {"strokeCount", (long)strokeCount}, {"pointCount", (long)pointCount}, {"pressureAvailable", pressureAvailable},
            {"durationMs", Math.Round(durationMs, 1)}, {"hasClosedShape", stats.Any(s => s.closedShape)}, {"hasLongLine", stats.Any(s => s.longLine)}
        };
        string label = CategoryLabel(category);
        res["info"] = string.IsNullOrWhiteSpace(text)
            ? "识别为" + label + "（未识别到文字）"
            : "识别为" + label + " · " + text.Length + " 字符 · 置信度 " + Math.Round(conf * 100) + "%（" + decisionLabel + "）";
        return res;
    }

    static string CleanOcrText(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        string[] lines = s.Replace("\r", "").Split('\n');
        List<string> outLines = new List<string>();
        foreach (string line in lines)
        {
            string t = line.Trim();
            if (t.Length == 0) continue;
            if (t.StartsWith("|") && t.EndsWith("|") && t.IndexOf("---") >= 0) continue;
            if (t.StartsWith("|") && t.EndsWith("|"))
            {
                string[] cells = t.Trim('|').Split('|');
                List<string> clean = new List<string>();
                foreach (string c in cells) { string cc = c.Trim(); if (cc.Length > 0) clean.Add(cc); }
                string joined = string.Join(" ", clean.ToArray());
                if (joined.Length > 0) outLines.Add(joined);
            }
            else outLines.Add(t);
        }
        return string.Join("\n", outLines.ToArray()).Trim();
    }

    /// <summary>Store user character-level corrections; builds a personal confusion table (wrong>right -> count).</summary>
    static void AddCount(Dictionary<string, object> confusions, string key, int delta)
    {
        int n = 0; if (confusions.ContainsKey(key)) { try { n = Convert.ToInt32(confusions[key], CultureInfo.InvariantCulture); } catch { } }
        confusions[key] = (long)(n + delta);
    }

    // 最长公共子序列字符 diff：把整段替换抽成词组校准项（如 "H2SO" → "H2SO4" / "NaCl2" → "NaCl"）
    static List<string[]> PhraseDiffs(string original, string corrected)
    {
        List<string[]> diffs = new List<string[]>();
        string a = original ?? "", b = corrected ?? "";
        if (a.Length == 0 || b.Length == 0 || a.Length > 120 || b.Length > 120) return diffs;
        int n = a.Length, m = b.Length;
        int[,] dp = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
            for (int j = m - 1; j >= 0; j--)
                dp[i, j] = a[i] == b[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);
        int x = 0, y = 0; StringBuilder del = new StringBuilder(), ins = new StringBuilder();
        while (x < n || y < m)
        {
            if (x < n && y < m && a[x] == b[y])
            {
                if (del.Length > 0 || ins.Length > 0)
                {
                    string w = del.ToString(), r = ins.ToString();
                    if (w.Trim().Length > 0 && r.Trim().Length > 0 && (w.Length > 1 || r.Length > 1)) diffs.Add(new string[] { w, r });
                    del.Length = 0; ins.Length = 0;
                }
                x++; y++;
            }
            else if (y >= m || (x < n && dp[x + 1, y] >= dp[x, y + 1])) { del.Append(a[x]); x++; }
            else { ins.Append(b[y]); y++; }
        }
        if (del.Length > 0 || ins.Length > 0)
        {
            string w = del.ToString(), r = ins.ToString();
            if (w.Trim().Length > 0 && r.Trim().Length > 0 && (w.Length > 1 || r.Length > 1)) diffs.Add(new string[] { w, r });
        }
        return diffs;
    }

    /// <summary>Store user corrections; builds personal char / phrase / category-scoped confusion tables.</summary>
    public static Dictionary<string, object> Feedback(StudyStore store, Dictionary<string, object> p)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        string original = p != null && p.ContainsKey("original") ? Convert.ToString(p["original"], CultureInfo.InvariantCulture) : "";
        string corrected = p != null && p.ContainsKey("corrected") ? Convert.ToString(p["corrected"], CultureInfo.InvariantCulture) : "";
        string category = p != null && p.ContainsKey("category") ? Convert.ToString(p["category"], CultureInfo.InvariantCulture) : "";
        double conf = p != null && p.ContainsKey("confidence") ? Num(p["confidence"]) : 0.7;
        bool accepted = p != null && p.ContainsKey("accepted") && p["accepted"] is bool ? (bool)p["accepted"] : (original == corrected);
        Dictionary<string, object> confusions = LoadConfusions(store);
        List<object> pairs = new List<object>();
        List<object> phrases = new List<object>();
        if (!string.IsNullOrEmpty(original) && original != corrected)
        {
            if (original.Length == corrected.Length)
            {
                for (int i = 0; i < original.Length; i++)
                {
                    if (original[i] == corrected[i]) continue;
                    char a = original[i], b = corrected[i];
                    if (char.IsWhiteSpace(a) || char.IsWhiteSpace(b)) continue;
                    AddCount(confusions, a + ">" + b, 1);
                    if (!string.IsNullOrEmpty(category)) AddCount(confusions, "c|" + category + "|" + a + ">" + b, 1);
                    Dictionary<string, object> pm = new Dictionary<string, object>(); pm["from"] = a.ToString(); pm["to"] = b.ToString(); pm["scope"] = string.IsNullOrEmpty(category) ? "global" : category; pairs.Add(pm);
                }
            }
            else
            {
                foreach (string[] pd in PhraseDiffs(original, corrected))
                {
                    string key = "p|" + pd[0] + "=>" + pd[1];
                    AddCount(confusions, key, 1);
                    Dictionary<string, object> pm = new Dictionary<string, object>(); pm["from"] = pd[0]; pm["to"] = pd[1]; pm["scope"] = "phrase"; phrases.Add(pm);
                }
                // 纯增删（如漏识别末尾数字 / 符号）无法拆成局部替换时，记录整段词组校准
                if (phrases.Count == 0 && original.Length <= 48 && corrected.Length <= 48)
                {
                    string key = "p|" + original + "=>" + corrected;
                    AddCount(confusions, key, 1);
                    Dictionary<string, object> pm = new Dictionary<string, object>(); pm["from"] = original; pm["to"] = corrected; pm["scope"] = "phrase"; phrases.Add(pm);
                }
            }
            if (store != null) store.SetMeta(ConfusionMetaKey, MiniJson.Write(confusions));
        }
        bool correct = accepted || (original.Length > 0 && original == corrected);
        if (store != null) ModelFusion.RecordFeedback(store, "M3", conf, correct);
        res["ok"] = true; res["pairs"] = pairs; res["phrases"] = phrases; res["confusions"] = confusions; res["recorded"] = true;
        string info = "";
        if (phrases.Count > 0) info = "已记录 " + phrases.Count + " 处个人易混淆词组，累计纠正达到 2 次后自动应用";
        else if (pairs.Count > 0) info = "已记录 " + pairs.Count + " 处个人易混淆字符" + (string.IsNullOrEmpty(category) ? "" : "（分类：" + category + "）") + "，累计纠正达到 2 次后自动应用";
        else info = "已记录 M3 识别反馈，用于置信度校准";
        res["info"] = info;
        return res;
    }

}