using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

/// <summary>
/// 双击桌宠弹出的喂食零食盘：5 个圆形食物按钮（小鱼干 / 蛋糕 / 棒棒糖 / 三色团子 / 钻石）
/// + 右上角 ✕ 关闭；渐变圆角浮层带柔和阴影，按钮显示库存角标与四维数值标签，
/// 库存为 0 时禁用置灰；点击按钮后隐藏并通过 <see cref="FoodPicked"/> 上报 foodId。
/// 无边框、置顶、不抢焦点、不进任务栏；Esc 或失焦关闭；几何按 k = DeviceDpi / 96 缩放。
/// </summary>
public class PetFoodPanel : Form
{
    /// <summary>内置食物表（foodId 与文案；本文件内自包含，不引用其它宿主类）。</summary>
    struct FoodItem
    {
        public string Id;
        public string Emoji;
        public string Name;
    }

    static readonly FoodItem[] Foods =
    {
        new FoodItem { Id = "fish",     Emoji = "🐟", Name = "小鱼干" },
        new FoodItem { Id = "cake",     Emoji = "🍰", Name = "蛋糕" },
        new FoodItem { Id = "lollipop", Emoji = "🍭", Name = "棒棒糖" },
        new FoodItem { Id = "dango",    Emoji = "🍡", Name = "三色团子" },
        new FoodItem { Id = "diamond",  Emoji = "💎", Name = "钻石" },
    };

    // 顺序与 Foods 对齐：Fullness / Mood / Intimacy / Energy（与 PetGrowth.FoodDeltas 一致）。
    static readonly int[][] FoodStats =
    {
        new[] { 18, 4, 1, 0 },
        new[] { 26, 8, 2, 2 },
        new[] { 10, 10, 1, 4 },
        new[] { 22, 5, 3, 1 },
        new[] { 8, 16, 8, 6 },
    };

    // ---- 逻辑像素度量 ----
    const float BaseRadius = 14f;     // 圆角 14px
    const int BaseCircle = 52;         // 圆形按钮直径
    const int BaseNameW = 70;          // 名称 / 数值标签宽度
    const int BaseGap = 10;
    const int BaseSidePad = 14;
    const int BaseTopPad = 18;
    const int BaseNameH = 16;
    const int BaseDeltaH = 14;
    const int BaseCloseSize = 20;
    const int BaseGapAfterCircle = 8;
    const int BaseBottomPad = 10;
    const int BaseBadge = 17;

    static readonly Color EdgeColor = Color.FromArgb(255, 236, 168, 188);
    static readonly Color NormalFill = Color.FromArgb(255, 255, 255, 255);
    static readonly Color HoverFill = Color.FromArgb(255, 255, 224, 234);
    static readonly Color DisabledFill = Color.FromArgb(255, 238, 238, 242);
    static readonly Color NameColor = Color.FromArgb(255, 0x5A, 0x5A, 0x6E);
    static readonly Color DeltaColor = Color.FromArgb(255, 0x8A, 0x8A, 0x9E);
    static readonly Color DisabledText = Color.FromArgb(255, 0xAA, 0xAA, 0xB4);
    static readonly Color CloseColor = Color.FromArgb(255, 0x9A, 0x9A, 0xA8);
    static readonly Color BadgeColor = Color.FromArgb(255, 0xFF, 0x8A, 0xB0);

    float k = 1f;
    int hover = -1;
    int stock;
    Rectangle[] circleRects;
    Rectangle closeRect;

    readonly Font nameFont = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
    readonly Font deltaFont = new Font("Microsoft YaHei UI", 7.5f, FontStyle.Regular, GraphicsUnit.Point);
    readonly Font badgeFont = new Font("Microsoft YaHei UI", 7.5f, FontStyle.Bold, GraphicsUnit.Point);
    readonly Font emojiFont = CreateEmojiFont(16f);
    readonly StringFormat fmtCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
    readonly StringFormat fmtBadge = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
    readonly Pen edgePen = new Pen(EdgeColor, 1f);
    readonly SolidBrush nameBrush = new SolidBrush(NameColor);
    readonly SolidBrush deltaBrush = new SolidBrush(DeltaColor);
    readonly SolidBrush closeBrush = new SolidBrush(CloseColor);

    /// <summary>选中食物事件：参数为 foodId（fish/cake/lollipop/dango/diamond）。</summary>
    public event Action<string> FoodPicked;

    public PetFoodPanel()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(255, 255, 255, 255);
        DoubleBuffered = true;
        Text = "喂食";
        ApplyDpi();
        RebuildLayout();
    }

    /// <summary>同步零食库存（共享池）；0 库存时全部按钮禁用置灰。</summary>
    public void SetStock(int total)
    {
        stock = Math.Max(0, total);
        Invalidate();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    /// <summary>居中显示在锚点桌宠上方（上方不够则下方），夹紧工作区；锚点为空时居主屏幕工作区。</summary>
    public void ShowFor(Form anchor)
    {
        // 先建句柄拿到真实显示器 DPI（150% 屏 k=1.5），否则构造期 DeviceDpi=96 会让面板与字号偏小。
        if (!IsHandleCreated) CreateHandle();
        RebuildLayout();

        bool hasAnchor = anchor != null && !anchor.IsDisposed;
        Rectangle wa;
        int anchorCenterX;
        if (hasAnchor)
        {
            wa = Screen.FromControl(anchor).WorkingArea;
            anchorCenterX = anchor.Left + anchor.Width / 2;
        }
        else
        {
            wa = Screen.PrimaryScreen.WorkingArea;
            anchorCenterX = wa.Left + wa.Width / 2;
        }

        int w = Width, h = Height;
        int gap = R(12);
        int x = anchorCenterX - w / 2;
        int y;
        if (hasAnchor && anchor.Top - h - gap >= wa.Top)
        {
            y = anchor.Top - h - gap;
        }
        else if (hasAnchor)
        {
            y = anchor.Bottom + gap;
        }
        else
        {
            y = wa.Top + (wa.Height - h) / 2;
        }

        Rectangle targetWa = Screen.FromPoint(new Point(x + w / 2, y + h / 2)).WorkingArea;
        x = Math.Max(targetWa.Left, Math.Min(x, targetWa.Right - w));
        y = Math.Max(targetWa.Top, Math.Min(y, targetWa.Bottom - h));
        Location = new Point(x, y);

        UpdateRegion();
        if (!Visible) Show(hasAnchor ? anchor : null);
    }

    /// <summary>隐藏浮层（不触发事件）。</summary>
    public void Dismiss()
    {
        hover = -1;
        if (Visible) Hide();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        Dismiss();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Dismiss();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool close = closeRect.Contains(e.Location);
        int hit = IsDisabled() ? -1 : HitCircle(e.Location);
        int newHover = close ? -2 : hit;
        if (newHover != hover)
        {
            hover = newHover;
            Cursor = (hit >= 0 || close) ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover != -1)
        {
            hover = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        if (closeRect.Contains(e.Location)) { Dismiss(); return; }
        if (IsDisabled()) return;

        int hit = HitCircle(e.Location);
        if (hit < 0) return;
        string id = Foods[hit].Id;
        Dismiss();
        var handler = FoodPicked;
        if (handler != null)
        {
            try { handler(id); } catch { /* 回调异常不影响浮层关闭 */ }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(BackColor);

        // 柔和阴影（偏移 3px 的半透明圆角矩形）。
        using (var shadowPath = new GraphicsPath())
        {
            AddRoundedRect(shadowPath, new RectangleF(2, 3, Width - 4, Height - 4), F(BaseRadius));
            using (var shadow = new SolidBrush(Color.FromArgb(28, 60, 40, 70)))
            {
                g.FillPath(shadow, shadowPath);
            }
        }

        // 面板渐变底 + 粉边。
        using (var panelPath = new GraphicsPath())
        {
            AddRoundedRect(panelPath, new RectangleF(0, 0, Width, Height), F(BaseRadius));
            using (var backBrush = new LinearGradientBrush(
                new RectangleF(0, 0, Width, Height),
                Color.FromArgb(255, 255, 255, 255),
                Color.FromArgb(255, 255, 238, 244), 90f))
            {
                g.FillPath(backBrush, panelPath);
            }
            g.DrawPath(edgePen, panelPath);
        }

        // ✕ 关闭按钮。
        g.DrawString("✕", nameFont, closeBrush, closeRect, fmtCenter);

        bool disabled = IsDisabled();
        int nameW = R(BaseNameW);
        int nameH = R(BaseNameH);
        int deltaH = R(BaseDeltaH);
        for (int i = 0; i < Foods.Length; i++)
        {
            FoodItem item = Foods[i];
            Rectangle circle = circleRects[i];
            bool isHover = hover == i;
            Color fill = disabled ? DisabledFill : (isHover ? HoverFill : NormalFill);
            using (var textBrush = disabled ? new SolidBrush(DisabledText) : null)
            {
                Brush mainBrush = disabled ? textBrush : nameBrush;

                using (var circlePath = new GraphicsPath())
                {
                    circlePath.AddEllipse(circle);
                    using (var fillBrush = new SolidBrush(fill))
                    {
                        g.FillPath(fillBrush, circlePath);
                    }
                    g.DrawPath(edgePen, circlePath);
                }

                g.DrawString(item.Emoji, emojiFont, mainBrush, circle, fmtCenter);

                RectangleF nameRect = new RectangleF(circle.Left + circle.Width / 2f - nameW / 2f,
                    circle.Bottom + R(BaseGapAfterCircle), nameW, nameH);
                g.DrawString(item.Name, nameFont, mainBrush, nameRect, fmtCenter);

                int[] st = FoodStats[i];
                string delta = string.Format("饱{0} 心{1} 密{2} 精{3}", st[0], st[1], st[2], st[3]);
                RectangleF deltaRect = new RectangleF(nameRect.Left, nameRect.Bottom, nameW, deltaH);
                g.DrawString(delta, deltaFont, disabled ? mainBrush : deltaBrush, deltaRect, fmtCenter);

                // 库存角标（共享池数量）。
                int badge = R(BaseBadge);
                RectangleF badgeRect = new RectangleF(circle.Right - badge * 0.6f, circle.Top - badge * 0.55f, badge, badge);
                using (var badgePath = new GraphicsPath())
                {
                    badgePath.AddEllipse(badgeRect);
                    using (var badgeBrush = new SolidBrush(disabled ? DisabledText : BadgeColor))
                    {
                        g.FillPath(badgeBrush, badgePath);
                    }
                }
                g.DrawString(stock.ToString(), badgeFont, Brushes.White, badgeRect, fmtBadge);
            }
        }
    }

    // ---- 内部实现 ----

    private bool IsDisabled() { return stock <= 0; }

    void ApplyDpi()
    {
        int dpi = 96;
        try { if (DeviceDpi > 0) dpi = DeviceDpi; } catch { dpi = 96; }
        k = (float)PetDpi.Factor(IsHandleCreated ? Handle : IntPtr.Zero, dpi);
        if (k < 0.1f) k = 1f;
    }

    int R(double logical) { return (int)Math.Round(logical * k, MidpointRounding.AwayFromZero); }

    float F(double logical) { return (float)(logical * k); }

    void RebuildLayout()
    {
        ApplyDpi();
        int d = R(BaseCircle);
        int gap = R(BaseGap);
        int side = R(BaseSidePad);
        int nameH = R(BaseNameH);
        int deltaH = R(BaseDeltaH);

        int totalW = side * 2 + Foods.Length * d + (Foods.Length - 1) * gap;
        int totalH = R(BaseTopPad) + d + R(BaseGapAfterCircle) + nameH + deltaH + R(BaseBottomPad);
        Size = new Size(totalW, totalH);

        circleRects = new Rectangle[Foods.Length];
        for (int i = 0; i < Foods.Length; i++)
        {
            int x = side + i * (d + gap);
            circleRects[i] = new Rectangle(x, R(BaseTopPad), d, d);
        }

        int closeSize = R(BaseCloseSize);
        closeRect = new Rectangle(Width - closeSize - R(8), R(8), closeSize, closeSize);
        UpdateRegion();
    }

    int HitCircle(Point p)
    {
        if (circleRects == null) return -1;
        for (int i = 0; i < circleRects.Length; i++)
        {
            if (circleRects[i].Contains(p)) return i;
        }
        return -1;
    }

    void UpdateRegion()
    {
        using (var path = new GraphicsPath())
        {
            AddRoundedRect(path, new RectangleF(0, 0, Width, Height), F(BaseRadius));
            Region merged = new Region(path);
            if (Region != null) { Region.Dispose(); Region = null; }
            Region = merged;
        }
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

    /// <summary>Emoji 字体按 Segoe UI Emoji → Segoe UI Symbol → 雅黑 顺序回退，任一缺失不抛异常。</summary>
    static Font CreateEmojiFont(float size)
    {
        string[] families = { "Segoe UI Emoji", "Segoe UI Symbol", "Microsoft YaHei UI" };
        foreach (string fam in families)
        {
            try { return new Font(fam, size, FontStyle.Regular, GraphicsUnit.Point); }
            catch { /* 回退下一个 */ }
        }
        return new Font(FontFamily.GenericSansSerif, size);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            nameFont.Dispose();
            deltaFont.Dispose();
            badgeFont.Dispose();
            emojiFont.Dispose();
            fmtCenter.Dispose();
            fmtBadge.Dispose();
            edgePen.Dispose();
            nameBrush.Dispose();
            deltaBrush.Dispose();
            closeBrush.Dispose();
            if (Region != null) { Region.Dispose(); Region = null; }
        }
        base.Dispose(disposing);
    }
}
