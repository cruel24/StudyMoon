using System;

/// <summary>屏幕矩形（纯值类型，不依赖 System.Drawing）。</summary>
public struct PetScreenBox
{
    /// <summary>左上角 X。</summary>
    public int X;
    /// <summary>左上角 Y。</summary>
    public int Y;
    /// <summary>宽度。</summary>
    public int W;
    /// <summary>高度。</summary>
    public int H;

    /// <summary>构造矩形。</summary>
    public PetScreenBox(int x, int y, int w, int h)
    {
        X = x; Y = y; W = w; H = h;
    }
}

/// <summary>前台窗口信息（由宿主探测层注入）。</summary>
public sealed class PetForegroundInfo
{
    /// <summary>窗口类名。</summary>
    public string ClassName;
    /// <summary>进程名。</summary>
    public string ProcessName;
    /// <summary>进程 PID。</summary>
    public int ProcessId;
    /// <summary>宿主侧已判全屏（可选提示，最终以矩形覆盖度为准）。</summary>
    public bool IsFullscreen;
    /// <summary>窗口矩形。</summary>
    public PetScreenBox Rect;
}

/// <summary>全屏自动隐藏纯逻辑：白名单/自身 PID/多屏覆盖度判定。</summary>
public static class PetAutoHide
{
    private const double CoverageThreshold = 0.95;

    private static readonly string[] WhitelistClasses =
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "ShellExperienceHost", "NotifyIconOverflowWindow"
    };

    /// <summary>是否应自动隐藏桌宠。</summary>
    public static bool ShouldHide(PetForegroundInfo fg, PetScreenBox[] screens, bool enabled, int selfPid)
    {
        if (!enabled) return false;
        if (fg == null) return false;
        if (fg.ProcessId == selfPid) return false;
        if (IsWhitelist(fg.ClassName)) return false;

        PetScreenBox screen = LocateScreen(fg.Rect, screens);
        if (screen.W <= 0 || screen.H <= 0) return false;

        double coverW = (double)IntersectW(fg.Rect, screen) / screen.W;
        double coverH = (double)IntersectH(fg.Rect, screen) / screen.H;
        return coverW >= CoverageThreshold && coverH >= CoverageThreshold;
    }

    /// <summary>隐藏原因；非全屏返回空串。</summary>
    public static string PickReason(PetForegroundInfo fg, PetScreenBox[] screens, bool enabled, int selfPid)
    {
        return ShouldHide(fg, screens, enabled, selfPid) ? "fullscreen" : "";
    }

    private static bool IsWhitelist(string className)
    {
        if (string.IsNullOrEmpty(className)) return false;
        foreach (string w in WhitelistClasses)
        {
            if (string.Equals(className, w, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static PetScreenBox LocateScreen(PetScreenBox rect, PetScreenBox[] screens)
    {
        if (screens == null || screens.Length == 0) return new PetScreenBox();
        int cx = rect.X + rect.W / 2;
        int cy = rect.Y + rect.H / 2;
        foreach (PetScreenBox s in screens)
        {
            if (cx >= s.X && cx <= s.X + s.W && cy >= s.Y && cy <= s.Y + s.H) return s;
        }
        // 中心不在任何屏内：取交集面积最大的屏。
        PetScreenBox best = screens[0];
        long bestArea = 0;
        foreach (PetScreenBox s in screens)
        {
            long area = (long)IntersectW(rect, s) * IntersectH(rect, s);
            if (area > bestArea) { bestArea = area; best = s; }
        }
        return best;
    }

    private static int IntersectW(PetScreenBox a, PetScreenBox b)
    {
        int left = Math.Max(a.X, b.X);
        int right = Math.Min(a.X + a.W, b.X + b.W);
        return right > left ? right - left : 0;
    }

    private static int IntersectH(PetScreenBox a, PetScreenBox b)
    {
        int top = Math.Max(a.Y, b.Y);
        int bottom = Math.Min(a.Y + a.H, b.Y + b.H);
        return bottom > top ? bottom - top : 0;
    }
}

/// <summary>久坐提醒纯逻辑：连续学习超阈值且距上次提醒超过冷却。</summary>
public static class PetSit
{
    /// <summary>默认连续学习阈值 50 分钟。</summary>
    public const long DefaultThresholdMs = 50L * 60 * 1000;
    /// <summary>默认两次提醒间隔 10 分钟。</summary>
    public const long DefaultCooldownMs = 10L * 60 * 1000;

    /// <summary>是否应提醒起身活动。</summary>
    public static bool ShouldRemind(long continuousMs, long thresholdMs, long lastRemindAt, long now, long cooldownMs)
    {
        if (continuousMs < thresholdMs) return false;
        if (cooldownMs > 0 && now - lastRemindAt < cooldownMs) return false;
        return true;
    }
}
