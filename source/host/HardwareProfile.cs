using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// 本机硬件探测与专项优化参数：Intel 12/13/14 代混合架构（P/E 核）与 NVIDIA RTX 50 系（CUDA 12.8）。
/// 探测结果通过环境变量传给安装器与外部识别服务，并缓存，避免重复调用系统 API。
/// </summary>
static class HardwareProfile
{
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetLogicalProcessorInformationEx(int relationshipType, byte[] buffer, ref uint returnedLength);
    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")]
    static extern bool SetPriorityClass(IntPtr hProcess, uint dwPriorityClass);

    static readonly object Sync = new object();
    static Dictionary<string, string> envCache;
    static string summaryCache = "";

    // 与 StudyMoon 服务约定的环境变量集合（首次调用时探测一次）
    public static Dictionary<string, string> Env()
    {
        lock (Sync)
        {
            if (envCache == null) envCache = BuildEnv(out summaryCache);
            return new Dictionary<string, string>(envCache);
        }
    }

    public static string Describe()
    {
        lock (Sync)
        {
            if (envCache == null) envCache = BuildEnv(out summaryCache);
            return summaryCache;
        }
    }

    public static void ApplyTo(ProcessStartInfo psi)
    {
        Dictionary<string, string> env = Env();
        foreach (KeyValuePair<string, string> kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;
    }

    public static void BoostCurrentProcess()
    {
        try { SetPriorityClass(GetCurrentProcess(), 0x00008000); } catch { } // ABOVE_NORMAL_PRIORITY_CLASS
    }

    static int PopCount(ulong v)
    {
        int c = 0;
        while (v != 0) { v &= (v - 1); c++; }
        return c;
    }

    static string RegCpuName()
    {
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            {
                if (k != null)
                {
                    string s = Convert.ToString(k.GetValue("ProcessorNameString"), CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(s)) return s.Trim();
                }
            }
        }
        catch { }
        return "";
    }

    static string FindOnPath(string fileName)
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
                    string cand = Path.Combine(dir, fileName);
                    if (File.Exists(cand)) return cand;
                }
                catch { }
            }
        }
        catch { }
        return "";
    }

    static string RunSmi(string exe, out string stderr)
    {
        stderr = "";
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, "--query-gpu=name,compute_cap,driver_version,memory.total --format=csv,noheader,nounits");
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                StringBuilder sb = new StringBuilder();
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null) sb.AppendLine(line);
                stderr = p.StandardError.ReadToEnd();
                if (!p.WaitForExit(3000)) { try { p.Kill(); } catch { } return ""; }
                return sb.ToString();
            }
        }
        catch (Exception ex)
        {
            stderr = ex.Message;
            return "";
        }
    }

    static Dictionary<string, string> BuildEnv(out string summary)
    {
        Dictionary<string, string> env = new Dictionary<string, string>();
        int logical = Environment.ProcessorCount;
        int pCores = 0, eCores = 0, pThreads = 0, eThreads = 0, totalThreads = 0;
        ulong pMask = 0; bool affinitySafe = false;

        // 1) Intel 混合架构：GetLogicalProcessorInformationEx(RelationProcessorCore) 读取每个物理核的 EfficiencyClass
        //    最大值是性能核（P-core），其余为能效核（E-core）；只让计算线程占用 P-core 物理核数，避免 24 线程互相抢跑。
        try
        {
            uint len = 0;
            GetLogicalProcessorInformationEx(0, null, ref len);
            if (len > 0)
            {
                byte[] buf = new byte[len];
                if (GetLogicalProcessorInformationEx(0, buf, ref len))
                {
                    List<int[]> cores = new List<int[]>();
                    List<ulong> masks = new List<ulong>();
                    int off = 0;
                    while (off + 48 <= buf.Length)
                    {
                        int rel = BitConverter.ToInt32(buf, off);
                        int size = BitConverter.ToInt32(buf, off + 4);
                        if (rel != 0 || size < 48 || off + size > buf.Length) break;
                        byte eff = buf[off + 9];
                        int gc = BitConverter.ToUInt16(buf, off + 30);
                        ulong mask = BitConverter.ToUInt64(buf, off + 32);
                        int threads = PopCount(mask);
                        if (threads < 1) threads = 1;
                        if (gc != 1) mask = 0; // 超过 64 逻辑处理器时不设置亲和性，交给系统调度
                        cores.Add(new int[] { (int)eff, threads });
                        masks.Add(mask);
                        off += size;
                    }
                    if (cores.Count > 0)
                    {
                        int maxEff = 0;
                        foreach (int[] c in cores) if (c[0] > maxEff) maxEff = c[0];
                        for (int ci = 0; ci < cores.Count; ci++)
                        {
                            int[] c = cores[ci];
                            totalThreads += c[1];
                            if (c[0] == maxEff) { pCores++; pThreads += c[1]; pMask |= masks[ci]; }
                            else { eCores++; eThreads += c[1]; }
                        }
                        affinitySafe = pMask != 0 && totalThreads <= 64 && PopCount(pMask) == pThreads;
                    }
                }
            }
        }
        catch { }
        if (pCores <= 0)
        {
            pCores = logical < 1 ? 1 : logical;
            totalThreads = logical;
            pThreads = logical;
        }
        if (logical < totalThreads) logical = totalThreads;
        int cpuThreads = pCores;
        if (logical >= 12 && pCores > 8) cpuThreads = 8; // 计算线程最多 8 个，减少后台整理时发热降频
        int userThreads;
        if (int.TryParse(Environment.GetEnvironmentVariable("SM_CPU_THREADS") ?? "", out userThreads) && userThreads > 0)
            cpuThreads = Math.Min(userThreads, logical);
        string cpuName = RegCpuName();
        env["SM_CPU_THREADS"] = cpuThreads.ToString(CultureInfo.InvariantCulture);
        env["SM_CPU_P_CORES"] = pCores.ToString(CultureInfo.InvariantCulture);
        env["SM_CPU_E_CORES"] = eCores.ToString(CultureInfo.InvariantCulture);
        env["SM_CPU_P_THREADS"] = pThreads.ToString(CultureInfo.InvariantCulture);
        env["SM_CPU_E_THREADS"] = eThreads.ToString(CultureInfo.InvariantCulture);
        env["SM_CPU_LOGICAL"] = logical.ToString(CultureInfo.InvariantCulture);
        if (affinitySafe) env["SM_CPU_P_MASK"] = pMask.ToString("X", CultureInfo.InvariantCulture);
        if (cpuName.Length > 0) env["SM_CPU_NAME"] = cpuName;

        // 2) NVIDIA 显卡探测（nvidia-smi 输出：名称, 计算能力, 驱动版本, 显存 MiB）
        string gpuName = "", gpuCc = "", gpuDriver = "", gpuMem = "";
        string smiErr = "";
        string smi = FindOnPath("nvidia-smi.exe");
        if (smi.Length == 0)
        {
            string cand = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe");
            if (File.Exists(cand)) smi = cand;
        }
        if (smi.Length == 0)
        {
            string cand2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "nvidia-smi.exe");
            if (File.Exists(cand2)) smi = cand2;
        }
        if (smi.Length > 0)
        {
            string output = RunSmi(smi, out smiErr);
            foreach (string raw in output.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                string[] parts = line.Split(',');
                if (parts.Length < 3) continue;
                string nm = parts[0].Trim();
                if (nm.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) < 0) continue;
                gpuName = nm;
                gpuCc = parts[1].Trim();
                gpuDriver = parts[2].Trim();
                if (parts.Length > 3) gpuMem = parts[3].Trim();
                break;
            }
        }
        int drvMajor = 0;
        try
        {
            string[] dp = gpuDriver.Split('.');
            if (dp.Length > 0) int.TryParse(dp[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out drvMajor);
        }
        catch { }
        double ccVal = 0;
        try { double.TryParse(gpuCc, NumberStyles.Float, CultureInfo.InvariantCulture, out ccVal); } catch { }
        bool gpuOk = gpuName.Length > 0 && drvMajor >= 570 && ccVal >= 8.0;
        string userDev = (Environment.GetEnvironmentVariable("SM_DEVICE") ?? "").Trim();
        if (userDev.Length > 0) env["SM_DEVICE"] = userDev;
        else env["SM_DEVICE"] = gpuOk ? "auto" : "cpu";
        if (gpuName.Length > 0)
        {
            env["SM_GPU_VENDOR"] = "nvidia";
            env["SM_GPU_NAME"] = gpuName;
            env["SM_GPU_CC"] = gpuCc;
            env["SM_GPU_MEM_MB"] = gpuMem;
            env["SM_NVIDIA_DRIVER"] = gpuDriver;
        }
        string userTorch = (Environment.GetEnvironmentVariable("SM_GPU_TORCH") ?? "").Trim();
        if (userTorch.Length > 0) env["SM_GPU_TORCH"] = userTorch;
        else env["SM_GPU_TORCH"] = gpuOk ? "1" : "0";

        summary = "CPU " + (cpuName.Length > 0 ? cpuName : "未知") + " · " + pCores + "P+" + eCores + "E 核 / " + logical + " 线程（计算线程 " + cpuThreads + "）";
        if (gpuOk) summary += "；GPU " + gpuName + " · CC " + gpuCc + " · 驱动 " + gpuDriver + "（CUDA 12.8 自动加速）";
        else if (gpuName.Length > 0) summary += "；GPU " + gpuName + " · 驱动 " + gpuDriver + " 未满足 CUDA 12.8 要求（回退 CPU）";
        else summary += "；未检测到 NVIDIA 显卡" + (smiErr.Length > 0 ? "（" + smiErr + "）" : "");
        return env;
    }
}