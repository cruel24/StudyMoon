using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

// ============================================================================
// Wave 2a · w2-pet-core · PetGeometry.cs
// 纯逻辑几何：矩形/尺寸、工作区夹紧、最近屏、磁吸、四形态布局矩形、Region 签名值类型、
// 气泡落点/翻转/尾巴。不引 WinForms / System.Drawing。
// ============================================================================

/// <summary>整数矩形（屏幕/逻辑像素）。</summary>
public struct PetRect
{
    /// <summary>左缘 X。</summary>
    public int X;
    /// <summary>上缘 Y。</summary>
    public int Y;
    /// <summary>宽。</summary>
    public int W;
    /// <summary>高。</summary>
    public int H;

    /// <summary>上缘（同 Y）。</summary>
    public int Top { get { return Y; } }

    /// <summary>构造矩形。</summary>
    public PetRect(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }

    /// <summary>右缘。</summary>
    public int Right { get { return X + W; } }
    /// <summary>下缘。</summary>
    public int Bottom { get { return Y + H; } }
    /// <summary>中心 X。</summary>
    public int CenterX { get { return X + W / 2; } }
    /// <summary>中心 Y。</summary>
    public int CenterY { get { return Y + H / 2; } }
    /// <summary>是否空矩形。</summary>
    public bool IsEmpty { get { return W <= 0 || H <= 0; } }

    /// <summary>点是否在矩形内。</summary>
    public bool Contains(int px, int py)
    {
        return px >= X && px < Right && py >= Y && py < Bottom;
    }

    /// <summary>四周外扩（可负内收）。</summary>
    public PetRect Inflate(int dx, int dy)
    {
        return new PetRect(X - dx, Y - dy, W + dx * 2, H + dy * 2);
    }

    /// <summary>与另一矩形是否相交。</summary>
    public bool Intersects(PetRect other)
    {
        return X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
    }

    /// <summary>宽高文本（调试用）。</summary>
    public override string ToString()
    {
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1} {2}x{3}", X, Y, W, H);
    }
}

/// <summary>尺寸值类型。</summary>
public struct PetSize
{
    /// <summary>宽。</summary>
    public int W;
    /// <summary>高。</summary>
    public int H;

    /// <summary>构造尺寸。</summary>
    public PetSize(int w, int h) { W = w; H = h; }
}

/// <summary>气泡落点结果。</summary>
public struct BubblePlacement
{
    /// <summary>气泡左缘 X。</summary>
    public int X;
    /// <summary>气泡上缘 Y。</summary>
    public int Y;
    /// <summary>方位：0 = 锚点上方，1 = 锚点下方（翻转）。</summary>
    public int Side;
    /// <summary>尾巴对齐锚点中心的水平位置（已夹 30px 边距）。</summary>
    public int TailTx;
}

/// <summary>四形态布局矩形集合（逻辑像素，已乘 scale 取整）。</summary>
public struct PetLayoutRects
{
    /// <summary>窗体宽。</summary>
    public int WindowW;
    /// <summary>窗体高。</summary>
    public int WindowH;
    /// <summary>主体/命中矩形。</summary>
    public PetRect BodyRect;
    /// <summary>头像矩形。</summary>
    public PetRect AvatarRect;
    /// <summary>窗内文本（pill/单行）矩形。</summary>
    public PetRect TextRect;
    /// <summary>装饰环/进度环矩形。</summary>
    public PetRect RingRect;
    /// <summary>等级徽标矩形。</summary>
    public PetRect BadgeRect;
    /// <summary>气泡锚点矩形（IPetAnchor 用）。</summary>
    public PetRect AnchorRect;
}

/// <summary>几何静态工具：夹紧/选屏/磁吸/气泡落点。</summary>
public static class PetGeometry
{
    private const int EdgeMargin = 24;

    /// <summary>把矩形夹紧到工作区内（留 margin 边距）；工作区为空时原样返回。</summary>
    public static PetRect ClampToBounds(PetRect r, PetRect workArea, int margin)
    {
        if (workArea.IsEmpty) return r;
        int m = Math.Max(0, margin);
        int w = Math.Min(r.W, workArea.W - m * 2);
        int h = Math.Min(r.H, workArea.H - m * 2);
        int x = Math.Max(workArea.X + m, Math.Min(r.X, workArea.Right - m - w));
        int y = Math.Max(workArea.Y + m, Math.Min(r.Y, workArea.Bottom - m - h));
        return new PetRect(x, y, w, h);
    }

    /// <summary>按中心点距离选最近屏；空数组返回空矩形。</summary>
    public static PetRect NearestScreen(int x, int y, PetRect[] screens)
    {
        if (screens == null || screens.Length == 0) return new PetRect();
        PetRect best = screens[0];
        long bestDist = long.MaxValue;
        foreach (var s in screens)
        {
            if (s.IsEmpty) continue;
            long dx = x - s.CenterX;
            long dy = y - s.CenterY;
            long d = dx * dx + dy * dy;
            if (d < bestDist) { bestDist = d; best = s; }
        }
        return best;
    }

    /// <summary>
    /// 贴边磁吸：距左右边缘阈值内（默认 24px）且低速停靠时，把 X 吸附到最近屏边距；
    /// 未触发返回原矩形。
    /// </summary>
    public static PetRect SnapTarget(PetRect r, PetRect[] screens, int threshold)
    {
        if (screens == null || screens.Length == 0) return r;
        PetRect wa = NearestScreen(r.CenterX, r.CenterY, screens);
        if (wa.IsEmpty) return r;
        int thr = threshold <= 0 ? EdgeMargin : threshold;

        int leftGap = r.X - wa.X;
        int rightGap = wa.Right - r.Right;
        if (leftGap >= 0 && leftGap <= thr) return new PetRect(wa.X + EdgeMargin, r.Y, r.W, r.H);
        if (rightGap >= 0 && rightGap <= thr) return new PetRect(wa.Right - EdgeMargin - r.W, r.Y, r.W, r.H);
        return r;
    }

    /// <summary>
    /// 计算气泡落点：优先开放桌面一侧；顶部空间不足翻到下方；夹紧到工作区；
    /// 尾巴 tx 对齐锚点中心并夹 30px 边距。口径对齐基线 PetBubble.RefreshPosition。
    /// </summary>
    public static BubblePlacement ComputeBubble(PetRect anchor, int bubbleW, int bubbleH, PetRect workArea, int gap)
    {
        var place = new BubblePlacement();
        int w = bubbleW;
        int h = bubbleH;
        int g = gap < 0 ? 12 : gap;

        bool placeLeft = anchor.CenterX > workArea.Right - w - 60;
        int x = placeLeft ? anchor.X - w - 10 : anchor.Right + 10;
        int y = anchor.Y - h - g;
        int side = 0;
        if (y < workArea.Top) { y = anchor.Bottom + g; side = 1; }

        x = Math.Max(workArea.X, Math.Min(x, workArea.Right - w));
        y = Math.Max(workArea.Y, Math.Min(y, workArea.Bottom - h));

        int tailTx = anchor.CenterX;
        tailTx = Math.Max(x + 30, Math.Min(tailTx, x + w - 30));

        place.X = x;
        place.Y = y;
        place.Side = side;
        place.TailTx = tailTx;
        return place;
    }
}

/// <summary>布局解析：四形态基准矩形 × scale 取整；命中短边不低于 28px。</summary>
public static class PetLayout
{
    private const int HitMinPx = 28;

    /// <summary>解析形态布局。form 未知按 classic；scale 越界由调用方钳制。
    /// dpi 为宿主 DPI 缩放因子（DeviceDpi / 96，缺省 1.0 即 100% 屏），与 scale 相乘后统一取整。
    /// V11.6.1：宿主为 PerMonitorV2，几何必须随 DPI 放大，否则高缩放屏上桌宠比设计值小。</summary>
    public static PetLayoutRects Resolve(string form, double scale, int stateVariant, double dpi = 1.0)
    {
        double d = dpi <= 0 ? 1.0 : dpi;
        double s = (scale <= 0 ? 1.0 : scale) * d;
        int w = 124, h = 124;
        var body = new PetRect(0, 0, w, h);
        var avatar = new PetRect(0, 0, 88, 88);
        var text = new PetRect(0, 0, 60, 19);
        var ring = avatar;
        var badge = new PetRect(w - 28, h - 28, 22, 22);
        var anchor = new PetRect(w / 2 - 10, h / 2 - 10, 20, 20);

        string f = (form ?? "classic").ToLowerInvariant();
        switch (f)
        {
            case "capsule":
                w = 150; h = 34;
                body = new PetRect(0, 0, w, h);
                avatar = new PetRect(10, 10, 14, 14);
                text = new PetRect(32, 0, w - 40, h);
                ring = new PetRect();
                badge = new PetRect();
                anchor = new PetRect(w - 18, h / 2 - 8, 12, 16);
                break;
            case "full":
                w = 160; h = 200;
                body = new PetRect(0, 0, w, h);
                avatar = new PetRect(w / 2 - 42, 18, 84, 84);
                body = new PetRect(w / 2 - 46, 104, 92, 78);
                text = new PetRect(w / 2 - 30, 108, 60, 19);
                ring = avatar;
                badge = new PetRect(w - 28, h - 28, 22, 22);
                anchor = new PetRect(w / 2 - 12, 18 + 42 - 12, 24, 24);
                break;
            case "ring":
                w = 96; h = 96;
                body = new PetRect(0, 0, w, h);
                ring = new PetRect(w / 2 - 42, h / 2 - 42, 84, 84);
                avatar = new PetRect(w / 2 - 26, h / 2 - 26, 52, 52);
                text = new PetRect();
                badge = new PetRect(w - 26, h - 26, 20, 20);
                anchor = new PetRect(w / 2 - 12, h / 2 - 12, 24, 24);
                break;
            case "whale":
                // V11.7.0：鲸鱼娘·大肥鱼（三视图 Q 版立绘）。AvatarRect = 精灵落位区（等比高度 206），
                // 四周留出摇摆 / 蹦跳 / 投影余量；AnchorRect 对齐头部中心供气泡定位。
                w = 188; h = 236;
                body = new PetRect(0, 0, w, h);
                avatar = new PetRect(14, 14, 160, 206);
                text = new PetRect();
                ring = new PetRect(w / 2 - 60, h - 46, 120, 30);
                badge = new PetRect(w - 34, h - 38, 22, 22);
                anchor = new PetRect(w / 2 - 14, 20, 28, 28);
                break;
            default:
                f = "classic";
                w = 124; h = 124;
                body = new PetRect(0, 0, w, h);
                avatar = new PetRect(w / 2 - 44, h / 2 - 44, 88, 88);
                text = new PetRect(w / 2 - 30, 5, 60, 19);
                ring = avatar;
                badge = new PetRect(w - 28, h - 28, 22, 22);
                anchor = new PetRect(w / 2 - 10, h / 2 - 10, 20, 20);
                break;
        }

        // 等比 × scale 取整。
        var layout = new PetLayoutRects
        {
            WindowW = ScaleInt(w, s),
            WindowH = ScaleInt(h, s),
            BodyRect = Scale(body, s),
            AvatarRect = Scale(avatar, s),
            TextRect = Scale(text, s),
            RingRect = Scale(ring, s),
            BadgeRect = Scale(badge, s),
            AnchorRect = Scale(anchor, s)
        };

        // 命中短边不低于 28 逻辑 px（胶囊小档容错；随 dpi 放大）。
        int hitMin = ScaleInt(HitMinPx, d);
        if (layout.BodyRect.W > 0 && layout.BodyRect.W < hitMin)
            layout.BodyRect = new PetRect(layout.BodyRect.X, layout.BodyRect.Y, hitMin, layout.BodyRect.H);
        if (layout.BodyRect.H > 0 && layout.BodyRect.H < hitMin)
            layout.BodyRect = new PetRect(layout.BodyRect.X, layout.BodyRect.Y, layout.BodyRect.W, hitMin);

        return layout;
    }

    private static int ScaleInt(int v, double s)
    {
        return (int)Math.Round(v * s, MidpointRounding.AwayFromZero);
    }

    private static PetRect Scale(PetRect r, double s)
    {
        if (r.IsEmpty) return new PetRect();
        return new PetRect(ScaleInt(r.X, s), ScaleInt(r.Y, s), ScaleInt(r.W, s), ScaleInt(r.H, s));
    }
}

/// <summary>
/// Region 轮廓签名（值类型，逐字段比较，无字符串拼接）；签名不变可复用 Region 位图缓存。
/// </summary>
public struct RegionSig : IEquatable<RegionSig>
{
    /// <summary>形态编码。</summary>
    public int FormCode;
    /// <summary>缩放编码（scale×100 取整）。</summary>
    public int ScaleCode;
    /// <summary>状态编码。</summary>
    public int StateCode;
    /// <summary>徽标可见（0/1）。</summary>
    public int Badge;
    /// <summary>环样式编码。</summary>
    public int RingStyle;
    /// <summary>形态变体编码（V11.7.0：whale 为 视图×2 + 镜像）。</summary>
    public int Variant;
    /// <summary>矩形 X。</summary>
    public int X;
    /// <summary>矩形 Y。</summary>
    public int Y;
    /// <summary>矩形宽。</summary>
    public int W;
    /// <summary>矩形高。</summary>
    public int H;

    /// <summary>逐字段相等比较。</summary>
    public bool Equals(RegionSig other)
    {
        return FormCode == other.FormCode && ScaleCode == other.ScaleCode && StateCode == other.StateCode &&
               Badge == other.Badge && RingStyle == other.RingStyle && Variant == other.Variant &&
               X == other.X && Y == other.Y &&
               W == other.W && H == other.H;
    }

    /// <inheritdoc />
    public override bool Equals(object obj)
    {
        return obj is RegionSig && Equals((RegionSig)obj);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            int h = 17;
            h = h * 31 + FormCode; h = h * 31 + ScaleCode; h = h * 31 + StateCode;
            h = h * 31 + Badge; h = h * 31 + RingStyle; h = h * 31 + Variant; h = h * 31 + X;
            h = h * 31 + Y; h = h * 31 + W; h = h * 31 + H;
            return h;
        }
    }

    /// <summary>相等运算符。</summary>
    public static bool operator ==(RegionSig a, RegionSig b) { return a.Equals(b); }
    /// <summary>不等运算符。</summary>
    public static bool operator !=(RegionSig a, RegionSig b) { return !a.Equals(b); }
}


/// <summary>
/// 宿主 DPI 因子查询（V11.6.1）：.NET Framework WinForms 在未于 app.config 声明
/// System.Windows.Forms.ApplicationConfigurationSection/DpiAwareness 时 Control.DeviceDpi 恒为 96，
/// 拿不到 PerMonitorV2 清单对应的真实监视器 DPI；这里优先用 Win32 GetDpiForWindow(Handle)（Win10 1607+），
/// 失败再回落 DeviceDpi / 1.0。
/// </summary>
public static class PetDpi
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    public static double Factor(IntPtr windowHandle, int deviceDpiFallback)
    {
        try
        {
            if (windowHandle != IntPtr.Zero)
            {
                uint dpi = GetDpiForWindow(windowHandle);
                if (dpi > 0) return dpi / 96.0;
            }
        }
        catch { }
        try { if (deviceDpiFallback > 0) return deviceDpiFallback / 96.0; }
        catch { }
        return 1.0;
    }
}
