using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

/// <summary>Main borderless workbench window hosting the Vue app.</summary>
class WorkbenchForm : Form
{
    public readonly StudyStore Store;
    public WebView2 Web;
    public bool Ready;
    readonly Queue<Dictionary<string, object>> pending = new Queue<Dictionary<string, object>>();
    public bool AllowClose;

    public WorkbenchForm(StudyStore store)
    {
        Store = store;
        FormBorderStyle = FormBorderStyle.None;
        Text = "星月学习工作台";
        BackColor = Color.FromArgb(12, 14, 24);
        Padding = new Padding(5);
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1500, 940);
        MaximizedBounds = Screen.PrimaryScreen.WorkingArea;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(980, 640);
        DoubleBuffered = true;
        Icon = App.AppIcon;
        Web = new WebView2();
        Web.Dock = DockStyle.Fill;
        Web.AllowExternalDrop = true;
        Web.DefaultBackgroundColor = Color.FromArgb(16, 18, 28);
        Controls.Add(Web);
        Shown += async delegate
        {
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            await InitWeb();
        };
        Resize += delegate { if (WindowState == FormWindowState.Maximized) MaximizedBounds = Screen.FromControl(this).WorkingArea; };
    }

    async Task InitWeb()
    {
        try
        {
            CoreWebView2 core = await WebCore.InitAsync(Web, Store);
            core.WebMessageReceived += delegate(object s, CoreWebView2WebMessageReceivedEventArgs e)
            {
                App.Receive(Web, WebCore.ReadMessage(e), this);
            };
            core.NavigationCompleted += delegate
            {
                Ready = true;
                FlushEvents();
            };
            core.Navigate(WebCore.BaseUrl);
        }
        catch (Exception ex)
        {
            MessageBox.Show("WebView2 初始化失败。\n请确认已安装 Microsoft Edge WebView2 Runtime。\n\n" + ex.Message, "星月学习工作台", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public void PostEvent(string name, object payload)
    {
        Dictionary<string, object> msg = new Dictionary<string, object>();
        msg["event"] = name; msg["payload"] = payload;
        if (Ready && Web.CoreWebView2 != null) { Web.CoreWebView2.PostWebMessageAsJson(MiniJson.Write(msg)); return; }
        // 异常路径（WebView2 初始化失败、Ready 长期为 false）下队列加上界，丢弃最旧事件，避免无界增长。
        if (pending.Count >= 200) pending.Dequeue();
        pending.Enqueue(msg);
    }

    void FlushEvents()
    {
        while (pending.Count > 0 && Web.CoreWebView2 != null)
        {
            Dictionary<string, object> msg = pending.Dequeue();
            Web.CoreWebView2.PostWebMessageAsJson(MiniJson.Write(msg));
        }
    }

    public void ShowWorkbench()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!AllowClose && !App.Exiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }

    const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084 && WindowState != FormWindowState.Maximized)
        {
            int lp = m.LParam.ToInt32();
            // 第二块/负坐标显示器上 LPARAM 高低字需按有符号 short 还原，否则边缘命中会判成超大正数而失效
            int px = unchecked((short)(lp & 0xFFFF));
            int py = unchecked((short)((lp >> 16) & 0xFFFF));
            Point p = PointToClient(new Point(px, py));
            int mrg = 6;
            bool left = p.X <= mrg, right = p.X >= Width - mrg, top = p.Y <= mrg, bottom = p.Y >= Height - mrg;
            if (left || right || top || bottom)
            {
                if (left && top) { m.Result = (IntPtr)HTTOPLEFT; return; }
                if (right && top) { m.Result = (IntPtr)HTTOPRIGHT; return; }
                if (left && bottom) { m.Result = (IntPtr)HTBOTTOMLEFT; return; }
                if (right && bottom) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
                if (left) { m.Result = (IntPtr)HTLEFT; return; }
                if (right) { m.Result = (IntPtr)HTRIGHT; return; }
                if (top) { m.Result = (IntPtr)HTTOP; return; }
                m.Result = (IntPtr)HTBOTTOM; return;
            }
        }
        base.WndProc(ref m);
    }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    public void BeginDrag()
    {
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, 0x0002, 0);
    }

    public void ToggleMaximize()
    {
        if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
        else { MaximizedBounds = Screen.FromControl(this).WorkingArea; WindowState = FormWindowState.Maximized; }
    }

    public async Task<Dictionary<string, object>> ExportPdfToFile(string title)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        using (SaveFileDialog d = new SaveFileDialog())
        {
            d.Filter = "PDF 文档|*.pdf";
            d.FileName = SafeName(title, "星月笔记") + ".pdf";
            if (d.ShowDialog(this) != DialogResult.OK) { res["ok"] = false; res["canceled"] = true; return res; }
            try
            {
                bool ok = await Web.CoreWebView2.PrintToPdfAsync(d.FileName, null);
                res["ok"] = ok;
                if (ok) res["path"] = d.FileName; else res["error"] = "PDF 生成失败";
            }
            catch (Exception ex) { res["ok"] = false; res["error"] = ex.Message; }
        }
        return res;
    }

    public static string SafeName(string name, string fallback)
    {
        string s = string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Length > 60 ? s.Substring(0, 60) : s;
    }
}

/// <summary>Compact floating window for WPS screenshot capture (loads index.html?capture=1).</summary>
class CaptureForm : Form
{
    public readonly StudyStore Store;
    public WebView2 Web;
    public bool Ready;
    bool autoSnipDone;
    bool autoSnipArmed;
    readonly Timer autoTimer = new Timer();

    readonly bool assistant;
    bool isMini;
    bool isCollapsed;
    bool normalBoundsAssigned;
    Rectangle normalBounds = Rectangle.Empty;
    bool suppressViewEvent;
    readonly Timer viewDebounce = new Timer();

    public bool IsAssistantMini { get { return isMini; } }

    // 统一互斥视图：normal / mini / collapsed / maximized
    public string CurrentAssistantView
    {
        get
        {
            if (WindowState == FormWindowState.Maximized) return "maximized";
            if (isMini) return "mini";
            if (isCollapsed) return "collapsed";
            return "normal";
        }
    }

    public CaptureForm(StudyStore store, bool quick = false)
    {
        assistant = quick;
        Store = store;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = true;
        Text = "星月 · 题目截图";
        StartPosition = FormStartPosition.Manual;
        Size = new Size(560, 700);
        if (assistant) {
            FormBorderStyle = FormBorderStyle.Sizable;
            Text = "星月 · AI 解题与用量";
            MinimumSize = new Size(380, 450);
            Size = new Size(490, 690);
            MaximizeBox = true;
            StartPosition = FormStartPosition.Manual;
        }
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(16, 18, 28);
        Icon = App.AppIcon;
        Web = new WebView2();
        Web.Dock = DockStyle.Fill;
        Web.AllowExternalDrop = true;
        Web.DefaultBackgroundColor = Color.FromArgb(16, 18, 28);
        Controls.Add(Web);
        autoTimer.Interval = 520;
        autoTimer.Tick += delegate { autoTimer.Stop(); if (autoSnipArmed) { autoSnipArmed = false; App.DoCaptureSnip(this); } };
        viewDebounce.Interval = 180;
        viewDebounce.Tick += delegate { viewDebounce.Stop(); NotifyView(); };
        Resize += OnAssistantLayout;
        Shown += async delegate { await InitWeb(); };
        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (!App.Exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                if (assistant) SaveAssistantBounds();
                Hide();
                autoTimer.Stop(); autoSnipArmed = false;
                if (!assistant && Ready) WebCore.SendEvent(Web, "capturePaused", null);
            }
        };
    }

    async Task InitWeb()
    {
        try
        {
            CoreWebView2 core = await WebCore.InitAsync(Web, Store);
            core.WebMessageReceived += delegate(object s, CoreWebView2WebMessageReceivedEventArgs e)
            {
                App.Receive(Web, WebCore.ReadMessage(e), this);
            };
            core.NavigationCompleted += delegate
            {
                Ready = true;
                if (!assistant && !autoSnipDone && Visible) { autoSnipDone = true; ArmAutoSnip(); }
            };
            core.Navigate(assistant ? WebCore.BaseUrl + "?ask=1" : WebCore.CaptureUrl);
        }
        catch (Exception ex)
        {
            MessageBox.Show("截图窗口初始化失败：" + ex.Message, "星月", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public void PositionNearCorner()
    {
        Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        if (Height > wa.Height) Height = wa.Height;
        int x = Math.Max(wa.Left + 20, wa.Right - Width - 30);
        int y = Math.Max(wa.Top, wa.Top + (wa.Height - Height) / 2 - 30);
        Location = new Point(x, y);
    }

    // V11.4.1：AI 解题浮窗记住上次拖动后的位置和大小；窗口在屏幕外时自动拉回可见区域。
    public void RestoreAssistantBounds()
    {
        if (!assistant) { PositionNearCorner(); return; }
        isMini = false;
        isCollapsed = false;
        normalBoundsAssigned = false;
        normalBounds = Rectangle.Empty;
        MinimumSize = new Size(380, 450);
        try
        {
            Dictionary<string, object> settings = Store.LoadSettings();
            Dictionary<string, object> b = MiniJson.Obj(settings.ContainsKey("assistantBounds") ? settings["assistantBounds"] : null);
            if (b != null && b.ContainsKey("x") && b.ContainsKey("y") && b.ContainsKey("w") && b.ContainsKey("h"))
            {
                int x = Convert.ToInt32(b["x"]), y = Convert.ToInt32(b["y"]);
                int w = Math.Max(MinimumSize.Width, Convert.ToInt32(b["w"]));
                int h = Math.Max(MinimumSize.Height, Convert.ToInt32(b["h"]));
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                Rectangle probe = new Rectangle(x, y, w, h);
                foreach (Screen sc in Screen.AllScreens)
                {
                    if (sc.WorkingArea.IntersectsWith(probe)) { wa = sc.WorkingArea; break; }
                }
                w = Math.Min(w, wa.Width); h = Math.Min(h, wa.Height);
                x = Math.Max(wa.Left, Math.Min(x, wa.Right - w));
                y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - h));
                WindowState = FormWindowState.Normal;
                Bounds = new Rectangle(x, y, w, h);
                return;
            }
        }
        catch { }
        PositionNearCorner();
    }

    // 统一视图状态机：mode = normal / mini / collapsed / maximized，互斥切换。
    public void SetAssistantView(string mode)
    {
        if (!assistant) return;
        mode = string.IsNullOrWhiteSpace(mode) ? "normal" : mode.Trim().ToLowerInvariant();
        try
        {
            suppressViewEvent = true;
            switch (mode)
            {
                case "mini": EnterMini(); break;
                case "collapsed": EnterCollapsed(); break;
                case "maximized": EnterMaximized(); break;
                default: EnterNormal(); break;
            }
        }
        catch { }
        finally
        {
            suppressViewEvent = false;
            NotifyView();
        }
    }

    // 兼容旧调用：迷你开关。
    public void SetAssistantMini(bool mini) { SetAssistantView(mini ? "mini" : "normal"); }

    // 兼容旧调用：最大化 / 还原切换。
    public void ToggleAssistantMaximize()
    {
        if (!assistant) return;
        SetAssistantView(WindowState == FormWindowState.Maximized ? "normal" : "maximized");
    }

    void CaptureNormalBounds()
    {
        if (WindowState == FormWindowState.Normal)
        {
            normalBounds = Bounds;
            normalBoundsAssigned = true;
            SaveAssistantBounds(); // 迷你/收起态不覆盖正常 bounds，进入时先落盘
        }
    }

    void RestoreNormalBounds()
    {
        MinimumSize = new Size(380, 450);
        WindowState = FormWindowState.Normal;
        if (!normalBoundsAssigned || normalBounds.IsEmpty)
        {
            RestoreAssistantBounds();
        }
        else
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int w = Math.Max(MinimumSize.Width, Math.Min(normalBounds.Width, wa.Width));
            int h = Math.Max(MinimumSize.Height, Math.Min(normalBounds.Height, wa.Height));
            int x = Math.Max(wa.Left, Math.Min(normalBounds.X, wa.Right - w));
            int y = Math.Max(wa.Top, Math.Min(normalBounds.Y, wa.Bottom - h));
            Bounds = new Rectangle(x, y, w, h);
            normalBoundsAssigned = false;
            normalBounds = Rectangle.Empty;
        }
    }

    void EnterNormal()
    {
        isMini = false;
        isCollapsed = false;
        RestoreNormalBounds();
    }

    void EnterMini()
    {
        if (WindowState == FormWindowState.Maximized) RestoreNormalBounds();
        CaptureNormalBounds();
        isCollapsed = false;
        isMini = true;
        WindowState = FormWindowState.Normal;
        MinimumSize = new Size(380, 168);
        Rectangle wa = Screen.FromControl(this).WorkingArea;
        int w = Math.Max(MinimumSize.Width, Math.Min(Width, wa.Width));
        int h = 168;
        int x = Math.Max(wa.Left, Math.Min(Left, wa.Right - w));
        int y = wa.Bottom - h; // 贴工作区底部，保留当前横向位置
        Bounds = new Rectangle(x, y, w, h);
    }

    void EnterCollapsed()
    {
        if (WindowState == FormWindowState.Maximized || isMini) RestoreNormalBounds();
        CaptureNormalBounds();
        isMini = false;
        isCollapsed = true;
        WindowState = FormWindowState.Normal;
        MinimumSize = new Size(380, 128);
        Rectangle wa = Screen.FromControl(this).WorkingArea;
        int w = Math.Max(MinimumSize.Width, Math.Min(Width, wa.Width));
        int h = 128;
        int x = Math.Max(wa.Left, Math.Min(Left, wa.Right - w));
        int y = Math.Max(wa.Top, Math.Min(Top, wa.Bottom - h));
        Bounds = new Rectangle(x, y, w, h);
    }

    void EnterMaximized()
    {
        // 保留 normalBounds 供还原；先退出 mini/collapsed 标记
        isMini = false;
        isCollapsed = false;
        MinimumSize = new Size(380, 450);
        MaximizedBounds = Screen.FromControl(this).WorkingArea;
        WindowState = FormWindowState.Maximized;
    }

    void OnAssistantLayout(object sender, EventArgs e)
    {
        if (!assistant || suppressViewEvent) return;
        viewDebounce.Stop();
        viewDebounce.Start();
    }

    void NotifyView()
    {
        if (!assistant || !Ready || Web == null || Web.CoreWebView2 == null) return;
        try
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["mode"] = CurrentAssistantView;
            WebCore.SendEvent(Web, "assistantView", msg);
        }
        catch { }
    }

    public void SaveAssistantBounds()
    {
        if (!assistant || !Visible || WindowState != FormWindowState.Normal || isMini || isCollapsed) return;
        try
        {
            Dictionary<string, object> bounds = new Dictionary<string, object>();
            bounds["x"] = Left; bounds["y"] = Top; bounds["w"] = Width; bounds["h"] = Height;
            Dictionary<string, object> patch = new Dictionary<string, object>();
            patch["assistantBounds"] = bounds;
            Store.SaveSettings(patch);
        }
        catch { }
    }

    public void ArmAutoSnip()
    {
        autoSnipArmed = true;
        autoTimer.Stop();
        autoTimer.Start();
    }
}