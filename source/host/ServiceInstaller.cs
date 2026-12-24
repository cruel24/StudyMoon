using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

/// <summary>
/// V10.9-M 外部识别服务全链路配置器：
/// 选好搭配方案后自动准备 Python 运行时 → 安装 pip/依赖 → 下载模型 → 启动 8767 服务 → 写入识别设置，
/// 全程向设置页返回进度与日志，不再要求用户手工敲命令。
/// </summary>
static class ServiceInstaller
{
    static readonly string[] ProfileIds = new string[] { "lite", "balanced", "formula", "full" };
    static readonly object StateLock = new object();
    static Dictionary<string, object> state = NewState(false);
    static Thread worker;
    static Process serviceProcess;
    static IntPtr serviceJobHandle = IntPtr.Zero;
    static readonly object ServiceLogLock = new object();
    static string installLogPath = "";

    // ---- Win32 Job Object：主进程退出时连带回收外部识别服务子进程（H2 防孤儿化）----
    const int JobObjectExtendedLimitInformation = 9;
    const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong OtherTransferCount;
        public ulong WriteTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(IntPtr hJob, int jobObjectInfoClass,
        ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION lpInfo, int cb);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr hObject);

    /// <summary>
    /// 把子进程加入带 KILL_ON_JOB_CLOSE 限制的 Job：宿主进程退出（句柄关闭）时内核连带杀掉子进程。
    /// 嵌套 Job / 权限受限时 Assign 失败则静默降级为不加 Job（与修复前行为一致），不阻断服务启动。
    /// </summary>
    static void AttachToJobObject(Process p)
    {
        IntPtr job = IntPtr.Zero;
        try
        {
            job = CreateJobObject(IntPtr.Zero, null);
            if (job == IntPtr.Zero) return;
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
            if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, ref info, Marshal.SizeOf(info)))
            {
                CloseHandle(job);
                return;
            }
            bool assigned = false;
            try { assigned = AssignProcessToJobObject(job, p.Handle); }
            catch { assigned = false; }
            if (!assigned) { CloseHandle(job); return; }
            serviceJobHandle = job;
        }
        catch { try { if (job != IntPtr.Zero) CloseHandle(job); } catch { } }
    }

    static void CloseJobHandle()
    {
        try { if (serviceJobHandle != IntPtr.Zero) { CloseHandle(serviceJobHandle); serviceJobHandle = IntPtr.Zero; } } catch { }
    }

    static ServiceInstaller()
    {
        try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
        try { ServicePointManager.Expect100Continue = false; } catch { }
        try { ServicePointManager.DefaultConnectionLimit = 8; } catch { }
    }

    public static string LabelOf(string profile)
    {
        switch ((profile ?? "").Trim().ToLowerInvariant())
        {
            case "lite": return "极简离线";
            case "balanced": return "均衡推荐";
            case "formula": return "公式强化";
            case "full": return "全量离线融合";
            default: return profile ?? "";
        }
    }

    static string NowStr() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); }

    static Dictionary<string, object> NewState(bool running)
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["running"] = running;
        m["done"] = false;
        m["ok"] = false;
        m["profile"] = "";
        m["profileLabel"] = "";
        m["stage"] = "";
        m["message"] = "";
        m["percent"] = (long)0;
        m["bytes"] = (long)0;
        m["totalBytes"] = (long)0;
        m["error"] = "";
        m["startedAt"] = "";
        m["finishedAt"] = "";
        m["logs"] = new List<object>();
        m["mode"] = "";
        m["baseUrl"] = "";
        m["engines"] = new Dictionary<string, object>();
        m["engineNames"] = new Dictionary<string, object>();
        return m;
    }

    static Dictionary<string, object> SnapshotLocked()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        foreach (KeyValuePair<string, object> kv in state)
        {
            if (kv.Key == "logs")
            {
                List<object> src = kv.Value as List<object>;
                m[kv.Key] = src != null ? new List<object>(src) : new List<object>();
            }
            else if (kv.Key == "engines" || kv.Key == "engineNames")
            {
                Dictionary<string, object> src = kv.Value as Dictionary<string, object>;
                Dictionary<string, object> copy = new Dictionary<string, object>();
                if (src != null) foreach (KeyValuePair<string, object> e in src) copy[e.Key] = e.Value;
                m[kv.Key] = copy;
            }
            else m[kv.Key] = kv.Value;
        }
        return m;
    }

    public static Dictionary<string, object> Status(StudyStore store)
    {
        Dictionary<string, object> res;
        lock (StateLock) res = SnapshotLocked();
        res["ok"] = true;
        string root = ServicesRoot(store);
        string manifest = Path.Combine(root, "service.json");
        res["installed"] = File.Exists(manifest);
        if (File.Exists(manifest))
        {
            try
            {
                Dictionary<string, object> mf = MiniJson.Obj(MiniJson.TryParse(File.ReadAllText(manifest, Encoding.UTF8)));
                if (mf != null)
                {
                    res["installedProfile"] = Str(mf, "profile", "");
                    res["installedProfileLabel"] = LabelOf(Str(mf, "profile", ""));
                    res["installedBaseUrl"] = Str(mf, "baseUrl", "");
                    long pid = 0; try { pid = Convert.ToInt64(mf.ContainsKey("pid") ? mf["pid"] : 0, CultureInfo.InvariantCulture); } catch { }
                    bool alive = false;
                    if (pid > 0) { try { using (Process p = Process.GetProcessById((int)pid)) { alive = !p.HasExited; } } catch { } }
                    res["serviceRunning"] = alive;
                }
            }
            catch { }
        }
        else res["serviceRunning"] = false;
        res["installRoot"] = root;
        return res;
    }

    public static bool IsServiceInstalled(StudyStore store)
    {
        string root = ServicesRoot(store);
        return File.Exists(Path.Combine(root, "service.json")) || File.Exists(Path.Combine(root, "runtime", "python", "python.exe"));
    }

    public static string SavedProfileBaseUrl(StudyStore store)
    {
        try
        {
            string manifest = Path.Combine(ServicesRoot(store), "service.json");
            if (!File.Exists(manifest)) return "";
            Dictionary<string, object> mf = MiniJson.Obj(MiniJson.TryParse(File.ReadAllText(manifest, Encoding.UTF8)));
            return mf != null ? Str(mf, "baseUrl", "") : "";
        }
        catch { return ""; }
    }

    public static Dictionary<string, object> Apply(StudyStore store, string profile)
    {
        profile = (profile ?? "").Trim().ToLowerInvariant();
        if (Array.IndexOf(ProfileIds, profile) < 0)
        {
            Dictionary<string, object> bad = Status(store);
            bad["ok"] = false; bad["error"] = "未知的搭配方案：" + profile;
            return bad;
        }
        lock (StateLock)
        {
            if (state["running"] is bool && (bool)state["running"])
            {
                Dictionary<string, object> busy = SnapshotLocked();
                busy["ok"] = false; busy["error"] = "已有配置任务正在进行，请等待完成";
                return busy;
            }
            Dictionary<string, object> s = NewState(true);
            s["profile"] = profile;
            s["profileLabel"] = LabelOf(profile);
            s["startedAt"] = NowStr();
            s["stage"] = "queued";
            s["message"] = "已加入配置队列";
            state = s;
            worker = new Thread(delegate() { RunWorker(store, profile); });
            worker.IsBackground = true;
            worker.Name = "StudyMoonServiceInstaller";
            worker.Start();
            Dictionary<string, object> started = SnapshotLocked();
            started["ok"] = true;
            started["started"] = true;
            return started;
        }
    }

    public static void AutoStart(StudyStore store)
    {
        try
        {
            lock (StateLock) { if (state["running"] is bool && (bool)state["running"]) return; }
            string root = ServicesRoot(store);
            string manifest = Path.Combine(root, "service.json");
            if (!File.Exists(manifest)) return;
            Dictionary<string, object> mf = MiniJson.Obj(MiniJson.TryParse(File.ReadAllText(manifest, Encoding.UTF8)));
            if (mf == null) return;
            string profile = Str(mf, "profile", "");
            string py = Str(mf, "python", "");
            string baseUrl = Str(mf, "baseUrl", "");
            if (profile.Length == 0 || !File.Exists(py)) return;
            string appDir = AppDir(store);
            if (!File.Exists(Path.Combine(appDir, "studymoon_engine_service.py"))) return;
            if (baseUrl.Length > 0)
            {
                string body = HttpGetString(baseUrl.TrimEnd('/') + "/", 1200);
                if (body != null && body.IndexOf("StudyMoon", StringComparison.OrdinalIgnoreCase) >= 0) return;
            }
            int desired = 0;
            if (mf.ContainsKey("port")) { try { desired = Convert.ToInt32(mf["port"], CultureInfo.InvariantCulture); } catch { } }
            if (desired <= 0) desired = 8767;
            int port; Dictionary<string, object> health;
            StartServiceAndWait(store, py, profile, desired, out port, out health);
            string actualBase = "http://127.0.0.1:" + port;
            SaveServiceManifest(store, profile, actualBase, port, py, serviceProcess != null ? serviceProcess.Id : 0);
            if (actualBase != baseUrl) ConfigureSettings(store, profile, actualBase);
            Log(store, "已自动启动外部识别服务：" + actualBase + "（" + LabelOf(profile) + "）");
        }
        catch (Exception ex)
        {
            try { AppendLog(Path.Combine(ServicesRoot(store), "logs", "startup.log"), "[" + NowStr() + "] 自动启动失败：" + ex.Message); } catch { }
        }
    }

    // ---------------------------------------------------------------- 路径
    public static string ServicesRoot(StudyStore store) { return Path.Combine(store.Root, "services"); }
    static string AppDir(StudyStore store) { return Path.Combine(ServicesRoot(store), "app"); }
    static string RuntimeDir(StudyStore store) { return Path.Combine(ServicesRoot(store), "runtime", "python"); }
    static string ModelsDir(StudyStore store) { return Path.Combine(ServicesRoot(store), "models"); }
    static string LogsDir(StudyStore store) { return Path.Combine(ServicesRoot(store), "logs"); }
    static string CacheDir(StudyStore store) { return Path.Combine(ServicesRoot(store), "cache"); }

    static string Str(Dictionary<string, object> d, string key, string def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        return Convert.ToString(d[key], CultureInfo.InvariantCulture);
    }

    static void SetProgress(string stage, int percent, string message, long bytes, long total)
    {
        lock (StateLock)
        {
            int cur = 0;
            try { cur = Convert.ToInt32(state["percent"], CultureInfo.InvariantCulture); } catch { }
            int pct = Math.Max(0, Math.Min(100, percent));
            if (stage != "error" && pct < cur) pct = cur;
            state["stage"] = stage ?? "";
            state["percent"] = (long)pct;
            if (message != null) state["message"] = message;
            if (bytes >= 0) state["bytes"] = bytes;
            if (total >= 0) state["totalBytes"] = total;
        }
    }

    static void Log(StudyStore store, string line)
    {
        if (string.IsNullOrEmpty(line)) return;
        try
        {
            if (installLogPath.Length == 0) installLogPath = Path.Combine(LogsDir(store), "install.log");
            AppendLog(installLogPath, "[" + NowStr() + "] " + line);
        }
        catch { }
        lock (StateLock)
        {
            List<object> logs = state["logs"] as List<object>;
            if (logs == null) { logs = new List<object>(); state["logs"] = logs; }
            logs.Add(line.Length > 300 ? line.Substring(0, 300) : line);
            while (logs.Count > 12) logs.RemoveAt(0);
        }
    }

    static void AppendLog(string path, string line)
    {
        try
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            lock (ServiceLogLock) File.AppendAllText(path, line + "\r\n", new UTF8Encoding(false));
        }
        catch { }
    }

    static string FormatMB(long bytes)
    {
        if (bytes <= 0) return "0 MB";
        double mb = bytes / 1048576.0;
        if (mb >= 1024) return (mb / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        return mb.ToString("0.0", CultureInfo.InvariantCulture) + " MB";
    }

    static string Q(string s) { return "\"" + (s ?? "").Replace("\"", "\\\"") + "\""; }

    // ---------------------------------------------------------------- 脚本解包
    static void EnsureScripts(StudyStore store)
    {
        string appDir = AppDir(store);
        Directory.CreateDirectory(appDir);
        Directory.CreateDirectory(LogsDir(store));
        Directory.CreateDirectory(ModelsDir(store));
        Directory.CreateDirectory(CacheDir(store));
        Assembly asm = Assembly.GetExecutingAssembly();
        using (Stream res = asm.GetManifestResourceStream("services.zip"))
        {
            if (res != null)
            {
                string marker = Path.Combine(appDir, ".services_version");
                string want = res.Length.ToString(CultureInfo.InvariantCulture);
                string have = File.Exists(marker) ? File.ReadAllText(marker).Trim() : "";
                bool ok = have == want && File.Exists(Path.Combine(appDir, "studymoon_engine_service.py")) && File.Exists(Path.Combine(appDir, "service_installer.py"));
                if (ok) return;
                // 逐文件覆盖解压：旧服务仍在运行（工作目录占用 appDir）时也能安全升级脚本
                try
                {
                    using (ZipArchive za = new ZipArchive(res, ZipArchiveMode.Read, false))
                    {
                        foreach (ZipArchiveEntry entry in za.Entries)
                        {
                            if (entry == null || string.IsNullOrEmpty(entry.Name)) continue;
                            string rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                            string dst = Path.Combine(appDir, rel);
                            string dir = Path.GetDirectoryName(dst);
                            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                            using (Stream es = entry.Open())
                            using (FileStream fs = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                            {
                                es.CopyTo(fs);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogPath("解压外部服务脚本失败：" + ex.Message);
                    throw new Exception("解压外部服务脚本失败：" + ex.Message);
                }
                File.WriteAllText(marker, want, new UTF8Encoding(false));
                return;
            }
        }
        // 开发环境兜底：从源码目录复制脚本（正式发布版已内嵌 services.zip）
        string dev = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "source", "services"));
        string src = Path.Combine(dev, "studymoon_engine_service.py");
        if (!File.Exists(src)) throw new Exception("缺少内嵌外部服务脚本 services.zip");
        string[] names = new string[] { "studymoon_engine_service.py", "service_installer.py", "download_models.py", "setup_service.py", "requirements.txt", "requirements-embed.txt", "requirements-formula.txt", "requirements-handwriting.txt", "requirements-paddle.txt", "requirements-full.txt" };
        foreach (string n in names)
        {
            string f = Path.Combine(dev, n);
            if (File.Exists(f)) File.Copy(f, Path.Combine(appDir, n), true);
        }
    }

    // ---------------------------------------------------------------- 下载与进程工具
    static string RunCapture(string exe, string args, int timeoutMs, out int exitCode)
    {
        exitCode = -1;
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8; psi.StandardErrorEncoding = Encoding.UTF8;
            using (Process p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd();
                string e = p.StandardError.ReadToEnd();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } }
                exitCode = p.HasExited ? p.ExitCode : -1;
                return ((o ?? "") + "\n" + (e ?? "")).Trim();
            }
        }
        catch (Exception ex) { return ex.Message; }
    }

    static bool ValidateZipHas(string path, string entryName)
    {
        try
        {
            using (ZipArchive z = ZipFile.OpenRead(path))
            {
                foreach (ZipArchiveEntry e in z.Entries)
                    if (string.Equals(e.FullName.Replace('\\', '/'), entryName, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch { }
        return false;
    }

    static void DownloadToFile(string[] urls, string dest, int startPct, int endPct, string label, int minBytes, Func<string, bool> validate)
    {
        string lastErr = "";
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        foreach (string raw in urls)
        {
            string url = (raw ?? "").Trim();
            if (url.Length == 0) continue;
            string part = dest + ".part";
            try
            {
                LogPath(label + " 下载源：" + url);
                SetProgress("download", startPct, "正在下载" + label + "…", 0, 0);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "StudyMoon/10.9"; req.Timeout = 30000; req.ReadWriteTimeout = 60000;
                req.AllowAutoRedirect = true; req.AutomaticDecompression = DecompressionMethods.None;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (FileStream fs = File.Create(part))
                {
                    long total = resp.ContentLength;
                    long done = 0;
                    byte[] buf = new byte[128 * 1024];
                    int n; DateTime last = DateTime.MinValue;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        fs.Write(buf, 0, n); done += n;
                        double ms = (DateTime.Now - last).TotalMilliseconds;
                        if (ms > 160 || (total > 0 && done >= total))
                        {
                            last = DateTime.Now;
                            double frac = total > 0 ? Math.Min(1.0, (double)done / total) : 0.5;
                            int pct = startPct + (int)((endPct - startPct) * frac);
                            SetProgress("download", pct, "正在下载" + label + "：" + FormatMB(done) + (total > 0 ? " / " + FormatMB(total) : ""), done, total);
                        }
                    }
                }
                long len = new FileInfo(part).Length;
                if (len < minBytes) throw new Exception("文件过小（" + len + " 字节）");
                if (validate != null && !validate(part)) throw new Exception("文件校验失败");
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(part, dest);
                SetProgress("download", endPct, label + "下载完成（" + FormatMB(len) + "）", len, len);
                return;
            }
            catch (Exception ex)
            {
                lastErr = ex.Message;
                try { if (File.Exists(part)) File.Delete(part); } catch { }
                LogPath(label + " 下载失败：" + ex.Message + "，切换备用源");
            }
        }
        throw new Exception("下载" + label + "失败：所有下载源均不可用（" + lastErr + "）");
    }

    static string lastLogMessage = "";
    static void LogPath(string line)
    {
        lastLogMessage = line;
        try
        {
            string path = installLogPath;
            if (!string.IsNullOrEmpty(path)) AppendLog(path, "[" + NowStr() + "] " + line);
        }
        catch { }
        lock (StateLock)
        {
            List<object> logs = state["logs"] as List<object>;
            if (logs == null) { logs = new List<object>(); state["logs"] = logs; }
            logs.Add(line);
            while (logs.Count > 12) logs.RemoveAt(0);
        }
    }

    // ---------------------------------------------------------------- Python / pip
    static string EnsurePython(StudyStore store, string appDir)
    {
        string pyDir = RuntimeDir(store);
        string pyExe = Path.Combine(pyDir, "python.exe");
        int code;
        string outText = File.Exists(pyExe) ? RunCapture(pyExe, "--version", 4000, out code) : "";
        if (File.Exists(pyExe) && outText.IndexOf("Python 3.11", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            SetProgress("python", 8, "Python 运行时已就绪", 0, 0);
            return pyExe;
        }
        try { if (Directory.Exists(pyDir)) Directory.Delete(pyDir, true); } catch { }
        string zipPath = Path.Combine(ServicesRoot(store), "runtime", "python-3.11.9-embed-amd64.zip");
        string[] urls = new string[] {
            "https://registry.npmmirror.com/-/binary/python/3.11.9/python-3.11.9-embed-amd64.zip",
            "https://mirrors.huaweicloud.com/python/3.11.9/python-3.11.9-embed-amd64.zip",
            "https://www.python.org/ftp/python/3.11.9/python-3.11.9-embed-amd64.zip"
        };
        DownloadToFile(urls, zipPath, 3, 9, " Python 运行时", 5000000, delegate(string p) { return ValidateZipHas(p, "python.exe"); });
        Directory.CreateDirectory(pyDir);
        ZipFile.ExtractToDirectory(zipPath, pyDir);
        string pth = Path.Combine(pyDir, "python311._pth");
        File.WriteAllText(pth, "python311.zip\r\n.\r\nLib\\site-packages\r\n\r\nimport site\r\n", new UTF8Encoding(false));
        Directory.CreateDirectory(Path.Combine(pyDir, "Lib", "site-packages"));
        Directory.CreateDirectory(Path.Combine(pyDir, "Scripts"));
        outText = RunCapture(pyExe, "--version", 5000, out code);
        if (code != 0 || outText.IndexOf("Python 3.11", StringComparison.OrdinalIgnoreCase) < 0)
            throw new Exception("Python 运行时初始化失败：" + outText);
        try { File.Delete(zipPath); } catch { }
        SetProgress("python", 9, "Python 3.11 运行时已就绪", 0, 0);
        return pyExe;
    }

    static void EnsurePip(StudyStore store, string pyExe, string appDir)
    {
        int code;
        string ver = RunCapture(pyExe, "-m pip --version", 8000, out code);
        if (code == 0 && ver.IndexOf("pip ", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            SetProgress("pip", 13, "pip 已就绪", 0, 0);
            return;
        }
        SetProgress("pip", 10, "准备 pip 安装器", 0, 0);
        string getPip = Path.Combine(appDir, "get-pip.py");
        DownloadToFile(new string[] { "https://bootstrap.pypa.io/get-pip.py", "https://mirrors.aliyun.com/pypi/get-pip.py" }, getPip, 9, 11, " pip 安装器", 50000, null);
        string[] mirrors = new string[] { "https://pypi.tuna.tsinghua.edu.cn/simple", "https://mirrors.aliyun.com/pypi/simple/", "https://pypi.org/simple" };
        string last = "";
        for (int i = 0; i < mirrors.Length; i++)
        {
            SetProgress("pip", 11, "正在初始化 pip（源：" + new Uri(mirrors[i]).Host + "）", 0, 0);
            string args = Q(getPip) + " --no-warn-script-location --disable-pip-version-check -i " + Q(mirrors[i]);
            string output = RunCapture(pyExe, args, 180000, out code);
            LogPath("pip 初始化（" + mirrors[i] + "）：" + (output.Length > 300 ? output.Substring(output.Length - 300) : output));
            if (code == 0) break;
            last = output;
        }
        ver = RunCapture(pyExe, "-m pip --version", 8000, out code);
        if (code != 0) throw new Exception("pip 初始化失败：" + (last.Length > 200 ? last.Substring(last.Length - 200) : last));
        SetProgress("pip", 13, "pip 已就绪：" + ver.Split('\n')[0], 0, 0);
    }

    static string lastInstallerError = "";

    static void RunPythonInstaller(StudyStore store, string pyExe, string appDir, string profile)
    {
        string script = Path.Combine(appDir, "service_installer.py");
        string models = ModelsDir(store);
        string args = Q(script) + " --profile " + profile + " --models-dir " + Q(models)
            + " --mirror \"https://pypi.tuna.tsinghua.edu.cn/simple,https://mirrors.aliyun.com/pypi/simple/,https://pypi.org/simple\""
            + " --hf-mirror \"https://www.modelscope.cn,https://hf-mirror.com,https://huggingface.co\""
            + " --pix2tex-mirror \"https://gh-proxy.org/https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1,https://ghproxy.net/https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1,https://ghproxy.cfd/https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1,https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1\"";
        ProcessStartInfo psi = new ProcessStartInfo(pyExe, args);
        psi.WorkingDirectory = appDir;
        psi.UseShellExecute = false; psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = Encoding.UTF8; psi.StandardErrorEncoding = Encoding.UTF8;
        psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
        psi.EnvironmentVariables["PYTHONUTF8"] = "1";
        psi.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
        psi.EnvironmentVariables["PIP_DISABLE_PIP_VERSION_CHECK"] = "1";
        psi.EnvironmentVariables["PIP_NO_INPUT"] = "1";
        psi.EnvironmentVariables["PIP_CACHE_DIR"] = Path.Combine(CacheDir(store), "pip");
        psi.EnvironmentVariables["SM_MODELS_DIR"] = models;
        psi.EnvironmentVariables["HF_ENDPOINT"] = "https://hf-mirror.com";
        HardwareProfile.ApplyTo(psi);
        lastInstallerError = "";
        LogPath("运行安装器：--profile " + profile);
        using (Process p = new Process())
        {
            p.StartInfo = psi;
            DataReceivedEventHandler onLine = delegate(object s, DataReceivedEventArgs e)
            {
                string line = e.Data;
                if (line == null) return;
                const string marker = "@@SM_PROGRESS@@ ";
                int idx = line.IndexOf(marker, StringComparison.Ordinal);
                if (idx >= 0)
                {
                    try
                    {
                        Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(line.Substring(idx + marker.Length)));
                        if (d != null)
                        {
                            double pct = 0; if (d.ContainsKey("percent")) { try { pct = Convert.ToDouble(d["percent"], CultureInfo.InvariantCulture); } catch { } }
                            string stage = Str(d, "stage", "deps");
                            string msg = Str(d, "message", "");
                            long bytes = 0, total = 0;
                            if (d.ContainsKey("bytes")) { try { bytes = Convert.ToInt64(d["bytes"], CultureInfo.InvariantCulture); } catch { } }
                            if (d.ContainsKey("totalBytes")) { try { total = Convert.ToInt64(d["totalBytes"], CultureInfo.InvariantCulture); } catch { } }
                            int hostPct = 14 + (int)(Math.Max(0, Math.Min(100, pct)) * 0.76);
                            string hs = stage == "models" ? "models" : (stage == "verify" ? "verify" : (stage == "error" ? "error" : "deps"));
                            SetProgress(hs, hostPct, msg, bytes, total);
                            if (stage == "error" && d.ContainsKey("error")) lastInstallerError = Str(d, "error", msg);
                        }
                    }
                    catch { }
                    return;
                }
                if (line.StartsWith("  ", StringComparison.Ordinal)) return; // pip 原始输出只进 install.log，不刷满界面日志
                if (line.Length > 0) LogPath(line);
            };
            p.OutputDataReceived += onLine;
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (e.Data == null || e.Data.Length == 0) return;
                if (e.Data.IndexOf("INSTALL ERROR", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (lastInstallerError.Length == 0) lastInstallerError = e.Data;
                    return;
                }
                if (!e.Data.StartsWith("  ", StringComparison.Ordinal)) LogPath(e.Data);
            };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            p.WaitForExit();
            if (p.ExitCode != 0)
                throw new Exception(lastInstallerError.Length > 0 ? lastInstallerError : ("安装器退出码 " + p.ExitCode));
        }
    }

    // ---------------------------------------------------------------- 服务启动与配置
    static string HttpGetString(string url, int timeoutMs)
    {
        try
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET"; req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "StudyMoon/10.9"; req.Accept = "application/json";
            req.Proxy = null; req.AllowAutoRedirect = true;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }
        catch { return null; }
    }

    static bool CanBind(int port)
    {
        TcpListener l = null;
        try { l = new TcpListener(IPAddress.Loopback, port); l.Start(); return true; }
        catch { return false; }
        finally { try { if (l != null) l.Stop(); } catch { } }
    }

    static string EngineOfPort(int port)
    {
        string body = HttpGetString("http://127.0.0.1:" + port + "/", 700);
        if (string.IsNullOrEmpty(body)) return "";
        try
        {
            Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(body));
            return d != null ? Str(d, "engine", "") : "";
        }
        catch { return ""; }
    }

    static void StopOwnService(int port)
    {
        try
        {
            if (serviceProcess != null)
            {
                try { if (!serviceProcess.HasExited) { serviceProcess.Kill(); serviceProcess.WaitForExit(2500); } } catch { }
                try { serviceProcess.Dispose(); } catch { }
                serviceProcess = null;
            }
            CloseJobHandle();
        }
        catch { }
        string eng = EngineOfPort(port);
        if (eng.IndexOf("StudyMoon", StringComparison.OrdinalIgnoreCase) < 0) return;
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo("netstat.exe", "-ano");
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true;
            using (Process p = Process.Start(psi))
            {
                string text = p.StandardOutput.ReadToEnd();
                p.WaitForExit(3000);
                string[] lines = text.Replace("\r", "").Split('\n');
                foreach (string line in lines)
                {
                    if (line.IndexOf(":" + port + " ", StringComparison.Ordinal) < 0) continue;
                    if (line.IndexOf("LISTENING", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 0) continue;
                    int pid;
                    if (!int.TryParse(parts[parts.Length - 1], out pid) || pid <= 0) continue;
                    if (pid == Process.GetCurrentProcess().Id) continue;
                    try { using (Process victim = Process.GetProcessById(pid)) { victim.Kill(); } } catch { }
                    Thread.Sleep(600);
                }
            }
        }
        catch { }
    }

    static int PickServicePort()
    {
        for (int p = 8767; p <= 8776; p++)
        {
            string eng = EngineOfPort(p);
            if (eng.Length > 0)
            {
                if (eng.IndexOf("StudyMoon", StringComparison.OrdinalIgnoreCase) >= 0) return p;
                continue; // 其他程序占用，换下一个端口
            }
            if (CanBind(p)) return p;
        }
        throw new Exception("8767–8776 端口均被占用，无法启动外部识别服务");
    }

    static Dictionary<string, object> StartServiceAndWait(StudyStore store, string pyExe, string profile, int desiredPort, out int actualPort, out Dictionary<string, object> health)
    {
        string appDir = AppDir(store);
        string models = ModelsDir(store);
        string script = Path.Combine(appDir, "studymoon_engine_service.py");
        if (!File.Exists(script)) EnsureScripts(store);
        int port = desiredPort;
        if (port <= 0) port = PickServicePort();
        else
        {
            string eng = EngineOfPort(port);
            if (eng.Length > 0 && eng.IndexOf("StudyMoon", StringComparison.OrdinalIgnoreCase) < 0) port = PickServicePort();
        }
        StopOwnService(port);
        if (!CanBind(port))
        {
            int alt = PickServicePort();
            if (alt == port && !CanBind(port)) throw new Exception("端口 " + port + " 被其他程序占用");
            port = alt;
            StopOwnService(port);
        }
        string backend = profile == "full" ? "fusion" : "auto";
        string warm = "ocr";
        if (profile == "balanced" || profile == "formula" || profile == "full") warm += ",embed";
        if (profile == "formula" || profile == "full") warm += ",formula";
        ProcessStartInfo psi = new ProcessStartInfo(pyExe, Q(script) + " --port " + port.ToString(CultureInfo.InvariantCulture) + " --warmup " + warm);
        psi.WorkingDirectory = appDir;
        psi.UseShellExecute = false; psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = Encoding.UTF8; psi.StandardErrorEncoding = Encoding.UTF8;
        psi.EnvironmentVariables["SM_OCR_BACKEND"] = backend;
        psi.EnvironmentVariables["SM_MODELS_DIR"] = models;
        psi.EnvironmentVariables["SM_SERVICE_QUIET"] = "1";
        psi.EnvironmentVariables["HF_HUB_OFFLINE"] = "1";
        psi.EnvironmentVariables["TRANSFORMERS_OFFLINE"] = "1";
        psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
        psi.EnvironmentVariables["PYTHONUTF8"] = "1";
        HardwareProfile.ApplyTo(psi);
        string svcLog = Path.Combine(LogsDir(store), "service.log");
        Process p = new Process();
        p.StartInfo = psi;
        DataReceivedEventHandler log = delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) AppendLog(svcLog, "[" + NowStr() + "] " + e.Data); };
        p.OutputDataReceived += log; p.ErrorDataReceived += log;
        p.Start();
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        serviceProcess = p;
        AttachToJobObject(p);
        string baseUrl = "http://127.0.0.1:" + port;
        health = null;
        for (int i = 0; i < 180; i++)
        {
            if (p.HasExited) throw new Exception("外部识别服务启动后退出（码 " + p.ExitCode + "），请查看 service.log");
            if (i % 5 == 0) SetProgress("start", 92, "正在启动外部识别服务（" + baseUrl + "）…", 0, 0);
            string body = HttpGetString(baseUrl + "/", 800);
            if (!string.IsNullOrEmpty(body) && body.IndexOf("StudyMoon", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                try { health = MiniJson.Obj(MiniJson.TryParse(body)); } catch { health = null; }
                actualPort = port;
                SetProgress("start", 95, "外部识别服务已启动：" + baseUrl, 0, 0);
                return health ?? new Dictionary<string, object>();
            }
            Thread.Sleep(350);
        }
        throw new Exception("等待外部识别服务就绪超时（" + baseUrl + "）");
    }

    static Dictionary<string, object> ConfigureSettings(StudyStore store, string profile, string baseUrl)
    {
        Dictionary<string, object> settings = store.LoadSettings();
        if (settings == null) settings = new Dictionary<string, object>();
        Dictionary<string, object> rec = settings.ContainsKey("recognition") ? MiniJson.Obj(settings["recognition"]) : null;
        if (rec == null) rec = new Dictionary<string, object>();
        Dictionary<string, object> engines = rec.ContainsKey("engines") ? MiniJson.Obj(rec["engines"]) : null;
        if (engines == null) engines = new Dictionary<string, object>();
        Dictionary<string, object> savedEngines = new Dictionary<string, object>();
        foreach (string key in EngineClient.Keys)
        {
            engines[key] = baseUrl;
            savedEngines[key] = baseUrl;
        }
        string mode = profile == "lite" ? "light" : (profile == "balanced" ? "balanced" : "high");
        rec["engines"] = engines;
        rec["mode"] = mode;
        rec["externalOcrPriority"] = true;
        rec["profileId"] = profile;
        rec["profileBaseUrl"] = baseUrl;
        rec["profileEnv"] = profile == "full" ? "SM_OCR_BACKEND=fusion" : "SM_OCR_BACKEND=auto";
        settings["recognition"] = rec;
        store.SaveSettings(settings);
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["mode"] = mode;
        res["baseUrl"] = baseUrl;
        res["engines"] = savedEngines;
        return res;
    }

    static void SaveServiceManifest(StudyStore store, string profile, string baseUrl, int port, string pyExe, int pid)
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["profile"] = profile;
        m["profileLabel"] = LabelOf(profile);
        m["baseUrl"] = baseUrl;
        m["port"] = (long)port;
        m["python"] = pyExe;
        m["backend"] = profile == "full" ? "fusion" : "auto";
        m["pid"] = (long)pid;
        m["updatedAt"] = NowStr();
        string path = Path.Combine(ServicesRoot(store), "service.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, MiniJson.Write(m), new UTF8Encoding(false));
    }

    // ---------------------------------------------------------------- 主流程
    static void RunWorker(StudyStore store, string profile)
    {
        try
        {
            installLogPath = Path.Combine(LogsDir(store), "install.log");
            Log(store, "===== 开始配置「" + LabelOf(profile) + "」 =====");
            try { Log(store, "硬件加速：" + HardwareProfile.Describe()); } catch { }
            SetProgress("prepare", 1, "准备服务脚本与目录", 0, 0);
            string appDir = AppDir(store);
            Directory.CreateDirectory(ServicesRoot(store));
            Directory.CreateDirectory(ModelsDir(store));
            Directory.CreateDirectory(LogsDir(store));
            EnsureScripts(store);
            SetProgress("python", 3, "检查 Python 运行环境", 0, 0);
            string py = EnsurePython(store, appDir);
            SetProgress("pip", 10, "准备 pip 与国内下载源", 0, 0);
            EnsurePip(store, py, appDir);
            SetProgress("deps", 14, "开始安装依赖与下载模型（自动切换镜像源）", 0, 0);
            RunPythonInstaller(store, py, appDir, profile);
            SetProgress("start", 91, "启动外部识别服务并等待就绪", 0, 0);
            int port; Dictionary<string, object> health;
            int startPort = 8767;
            int envPort;
            if (int.TryParse(Environment.GetEnvironmentVariable("STUDYMOON_SERVICE_PORT") ?? "", out envPort) && envPort >= 1024 && envPort <= 65000) startPort = envPort;
            StartServiceAndWait(store, py, profile, startPort, out port, out health);
            string baseUrl = "http://127.0.0.1:" + port;
            SetProgress("configure", 96, "写入识别设置并刷新就绪度", 0, 0);
            Dictionary<string, object> conf = ConfigureSettings(store, profile, baseUrl);
            SaveServiceManifest(store, profile, baseUrl, port, py, serviceProcess != null ? serviceProcess.Id : 0);
            SetProgress("configure", 99, "正在确认服务就绪度", 0, 0);
            lock (StateLock)
            {
                state["running"] = false;
                state["done"] = true;
                state["ok"] = true;
                state["stage"] = "done";
                state["percent"] = (long)100;
                state["message"] = "「" + LabelOf(profile) + "」已配置完成，外部识别服务已启动：" + baseUrl;
                state["finishedAt"] = NowStr();
                state["baseUrl"] = baseUrl;
                state["mode"] = conf["mode"];
                state["engines"] = conf["engines"];
            }
            Log(store, "配置完成：" + baseUrl + "（" + LabelOf(profile) + "）");
        }
        catch (Exception ex)
        {
            try { Log(store, "配置失败：" + ex.Message); } catch { }
            lock (StateLock)
            {
                state["running"] = false;
                state["done"] = true;
                state["ok"] = false;
                state["stage"] = "error";
                state["error"] = ex.Message;
                state["message"] = "配置失败：" + ex.Message;
                state["finishedAt"] = NowStr();
            }
        }
    }
}