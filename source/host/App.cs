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
    public static CaptureForm Capture, Assistant;
    public static PetForm Pet;
    public static NotifyIcon Tray;
    public static Icon AppIcon;
    public static bool Exiting;
    static List<object> captureShots = new List<object>();
    static ToolStripMenuItem petToggleItem;
    static ToolStripMenuItem petPassThroughItem;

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
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e) { try { System.Diagnostics.Trace.WriteLine("[pet/ui] " + e.Exception); } catch { } };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { try { System.Diagnostics.Trace.WriteLine("[unhandled] " + e.ExceptionObject); } catch { } };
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
            Pet.ApplySettings(Store.LoadSettings());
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
        try { if (Capture != null) Capture.Close(); if (Assistant != null) Assistant.Close(); } catch { }
        try { if (Pet != null && !Pet.IsDisposed) Pet.Close(); } catch { }
        try { if (MainWin != null) { MainWin.AllowClose = true; MainWin.Close(); } } catch { }
        Application.ExitThread();
    }

    static void BuildTray()
    {
        Tray = new NotifyIcon();
        Tray.Icon = AppIcon;
        Tray.Text = "星月陪学 · V12.1.0";
        Tray.Visible = true;
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Items.Add("打开学习工作台", null, delegate { MainWin.ShowWorkbench(); });
        menu.Items.Add("问 AI · 解题 / 用量与余额", null, delegate { App.ShowAssistant(); });
        menu.Items.Add("题目截图（Alt+Q）", null, delegate { ShowCapture(); });
        petToggleItem = new ToolStripMenuItem("隐藏桌宠");
        petToggleItem.Click += delegate { TogglePet(); };
        menu.Items.Add(petToggleItem);
        petPassThroughItem = new ToolStripMenuItem("鼠标穿透");
        petPassThroughItem.Click += delegate { if (Pet != null && !Pet.IsDisposed) Pet.TogglePassThroughFromTray(); };
        menu.Items.Add(petPassThroughItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("立即备份数据", null, delegate
        {
            string path; Dictionary<string, object> r = Store.Backup(out path);
            Tray.ShowBalloonTip(2200, "星月陪学", r["ok"] != null && (bool)r["ok"] ? "已备份到 " + path : "备份失败：" + r["error"], ToolTipIcon.Info);
        });
        menu.Items.Add("打开数据目录", null, delegate { OpenDir(Store.Root); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出星月", null, delegate { Exit(); });
        menu.Opening += delegate
        {
            if (petToggleItem != null) petToggleItem.Text = Pet != null && Pet.Visible ? "隐藏桌宠" : "显示桌宠";
            if (petPassThroughItem != null) petPassThroughItem.Checked = Pet != null && !Pet.IsDisposed && Pet.PassThroughEnabled;
        };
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
        try { using (Process p = Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true })) { } } catch { }
    }

    public static void ShowAssistant()
    {
        if (Assistant == null || Assistant.IsDisposed) Assistant = new CaptureForm(Store, true);
        if (!Assistant.Visible)
        {
            if (Assistant.WindowState == FormWindowState.Minimized) Assistant.WindowState = FormWindowState.Normal;
            Assistant.RestoreAssistantBounds();
            Assistant.Show();
        }
        else if (Assistant.WindowState == FormWindowState.Minimized) Assistant.WindowState = FormWindowState.Normal;
        Assistant.Activate();
        Assistant.BringToFront();
        if (Assistant.Ready)
        {
            WebCore.SendEvent(Assistant.Web, "assistantFocus", OK());
            Dictionary<string, object> viewState = OK();
            viewState["mode"] = Assistant.CurrentAssistantView;
            viewState["mini"] = Assistant.IsAssistantMini;
            WebCore.SendEvent(Assistant.Web, "assistantView", viewState);
            WebCore.SendEvent(Assistant.Web, "assistantMini", viewState);
        }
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
                string name = "snip_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".png";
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
                        // V11.5：二轮只保留 forceEnhance，不再 forceExternal/forceFormula，避免绕过档位单引擎与公式复核开关（口径同 Ocr.cs 二轮）
                        try { System.Threading.Thread.Sleep(500); doc = OcrReader.ReadFileEx(full, false, false, true); } catch { }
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
            if (method == "aiTaskAsync" || method == "aiUsage" || method == "ocrForAsk" || method == "ocrAsset")
            {
                // V10.3-M：AI 学习整理（重点/关联/易错/自测/错题）在后台线程执行，不阻塞 UI 与 WebView 消息泵
                TaskScheduler ui = TaskScheduler.FromCurrentSynchronizationContext();
                Task.Run(delegate {
                    if (method == "aiUsage") return AiBridge.Usage(Store, p);
                    if (method == "ocrForAsk") {
                        string name = Path.GetFileName(St(p, "rel", ""));
                        if (string.IsNullOrEmpty(name)) throw new InvalidDataException("请选择图片");
                        return OcrPayload(OcrReader.ReadFileAuto(Path.Combine(Store.AssetsDir, name)));
                    }
                    if (method == "ocrAsset") return OcrAsset(p);
                    return AiBridge.Task(Store, p);
                }).ContinueWith(delegate(Task<Dictionary<string, object>> t)
                {
                    try
                    {
                        if (t.IsFaulted)
                        {
                            string inner = t.Exception != null && t.Exception.InnerException != null ? t.Exception.InnerException.Message : "";
                            WebCore.SendResult(web, id, null, AsyncFailMessage(method, inner));
                        }
                        else if (t.IsCanceled) WebCore.SendResult(web, id, null, AsyncCancelMessage(method));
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

    static Dictionary<string, object> FailPet()
    {
        Dictionary<string, object> d = new Dictionary<string, object>(); d["ok"] = false; d["error"] = "桌宠未就绪"; return d;
    }

    static string AsyncFailMessage(string method, string inner)
    {
        string baseMsg;
        switch (method)
        {
            case "aiUsage": baseMsg = "用量查询失败"; break;
            case "ocrForAsk": baseMsg = "图片识别失败"; break;
            default: baseMsg = "AI 整理失败"; break;
        }
        return string.IsNullOrEmpty(inner) ? baseMsg : baseMsg + "：" + inner;
    }

    static string AsyncCancelMessage(string method)
    {
        return method == "aiUsage" ? "用量查询已取消" : method == "ocrForAsk" ? "图片识别已取消" : "AI 整理已取消";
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
            r["selectedEngine"] = doc.SelectedEngine;
            r["externalEngine"] = doc.ExternalEngine; r["externalOcrError"] = doc.ExternalOcrError;
            r["externalFormulaEngine"] = doc.ExternalFormulaEngine; r["externalFormulaError"] = doc.ExternalFormulaError;
            r["externalForced"] = doc.ExternalForced; r["externalEnhanced"] = doc.ExternalEnhanced;
            // V11.5：实际引擎链路、降级原因与全局开关状态回传前端，便于验收排错
            r["chain"] = doc.Chain; r["formulaEngineUsed"] = doc.FormulaEngineUsed; r["globalFormula"] = doc.GlobalFormula;
            r["imgW"] = doc.ImgW; r["imgH"] = doc.ImgH;
            List<object> lines = new List<object>();
            if (doc.ImgW > 0 && doc.ImgH > 0 && doc.LayoutLines != null)
            {
                foreach (OcrTextLine ln in doc.LayoutLines)
                {
                    if (ln == null || string.IsNullOrWhiteSpace(ln.Text)) continue;
                    Dictionary<string, object> lm = new Dictionary<string, object>();
                    lm["text"] = ln.Text;
                    lm["x"] = Math.Round(ln.X / doc.ImgW, 4);
                    lm["y"] = Math.Round(ln.Y / doc.ImgH, 4);
                    lm["w"] = Math.Round(ln.W / doc.ImgW, 4);
                    lm["h"] = Math.Round(ln.H / doc.ImgH, 4);
                    lm["col"] = ln.Col;
                    lines.Add(lm);
                }
            }
            r["lines"] = lines;
            List<object> figs = new List<object>();
            if (doc.Figures != null)
            {
                foreach (double[] fb in doc.Figures)
                {
                    if (fb == null || fb.Length < 4) continue;
                    Dictionary<string, object> fm = new Dictionary<string, object>();
                    fm["x"] = fb[0]; fm["y"] = fb[1]; fm["w"] = fb[2]; fm["h"] = fb[3];
                    figs.Add(fm);
                }
            }
            r["figures"] = figs;
            // V11.3.6：2×2 公式选项组（归一化坐标）；前端按组匹配题块并裁出原卷选项图
            List<object> ogroups = new List<object>();
            if (doc.ImgW > 0 && doc.ImgH > 0 && doc.OptionGroups != null)
            {
                foreach (OcrOptionGroup og in doc.OptionGroups)
                {
                    if (og == null || og.Options == null || og.Options.Count < 2) continue;
                    double iw = doc.ImgW, ih = doc.ImgH;
                    Dictionary<string, object> gm = new Dictionary<string, object>();
                    gm["x"] = Math.Round(og.X / iw, 4); gm["y"] = Math.Round(og.Y / ih, 4);
                    gm["w"] = Math.Round(og.W / iw, 4); gm["h"] = Math.Round(og.H / ih, 4);
                    gm["formula"] = og.Formula;
                    List<object> olist = new List<object>();
                    foreach (OcrOptionRegion or in og.Options)
                    {
                        if (or == null || string.IsNullOrEmpty(or.Key)) continue;
                        Dictionary<string, object> om = new Dictionary<string, object>();
                        om["key"] = or.Key;
                        om["latex"] = or.Latex ?? "";
                        om["x"] = Math.Round(or.X / iw, 4); om["y"] = Math.Round(or.Y / ih, 4);
                        om["w"] = Math.Round(or.W / iw, 4); om["h"] = Math.Round(or.H / ih, 4);
                        olist.Add(om);
                    }
                    if (olist.Count >= 2) { gm["options"] = olist; ogroups.Add(gm); }
                }
            }
            r["optionGroups"] = ogroups;
            // V11.3.7：分段函数等公式块（归一化区域 + LaTeX）
            List<object> fblocks = new List<object>();
            if (doc.ImgW > 0 && doc.ImgH > 0 && doc.FormulaBlocks != null)
            {
                foreach (OcrFormulaBlock fb in doc.FormulaBlocks)
                {
                    if (fb == null || string.IsNullOrEmpty(fb.Latex)) continue;
                    Dictionary<string, object> fm = new Dictionary<string, object>();
                    fm["x"] = Math.Round(fb.X / doc.ImgW, 4); fm["y"] = Math.Round(fb.Y / doc.ImgH, 4);
                    fm["w"] = Math.Round(fb.W / doc.ImgW, 4); fm["h"] = Math.Round(fb.H / doc.ImgH, 4);
                    fm["latex"] = fb.Latex;
                    fblocks.Add(fm);
                }
            }
            r["formulaBlocks"] = fblocks;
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
        m["version"] = "V12.1.0";
        RecognitionPolicy rp = RecognitionPolicy.Load(Store);
        List<object> modules = new List<object>();
        Dictionary<string, object>[] mods = new Dictionary<string, object>[] {
            new Dictionary<string, object>{{"id","M1"},{"name","文字与版面识别"},{"status","已接入（本地 PP-OCRv6 medium 主引擎 + Windows OCR 兜底 + UnsharpMask 增强 + 11 学科版面分析 + 可选外部 OCR 对照/兜底）"},{"mode","本地 PP-OCRv6 优先（全入口）"},{"note","所有 OCR 入口（扫描 PDF fast 链路、截图、Alt+Q、拍照、PDF 单页）统一本地 PP-OCRv6 medium→small→v4 回退；v6 失败/空/乱码时才走 Windows OCR 多版本；外部 OCR 仅作对照/兜底，不再优先"}},
            new Dictionary<string, object>{{"id","M2"},{"name","数学与化学公式识别"},{"status","已接入（化学表达式解析器 + 12 学科规则回退 + 外部 pix2tex 候选复核）"},{"mode","本地规则引擎 + 可选外部公式接口"},{"note","公式候选与规则候选合并、不覆盖原文；外部服务支持 pix2tex 按需安装"}},
            new Dictionary<string, object>{{"id","M3"},{"name","手写内容识别"},{"status","已接入（原始笔迹特征 + 选区识别 + Windows OCR 回退 + 外部 TrOCR 接口 + 字符纠错校准）"},{"mode","按需；仅用户点击后识别"},{"note","原始笔迹永不修改；低置信度标记待确认；TrOCR 可通过外部服务按需安装"}},
            new Dictionary<string, object>{{"id","M4"},{"name","学习状态检测"},{"status","已接入（规则分类+3尺度特征+HMM+个人校准）"},{"mode","后台低频（频率随识别模式变化）；视觉信号接口默认关闭"},{"note","摄像头采集/MediaPipe/YOLO 未内置；视觉信号经本地 vision_signal.json 提供"}},
            new Dictionary<string, object>{{"id","M5"},{"name","笔记整理与知识关联"},{"status","已接入（12 学科知识画像 + 章节推断 + 本地语义向量 + 题目结构分析 + 50+ 条知识规则）"},{"mode","按需；本地 SQLite 向量索引，BGE 外部接口可选"},{"note","本地哈希向量可离线运行；BGE 可经外部服务 embed 接口升级；DeepSeek/Ollama/LM Studio 用于笔记助手与原题解析"}},
            new Dictionary<string, object>{{"id","M6"},{"name","多模型置信度融合"},{"status","已接入（加权融合 + 反馈校准 + Brier 温度缩放 + 模型共识度/分歧度）"},{"mode","本地概率校准"},{"note","阈值 95/85/70%；Brier 可靠性统计与反馈保存在本机 SQLite meta"}}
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
        try { m["subjectRules"] = new Dictionary<string, object>{{"count", QuestionAnalyzer.RuleCount()},{"subjects", QuestionAnalyzer.SubjectCoverage()},{"version","V12.1.0"}}; } catch { }
        m["localModels"] = new Dictionary<string, object>{
            {"offlineEngine","12 学科离线整理 + 错题追问脚手架 + 学科变式题"},
            {"llmProviders",new List<object>{"ollama","lmstudio"}},
            {"presets",new List<object>{"qwen2.5:7b","qwen2.5:14b","deepseek-r1:14b","qwen2.5:32b","qwen2.5-14b-instruct(LM Studio)"}},
            {"setupHelper","source/services/setup_local_llm.py"}
        };
        try { m["semantic"] = NoteSemantics.Status(Store); } catch (Exception ex) { m["semantic"] = new Dictionary<string, object>{{"ok",false},{"error",ex.Message}}; }
        return m;
    }

    static string St(Dictionary<string, object> p, string k, string def) { return MiniJson.Str(p, k, def); }

    static Dictionary<string, object> OcrAsset(Dictionary<string, object> p)
    {
        string rel = St(p, "rel", "");
        string name = Path.GetFileName(rel);
        string file = Path.Combine(Store.AssetsDir, name);
        if (!File.Exists(file)) { Dictionary<string, object> nf = new Dictionary<string, object>(); nf["ok"] = false; nf["text"] = ""; return nf; }
        // V11.5：公式 / LaTeX 识别是全局策略，不再由调用方逐次传参决定是否走公式链路；
        // forceExternal/forceFormula/forceEnhance 仅作为额外加成，不能关闭全局识别（用户在设置里显式关闭除外）。
        bool forceExt = PBool(p, "forceExternal", false);
        bool forceFormula = PBool(p, "forceFormula", forceExt);
        bool forceEnhance = PBool(p, "forceEnhance", forceExt);
        bool pdfPage = PBool(p, "pdfPage", false);
        bool fast = PBool(p, "fast", false);
        OcrDoc doc = fast ? OcrReader.ReadFileFastLayout(file, pdfPage, forceEnhance)
            : OcrReader.ReadFileAutoLayout(file, pdfPage, forceExt, forceFormula, forceEnhance);
        return OcrPayload(doc);
    }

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
            case "saveSettings":
            {
                Dictionary<string, object> saved = Store.SaveSettings(MiniJson.Obj(p.ContainsKey("settings") ? p["settings"] : null));
                try { if (Pet != null && !Pet.IsDisposed) Pet.ApplySettings(Store.LoadSettings()); } catch { }
                return saved;
            }
            case "petSetAvatar":
            {
                string error = "";
                string ok = Pet != null ? Pet.SetAvatarFromBase64(St(p, "dataBase64", ""), out error) : null;
                Dictionary<string, object> r = OK();
                r["ok"] = ok != null;
                if (ok == null) r["error"] = error;
                return r;
            }
            case "petGetAvatar":
            {
                string raw = "";
                try { raw = Store.GetMeta("pet.avatar") ?? ""; } catch { }
                Dictionary<string, object> r = OK();
                r["avatar"] = raw;
                r["hasCustom"] = !string.IsNullOrEmpty(raw);
                return r;
            }
            case "petResetAvatar":
            {
                try { Store.SetMeta("pet.avatar", ""); } catch { }
                if (Pet != null && !Pet.IsDisposed) Pet.ResetAvatar();
                return OK();
            }
            case "petApplyPatch": return (Pet != null && !Pet.IsDisposed) ? Pet.PetApplyPatch(p) : FailPet();
            case "petResetDefaults": return (Pet != null && !Pet.IsDisposed) ? Pet.PetResetDefaults(p) : FailPet();
            case "petGetState": return (Pet != null && !Pet.IsDisposed) ? Pet.PetGetState(p) : FailPet();
            case "petAction": return (Pet != null && !Pet.IsDisposed) ? Pet.PetAction(p) : FailPet();
            case "petFeed": return (Pet != null && !Pet.IsDisposed) ? Pet.PetFeed(p) : FailPet();
            case "petSleep": return (Pet != null && !Pet.IsDisposed) ? Pet.PetSleep(p) : FailPet();
            case "petFocus": return (Pet != null && !Pet.IsDisposed) ? Pet.PetFocus(p) : FailPet();
            case "petLedger": return (Pet != null && !Pet.IsDisposed) ? Pet.PetLedger(p) : FailPet();
            case "petListPacks": return (Pet != null && !Pet.IsDisposed) ? Pet.PetListPacks(p) : FailPet();
            case "petImportPack": return (Pet != null && !Pet.IsDisposed) ? Pet.PetImportPack(p) : FailPet();
            case "petRemovePack": return (Pet != null && !Pet.IsDisposed) ? Pet.PetRemovePack(p) : FailPet();
            case "petSetPack": return (Pet != null && !Pet.IsDisposed) ? Pet.PetSetPack(p) : FailPet();
            case "petGetPackPreview": return (Pet != null && !Pet.IsDisposed) ? Pet.PetGetPackPreview(p) : FailPet();
            case "petGetLines": return (Pet != null && !Pet.IsDisposed) ? Pet.PetGetLines(p) : FailPet();
            case "petSetLines": return (Pet != null && !Pet.IsDisposed) ? Pet.PetSetLines(p) : FailPet();
            case "petTriggerLine": return (Pet != null && !Pet.IsDisposed) ? Pet.PetTriggerLine(p) : FailPet();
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
            case "ocrAsset": return OcrAsset(p);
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
                if (Pet == null || Pet.IsDisposed) return FailPet();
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
            case "toggleMaximize":
                if (source is WorkbenchForm) ((WorkbenchForm)source).ToggleMaximize();
                else if (source is CaptureForm) ((CaptureForm)source).ToggleAssistantMaximize();
                return OK();
            case "closeWindow":
                if (source is WorkbenchForm) ((WorkbenchForm)source).Hide();
                return OK();
            case "closeAssistant":
                if (Assistant != null) { Assistant.SaveAssistantBounds(); Assistant.Hide(); }
                return OK();
            case "setAssistantMini":
            {
                if (Assistant == null || Assistant.IsDisposed) { Dictionary<string, object> dead = OK(); dead["mini"] = false; return dead; }
                bool wantMini = PBool(p, "mini", false);
                // WebView2 消息在 UI 线程派发；若被调度到后台线程，同步 Invoke 回 UI 线程后再读取状态
                if (Assistant.InvokeRequired) Assistant.Invoke((MethodInvoker)delegate { try { Assistant.SetAssistantMini(wantMini); } catch { } });
                else Assistant.SetAssistantMini(wantMini);
                Dictionary<string, object> miniRes = OK();
                miniRes["mini"] = Assistant.IsAssistantMini;
                return miniRes;
            }
            case "setAssistantView":
            {
                if (Assistant == null || Assistant.IsDisposed) { Dictionary<string, object> dead = OK(); dead["view"] = "normal"; return dead; }
                string wantView = St(p, "mode", "normal");
                if (Assistant.InvokeRequired) Assistant.Invoke((MethodInvoker)delegate { try { Assistant.SetAssistantView(wantView); } catch { } });
                else Assistant.SetAssistantView(wantView);
                Dictionary<string, object> viewRes = OK();
                viewRes["view"] = Assistant.CurrentAssistantView;
                return viewRes;
            }
            case "captureHistory":
            {
                List<object> rows = new List<object>();
                foreach (string path in Directory.GetFiles(Store.AssetsDir).OrderByDescending(x => File.GetLastWriteTimeUtc(x))) {
                    string file = Path.GetFileName(path);
                    if (!System.Text.RegularExpressions.Regex.IsMatch(file, @"^(snip|img|asset)_[a-zA-Z0-9_-]+\.(png|jpg|jpeg|webp|bmp|gif)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
                    rows.Add(new Dictionary<string, object> {{"rel","assets/" + file},{"snip",file.StartsWith("snip_")},{"date",File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm:ss")}});
                }
                Dictionary<string,object> hist = OK(); hist["items"] = rows; return hist;
            }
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
                foreach (string k in new string[] { "action", "title", "subject", "subjectManual", "text", "shots", "useAi" })
                    payload[k] = p.ContainsKey(k) ? p[k] : null;
                // 主工作台隐藏或最小化时标记为后台收集：不抢焦点，也不切换用户当前正在看的笔记
                try { payload["background"] = !(MainWin != null && MainWin.Visible && MainWin.WindowState != FormWindowState.Minimized); }
                catch { payload["background"] = true; }
                // Write a durable inbox entry before the WebView handoff, even during shutdown.
                payload["id"] = "capture_" + Guid.NewGuid().ToString("N");
                Dictionary<string, object> saved = Store.SaveInboxItem(payload);
                if (!PBool(saved, "ok", false)) return saved;
                ClearCaptureDraft(false);
                try { if (MainWin != null) MainWin.PostEvent("capture", payload); } catch { /* remains in inbox */ }
                return saved;
            }
            case "captureCancel": ClearCaptureDraft(true); return OK();
            case "captureClose":
                if (Capture != null) Capture.Hide();
                return OK();
            case "createFromCapture": return OK();
        }
        Dictionary<string, object> unknown = OK();
        unknown["ok"] = false;
        unknown["error"] = "unknown method: " + method;
        return unknown;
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
        string name = "asset_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 10) + ext;
        File.Copy(file, Path.Combine(Store.AssetsDir, name), false);
        return name;
    }

    static string ReadTextAuto(string file)
    {
        return DecodeTextAuto(File.ReadAllBytes(file));
    }

    /// <summary>
    /// 纯函数（不依赖 WinForms / 文件 IO）：BOM 识别 + UTF-8/ANSI 可读性择优。
    /// 评分规则见 <see cref="ScoreReadable"/>；UTF-8 保持优先倾向，平分时返回 UTF-8。
    /// </summary>
    internal static string DecodeTextAuto(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0) return "";
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        string utf8 = Encoding.UTF8.GetString(bytes);
        // UTF-8 优先：解码无替换字符即按 UTF-8 返回。
        if (utf8.IndexOf('\uFFFD') < 0) return utf8;
        // 出现替换字符：UTF-8 与系统 ANSI（中文 Windows 为 GBK）两种解码按可读性评分择优。
        string ansi;
        try { ansi = Encoding.Default.GetString(bytes); } catch { return utf8; }
        return ScoreReadable(ansi) >= ScoreReadable(utf8) ? ansi : utf8;
    }

    /// <summary>
    /// 可读性评分：U+FFFD 记 -100，控制字符（除 \t \n \r）记 -20，字母/数字/CJK 记 +1，其余可打印记 +0.1。
    /// 分数越高越可能是正确解码；用于 <see cref="DecodeTextAuto"/> 在 UTF-8 与 ANSI 间择优。
    /// </summary>
    internal static double ScoreReadable(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        double score = 0;
        foreach (char c in s)
        {
            if (c == '\uFFFD') { score -= 100; continue; }
            if (c == '\t' || c == '\n' || c == '\r') continue;
            if (char.IsControl(c)) { score -= 20; continue; }
            if (char.IsLetterOrDigit(c)
                || (c >= 0x4E00 && c <= 0x9FFF)
                || (c >= 0x3000 && c <= 0x303F)
                || (c >= 0xFF00 && c <= 0xFFEF)) score += 1;
            else score += 0.1;
        }
        return score;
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
                Dictionary<string, object> it = null;
                try
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    it = new Dictionary<string, object>();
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
                        string text = ReadTextAuto(file);
                        if (text.Length > 400000) text = text.Substring(0, 400000);
                        it["text"] = text;
                    }
                    items.Add(it);
                }
                catch (Exception ex) { if (it != null) { it["error"] = ex.Message; items.Add(it); } }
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
            string name = "img_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 10) + safeExt;
            File.WriteAllBytes(Path.Combine(Store.AssetsDir, name), bytes);
            res["ok"] = true; res["rel"] = "assets/" + name; return res;
        }
        catch (Exception ex) { res["ok"] = false; res["error"] = ex.Message; return res; }
    }
}
