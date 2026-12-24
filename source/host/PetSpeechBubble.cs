using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

/// <summary>
/// 桌宠说话气泡（移植上游 dafeiyu-pet「桌宠.py paintEvent」样式）：
/// 白底圆角体块 + 底边居中三角尾巴；思维链心声为灰底斜体、全角括号包裹。
/// 独立无边框置顶 Form，跟随锚点桌宠，不被桌宠自身轮廓裁剪；点击穿透、不抢焦点、不进任务栏。
/// 调用方在 UI 线程调用；构造 / 首次 Show 之前 <see cref="AnchorForm"/> 可能尚未创建句柄，
/// 所有锚点访问均做判空与 IsDisposed 保护。
/// </summary>
public class PetSpeechBubble : Form
{
    // ---- 逻辑像素度量（100% DPI；几何按 k = DeviceDpi / 96 缩放） ----
    const int BaseMaxTextWidth = 240;   // 最大文字宽 240 逻辑 px
    const int BaseSidePad = 12;
    const int BaseTopPad = 8;
    const int BaseBottomPad = 8;
    const float BaseRadius = 10f;       // 圆角 10px
    const float BaseTailHalf = 6f;      // 尾巴半宽（底 12）
    const float BaseTailHeight = 8f;     // 尾巴高 8
    const int BaseGap = 12;             // 与锚点间距
    const int DefaultDurationMs = 2800; // 2.8 秒后自动消失
    const int FollowIntervalMs = 50;    // 内部 Timer 跟随锚点

    // ---- 上游配色 ----
    static readonly Color NormalBackColor = Color.FromArgb(235, 255, 255, 255); // rgba(255,255,255,235)
    static readonly Color InnerBackColor = Color.FromArgb(235, 232, 232, 238); // rgba(232,232,238,235)
    static readonly Color NormalTextColor = Color.FromArgb(255, 0x3C, 0x3C, 0x50); // #3C3C50
    static readonly Color InnerTextColor = Color.FromArgb(255, 0x7D, 0x7D, 0x8A); // #7D7D8A

    float k = 1f;
    string currentText = "";
    bool currentInner;
    bool speaking;
    bool below; // true：气泡在锚点下方，尾巴朝上

    readonly Timer followTimer = new Timer();
    readonly Timer hideTimer = new Timer();

    // 缓存 GDI 对象（随实例 Dispose 释放）。
    readonly Font regularFont = new Font("Microsoft YaHei UI", 11f, FontStyle.Regular, GraphicsUnit.Point);
    readonly Font italicFont = new Font("Microsoft YaHei UI", 11f, FontStyle.Italic, GraphicsUnit.Point);
    readonly SolidBrush normalBack = new SolidBrush(NormalBackColor);
    readonly SolidBrush innerBack = new SolidBrush(InnerBackColor);
    readonly SolidBrush normalText = new SolidBrush(NormalTextColor);
    readonly SolidBrush innerText = new SolidBrush(InnerTextColor);
    readonly StringFormat fmtCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
    readonly GraphicsPath bodyPath = new GraphicsPath();
    readonly GraphicsPath tailPath = new GraphicsPath();

    List<string> wrappedLines = new List<string>();
    int bodyW, bodyH; // 缩放后的体块宽高

    /// <summary>跟随的锚点桌宠 Form。可能为 null / 已释放，访问前必须判空。</summary>
    public Form AnchorForm;

    /// <summary>气泡当前是否正在说话（可见且有文案）；隐藏后为 false。</summary>
    public bool IsSpeaking { get { return speaking; } }

    public PetSpeechBubble()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.White;
        DoubleBuffered = true;
        Text = "桌宠气泡";

        followTimer.Interval = FollowIntervalMs;
        followTimer.Tick += delegate { RefreshPosition(); };
        hideTimer.Tick += delegate { HideNow(); };

        ApplyDpi();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE：点击不抢焦点
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW：不进任务栏 / Alt+Tab
            cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT：点击穿透（配合 Region，不设 LAYERED 以免普通 GDI 绘制不可见）
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    /// <summary>鼠标命中测试返回 HTTRANSPARENT(-1)：让点击穿过气泡落到下方桌宠/窗口。</summary>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084)
        {
            m.Result = (IntPtr)(-1);
            return;
        }
        base.WndProc(ref m);
    }

    /// <summary>默认 2800ms 自动隐藏；inner=true 时文案自动加全角括号（）。</summary>
    public void Say(string text, bool inner)
    {
        Say(text, inner, DefaultDurationMs);
    }

    /// <summary>按指定时长弹出气泡；文本为空时自动隐藏。</summary>
    public void Say(string text, bool inner, int durationMs)
    {
        if (string.IsNullOrWhiteSpace(text)) { HideNow(); return; }

        currentInner = inner;
        currentText = inner ? "（" + text.Trim() + "）" : text;
        if (durationMs <= 0) durationMs = DefaultDurationMs;

        // 先创建句柄拿到真实显示器 DPI（150% 屏 k=1.5），再按像素级字体重算宽高，避免首帧按 96 DPI 误算。
        if (!IsHandleCreated) CreateHandle();
        RebuildLayout();
        speaking = true;

        if (!Visible)
        {
            RefreshPosition();
            Show();
        }
        else
        {
            RefreshPosition();
        }

        hideTimer.Stop();
        hideTimer.Interval = durationMs;
        hideTimer.Start();
        followTimer.Start();
        Invalidate();
    }

    /// <summary>锚点移动时重算落点（内部 50ms Timer 也会调用本方法）。</summary>
    public void RefreshPosition()
    {
        ApplyDpi();
        if (AnchorForm == null || AnchorForm.IsDisposed) return;
        if (bodyW <= 0 || bodyH <= 0) return;

        Rectangle wa = Screen.FromControl(AnchorForm).WorkingArea;
        int w = Width, h = Height;
        int anchorCenterX = AnchorForm.Left + AnchorForm.Width / 2;
        int gap = R(BaseGap);

        int x = anchorCenterX - w / 2;
        int y;
        below = false;
        if (AnchorForm.Top - h - gap >= wa.Top)
        {
            // 桌面顶部放得下：气泡在锚点上方，尾巴朝下。
            y = AnchorForm.Top - h - gap;
        }
        else
        {
            // 顶部放不下：翻到锚点下方，尾巴朝上。
            y = AnchorForm.Bottom + gap;
            below = true;
        }

        // 夹紧到落点所在屏的工作区（跨显示器时按落点屏计算）。
        Rectangle targetWa = Screen.FromPoint(new Point(x + w / 2, y + h / 2)).WorkingArea;
        x = Math.Max(targetWa.Left, Math.Min(x, targetWa.Right - w));
        y = Math.Max(targetWa.Top, Math.Min(y, targetWa.Bottom - h));
        Location = new Point(x, y);

        UpdateSilhouette();
        Invalidate();
    }

    /// <summary>立即隐藏并停止计时；隐藏后 <see cref="IsSpeaking"/> 为 false。</summary>
    public void HideNow()
    {
        hideTimer.Stop();
        followTimer.Stop();
        speaking = false;
        if (Visible) Hide();
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible)
        {
            hideTimer.Stop();
            followTimer.Stop();
            speaking = false;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(BackColor);

        if (wrappedLines.Count == 0) return;
        if (bodyPath.PointCount == 0) UpdateSilhouette();

        RectangleF body = BodyRect();
        Brush back = currentInner ? innerBack : normalBack;
        g.FillPath(back, bodyPath);
        g.FillPath(back, tailPath);

        Font font = currentInner ? italicFont : regularFont;
        Brush textBrush = currentInner ? innerText : normalText;
        int lineH = font.Height;
        float y = body.Top + R(BaseTopPad);
        foreach (string ln in wrappedLines)
        {
            RectangleF row = new RectangleF(body.Left, y, body.Width, lineH);
            g.DrawString(ln, font, textBrush, row, fmtCenter);
            y += lineH;
        }
    }

    // ---- 内部实现 ----

    void ApplyDpi()
    {
        int dpi = 96;
        try { if (DeviceDpi > 0) dpi = DeviceDpi; } catch { dpi = 96; }
        k = (float)PetDpi.Factor(IsHandleCreated ? Handle : IntPtr.Zero, dpi);
        if (k < 0.1f) k = 1f;
    }

    int R(double logical) { return (int)Math.Round(logical * k, MidpointRounding.AwayFromZero); }

    float F(double logical) { return (float)(logical * k); }

    /// <summary>按文案逐字符换行并重算窗宽 / 窗高。</summary>
    void RebuildLayout()
    {
        ApplyDpi();
        Font font = currentInner ? italicFont : regularFont;
        using (Graphics g = Graphics.FromHwnd(IsHandleCreated ? Handle : IntPtr.Zero))
        {
            float maxW = F(BaseMaxTextWidth);
            wrappedLines = WrapLines(g, currentText, font, maxW);
            if (wrappedLines.Count == 0) { bodyW = 0; bodyH = 0; return; }

            float widest = 0f;
            foreach (string ln in wrappedLines)
            {
                SizeF sz = g.MeasureString(ln, font);
                if (sz.Width > widest) widest = sz.Width;
            }

            int lineH = font.Height;
            bodyW = R(BaseSidePad * 2) + (int)Math.Ceiling(widest);
            bodyH = R(BaseTopPad) + wrappedLines.Count * lineH + R(BaseBottomPad);
        }

        // 体块 + 尾巴预留高度。
        Width = bodyW;
        Height = bodyH + R(BaseTailHeight);
    }

    static List<string> WrapLines(Graphics g, string text, Font font, float maxWidth)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(text)) return result;

        string line = "";
        int i = 0;
        while (i < text.Length)
        {
            char ch = text[i];
            if (ch == '\n') { result.Add(line); line = ""; i++; continue; }

            // 中文逐字断行；连续 ASCII 字母/数字作为整词，避免把英文单词（如 Smoky haze）拆成两行。
            string token;
            if (ch < 128 && (char.IsLetterOrDigit(ch) || ch == '-' || ch == '/' || ch == '.' || ch == '\'' || ch == '%'))
            {
                int j = i + 1;
                while (j < text.Length && text[j] < 128 &&
                       (char.IsLetterOrDigit(text[j]) || text[j] == '-' || text[j] == '/' || text[j] == '.' || text[j] == '\'' || text[j] == '%')) j++;
                token = text.Substring(i, j - i);
                i = j;
            }
            else if (ch == ' ')
            {
                int j = i + 1;
                while (j < text.Length && text[j] == ' ') j++;
                token = text.Substring(i, j - i);
                i = j;
            }
            else
            {
                token = ch.ToString();
                i++;
            }

            string candidate = line + token;
            if (g.MeasureString(candidate, font).Width <= maxWidth || line.Length == 0)
            {
                line = candidate;
            }
            else
            {
                result.Add(line.TrimEnd());
                line = token.TrimStart();
            }
        }
        if (line.Length > 0) result.Add(line.TrimEnd());
        return result;
    }

    RectangleF BodyRect()
    {
        float tailH = F(BaseTailHeight);
        return below
            ? new RectangleF(0, tailH, bodyW, bodyH)
            : new RectangleF(0, 0, bodyW, bodyH);
    }

    float TailX(RectangleF body)
    {
        float cx = body.Left + body.Width / 2f;
        if (AnchorForm != null && !AnchorForm.IsDisposed)
            cx = AnchorForm.Left + AnchorForm.Width / 2f - Left;
        float half = F(BaseTailHalf);
        return Math.Max(body.Left + half, Math.Min(body.Right - half, cx));
    }

    /// <summary>用圆角体块 + 尾巴三角的合并轮廓设置 Form.Region，避免方角 / 残留。</summary>
    void UpdateSilhouette()
    {
        RectangleF body = BodyRect();
        float tx = TailX(body);

        bodyPath.Reset();
        AddRoundedRect(bodyPath, body, F(BaseRadius));

        tailPath.Reset();
        float half = F(BaseTailHalf);
        float th = F(BaseTailHeight);
        PointF[] pts;
        if (!below)
        {
            pts = new[]
            {
                new PointF(tx - half, body.Bottom - 1f),
                new PointF(tx + half, body.Bottom - 1f),
                new PointF(tx, body.Bottom + th)
            };
        }
        else
        {
            pts = new[]
            {
                new PointF(tx - half, body.Top + 1f),
                new PointF(tx + half, body.Top + 1f),
                new PointF(tx, body.Top - th)
            };
        }
        tailPath.AddPolygon(pts);

        Region merged = new Region(bodyPath);
        merged.Union(tailPath);
        if (Region != null) { Region.Dispose(); Region = null; }
        Region = merged;
    }

    static void AddRoundedRect(GraphicsPath p, RectangleF r, float radius)
    {
        float rr = radius;
        p.AddArc(r.X, r.Y, rr * 2, rr * 2, 180, 90);
        p.AddArc(r.Right - rr * 2, r.Y, rr * 2, rr * 2, 270, 90);
        p.AddArc(r.Right - rr * 2, r.Bottom - rr * 2, rr * 2, rr * 2, 0, 90);
        p.AddArc(r.X, r.Bottom - rr * 2, rr * 2, rr * 2, 90, 90);
        p.CloseFigure();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            followTimer.Dispose();
            hideTimer.Dispose();
            regularFont.Dispose();
            italicFont.Dispose();
            normalBack.Dispose();
            innerBack.Dispose();
            normalText.Dispose();
            innerText.Dispose();
            fmtCenter.Dispose();
            bodyPath.Dispose();
            tailPath.Dispose();
            if (Region != null) { Region.Dispose(); Region = null; }
        }
        base.Dispose(disposing);
    }
}
