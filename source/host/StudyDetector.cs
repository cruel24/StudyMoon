using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

/// <summary>
/// V9.4/V10 study detector: watches the foreground app + last input time and classifies learning
/// contexts (StudyMoon / WPS / PDF / ChatGPT). Implements tiered idle handling:
/// observe (60s) -> pet reminder (180s) -> pause + makeup (300s). Entertainment and lock/sleep pause.
/// Only process names/titles are inspected locally; nothing is sent anywhere.
/// </summary>
class StudyDetector
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X; public int Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT lpPoint);

    readonly StudyStore store;
    readonly StudyClock clock;
    readonly int ownPid = Process.GetCurrentProcess().Id;
    readonly BrowserUrlCache urlCache = new BrowserUrlCache();
    public readonly BehaviorModel Behavior;
    public Dictionary<string, object> LastBehavior = null;
    public bool ManualBehaviorPause = false;
    public string ManualPauseReason = "";
    string behaviorPromptKey = "";

    public static bool DebugMode { get { return Environment.GetEnvironmentVariable("STUDYMOON_DEBUG") == "1"; } }

    public bool Suspended = false;
    public bool SessionLocked = false;
    public string State = "idle";
    public string Category = "";
    public string AppName = "";
    public string AppLabel = "";
    public int IdleSeconds = 0;
    public string LastActiveCategory = "";
    public string LastHintKey = "";

    Dictionary<string, object> cfg = new Dictionary<string, object>();
    DateTime cfgAt = DateTime.MinValue;
    string lastEmitted = "";
    bool reminded180 = false, reminded300 = false;
    bool firstTick = true;
    string lastPet = "";

    public StudyDetector(StudyStore store, StudyClock clock)
    {
        this.store = store;
        this.clock = clock;
        this.Behavior = new BehaviorModel(store);
    }

    static bool B(Dictionary<string, object> d, string k, bool def)
    {
        if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
        object v = d[k];
        if (v is bool) return (bool)v;
        string s = Convert.ToString(v).ToLowerInvariant();
        if (s == "true" || s == "1" || s == "yes") return true;
        if (s == "false" || s == "0" || s == "no") return false;
        return def;
    }

    static int I(Dictionary<string, object> d, string k, int def, int min, int max)
    {
        if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
        int n;
        if (int.TryParse(Convert.ToString(d[k], CultureInfo.InvariantCulture), out n)) return Math.Max(min, Math.Min(max, n));
        return def;
    }

    Dictionary<string, object> Cfg()
    {
        if ((DateTime.Now - cfgAt).TotalMilliseconds > 1500)
        {
            Dictionary<string, object> s = store.LoadSettings();
            Dictionary<string, object> sd = MiniJson.Obj(s != null && s.ContainsKey("studyDetect") ? s["studyDetect"] : null);
            cfg = sd ?? new Dictionary<string, object>();
            cfgAt = DateTime.Now;
        }
        return cfg;
    }

    public static int GetIdleSeconds(string root = null)
    {
        // 调试验收钩子：仅在 STUDYMOON_DEBUG=1 的调试实例下读取 debug_idle.txt 模拟空闲秒数，正式运行完全忽略。
        if (Environment.GetEnvironmentVariable("STUDYMOON_DEBUG") == "1")
        {
            try
            {
                string fp = !string.IsNullOrEmpty(root) ? Path.Combine(root, "debug_idle.txt") : "";
                if (string.IsNullOrEmpty(fp) || !File.Exists(fp))
                    fp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StudyMoonV9", "debug_idle.txt");
                if (File.Exists(fp))
                {
                    int forced;
                    if (int.TryParse(File.ReadAllText(fp).Trim(), out forced)) return Math.Max(0, forced);
                }
            }
            catch { }
        }
        LASTINPUTINFO li = new LASTINPUTINFO();
        li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
        if (!GetLastInputInfo(ref li)) return 0;
        uint idle = unchecked((uint)Environment.TickCount - li.dwTime);
        return (int)(idle / 1000);
    }

    string LoadDebugForeground()
    {
        if (!DebugMode || store == null || string.IsNullOrEmpty(store.Root)) return null;
        try
        {
            string fp = Path.Combine(store.Root, "debug_foreground.txt");
            if (!File.Exists(fp)) return null;
            string[] lines = File.ReadAllLines(fp, Encoding.UTF8);
            foreach (string line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line)) return line.Trim();
            }
        }
        catch { }
        return null;
    }

    /// <summary>兼容旧调用的分类入口；完整识别结果请使用 StudyClassifier.Classify(ctx, cfg)。</summary>
    public static string Classify(string procName, string title, bool own, Dictionary<string, object> cfg, out string appName)
    {
        StudyDecision d = StudyClassifier.Classify(new StudyContext { Process = procName ?? "", Title = title ?? "", Own = own }, cfg);
        appName = d.AppName;
        return d.Category;
    }

    void Emit(string evt, Dictionary<string, object> payload)
    {
        try
        {
            if (App.MainWin != null && App.MainWin.IsHandleCreated)
                App.MainWin.BeginInvoke((MethodInvoker)delegate { App.MainWin.PostEvent(evt, payload); });
        }
        catch { }
    }

    void UpdatePet(string petState)
    {
        if (petState == lastPet) return;
        lastPet = petState;
        try { App.SetPetState(petState); } catch { }
    }

    public void ResetPet() { lastPet = ""; }
    public string MappedPetState()
    {
        if (State == "locked" || State == "suspended" || State == "confirm") return "sleep";
        if (State == "remind") return "remind";
        if (State == "paused-entertainment" || State == "paused-other" || State == "paused-chat" || State == "paused-browse" || State == "paused-work" || State == "paused-web-disabled" || State == "disabled" || State == "paused-chatgpt-disabled") return "idle";
        return "study";
    }

    static string FmtSpan(int sec)
    {
        if (sec >= 60 && sec % 60 == 0) return (sec / 60) + " 分钟";
        if (sec >= 60) return (sec / 60) + " 分 " + (sec % 60) + " 秒";
        return sec + " 秒";
    }

    public void Tick()
    {
        if (store == null || clock == null) return;
        Dictionary<string, object> c = Cfg();
        Behavior.Configure(c);
        bool enabled = B(c, "enabled", true);
        int idle = GetIdleSeconds(store.Root);
        IdleSeconds = idle;
        int idleObserve = I(c, "idleObserve", 60, 5, 3600);
        int idleRemind = I(c, "idleRemind", 180, 10, 7200);
        int idlePause = I(c, "idlePause", 300, 15, 14400);
        if (idleRemind < idleObserve) idleRemind = idleObserve;
        if (idlePause < idleRemind) idlePause = idleRemind + 5;

        if (!enabled)
        {
            SetState("disabled", "", "", idle, c);
            return;
        }
        if (Suspended)
        {
            SetState("suspended", "", "", idle, c);
            return;
        }
        if (SessionLocked)
        {
            SetState("locked", "", "锁屏", idle, c);
            return;
        }

        // V11.2：采集进程 / 窗口标题 / 浏览器地址栏（后台缓存）四维上下文，再交给 StudyClassifier 统一判定
        StudyContext ctx = new StudyContext();
        IntPtr h = IntPtr.Zero;
        string debugFg = LoadDebugForeground();
        if (debugFg != null)
        {
            string[] parts = debugFg.Split(new char[] { '|' }, 3);
            ctx.Process = parts.Length > 0 ? parts[0].Trim() : "";
            ctx.Title = parts.Length > 1 ? parts[1].Trim() : "";
            ctx.Url = parts.Length > 2 ? parts[2].Trim() : "";
            string dp = ctx.Process.ToLowerInvariant();
            if (dp.EndsWith(".exe")) dp = dp.Substring(0, dp.Length - 4);
            ctx.Own = dp.StartsWith("studymoon");
        }
        else
        {
            string procName = ""; string title = "";
            h = GetForegroundWindow();
            uint pid = 0;
            if (h != IntPtr.Zero)
            {
                GetWindowThreadProcessId(h, out pid);
                StringBuilder sb = new StringBuilder(512);
                GetWindowText(h, sb, 512);
                title = sb.ToString();
                try { using (Process pr = Process.GetProcessById((int)pid)) procName = pr.ProcessName; } catch { procName = ""; }
                ctx.WindowClass = BrowserUrlReader.WindowClass(h);
            }
            if (procName == "LockApp" || procName == "LogonUI")
            {
                urlCache.Reset();
                SetState("locked", "", procName, idle, c);
                return;
            }
            ctx.Process = procName; ctx.Title = title; ctx.Own = pid == (uint)ownPid;
            if (StudyClassifier.IsBrowserProcess(procName))
                ctx.Url = urlCache.Get(h, procName, title);
            else
                urlCache.Reset();
        }

        StudyDecision d = StudyClassifier.Classify(ctx, c);
        string cat = d.Category;
        string appName = d.AppName;
        if (cat == "locked")
        {
            SetState("locked", "locked", appName, idle, c, d, ctx);
            return;
        }

        bool allowed = false;
        if (cat == "studymoon") allowed = B(c, "studymoon", true);
        else if (cat == "wps") allowed = B(c, "wps", true);
        else if (cat == "pdf") allowed = B(c, "pdf", true);
        else if (cat == "chatgpt") allowed = B(c, "aiChat", B(c, "chatgpt", true));
        else if (cat == "web_study") allowed = B(c, "webStudy", true);

        if (!allowed || !StudyClassifier.IsKnownStudyCategory(cat))
        {
            reminded180 = false; reminded300 = false;
            string st = "paused-other";
            if (cat == "chat") st = "paused-chat";
            else if (cat == "browse") st = "paused-browse";
            else if (cat == "work") st = "paused-work";
            else if (cat == "entertainment") st = B(c, "entertainmentPause", true) ? "paused-entertainment" : "paused-other";
            else if (cat == "chatgpt") st = "paused-chatgpt-disabled";
            else if (cat == "web_study") st = "paused-web-disabled";
            if (cat == "chat" || cat == "browse" || cat == "work" || cat == "entertainment" || cat == "other")
            {
                if (idle < idleObserve) clock.RecordContext(cat, 1);
            }
            SetState(st, cat, appName.Length > 0 ? appName : "桌面", idle, c, d, ctx);
            return;
        }

        // ---- V10.1 M4: behavior features + rules + HMM smoothing ----
        VisionSignal vision = Behavior.LoadVisionSignal(DebugMode);
        double mx = -1, my = -1;
        try { POINT pt; if (GetCursorPos(out pt)) { mx = pt.X; my = pt.Y; } } catch { }
        BehaviorInput bi = new BehaviorInput();
        bi.Category = cat; bi.App = appName; bi.StudyContext = true; bi.IdleSeconds = idle;
        bi.MouseX = mx; bi.MouseY = my; bi.Vision = vision;
        LastBehavior = Behavior.Tick(bi);

        if (ManualBehaviorPause)
        {
            reminded180 = false; reminded300 = false;
            UpdatePet("sleep");
            SetState("confirm", cat, appName, idle, c, d, ctx);
            return;
        }
        bool bFresh = LastBehavior.ContainsKey("visionFresh") && LastBehavior["visionFresh"] is bool && (bool)LastBehavior["visionFresh"];
        string bAction = Convert.ToString(LastBehavior["action"]);
        string bCode = Convert.ToString(LastBehavior["code"]);
        string bPromptKind = Convert.ToString(LastBehavior["promptKind"]);
        if (bFresh && bAction == "pause" && bPromptKind.Length > 0)
        {
            string key = "behavior|" + bPromptKind + "|" + bCode;
            if (behaviorPromptKey != key)
            {
                behaviorPromptKey = key;
                string msg = bPromptKind == "away"
                    ? "检测到你可能离开座位已超过阈值，学习计时已暂停。若只是去拿东西/短暂离开，可点「继续学习」。"
                    : "检测到你持续关注手机，学习计时已暂停。若是在用计算器或查资料，可点「继续学习」。";
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["kind"] = "behavior-paused"; payload["state"] = "confirm"; payload["category"] = cat;
                payload["categoryLabel"] = StudyStats.CategoryLabel(cat); payload["idleSeconds"] = idle;
                payload["promptKind"] = bPromptKind; payload["code"] = bCode;
                payload["codeLabel"] = Convert.ToString(LastBehavior["label"]);
                payload["confidence"] = LastBehavior["confidence"];
                payload["reason"] = Convert.ToString(LastBehavior["reason"]);
                payload["actionLabel"] = Convert.ToString(LastBehavior["actionLabel"]);
                payload["behavior"] = LastBehavior;
                payload["message"] = msg; payload["makeupCategory"] = cat; payload["makeupDefaultSeconds"] = 300L;
                Emit("studyRemind", payload);
                LastHintKey = "behavior-" + DateTime.Now.ToString("HHmmss");
                if (B(c, "petHints", true)) TrayTip(bPromptKind == "away" ? "你还在座位上吗？" : "还在学习吗？", msg, ToolTipIcon.Info);
            }
            reminded180 = false; reminded300 = false;
            UpdatePet("sleep");
            SetState("confirm", cat, appName, idle, c, d, ctx);
            return;
        }
        behaviorPromptKey = "";
        if (bFresh && bAction == "pending")
        {
            // S5 疑似分心：暂存待确认，暂不扣时也不计入学习时间
            UpdatePet("study");
            SetState("observing", cat, appName, idle, c, d, ctx);
            return;
        }
        if (bFresh && bAction == "count")
        {
            // 视觉确认在座且处于学习状态（含纸笔低头写题/短暂看手机宽容/纠正后 grace）：
            // 不按纯键鼠空闲误暂停，按 M4 判定正常计时。
            reminded180 = false; reminded300 = false;
            clock.Record(cat, 1);
            LastActiveCategory = cat;
            UpdatePet("study");
            SetState(idle >= idleObserve ? "observing" : "active", cat, appName, idle, c, d, ctx);
            return;
        }

        // Allowed learning context. Apply tiered idle policy.
        if (idle < idleObserve)
        {
            reminded180 = false; reminded300 = false;
        }
        string state;
        if (idle >= idlePause)
        {
            state = "confirm"; // paused, waiting for user confirmation / makeup
            if (!reminded300)
            {
                reminded300 = true;
                string msg = "已连续 " + FmtSpan(idlePause) + "无操作，学习计时已暂停。如果是阅读思考，可补记阅读时间。";
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["kind"] = "idle-paused"; payload["state"] = state; payload["category"] = cat;
                payload["categoryLabel"] = StudyStats.CategoryLabel(cat); payload["idleSeconds"] = idle;
                payload["message"] = msg; payload["makeupCategory"] = cat;
                payload["makeupDefaultSeconds"] = 300L;
                Emit("studyRemind", payload);
                LastHintKey = "paused-" + DateTime.Now.ToString("HHmmss");
                if (B(c, "petHints", true)) TrayTip("学习计时已暂停", msg, ToolTipIcon.Info);
            }
            UpdatePet("sleep");
            SetState(state, cat, appName, idle, c, d, ctx);
            return;
        }
        if (idle >= idleRemind)
        {
            state = "remind";
            if (!reminded180)
            {
                reminded180 = true;
                string msg = "已经 " + FmtSpan(idleRemind) + "没有操作了，还在学习吗？动一下鼠标或键盘即可继续计时。";
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["kind"] = "idle-remind"; payload["state"] = state; payload["category"] = cat;
                payload["categoryLabel"] = StudyStats.CategoryLabel(cat); payload["idleSeconds"] = idle;
                payload["message"] = msg; payload["makeupSeconds"] = 0L;
                Emit("studyRemind", payload);
                LastHintKey = "remind-" + DateTime.Now.ToString("HHmmss");
                if (B(c, "petHints", true)) TrayTip("还在学习吗？", msg, ToolTipIcon.Info);
            }
            UpdatePet("remind");
        }
        else if (idle >= idleObserve)
        {
            state = "observing";
            UpdatePet("study");
        }
        else
        {
            state = "active";
            UpdatePet("study");
        }
        clock.Record(cat, 1);
        LastActiveCategory = cat;
        reminded300 = false;
        SetState(state, cat, appName, idle, c, d, ctx);
    }

    static void TrayTip(string title, string text, ToolTipIcon icon)
    {
        try { if (App.Tray != null && App.Tray.Visible) App.Tray.ShowBalloonTip(3000, title, text, icon); } catch { }
    }

    void SetState(string state, string cat, string app, int idle, Dictionary<string, object> c, StudyDecision d = null, StudyContext ctx = null)
    {
        State = state; Category = cat; AppName = app;
        string sceneLabel = d != null && !string.IsNullOrEmpty(d.SceneLabel) ? d.SceneLabel : StudyStats.CategoryLabel(cat);
        if (string.IsNullOrEmpty(sceneLabel)) sceneLabel = app;
        AppLabel = sceneLabel;
        string pageTitle = d != null ? d.PageTitle : "";
        string host = d != null ? d.Host : "";
        string source = d != null ? d.MatchSource : "";
        string reason = d != null ? d.MatchReason : "";
        string rule = d != null ? d.MatchedRule : "";
        double confidence = d != null ? d.Confidence : 0;
        string process = ctx != null ? ctx.Process : "";
        clock.SetStatus(state, cat, app, idle, pageTitle, host, sceneLabel, source, reason, confidence, rule, process);
        if (state == "paused-entertainment" || state == "paused-other" || state == "paused-chat" || state == "paused-browse" || state == "paused-work" || state == "paused-web-disabled" || state == "paused-chatgpt-disabled" || state == "locked" || state == "suspended" || state == "disabled")
            UpdatePet(state == "locked" || state == "suspended" ? "sleep" : "idle");
        string bsig = "";
        if (LastBehavior != null && cat.Length > 0 && state != "disabled" && state != "suspended" && state != "locked")
        {
            bsig = Convert.ToString(LastBehavior["code"]) + "|" + Convert.ToString(LastBehavior["action"]);
            if (ManualBehaviorPause) bsig += "|manual";
            clock.SetBehavior(LastBehavior);
        }
        string key = state + "|" + cat + "|" + app + "|" + (state == "active" ? "" : (idle / 15).ToString()) + "|" + host + "|" + source + "|" + rule + "|" + bsig;
        if (key == lastEmitted && !firstTick) return;
        firstTick = false;
        lastEmitted = key;
        Dictionary<string, object> payload = new Dictionary<string, object>();
        payload["state"] = state; payload["category"] = cat;
        payload["categoryLabel"] = sceneLabel;
        payload["sceneLabel"] = sceneLabel;
        payload["app"] = app; payload["idleSeconds"] = idle;
        payload["lastActiveCategory"] = LastActiveCategory;
        payload["process"] = process; payload["host"] = host; payload["pageTitle"] = pageTitle;
        payload["matchSource"] = source; payload["matchReason"] = reason;
        payload["matchConfidence"] = confidence; payload["matchedRule"] = rule;
        if (bsig.Length > 0 && LastBehavior != null)
        {
            payload["behavior"] = LastBehavior;
            payload["manualBehaviorPause"] = ManualBehaviorPause;
            if (ManualBehaviorPause && ManualPauseReason.Length > 0) payload["manualPauseReason"] = ManualPauseReason;
        }
        Emit("studyStatus", payload);
    }

    /// <summary>Manual behavior correction from the UI (continue / still-studying / paper-writing / calculator / distracted / away).</summary>
    public Dictionary<string, object> ApplyBehaviorCorrection(string label)
    {
        string raw = (label ?? "").Trim();
        string eff = raw == "continue" ? "still-studying" : raw;
        string code = LastBehavior != null ? Convert.ToString(LastBehavior["code"]) : "S8";
        double conf = 0.5;
        if (LastBehavior != null && LastBehavior.ContainsKey("confidence"))
        {
            try { conf = Convert.ToDouble(LastBehavior["confidence"], CultureInfo.InvariantCulture); } catch { conf = 0.5; }
        }
        bool wasSuspect = code == "S5" || code == "S6" || code == "S7";
        bool correct;
        if (eff == "still-studying") correct = !wasSuspect;
        else if (eff == "distracted" || eff == "away") correct = wasSuspect;
        else if (eff == "paper-writing") correct = code == "S3";
        else correct = true;
        Dictionary<string, object> res = Behavior.Correct(eff, code, conf, correct);
        if (raw == "distracted" || raw == "away")
        {
            ManualBehaviorPause = true;
            ManualPauseReason = raw == "away" ? "你已确认离开座位，计时保持暂停；回来后点「继续学习」恢复。" : "你已确认分心，计时已暂停；继续学习时点「继续学习」恢复。";
        }
        else
        {
            ManualBehaviorPause = false; ManualPauseReason = "";
        }
        behaviorPromptKey = "";
        res["requestedLabel"] = raw; res["effectiveLabel"] = eff;
        res["manualBehaviorPause"] = ManualBehaviorPause;
        res["manualPauseReason"] = ManualPauseReason;
        res["behavior"] = LastBehavior;
        res["info"] = Behavior.Info();
        return res;
    }

    public Dictionary<string, object> BehaviorInfo()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["ok"] = true;
        m["status"] = LastBehavior;
        m["info"] = Behavior.Info();
        m["manualBehaviorPause"] = ManualBehaviorPause;
        m["manualPauseReason"] = ManualPauseReason;
        m["debugMode"] = DebugMode;
        return m;
    }

    /// <summary>Makeup reading time after an idle pause (default 5 minutes, added to the given/last category).</summary>
    public Dictionary<string, object> Makeup(int seconds, string category)
    {
        if (seconds <= 0) seconds = 300;
        if (seconds > 3600) seconds = 3600;
        if (string.IsNullOrEmpty(category)) category = string.IsNullOrEmpty(LastActiveCategory) ? "pdf" : LastActiveCategory;
        clock.Record(category, seconds);
        reminded180 = false; reminded300 = false;
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true; res["seconds"] = seconds; res["category"] = category;
        res["categoryLabel"] = StudyStats.CategoryLabel(category);
        return res;
    }
}