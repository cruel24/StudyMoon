using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Drawing.Imaging;

// ============================================================================
// Wave 2b · w2-pet-win · PetRenderer.cs
// 桌宠四形态 GDI+ 绘制：classic / capsule / full / ring。Brush/Pen/Font/StringFormat
// 按颜色静态缓存；静态底板位图按 (form, scale, art 引用, 状态组, dpi) 缓存并随
// DisposeCache 释放。全局命名空间，C# 7.0，net48 BCL。
// ============================================================================

/// <summary>四形态桌宠渲染器（静态无状态；GDI 对象缓存于本类字段）。</summary>
public static class PetRenderer
{
    // ---- 调色板（深色默认，对齐基线 App.cs:1440/1931/1982–1983）----
    private static readonly Color BodyFill = Color.FromArgb(255, 30, 30, 58);
    private static readonly Color BodyEdge = Color.FromArgb(210, 180, 161, 255);
    private static readonly Color ShadowFill = Color.FromArgb(70, 8, 10, 22);
    private static readonly Color SparkleFill = Color.FromArgb(230, 255, 232, 168);
    private static readonly Color PillFill = Color.FromArgb(225, 26, 26, 52);
    private static readonly Color PillEdge = Color.FromArgb(220, 150, 138, 255);
    private static readonly Color PillText = Color.FromArgb(245, 244, 242);
    private static readonly Color DotFill = Color.FromArgb(220, 255, 232, 168);

    private static readonly Dictionary<int, SolidBrush> _brushes = new Dictionary<int, SolidBrush>();
    private static readonly Dictionary<int, Pen> _pens = new Dictionary<int, Pen>();
    private static Font _labelFont;
    private static StringFormat _centerFmt;
    private static readonly Dictionary<string, Bitmap> _frameCache = new Dictionary<string, Bitmap>();

    /// <summary>当前绘制表面的 DPI 缩放因子（DeviceDpi / 96）；由 PetWindow 在每帧绘制 / 建 Region 前设置。</summary>
    public static float DpiScale = 1f;

    private static float K { get { return DpiScale > 0f ? DpiScale : 1f; } }

    private static int Px(double logical) { return (int)Math.Round(logical * K, MidpointRounding.AwayFromZero); }

    private static float PxF(double logical) { return (float)(logical * K); }

    /// <summary>绘制一帧。</summary>
    /// <param name="g">绘图表面。</param>
    /// <param name="client">客户区尺寸。</param>
    /// <param name="pref">用户偏好。</param>
    /// <param name="layout">布局矩形（PetLayout.Resolve 产出）。</param>
    /// <param name="state">当前状态。</param>
    /// <param name="pose">时间轴姿态。</param>
    /// <param name="avatarArt">圆形头像位图（可为 null，画兜底月亮）。</param>
    /// <param name="levelBadge">等级徽标数字（≤0 不画）。</param>
    public static void Draw(Graphics g, Size client, PetPreferences pref, PetLayoutRects layout,
        PetState state, PetPose pose, Image avatarArt, int levelBadge)
    {
        if (g == null) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        string form = (pref != null && !string.IsNullOrEmpty(pref.Form)) ? pref.Form.ToLowerInvariant() : "classic";
        switch (form)
        {
            case "capsule": DrawCapsule(g, client, layout, state, pose); break;
            case "full": DrawFull(g, client, layout, state, pose, avatarArt, levelBadge); break;
            case "ring": DrawRing(g, client, layout, state, pose, avatarArt); break;
            case "whale":
                // V11.7.0：鲸鱼娘·大肥鱼（三视图透明精灵）；资源缺失时回落 classic 圆球。
                if (PetWhaleRenderer.HasArt) PetWhaleRenderer.Draw(g, client, layout, state, pose, pref, levelBadge);
                else DrawClassic(g, client, layout, state, pose, avatarArt);
                break;
            default: DrawClassic(g, client, layout, state, pose, avatarArt); break;
        }
    }

    /// <summary>按可见轮廓构建窗口裁剪 Region（调用方负责按签名门控复用 / 释放旧 Region）。</summary>
    public static Region BuildRegion(PetLayoutRects layout, PetPreferences pref, int w, int h)
    {
        string form = (pref != null && !string.IsNullOrEmpty(pref.Form)) ? pref.Form.ToLowerInvariant() : "classic";
        using (GraphicsPath path = new GraphicsPath())
        {
            // V11.6.1 修复：GraphicsPath 默认 FillMode.Alternate 会把多个图形的重叠区按 XOR 挖空，
            // classic / full 的头像椭圆与身体椭圆重叠处会被裁成透明洞（桌宠中心透明、点击穿透）。
            // 轮廓必须是并集，故显式改为 Winding。
            path.FillMode = FillMode.Winding;
            switch (form)
            {
                case "capsule":
                    AddRounded(path, Inflate(layout.BodyRect, Px(2), Px(2)), PxF(17f));
                    break;
                case "full":
                    path.AddEllipse(ToRectF(layout.AvatarRect));
                    AddRounded(path, ToRectF(layout.BodyRect), PxF(12f));
                    if (layout.BadgeRect.W > 0 && layout.BadgeRect.H > 0)
                        path.AddEllipse(ToRectF(layout.BadgeRect));
                    break;
                case "ring":
                    path.AddEllipse(Inflate(layout.RingRect, Px(1), Px(1)));
                    break;
                case "whale":
                    // V11.7.0：鲸鱼娘按精灵 alpha 轮廓生成 Region；资源缺失时回落 classic 轮廓。
                    if (PetWhaleRenderer.HasArt)
                    {
                        Region whaleRegion = PetWhaleRenderer.BuildRegion(layout, w, h);
                        if (whaleRegion != null) return whaleRegion;
                    }
                    path.AddEllipse(Inflate(layout.AvatarRect, Px(1), Px(1)));
                    path.AddEllipse(ToRectF(layout.BodyRect));
                    break;
                default:
                    // 球体原半径 +1.0px 外扩，容纳描边外半圈与抗锯齿混合带（对齐基线 App.cs:2009）。
                    path.AddEllipse(Inflate(layout.AvatarRect, Px(1), Px(1)));
                    path.AddEllipse(ToRectF(layout.BodyRect));
                    if (layout.TextRect.W > 0) AddRounded(path, ToRectF(layout.TextRect), PxF(9f));
                    break;
            }
            return new Region(path);
        }
    }

    /// <summary>释放静态底板位图缓存（GDI 对象缓存在进程退出前复用，不逐帧释放）。</summary>
    public static void DisposeCache()
    {
        foreach (KeyValuePair<string, Bitmap> kv in _frameCache)
        {
            try { kv.Value.Dispose(); } catch { }
        }
        _frameCache.Clear();
    }

    // ------------------------------------------------------------------ classic

    private static void DrawClassic(Graphics g, Size client, PetLayoutRects layout, PetState state, PetPose pose, Image avatarArt)
    {
        float breath = 1f + (float)pose.Breath;
        float bob = (float)pose.BobY * K;
        float size = layout.AvatarRect.W * breath;
        float cx = client.Width / 2f;
        float cy = client.Height / 2f + bob + PxF(3f);

        // 提醒脉冲环（Pose.Pulse 0..1）。
        if (state == PetState.Remind && pose.Pulse > 0)
        {
            int ra = (int)(70 + 185 * pose.Pulse);
            float pad = PxF(5f);
            using (Pen pulse = new Pen(Color.FromArgb(ra, 255, 205, 140), PxF(2.4f)))
                g.DrawEllipse(pulse, cx - size / 2f - pad, cy - size / 2f - pad, size + pad * 2f, size + pad * 2f);
        }

        // 思考/整理上升提示三点。
        if (state == PetState.Work || state == PetState.Think || state == PetState.Organize)
        {
            float ox = cx + size * 0.42f;
            SolidBrush dot = Brush(Color.FromArgb(220, 255, 232, 168));
            {
                for (int i = 0; i < 3; i++)
                {
                    float dy = PxF(7f) + i * PxF(6.5f) - ((TimelinePhase(pose) * 2f + i) % 3f) * PxF(1.2f);
                    g.FillEllipse(dot, ox - PxF(2.5f), cy + size * 0.20f + dy, PxF(5f), PxF(5f));
                }
            }
        }

        // 底部投影。
        RectangleF shadowRect = new RectangleF(cx - PxF(34f), client.Height - PxF(24f), PxF(68f), PxF(14f));
        g.FillEllipse(Brush(ShadowFill), shadowRect);

        RectangleF circle = new RectangleF(cx - size / 2f, cy - size / 2f, size, size);
        using (GraphicsPath clip = new GraphicsPath())
        {
            clip.AddEllipse(circle);
            g.SetClip(clip);
            g.FillEllipse(Brush(BodyFill), circle);
            if (avatarArt != null)
            {
                float over = PxF(3f);
                g.DrawImage(avatarArt, new RectangleF(circle.X - over, circle.Y - over, circle.Width + over * 2f, circle.Height + over * 2f));
            }
            else
            {
                SolidBrush moon = Brush(Color.FromArgb(180, 161, 255));
                g.FillEllipse(moon, circle.X + size * 0.18f, circle.Y + size * 0.16f, size * 0.64f, size * 0.64f);
            }
            g.ResetClip();
        }
        g.DrawEllipse(Pen(BodyEdge, PxF(2.2f)), circle);

        // 右上星芒。
        float sx = cx + size * 0.42f, sy = cy - size * 0.44f;
        float r = PxF(4f) + (float)Math.Sin(TimelinePhase(pose) * 1.5f) * K;
        g.FillPolygon(Brush(SparkleFill), new PointF[] {
            new PointF(sx, sy - r), new PointF(sx + r * 0.35f, sy - r * 0.35f), new PointF(sx + r, sy),
            new PointF(sx + r * 0.35f, sy + r * 0.35f), new PointF(sx, sy + r), new PointF(sx - r * 0.35f, sy + r * 0.35f),
            new PointF(sx - r, sy), new PointF(sx - r * 0.35f, sy - r * 0.35f) });

        DrawPill(g, client, layout, state);
        DrawOverlay(g, client, layout, state, pose);
    }

    // ------------------------------------------------------------------ capsule

    private static void DrawCapsule(Graphics g, Size client, PetLayoutRects layout, PetState state, PetPose pose)
    {
        RectangleF body = ToRectF(layout.BodyRect);
        using (GraphicsPath path = new GraphicsPath())
        {
            AddRounded(path, body, PxF(17f));
            g.FillPath(Brush(BodyFill), path);
            g.DrawPath(Pen(BodyEdge, PxF(1.6f)), path);
        }

        // 左 14φ 状态圆点。
        RectangleF dot = ToRectF(layout.AvatarRect);
        g.FillEllipse(Brush(StateDotColor(state)), dot);

        // 右侧单行短文本。
        string label = PetMachine.StateLabel(state);
        StringFormat fmt = CenterFormat();
        g.DrawString(label, LabelFont(), Brush(PillText), ToRectF(layout.TextRect), fmt);
    }

    // --------------------------------------------------------------------- full

    private static void DrawFull(Graphics g, Size client, PetLayoutRects layout, PetState state, PetPose pose, Image avatarArt, int levelBadge)
    {
        RectangleF head = ToRectF(layout.AvatarRect);
        RectangleF body = ToRectF(layout.BodyRect);

        // 原创圆月团子身体剪影（圆角矩形 + 下摆）。
        using (GraphicsPath bodyPath = new GraphicsPath())
        {
            AddRounded(bodyPath, body, PxF(18f));
            g.FillPath(Brush(BodyFill), bodyPath);
            g.DrawPath(Pen(BodyEdge, PxF(1.8f)), bodyPath);
        }

        // 小脚：随 LegSwing 摆动。
        float legSwing = (float)pose.LegSwing * PxF(6f);
        g.FillEllipse(Brush(BodyFill), body.X + PxF(14f) + legSwing, body.Bottom - PxF(10f), PxF(18f), PxF(12f));
        g.FillEllipse(Brush(BodyFill), body.Right - PxF(32f) - legSwing, body.Bottom - PxF(10f), PxF(18f), PxF(12f));

        // 头部圆。
        g.FillEllipse(Brush(BodyFill), head);
        g.DrawEllipse(Pen(BodyEdge, PxF(2f)), head);

        // 头像贴脸圆（内缩 10 逻辑 px）。
        RectangleF face = RectangleF.Inflate(head, -PxF(10f), -PxF(10f));
        if (avatarArt != null)
        {
            g.DrawImage(avatarArt, face);
        }
        else
        {
            g.FillEllipse(Brush(Color.FromArgb(180, 161, 255)), face);
        }

        // 脸：眼睛（眨眼 / 视线偏移）+ 嘴。
        float eyeDx = (float)pose.EyeDx;
        float eyeY = head.Y + head.Height * 0.42f;
        float eyeLX = head.X + head.Width * 0.36f + eyeDx;
        float eyeRX = head.X + head.Width * 0.64f + eyeDx;
        if (pose.Blink >= 0.5)
        {
            g.DrawLine(Pen(PillText, PxF(1.4f)), eyeLX - PxF(5f), eyeY, eyeLX + PxF(5f), eyeY);
            g.DrawLine(Pen(PillText, PxF(1.4f)), eyeRX - PxF(5f), eyeY, eyeRX + PxF(5f), eyeY);
        }
        else
        {
            g.FillEllipse(Brush(PillText), eyeLX - PxF(3f), eyeY - PxF(3f), PxF(6f), PxF(6f));
            g.FillEllipse(Brush(PillText), eyeRX - PxF(3f), eyeY - PxF(3f), PxF(6f), PxF(6f));
        }
        g.DrawArc(Pen(PillText, PxF(1.2f)), head.X + head.Width * 0.42f, head.Y + head.Height * 0.58f, head.Width * 0.16f, PxF(8f), 10, 160);

        // 等级徽标。
        if (levelBadge > 0 && layout.BadgeRect.W > 0)
        {
            RectangleF badge = ToRectF(layout.BadgeRect);
            g.FillEllipse(Brush(Color.FromArgb(235, 64, 176, 110)), badge);
            g.DrawString(levelBadge.ToString(), LabelFont(), Brush(Color.White), badge, CenterFormat());
        }

        DrawPill(g, client, layout, state);
        DrawOverlay(g, client, layout, state, pose);
    }

    // --------------------------------------------------------------------- ring

    private static void DrawRing(Graphics g, Size client, PetLayoutRects layout, PetState state, PetPose pose, Image avatarArt)
    {
        RectangleF ring = ToRectF(layout.RingRect);
        RectangleF inner = ToRectF(layout.AvatarRect);

        // 背景环。
        Pen back = Pen(Color.FromArgb(90, 120, 120, 150), PxF(8f));
        g.DrawEllipse(back, ring);

        // 进度弧（-90° 起扫）。
        if (pose.Progress01 > 0.01)
        {
            Pen arc = Pen(StateDotColor(state), PxF(8f));
            g.DrawArc(arc, ring, -90f, (float)(360.0 * pose.Progress01));
        }

        g.FillEllipse(Brush(BodyFill), inner);
        if (avatarArt != null) g.DrawImage(avatarArt, inner);
        else g.FillEllipse(Brush(Color.FromArgb(180, 161, 255)), inner);

        // 状态小圆点。
        g.FillEllipse(Brush(StateDotColor(state)), ring.Right - PxF(6f), ring.Top - PxF(4f), PxF(12f), PxF(12f));
    }

    // ------------------------------------------------------------------ 叠加层

    private static void DrawOverlay(Graphics g, Size client, PetLayoutRects layout, PetState state, PetPose pose)
    {
        if (pose.Overlay == "zzz" && pose.Zzz > 0)
        {
            float alpha = (float)pose.Zzz;
            RectangleF head = ToRectF(layout.AvatarRect);
            Color zc = Color.FromArgb((int)(220 * alpha), 220, 230, 255);
            using (SolidBrush zzz = new SolidBrush(zc))
                g.DrawString("Zzz", LabelFont(), zzz, head.Right - PxF(6f), head.Top - PxF(14f));
        }
        else if (pose.Overlay == "celebrate")
        {
            float cx = client.Width / 2f, cy = client.Height / 2f;
            for (int i = 0; i < 5; i++)
            {
                double ang = Math.PI * 2 * i / 5.0;
                float px = cx + (float)Math.Cos(ang) * layout.AvatarRect.W * 0.6f;
                float py = cy + (float)Math.Sin(ang) * layout.AvatarRect.W * 0.6f;
                g.FillEllipse(Brush(SparkleFill), px - PxF(3f), py - PxF(3f), PxF(6f), PxF(6f));
            }
        }
        else if (pose.Overlay == "focus")
        {
            RectangleF ring = ToRectF(layout.RingRect);
            if (ring.Width > 0)
            {
                Pen focus = Pen(Color.FromArgb(180, 90, 150, 255), PxF(2f));
                g.DrawEllipse(focus, RectangleF.Inflate(ring, PxF(4f), PxF(4f)));
            }
        }
    }

    private static void DrawPill(Graphics g, Size client, PetLayoutRects layout, PetState state)
    {
        string label = PetMachine.StateLabel(state);
        Font font = LabelFont();
        SizeF ts = g.MeasureString(label, font);
        float pw = Math.Max(PxF(46f), ts.Width + PxF(14f));
        float ph = PxF(19f);
        RectangleF pill = new RectangleF((client.Width - pw) / 2f, PxF(5f), pw, ph);

        Color fill = state == PetState.Remind ? Color.FromArgb(235, 120, 70, 30) : PillFill;
        Color edge = state == PetState.Remind ? Color.FromArgb(245, 255, 196, 120)
            : state == PetState.Happy ? Color.FromArgb(240, 140, 230, 170) : PillEdge;

        using (GraphicsPath pp = new GraphicsPath())
        {
            AddRounded(pp, pill, PxF(9f));
            g.FillPath(Brush(fill), pp);
            g.DrawPath(Pen(edge, PxF(1.2f)), pp);
        }
        g.DrawString(label, font, Brush(PillText),
            pill.X + (pill.Width - ts.Width) / 2f, pill.Y + (pill.Height - ts.Height) / 2f - 0.5f);
    }

    // ------------------------------------------------------------------ 工具

    private static Color StateDotColor(PetState state)
    {
        switch (state)
        {
            case PetState.Work:
            case PetState.Think:
            case PetState.Organize:
            case PetState.Focus: return Color.FromArgb(255, 90, 150, 255);
            case PetState.Happy:
            case PetState.Celebrate: return Color.FromArgb(255, 255, 150, 200);
            case PetState.Sleep: return Color.FromArgb(255, 170, 140, 255);
            case PetState.Remind: return Color.FromArgb(255, 255, 196, 120);
            case PetState.Eat: return Color.FromArgb(255, 120, 220, 150);
            case PetState.Dizzy: return Color.FromArgb(255, 240, 220, 90);
            default: return Color.FromArgb(255, 150, 150, 160);
        }
    }

    private static float TimelinePhase(PetPose pose)
    {
        // 时间轴未回传相位相位角，用姿态分量合成一个稳定的 0..2π 相位供提示点/星芒使用。
        return (float)(Math.Atan2(pose.BobY, pose.Breath + 0.0001) + Math.PI);
    }

    private static SolidBrush Brush(Color c)
    {
        int key = (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
        SolidBrush b;
        if (!_brushes.TryGetValue(key, out b))
        {
            b = new SolidBrush(c);
            _brushes[key] = b;
        }
        return b;
    }

    private static Pen Pen(Color c, float width)
    {
        int key = (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
        key = (key * 31) ^ ((int)(width * 100));
        Pen p;
        if (!_pens.TryGetValue(key, out p))
        {
            p = new Pen(c, width);
            _pens[key] = p;
        }
        return p;
    }

    private static Font LabelFont()
    {
        if (_labelFont == null)
            _labelFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        return _labelFont;
    }

    private static StringFormat CenterFormat()
    {
        if (_centerFmt == null)
            _centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        return _centerFmt;
    }

    private static void AddRounded(GraphicsPath p, RectangleF r, float radius)
    {
        float rr = radius;
        p.AddArc(r.X, r.Y, rr * 2, rr * 2, 180, 90);
        p.AddArc(r.Right - rr * 2, r.Y, rr * 2, rr * 2, 270, 90);
        p.AddArc(r.Right - rr * 2, r.Bottom - rr * 2, rr * 2, rr * 2, 0, 90);
        p.AddArc(r.X, r.Bottom - rr * 2, rr * 2, rr * 2, 90, 90);
        p.CloseFigure();
    }

    private static RectangleF ToRectF(PetRect r)
    {
        return new RectangleF(r.X, r.Y, r.W, r.H);
    }

    private static RectangleF Inflate(PetRect r, int dx, int dy)
    {
        return new RectangleF(r.X - dx, r.Y - dy, r.W + dx * 2, r.H + dy * 2);
    }
}
