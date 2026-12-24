using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using PaddleOCRSharp;

/// <summary>
/// V12.1.0：PaddleOCRSharp 6.2.0（Apache-2.0，基于百度 PaddleOCR 的 C++/C# 封装，支持 V4/V5/V6）
/// 作为所有 OCR 入口（资料库扫描 PDF fast 链路、截图、Alt+Q 摘录、拍照文档、PDF 单页、完整质量链路）的本地主引擎；
/// 识别失败/缺模型/乱码率过高时由旧 Windows OCR 链路自动兜底，外部 OCR 降为对照/兜底。
/// 模型解析优先级：PP-OCRv6 medium 高精度 → PP-OCRv6 small（库自带兜底）→ PP-OCRv4 server → PP-OCRv4 mobile；
/// 方向分类器保留 ch_ppocr_mobile_v2.0_cls_infer。
/// </summary>
static class PaddleOcr
{
    static PaddleOCREngine _engine;
    static readonly object _initLock = new object();
    static readonly object _runLock = new object();
    static bool _initTried;
    static string _initError = "";
    static int _threads = 0;
    static string _modelTier = "";

    // 检测模型候选（按精度优先）
    static readonly string[] DetCandidates = new string[] {
        "PP-OCRv6_medium_det_infer",
        "PP-OCRv6_small_det_infer",
        "ch_PP-OCRv4_det_server_infer",
        "ch_PP-OCRv4_det_infer"
    };
    // 识别模型候选（按精度优先）
    static readonly string[] RecCandidates = new string[] {
        "PP-OCRv6_medium_rec_infer",
        "PP-OCRv6_small_rec_infer",
        "ch_PP-OCRv4_rec_server_infer",
        "ch_PP-OCRv4_rec_infer"
    };
    const string ClsMobile = "ch_ppocr_mobile_v2.0_cls_infer";

    public static bool Available
    {
        get { return EnsureEngine(); }
    }

    public static string Status
    {
        get
        {
            if (_engine != null) return "PaddleOCR " + _modelTier + " 已就绪（" + _threads + " 线程）";
            return _initError.Length > 0 ? ("PaddleOCR 不可用：" + _initError) : "PaddleOCR 未初始化";
        }
    }

    static string FindInferenceRoot()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string[] cands = new string[] {
            Path.Combine(baseDir, "inference"),
            Path.Combine(baseDir, "PaddleOCRLib", "inference")
        };
        foreach (string c in cands)
        {
            if (!File.Exists(Path.Combine(c, "ppocr_keys.txt"))) continue;
            foreach (string det in DetCandidates)
            {
                if (Directory.Exists(Path.Combine(c, det))) return c;
            }
        }
        return "";
    }

    /// <summary>模型目录有效：含 inference.pdmodel（v4 静态图）或 inference.pdiparams（v3/v6 动态图）。</summary>
    static bool ModelDirValid(string dir)
    {
        return Directory.Exists(dir) &&
            (File.Exists(Path.Combine(dir, "inference.pdmodel")) ||
             File.Exists(Path.Combine(dir, "inference.pdiparams")));
    }

    static string ResolveModel(string inf, string[] candidates, out string tier)
    {
        tier = "";
        foreach (string name in candidates)
        {
            string dir = Path.Combine(inf, name);
            if (ModelDirValid(dir))
            {
                if (name.StartsWith("PP-OCRv6_medium", StringComparison.Ordinal)) tier = "PP-OCRv6 medium 高精度";
                else if (name.StartsWith("PP-OCRv6_small", StringComparison.Ordinal)) tier = "PP-OCRv6 small";
                else if (name.Contains("server")) tier = "PP-OCRv4 server";
                else tier = "PP-OCRv4 mobile";
                return dir;
            }
        }
        return "";
    }

    static bool EnsureEngine()
    {
        if (_engine != null) return true;
        lock (_initLock)
        {
            if (_engine != null) return true;
            if (_initTried) return false;
            _initTried = true;
            try
            {
                string inf = FindInferenceRoot();
                if (inf.Length == 0) { _initError = "缺少 inference 模型目录（PP-OCRv6 / PP-OCRv4 / ppocr_keys.txt）"; return false; }
                string detTier, recTier;
                string detDir = ResolveModel(inf, DetCandidates, out detTier);
                string recDir = ResolveModel(inf, RecCandidates, out recTier);
                if (detDir.Length == 0 || recDir.Length == 0) { _initError = "缺少 det/rec 模型目录（medium/small/v4 均不可用）"; return false; }
                // det/rec 档位取较保守的一侧用于标注；实际分别走各自解析到的目录
                _modelTier = detTier.Length > 0 ? detTier : recTier;
                string dllDir = Path.GetDirectoryName(inf.TrimEnd('\\', '/'));
                string native = Path.Combine(dllDir, "PaddleOCR.dll");
                if (File.Exists(native))
                {
                    try { EngineBase.PaddleOCRdllPath = native; } catch { }
                }
                OCRModelConfig cfg = new OCRModelConfig();
                cfg.det_infer = detDir;
                cfg.rec_infer = recDir;
                cfg.cls_infer = Path.Combine(inf, ClsMobile);
                cfg.keys = Path.Combine(inf, "ppocr_keys.txt");
                OCRParameter prm = new OCRParameter();
                prm.use_gpu = false;
                prm.enable_mkldnn = true;
                int cores = Environment.ProcessorCount;
                _threads = Math.Max(2, Math.Min(8, cores <= 4 ? cores : (cores / 2)));
                prm.cpu_math_library_num_threads = _threads;
                prm.use_angle_cls = false;
                prm.max_side_len = 1280;
                prm.rec_img_h = 48;
                prm.rec_img_w = 320;
                prm.det = true;
                prm.rec = true;
                prm.cls = false;
                _engine = new PaddleOCREngine(cfg, prm);
                if (_engine == null) { _initError = "引擎初始化返回空"; return false; }
                _initError = "";
                return true;
            }
            catch (Exception ex)
            {
                _initError = ex.Message;
                try { _engine = null; } catch { }
                return false;
            }
        }
    }

    /// <summary>返回 null 表示未识别/失败，由调用方回退到 Windows OCR 链路。</summary>
    public static OcrDoc TryRead(string imagePath, bool preferSpread)
    {
        if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) return null;
        try
        {
            using (Bitmap bmp = new Bitmap(imagePath)) return TryRead(bmp, preferSpread);
        }
        catch { return null; }
    }

    /// <summary>V12.1.0：供 Ocr.cs 完整质量链路直接传入已加载位图，避免临时落盘。</summary>
    public static OcrDoc TryRead(Bitmap bmp, bool preferSpread)
    {
        if (bmp == null || !EnsureEngine()) return null;
        lock (_runLock)
        {
            try
            {
                {
                    OCRResult res = _engine.DetectText(bmp);
                    if (res == null || res.TextBlocks == null || res.TextBlocks.Count == 0 || string.IsNullOrWhiteSpace(res.Text)) return null;
                    List<OcrBox> boxes = new List<OcrBox>();
                    foreach (TextBlock tb in res.TextBlocks)
                    {
                        if (tb == null || string.IsNullOrWhiteSpace(tb.Text) || tb.BoxPoints == null || tb.BoxPoints.Count < 3) continue;
                        int minX = int.MaxValue, minY = int.MaxValue, maxX = 0, maxY = 0;
                        foreach (OCRPoint pt in tb.BoxPoints)
                        {
                            if (pt == null) continue;
                            if (pt.X < minX) minX = pt.X;
                            if (pt.Y < minY) minY = pt.Y;
                            if (pt.X > maxX) maxX = pt.X;
                            if (pt.Y > maxY) maxY = pt.Y;
                        }
                        if (minX == int.MaxValue || maxX <= minX || maxY <= minY) continue;
                        OcrBox box = new OcrBox();
                        box.Text = (tb.Text ?? "").Trim();
                        box.X = minX; box.Y = minY; box.W = maxX - minX; box.H = maxY - minY;
                        if (box.Text.Length > 0) boxes.Add(box);
                    }
                    if (boxes.Count == 0) return null;
                    List<OcrTextLine> lines = OcrTable.BuildLayout(boxes, preferSpread);
                    if (lines == null) lines = new List<OcrTextLine>();
                    string text = lines.Count > 0
                        ? string.Join("\n", lines.Where(l => l != null && !string.IsNullOrWhiteSpace(l.Text)).Select(l => l.Text.Trim()))
                        : (res.Text ?? "");
                    if (string.IsNullOrWhiteSpace(text)) return null;
                    OcrDoc doc = new OcrDoc();
                    doc.Ok = true;
                    doc.Text = text;
                    doc.RawText = res.Text ?? "";
                    doc.ImgW = bmp.Width; doc.ImgH = bmp.Height;
                    doc.Boxes = boxes;
                    doc.LayoutLines = lines;
                    doc.BestVariant = "paddleocr";
                    doc.Passes = 1;
                    doc.Mode = "paddle";
                    doc.ModeLabel = "本地 PP-OCRv6（" + _modelTier + "）";
                    doc.SelectedSource = "paddle";
                    doc.SelectedEngine = _modelTier;
                    doc.Confidence = _modelTier.Contains("medium") ? 0.96 : 0.94;
                    doc.Quality = 0.9;
                    doc.Decision = "show";
                    doc.DecisionLabel = "PaddleOCR " + _modelTier;
                    doc.Info = "PaddleOCR " + _modelTier;
                    doc.Chain.Add("paddleocr");
                    try { doc.Figures = OcrTable.FindFigures(bmp, boxes, lines); } catch { doc.Figures = new List<double[]>(); }

                    // V12.0.0：与 Ocr.cs 1244-1252 同口径的公式/LaTeX 链路。
                    // 读取 RecognitionPolicy（GlobalFormula / NormalizeLatex / 外部公式引擎门控在 FormulaOcr 内部复核）；
                    // 任何一环失败都只保留本地规则/空结果，绝不影响纯文本 OCR 结论。
                    bool globalFormula = true;
                    bool normalizeLatex = true;
                    try
                    {
                        RecognitionPolicy policy = RecognitionPolicy.Load(App.Store);
                        if (policy != null)
                        {
                            globalFormula = policy.GlobalFormula;
                            normalizeLatex = policy.NormalizeLatex;
                        }
                    }
                    catch { }

                    List<OcrOptionGroup> optionGroups = new List<OcrOptionGroup>();
                    List<OcrFormulaBlock> formulaBlocks = new List<OcrFormulaBlock>();
                    try { optionGroups = OcrTable.FindOptionGroups(bmp, boxes, lines); } catch { optionGroups = new List<OcrOptionGroup>(); }
                    if (globalFormula)
                    {
                        try { FormulaOcr.RecognizeOptionFormulas(bmp, optionGroups); } catch { }
                        try { formulaBlocks = FormulaOcr.FindBlocks(bmp, boxes, lines, optionGroups); } catch { formulaBlocks = new List<OcrFormulaBlock>(); }
                        if (normalizeLatex)
                        {
                            try
                            {
                                foreach (OcrOptionGroup og in optionGroups)
                                {
                                    if (og == null || og.Options == null) continue;
                                    foreach (OcrOptionRegion or in og.Options)
                                    {
                                        if (or != null) or.Latex = FormulaNormalizer.Normalize(or.Latex);
                                    }
                                }
                            }
                            catch { }
                            try
                            {
                                foreach (OcrFormulaBlock fb in formulaBlocks)
                                {
                                    if (fb != null) fb.Latex = FormulaNormalizer.Normalize(fb.Latex);
                                }
                            }
                            catch { }
                        }
                    }
                    doc.OptionGroups = optionGroups;
                    doc.FormulaBlocks = formulaBlocks;
                    doc.GlobalFormula = globalFormula;
                    return doc;
                }
            }
            catch (Exception ex)
            {
                _initError = "识别失败：" + ex.Message;
                return null;
            }
        }
    }
}
