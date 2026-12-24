using System;

// ============================================================================
// Wave 2a · w2-pet-core · PetTimeline.cs
// 确定性时间轴：状态 → 一帧姿态纯函数；动画降级静态；帧率分档时钟。
// 纯逻辑：不引 WinForms / System.Drawing；同输入同输出，无 DateTime.Now / 全局静态 RNG。
// ============================================================================

/// <summary>一帧姿态（逻辑像素 / 0..1 系数），由渲染层乘 Scale 与 DPI。</summary>
public struct PetPose
{
    /// <summary>呼吸幅度系数（0..1）。</summary>
    public double Breath;
    /// <summary>竖直浮动 px（负 = 向上蹦跳）。</summary>
    public double BobY;
    /// <summary>脉冲强度（remind/celebrate，0..1）。</summary>
    public double Pulse;
    /// <summary>眨眼：0=睁眼 1=闭眼。</summary>
    public double Blink;
    /// <summary>视线水平偏移 px。</summary>
    public double EyeDx;
    /// <summary>拖拽晃腿摆幅（0..1）。</summary>
    public double LegSwing;
    /// <summary>身体倾斜弧度。</summary>
    public double Rotation;
    /// <summary>睡眠 Zzz 透明度（0..1）。</summary>
    public double Zzz;
    /// <summary>专注/进度环 0..1。</summary>
    public double Progress01;
    /// <summary>同状态内变体编号（0 起）。</summary>
    public int Variant;
    /// <summary>叠加层 key："" / zzz / carry / talk / eat / dizzy / celebrate / focus。</summary>
    public string Overlay;
}

/// <summary>时间轴纯函数：状态 + 时间 + 相位种子 → 姿态。</summary>
public static class PetTimeline
{
    private const double TwoPi = Math.PI * 2;

    /// <summary>按枚举态解析姿态（progress01 由专注 provider 喂入，缺省 0）。</summary>
    public static PetPose Resolve(PetState state, long tMs, double phaseSeed, bool animations, double progress01)
    {
        var pose = new PetPose { Variant = 0, Overlay = "", Progress01 = Clamp01(progress01) };
        if (!animations)
        {
            // 降级：除进度环外全部静态。
            pose.Progress01 = Clamp01(progress01);
            return pose;
        }

        double t = tMs < 0 ? 0 : tMs;
        double seed = phaseSeed;

        switch (state)
        {
            case PetState.Idle:
                pose.Breath = 0.018 * (0.5 + 0.5 * Math.Sin(TwoPi * t / 4000.0 + seed));
                pose.BobY = 2.2 * Math.Sin(TwoPi * t / 4000.0 + seed);
                pose.Blink = BlinkCycle((long)t, 3800);
                pose.EyeDx = 2.0 * Math.Sin(TwoPi * t / 6000.0 + seed);
                break;

            case PetState.Hover:
                pose.Breath = 0.035;
                pose.Pulse = 0.3 + 0.2 * Math.Sin(TwoPi * t / 2000.0 + seed);
                pose.BobY = 2.2 * Math.Sin(TwoPi * t / 2000.0 + seed);
                pose.EyeDx = 1.5 * Math.Sin(TwoPi * t / 1500.0 + seed);
                break;

            case PetState.Drag:
                pose.LegSwing = 0.6 * Math.Sin(TwoPi * t / 1200.0 + seed);
                pose.Rotation = 0.1 * Math.Sin(TwoPi * t / 1200.0 + seed);
                pose.Breath = 0.01;
                pose.Overlay = "carry";
                break;

            case PetState.Fling:
                pose.Rotation = 0.35 * Math.Sin(TwoPi * t / 500.0 + seed);
                pose.LegSwing = 0.3 * Math.Sin(TwoPi * t / 300.0 + seed);
                break;

            case PetState.Happy:
                pose.BobY = -Math.Abs(Math.Sin(TwoPi * t / 500.0)) * 5.0;
                pose.Pulse = 0.4;
                pose.Breath = 0.03;
                break;

            case PetState.Talk:
                pose.Breath = 0.02;
                pose.EyeDx = 1.0 * Math.Sin(TwoPi * t / 1800.0 + seed);
                pose.Overlay = "talk";
                break;

            case PetState.Eat:
                pose.Breath = 0.02 + 0.015 * Math.Sin(TwoPi * t / 300.0);
                pose.BobY = 0.6 * Math.Sin(TwoPi * t / 300.0);
                pose.Overlay = "eat";
                break;

            case PetState.Sleep:
                pose.Breath = 0.009;
                pose.BobY = 1.0;
                pose.Zzz = 0.5 + 0.5 * Math.Sin(TwoPi * t / 3000.0 + seed);
                pose.Blink = 1.0;
                pose.Overlay = "zzz";
                break;

            case PetState.Wake:
                pose.Blink = 1.0 - Math.Min(1.0, t / 900.0);
                pose.EyeDx = 0.8 * Math.Sin(TwoPi * t / 700.0 + seed);
                break;

            case PetState.Focus:
                pose.Breath = 0.012;
                pose.BobY = 0;
                pose.Progress01 = Clamp01(progress01);
                pose.Overlay = "focus";
                break;

            case PetState.Remind:
                pose.Pulse = 0.5 + 0.5 * Math.Sin(TwoPi * t / 1250.0);
                pose.BobY = -Math.Abs(Math.Sin(TwoPi * t / 1250.0)) * 2.5;
                break;

            case PetState.Work:
            case PetState.Think:
            case PetState.Organize:
                pose.Breath = 0.015;
                pose.EyeDx = 1.5 * Math.Sin(TwoPi * t / 2400.0 + seed);
                pose.BobY = 0.8 * Math.Sin(TwoPi * t / 3000.0 + seed);
                break;

            case PetState.Stretch:
                pose.Breath = 0.02;
                pose.BobY = 1.5 * Math.Sin(TwoPi * t / 2000.0 + seed);
                break;

            case PetState.Dizzy:
                pose.Rotation = 0.25 * Math.Sin(TwoPi * t / 400.0);
                pose.Overlay = "dizzy";
                break;

            case PetState.Celebrate:
                pose.BobY = -Math.Abs(Math.Sin(TwoPi * t / 450.0)) * 6.0;
                pose.Pulse = 0.5;
                pose.Overlay = "celebrate";
                break;
        }

        pose.Breath = Clamp01(pose.Breath);
        pose.Pulse = Clamp01(pose.Pulse);
        pose.Blink = Clamp01(pose.Blink);
        pose.Zzz = Clamp01(pose.Zzz);
        pose.LegSwing = Clamp01(Math.Abs(pose.LegSwing));
        return pose;
    }

    /// <summary>按枚举态解析姿态（进度环 0）。</summary>
    public static PetPose Resolve(PetState state, long tMs, double phaseSeed, bool animations)
    {
        return Resolve(state, tMs, phaseSeed, animations, 0.0);
    }

    /// <summary>字符串态重载（未知 → Idle）。</summary>
    public static PetPose Resolve(string state, long tMs, double phaseSeed, bool animations, double progress01)
    {
        PetState s;
        PetMachine.TryNormalize(state, out s);
        return Resolve(s, tMs, phaseSeed, animations, progress01);
    }

    /// <summary>字符串态重载（进度环 0）。</summary>
    public static PetPose Resolve(string state, long tMs, double phaseSeed, bool animations)
    {
        return Resolve(state, tMs, phaseSeed, animations, 0.0);
    }

    private static double BlinkCycle(long tMs, int cycleMs)
    {
        double phase = (tMs % cycleMs) / (double)cycleMs;
        // 周期末段闭合眼睑，前半段缓开。
        if (phase >= 0.86) return 1.0;
        if (phase >= 0.80) return (phase - 0.80) / 0.06;
        return 0.0;
    }

    private static double Clamp01(double v)
    {
        return v < 0 ? 0 : v > 1 ? 1 : v;
    }
}

/// <summary>帧率分档：按可见性/交互态/省电/动画开关决定 timer 间隔 ms。</summary>
public static class PetFrameClock
{
    private const int IntervalHidden = 0;       // 隐藏 → 停表
    private const int IntervalInteractive = 33; // 交互态 ≈30Hz
    private const int IntervalFocus = 100;      // 专注态 10Hz
    private const int IntervalIdle = 50;         // 常态 20Hz
    private const int IntervalPowerSave = 200;  // 省电/睡眠 5Hz
    private const int IntervalNoAnimation = 500; // 动画关闭 2Hz

    /// <summary>
    /// 解析帧间隔。返回恒定有意义值：≥16ms，隐藏返回 0（停表）。
    /// </summary>
    /// <param name="powerSave">auto / on / off。</param>
    /// <param name="onBattery">是否电池供电。</param>
    /// <param name="visible">窗体是否可见。</param>
    /// <param name="userIdle">用户是否空闲超过 60s。</param>
    /// <param name="state">当前状态。</param>
    /// <param name="animations">动画开关（pet 级）。</param>
    public static int Resolve(string powerSave, bool onBattery, bool visible, bool userIdle,
        PetState state, bool animations)
    {
        if (!visible) return IntervalHidden;
        if (!animations) return IntervalNoAnimation;

        switch (state)
        {
            case PetState.Drag:
            case PetState.Fling:
            case PetState.Happy:
            case PetState.Eat:
            case PetState.Celebrate:
            case PetState.Wake:
                return IntervalInteractive;
            case PetState.Focus:
                return IntervalFocus;
            case PetState.Sleep:
                return IntervalPowerSave;
        }

        bool save = string.Equals(powerSave, "on", StringComparison.OrdinalIgnoreCase) ||
                    (string.Equals(powerSave, "auto", StringComparison.OrdinalIgnoreCase) && (onBattery || userIdle));
        return save ? IntervalPowerSave : IntervalIdle;
    }
}
