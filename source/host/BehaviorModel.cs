using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

/// <summary>
/// M4 study-behavior model core (rules + multi-scale features + HMM forward smoothing).
/// Priority module of the V10 model plan. No camera capture is implemented here: optional
/// vision signals can be supplied locally by a future vision process through vision_signal.json
/// (and a debug-only debug_vision.json for acceptance tests). Without fresh vision signals the
/// engine degrades cleanly to foreground + input features and defers idle pauses to V9.4 logic.
/// </summary>
class VisionSignal
{
    public bool sitting = true;
    public bool headForward = true;
    public bool phoneVisible = false;
    public bool phoneFocused = false;
    public bool handsActive = false;
    public double confidence = 0.8;
    public double ageSec = 0;
    public double ts = 0; // epoch seconds if supplied; 0 = use file mtime
}

class BehaviorModel
{
    public const string CalibrationMetaKey = "behavior_calibration";

    public static readonly string[] Codes = new string[] { "S1", "S2", "S3", "S4", "S5", "S6", "S7", "S8" };
    public static readonly string[] Labels = new string[] {
        "电脑做题", "阅读学习", "纸笔学习", "学习辅助操作", "疑似分心", "持续非学习行为", "离开座位", "无法判断"
    };
    public static readonly string[] TimingPolicy = new string[] {
        "计时", "计时", "计时", "计时", "暂存待确认", "暂停", "暂停", "降级或询问"
    };

    class Sample
    {
        public double A, K, M, H, P, B, F; // study context, keyboard-ish input, mouse, head forward, phone focus, sitting, hands
        public bool vision;
        public string rawCode = "S8";
    }

    readonly StudyStore store;
    readonly List<Sample> samples = new List<Sample>();
    double[] smooth = new double[8];
    double[] lastRaw = new double[8];
    bool initialized = false;
    string currentCode = "S8";
    DateTime currentSince = DateTime.Now;
    double lastConfidence = 0;
    int phoneFocusStreak = 0, phoneVisibleStreak = 0, awayStreak = 0, contextStreak = 0;
    int visionMissTicks = 0;
    DateTime graceUntil = DateTime.MinValue;
    DateTime visionMissingSince = DateTime.Now;
    int lastIdle = 0; bool lastInput = false;
    double mouseX = -1, mouseY = -1;

    // configuration (from settings.studyDetect.behavior, with calibration offsets)
    public bool visionInput = false;
    public int phoneRemindSec = 45;
    public int awayPauseSec = 10;
    public int distractPauseSec = 60;
    public int observeSec = 60, remindSec = 180, pauseSec = 300;

    // calibration profile
    public Dictionary<string, object> calibration = new Dictionary<string, object>();
    int stillStudyCorrections = 0, distractedCorrections = 0, awayCorrections = 0;

    public BehaviorModel(StudyStore store)
    {
        this.store = store;
        LoadCalibration();
        for (int i = 0; i < 8; i++) { smooth[i] = 0.125; lastRaw[i] = 0.125; }
    }

    // ------------------------------------------------------------------ calibration persistence
    void LoadCalibration()
    {
        try
        {
            string raw = store != null ? store.GetMeta(CalibrationMetaKey) : null;
            Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(raw));
            if (d != null) calibration = d;
        }
        catch { calibration = new Dictionary<string, object>(); }
        if (calibration == null) calibration = new Dictionary<string, object>();
        stillStudyCorrections = GetInt(calibration, "stillStudying", 0);
        distractedCorrections = GetInt(calibration, "distracted", 0);
        awayCorrections = GetInt(calibration, "away", 0);
    }

    void SaveCalibration()
    {
        try
        {
            calibration["stillStudying"] = (long)stillStudyCorrections;
            calibration["distracted"] = (long)distractedCorrections;
            calibration["away"] = (long)awayCorrections;
            calibration["updatedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (store != null) store.SetMeta(CalibrationMetaKey, MiniJson.Write(calibration));
        }
        catch { }
    }

    static int GetInt(Dictionary<string, object> d, string k, int def)
    {
        if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
        try { return (int)Convert.ToInt64(d[k], CultureInfo.InvariantCulture); } catch { return def; }
    }
    static double GetDbl(Dictionary<string, object> d, string k, double def)
    {
        if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
        double v;
        if (double.TryParse(Convert.ToString(d[k], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        return def;
    }
    static bool GetBool(Dictionary<string, object> d, string k, bool def)
    {
        if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
        object v = d[k];
        if (v is bool) return (bool)v;
        string s = Convert.ToString(v).ToLowerInvariant();
        return s == "true" || s == "1";
    }

    public void Configure(Dictionary<string, object> studyCfg)
    {
        Dictionary<string, object> bc = MiniJson.Obj(studyCfg != null && studyCfg.ContainsKey("behavior") ? studyCfg["behavior"] : null);
        if (bc == null) bc = new Dictionary<string, object>();
        visionInput = GetBool(bc, "visionInput", false);
        phoneRemindSec = Math.Max(5, Math.Min(300, (int)GetDbl(bc, "phoneRemindSec", 45)));
        awayPauseSec = Math.Max(3, Math.Min(120, (int)GetDbl(bc, "awayPauseSec", 10)));
        distractPauseSec = Math.Max(15, Math.Min(600, (int)GetDbl(bc, "distractPauseSec", 60)));
        observeSec = Math.Max(5, (int)GetDbl(studyCfg, "idleObserve", 60));
        remindSec = Math.Max(observeSec, (int)GetDbl(studyCfg, "idleRemind", 180));
        pauseSec = Math.Max(remindSec + 5, (int)GetDbl(studyCfg, "idlePause", 300));
        // personal calibration: repeated "still studying" corrections gently widen phone/away thresholds
        int extraPhone = Math.Min(30, stillStudyCorrections * 5);
        int extraAway = Math.Min(8, stillStudyCorrections * 2);
        phoneRemindSec += extraPhone;
        awayPauseSec += extraAway;
    }

    public Dictionary<string, object> CalibrationMap()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["stillStudying"] = (long)stillStudyCorrections;
        m["distracted"] = (long)distractedCorrections;
        m["away"] = (long)awayCorrections;
        m["thresholdOffsetPhoneSec"] = (long)Math.Min(30, stillStudyCorrections * 5);
        m["thresholdOffsetAwaySec"] = (long)Math.Min(8, stillStudyCorrections * 2);
        m["note"] = "用户点「我还在学习」会轻微放宽手机/离座阈值；点「确实分心/离开」作为正向样本；全部保存在本机。";
        return m;
    }

    public void AcknowledgePausePrompt(bool stillStudying)
    {
        if (stillStudying) { stillStudyCorrections++; graceUntil = DateTime.Now.AddSeconds(120); phoneRemindSec = Math.Min(300, phoneRemindSec + 5); awayPauseSec = Math.Min(120, awayPauseSec + 2); }
        else { distractedCorrections++; }
        phoneFocusStreak = 0; awayStreak = 0; phoneVisibleStreak = 0;
        SaveCalibration();
    }

    /// <summary>Records a manual correction e.g. still-studying / paper / calculator / distracted / away.</summary>
    public Dictionary<string, object> Correct(string label, string code, double confidence, bool correct)
    {
        if (label == "still-studying") { stillStudyCorrections++; graceUntil = DateTime.Now.AddSeconds(120); phoneRemindSec = Math.Min(300, phoneRemindSec + 5); awayPauseSec = Math.Min(120, awayPauseSec + 2); }
        else if (label == "distracted") distractedCorrections++;
        else if (label == "away") awayCorrections++;
        // other labels (paper-writing / calculator / reading) are stored as positive corrections for personal profile
        calibration["lastCorrection"] = label ?? "";
        calibration["lastCorrectionCode"] = code ?? "";
        calibration["lastCorrectionAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        phoneFocusStreak = 0; awayStreak = 0; phoneVisibleStreak = 0;
        SaveCalibration();
        Dictionary<string, object> cal = ModelFusion.RecordFeedback(store, "M4", confidence <= 0 ? 0.5 : confidence, correct);
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true; res["label"] = label; res["code"] = code; res["calibration"] = CalibrationMap();
        res["m4Calibration"] = cal; res["graceSeconds"] = label == "still-studying" ? 120 : 0;
        return res;
    }

    public bool IsGraceActive { get { return DateTime.Now < graceUntil; } }

    // ------------------------------------------------------------------ vision signal input
    /// <summary>Loads a fresh local vision signal if enabled. Camera capture itself is NOT part of this build.</summary>
    public VisionSignal LoadVisionSignal(bool debug)
    {
        try
        {
            string dir = store != null && !string.IsNullOrEmpty(store.Root)
                ? store.Root
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StudyMoonV9");
            string fp = null;
            if (debug)
            {
                string dbg = Path.Combine(dir, "debug_vision.json");
                if (File.Exists(dbg)) fp = dbg;
            }
            if (fp == null && visionInput)
            {
                string real = Path.Combine(dir, "vision_signal.json");
                if (File.Exists(real)) fp = real;
            }
            if (fp == null) return null;
            DateTime mtime = File.GetLastWriteTimeUtc(fp);
            double fileAge = (DateTime.UtcNow - mtime).TotalSeconds;
            if (fileAge > 6 || fileAge < -5) return null;
            Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(File.ReadAllText(fp, Encoding.UTF8)));
            if (d == null) return null;
            VisionSignal v = new VisionSignal();
            v.sitting = GetBool(d, "sitting", GetBool(d, "present", true));
            v.headForward = GetBool(d, "headForward", true);
            v.phoneVisible = GetBool(d, "phoneVisible", false);
            v.phoneFocused = GetBool(d, "phoneFocused", false);
            v.handsActive = GetBool(d, "handsActive", false);
            v.confidence = Math.Max(0, Math.Min(1, GetDbl(d, "confidence", 0.8)));
            v.ageSec = fileAge;
            // optional timestamp staleness
            double ts = GetDbl(d, "timestamp", 0);
            if (ts > 0)
            {
                double now = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                if (now - ts > 6 || ts - now > 60) return null;
            }
            return v;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ feature windows
    static double Avg(List<Sample> list, int n, Func<Sample, double> sel, out bool hasVision)
    {
        hasVision = false;
        if (list.Count == 0) return 0;
        int start = Math.Max(0, list.Count - n);
        double sum = 0; int cnt = 0;
        for (int i = start; i < list.Count; i++) { sum += sel(list[i]); cnt++; if (list[i].vision) hasVision = true; }
        return cnt > 0 ? sum / cnt : 0;
    }

    static double Norm(double v, double max) { return v <= 0 ? 0 : Math.Min(1.0, v / max); }

    static double[] SoftmaxLike(double[] scores)
    {
        double sum = 0;
        for (int i = 0; i < scores.Length; i++) { if (scores[i] < 1e-4) scores[i] = 1e-4; sum += scores[i]; }
        double[] p = new double[scores.Length];
        for (int i = 0; i < p.Length; i++) p[i] = scores[i] / sum;
        return p;
    }

    // transition matrix A[j][k] = P(S_t=k | S_{t-1}=j)
    static readonly double[][] A = BuildTransition();
    static double[][] BuildTransition()
    {
        double[][] a = new double[8][];
        for (int j = 0; j < 8; j++) { a[j] = new double[8]; for (int k = 0; k < 8; k++) a[j][k] = 0; }
        // learning states S1-S4 (0..3): sticky, can move among learning states, occasionally to suspect S5/distract S6/away S7
        for (int j = 0; j < 4; j++)
        {
            a[j][j] = 0.80;
            for (int k = 0; k < 4; k++) if (k != j) a[j][k] = 0.10 / 3.0;
            a[j][4] = 0.05; a[j][5] = 0.02; a[j][6] = 0.02; a[j][7] = 0.01;
        }
        // S5 suspect
        a[4][0] = 0.06; a[4][1] = 0.08; a[4][2] = 0.04; a[4][3] = 0.04; a[4][4] = 0.55; a[4][5] = 0.15; a[4][6] = 0.05; a[4][7] = 0.03;
        // S6 sustained non-learning
        a[5][0] = 0.03; a[5][1] = 0.03; a[5][2] = 0.01; a[5][3] = 0.02; a[5][4] = 0.07; a[5][5] = 0.80; a[5][6] = 0.02; a[5][7] = 0.02;
        // S7 away
        a[6][0] = 0.02; a[6][1] = 0.01; a[6][2] = 0.02; a[6][3] = 0.01; a[6][4] = 0.04; a[6][5] = 0.01; a[6][6] = 0.88; a[6][7] = 0.01;
        // S8 unknown
        a[7][0] = 0.08; a[7][1] = 0.08; a[7][2] = 0.05; a[7][3] = 0.05; a[7][4] = 0.10; a[7][5] = 0.04; a[7][6] = 0.05; a[7][7] = 0.55;
        // normalize rows defensively
        for (int j = 0; j < 8; j++)
        {
            double s = 0; for (int k = 0; k < 8; k++) s += a[j][k];
            if (s > 0) for (int k = 0; k < 8; k++) a[j][k] /= s;
        }
        return a;
    }

    // ------------------------------------------------------------------ main tick
    public Dictionary<string, object> Tick(BehaviorInput obs)
    {
        // ---- input activity heuristics (no key contents; idle + cursor only) ----
        double mdx = 0, mdy = 0;
        if (mouseX >= 0 && obs.MouseX >= 0) { mdx = obs.MouseX - mouseX; mdy = obs.MouseY - mouseY; }
        mouseX = obs.MouseX; mouseY = obs.MouseY;
        double mouseMove = Norm(Math.Sqrt(mdx * mdx + mdy * mdy), 70);
        bool inputFresh = obs.IdleSeconds <= 1 && (!lastInput || lastIdle > 1 || obs.IdleSeconds == 0);
        // If input is fresh but cursor moved, attribute to mouse; otherwise attribute to keyboard-ish activity.
        double kAct = inputFresh ? (mouseMove > 0.05 ? 0.25 : 1.0) : 0.0;
        double mAct = mouseMove;
        bool anyInput = inputFresh || mouseMove > 0.03;
        if (obs.IdleSeconds > 8) { kAct = 0; mAct = 0; anyInput = false; }
        lastIdle = obs.IdleSeconds; lastInput = inputFresh;

        VisionSignal v = obs.Vision;
        bool hasVision = v != null;
        if (hasVision)
        {
            visionMissTicks = 0;
            if (v.sitting) awayStreak = 0; else awayStreak++;
            bool phoneFocus = !v.sitting ? false : (v.phoneFocused || (v.phoneVisible && !v.headForward));
            if (phoneFocus) phoneFocusStreak++; else phoneFocusStreak = 0;
            if (v.phoneVisible) phoneVisibleStreak++; else phoneVisibleStreak = 0;
        }
        else
        {
            // 容忍单帧丢失（文件写入/采集抖动），连续 3 次无新鲜视觉才清空摄像头连续计数；
            // 暂停仍要求 visionFresh，因此短暂丢帧不会导致误暂停。
            visionMissTicks++;
            if (visionMissTicks >= 3)
            {
                awayStreak = 0; phoneFocusStreak = 0; phoneVisibleStreak = 0;
            }
        }
        if (obs.StudyContext) contextStreak++; else contextStreak = 0;

        Sample smp = new Sample();
        smp.A = obs.StudyContext ? 1 : 0;
        smp.K = kAct; smp.M = mAct;
        smp.vision = hasVision;
        smp.H = hasVision ? (v.headForward ? 1 : 0) : 0.75;
        smp.P = hasVision ? (phoneFocusStreak > 0 ? 1 : 0) : 0;
        smp.B = hasVision ? (v.sitting ? 1 : 0) : 1;
        smp.F = hasVision ? ((v.handsActive || anyInput) ? 1 : 0) : (anyInput ? 1 : 0);
        samples.Add(smp);
        if (samples.Count > 120) samples.RemoveAt(0);

        // ---- window features ----
        bool hv5, hv30, hv120;
        double A5 = Avg(samples, 5, x => x.A, out hv5), A30 = Avg(samples, 30, x => x.A, out hv30), A120 = Avg(samples, 120, x => x.A, out hv120);
        bool dummy;
        double K5 = Avg(samples, 5, x => x.K, out dummy), K30 = Avg(samples, 30, x => x.K, out dummy), K120 = Avg(samples, 120, x => x.K, out dummy);
        double M5 = Avg(samples, 5, x => x.M, out dummy), M30 = Avg(samples, 30, x => x.M, out dummy), M120 = Avg(samples, 120, x => x.M, out dummy);
        // vision averages: only valid if there are vision samples in window; filter samples with vision
        List<Sample> vs5 = samples.Skip(Math.Max(0, samples.Count - 5)).Where(x => x.vision).ToList();
        List<Sample> vs30 = samples.Skip(Math.Max(0, samples.Count - 30)).Where(x => x.vision).ToList();
        List<Sample> vs120 = samples.Skip(Math.Max(0, samples.Count - 120)).Where(x => x.vision).ToList();
        bool visionFresh = hasVision && vs30.Count > 0;
        bool hvW; double H30 = Avg(vs30, 30, x => x.H, out hvW), P30 = Avg(vs30, 30, x => x.P, out hvW), B30 = Avg(vs30, 30, x => x.B, out hvW), F30 = Avg(vs30, 30, x => x.F, out hvW);
        double H5 = Avg(vs5, 5, x => x.H, out hvW), P5 = Avg(vs5, 5, x => x.P, out hvW), B5 = Avg(vs5, 5, x => x.B, out hvW), F5 = Avg(vs5, 5, x => x.F, out hvW);
        double H120 = Avg(vs120, 120, x => x.H, out hvW), P120 = Avg(vs120, 120, x => x.P, out hvW), B120 = Avg(vs120, 120, x => x.B, out hvW), F120 = Avg(vs120, 120, x => x.F, out hvW);
        double activ30 = K30 + M30;
        double D = Math.Min(1.0, (contextStreak + (obs.StudyContext && obs.IdleSeconds > 0 ? obs.IdleSeconds : 0)) / 120.0);

        // ---- rule classifier scores ----
        double[] sc = new double[8];
        for (int i = 0; i < 8; i++) sc[i] = 0.01;
        string category = obs.Category ?? "other";
        bool allowed = obs.StudyContext;
        string reason = "";
        if (!allowed)
        {
            bool ent = category == "entertainment";
            sc[5] = ent ? 0.86 : 0.55; // S6
            sc[7] = ent ? 0.05 : 0.22; // S8
            sc[1] = 0.05; sc[0] = 0.01; sc[3] = 0.01;
            reason = ent ? "前台为娱乐/游戏" : "前台不是已启用的学习场景";
        }
        else if (visionFresh && awayStreak > 0)
        {
            sc[6] = 0.80 + Math.Min(0.12, awayStreak * 0.01); // S7 away
            sc[4] = 0.06; sc[5] = 0.03; sc[7] = 0.05;
            reason = "视觉信号显示离开学习区域";
        }
        else if (visionFresh && phoneFocusStreak > 0)
        {
            double hf = phoneFocusStreak;
            double baseSus = 0.42 + Math.Min(0.38, hf / 90.0 * 0.38);
            sc[4] = baseSus; // S5 suspect
            sc[5] = hf >= 30 ? 0.10 + Math.Min(0.25, (hf - 30) / 90.0 * 0.25) : 0.05; // S6 grows if persistent
            sc[0] = category == "wps" || category == "studymoon" ? 0.10 : 0.04;
            sc[1] = category == "pdf" || category == "chatgpt" || category == "web_study" ? 0.10 : 0.04;
            sc[3] = 0.03; sc[2] = 0.03;
            reason = "检测到持续关注手机（" + phoneFocusStreak + " 秒）";
        }
        else if (visionFresh && (B5 < 0.5 || B30 < 0.4))
        {
            sc[6] = 0.72; sc[4] = 0.10; sc[7] = 0.08;
            reason = "视觉信号显示在座概率低";
        }
        else if (visionFresh)
        {
            bool paperMode = category == "wps" || category == "studymoon";
            double focus = H5;
            double hands = F5;
            bool headDown = focus < 0.5;
            if (!headDown)
            {
                if (activ30 > 0.12)
                {
                    if (paperMode) { sc[0] = 0.72; sc[3] = 0.10; sc[1] = 0.06; sc[2] = 0.03; reason = "在座、面向学习区且有键鼠操作"; }
                    else { sc[1] = 0.68; sc[3] = 0.10; sc[0] = 0.06; sc[2] = 0.04; reason = "在座、阅读 PDF/学习页面"; }
                }
                else
                {
                    sc[1] = paperMode ? 0.42 : 0.66;
                    sc[0] = paperMode && obs.IdleSeconds < observeSec ? 0.30 : 0.10;
                    sc[3] = 0.15; sc[4] = 0.06; sc[7] = 0.03;
                    reason = "在座、面向屏幕，无键鼠操作（思考/阅读）";
                }
            }
            else
            {
                // 低头 ≠ 分心：优先按纸笔学习处理；没有手部/输入运动且持续时间很长时才增加 S5 权重
                if (hands > 0.08 || activ30 > 0.06 || obs.IdleSeconds < remindSec)
                {
                    sc[2] = 0.64; sc[1] = 0.12; sc[0] = 0.08; sc[4] = 0.08; sc[3] = 0.04;
                    reason = "低头且手部/输入活跃，按纸笔学习计时";
                }
                else
                {
                    sc[2] = 0.38; sc[4] = 0.34; sc[1] = 0.12; sc[0] = 0.06; sc[7] = 0.06;
                    reason = "长时间低头且无明显手部动作，保留纸笔学习权重并进入待确认";
                }
            }
        }
        else
        {
            // No vision signal: V9.4-compatible degradation using window + idle only.
            int idle = obs.IdleSeconds;
            if (category == "pdf" || category == "web_study")
            {
                if (idle < observeSec) { sc[1] = 0.68; sc[3] = 0.12; sc[0] = 0.05; reason = category == "web_study" ? "学习网页 / 在线课程且有键鼠活动" : "PDF 阅读且有键鼠活动"; }
                else if (idle < remindSec) { sc[1] = 0.48; sc[4] = 0.30; sc[3] = 0.10; reason = category == "web_study" ? "学习网页长时间未操作（可能阅读思考）" : "PDF 阅读，长时间未操作（可能是阅读思考）"; }
                else if (idle < pauseSec) { sc[4] = 0.44; sc[1] = 0.34; sc[7] = 0.10; reason = "学习页面长时间无操作，保持观察"; }
                else { sc[4] = 0.58; sc[1] = 0.18; sc[7] = 0.12; reason = "学习页面长时间无操作，等待确认或补记"; }
            }
            else if (category == "chatgpt")
            {
                if (idle < observeSec) { sc[3] = 0.48; sc[1] = 0.28; sc[0] = 0.12; reason = "学习问答辅助操作"; }
                else { sc[4] = 0.40; sc[1] = 0.30; sc[7] = 0.14; reason = "学习问答页面长时间未操作"; }
            }
            else
            {
                if (idle < observeSec) { sc[0] = 0.60; sc[3] = 0.14; sc[1] = 0.10; reason = "WPS / StudyMoon 前台且键鼠活跃"; }
                else if (idle < remindSec) { sc[1] = 0.42; sc[4] = 0.20; sc[0] = 0.16; sc[3] = 0.08; reason = "学习窗口在前台但暂无输入（可能思考）"; }
                else if (idle < pauseSec) { sc[4] = 0.46; sc[1] = 0.30; sc[7] = 0.10; sc[0] = 0.05; reason = "长时间无输入，桌宠已轻提示"; }
                else { sc[4] = 0.58; sc[7] = 0.16; sc[1] = 0.12; sc[0] = 0.04; reason = "长时间无输入，暂停计时并等待确认"; }
            }
        }
        double[] raw = SoftmaxLike(sc);
        int rawIdx = ArgMax(raw);

        // ---- HMM forward filtering ----
        if (!initialized) { for (int k = 0; k < 8; k++) smooth[k] = raw[k]; initialized = true; }
        else
        {
            double[] pred = new double[8];
            for (int k = 0; k < 8; k++)
            {
                double s = 0;
                for (int j = 0; j < 8; j++) s += smooth[j] * A[j][k];
                pred[k] = s;
            }
            double[] post = new double[8]; double z = 0;
            for (int k = 0; k < 8; k++)
            {
                double lik = Math.Max(0.02, Math.Min(0.98, raw[k]));
                post[k] = pred[k] * lik; z += post[k];
            }
            if (z <= 1e-12) { for (int k = 0; k < 8; k++) smooth[k] = raw[k]; }
            else for (int k = 0; k < 8; k++) smooth[k] = post[k] / z;
        }
        lastRaw = raw;
        int bestIdx = ArgMax(smooth);
        string code = Codes[bestIdx];
        if (code != currentCode) { currentCode = code; currentSince = DateTime.Now; }

        // ---- calibrated confidence via M6 feedback (logit shrinkage for M4) ----
        double rawConf = smooth[bestIdx];
        Dictionary<string, object> fb = ModelFusion.LoadFeedback(store);
        Dictionary<string, object> cal = ModelFusion.CalibrateOne("M4", rawConf, fb);
        double conf = GetDbl(cal, "pHat", rawConf);

        // ---- timing policy ----
        string action = "count", actionLabel = "计时";
        bool grace = IsGraceActive;
        bool visionPause = false; bool suspectPending = false;
        if (!allowed)
        {
            action = "observe"; actionLabel = "由前台场景规则处理";
        }
        else if (grace)
        {
            action = "count"; actionLabel = "计时（已按你的纠正临时保持）";
        }
        else if (visionFresh && awayStreak >= awayPauseSec && (bestIdx == 6 || rawIdx == 6 || B5 < 0.35))
        {
            action = "pause"; actionLabel = "暂停计时（离开座位）"; visionPause = true; reason = "已离开座位 " + awayStreak + " 秒，暂停计时并等待你确认";
            code = "S7";
        }
        else if (visionFresh && phoneFocusStreak >= phoneRemindSec)
        {
            action = "pause"; actionLabel = "暂停待确认（持续关注手机）"; visionPause = true; suspectPending = true;
            code = phoneFocusStreak >= phoneRemindSec + distractPauseSec ? "S6" : "S5";
            reason = "已持续关注手机 " + phoneFocusStreak + " 秒，暂停计时并等待你确认";
        }
        else if (!visionFresh)
        {
            // Without fresh vision signals, all pauses stay under the V9.4 foreground/idle rules.
            action = "observe"; actionLabel = "由空闲分级与前台规则处理";
        }
        else if (phoneFocusStreak > 0)
        {
            // brief phone glance / calculator use -> tolerate, keep timing
            action = "count"; actionLabel = "计时（短暂看手机，宽容处理）";
            if (bestIdx == 4 || bestIdx == 5) code = "S5";
        }
        else if (bestIdx == 4 || bestIdx == 5)
        {
            action = "pending"; actionLabel = "暂存待确认（暂不扣时）";
        }
        else if (bestIdx == 6)
        {
            action = "count"; actionLabel = "计时（刚离开，待持续确认）";
        }
        else if (bestIdx == 7)
        {
            action = "count"; actionLabel = "计时（视觉不确定，继续观察）";
        }
        else
        {
            action = "count"; actionLabel = "计时";
        }
        if (code != currentCode) { currentCode = code; currentSince = DateTime.Now; }
        lastConfidence = conf;

        // ---- build output map ----
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["code"] = code; res["label"] = LabelFor(code);
        res["confidence"] = Math.Round(conf, 4); res["rawConfidence"] = Math.Round(rawConf, 4);
        res["calibrated"] = cal["calibrated"];
        res["rawCode"] = Codes[rawIdx]; res["rawLabel"] = LabelFor(Codes[rawIdx]);
        res["action"] = action; res["actionLabel"] = actionLabel; res["policy"] = TimingPolicyFor(code);
        res["reason"] = reason;
        res["sinceSeconds"] = (int)Math.Max(0, (DateTime.Now - currentSince).TotalSeconds);
        res["visionUsed"] = visionFresh; res["visionFresh"] = visionFresh; res["visionMode"] = visionInput ? "接口开启" : "接口关闭（仅窗口与键鼠）";
        res["grace"] = grace; res["visionPause"] = visionPause; res["suspectPending"] = suspectPending; res["promptKind"] = visionPause ? (code == "S7" ? "away" : "phone") : "";
        res["signals"] = SignalText(obs, hasVision, visionFresh);
        res["streaks"] = StreakMap();
        res["features"] = FeatureMap(A30, K30, M30, H30, P30, B30, F30, D, hv30, visionFresh);
        res["windows"] = WindowsMap(A5, K5, M5, H5, P5, B5, F5, A30, K30, M30, H30, P30, B30, F30, A120, K120, M120, H120, P120, B120, F120, visionFresh, vs5.Count > 0, vs30.Count > 0, vs120.Count > 0);
        Dictionary<string, object> probs = new Dictionary<string, object>();
        Dictionary<string, object> rawProbs = new Dictionary<string, object>();
        for (int i = 0; i < 8; i++) { probs[Codes[i]] = Math.Round(smooth[i], 4); rawProbs[Codes[i]] = Math.Round(raw[i], 4); }
        res["probs"] = probs; res["rawProbs"] = rawProbs;
        res["timingTable"] = TimingTable();
        res["calibration"] = CalibrationMap();
        Dictionary<string, object> mcal = new Dictionary<string, object>();
        mcal["pHat"] = cal["pHat"]; mcal["delta"] = cal["delta"]; mcal["shrink"] = cal["shrink"]; mcal["feedback"] = cal["feedback"];
        res["m4Calibration"] = mcal;
        return res;
    }

    static int ArgMax(double[] p)
    {
        int best = 0;
        for (int i = 1; i < p.Length; i++) if (p[i] > p[best]) best = i;
        return best;
    }

    public static string LabelFor(string code)
    {
        int i = Array.IndexOf(Codes, code); return i >= 0 ? Labels[i] : "无法判断";
    }
    public static string TimingPolicyFor(string code)
    {
        int i = Array.IndexOf(Codes, code); return i >= 0 ? TimingPolicy[i] : "";
    }

    Dictionary<string, object> StreakMap()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["phoneFocus"] = (long)phoneFocusStreak; m["phoneVisible"] = (long)phoneVisibleStreak;
        m["away"] = (long)awayStreak; m["context"] = (long)contextStreak;
        m["phoneRemindSec"] = (long)phoneRemindSec; m["awayPauseSec"] = (long)awayPauseSec; m["distractPauseSec"] = (long)distractPauseSec;
        return m;
    }

    static string SignalText(BehaviorInput obs, bool hasVision, bool visionFresh)
    {
        List<string> s = new List<string>();
        s.Add(obs.StudyContext ? "窗口:学习场景" : "窗口:非学习/未启用");
        s.Add(obs.IdleSeconds <= 2 ? "键鼠:活跃" : ("键鼠:空闲" + obs.IdleSeconds + "s"));
        if (!hasVision) s.Add("视觉:未提供（降级为窗口+键鼠）");
        else if (!visionFresh) s.Add("视觉:信号过旧（降级）");
        else s.Add("视觉:在座/姿态/手机（本地信号）");
        return string.Join(" · ", s.ToArray());
    }

    static Dictionary<string, object> FeatureMap(double A, double K, double M, double H, double P, double B, double F, double D, bool visionInWindow, bool visionFresh)
    {
        Dictionary<string, object> f = new Dictionary<string, object>();
        f["A"] = Math.Round(A, 3); f["K"] = Math.Round(K, 3); f["M"] = Math.Round(M, 3);
        if (visionFresh) { f["H"] = Math.Round(H, 3); f["P"] = Math.Round(P, 3); f["B"] = Math.Round(B, 3); f["F"] = Math.Round(F, 3); }
        else { f["H"] = null; f["P"] = null; f["B"] = null; f["F"] = null; }
        f["D"] = Math.Round(D, 3);
        f["visionInWindow"] = visionInWindow; f["visionFresh"] = visionFresh;
        return f;
    }

    static Dictionary<string, object> Win(double A, double K, double M, double H, double P, double B, double F, bool hasVision)
    {
        Dictionary<string, object> w = new Dictionary<string, object>();
        w["A"] = Math.Round(A, 3); w["K"] = Math.Round(K, 3); w["M"] = Math.Round(M, 3); w["activity"] = Math.Round(K + M, 3);
        if (hasVision) { w["H"] = Math.Round(H, 3); w["P"] = Math.Round(P, 3); w["B"] = Math.Round(B, 3); w["F"] = Math.Round(F, 3); }
        return w;
    }

    static Dictionary<string, object> WindowsMap(double A5, double K5, double M5, double H5, double P5, double B5, double F5,
        double A30, double K30, double M30, double H30, double P30, double B30, double F30,
        double A120, double K120, double M120, double H120, double P120, double B120, double F120,
        bool visionFresh, bool hv5, bool hv30, bool hv120)
    {
        Dictionary<string, object> w = new Dictionary<string, object>();
        w["5s"] = Win(A5, K5, M5, H5, P5, B5, F5, hv5);
        w["30s"] = Win(A30, K30, M30, H30, P30, B30, F30, hv30);
        w["120s"] = Win(A120, K120, M120, H120, P120, B120, F120, hv120);
        return w;
    }

    static List<object> TimingTable()
    {
        List<object> t = new List<object>();
        for (int i = 0; i < 8; i++)
        {
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["code"] = Codes[i]; r["label"] = Labels[i]; r["policy"] = TimingPolicy[i]; t.Add(r);
        }
        return t;
    }

    // ------------------------------------------------------------------ summary for model center
    public Dictionary<string, object> Info()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["name"] = "M4 学习行为模型";
        m["engine"] = "规则分类 + 3 尺度特征(5/30/120s) + HMM 前向平滑";
        m["visionInput"] = visionInput;
        m["thresholds"] = new Dictionary<string, object>();
        Dictionary<string, object> th = new Dictionary<string, object>();
        th["phoneRemindSec"] = phoneRemindSec; th["awayPauseSec"] = awayPauseSec; th["distractPauseSec"] = distractPauseSec;
        m["thresholds"] = th;
        m["calibration"] = CalibrationMap();
        m["m4Calibration"] = ModelFusion.CalibrateOne("M4", 0.8, ModelFusion.LoadFeedback(store));
        m["camera"] = "未内置摄像头采集；视觉信号通过本机 vision_signal.json 接口提供（默认关闭）";
        return m;
    }
}

/// <summary>Observation passed from StudyDetector to BehaviorModel each tick.</summary>
class BehaviorInput
{
    public string Category = "";
    public string App = "";
    public bool StudyContext = false;
    public int IdleSeconds = 0;
    public double MouseX = -1, MouseY = -1;
    public VisionSignal Vision = null;
}