using System;
using System.Collections.Generic;

// ============================================================================
// Wave 2a · w2-pet-core · PetPhysics.cs
// 纯逻辑物理：速度采样环、甩飞积分（阻尼/重力/反弹/摩擦/停止）、多屏负坐标夹紧、贴边磁吸。
// 屏幕工作区以 PetRect[] 注入，不调用 Screen.AllScreens；不引 WinForms / System.Drawing。
// ============================================================================

/// <summary>速度样本（最近 5 个 / 80ms 窗口）。</summary>
internal struct PetSample
{
    public double X;
    public double Y;
    public long T;
}

/// <summary>松手速度采样器：追加样本、按窗口剔除、输出 px/s 速度。</summary>
public sealed class PetVelocityTracker
{
    private const int MaxSamples = 5;
    private const int WindowMs = 80;
    private readonly List<PetSample> _samples = new List<PetSample>();

    /// <summary>追加一个位置样本。</summary>
    public void Add(double x, double y, long tMs)
    {
        for (int i = _samples.Count - 1; i >= 0; i--)
        {
            if (tMs - _samples[i].T > WindowMs) _samples.RemoveAt(i);
        }
        _samples.Add(new PetSample { X = x, Y = y, T = tMs });
        while (_samples.Count > MaxSamples) _samples.RemoveAt(0);
    }

    /// <summary>清空样本环。</summary>
    public void Clear() { _samples.Clear(); }

    /// <summary>当前样本数。</summary>
    public int Count { get { return _samples.Count; } }

    /// <summary>
    /// 估算松手速度（px/s）。末两点位移 / 时间差；窗口内不足两点或 dt≤0 返回 0。
    /// </summary>
    public void VelocityPxPerSec(out double vx, out double vy)
    {
        vx = 0; vy = 0;
        if (_samples.Count < 2) return;
        PetSample a = _samples[_samples.Count - 2];
        PetSample b = _samples[_samples.Count - 1];
        double dt = (b.T - a.T) / 1000.0;
        if (dt <= 0) return;
        vx = (b.X - a.X) / dt;
        vy = (b.Y - a.Y) / dt;
    }
}

/// <summary>甩飞状态（位置 + 速度）。</summary>
public sealed class PetFlingState
{
    /// <summary>位置 X。</summary>
    public double X;
    /// <summary>位置 Y。</summary>
    public double Y;
    /// <summary>水平速度 px/s。</summary>
    public double Vx;
    /// <summary>竖直速度 px/s。</summary>
    public double Vy;
    /// <summary>窗体宽（碰撞用）。</summary>
    public int W = 40;
    /// <summary>窗体高（碰撞用）。</summary>
    public int H = 40;
}

/// <summary>物理静态工具：甩飞判定 / 固定步积分 / 夹紧 / 磁吸。</summary>
public static class PetPhysics
{
    /// <summary>甩飞速度阈值 px/s。</summary>
    public const double FlingThreshold = 900;
    /// <summary>每 60Hz 步速度阻尼。</summary>
    public const double Damping = 0.985;
    /// <summary>重力加速度 px/s²。</summary>
    public const double Gravity = 1600.0;
    /// <summary>撞边恢复系数。</summary>
    public const double BounceE = 0.55;
    /// <summary>落地水平摩擦。</summary>
    public const double GroundFriction = 0.92;
    /// <summary>停止阈值 px/s。</summary>
    public const double StopSpeed = 30.0;
    /// <summary>贴边磁吸触发距离 px。</summary>
    public const double MagnetEdgePx = 24.0;

    /// <summary>速度是否达到甩飞阈值（≥900 逻辑 px/s）。</summary>
    public static bool ShouldFling(double vx, double vy)
    {
        return ShouldFling(vx, vy, 1.0);
    }

    /// <summary>速度是否达到甩飞阈值；k = DeviceDpi / 96 缩放阈值，保持不同缩放下手感一致。</summary>
    public static bool ShouldFling(double vx, double vy, double k)
    {
        double kk = k <= 0 ? 1.0 : k;
        return Math.Sqrt(vx * vx + vy * vy) >= FlingThreshold * kk;
    }

    /// <summary>
    /// 固定步积分（60Hz 语义，dtMs≈16.7）。撞工作区边界法向反弹 e=0.55；
    /// 落地后水平摩擦；速度低于停止阈值置 landed。bounced 标记本步是否撞边。
    /// </summary>
    public static void Step(ref PetFlingState s, int dtMs, PetRect[] screens, out bool bounced, out bool landed)
    {
        Step(ref s, dtMs, screens, out bounced, out landed, 1.0);
    }

    /// <summary>固定步积分；k = DeviceDpi / 96 缩放重力与停止阈值（速度本身已是物理 px/s）。</summary>
    public static void Step(ref PetFlingState s, int dtMs, PetRect[] screens, out bool bounced, out bool landed, double k)
    {
        double kk = k <= 0 ? 1.0 : k;
        bounced = false;
        landed = false;
        if (s == null) { landed = true; return; }

        double dt = dtMs <= 0 ? 1.0 / 60.0 : dtMs / 1000.0;
        double frameScale = dt / (1.0 / 60.0);
        double damp = Math.Pow(Damping, frameScale);

        s.Vx *= damp;
        s.Vy = s.Vy * damp + Gravity * kk * dt;
        s.X += s.Vx * dt;
        s.Y += s.Vy * dt;

        PetRect wa = PetGeometry.NearestScreen((int)s.X, (int)s.Y, screens);
        bool grounded = false;

        if (!wa.IsEmpty)
        {
            if (s.X < wa.X) { s.X = wa.X; s.Vx = -s.Vx * BounceE; bounced = true; }
            else if (s.X + s.W > wa.Right) { s.X = wa.Right - s.W; s.Vx = -s.Vx * BounceE; bounced = true; }

            if (s.Y < wa.Y) { s.Y = wa.Y; s.Vy = -s.Vy * BounceE; bounced = true; }
            else if (s.Y + s.H > wa.Bottom)
            {
                s.Y = wa.Bottom - s.H;
                s.Vy = -s.Vy * BounceE;
                bounced = true;
                grounded = true;
            }

            if (grounded)
            {
                s.Vx *= GroundFriction;
                s.Vy *= GroundFriction;
            }
        }

        double speed = Math.Sqrt(s.Vx * s.Vx + s.Vy * s.Vy);
        if (speed < StopSpeed * kk)
        {
            s.Vx = 0; s.Vy = 0;
            landed = true;
        }
    }

    /// <summary>
    /// 把窗体矩形夹紧到最近屏工作区内（支持负坐标副屏）。x/y 原地更新。
    /// </summary>
    public static void ClampToScreens(ref double x, ref double y, int w, int h, PetRect[] screens)
    {
        PetRect wa = PetGeometry.NearestScreen((int)x, (int)y, screens);
        if (wa.IsEmpty) return;
        int cw = Math.Min(w, wa.W);
        int ch = Math.Min(h, wa.H);
        x = Math.Max(wa.X, Math.Min(x, wa.Right - cw));
        y = Math.Max(wa.Y, Math.Min(y, wa.Bottom - ch));
    }

    /// <summary>
    /// 贴边磁吸：距左右边缘阈值内 → 吸附到屏边距 24px；x/y 原地更新。返回是否触发。
    /// </summary>
    public static bool SnapIfNearEdge(ref double x, ref double y, int w, int h, PetRect[] screens, int thresholdPx)
    {
        return SnapIfNearEdge(ref x, ref y, w, h, screens, thresholdPx, 1.0);
    }

    /// <summary>贴边磁吸；k = DeviceDpi / 96 缩放屏边距。</summary>
    public static bool SnapIfNearEdge(ref double x, ref double y, int w, int h, PetRect[] screens, int thresholdPx, double k)
    {
        if (screens == null || screens.Length == 0) return false;
        PetRect wa = PetGeometry.NearestScreen((int)x, (int)y, screens);
        if (wa.IsEmpty) return false;
        double kk = k <= 0 ? 1.0 : k;
        double magnet = MagnetEdgePx * kk;
        int thr = thresholdPx <= 0 ? (int)magnet : thresholdPx;

        double leftGap = x - wa.X;
        double rightGap = wa.Right - (x + w);
        if (leftGap >= 0 && leftGap <= thr) { x = wa.X + magnet; return true; }
        if (rightGap >= 0 && rightGap <= thr) { x = wa.Right - magnet - w; return true; }
        return false;
    }
}
