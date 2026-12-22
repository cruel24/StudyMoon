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
            Point p = PointToClient(new Point((int)m.LParam & 0xFFFF, ((int)m.LParam >> 16) & 0xFFFF));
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

    public CaptureForm(StudyStore store)
    {
        Store = store;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = true;
        Text = "星月 · 题目截图";
        StartPosition = FormStartPosition.Manual;
        Size = new Size(560, 700);
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(16, 18, 28);
        Icon = App.AppIcon;
        Web = new WebView2();
        Web.Dock = DockStyle.Fill;
        Web.DefaultBackgroundColor = Color.FromArgb(16, 18, 28);
        Controls.Add(Web);
        autoTimer.Interval = 520;
        autoTimer.Tick += delegate { autoTimer.Stop(); if (autoSnipArmed) { autoSnipArmed = false; App.DoCaptureSnip(this); } };
        Shown += async delegate { await InitWeb(); };
        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (!App.Exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                App.ClearCaptureDraft(false);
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
                if (!autoSnipDone && Visible) { autoSnipDone = true; ArmAutoSnip(); }
            };
            core.Navigate(WebCore.CaptureUrl);
        }
        catch (Exception ex)
        {
            MessageBox.Show("截图窗口初始化失败：" + ex.Message, "星月", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public void PositionNearCorner()
    {
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        int x = Math.Max(wa.Left + 20, wa.Right - Width - 30);
        int y = Math.Max(wa.Top + 30, wa.Top + (wa.Height - Height) / 2 - 30);
        Location = new Point(x, y);
    }

    public void ArmAutoSnip()
    {
        autoSnipArmed = true;
        autoTimer.Stop();
        autoTimer.Start();
    }
}