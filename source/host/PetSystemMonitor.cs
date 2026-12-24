// ============================================================================
// StudyMoon V11.8.0「鲸鱼娘」· PetSystemMonitor.cs
// 移植上游 dafeiyu-pet 的 check_system_status：CPU / 内存 / NVIDIA GPU 温度巡检。
// 全局命名空间，C# 7.0，net48 BCL；不使用 Math.Clamp / System.Text.Json / 外部 NuGet。
// 不引入 System.Management；所有内部异常吞掉，绝不抛给调用方。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// 后台线程可反复调用的系统状态巡检器。
/// 检测间隔 10 秒；每类提醒带 5 分钟冷却；优先级 CPU → 内存 → GPU，每次最多返回一条台词。
/// </summary>
public class PetSystemMonitor
{
    // ---- 阈值 / 间隔常量 ----
    private const double CpuThreshold = 90.0;
    private const double MemThreshold = 95.0;
    private const double GpuThreshold = 80.0;
    private const double ThrottleSeconds = 10.0;
    private const double CooldownSeconds = 300.0;
    private const double GpuCacheSeconds = 30.0;
    private const int GpuWaitExitMs = 1500;

    private const string CatCpu = "cpu";
    private const string CatMem = "mem";
    private const string CatGpu = "gpu";

    private readonly object lockObj = new object();

    // 节流 / 冷却
    private DateTime lastCheckUtc = DateTime.MinValue;
    private readonly Dictionary<string, DateTime> lastAlertUtc =
        new Dictionary<string, DateTime>(StringComparer.Ordinal);

    // CPU 两次采样
    private bool cpuBaselineValid;
    private ulong prevIdle;
    private ulong prevKernel;
    private ulong prevUser;

    // GPU 温度缓存
    private double cachedGpuTemp = double.NaN;
    private DateTime gpuCacheUtc = DateTime.MinValue;

    /// <summary>构造巡检器。</summary>
    public PetSystemMonitor() { }

    /// <summary>
    /// 巡检一次，返回待播报台词；没有需要提醒的情况返回 null。
    /// 线程安全（lock），可被后台线程反复调用；内部 10 秒节流。
    /// </summary>
    public string Check()
    {
        lock (lockObj)
        {
            try
            {
                DateTime now = DateTime.UtcNow;

                // 第一次调用：只采集 CPU 基线，不参与告警（增量需两次采样）。
                if (!cpuBaselineValid)
                {
                    SampleCpuBaseline();
                    lastCheckUtc = now;
                    return null;
                }

                // 10 秒节流：间隔内直接静默。
                if ((now - lastCheckUtc).TotalSeconds < ThrottleSeconds) return null;
                lastCheckUtc = now;

                double cpu = SampleCpuPercent();
                double mem = SampleMemoryPercent();
                double gpu = GetGpuTempCached(now);

                // 优先级：CPU → 内存 → GPU，每次最多返回一条。
                if (cpu > CpuThreshold && CooldownOk(CatCpu, now))
                {
                    lastAlertUtc[CatCpu] = now;
                    return "CPU跑满了，再这样下去我就卡死了";
                }
                if (mem > MemThreshold && CooldownOk(CatMem, now))
                {
                    lastAlertUtc[CatMem] = now;
                    return "内存爆了，快关掉几个没用的东西吧，注意，别把我关了";
                }
                if (!double.IsNaN(gpu) && gpu > GpuThreshold && CooldownOk(CatGpu, now))
                {
                    lastAlertUtc[CatGpu] = now;
                    return "我感觉我的鱼鳍快熟了";
                }
                return null;
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>清除所有类别提醒冷却，并重置 CPU 采样基线。</summary>
    public void ResetCooldown()
    {
        lock (lockObj)
        {
            lastAlertUtc.Clear();
            lastCheckUtc = DateTime.MinValue;
            cpuBaselineValid = false;
        }
    }

    // ---------------- 内部实现 ----------------

    private bool CooldownOk(string cat, DateTime now)
    {
        DateTime last;
        if (!lastAlertUtc.TryGetValue(cat, out last)) return true;
        return (now - last).TotalSeconds >= CooldownSeconds;
    }

    private void SampleCpuBaseline()
    {
        ulong idle, kernel, user;
        if (ReadSystemTimes(out idle, out kernel, out user))
        {
            prevIdle = idle;
            prevKernel = kernel;
            prevUser = user;
            cpuBaselineValid = true;
        }
    }

    private double SampleCpuPercent()
    {
        ulong idle, kernel, user;
        if (!ReadSystemTimes(out idle, out kernel, out user)) return 0.0;

        ulong idleDelta = idle - prevIdle;
        ulong totalDelta = (kernel + user) - (prevKernel + prevUser);
        prevIdle = idle;
        prevKernel = kernel;
        prevUser = user;

        if (totalDelta == 0) return 0.0;
        double usage = 100.0 * (1.0 - (double)idleDelta / (double)totalDelta);
        if (usage < 0.0) usage = 0.0;
        if (usage > 100.0) usage = 100.0;
        return usage;
    }

    private double SampleMemoryPercent()
    {
        MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
        mem.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
        if (!GlobalMemoryStatusEx(ref mem)) return 0.0;
        if (mem.dwMemoryLoad > 0) return mem.dwMemoryLoad;
        if (mem.ullTotalPhys == 0) return 0.0;
        double used = 1.0 - (double)mem.ullAvailPhys / (double)mem.ullTotalPhys;
        return used * 100.0;
    }

    private double GetGpuTempCached(DateTime now)
    {
        if ((now - gpuCacheUtc).TotalSeconds < GpuCacheSeconds) return cachedGpuTemp;
        cachedGpuTemp = QueryGpuTemp();
        gpuCacheUtc = now;
        return cachedGpuTemp;
    }

    private double QueryGpuTemp()
    {
        try
        {
            string smi = FindNvidiaSmi();
            if (smi.Length == 0) return double.NaN;

            ProcessStartInfo psi = new ProcessStartInfo(
                smi,
                "--query-gpu=temperature.gpu --format=csv,noheader,nounits");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;

            using (Process p = Process.Start(psi))
            {
                if (p == null) return double.NaN;

                double result = double.NaN;
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    string t = line.Trim();
                    double v;
                    if (double.IsNaN(result) &&
                        double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                    {
                        result = v;
                    }
                }
                try { p.StandardError.ReadToEnd(); } catch { }
                try
                {
                    if (!p.WaitForExit(GpuWaitExitMs))
                    {
                        try { p.Kill(); } catch { }
                    }
                }
                catch { }
                return result;
            }
        }
        catch
        {
            return double.NaN;
        }
    }

    private static string FindNvidiaSmi()
    {
        try
        {
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string raw in path.Split(';'))
            {
                string dir = raw.Trim().Trim('"');
                if (dir.Length == 0) continue;
                try
                {
                    string cand = Path.Combine(dir, "nvidia-smi.exe");
                    if (File.Exists(cand)) return cand;
                }
                catch { }
            }
            string sys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe");
            if (File.Exists(sys)) return sys;
            string wow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "nvidia-smi.exe");
            if (File.Exists(wow)) return wow;
        }
        catch { }
        return "";
    }

    // ---------------- Win32 P/Invoke ----------------

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    private static bool ReadSystemTimes(out ulong idle, out ulong kernel, out ulong user)
    {
        idle = 0;
        kernel = 0;
        user = 0;
        FILETIME fIdle, fKernel, fUser;
        if (!GetSystemTimes(out fIdle, out fKernel, out fUser)) return false;
        idle = ToUlong(fIdle);
        kernel = ToUlong(fKernel);
        user = ToUlong(fUser);
        return true;
    }

    private static ulong ToUlong(FILETIME f)
    {
        return ((ulong)f.dwHighDateTime << 32) | (ulong)f.dwLowDateTime;
    }
}
