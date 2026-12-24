using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;

// ============================================================================
// V11.7.0 · 鲸鱼娘 · 大肥鱼（whale）形态
// 三视图透明精灵（正面 / 侧面 / 背面）移植自 MIT 许可的 GitHub 项目
// 1190fasheqi/dafeiyu-pet（sprites/正面.png、侧面.png、背面.png），并按
// StudyMoon 的状态机 / 姿态时间轴 / 高 DPI 布局做了 GDI+ 渲染重写：
//   - 三视图随散步方向 / 拖拽方向切换，侧面自动水平镜像；
//   - 呼吸、摇摆、行走起伏、蹦跳、进食、睡眠 Zzz、专注进度、庆祝、眩晕；
//   - 窗口轮廓 Region 由精灵 alpha 轮廓逐格采样生成（透明处点击穿透）；
//   - 资源缺失时由 PetRenderer 回落 classic 绘制，不影响旧构建。
// V11.10.0：13 套契约皮肤（original 三视图；其余单图，side/back 回退 front；
// foxtail 为 5×5 帧序列图集）。旧 `amber` 兼容映射到 `caramel`。
// 全局命名空间，C# 7.0，net48 BCL。
// ============================================================================

/// <summary>鲸鱼娘三视图精灵渲染器（静态状态由 PetWindow 在绘制/建 Region 前设置）。</summary>
public static class PetWhaleRenderer
{
    /// <summary>视图：正面（朝下 / 朝向观众）。</summary>
    public const int ViewFront = 0;
    /// <summary>视图：侧面（原图朝左，朝右时镜像）。</summary>
    public const int ViewSide = 1;
    /// <summary>视图：背面（朝上走）。</summary>
    public const int ViewBack = 2;

    // ---- 多皮肤（V11.10.0 契约 13 套，顺序即 SkinCode）----
    /// <summary>帧动画皮肤 id。</summary>
    public const string SkinFoxtail = "foxtail";
    /// <summary>jyn 女仆皮肤 id（3 套，图集帧轨驱动）。</summary>
    public const string SkinJynAnye = "jyn-anyejinjin";
    public const string SkinJynLanhai = "jyn-lanhainishang";
    public const string SkinJynBing = "jyn-bingjing";

    /// <summary>全部可用皮肤 id（顺序即 <see cref="SkinCode"/> 0..12）。</summary>
    public static readonly string[] SkinIds =
    {
        "original", "deepsea", "sakura", "mint", "twilight", "caramel",
        "silver", "ink", "ember", "jyn-anyejinjin", "jyn-lanhainishang",
        "jyn-bingjing", "foxtail"
    };

    // ---- jyn 图集分组与可用轨（资源名 jyn_<group>_<track>.png）----
    private static readonly Dictionary<string, string> JynGroups = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "jyn-anyejinjin", "anyejinjin" },
        { "jyn-lanhainishang", "lanhainishang" },
        { "jyn-bingjing", "bingjing_gongzhu" }
    };

    private static readonly Dictionary<string, HashSet<string>> JynTracks = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
    {
        { "anyejinjin", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "idle", "rest", "angry" } },
        { "lanhainishang", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "idle", "lift_skirt" } },
        { "bingjing_gongzhu", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "idle", "rest", "staff", "tsundere", "angry" } }
    };

    /// <summary>jyn 循环轨（其余动作轨播完停末帧）。</summary>
    private static readonly HashSet<string> JynLoopTracks = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "idle", "rest" };

    private static string _skin = SkinIds[0];

    /// <summary>当前状态已持续毫秒数（由 PetWindow 每帧写入 NowMs()-stateSinceMs），驱动帧动画相位。</summary>
    public static long StateElapsedMs = 0;

    /// <summary>动作轨覆盖（非空且未到 <see cref="ActionUntilMs"/> 时优先播放）。</summary>
    public static string ActionTrack = "";
    /// <summary>动作轨覆盖截止时刻（epoch ms）。</summary>
    public static long ActionUntilMs;
    /// <summary>冻结帧动画（躺平时保持首帧）。</summary>
    public static bool FreezeAnim;
    /// <summary>躺平姿态标记（压扁 + 倾斜）。</summary>
    public static bool LieDown;

    /// <summary>短暂播放指定动作轨，到 untilMs 后回落状态轨；空串清除覆盖。</summary>
    public static void PlayAction(string track, long untilMs)
    {
        ActionTrack = string.IsNullOrEmpty(track) ? "" : track;
        ActionUntilMs = untilMs;
    }

    /// <summary>当前皮肤是否为帧动画皮肤（foxtail）。</summary>
    public static bool IsFrameSkin
    {
        get { return string.Equals(_skin, SkinFoxtail, StringComparison.Ordinal); }
    }

    /// <summary>当前皮肤是否为 jyn 女仆帧轨皮肤。</summary>
    public static bool IsJynSkin
    {
        get { return JynGroups.ContainsKey(_skin); }
    }

    /// <summary>皮肤类型：triple（三视图）/ single（单图）/ frames（foxtail 图集）/ jframes（jyn 图集）。</summary>
    public static string SkinKind
    {
        get
        {
            if (IsFrameSkin) return "frames";
            if (IsJynSkin) return "jframes";
            if (string.Equals(_skin, SkinIds[0], StringComparison.Ordinal)) return "triple";
            return "single";
        }
    }

    // ---- 由 PetWindow 每帧写入的上下文 ----
    /// <summary>散步朝向视图（0 正 / 1 侧 / 2 背）。</summary>
    public static int WanderView = ViewFront;
    /// <summary>散步朝向：侧面是否镜像（朝右）。</summary>
    public static bool WanderFlip = false;
    /// <summary>行走相位（弧度），驱动步伐起伏。朝上 / 朝下时仅做轻微起伏。</summary>
    public static double WalkPhase = 0.0;
    /// <summary>行走权重 0..1（起步/停步平滑过渡）。</summary>
    public static double WalkWeight = 0.0;
    /// <summary>当前时刻（Unix ms），用于环境摇摆 / 覆盖层动画。</summary>
    public static long ClockMs = 0;

    /// <summary>本帧实际绘制视图（ResolveDrawView 解析后由 PetWindow 写入）。</summary>
    public static int ActiveView = ViewFront;
    /// <summary>本帧实际是否水平镜像。</summary>
    public static bool ActiveFlip = false;

    // ---- 行走 / 转向 / 停步过渡参数（V11.11.0，由 PetWindow 每帧写入 RenderFrame）----
    /// <summary>转向权重 0..1（与 ActiveView 交叉淡化配合，做倾斜 / 压缩过渡）。</summary>
    public static float TurnWeight { get; set; }
    /// <summary>转向方向 -1..1（左 / 右倾斜方向）。</summary>
    public static float TurnDir { get; set; }
    /// <summary>停步权重 0..1（settle：轻微下蹲回弹 / 惯性晃动；停步后由 PetWindow 衰减）。</summary>
    public static float StopWeight { get; set; }
    /// <summary>速度归一化 0..1，缩放步态起伏 / 摆幅幅度。</summary>
    public static float SpeedNorm { get; set; }

    // ---- 转向交叉淡化（移植上游 prev_key / cur_key + cross_t）----
    /// <summary>上一帧视图（交叉淡化旧视图）。</summary>
    public static int PrevView = ViewFront;
    /// <summary>上一帧是否水平镜像。</summary>
    public static bool PrevFlip = false;
    /// <summary>交叉淡化权重 0..1：1 = 刚切换（旧视图全显），0 = 已落定（新视图全显）。</summary>
    public static double CrossAlpha = 0.0;

    private static readonly Image[] _art = new Image[3];
    private static bool _artTried;
    private static readonly Dictionary<string, Bitmap> _scaled = new Dictionary<string, Bitmap>();
    private static readonly Dictionary<string, Region> _regions = new Dictionary<string, Region>();
    private static readonly Dictionary<int, Font> _fonts = new Dictionary<int, Font>();
    private static readonly Dictionary<int, SolidBrush> _brushes = new Dictionary<int, SolidBrush>();
    private static readonly Dictionary<int, Pen> _pens = new Dictionary<int, Pen>();

    // ---- foxtail 帧序列图集（5 列 × 5 行 = 25 帧，240×230/格，120ms/帧）----
    private const int AtlasCols = 5;
    private const int AtlasRows = 5;
    private const int AtlasFrames = AtlasCols * AtlasRows;
    private const int AtlasCellW = 240;
    private const int AtlasCellH = 230;
    private const int FrameMs = 120;
    // eat 为单次播放轨：25 帧 × 120ms = 3000ms 完整播完后停末帧，不在中途回绕 / 截断。
    private static readonly HashSet<string> _loopTracks = new HashSet<string> { "idle", "work", "sleeping" };
    private static readonly Dictionary<string, Bitmap> _atlases = new Dictionary<string, Bitmap>();
    private static readonly Dictionary<string, Bitmap> _jynAtlases = new Dictionary<string, Bitmap>();
    private static string _track = "";

    private static float K { get { float k = PetRenderer.DpiScale; return k > 0f ? k : 1f; } }

    /// <summary>当前皮肤 id（默认 "original"）。</summary>
    public static string Skin
    {
        get { return _skin; }
    }

    /// <summary>当前皮肤在 <see cref="SkinIds"/> 中的序号（0..12），供 Region 签名区分皮肤。</summary>
    public static int SkinCode
    {
        get
        {
            for (int i = 0; i < SkinIds.Length; i++)
            {
                if (string.Equals(SkinIds[i], _skin, StringComparison.Ordinal)) return i;
            }
            return 0;
        }
    }

    /// <summary>
    /// 切换皮肤。id 不在 <see cref="SkinIds"/> 内时回退 "original"；与当前皮肤不同才生效：
    /// 释放当前三视图、清空缩放 / Region 缓存并重新加载新皮肤三视图，避免残留旧皮肤。
    /// </summary>
    public static void SetSkin(string id)
    {
        string resolved = ResolveSkinId(id);
        if (string.Equals(resolved, _skin, StringComparison.Ordinal)) return;
        _skin = resolved;
        ReleaseArt();
        ClearImageCaches();
        EnsureArt();
    }

    /// <summary>精灵资源是否可用（不可用时调用方回落 classic）。单图皮肤仅要求 front 非空。</summary>
    public static bool HasArt
    {
        get
        {
            EnsureArt();
            if (_art[0] != null) return true;
            if (IsFrameSkin && GetAtlas("idle") != null) return true;
            if (IsJynSkin && GetJynAtlas(JynGroup(_skin), "idle") != null) return true;
            return false;
        }
    }

    private static string ResolveSkinId(string id)
    {
        if (!string.IsNullOrEmpty(id))
        {
            // 旧自调 amber 一次性迁移为契约 caramel。
            if (string.Equals(id, "amber", StringComparison.OrdinalIgnoreCase)) return "caramel";
            foreach (string s in SkinIds)
            {
                if (string.Equals(s, id, StringComparison.OrdinalIgnoreCase)) return s;
            }
        }
        return SkinIds[0];
    }

    private static bool EnsureArt()
    {
        if (_artTried) return _art[0] != null;
        _artTried = true;
        LoadSkinArt(_skin);
        return _art[0] != null;
    }

    /// <summary>
    /// 按皮肤加载三视图；单图皮肤 side/back 缺失回退 front；front 仍缺时按
    /// 原皮肤→旧 whale_* / 其它皮肤→original→旧 whale_* 链回退。
    /// </summary>
    private static void LoadSkinArt(string skin)
    {
        for (int v = 0; v < 3; v++)
            _art[v] = LoadRes(SkinResName(skin, v));

        // 单图皮肤：侧面 / 背面缺图一律回退正面（左右朝向靠水平镜像处理）。
        if (_art[1] == null) _art[1] = _art[0];
        if (_art[2] == null) _art[2] = _art[0];

        bool isOriginal = string.Equals(skin, SkinIds[0], StringComparison.Ordinal);
        for (int v = 0; v < 3; v++)
        {
            if (_art[v] != null) continue;
            if (isOriginal)
            {
                _art[v] = LoadRes(OldResName(v));
            }
            else
            {
                _art[v] = LoadRes(SkinResName(SkinIds[0], v));
                if (_art[v] == null) _art[v] = LoadRes(OldResName(v));
            }
        }
    }

    /// <summary>释放当前三视图并复位尝试标记（不碰字体 / 画刷 / 画笔缓存）。</summary>
    private static void ReleaseArt()
    {
        for (int v = 0; v < 3; v++)
        {
            try { if (_art[v] != null) _art[v].Dispose(); } catch { }
            _art[v] = null;
        }
        _artTried = false;
    }

    /// <summary>清空精灵缩放缓存与轮廓 Region 缓存（皮肤切换后必须失效）。</summary>
    private static void ClearImageCaches()
    {
        foreach (KeyValuePair<string, Bitmap> kv in _scaled) { try { kv.Value.Dispose(); } catch { } }
        _scaled.Clear();
        foreach (KeyValuePair<string, Region> kv in _regions) { try { kv.Value.Dispose(); } catch { } }
        _regions.Clear();
        foreach (KeyValuePair<string, Bitmap> kv in _atlases) { try { kv.Value.Dispose(); } catch { } }
        _atlases.Clear();
        foreach (KeyValuePair<string, Bitmap> kv in _jynAtlases) { try { kv.Value.Dispose(); } catch { } }
        _jynAtlases.Clear();
        _track = "";
        ActionTrack = "";
        ActionUntilMs = 0;
        FreezeAnim = false;
        LieDown = false;
    }

    private static string SkinResName(string skin, int view)
    {
        return "skin_" + skin + "_" + ViewResName(view) + ".png";
    }

    private static string OldResName(int view)
    {
        return "whale_" + ViewResName(view) + ".png";
    }

    private static string ViewResName(int view)
    {
        return view == ViewSide ? "side" : view == ViewBack ? "back" : "front";
    }

    private static Image LoadRes(string name)
    {
        try
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) return null;
                // 复制到内存流，避免 GDI+ 延迟解码与资源流生命周期绑定。
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    ms.Position = 0;
                    using (Image raw = Image.FromStream(ms))
                        return new Bitmap(raw);
                }
            }
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ 视图解析

    /// <summary>按状态决定实际视图与镜像；不修改 WanderView（散步朝向保留）。</summary>
    public static void ResolveDrawView(PetState state, int wanderView, bool wanderFlip, out int view, out bool flip)
    {
        view = wanderView < 0 || wanderView > 2 ? ViewFront : wanderView;
        flip = wanderFlip;
        switch (state)
        {
            case PetState.Drag:
            case PetState.Fling:
            case PetState.Dizzy:
                view = ViewSide;
                break;
            case PetState.Happy:
            case PetState.Talk:
            case PetState.Eat:
            case PetState.Sleep:
            case PetState.Wake:
            case PetState.Celebrate:
            case PetState.Remind:
                view = ViewFront;
                flip = false;
                break;
            case PetState.Focus:
                view = ViewSide;
                break;
            case PetState.Work:
            case PetState.Think:
            case PetState.Organize:
            case PetState.Stretch:
            default:
                // Idle / Hover / 学习 / 思考 / 整理：沿用散步朝向（正面 / 侧面 / 背面）。
                break;
        }
    }

    // ------------------------------------------------------------------ 主绘制

    /// <summary>绘制一帧鲸鱼娘。</summary>
    public static void Draw(Graphics g, Size client, PetLayoutRects layout, PetState state, PetPose pose,
        PetPreferences pref, int levelBadge)
    {
        if (g == null || !EnsureArt()) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        float k = K;
        bool anim = pref == null || pref.Animations;
        RectangleF r = ToRectF(layout.AvatarRect);
        if (r.Width <= 1f || r.Height <= 1f) return;
        float cx = r.X + r.Width / 2f;
        float footY = r.Bottom;
        double t = ClockMs / 1000.0;

        // V11.10.0：foxtail 帧序列皮肤走独立图集轨道绘制（跳过与帧冲突的旋转 / 呼吸）。
        if (IsFrameSkin)
        {
            DrawFoxtail(g, r, state, pose, k, t, levelBadge);
            return;
        }

        // V11.10.0：jyn 女仆皮肤走 5×5 图集帧轨（127ms/帧），图集缺失回退静态 front。
        if (IsJynSkin)
        {
            DrawJyn(g, r, state, pose, k, t, levelBadge);
            return;
        }

        int view = ActiveView;
        if (view < 0 || view > 2) view = ViewFront;
        Bitmap sprite = GetSprite(view, ActiveFlip, (int)Math.Round(r.Height));
        if (sprite == null) return;

        // ---- 动态参数（由时间轴姿态 + 行走相位合成）----
        float breath = (anim && !FreezeAnim) ? (float)pose.Breath : 0f;
        float sy = 1f + breath * 0.55f;
        float sx = 1f + breath * 0.35f;
        float bob = (anim && !FreezeAnim) ? (float)pose.BobY * k : 0f;
        float rot = 0f;
        // 躺平：压扁 + 拉宽 + 倾斜，帧冻结由 FreezeAnim 控制。
        if (LieDown)
        {
            sy *= 0.72f;
            sx *= 1.16f;
            rot += 6f;
        }
        if (anim)
        {
            // 环境轻摆（约 3.8s 一个周期）。
            rot += 1.15f * (float)Math.Sin(t * 2.0 * Math.PI / 3.8);
            // 行走 / 转向 / 停步步态：bob/rot/sx/sy 由统一步态合成，幅度随 SpeedNorm 缩放。
            float gBob, gRot, gSx, gSy, gLean;
            ComputeGait(view, k, out gBob, out gRot, out gSx, out gSy, out gLean);
            bob += gBob;
            rot += gRot;
            sx *= gSx;
            sy *= gSy;
            rot += gLean * (view == ViewSide ? 1f : 0.25f);
            rot += (float)(pose.Rotation * 57.29578);
            if (state == PetState.Happy || state == PetState.Celebrate)
            {
                sx *= 1.035f; sy *= 0.975f;
            }
            else if (state == PetState.Eat)
            {
                sy *= (float)(1.0 + 0.018 * Math.Sin(t * 2.0 * Math.PI / 0.55));
                rot += (float)(2.2 * Math.Sin(t * 2.0 * Math.PI / 0.55));
            }
            else if (state == PetState.Sleep)
            {
                sy = 1f + 0.012f * (float)Math.Sin(t * 2.0 * Math.PI / 4.2);
                sx = 1.035f;
            }
        }
        // 旋转限幅：常规 ±4.5°；躺平倾斜放宽到 ±8°。窗口左右各留余量避免顶角被 Region 裁掉。
        float rotMax = LieDown ? 8f : 4.5f;
        if (rot > rotMax) rot = rotMax; else if (rot < -rotMax) rot = -rotMax;

        // ---- 1) 地面投影 ----
        float shW = r.Width * 0.56f, shH = 13f * k;
        float lift = bob < 0 ? Math.Min(1f, -bob / (14f * k)) : 0f;
        int shA = (int)(52 * (1f - 0.45f * lift));
        using (SolidBrush shadow = new SolidBrush(Color.FromArgb(shA, 10, 14, 32)))
            g.FillEllipse(shadow, cx - shW / 2f + (float)Math.Sin(rot * Math.PI / 180.0) * 5f * k,
                footY - shH * 0.55f, shW * (1f - 0.12f * lift), shH);

        // ---- 2) 专注底座进度环（角色身后）----
        if (state == PetState.Focus && pose.Progress01 > 0.001)
        {
            RectangleF ring = new RectangleF(cx - 64f * k, footY - 15f * k, 128f * k, 26f * k);
            using (Pen back = new Pen(Color.FromArgb(70, 140, 160, 230), 4.5f * k))
                g.DrawEllipse(back, ring);
            using (Pen arc = new Pen(Color.FromArgb(235, 96, 150, 255), 4.5f * k))
            {
                arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round;
                g.DrawArc(arc, ring, -90f, (float)(360.0 * Clamp01(pose.Progress01)));
            }
        }

        // ---- 3) 身体（以脚底为锚点做呼吸 / 摇摆 / 蹦跳 / 镜像）----
        // 局部函数：按视图 / 镜像 / 透明度绘制单个身体精灵；同一 footY / 缩放 / 旋转锚点。
        void DrawBody(int bodyView, bool bodyFlip, float alpha)
        {
            Bitmap s = GetSprite(bodyView, bodyFlip, (int)Math.Round(r.Height));
            if (s == null) return;
            float bw = s.Width, bh = s.Height;
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, footY + bob);
            g.RotateTransform(rot);
            g.ScaleTransform(bodyFlip ? -sx : sx, sy);
            if (alpha < 0.999f)
            {
                var cm = new ColorMatrix();
                cm.Matrix33 = alpha;
                using (var attrs = new ImageAttributes())
                {
                    attrs.SetColorMatrix(cm);
                    var dest = new[]
                    {
                        new PointF(-bw / 2f, -bh),
                        new PointF(bw / 2f, -bh),
                        new PointF(-bw / 2f, 0f)
                    };
                    g.DrawImage(s, dest, new RectangleF(0f, 0f, s.Width, s.Height), GraphicsUnit.Pixel, attrs);
                }
            }
            else
            {
                g.DrawImage(s, -bw / 2f, -bh, bw, bh);
            }
            g.Restore(st);
        }

        // 转向交叉淡化：旧视图以 CrossAlpha 先画，新视图以 (1-CrossAlpha) 后画；权重不足 0.02 时与原行为一致。
        bool fading = CrossAlpha > 0.02 && (PrevView != ActiveView || PrevFlip != ActiveFlip);
        if (fading)
        {
            DrawBody(PrevView, PrevFlip, (float)CrossAlpha);
            DrawBody(ActiveView, ActiveFlip, (float)(1.0 - CrossAlpha));
        }
        else
        {
            DrawBody(ActiveView, ActiveFlip, 1f);
        }

        // ---- 4) 状态覆盖层 ----
        if (state == PetState.Sleep && pose.Zzz > 0)
            DrawZzz(g, cx, footY, r, k, pose.Zzz, t);
        else if (state == PetState.Eat)
            DrawRiceBowl(g, cx, footY, r, k, t, bob);
        else if (state == PetState.Celebrate || state == PetState.Happy)
            DrawSparkles(g, cx, footY, r, k, t, state == PetState.Celebrate ? 7 : 4);
        else if (state == PetState.Remind)
            DrawPulseRing(g, cx, footY, r, k, pose.Pulse);
        else if (state == PetState.Dizzy)
            DrawDizzyStars(g, cx, footY, r, k, t);
        else if (state == PetState.Focus)
            DrawFocusTag(g, cx, footY, r, k);

        // ---- 5) 等级徽标 ----
        if (levelBadge > 0)
        {
            float bs = 22f * k;
            // 鲸鱼娘窗口按精灵轮廓裁剪，徽标须落在轮廓内（头发右上侧），放在窗口角落会被 Region 裁掉。
            RectangleF b = new RectangleF(cx + r.Width * 0.24f - bs * 0.5f, footY - r.Height * 0.84f - bs * 0.5f, bs, bs);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(238, 64, 176, 110)))
                g.FillEllipse(bg, b);
            using (Pen edge = new Pen(Color.FromArgb(230, 255, 255, 255), 1.2f * k))
                g.DrawEllipse(edge, b);
            Font f = FontPx((int)Math.Round(11f * k)); // 缓存字体不可 Dispose
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (SolidBrush tb = new SolidBrush(Color.White))
                g.DrawString(levelBadge.ToString(), f, tb, new RectangleF(b.X, b.Y, b.Width, b.Height - 0.5f * k), sf);
        }
    }

    // ------------------------------------------------------------------ foxtail 帧序列

    /// <summary>状态 → 图集轨道映射；未映射态回退 idle。动作轨覆盖优先（图集缺失由绘制层回落状态轨）。</summary>
    private static string ResolveTrack(PetState state)
    {
        if (!string.IsNullOrEmpty(ActionTrack) && ClockMs < ActionUntilMs) return ActionTrack;
        switch (state)
        {
            case PetState.Eat: return "eat";
            case PetState.Happy:
            case PetState.Remind: return "heart";
            case PetState.Talk: return "tease";
            case PetState.Work:
            case PetState.Think:
            case PetState.Organize:
            case PetState.Focus: return "work";
            case PetState.Celebrate: return "work_success";
            case PetState.Sleep: return "sleeping";
            case PetState.Dizzy: return "sneeze";
            case PetState.Drag:
            case PetState.Fling: return "idle";
            default: return "idle";
        }
    }

    /// <summary>懒加载指定轨道图集（资源名 fox_&lt;track，横杠换下划线）；缺失返回 null 并缓存。</summary>
    private static Bitmap GetAtlas(string track)
    {
        Bitmap bmp;
        if (_atlases.TryGetValue(track, out bmp)) return bmp;
        bmp = (Bitmap)LoadRes("fox_" + track.Replace('-', '_') + ".png");
        _atlases[track] = bmp;
        return bmp;
    }

    /// <summary>
    /// 绘制 foxtail 帧序列：5×5 图集按 StateElapsedMs / 120ms 推进；循环轨 idle/work/sleeping
    /// 循环，其余轨（含 eat：25 帧 × 120ms = 3000ms）播完停末帧，不提前回绕 / 截断。
    /// 接入 ActiveFlip 中心镜像、WalkWeight/WalkPhase 步态与 Turn/Stop 过渡；保留地面投影 /
    /// 专注环 / 等级徽标。图集缺失时回退 front 静态立绘。
    /// </summary>
    private static void DrawFoxtail(Graphics g, RectangleF r, PetState state, PetPose pose,
        float k, double t, int levelBadge)
    {
        float cx = r.X + r.Width / 2f;
        float footY = r.Bottom;

        // 1) 地面投影（与普通形态一致）。
        float shW = r.Width * 0.56f, shH = 13f * k;
        using (SolidBrush shadow = new SolidBrush(Color.FromArgb(52, 10, 14, 32)))
            g.FillEllipse(shadow, cx - shW / 2f, footY - shH * 0.55f, shW, shH);

        // 行走 / 转向 / 停步步态（foxtail 统一接入；幅度随 SpeedNorm 缩放）。
        float gBob, gRot, gSx, gSy, gLean;
        ComputeGait(ActiveView, k, out gBob, out gRot, out gSx, out gSy, out gLean);
        gBob += (float)pose.BobY * k; // 保留时间轴待机 / 进食姿态起伏。

        string track = ResolveTrack(state);
        Bitmap atlas = GetAtlas(track);
        if (atlas == null && !string.IsNullOrEmpty(ActionTrack) && ClockMs < ActionUntilMs)
        {
            // 覆盖轨图集缺失（皮肤不支持该动作）：清除覆盖并回落状态轨。
            ActionTrack = "";
            ActionUntilMs = 0;
            track = ResolveTrack(state);
            atlas = GetAtlas(track);
        }
        _track = track;
        bool drew = false;

        if (atlas != null)
        {
            int cw = Math.Max(1, atlas.Width / AtlasCols);
            int ch = Math.Max(1, atlas.Height / AtlasRows);
            long elapsed = StateElapsedMs < 0 ? 0 : StateElapsedMs;
            int idx = (int)(elapsed / FrameMs);
            if (_loopTracks.Contains(track))
            {
                idx = ((idx % AtlasFrames) + AtlasFrames) % AtlasFrames;
            }
            else
            {
                // 单次轨（含 eat：25 帧 × 120ms = 3000ms）完整播完停末帧，不提前回绕 / 截断。
                idx = Math.Min(AtlasFrames - 1, Math.Max(0, idx));
            }
            int col = idx % AtlasCols;
            int row = idx / AtlasCols;
            RectangleF src = new RectangleF(col * cw, row * ch, cw, ch);

            // 以脚底为锚点做步态变换；ActiveFlip 围绕自身中心水平镜像（碗 / 文字不参与镜像）。
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, footY + gBob);
            g.RotateTransform(gRot + gLean);
            g.ScaleTransform(ActiveFlip ? -gSx : gSx, gSy);
            RectangleF dest = new RectangleF(-r.Width / 2f, -r.Height, r.Width, r.Height);
            g.DrawImage(atlas, dest, src, GraphicsUnit.Pixel);
            g.Restore(st);
            drew = true;
        }

        if (!drew)
        {
            // 静态回退：front 立绘，沿用 ActiveFlip 镜像与步态偏移。
            Bitmap sprite = GetSprite(ViewFront, ActiveFlip, (int)Math.Round(r.Height));
            if (sprite != null)
            {
                GraphicsState st = g.Save();
                g.TranslateTransform(cx, footY + gBob);
                g.RotateTransform(gRot + gLean);
                g.ScaleTransform(ActiveFlip ? -gSx : gSx, gSy);
                float bw = sprite.Width, bh = sprite.Height;
                g.DrawImage(sprite, -bw / 2f, -bh, bw, bh);
                g.Restore(st);
                drew = true;
            }
        }

        // 进食反馈：小碗 + 咬合碎屑，咀嚼节奏与 StateElapsedMs 对齐（碗不参与镜像变换）。
        if (state == PetState.Eat)
            DrawEatFeedback(g, cx, footY, r, k, StateElapsedMs);

        // 2) 专注底座进度环（保留）。
        if (state == PetState.Focus && pose.Progress01 > 0.001)
        {
            RectangleF ring = new RectangleF(cx - 64f * k, footY - 15f * k, 128f * k, 26f * k);
            using (Pen back = new Pen(Color.FromArgb(70, 140, 160, 230), 4.5f * k))
                g.DrawEllipse(back, ring);
            using (Pen arc = new Pen(Color.FromArgb(235, 96, 150, 255), 4.5f * k))
            {
                arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round;
                g.DrawArc(arc, ring, -90f, (float)(360.0 * Clamp01(pose.Progress01)));
            }
        }

        // 3) 等级徽标（保留）。
        if (levelBadge > 0)
        {
            float bs = 22f * k;
            RectangleF b = new RectangleF(cx + r.Width * 0.24f - bs * 0.5f, footY - r.Height * 0.84f - bs * 0.5f, bs, bs);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(238, 64, 176, 110)))
                g.FillEllipse(bg, b);
            using (Pen edge = new Pen(Color.FromArgb(230, 255, 255, 255), 1.2f * k))
                g.DrawEllipse(edge, b);
            Font f = FontPx((int)Math.Round(11f * k));
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (SolidBrush tb = new SolidBrush(Color.White))
                g.DrawString(levelBadge.ToString(), f, tb, new RectangleF(b.X, b.Y, b.Width, b.Height - 0.5f * k), sf);
        }
    }

    // ------------------------------------------------------------------ jyn 帧轨

    private const int JynAtlasCols = 5;
    private const int JynAtlasRows = 5;
    private const int JynAtlasFrames = JynAtlasCols * JynAtlasRows;
    private const int JynFrameMs = 127;

    private static string JynGroup(string skin)
    {
        string g;
        return JynGroups.TryGetValue(skin, out g) ? g : null;
    }

    private static bool JynTrackAvailable(string group, string track)
    {
        HashSet<string> set;
        return group != null && JynTracks.TryGetValue(group, out set) && set.Contains(track);
    }

    /// <summary>懒加载 jyn 轨道图集（资源名 jyn_&lt;group&gt;_&lt;track&gt;.png）；不可用返回 null 并缓存。</summary>
    private static Bitmap GetJynAtlas(string group, string track)
    {
        if (!JynTrackAvailable(group, track)) return null;
        string key = group + "|" + track;
        Bitmap bmp;
        if (_jynAtlases.TryGetValue(key, out bmp)) return bmp;
        bmp = (Bitmap)LoadRes("jyn_" + group + "_" + track + ".png");
        _jynAtlases[key] = bmp;
        return bmp;
    }

    /// <summary>
    /// jyn 状态 → 轨道：动作覆盖优先；Sleep/躺平用 rest（若有）；其余 idle。
    /// Eat 无专用图集轨：回落 idle 帧轨，进食节奏（交替帧 / 点头 / 咀嚼缩放 / 碗与碎屑）由 DrawJyn 程序化合成。
    /// </summary>
    private static string ResolveJynTrack(PetState state, string group)
    {
        if (!string.IsNullOrEmpty(ActionTrack) && ClockMs < ActionUntilMs && JynTrackAvailable(group, ActionTrack))
            return ActionTrack;
        if ((state == PetState.Sleep || LieDown) && JynTrackAvailable(group, "rest")) return "rest";
        return "idle";
    }

    /// <summary>
    /// 绘制 jyn 帧轨皮肤（暗夜鎏金 / 蓝海霓裳 / 冰晶公主三套）：5×5 图集按 127ms/帧推进；
    /// idle/rest 循环，动作轨播完停末帧。接入 ActiveFlip 中心镜像、WalkWeight/WalkPhase 步态与
    /// Turn/Stop 过渡；Eat 按 StateElapsedMs 做交替帧 / 点头 / 咀嚼缩放并绘制小碗与咬合碎屑。
    /// 图集缺失回退静态 front 立绘。保留地面投影 / 专注环 / 等级徽标。
    /// </summary>
    private static void DrawJyn(Graphics g, RectangleF r, PetState state, PetPose pose,
        float k, double t, int levelBadge)
    {
        float cx = r.X + r.Width / 2f;
        float footY = r.Bottom;

        // 1) 地面投影。
        float shW = r.Width * 0.56f, shH = 13f * k;
        using (SolidBrush shadow = new SolidBrush(Color.FromArgb(52, 10, 14, 32)))
            g.FillEllipse(shadow, cx - shW / 2f, footY - shH * 0.55f, shW, shH);

        string group = JynGroup(_skin);
        string track = ResolveJynTrack(state, group);
        Bitmap atlas = GetJynAtlas(group, track);
        bool drew = false;

        // 行走 / 转向 / 停步步态（jyn 三套统一接入；幅度随 SpeedNorm 缩放）。
        float gBob, gRot, gSx, gSy, gLean;
        ComputeGait(ActiveView, k, out gBob, out gRot, out gSx, out gSy, out gLean);
        gBob += (float)pose.BobY * k; // 保留时间轴待机 / 进食姿态起伏。

        bool eating = state == PetState.Eat;
        long elapsed = FreezeAnim ? 0 : (StateElapsedMs < 0 ? 0 : StateElapsedMs);
        double chew = 0.0;
        if (eating)
            chew = Math.Sin(2.0 * Math.PI * (elapsed % 300L) / 300.0);

        if (atlas != null)
        {
            int cw = Math.Max(1, atlas.Width / JynAtlasCols);
            int ch = Math.Max(1, atlas.Height / JynAtlasRows);
            int idx;
            if (eating)
            {
                // 进食交替帧：300ms/拍，在图集前两帧间交替，配合点头 / 咀嚼缩放。
                int eatBeat = (int)(elapsed / 300L);
                idx = (eatBeat % 2 == 0) ? 0 : 1;
            }
            else
            {
                idx = (int)(elapsed / JynFrameMs);
                if (JynLoopTracks.Contains(track))
                {
                    idx = ((idx % JynAtlasFrames) + JynAtlasFrames) % JynAtlasFrames;
                }
                else
                {
                    idx = Math.Min(JynAtlasFrames - 1, Math.Max(0, idx));
                }
            }
            int col = idx % JynAtlasCols;
            int row = idx / JynAtlasCols;
            RectangleF src = new RectangleF(col * cw, row * ch, cw, ch);

            if (LieDown)
            {
                // 躺平压扁：保持原有非变换矩形路径，横向拉宽、纵向压扁，脚底对齐。
                RectangleF dest = new RectangleF(r.X - r.Width * 0.08f, footY - r.Height * 0.72f,
                    r.Width * 1.16f, r.Height * 0.72f);
                g.DrawImage(atlas, dest, src, GraphicsUnit.Pixel);
            }
            else
            {
                // 进食点头 / 咀嚼缩放叠加在步态之上；ActiveFlip 围绕自身中心水平镜像。
                float eatBob = (float)(chew * 1.2 * k);
                float eatSy = gSy * (float)(1.0 - 0.02 * Math.Abs(chew));
                float eatRot = gRot + (float)(chew * 1.5);
                GraphicsState st = g.Save();
                g.TranslateTransform(cx, footY + gBob + eatBob);
                g.RotateTransform(eatRot + gLean);
                g.ScaleTransform(ActiveFlip ? -gSx : gSx, eatSy);
                RectangleF dest = new RectangleF(-r.Width / 2f, -r.Height, r.Width, r.Height);
                g.DrawImage(atlas, dest, src, GraphicsUnit.Pixel);
                g.Restore(st);
            }
            drew = true;
        }

        if (!drew)
        {
            // 静态回退：front 立绘，沿用 ActiveFlip 镜像与步态偏移。
            Bitmap sprite = GetSprite(ViewFront, ActiveFlip, (int)Math.Round(r.Height));
            if (sprite != null)
            {
                GraphicsState st = g.Save();
                g.TranslateTransform(cx, footY + gBob);
                g.RotateTransform(gRot + gLean);
                g.ScaleTransform(ActiveFlip ? -gSx : gSx, gSy);
                float bw = sprite.Width, bh = sprite.Height;
                g.DrawImage(sprite, -bw / 2f, -bh, bw, bh);
                g.Restore(st);
                drew = true;
            }
        }

        // 进食反馈：小碗 + 咬合碎屑，节奏与 StateElapsedMs 对齐（碗不参与镜像变换）。
        if (eating)
            DrawEatFeedback(g, cx, footY, r, k, StateElapsedMs);

        // 2) 专注底座进度环（保留）。
        if (state == PetState.Focus && pose.Progress01 > 0.001)
        {
            RectangleF ring = new RectangleF(cx - 64f * k, footY - 15f * k, 128f * k, 26f * k);
            using (Pen back = new Pen(Color.FromArgb(70, 140, 160, 230), 4.5f * k))
                g.DrawEllipse(back, ring);
            using (Pen arc = new Pen(Color.FromArgb(235, 96, 150, 255), 4.5f * k))
            {
                arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round;
                g.DrawArc(arc, ring, -90f, (float)(360.0 * Clamp01(pose.Progress01)));
            }
        }

        // 3) 等级徽标（保留）。
        if (levelBadge > 0)
        {
            float bs = 22f * k;
            RectangleF b = new RectangleF(cx + r.Width * 0.24f - bs * 0.5f, footY - r.Height * 0.84f - bs * 0.5f, bs, bs);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(238, 64, 176, 110)))
                g.FillEllipse(bg, b);
            using (Pen edge = new Pen(Color.FromArgb(230, 255, 255, 255), 1.2f * k))
                g.DrawEllipse(edge, b);
            Font f = FontPx((int)Math.Round(11f * k));
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (SolidBrush tb = new SolidBrush(Color.White))
                g.DrawString(levelBadge.ToString(), f, tb, new RectangleF(b.X, b.Y, b.Width, b.Height - 0.5f * k), sf);
        }
    }

    // ------------------------------------------------------------------ 覆盖层绘制

    private static void DrawZzz(Graphics g, float cx, float footY, RectangleF r, float k, double alpha01, double t)
    {
        float baseX = cx + 24f * k;
        float baseY = r.Top + r.Height * 0.20f;
        for (int i = 0; i < 3; i++)
        {
            double ph = (t * 0.45 + i * 0.33) % 1.0;
            int a = (int)(210 * Clamp01(alpha01) * (1.0 - ph * 0.75));
            if (a <= 4) continue;
            float size = (9f + 4f * i) * k;
            float x = baseX + (float)(ph * 12f * k) + i * 4f * k;
            float y = baseY - (float)(ph * 22f * k) - i * 10f * k;
            Font f = FontPx((int)Math.Round(size)); // 缓存字体，不能 Dispose
            using (SolidBrush b = new SolidBrush(Color.FromArgb(a, 206, 222, 255)))
                g.DrawString("Z", f, b, x, y);
        }
    }

    private static void DrawRiceBowl(Graphics g, float cx, float footY, RectangleF r, float k, double t, float bob)
    {
        // 饭碗位于身前偏左，随咀嚼上下轻晃。
        float bw = 66f * k, bh = 30f * k;
        float bx = cx - bw * 0.42f + (float)Math.Sin(t * 2.0 * Math.PI / 1.6) * 2.2f * k;
        float by = footY - r.Height * 0.30f + bob * 0.4f;

        // 米饭堆
        RectangleF rice = new RectangleF(bx + 7f * k, by - 13f * k, bw - 14f * k, 24f * k);
        using (SolidBrush rb = new SolidBrush(Color.FromArgb(250, 250, 248, 240)))
            g.FillEllipse(rb, rice);
        using (Pen rp = new Pen(Color.FromArgb(170, 176, 190, 220), 1.2f * k))
            g.DrawEllipse(rp, rice);
        // 米粒点缀
        using (SolidBrush grain = new SolidBrush(Color.FromArgb(210, 255, 255, 255)))
        {
            g.FillEllipse(grain, bx + bw * 0.34f, by - 10f * k, 4f * k, 2.2f * k);
            g.FillEllipse(grain, bx + bw * 0.52f, by - 12f * k, 4f * k, 2.2f * k);
            g.FillEllipse(grain, bx + bw * 0.44f, by - 5f * k, 4f * k, 2.2f * k);
        }
        // 碗体（下半椭圆 + 蓝色碗沿）
        RectangleF body = new RectangleF(bx, by, bw, bh * 1.25f);
        using (SolidBrush bowl = new SolidBrush(Color.FromArgb(252, 250, 252, 255)))
            g.FillPie(bowl, Rectangle.Round(body), 0f, 180f);
        using (Pen bp = new Pen(Color.FromArgb(235, 64, 106, 196), 1.8f * k))
            g.DrawArc(bp, body, 0f, 180f);
        RectangleF rim = new RectangleF(bx - 3f * k, by - 2f * k, bw + 6f * k, 7.5f * k);
        using (GraphicsPath rp2 = RoundedPath(rim, 3.5f * k))
        using (SolidBrush rimB = new SolidBrush(Color.FromArgb(255, 62, 104, 196)))
            g.FillPath(rimB, rp2);
        // 碗身小鲸鱼点缀
        using (SolidBrush dot = new SolidBrush(Color.FromArgb(220, 80, 128, 220)))
            g.FillEllipse(dot, bx + bw * 0.44f, by + bh * 0.36f, 9f * k, 6f * k);

        // 热气
        for (int i = 0; i < 3; i++)
        {
            float sx = bx + bw * (0.30f + 0.20f * i);
            float phase = (float)((t * 0.8 + i * 0.3) % 1.0);
            int a = (int)(150 * (1.0 - phase));
            if (a <= 4) continue;
            using (Pen steam = new Pen(Color.FromArgb(a, 255, 255, 255), 2f * k))
            {
                steam.StartCap = LineCap.Round; steam.EndCap = LineCap.Round;
                float y0 = by - 18f * k - phase * 16f * k;
                g.DrawBezier(steam,
                    sx, y0,
                    sx - 5f * k, y0 - 5f * k,
                    sx + 5f * k, y0 - 9f * k,
                    sx, y0 - 14f * k);
            }
        }
    }

    /// <summary>
    /// 进食反馈：小碗 + 咬合碎屑。咀嚼节奏按 <paramref name="elapsedMs"/>（300ms/拍）推进，与帧轨状态对齐；
    /// 碗与碎屑在镜像变换之外绘制，不被水平翻转。
    /// </summary>
    private static void DrawEatFeedback(Graphics g, float cx, float footY, RectangleF r, float k, long elapsedMs)
    {
        long elapsed = elapsedMs < 0 ? 0 : elapsedMs;
        double chew = Math.Sin(2.0 * Math.PI * (elapsed % 300L) / 300.0);
        DrawRiceBowl(g, cx, footY, r, k, elapsed / 1000.0, (float)(chew * 1.5 * k));

        // 咬合碎屑：嘴角两侧交替跳出的米饭粒，半拍后回落。
        using (SolidBrush crumb = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
        {
            for (int i = 0; i < 2; i++)
            {
                double ph = ((elapsed / 300.0) + i * 0.5) % 1.0;
                if (ph > 0.55) continue;
                float side = i == 0 ? -1f : 1f;
                float px = cx + side * r.Width * (0.16f + 0.06f * (float)ph);
                float py = footY - r.Height * 0.52f - (float)Math.Sin(ph * Math.PI) * 6f * k;
                g.FillEllipse(crumb, px - 2f * k, py - 1.2f * k, 4f * k, 2.4f * k);
            }
        }
    }

    private static void DrawSparkles(Graphics g, float cx, float footY, RectangleF r, float k, double t, int count)
    {
        Color[] cols = { Color.FromArgb(240, 255, 224, 130), Color.FromArgb(235, 255, 150, 196), Color.FromArgb(240, 150, 220, 255) };
        for (int i = 0; i < count; i++)
        {
            double ph = (t * 0.55 + i * 1.0 / count) % 1.0;
            double ang = Math.PI * 2.0 * i / count + t * 0.5;
            float rad = (0.28f + 0.16f * (float)ph) * r.Width;
            float px = cx + (float)Math.Cos(ang) * rad;
            float py = footY - r.Height * (0.35f + 0.38f * (float)ph) + (float)Math.Sin(ang) * r.Height * 0.14f;
            int a = (int)(235 * Math.Sin(Math.PI * Clamp01(ph)));
            if (a <= 6) continue;
            Color c = cols[i % cols.Length];
            float rs = (5.5f + 3.5f * (float)Math.Sin(ph * Math.PI)) * k;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(a, c.R, c.G, c.B)))
                FillStar(g, b, px, py, rs, rs * 0.36f, 4, (float)(t * 90.0 + i * 30.0));
        }
    }

    private static void DrawPulseRing(Graphics g, float cx, float footY, RectangleF r, float k, double pulse)
    {
        float p = (float)Clamp01(pulse);
        int a = (int)(90 + 150 * p);
        float pad = (6f + 12f * p) * k;
        using (Pen pen = new Pen(Color.FromArgb(a, 255, 196, 120), 2.6f * k))
            g.DrawEllipse(pen, cx - r.Width * 0.46f - pad, footY - r.Height * 0.94f - pad, r.Width * 0.92f + pad * 2f, r.Height * 0.90f + pad * 2f);
    }

    private static void DrawDizzyStars(Graphics g, float cx, float footY, RectangleF r, float k, double t)
    {
        float cy = footY - r.Height * 0.95f;
        using (SolidBrush b = new SolidBrush(Color.FromArgb(245, 255, 226, 96)))
        {
            for (int i = 0; i < 3; i++)
            {
                double ang = t * 4.2 + i * Math.PI * 2.0 / 3.0;
                float px = cx + (float)Math.Cos(ang) * 28f * k;
                float py = cy + (float)Math.Sin(ang) * 8f * k;
                FillStar(g, b, px, py, 7f * k, 3f * k, 5, (float)(ang * 57.3 + 90.0));
            }
        }
    }

    private static void DrawFocusTag(Graphics g, float cx, float footY, RectangleF r, float k)
    {
        // 专注时头顶的小光点提示（进度环已在角色身后绘制）。
        using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 150, 190, 255)))
        {
            g.FillEllipse(b, cx - 3.5f * k, footY - r.Height - 4f * k, 7f * k, 7f * k);
        }
    }

    // ------------------------------------------------------------------ 轮廓 Region

    /// <summary>
    /// 按精灵 alpha 轮廓构建窗口 Region（2 逻辑 px 网格）。结果按 (skin,view,flip,w,h,cell) 缓存并返回克隆，
    /// 调用方照常 Dispose 返回的 Region。
    /// </summary>
    public static Region BuildRegion(PetLayoutRects layout, int w, int h)
    {
        if (!EnsureArt() || w <= 0 || h <= 0) return null;
        float k = K;
        int view = ActiveView; if (view < 0 || view > 2) view = ViewFront;
        bool flip = ActiveFlip;
        int cell = Math.Max(2, (int)Math.Round(2.0 * k));
        string key = SkinCode + "|" + view + "|" + (flip ? 1 : 0) + "|" + w + "|" + h + "|" + cell;

        Region cached;
        if (_regions.TryGetValue(key, out cached)) return (Region)cached.Clone();

        RectangleF r = ToRectF(layout.AvatarRect);
        Bitmap sprite = GetSprite(view, flip, (int)Math.Round(r.Height));
        Region built = new Region();
        if (sprite != null)
        {
            byte[] alpha = ReadAlpha(sprite);
            int sw = sprite.Width, sh = sprite.Height;
            var cells = new List<RectangleF>();
            int cols = (w + cell - 1) / cell;
            int rows = (h + cell - 1) / cell;
            for (int gy = 0; gy < rows; gy++)
            {
                float py = gy * cell + cell * 0.5f;
                float relY = (py - r.Y) / r.Height;
                if (relY < 0f || relY >= 1f) continue;
                int sy = (int)(relY * sh);
                if (sy < 0) sy = 0; else if (sy >= sh) sy = sh - 1;
                for (int gx = 0; gx < cols; gx++)
                {
                    float px = gx * cell + cell * 0.5f;
                    float relX = (px - r.X) / r.Width;
                    if (relX < 0f || relX >= 1f) continue;
                    int sx = (int)(relX * sw);
                    if (sx < 0) sx = 0; else if (sx >= sw) sx = sw - 1;
                    if (alpha[sy * sw + sx] > 24)
                        cells.Add(new RectangleF(gx * cell, gy * cell, cell, cell));
                }
            }
            if (cells.Count > 0)
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.FillMode = FillMode.Winding;
                    path.AddRectangles(cells.ToArray());
                    built = new Region(path);
                }
            }
            else
            {
                built = new Region(r);
            }
        }
        else
        {
            built = new Region(r);
        }

        if (_regions.Count > 24)
        {
            foreach (KeyValuePair<string, Region> kv in _regions) { try { kv.Value.Dispose(); } catch { } }
            _regions.Clear();
        }
        _regions[key] = built;
        return (Region)built.Clone();
    }

    private static byte[] ReadAlpha(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var alpha = new byte[w * h];
        try
        {
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(
                        IntPtr.Add(data.Scan0, y * data.Stride), row, 0, w * 4);
                    for (int x = 0; x < w; x++) alpha[y * w + x] = row[x * 4 + 3];
                }
            }
            finally { bmp.UnlockBits(data); }
        }
        catch { }
        return alpha;
    }

    // ------------------------------------------------------------------ 精灵缓存 / 工具

    private static Bitmap GetSprite(int view, bool flip, int height)
    {
        if (!EnsureArt() || height < 8) return null;
        if (view < 0 || view > 2) view = ViewFront;
        string key = SkinCode + "|" + view + "|" + (flip ? 1 : 0) + "|" + height;
        Bitmap cached;
        if (_scaled.TryGetValue(key, out cached)) return cached;

        Image src = _art[view];
        if (src == null) return null;
        float scale = height / (float)src.Height;
        int w = Math.Max(1, (int)Math.Round(src.Width * scale));
        int h = Math.Max(1, height);
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var attr = new ImageAttributes())
            {
                attr.SetWrapMode(WrapMode.TileFlipXY);
                if (flip)
                {
                    g.TranslateTransform(w, 0);
                    g.ScaleTransform(-1, 1);
                }
                g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, attr);
                g.ResetTransform();
            }
        }
        if (_scaled.Count > 32)
        {
            foreach (KeyValuePair<string, Bitmap> kv in _scaled) { try { kv.Value.Dispose(); } catch { } }
            _scaled.Clear();
        }
        _scaled[key] = bmp;
        return bmp;
    }

    /// <summary>释放精灵缩放缓存 / 轮廓 Region / GDI 对象缓存。</summary>
    public static void DisposeCache()
    {
        foreach (KeyValuePair<string, Bitmap> kv in _scaled) { try { kv.Value.Dispose(); } catch { } }
        _scaled.Clear();
        foreach (KeyValuePair<string, Region> kv in _regions) { try { kv.Value.Dispose(); } catch { } }
        _regions.Clear();
        foreach (KeyValuePair<string, Bitmap> kv in _atlases) { try { kv.Value.Dispose(); } catch { } }
        _atlases.Clear();
        foreach (KeyValuePair<string, Bitmap> kv in _jynAtlases) { try { kv.Value.Dispose(); } catch { } }
        _jynAtlases.Clear();
        _track = "";
        ActionTrack = "";
        ActionUntilMs = 0;
        FreezeAnim = false;
        LieDown = false;
        foreach (KeyValuePair<int, Font> kv in _fonts) { try { kv.Value.Dispose(); } catch { } }
        _fonts.Clear();
        foreach (KeyValuePair<int, SolidBrush> kv in _brushes) { try { kv.Value.Dispose(); } catch { } }
        _brushes.Clear();
        foreach (KeyValuePair<int, Pen> kv in _pens) { try { kv.Value.Dispose(); } catch { } }
        _pens.Clear();
    }

    private static SolidBrush Brush(Color c)
    {
        int key = (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
        SolidBrush b;
        if (!_brushes.TryGetValue(key, out b)) { b = new SolidBrush(c); _brushes[key] = b; }
        return b;
    }

    private static Pen Pen(Color c, float width)
    {
        int key = ((c.A << 24) | (c.R << 16) | (c.G << 8) | c.B) * 31 ^ (int)(width * 100);
        Pen p;
        if (!_pens.TryGetValue(key, out p)) { p = new Pen(c, width); _pens[key] = p; }
        return p;
    }

    private static Font FontPx(int px)
    {
        if (px < 6) px = 6;
        Font f;
        if (!_fonts.TryGetValue(px, out f))
        {
            f = new Font("Microsoft YaHei UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
            _fonts[px] = f;
        }
        return f;
    }

    private static GraphicsPath RoundedPath(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float rr = Math.Min(radius, Math.Min(r.Width, r.Height) / 2f);
        p.AddArc(r.X, r.Y, rr * 2, rr * 2, 180, 90);
        p.AddArc(r.Right - rr * 2, r.Y, rr * 2, rr * 2, 270, 90);
        p.AddArc(r.Right - rr * 2, r.Bottom - rr * 2, rr * 2, rr * 2, 0, 90);
        p.AddArc(r.X, r.Bottom - rr * 2, rr * 2, rr * 2, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static void FillStar(Graphics g, Brush b, float cx, float cy, float rOuter, float rInner, int points, float rotationDeg)
    {
        var pts = new PointF[points * 2];
        double rot = rotationDeg * Math.PI / 180.0;
        for (int i = 0; i < points * 2; i++)
        {
            double ang = rot + i * Math.PI / points - Math.PI / 2.0;
            float rr = (i % 2 == 0) ? rOuter : rInner;
            pts[i] = new PointF(cx + (float)Math.Cos(ang) * rr, cy + (float)Math.Sin(ang) * rr);
        }
        g.FillPolygon(b, pts);
    }

    private static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

    /// <summary>
    /// 统一合成行走 / 转向 / 停步步态变换（original / single / jyn / foxtail 各分支共用）。
    /// 返回值：<paramref name="bob"/> 脚底纵向偏移（负值下沉）；<paramref name="rot"/> 倾斜角（度）；
    /// <paramref name="sx"/>/<paramref name="sy"/> 横向 / 纵向压缩；<paramref name="lean"/> 前倾角（度）。
    /// 步态幅度随 <see cref="SpeedNorm"/> 缩放；行走 / 转向 / 停步权重分别来自 WalkWeight / TurnWeight / StopWeight。
    /// 仅读取静态上下文，不分配对象。
    /// </summary>
    private static void ComputeGait(int view, float k,
        out float bob, out float rot, out float sx, out float sy, out float lean)
    {
        double ww = Clamp01(WalkWeight);
        // 幅度随 SpeedNorm 缩放：未提供（<=0）时保持原版满幅度；提供后在 0.5..1.0 之间随速度变化。
        float sn = SpeedNorm > 0f ? 0.5f + 0.5f * (float)Clamp01(SpeedNorm) : 1f;
        float turn = (float)Clamp01(TurnWeight);
        float stop = (float)Clamp01(StopWeight);
        float dir = TurnDir < -1f ? -1f : TurnDir > 1f ? 1f : TurnDir;

        bob = 0f; rot = 0f; sx = 1f; sy = 1f; lean = 0f;
        bool vertical = view != ViewSide;

        if (ww > 0.01)
        {
            double phase = WalkPhase;
            float amp = vertical ? 1.6f : 2.8f;
            bob -= (float)(Math.Abs(Math.Sin(phase)) * amp * k * ww) * sn;
            if (!vertical)
            {
                rot += (float)(Math.Sin(phase) * 2.6 * ww) * sn;
            }
            else
            {
                sx *= (float)(1.0 + 0.025 * ww * Math.Sin(phase * 2.0));
            }
            // 步态交替压缩：左右脚交替支撑时身体纵向轻微收放。
            sy *= (float)(1.0 - 0.02 * ww * Math.Abs(Math.Sin(phase)));
            // 轻微前倾（行进方向），侧面视图更明显。
            lean = (vertical ? 1.6f : 3.0f) * sn * (float)ww;
        }

        // 转向过渡：向 dir 方向倾斜 + 轻微压缩，与 ActiveView 交叉淡化一起避免瞬间平移观感。
        if (turn > 0.001f)
        {
            rot += dir * turn * 3.2f;
            sy *= 1f - 0.03f * turn;
            sx *= 1f + 0.02f * turn;
        }

        // 停步 settle：轻微下蹲 + 惯性晃动；停步后 StopWeight 由 PetWindow 衰减。
        if (stop > 0.001f)
        {
            bob -= stop * 1.6f * k;
            sy *= 1f - 0.05f * stop;
            sx *= 1f + 0.04f * stop;
            rot += stop * 1.1f * (float)Math.Sin(ClockMs / 280.0);
        }
    }

    private static RectangleF ToRectF(PetRect r) { return new RectangleF(r.X, r.Y, r.W, r.H); }
}