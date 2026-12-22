using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

/// <summary>StudyMoon V9 host: tray + desktop pet + study clock + capture flow + RPC dispatcher.</summary>
static class App
{
    public static StudyStore Store;
    public static StudyClock Clock;
    public static StudyDetector Detector;
    public static WorkbenchForm MainWin;
    public static CaptureForm Capture;
    public static PetForm Pet;
    public static NotifyIcon Tray;
    public static Icon AppIcon;
    public static bool Exiting;
    static List<object> captureShots = new List<object>();
    static ToolStripMenuItem petToggleItem;

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    static System.Windows.Forms.Timer studyTimer;

    static bool IsOwnForeground()
    {
        IntPtr h = GetForegroundWindow();
        if (h == IntPtr.Zero) return false;
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        return pid == (uint)Process.GetCurrentProcess().Id;
    }

    static int IdleSeconds()
    {
        LASTINPUTINFO li = new LASTINPUTINFO();
        li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
        if (!GetLastInputInfo(ref li)) return 0;
        uint idle = unchecked((uint)Environment.TickCount - li.dwTime);
        return (int)(idle / 1000);
    }

    /// <summary>V9.4/V10 study detection timer: WPS / PDF / StudyMoon / ChatGPT contexts with tiered idle policy.</summary>
    static void StartStudyTimer()
    {
        studyTimer = new System.Windows.Forms.Timer();
        studyTimer.Interval = 1000;
        studyTimer.Tick += delegate
        {
            try
            {
                if (Exiting || Detector == null) return;
                Detector.Tick();
            }
            catch { }
        };
        try
        {
            Microsoft.Win32.SystemEvents.PowerModeChanged += delegate(object s, Microsoft.Win32.PowerModeChangedEventArgs e)
            {
                if (Detector != null) Detector.Suspended = (e.Mode == Microsoft.Win32.PowerModes.Suspend);
            };
            Microsoft.Win32.SystemEvents.SessionSwitch += delegate(object s, Microsoft.Win32.SessionSwitchEventArgs e)
            {
                if (Detector == null) return;
                if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock || e.Reason == Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect)
                    Detector.SessionLocked = true;
                else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock || e.Reason == Microsoft.Win32.SessionSwitchReason.ConsoleConnect)
                    Detector.SessionLocked = false;
            };
        }
        catch { }
        studyTimer.Start();
    }

    public static void SetPetState(string state)
    {
        try
        {
            if (Pet == null || Pet.IsDisposed) return;
            if (Pet.InvokeRequired) Pet.BeginInvoke((MethodInvoker)delegate { try { Pet.SetState(state); } catch { } });
            else Pet.SetState(state);
        }
        catch { }
    }

    public static void SyncPetAfterAi()
    {
        try
        {
            if (Detector == null) { SetPetState("idle"); return; }
            Detector.ResetPet();
            SetPetState(Detector.MappedPetState());
        }
        catch { }
    }

    public static string V8TimeFile
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StudyTrackerV2", "time-v4.csv"); }
    }

    [STAThread]
    static void Main(string[] args)
    {
        bool created;
        // 仅在 STUDYMOON_DEBUG=1 且显式提供 STUDYMOON_DATA_DIR 时使用隔离测试数据目录，正式运行不受影响
        string testRoot = Environment.GetEnvironmentVariable("STUDYMOON_DATA_DIR");
        bool isolatedTest = StudyDetector.DebugMode && !string.IsNullOrEmpty(testRoot);
        string mutexName = isolatedTest ? "Local\\StudyMoonV9_" + Math.Abs(testRoot.ToLowerInvariant().GetHashCode()) : "Local\\StudyMoonV9";
        using (Mutex mutex = new Mutex(true, mutexName, out created))
        {
            if (!created) return;
            HardwareProfile.BoostCurrentProcess();
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            if (AppIcon == null) AppIcon = SystemIcons.Application;
            string root = isolatedTest ? testRoot : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StudyMoonV9");
            Store = new StudyStore(root);
            BackgroundTasks.Init(Store);
            WebCore.ExtractBundle(Store);
            Store.EnsureMigration(Store);
            // V10.3-M：启动内置本地识别网关，并自动清理失效的 127.0.0.1:8766 mock 地址，一键配好 5 个识别引擎
            try { LocalEngineGateway.Start(Store); LocalEngineGateway.AutoConfigure(Store); } catch { }
            // V10.9-M：已配置外部识别搭配时自动拉起 8767 服务，用户无需每次手动启动
            try { System.Threading.Tasks.Task.Run(delegate { try { ServiceInstaller.AutoStart(Store); } catch { } }); } catch { }
            // V10.5-M：启动后后台自动备份（距上次超过 24 小时才执行，保留最近 5 份，不阻塞窗口启动）
            try { System.Threading.Tasks.Task.Run(delegate { try { Store.AutoBackupIfDue(24, 5); } catch { } }); } catch { }
            Clock = new StudyClock(Store.StudyFile);
            Detector = new StudyDetector(Store, Clock);
            StartStudyTimer();
            LoadCaptureDraft();
            MainWin = new WorkbenchForm(Store);
            Pet = new PetForm();
            BuildTray();
            Pet.ApplyHotkeys(Store.LoadSettings());
            Pet.Show();
            MainWin.Show();
            StartArchiveTicker();
            Application.Run(new ApplicationContext());
        }
    }

    public static void Exit()
    {
        Exiting = true;
        try { if (archiveTicker != null) { archiveTicker.Dispose(); archiveTicker = null; } } catch { }
        try { LocalEngineGateway.Stop(); } catch { }
        try { if (Tray != null) { Tray.Visible = false; Tray.Dispose(); } } catch { }
        try { if (Capture != null) Capture.Close(); } catch { }
        try { if (Pet != null) Pet.Close(); } catch { }
        try { if (MainWin != null) { MainWin.AllowClose = true; MainWin.Close(); } } catch { }
        Application.ExitThread();
    }

    static void BuildTray()
    {
        Tray = new NotifyIcon();
        Tray.Icon = AppIcon;
        Tray.Text = "星月陪学 · V9";
        Tray.Visible = true;
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("打开学习工作台", null, delegate { MainWin.ShowWorkbench(); });
        menu.Items.Add("题目截图（Alt+Q）", null, delegate { ShowCapture(); });
        petToggleItem = new ToolStripMenuItem("隐藏桌宠");
        petToggleItem.Click += delegate { TogglePet(); };
        menu.Items.Add(petToggleItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("立即备份数据", null, delegate
        {
            string path; Dictionary<string, object> r = Store.Backup(out path);
            Tray.ShowBalloonTip(2200, "星月陪学", r["ok"] != null && (bool)r["ok"] ? "已备份到 " + path : "备份失败：" + r["error"], ToolTipIcon.Info);
        });
        menu.Items.Add("打开数据目录", null, delegate { OpenDir(Store.Root); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出星月", null, delegate { Exit(); });
        menu.Opening += delegate { if (petToggleItem != null) petToggleItem.Text = Pet != null && Pet.Visible ? "隐藏桌宠" : "显示桌宠"; };
        Tray.ContextMenuStrip = menu;
        Tray.DoubleClick += delegate { MainWin.ShowWorkbench(); };
    }

    static System.Threading.Timer archiveTicker;
    static void StartArchiveTicker()
    {
        if (archiveTicker != null) return;
        // V10.3.1-M：宿主层定时节拍（每 30 秒）向隐藏/最小化的主工作台投递 aiArchiveTick，由前端按用户设定周期归档题目与知识点
        archiveTicker = new System.Threading.Timer(delegate(object state)
        {
            try
            {
                WorkbenchForm wf = MainWin;
                if (wf == null || wf.IsDisposed) return;
                if (wf.InvokeRequired) wf.BeginInvoke((MethodInvoker)delegate { PostArchiveTick(wf); });
                else PostArchiveTick(wf);
            }
            catch { }
        }, null, 20000, 30000);
    }
    static void PostArchiveTick(WorkbenchForm wf)
    {
        try
        {
            if (wf == null || wf.IsDisposed) return;
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["at"] = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            wf.PostEvent("aiArchiveTick", payload);
        }
        catch { }
    }

    public static void TogglePet()
    {
        if (Pet == null) return;
        if (Pet.Visible) Pet.Hide(); else { Pet.Show(); Pet.BringToFront(); }
    }

    public static void OpenDir(string dir)
    {
        try { ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + dir + "\""); psi.UseShellExecute = true; Process.Start(psi); } catch { }
    }

    public static void ShowCapture()
    {
        if (MainWin != null && MainWin.InvokeRequired) { MainWin.BeginInvoke((MethodInvoker)ShowCapture); return; }
        if (Capture == null) Capture = new CaptureForm(Store);
        Capture.PositionNearCorner();
        if (!Capture.Visible) Capture.Show();
        if (Capture.WindowState == FormWindowState.Minimized) Capture.WindowState = FormWindowState.Normal;
        Capture.Activate();
        Capture.BringToFront();
        if (Capture.Ready) Capture.ArmAutoSnip();
    }

    // ------------------------------------------------------------ capture draft
    static void LoadCaptureDraft()
    {
        captureShots = new List<object>();
        try
        {
            string raw = Store.GetMeta("capture_draft");
            if (string.IsNullOrEmpty(raw)) return;
            Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(raw));
            if (d != null && d.ContainsKey("shots"))
            {
                List<object> l = d["shots"] as List<object>;
                if (l != null) captureShots = l;
            }
        }
        catch { captureShots = new List<object>(); }
    }

    static void SaveCaptureDraft()
    {
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["shots"] = captureShots;
        Store.SetMeta("capture_draft", MiniJson.Write(d));
    }

    public static void ClearCaptureDraft(bool notify)
    {
        captureShots = new List<object>();
        try { Store.SetMeta("capture_draft", ""); } catch { }
        if (notify && Capture != null && Capture.Ready) SendCaptureUpdate();
    }

    static void SendCaptureUpdate()
    {
        if (Capture == null || !Capture.Ready) return;
        Dictionary<string, object> payload = new Dictionary<string, object>();
        payload["shots"] = captureShots;
        payload["settings"] = Store.LoadSettings();
        WebCore.SendEvent(Capture.Web, "captureUpdate", payload);
    }

    /// <summary>Hide floating windows, let the user frame a question, OCR it and send it back to CaptureWindow.</summary>
    public static void DoCaptureSnip(CaptureForm cf)
    {
        bool wasVisible = cf != null && cf.Visible;
        bool petWas = Pet != null && Pet.Visible;
        if (wasVisible) cf.Hide();
        if (petWas) Pet.Hide();
        Application.DoEvents();
        Thread.Sleep(180);
        Application.DoEvents();
        Bitmap shot = null;
        try { shot = Snipper.Snip(); }
        catch (Exception ex) { MessageBox.Show("截图失败：" + ex.Message, "星月", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally
        {
            if (petWas && Pet != null) Pet.Show();
        }
        if (shot != null)
        {
            try
            {
                string name = "snip_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png";
                string full = Path.Combine(Store.AssetsDir, name);
                shot.Save(full, ImageFormat.Png);
                string text = "";
                Dictionary<string, object> ocrMap = null;
                try
                {
                    OcrDoc doc = OcrReader.ReadFileAuto(full);
                    if (doc == null || !doc.Ok || string.IsNullOrWhiteSpace(doc.Text))
                    {
                        // V10.9.1：首次识别偶发为空（外部服务冷启动 / 低对比度截图）时自动强制增强重试一次，避免用户手动二次 OCR
                        try { System.Threading.Thread.Sleep(500); doc = OcrReader.ReadFileEx(full, true, true, true); } catch { }
                    }
                    if (doc != null && doc.Ok && !string.IsNullOrWhiteSpace(doc.Text)) { text = doc.Text ?? ""; ocrMap = OcrPayload(doc); }
                    else if (doc != null && !string.IsNullOrWhiteSpace(doc.Info)) { ocrMap = OcrPayload(doc); }
                }
                catch { }
                Dictionary<string, object> sh = new Dictionary<string, object>();
                sh["kind"] = "question";
                sh["rel"] = "assets/" + name;
                sh["text"] = text;
                if (ocrMap != null) foreach (KeyValuePair<string, object> kv in ocrMap) { if (!sh.ContainsKey(kv.Key)) sh[kv.Key] = kv.Value; }
                sh["name"] = "WPS 截图 · " + (captureShots.Count + 1);
                sh["createdAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                sh["width"] = shot.Width; sh["height"] = shot.Height;
                captureShots.Add(sh);
                SaveCaptureDraft();
            }
            catch (Exception ex) { MessageBox.Show("保存截图失败：" + ex.Message, "星月", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally { shot.Dispose(); }
        }
        if (cf != null && !cf.IsDisposed)
        {
            if (wasVisible) { cf.Show(); cf.Activate(); cf.BringToFront(); }
            SendCaptureUpdate();
        }
    }

    // ------------------------------------------------------------ RPC dispatch
    public static void Receive(WebView2 web, string raw, Form source)
    {
        if (string.IsNullOrEmpty(raw)) return;
        Dictionary<string, object> msg = MiniJson.Obj(MiniJson.TryParse(raw));
        if (msg == null) return;
        object id = msg.ContainsKey("id") ? msg["id"] : null;
        string method = MiniJson.Str(msg, "method", "");
        Dictionary<string, object> p = MiniJson.Obj(msg.ContainsKey("params") ? msg["params"] : null);
        if (p == null) p = new Dictionary<string, object>();
        try
        {
            if (method == "aiTaskAsync")
            {
                // V10.3-M：AI 学习整理（重点/关联/易错/自测/错题）在后台线程执行，不阻塞 UI 与 WebView 消息泵
                TaskScheduler ui = TaskScheduler.FromCurrentSynchronizationContext();
                Task.Run(delegate { return AiBridge.Task(Store, p); }).ContinueWith(delegate(Task<Dictionary<string, object>> t)
                {
                    try
                    {
                        if (t.IsFaulted) WebCore.SendResult(web, id, null, t.Exception != null && t.Exception.InnerException != null ? t.Exception.InnerException.Message : "AI 整理失败");
                        else if (t.IsCanceled) WebCore.SendResult(web, id, null, "AI 整理已取消");
                        else WebCore.SendResult(web, id, t.Result, null);
                    }
                    catch { }
                }, ui);
                return;
            }
            if (method == "exportPdf" && source is WorkbenchForm)
            {
                WorkbenchForm wf = (WorkbenchForm)source;
                wf.ExportPdfToFile(MiniJson.Str(p, "title", "星月笔记")).ContinueWith(delegate(Task<Dictionary<string, object>> t)
                {
                    if (t.IsFaulted) WebCore.SendResult(web, id, null, t.Exception != null && t.Exception.InnerException != null ? t.Exception.InnerException.Message : "PDF 导出失败");
                    else WebCore.SendResult(web, id, t.Result, null);
                }, TaskScheduler.FromCurrentSynchronizationContext());
                return;
            }
            object result = Handle(method, p, source, web);
            WebCore.SendResult(web, id, result, null);
        }
        catch (Exception ex)
        {
            WebCore.SendResult(web, id, null, ex.Message);
        }
    }

    static Dictionary<string, object> OK()
    {
        Dictionary<string, object> d = new Dictionary<string, object>(); d["ok"] = true; return d;
    }

    static Dictionary<string, object> OcrPayload(OcrDoc doc)
    {
        Dictionary<string, object> r = new Dictionary<string, object>();
        r["ok"] = doc != null && doc.Ok;
        r["text"] = doc != null ? (doc.Text ?? "") : "";
        List<object> tables = new List<object>();
        if (doc != null && doc.Tables != null) foreach (string tb in doc.Tables) tables.Add(tb);
        r["tables"] = tables; r["info"] = doc != null ? doc.Info : "";
        if (doc != null)
        {
            r["confidence"] = doc.Confidence; r["confidencePercent"] = (int)Math.Round(doc.Confidence * 100);
            r["decision"] = doc.Decision; r["decisionLabel"] = doc.DecisionLabel; r["needsReview"] = doc.NeedsReview;
            r["quality"] = doc.Quality; r["qualityInfo"] = doc.QualityInfo; r["fusion"] = doc.Fusion;
            r["chem"] = doc.Chem; r["chemCandidates"] = doc.ChemCandidates; r["chemIssues"] = doc.ChemIssues;
            r["bestVariant"] = doc.BestVariant; r["passes"] = doc.Passes; r["retakeHint"] = doc.RetakeHint;
            r["mode"] = doc.Mode; r["modeLabel"] = doc.ModeLabel; r["structure"] = doc.Structure;
            r["externalOcrUsed"] = doc.ExternalOcr != null && doc.ExternalOcr.ContainsKey("ok") && doc.ExternalOcr["ok"] is bool && (bool)doc.ExternalOcr["ok"];
            r["externalFormulaUsed"] = doc.ExternalFormula != null; r["externalFormulas"] = doc.ExternalFormulas;
            r["externalLayoutUsed"] = doc.ExternalLayout != null;
            r["alternatives"] = doc.Alternatives; r["selectedSource"] = doc.SelectedSource;
            r["externalEngine"] = doc.ExternalEngine; r["externalOcrError"] = doc.ExternalOcrError;
            r["externalFormulaEngine"] = doc.ExternalFormulaEngine; r["externalFormulaError"] = doc.ExternalFormulaError;
            r["externalForced"] = doc.ExternalForced; r["externalEnhanced"] = doc.ExternalEnhanced;
        }
        return r;
    }

    static double PNum(Dictionary<string, object> p, string key, double def)
    {
        if (p == null || !p.ContainsKey(key) || p[key] == null) return def;
        try { return Convert.ToDouble(p[key], CultureInfo.InvariantCulture); } catch { return def; }
    }

    static bool PBool(Dictionary<string, object> p, string key, bool def)
    {
        if (p == null || !p.ContainsKey(key) || p[key] == null) return def;
        object v = p[key];
        if (v is bool) return (bool)v;
        string s = Convert.ToString(v).ToLowerInvariant();
        return s == "true" || s == "1" || s == "yes";
    }

    static Dictionary<string, object> ModelCenterMap()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["ok"] = true;
        m["version"] = "V11.3.2";
        RecognitionPolicy rp = RecognitionPolicy.Load(Store);
        List<object> modules = new List<object>();
        Dictionary<string, object>[] mods = new Dictionary<string, object>[] {
            new Dictionary<string, object>{{"id","M1"},{"name","文字与版面识别"},{"status","V10.9-M 已接入（Windows OCR + UnsharpMask 增强 + 双引擎 OCR 融合 + 11 学科版面分析 + 可选外部 OCR 适配）"},{"mode","离线应急/默认可用"},{"note","外部服务支持 RapidOCR / PaddleOCR 融合（SM_OCR_BACKEND=fusion）与 5 套搭配方案；未配置时由 Windows OCR 兜底"}},
            new Dictionary<string, object>{{"id","M2"},{"name","数学与化学公式识别"},{"status","V10.9-M 已接入（化学表达式解析器 + 12 学科规则回退 + 外部 pix2tex 候选复核）"},{"mode","本地规则引擎 + 可选外部公式接口"},{"note","公式候选与规则候选合并、不覆盖原文；外部服务支持 pix2tex 按需安装"}},
            new Dictionary<string, object>{{"id","M3"},{"name","手写内容识别"},{"status","V10.9-M 已接入（原始笔迹特征 + 选区识别 + Windows OCR 回退 + 外部 TrOCR 接口 + 字符纠错校准）"},{"mode","按需；仅用户点击后识别"},{"note","原始笔迹永不修改；低置信度标记待确认；TrOCR 可通过外部服务按需安装"}},
            new Dictionary<string, object>{{"id","M4"},{"name","学习状态检测"},{"status","已接入（规则分类+3尺度特征+HMM+个人校准）"},{"mode","后台低频（频率随识别模式变化）；视觉信号接口默认关闭"},{"note","摄像头采集/MediaPipe/YOLO 未内置；视觉信号经本地 vision_signal.json 提供"}},
            new Dictionary<string, object>{{"id","M5"},{"name","笔记整理与知识关联"},{"status","V10.9-M 已接入（12 学科知识画像 + 章节推断 + 本地语义向量 + 题目结构分析 + 50+ 条知识规则）"},{"mode","按需；本地 SQLite 向量索引，BGE 外部接口可选"},{"note","本地哈希向量可离线运行；BGE 可经外部服务 embed 接口升级；DeepSeek/Ollama/LM Studio 用于笔记助手与原题解析"}},
            new Dictionary<string, object>{{"id","M6"},{"name","多模型置信度融合"},{"status","V10.9-M 已接入（加权融合 + 反馈校准 + Brier 温度缩放 + 模型共识度/分歧度）"},{"mode","本地概率校准"},{"note","阈值 95/85/70%；Brier 可靠性统计与反馈保存在本机 SQLite meta"}}
        };
        foreach (Dictionary<string, object> x in mods) modules.Add(x);
        m["modules"] = modules;
        m["thresholds"] = ModelFusion.Thresholds();
        m["fusionPolicy"] = new Dictionary<string, object>{{"show","≥95% 正常展示"},{"mark","85%–95% 标记不确定区域"},{"review","70%–85% 建议复核"},{"confirm","<70% 候选结果+人工确认"}};
        m["fusionSummary"] = ModelFusion.FeedbackSummary(Store);
        m["behavior"] = Detector != null ? Detector.BehaviorInfo() : new Dictionary<string, object>();
        m["chemFormula"] = "S(y) = 0.65·Pv + 0.20·Pg + 0.15·Pc";
        m["qualityFormula"] = "Q = 0.35·S + 0.25·C + 0.25·R + 0.15·N";
        m["ocr"] = new Dictionary<string, object>{{"available",OcrReader.Available},{"languages",OcrReader.LanguageInfo()}};
        m["recognition"] = rp.Map();
        m["modeMatrix"] = RecognitionPolicy.ModeMatrix();
        m["engines"] = EngineClient.Endpoints(Store);
        m["localGateway"] = LocalEngineGateway.Info();
        try { m["subjectRules"] = new Dictionary<string, object>{{"count", QuestionAnalyzer.RuleCount()},{"subjects", QuestionAnalyzer.SubjectCoverage()},{"version","V11.3.2"}}; } catch { }
        m["localModels"] = new Dictionary<string, object>{
            {"offlineEngine","V10.9-M 12 学科离线整理 + 错题追问脚手架 + 学科变式题"},
            {"llmProviders",new List<object>{"ollama","lmstudio"}},
            {"presets",new List<object>{"qwen2.5:7b","qwen2.5:14b","deepseek-r1:14b","qwen2.5:32b","qwen2.5-14b-instruct(LM Studio)"}},
            {"setupHelper","source/services/setup_local_llm.py"}
        };
        try { m["semantic"] = NoteSemantics.Status(Store); } catch (Exception ex) { m["semantic"] = new Dictionary<string, object>{{"ok",false},{"error",ex.Message}}; }
        return m;
    }

    static string St(Dictionary<string, object> p, string k, string def) { return MiniJson.Str(p, k, def); }

    static object Handle(string method, Dictionary<string, object> p, Form source, WebView2 web)
    {
        switch (method)
        {
            case "bootstrap":
                return Store.Bootstrap(StudyStats.Read(V8TimeFile, Store.StudyFile));
            case "getStudyStats":
                return StudyStats.Read(V8TimeFile, Store.StudyFile).ToMap();
            case "seedDemo":
                Store.SeedDemo(MiniJson.Obj(p.ContainsKey("state") ? p["state"] : null));
                return OK();
            case "saveNote":
            {
                Dictionary<string, object> note = Store.SaveNote(MiniJson.Obj(p.ContainsKey("note") ? p["note"] : null));
                try { if (note != null) NoteSemantics.IndexNoteObject(Store, note); } catch { }
                Dictionary<string, object> res = OK(); res["note"] = note; return res;
            }
            case "deleteNote":
            {
                Dictionary<string, object> r = Store.DeleteNote(St(p, "id", ""), true);
                try { NoteSemantics.RemoveIndex(Store, St(p, "id", "")); } catch { }
                return r;
            }
            case "restoreNote":
            {
                Dictionary<string, object> r = Store.DeleteNote(St(p, "id", ""), false);
                try { NoteSemantics.RebuildAll(Store); } catch { }
                return r;
            }
            case "purgeNote":
            {
                Dictionary<string, object> r = Store.PurgeNote(St(p, "id", ""));
                try { NoteSemantics.RemoveIndex(Store, St(p, "id", "")); } catch { }
                return r;
            }
            case "getHistory": return Store.GetHistory(St(p, "id", ""));
            case "getHistoryVersion":
            {
                object vid = p.ContainsKey("versionId") ? p["versionId"] : (p.ContainsKey("id") ? p["id"] : null);
                return Store.GetHistoryVersion(vid);
            }
            case "saveFolder": return Store.SaveFolder(MiniJson.Obj(p.ContainsKey("folder") ? p["folder"] : null));
            case "deleteFolder": return Store.DeleteFolder(St(p, "id", ""));
            case "reorderFolders":
            {
                List<object> ids = p.ContainsKey("ids") ? p["ids"] as List<object> : null;
                return Store.ReorderFolders(ids ?? new List<object>());
            }
            case "saveMistake": return Store.SaveMistake(MiniJson.Obj(p.ContainsKey("mistake") ? p["mistake"] : null));
            case "deleteMistake": return Store.DeleteSimple("mistakes", St(p, "id", ""));
            case "saveInboxItem": return Store.SaveInboxItem(MiniJson.Obj(p.ContainsKey("item") ? p["item"] : null));
            case "deleteInboxItem": return Store.DeleteSimple("inbox", St(p, "id", ""));
            case "search": return Store.Search(St(p, "query", ""));
            case "saveSettings": return Store.SaveSettings(MiniJson.Obj(p.ContainsKey("settings") ? p["settings"] : null));
            case "saveAiSettings": return Store.SaveAi(MiniJson.Obj(p.ContainsKey("config") ? p["config"] : null));
            case "aiStatus":
                return AiBridge.Status(Store, MiniJson.Obj(p.ContainsKey("draft") ? p["draft"] : null));
            case "aiTest":
                return AiBridge.Test(Store, MiniJson.Obj(p.ContainsKey("config") ? p["config"] : p));
            case "aiFetchModels":
                return AiBridge.FetchModels(Store, MiniJson.Obj(p.ContainsKey("config") ? p["config"] : p));
            case "aiTask":
                return AiBridge.Task(Store, p);
            case "aiChat":
            {
                Dictionary<string, object> r = AiBridge.BeginChat(Store, p, web);
                if (r.ContainsKey("ok") && r["ok"] is bool && (bool)r["ok"]) SetPetState("think");
                return r;
            }
            case "aiAbort": return AiBridge.Abort(p);
            case "studyMakeup":
            {
                int secs = 300;
                try { if (p.ContainsKey("seconds")) secs = (int)Convert.ToInt64(p["seconds"], CultureInfo.InvariantCulture); } catch { }
                string cat = St(p, "category", "");
                Dictionary<string, object> r = (Detector != null ? Detector.Makeup(secs, cat) : new Dictionary<string, object>());
                r["study"] = StudyStats.Read(V8TimeFile, Store.StudyFile).ToMap();
                return r;
            }
            case "ocrAsset":
            {
                string rel = St(p, "rel", "");
                string name = Path.GetFileName(rel);
                string file = Path.Combine(Store.AssetsDir, name);
                if (!File.Exists(file)) { Dictionary<string, object> nf = new Dictionary<string, object>(); nf["ok"] = false; nf["text"] = ""; return nf; }
                bool forceExt = PBool(p, "forceExternal", false);
                bool forceFormula = PBool(p, "forceFormula", forceExt);
                bool forceEnhance = PBool(p, "forceEnhance", forceExt);
                OcrDoc doc = (!forceExt && !forceFormula && !forceEnhance) ? OcrReader.ReadFileAuto(file) : OcrReader.ReadFileEx(file, forceExt, forceFormula, forceEnhance);
                return OcrPayload(doc);
            }
            case "docsList": return DocCenter.List();
            case "docsImportPick": return DocCenter.ImportPick(source);
            case "docUploadBegin": return DocCenter.UploadBegin(p);
            case "docUploadChunk": return DocCenter.UploadChunk(p);
            case "docUploadFinish": return DocCenter.UploadFinish(p);
            case "docReadChunk": return DocCenter.ReadChunk(p);
            case "docSaveMeta": return DocCenter.SaveMeta(p);
            case "docDelete": return DocCenter.Delete(p);
            case "copyText":
            {
                return CopyTextSafe(St(p, "text", ""));
            }
            case "readClipboard":
            {
                return ReadClipboardSafe();
            }
            case "readAssetBase64":
            {
                return AssetToDataUrl(St(p, "rel", ""));
            }
            case "chemParse":
            {
                string text = St(p, "text", "");
                double vh = PNum(p, "visualHint", 0.9);
                bool analyze = PBool(p, "analyze", false) || text.IndexOf('\n') >= 0;
                if (analyze)
                {
                    Dictionary<string, object> am = ChemParser.AnalyzeText(text, vh);
                    am["mode"] = "analyze"; return am;
                }
                Dictionary<string, object> sm = ChemParser.ParseMap(text, vh);
                sm["mode"] = "single"; sm["ok"] = true; return sm;
            }
            case "fusionFuse":
            {
                List<Dictionary<string, object>> inputs = new List<Dictionary<string, object>>();
                if (p.ContainsKey("inputs") && p["inputs"] is List<object>)
                {
                    foreach (object io in (List<object>)p["inputs"])
                    {
                        Dictionary<string, object> im = MiniJson.Obj(io); if (im == null) continue;
                        inputs.Add(ModelFusion.Input(MiniJson.Str(im, "id", "M1"), MiniJson.Str(im, "name", "模型"), PNum(im, "weight", 1.0), PNum(im, "p", 0.5)));
                    }
                }
                if (inputs.Count == 0) inputs.Add(ModelFusion.Input("M1", "M1 Windows OCR", 1.0, PNum(p, "p", 0.9)));
                Dictionary<string, object> fb = ModelFusion.LoadFeedback(Store);
                Dictionary<string, object> fr = ModelFusion.Fuse(inputs, fb, PBool(p, "highImpact", false), PNum(p, "durationSec", 0), PBool(p, "confirmed", false), PNum(p, "minDurationSec", 0));
                fr["feedbackSummary"] = ModelFusion.FeedbackSummary(Store);
                return fr;
            }
            case "fusionFeedback":
            {
                string mid = St(p, "modelId", "M1");
                double rawP = PNum(p, "rawP", 0.8);
                bool correct = PBool(p, "correct", true);
                Dictionary<string, object> fr = ModelFusion.RecordFeedback(Store, mid, rawP, correct);
                fr["summary"] = ModelFusion.FeedbackSummary(Store);
                fr["thresholds"] = ModelFusion.Thresholds();
                return fr;
            }
            case "fusionSummary":
            {
                Dictionary<string, object> r = OK();
                r["summary"] = ModelFusion.FeedbackSummary(Store);
                r["thresholds"] = ModelFusion.Thresholds();
                return r;
            }
            case "modelCenter":
                return ModelCenterMap();
            case "recognitionPolicy":
            {
                RecognitionPolicy rp = RecognitionPolicy.Load(Store);
                Dictionary<string, object> r = rp.Map();
                r["ok"] = true; r["modeMatrix"] = RecognitionPolicy.ModeMatrix(); r["engines"] = EngineClient.Endpoints(Store);
                return r;
            }
            case "engineProbe":
            {
                string key = St(p, "key", "ocr"); string url = St(p, "url", "");
                return EngineClient.Probe(Store, key, url);
            }
            case "engineCacheStats":
                return EngineClient.CacheStats();
            case "engineCacheClear":
                return EngineClient.ClearCache();
            case "taskSubmit":
            {
                string taskType = St(p, "type", "");
                Dictionary<string, object> taskParams = MiniJson.Obj(p.ContainsKey("params") ? p["params"] : null);
                return BackgroundTasks.Submit(taskType, taskParams);
            }
            case "taskList":
                return BackgroundTasks.List((int)PNum(p, "limit", 20));
            case "taskStatus":
                return BackgroundTasks.Status(St(p, "id", ""));
            case "taskCancel":
                return BackgroundTasks.Cancel(St(p, "id", ""));
            case "autoConfigureEngines":
                return LocalEngineGateway.AutoConfigure(Store);
            case "engineProfileStatus":
                return ServiceInstaller.Status(Store);
            case "engineProfileApply":
                return ServiceInstaller.Apply(Store, St(p, "profile", ""));
            case "localGatewayInfo":
            {
                Dictionary<string, object> r = OK();
                r["gateway"] = LocalEngineGateway.Info();
                r["engines"] = EngineClient.Endpoints(Store);
                return r;
            }
            case "handwritingRecognize":
                return HandwritingRecognizer.Recognize(Store, p);
            case "handwritingFeedback":
                return HandwritingRecognizer.Feedback(Store, p);
            case "noteSemanticStatus":
                return NoteSemantics.Status(Store);
            case "noteSemanticRebuild":
                return NoteSemantics.RebuildAll(Store);
            case "noteRelated":
            {
                string text = St(p, "text", ""); string noteId = St(p, "noteId", "");
                if (text.Trim().Length == 0 && noteId.Length > 0)
                {
                    foreach (Dictionary<string, object> n in Store.LoadNotes())
                    {
                        if (MiniJson.Str(n, "id", "") == noteId) { text = NoteSemantics.NoteText(n); break; }
                    }
                }
                return NoteSemantics.RelatedNotes(Store, text, noteId, (int)PNum(p, "limit", 5));
            }
            case "noteAnalyze":
            {
                string text = St(p, "text", "");
                List<string> history = new List<string>();
                if (p.ContainsKey("history") && p["history"] is List<object>)
                    foreach (object ho in (List<object>)p["history"]) if (ho != null) history.Add(Convert.ToString(ho, CultureInfo.InvariantCulture));
                Dictionary<string, object> a = NoteSemantics.AnalyzeQuestion(Store, text, history, PBool(p, "useExisting", true));
                a["structuredNote"] = NoteSemantics.BuildStructuredNote(a);
                a["validation"] = NoteSemantics.ValidateNote(Store, NoteSemantics.BuildStructuredNote(a), text, St(p, "excludeNoteId", ""));
                return a;
            }
            case "noteValidate":
            {
                Dictionary<string, object> note = p.ContainsKey("note") ? MiniJson.Obj(p["note"]) : null;
                string text = St(p, "text", ""); string sourceText = p.ContainsKey("sourceText") ? St(p, "sourceText", "") : text;
                if (note == null)
                {
                    Dictionary<string, object> a = QuestionAnalyzer.Analyze(text);
                    note = NoteSemantics.BuildStructuredNote(a);
                }
                Dictionary<string, object> v = NoteSemantics.ValidateNote(Store, note, sourceText, St(p, "excludeNoteId", ""));
                v["note"] = note; return v;
            }
            case "noteBackfill":
            {
                string noteId = St(p, "noteId", "");
                Dictionary<string, object> note = null;
                foreach (Dictionary<string, object> n in Store.LoadNotes()) if (MiniJson.Str(n, "id", "") == noteId) { note = n; break; }
                if (note == null) { Dictionary<string, object> nf = new Dictionary<string, object>(); nf["ok"] = false; nf["error"] = "未找到笔记"; return nf; }
                return NoteSemantics.BackfillNote(Store, note);
            }
            case "noteTopicClusters":
                return NoteSemantics.TopicClusters(Store, PNum(p, "threshold", 0.65));
            case "behaviorStatus":
                if (Detector == null) { Dictionary<string, object> nb = new Dictionary<string, object>(); nb["ok"] = false; nb["info"] = "学习检测未启动"; return nb; }
                return Detector.BehaviorInfo();
            case "studyBehaviorCorrect":
            {
                string label = St(p, "label", "continue");
                Dictionary<string, object> r = Detector != null ? Detector.ApplyBehaviorCorrection(label) : new Dictionary<string, object>();
                if (Detector == null) { r["ok"] = false; r["message"] = "学习检测未启动"; }
                r["status"] = Detector != null ? Detector.LastBehavior : null;
                r["manualBehaviorPause"] = Detector != null && Detector.ManualBehaviorPause;
                return r;
            }
            case "importFiles": return ImportFiles(source);
            case "pasteImage":
            {
                Dictionary<string, object> r = new Dictionary<string, object>(); r["ok"] = false; r["empty"] = true; return r;
            }
            case "pickImage": return PickImage(source);
            case "saveDataUrl": return SaveDataUrl(p);
            case "exportNote": return ExportNote(p, source);
            case "exportAll": return ExportAll(source);
            case "saveTextFile":
            {
                string name = St(p, "defaultName", "导出.md");
                return WriteTextViaDialog(St(p, "content", ""), name, source);
            }
            case "saveBase64":
            {
                string name = St(p, "defaultName", "导出文件");
                string b64 = St(p, "dataBase64", "");
                int comma = b64.IndexOf(',');
                if (comma >= 0) b64 = b64.Substring(comma + 1);
                return WriteBytesViaDialog(Convert.FromBase64String(b64), name, source);
            }
            case "setShortcuts":
            {
                Dictionary<string, object> sc = MiniJson.Obj(p.ContainsKey("shortcuts") ? p["shortcuts"] : null);
                Dictionary<string, object> settings = Store.LoadSettings();
                if (sc != null)
                {
                    Dictionary<string, object> cur = MiniJson.Obj(settings.ContainsKey("shortcuts") ? settings["shortcuts"] : null);
                    if (cur == null) { cur = new Dictionary<string, object>(); }
                    foreach (KeyValuePair<string, object> kv in sc) cur[kv.Key] = kv.Value;
                    settings["shortcuts"] = cur;
                    Store.SaveSettings(settings);
                }
                Pet.ApplyHotkeys(Store.LoadSettings());
                Dictionary<string, object> r = OK();
                r["captureOk"] = Pet.CaptureHotkeyOk; r["selectionOk"] = Pet.SelectionHotkeyOk;
                r["message"] = Pet.HotkeyMessage; return r;
            }
            case "backupData":
            {
                string path; return Store.Backup(out path);
            }
            case "restoreBackup":
            {
                string file = ChooseOpenFile("星月备份 (*.zip)|*.zip|所有文件|*.*", source);
                if (file == null) { Dictionary<string, object> c = new Dictionary<string, object>(); c["ok"] = false; c["canceled"] = true; return c; }
                Dictionary<string, object> r = Store.RestoreBackup(file);
                if (r.ContainsKey("ok") && r["ok"] is bool && (bool)r["ok"]) MainWin.PostEvent("reload", new Dictionary<string, object>());
                return r;
            }
            case "openDataDir": OpenDir(Store.Root); return OK();
            case "dragWindow": if (source is WorkbenchForm) ((WorkbenchForm)source).BeginDrag(); return OK();
            case "minimize": if (source != null) source.WindowState = FormWindowState.Minimized; return OK();
            case "toggleMaximize": if (source is WorkbenchForm) ((WorkbenchForm)source).ToggleMaximize(); return OK();
            case "closeWindow":
                if (source is WorkbenchForm) ((WorkbenchForm)source).Hide();
                return OK();
            case "requestCapture":
                if (MainWin != null) MainWin.BeginInvoke((MethodInvoker)ShowCapture);
                return OK();
            case "getCaptureState":
            {
                Dictionary<string, object> r = new Dictionary<string, object>();
                r["shots"] = captureShots; r["settings"] = Store.LoadSettings(); return r;
            }
            case "captureResnip":
            {
                Dictionary<string, object> r = OK(); r["shots"] = captureShots;
                if (source is CaptureForm)
                {
                    CaptureForm cf = (CaptureForm)source;
                    cf.BeginInvoke((MethodInvoker)delegate { DoCaptureSnip(cf); });
                }
                return r;
            }
            case "captureUpdateShot":
            {
                // V10.6-M：截图窗口采用外部 OCR 对照结果 / 外部增强重识别后，同步更新后台截图草稿
                Dictionary<string, object> shot = MiniJson.Obj(p.ContainsKey("shot") ? p["shot"] : null);
                string rel = St(p, "rel", shot != null ? MiniJson.Str(shot, "rel", "") : "");
                if (shot != null && rel.Length > 0)
                {
                    for (int i = 0; i < captureShots.Count; i++)
                    {
                        Dictionary<string, object> cur = captureShots[i] as Dictionary<string, object>;
                        if (cur != null && MiniJson.Str(cur, "rel", "") == rel) { captureShots[i] = shot; break; }
                    }
                    SaveCaptureDraft();
                }
                Dictionary<string, object> r = OK(); r["shots"] = captureShots; return r;
            }
            case "captureRemoveShot":
            {
                int idx = -1;
                object iv = p.ContainsKey("index") ? p["index"] : null;
                if (iv != null) int.TryParse(Convert.ToString(iv, CultureInfo.InvariantCulture), out idx);
                if (idx < 0 && p.ContainsKey("rel"))
                {
                    string rel = St(p, "rel", "");
                    for (int i = 0; i < captureShots.Count; i++)
                    {
                        Dictionary<string, object> sh = captureShots[i] as Dictionary<string, object>;
                        if (sh != null && MiniJson.Str(sh, "rel", "") == rel) { idx = i; break; }
                    }
                }
                if (idx >= 0 && idx < captureShots.Count) captureShots.RemoveAt(idx);
                SaveCaptureDraft();
                Dictionary<string, object> r = OK(); r["shots"] = captureShots; return r;
            }
            case "captureCommit":
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                foreach (string k in new string[] { "action", "title", "subject", "text", "shots", "useAi" })
                    payload[k] = p.ContainsKey(k) ? p[k] : null;
                // 主工作台隐藏或最小化时标记为后台收集：不抢焦点，也不切换用户当前正在看的笔记
                try { payload["background"] = !(MainWin != null && MainWin.Visible && MainWin.WindowState != FormWindowState.Minimized); }
                catch { payload["background"] = true; }
                ClearCaptureDraft(false);
                // V10.3.1-M：截图提交只把事件交给后台工作台处理，不再弹出/激活主窗口打断当前屏幕
                if (MainWin != null) MainWin.PostEvent("capture", payload);
                return OK();
            }
            case "captureCancel": ClearCaptureDraft(true); return OK();
            case "captureClose":
                ClearCaptureDraft(false);
                if (Capture != null) Capture.Hide();
                return OK();
            case "createFromCapture": return OK();
        }
        return OK();
    }

    // ------------------------------------------------------------ dialogs / file helpers
    static string ChooseOpenFile(string filter, Form source)
    {
        using (OpenFileDialog d = new OpenFileDialog())
        {
            d.Filter = filter;
            d.Multiselect = false;
            return d.ShowDialog(source != null && source.Visible ? source : MainWin) == DialogResult.OK ? d.FileName : null;
        }
    }

    static Dictionary<string, object> WriteTextViaDialog(string content, string name, Form source)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        using (SaveFileDialog d = new SaveFileDialog())
        {
            d.FileName = name;
            d.Filter = "文件|*.*";
            if (d.ShowDialog(source != null && source.Visible ? source : MainWin) != DialogResult.OK) { res["ok"] = false; res["canceled"] = true; return res; }
            try { File.WriteAllText(d.FileName, content ?? "", new UTF8Encoding(false)); res["ok"] = true; res["path"] = d.FileName; }
            catch (Exception ex) { res["ok"] = false; res["error"] = ex.Message; }
        }
        return res;
    }

    static Dictionary<string, object> WriteBytesViaDialog(byte[] bytes, string name, Form source)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        using (SaveFileDialog d = new SaveFileDialog())
        {
            d.FileName = name;
            d.Filter = "文件|*.*";
            if (d.ShowDialog(source != null && source.Visible ? source : MainWin) != DialogResult.OK) { res["ok"] = false; res["canceled"] = true; return res; }
            try { File.WriteAllBytes(d.FileName, bytes); res["ok"] = true; res["path"] = d.FileName; }
            catch (Exception ex) { res["ok"] = false; res["error"] = ex.Message; }
        }
        return res;
    }

    static Dictionary<string, object> ExportNote(Dictionary<string, object> p, Form source)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        string title = St(p, "title", "笔记");
        string md = St(p, "markdown", "");
        using (SaveFileDialog d = new SaveFileDialog())
        {
            d.Filter = "Markdown 文档|*.md";
            d.FileName = WorkbenchForm.SafeName(title, "星月笔记") + ".md";
            if (d.ShowDialog(source != null && source.Visible ? source : MainWin) != DialogResult.OK) { res["ok"] = false; res["canceled"] = true; return res; }
            try { File.WriteAllText(d.FileName, md, new UTF8Encoding(false)); res["ok"] = true; res["path"] = d.FileName; }
            catch (Exception ex) { res["ok"] = false; res["error"] = ex.Message; }
        }
        return res;
    }

    static Dictionary<string, object> ExportAll(Form source)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        int count;
        string md = Store.ExportAllMarkdown(Store.LoadNotes(), out count);
        using (SaveFileDialog d = new SaveFileDialog())
        {
            d.Filter = "Markdown 文档|*.md";
            d.FileName = "星月笔记导出_" + DateTime.Now.ToString("yyyyMMdd") + ".md";
            if (d.ShowDialog(source != null && source.Visible ? source : MainWin) != DialogResult.OK) { res["ok"] = false; res["canceled"] = true; return res; }
            try { File.WriteAllText(d.FileName, md, new UTF8Encoding(false)); res["ok"] = true; res["path"] = d.FileName; res["info"] = "已导出 " + count + " 篇笔记"; }
            catch (Exception ex) { res["ok"] = false; res["error"] = ex.Message; }
        }
        return res;
    }

    static Dictionary<string, object> PickImage(Form source)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        string file = ChooseOpenFile("图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|所有文件|*.*", source);
        if (file == null) { res["canceled"] = true; return res; }
        try
        {
            string name = CopyAsset(file);
            res["canceled"] = false; res["rel"] = "assets/" + name;
        }
        catch (Exception ex) { res["canceled"] = true; res["error"] = ex.Message; }
        return res;
    }

    static string CopyAsset(string file)
    {
        string ext = Path.GetExtension(file).ToLowerInvariant();
        string name = "asset_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ext;
        File.Copy(file, Path.Combine(Store.AssetsDir, name), true);
        return name;
    }

    static Dictionary<string, object> ImportFiles(Form source)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        using (OpenFileDialog d = new OpenFileDialog())
        {
            d.Filter = "题目截图与文本|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.txt;*.md|所有文件|*.*";
            d.Multiselect = true;
            if (d.ShowDialog(source != null && source.Visible ? source : MainWin) != DialogResult.OK) { res["canceled"] = true; return res; }
            List<object> items = new List<object>();
            foreach (string file in d.FileNames)
            {
                try
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    Dictionary<string, object> it = new Dictionary<string, object>();
                    it["name"] = Path.GetFileName(file); it["ext"] = ext;
                    if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".webp" || ext == ".gif")
                    {
                        string name = CopyAsset(file);
                        int w = 0, h = 0;
                        try { using (Image img = Image.FromFile(file)) { w = img.Width; h = img.Height; } } catch { }
                        it["kind"] = "image"; it["rel"] = "assets/" + name; it["width"] = w; it["height"] = h;
                    }
                    else
                    {
                        it["kind"] = "text";
                        string text = File.ReadAllText(file, Encoding.UTF8);
                        if (text.Length > 400000) text = text.Substring(0, 400000);
                        it["text"] = text;
                    }
                    items.Add(it);
                }
                catch { }
            }
            res["canceled"] = false; res["items"] = items; return res;
        }
    }

    static Dictionary<string, object> CopyTextSafe(string text)
    {
        Dictionary<string, object> r = new Dictionary<string, object>();
        try
        {
            if (text == null) text = "";
            if (text.Length > 2000000) text = text.Substring(0, 2000000);
            Exception last = null;
            for (int i = 0; i < 3; i++)
            {
                try { Clipboard.SetDataObject(text, true); r["ok"] = true; return r; }
                catch (Exception ex) { last = ex; Thread.Sleep(45); }
            }
            r["ok"] = false; r["error"] = last != null ? last.Message : "剪贴板不可用";
        }
        catch (Exception ex) { r["ok"] = false; r["error"] = ex.Message; }
        return r;
    }

    // V10.9.1：按需读取本地图片为 data URL（供多模态视觉模型兜底识别截图，限制尺寸并自动压缩）
    // V11.1.0: 供前端自定义右键菜单「粘贴」读取系统剪贴板文字（浏览器权限策略统一 Deny，走宿主更可靠）
    static Dictionary<string, object> ReadClipboardSafe()
    {
        Dictionary<string, object> r = new Dictionary<string, object>();
        try
        {
            Exception last = null;
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    if (!Clipboard.ContainsText())
                    {
                        r["ok"] = true; r["text"] = ""; return r;
                    }
                    string text = Clipboard.GetText() ?? "";
                    if (text.Length > 2000000) text = text.Substring(0, 2000000);
                    r["ok"] = true; r["text"] = text; return r;
                }
                catch (Exception ex) { last = ex; Thread.Sleep(45); }
            }
            r["ok"] = false; r["text"] = ""; r["error"] = last != null ? last.Message : "剪贴板不可用";
        }
        catch (Exception ex) { r["ok"] = false; r["text"] = ""; r["error"] = ex.Message; }
        return r;
    }

    static Dictionary<string, object> AssetToDataUrl(string rel)
    {
        Dictionary<string, object> r = new Dictionary<string, object>();
        try
        {
            string name = Path.GetFileName(rel ?? "");
            if (name.Length == 0) { r["ok"] = false; r["error"] = "缺少图片路径"; return r; }
            string file = Path.Combine(Store.AssetsDir, name);
            if (!File.Exists(file)) { r["ok"] = false; r["error"] = "图片不存在"; return r; }
            FileInfo fi = new FileInfo(file);
            if (fi.Length > 24 * 1024 * 1024) { r["ok"] = false; r["error"] = "图片过大（超过 24MB）"; return r; }
            string ext = Path.GetExtension(file).ToLowerInvariant();
            string mime = ext == ".jpg" || ext == ".jpeg" ? "image/jpeg" : ext == ".webp" ? "image/webp" : ext == ".gif" ? "image/gif" : ext == ".bmp" ? "image/bmp" : "image/png";
            bool needShrink = fi.Length > 1200 * 1024;
            int w = 0, h = 0;
            try
            {
                using (Image img = Image.FromFile(file))
                {
                    w = img.Width; h = img.Height;
                    if (Math.Max(w, h) > 1800) needShrink = true;
                }
            }
            catch { if (fi.Length > 1200 * 1024) needShrink = true; }
            string dataUrl;
            if (needShrink)
            {
                using (Bitmap src = new Bitmap(file))
                {
                    int maxSide = 1600;
                    double scale = Math.Min(1.0, Math.Min((double)maxSide / Math.Max(1, src.Width), (double)maxSide / Math.Max(1, src.Height)));
                    int nw = Math.Max(1, (int)Math.Round(src.Width * scale)), nh = Math.Max(1, (int)Math.Round(src.Height * scale));
                    using (Bitmap bmp = new Bitmap(nw, nh, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.Clear(Color.White);
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(src, new Rectangle(0, 0, nw, nh));
                        }
                        using (MemoryStream ms = new MemoryStream())
                        {
                            ImageCodecInfo jpg = null;
                            foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders()) if (c.MimeType == "image/jpeg") { jpg = c; break; }
                            EncoderParameters ep = new EncoderParameters(1);
                            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 86L);
                            if (jpg != null) bmp.Save(ms, jpg, ep); else bmp.Save(ms, ImageFormat.Jpeg);
                            dataUrl = "data:image/jpeg;base64," + Convert.ToBase64String(ms.ToArray());
                        }
                    }
                }
            }
            else dataUrl = "data:" + mime + ";base64," + Convert.ToBase64String(File.ReadAllBytes(file));
            r["ok"] = true; r["dataUrl"] = dataUrl; r["width"] = w; r["height"] = h; r["bytes"] = dataUrl.Length;
        }
        catch (Exception ex) { r["ok"] = false; r["error"] = ex.Message; }
        return r;
    }

    static Dictionary<string, object> SaveDataUrl(Dictionary<string, object> p)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        try
        {
            string dataUrl = St(p, "dataUrl", "");
            int comma = dataUrl.IndexOf(',');
            string header = comma >= 0 ? dataUrl.Substring(0, comma) : "";
            string b64 = comma >= 0 ? dataUrl.Substring(comma + 1) : dataUrl;
            string ext = St(p, "ext", "").Trim().ToLowerInvariant();
            if (ext.Length > 0 && !ext.StartsWith(".")) ext = "." + ext;
            // V10.9-M：扩展名白名单，阻止通过 ext="..\\..\\xxx" 写出资源目录
            string safeExt = "";
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".webp" || ext == ".gif" || ext == ".bmp") safeExt = ext == ".jpeg" ? ".jpg" : ext;
            if (safeExt.Length == 0)
            {
                if (header.IndexOf("image/jpeg", StringComparison.OrdinalIgnoreCase) >= 0) safeExt = ".jpg";
                else if (header.IndexOf("image/webp", StringComparison.OrdinalIgnoreCase) >= 0) safeExt = ".webp";
                else if (header.IndexOf("image/gif", StringComparison.OrdinalIgnoreCase) >= 0) safeExt = ".gif";
                else if (header.IndexOf("image/bmp", StringComparison.OrdinalIgnoreCase) >= 0) safeExt = ".bmp";
                else safeExt = ".png";
            }
            byte[] bytes = Convert.FromBase64String(b64);
            if (bytes.Length == 0 || bytes.Length > 64 * 1024 * 1024) throw new InvalidDataException("图片数据为空或超过 64MB 限制");
            string name = "img_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + safeExt;
            File.WriteAllBytes(Path.Combine(Store.AssetsDir, name), bytes);
            res["ok"] = true; res["rel"] = "assets/" + name; return res;
        }
        catch (Exception ex) { res["ok"] = false; res["error"] = ex.Message; return res; }
    }
}

/// <summary>Animated desktop pet + global hotkeys. Keeps V8's companion spirit while staying outside the note workspace.</summary>
class PetForm : Form
{
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    Bitmap art;
    float phase;
    int hover;
    Point dragOrigin;
    bool dragging;
    bool moved;
    public bool CaptureHotkeyOk = true, SelectionHotkeyOk = true;
    public string HotkeyMessage = "";
    public string State = "idle";
    readonly Font stateFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
    const int HK_CAPTURE = 0x3101, HK_SELECTION = 0x3102;

    public void SetState(string s)
    {
        if (string.IsNullOrEmpty(s)) s = "idle";
        if (State == s) return;
        State = s;
        Invalidate();
    }

    static string StateLabel(string s)
    {
        switch (s)
        {
            case "study": return "学习中";
            case "think": return "思考中";
            case "organize": return "整理中";
            case "happy": return "答对啦";
            case "stretch": return "休息一下";
            case "sleep": return "睡觉中";
            case "remind": return "还在吗？";
            default: return "空闲";
        }
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, int vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public PetForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(124, 124);
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Text = "星月桌宠";
        try
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Moon.png"))
            {
                if (s != null)
                {
                    using (Bitmap raw = new Bitmap(s))
                    {
                        art = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(art))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                            g.Clear(Color.Transparent);
                            g.DrawImage(raw, 0, 0, 256, 256);
                        }
                    }
                }
            }
        }
        catch { art = null; }
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Right - Width - 22, wa.Bottom - Height - 8);
        timer.Interval = 50;
        timer.Tick += delegate
        {
            phase += 0.08f; // ~4s breathing cycle at 20fps
            if (hover > 0) hover--;
            Invalidate();
        };
        BuildMenu();
        MouseEnter += delegate { hover = 10; };
        MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { dragging = true; moved = false; dragOrigin = PointToScreen(e.Location); }
        };
        MouseMove += delegate(object s, MouseEventArgs e)
        {
            if (!dragging) return;
            Point cur = PointToScreen(e.Location);
            if (Math.Abs(cur.X - dragOrigin.X) + Math.Abs(cur.Y - dragOrigin.Y) > 2) moved = true;
            Location = new Point(Location.X + (cur.X - dragOrigin.X), Location.Y + (cur.Y - dragOrigin.Y));
            dragOrigin = cur;
        };
        MouseUp += delegate { dragging = false; };
        DoubleClick += delegate { if (!moved) App.MainWin.ShowWorkbench(); };
        Shown += delegate { timer.Start(); };
        FormClosed += delegate { timer.Stop(); };
    }

    void BuildMenu()
    {
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("打开星月工作台", null, delegate { App.MainWin.ShowWorkbench(); });
        menu.Items.Add("题目截图（Alt+Q）", null, delegate { App.ShowCapture(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("隐藏桌宠（托盘可找回）", null, delegate { Hide(); });
        menu.Items.Add("退出星月", null, delegate { App.Exit(); });
        ContextMenuStrip = menu;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        float breathAmp = (State == "sleep" || State == "idle") ? 0.018f : 0.035f;
        float breath = 1f + breathAmp * (float)Math.Sin(phase);      // ~4s period
        float bob = (State == "sleep" ? 1f : 2.2f) * (float)Math.Sin(phase);
        if (State == "happy") bob -= Math.Abs((float)Math.Sin(phase * 2.2f)) * 5f;
        if (State == "remind") bob -= Math.Abs((float)Math.Sin(phase * 1.6f)) * 2.5f;
        float size = 88f * breath;
        float cx = Width / 2f, cy = Height / 2f + bob + 3f;
        if (State == "remind")
        {
            int ra = (int)(70 + 70 * Math.Abs(Math.Sin(phase * 0.8f)));
            using (Pen pulse = new Pen(Color.FromArgb(ra, 255, 205, 140), 2.4f))
                g.DrawEllipse(pulse, cx - size / 2f - 5, cy - size / 2f - 5, size + 10, size + 10);
        }
        if (State == "think" || State == "organize")
        {
            float ox = cx + size * 0.42f, oy = cy - size * 0.44f;
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(220, 255, 232, 168)))
            {
                for (int i = 0; i < 3; i++)
                {
                    float dy = 7f + i * 6.5f - ((phase * 2f + i) % 3f) * 1.2f;
                    g.FillEllipse(dot, ox - 2.5f, cy + size * 0.20f + dy, 5f, 5f);
                }
            }
        }
        using (SolidBrush shadow = new SolidBrush(Color.FromArgb(70, 8, 10, 22)))
        {
            g.FillEllipse(shadow, cx - 34, Height - 24, 68, 14);
        }
        RectangleF circle = new RectangleF(cx - size / 2f, cy - size / 2f, size, size);
        using (GraphicsPath path = new GraphicsPath())
        {
            path.AddEllipse(circle);
            g.SetClip(path);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(255, 30, 30, 58)))
            {
                g.FillEllipse(bg, circle);
            }
            if (art != null)
            {
                g.DrawImage(art, new RectangleF(circle.X - 3, circle.Y - 3, circle.Width + 6, circle.Height + 6));
            }
            else
            {
                using (SolidBrush moon = new SolidBrush(Color.FromArgb(180, 161, 255)))
                    g.FillEllipse(moon, circle.X + size * 0.18f, circle.Y + size * 0.16f, size * 0.64f, size * 0.64f);
            }
            g.ResetClip();
            using (Pen ring = new Pen(Color.FromArgb(210, 180, 161, 255), 2.2f))
            {
                g.DrawEllipse(ring, circle);
            }
        }
        // little star sparkle
        float sx = cx + size * 0.42f, sy = cy - size * 0.44f;
        using (SolidBrush star = new SolidBrush(Color.FromArgb(230, 255, 232, 168)))
        {
            float r = 4f + (float)Math.Sin(phase * 1.5f);
            g.FillPolygon(star, new PointF[] {
                new PointF(sx, sy - r), new PointF(sx + r * 0.35f, sy - r * 0.35f), new PointF(sx + r, sy),
                new PointF(sx + r * 0.35f, sy + r * 0.35f), new PointF(sx, sy + r), new PointF(sx - r * 0.35f, sy + r * 0.35f),
                new PointF(sx - r, sy), new PointF(sx - r * 0.35f, sy - r * 0.35f) });
        }
        // V10 state label pill
        string label = StateLabel(State);
        SizeF ts = g.MeasureString(label, stateFont);
        float pw = Math.Max(46f, ts.Width + 14f), ph = 19f;
        RectangleF pill = new RectangleF((Width - pw) / 2f, 5f, pw, ph);
        using (GraphicsPath pp = new GraphicsPath())
        {
            float rr = 9f;
            pp.AddArc(pill.X, pill.Y, rr * 2, rr * 2, 180, 90);
            pp.AddArc(pill.Right - rr * 2, pill.Y, rr * 2, rr * 2, 270, 90);
            pp.AddArc(pill.Right - rr * 2, pill.Bottom - rr * 2, rr * 2, rr * 2, 0, 90);
            pp.AddArc(pill.X, pill.Bottom - rr * 2, rr * 2, rr * 2, 90, 90);
            pp.CloseFigure();
            Color fill = State == "remind" ? Color.FromArgb(235, 120, 70, 30) : Color.FromArgb(225, 26, 26, 52);
            Color edge = State == "remind" ? Color.FromArgb(245, 255, 196, 120) : (State == "happy" ? Color.FromArgb(240, 140, 230, 170) : Color.FromArgb(220, 150, 138, 255));
            using (SolidBrush sb = new SolidBrush(fill)) g.FillPath(sb, pp);
            using (Pen pen = new Pen(edge, 1.2f)) g.DrawPath(pen, pp);
        }
        using (SolidBrush tb = new SolidBrush(Color.FromArgb(245, 244, 242, 255)))
            g.DrawString(label, stateFont, tb, pill.X + (pill.Width - ts.Width) / 2f, pill.Y + (pill.Height - ts.Height) / 2f - 0.5f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { timer.Dispose(); if (art != null) art.Dispose(); try { stateFont.Dispose(); } catch { } }
        base.Dispose(disposing);
    }

    // ---- global hotkeys
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyHotkeys(App.Store != null ? App.Store.LoadSettings() : null);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312)
        {
            int id = m.WParam.ToInt32();
            if (id == HK_CAPTURE || id == HK_SELECTION) { BeginInvoke((MethodInvoker)delegate { App.ShowCapture(); }); return; }
        }
        base.WndProc(ref m);
    }

    public void ApplyHotkeys(Dictionary<string, object> settings)
    {
        if (IsHandleCreated)
        {
            UnregisterHotKey(Handle, HK_CAPTURE);
            UnregisterHotKey(Handle, HK_SELECTION);
        }
        Dictionary<string, object> sc = settings != null ? MiniJson.Obj(settings.ContainsKey("shortcuts") ? settings["shortcuts"] : null) : null;
        string cap = sc != null ? MiniJson.Str(sc, "capture", "Alt+Q") : "Alt+Q";
        string sel = sc != null ? MiniJson.Str(sc, "selection", "Alt+Shift+S") : "Alt+Shift+S";
        if (string.IsNullOrWhiteSpace(cap)) cap = "Alt+Q";
        if (string.IsNullOrWhiteSpace(sel)) sel = "Alt+Shift+S";
        int mod, vk;
        CaptureHotkeyOk = !IsHandleCreated || (ParseHotkey(cap, out mod, out vk) && RegisterHotKey(Handle, HK_CAPTURE, mod, vk));
        SelectionHotkeyOk = !IsHandleCreated || (ParseHotkey(sel, out mod, out vk) && RegisterHotKey(Handle, HK_SELECTION, mod, vk));
        HotkeyMessage = CaptureHotkeyOk ? "快捷键已生效：" + cap : "快捷键 " + cap + " 被其他程序占用，可在托盘或按钮中截图";
    }

    static bool ParseHotkey(string text, out int mod, out int vk)
    {
        mod = 0x4000; vk = 0;
        string[] parts = (text ?? "").Split('+');
        if (parts.Length == 0) return false;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            string m = parts[i].Trim().ToLowerInvariant();
            if (m == "alt") mod |= 0x0001;
            else if (m == "ctrl" || m == "control") mod |= 0x0002;
            else if (m == "shift") mod |= 0x0004;
            else if (m == "win") mod |= 0x0008;
        }
        string key = parts[parts.Length - 1].Trim();
        if (key.Length == 0) return false;
        if (key.Length == 1)
        {
            char c = char.ToUpperInvariant(key[0]);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) { vk = (int)c; return true; }
            return false;
        }
        try { vk = (int)Enum.Parse(typeof(Keys), key, true); return vk != 0; }
        catch { return false; }
    }
}