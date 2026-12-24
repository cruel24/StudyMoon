using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

/// <summary>
/// V10.3-M 内置本地识别网关：在 127.0.0.1:8766（占用则顺延）提供与外部识别引擎完全一致的
/// HTTP JSON 契约，由本机已有的 Windows OCR / 题目结构分析 / 化学规则 / 本地哈希向量兜底，
/// 让设置页的 5 个外部识别引擎自动可用，不再出现红色「无法连接到远程服务器」。
/// </summary>
static class LocalEngineGateway
{
    public const string Version = "V12.1.0";
    public const string EngineName = "StudyMoon 内置本地识别网关";
    const int MaxBody = 32 * 1024 * 1024;
    static TcpListener listener;
    static Thread acceptThread;
    static volatile bool running;
    static StudyStore gatewayStore;
    public static int Port = 0;
    public static string BaseUrl = "";
    // V10.9-M：每次启动随机生成访问令牌，仅 StudyMoon 宿主进程持有，其他本机网页/进程无法调用网关。
    public static readonly string Token = NewToken();

    static string NewToken()
    {
        byte[] bytes = new byte[32];
        using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(bytes);
        StringBuilder sb = new StringBuilder(bytes.Length * 2);
        for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
        return sb.ToString();
    }

    static bool TokenEquals(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || a.Length != b.Length) return false;
        int diff = 0;
        for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
        return diff == 0;
    }

    // V11.5 rec2：统一规范化开关关闭时只做识别；读策略失败默认开启（与既有默认行为一致）。
    static bool NormalizeLatexEnabled()
    {
        try { return RecognitionPolicy.Load(gatewayStore).NormalizeLatex; } catch { return true; }
    }

    static string HeaderValue(Dictionary<string, string> headers, string key)
    {
        string v;
        return headers.TryGetValue(key, out v) ? (v ?? "").Trim() : "";
    }

    public static bool Running { get { return running; } }

    public static void Start(StudyStore store)
    {
        gatewayStore = store;
        if (running) return;
        for (int port = 8766; port <= 8786; port++)
        {
            TcpListener l = null;
            try
            {
                l = new TcpListener(IPAddress.Loopback, port);
                l.Start();
                listener = l; Port = port; BaseUrl = "http://127.0.0.1:" + port;
                running = true;
                acceptThread = new Thread(AcceptLoop);
                acceptThread.IsBackground = true;
                acceptThread.Name = "StudyMoonLocalEngineGateway";
                acceptThread.Start();
                return;
            }
            catch
            {
                try { if (l != null) l.Stop(); } catch { }
            }
        }
        running = false; Port = 0; BaseUrl = "";
    }

    public static void Stop()
    {
        running = false;
        try { if (listener != null) listener.Stop(); } catch { }
        listener = null;
    }

    public static Dictionary<string, object> Info()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["running"] = running;
        m["engine"] = EngineName;
        m["version"] = Version;
        m["port"] = (long)Port;
        m["baseUrl"] = BaseUrl;
        Dictionary<string, object> eps = new Dictionary<string, object>();
        if (BaseUrl.Length > 0)
        {
            foreach (string k in EngineClient.Keys) eps[k] = BaseUrl + "/" + k;
        }
        m["endpoints"] = eps;
        m["note"] = running
            ? "内置本地网关已启动，5 个外部识别接口由本机 Windows OCR / 题目分析 / 化学规则 / 哈希向量提供，离线可用。"
            : "内置本地网关未启动（端口 8766–8786 可能被占用）。";
        return m;
    }

    public static string DesiredUrl(string key)
    {
        return BaseUrl.Length > 0 ? BaseUrl + "/" + key : "";
    }

    static bool IsLoopback(string url)
    {
        try
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
            return u.IsLoopback || u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || u.Host == "127.0.0.1" || u.Host == "::1" || u.Host == "[::1]";
        }
        catch { return false; }
    }

    static string S(Dictionary<string, object> d, string key, string def)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
        return Convert.ToString(d[key], CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 自动配置 5 个识别引擎地址：
    ///  - 空地址 → 内置网关；
    ///  - 本机回环地址（127.0.0.1 / localhost）探活失败，或探到旧测试 mock 引擎 → 内置网关；
    ///  - 用户自定义的局域网/远程地址保持原样，不覆盖。
    /// </summary>
    public static Dictionary<string, object> AutoConfigure(StudyStore store)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = false;
        res["gateway"] = Info();
        if (store == null) { res["error"] = "存储未初始化"; return res; }
        if (!running || BaseUrl.Length == 0) { res["error"] = "内置本地识别网关未能启动"; return res; }
        Dictionary<string, object> settings = store.LoadSettings();
        Dictionary<string, object> rec = MiniJson.Obj(settings.ContainsKey("recognition") ? settings["recognition"] : null);
        if (rec == null) rec = new Dictionary<string, object>();
        Dictionary<string, object> engines = MiniJson.Obj(rec.ContainsKey("engines") ? rec["engines"] : null);
        if (engines == null) engines = new Dictionary<string, object>();
        int changed = 0;
        List<object> actions = new List<object>();
        string profileId = S(rec, "profileId", "");
        string profileBase = S(rec, "profileBaseUrl", "").TrimEnd('/');
        foreach (string key in EngineClient.Keys)
        {
            string cur = S(engines, key, "").Trim();
            string desired = DesiredUrl(key);
            bool replace = false;
            string reason = "";
            bool matchesProfile = profileId.Length > 0 && profileBase.Length > 0 && IsLoopback(cur)
                && (cur.TrimEnd('/').Equals(profileBase, StringComparison.OrdinalIgnoreCase)
                    || cur.TrimEnd('/').StartsWith(profileBase + "/", StringComparison.OrdinalIgnoreCase));
            if (matchesProfile)
            {
                // 用户已在设置页应用了外部识别搭配：服务可能正在启动，不能因为探活暂时失败就改回内置网关
                reason = "保留已配置的外部识别服务地址";
            }
            else if (cur.Length == 0)
            {
                replace = true; reason = "空地址 → 自动填入内置网关";
            }
            else if (IsLoopback(cur))
            {
                Dictionary<string, object> pr = EngineClient.Probe(store, key, cur);
                bool probeOk = pr != null && pr.ContainsKey("ok") && pr["ok"] is bool && (bool)pr["ok"];
                string engName = pr != null ? S(pr, "engine", "") : "";
                if (!probeOk)
                {
                    replace = true; reason = "本机旧地址无法连接 → 切换到内置网关";
                }
                else if (engName.IndexOf("mock", StringComparison.OrdinalIgnoreCase) >= 0 || engName.IndexOf("测试引擎", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    replace = true; reason = "检测到旧测试 mock 引擎 → 切换到内置网关";
                }
                else if (cur.Equals(desired, StringComparison.OrdinalIgnoreCase))
                {
                    reason = "已指向内置网关";
                }
            }
            else
            {
                reason = "保留用户自定义远程地址";
            }
            if (replace && !cur.Equals(desired, StringComparison.OrdinalIgnoreCase))
            {
                engines[key] = desired; changed++;
                Dictionary<string, object> a = new Dictionary<string, object>();
                a["key"] = key; a["from"] = cur; a["to"] = desired; a["reason"] = reason; actions.Add(a);
            }
        }
        if (changed > 0)
        {
            rec["engines"] = engines;
            settings["recognition"] = rec;
            store.SaveSettings(settings);
        }
        res["ok"] = true;
        res["changed"] = (long)changed;
        res["actions"] = actions;
        res["engines"] = EngineClient.Endpoints(store);
        res["settings"] = store.LoadSettings();
        return res;
    }

    // ---------------------------------------------------------------- TCP HTTP server
    static void AcceptLoop()
    {
        while (running)
        {
            try
            {
                TcpClient client = listener.AcceptTcpClient();
                ThreadPool.QueueUserWorkItem(HandleClient, client);
            }
            catch
            {
                if (!running) break;
                Thread.Sleep(30);
            }
        }
    }

    static int FindHeaderEnd(byte[] buf, int len)
    {
        for (int i = 0; i + 3 < len; i++)
        {
            if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10) return i;
        }
        return -1;
    }

    static void HandleClient(object state)
    {
        TcpClient client = state as TcpClient;
        if (client == null) return;
        try
        {
            client.ReceiveTimeout = 15000;
            client.SendTimeout = 15000;
            using (client)
            using (NetworkStream ns = client.GetStream())
            {
                MemoryStream ms = new MemoryStream();
                byte[] tmp = new byte[8192];
                int headerEnd = -1;
                while (headerEnd < 0 && ms.Length < 65536)
                {
                    int n = ns.Read(tmp, 0, tmp.Length);
                    if (n <= 0) break;
                    ms.Write(tmp, 0, n);
                    byte[] arr = ms.ToArray();
                    headerEnd = FindHeaderEnd(arr, arr.Length);
                }
                if (headerEnd < 0) { WriteJson(ns, 400, Fail("无效的 HTTP 请求")); return; }
                byte[] all = ms.ToArray();
                string headerText = Encoding.ASCII.GetString(all, 0, headerEnd);
                string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                string[] reqLine = lines.Length > 0 ? lines[0].Split(' ') : new string[0];
                string method = reqLine.Length > 0 ? reqLine[0].ToUpperInvariant() : "GET";
                string path = reqLine.Length > 1 ? reqLine[1] : "/";
                int q = path.IndexOf('?'); if (q >= 0) path = path.Substring(0, q);
                Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 1; i < lines.Length; i++)
                {
                    int colon = lines[i].IndexOf(':');
                    if (colon <= 0) continue;
                    headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
                }
                // V10.9-M：只接受 StudyMoon 应用来源 + 每次启动随机令牌，阻止其他本机网页/脚本盗用本地识别接口。
                string origin = HeaderValue(headers, "origin");
                if (origin.Length > 0 && !origin.Equals(UrlPolicy.AppOrigin, StringComparison.OrdinalIgnoreCase))
                {
                    WriteJson(ns, 403, Fail("拒绝未知来源调用本地识别网关"));
                    return;
                }
                if (method != "OPTIONS" && !TokenEquals(HeaderValue(headers, "x-studymoon-token"), Token))
                {
                    WriteJson(ns, 403, Fail("本地识别网关需要 StudyMoon 会话令牌"));
                    return;
                }
                int contentLength = 0;
                int.TryParse(HeaderValue(headers, "content-length"), out contentLength);
                if (contentLength < 0 || contentLength > MaxBody) { WriteJson(ns, 413, Fail("请求体过大")); return; }
                int bodyStart = headerEnd + 4;
                while (all.Length < bodyStart + contentLength)
                {
                    int n = ns.Read(tmp, 0, tmp.Length);
                    if (n <= 0) break;
                    ms.Write(tmp, 0, n);
                    all = ms.ToArray();
                }
                string body = contentLength > 0 && all.Length >= bodyStart
                    ? Encoding.UTF8.GetString(all, bodyStart, Math.Min(contentLength, all.Length - bodyStart))
                    : "";
                Dictionary<string, object> result = Route(method, path, body);
                WriteJson(ns, 200, result);
            }
        }
        catch { try { client.Close(); } catch { } }
    }

    static Dictionary<string, object> Fail(string error)
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["ok"] = false; m["error"] = error; m["engine"] = EngineName; m["version"] = Version;
        return m;
    }

    static void WriteJson(NetworkStream ns, int status, Dictionary<string, object> obj)
    {
        string json = MiniJson.Write(obj ?? new Dictionary<string, object>());
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        string head = "HTTP/1.1 " + status + " " + (status == 200 ? "OK" : status == 400 ? "Bad Request" : status == 403 ? "Forbidden" : status == 404 ? "Not Found" : status == 413 ? "Payload Too Large" : "Error") + "\r\n"
            + "Content-Type: application/json; charset=utf-8\r\n"
            + "Content-Length: " + bytes.Length + "\r\n"
            + "Access-Control-Allow-Origin: " + UrlPolicy.AppOrigin + "\r\n"
            + "Access-Control-Allow-Headers: Content-Type, X-StudyMoon-Token\r\n"
            + "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n"
            + "Vary: Origin\r\n"
            + "X-Content-Type-Options: nosniff\r\n"
            + "Cache-Control: no-store\r\n"
            + "Connection: close\r\n\r\n";
        byte[] hb = Encoding.ASCII.GetBytes(head);
        ns.Write(hb, 0, hb.Length);
        ns.Write(bytes, 0, bytes.Length);
        ns.Flush();
    }

    static Dictionary<string, object> Route(string method, string path, string body)
    {
        string p = (path ?? "/").TrimEnd('/');
        if (p.Length == 0) p = "/";
        if (method == "OPTIONS") return Health("options");
        if (method == "GET")
        {
            if (p == "/health" || p == "/" || p == "/ocr" || p == "/layout" || p == "/formula" || p == "/handwriting" || p == "/embed")
                return Health(p == "/" || p == "/health" ? "health" : p.TrimStart('/'));
            return Fail("未知接口：" + p);
        }
        if (method != "POST") return Fail("仅支持 GET 探活与 POST 调用");
        Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(body));
        if (d == null) d = new Dictionary<string, object>();
        if (p == "/ocr") return HandleOcr(d);
        if (p == "/layout") return HandleLayout(d);
        if (p == "/formula") return HandleFormula(d);
        if (p == "/handwriting") return HandleHandwriting(d);
        if (p == "/embed") return HandleEmbed(d);
        return Fail("未知接口：" + p);
    }

    static Dictionary<string, object> Health(string service)
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["ok"] = true; m["engine"] = EngineName; m["version"] = Version; m["service"] = service;
        m["gateway"] = BaseUrl;
        List<object> eps = new List<object>();
        foreach (string k in EngineClient.Keys) eps.Add(BaseUrl + "/" + k);
        m["endpoints"] = eps;
        m["features"] = new List<object> { "Windows OCR（仅本地）", "题目结构分析 QuestionAnalyzer", "化学表达式规则 ChemParser", "本地 192 维哈希语义向量" };
        return m;
    }

    static Bitmap DecodeBitmap(string b64, out string error)
    {
        error = "";
        string s = (b64 ?? "").Trim();
        int comma = s.IndexOf(',');
        if (s.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma >= 0) s = s.Substring(comma + 1);
        if (s.Length == 0) { error = "缺少 imageBase64"; return null; }
        try
        {
            byte[] bytes = Convert.FromBase64String(s);
            MemoryStream ms = new MemoryStream(bytes);
            Bitmap src = new Bitmap(ms);
            // O8 修复：GDI+ 的 Bitmap(Stream) 持有底层流，流提前释放后再读像素 / 再保存可能抛 ArgumentException（坏图）。
            // 克隆一份独立位图（像素拷贝），使返回位图脱离流；随后可安全释放源位图与流。
            // 代价：克隆期间峰值多一份源位图栅格（4K 24bpp ≈ 25MB，克隆完成后源位图与流立即释放）。
            Bitmap bmp = new Bitmap(src);
            src.Dispose();
            ms.Dispose();
            return bmp;
        }
        catch (Exception ex) { error = "图片解码失败：" + ex.Message; return null; }
    }

    static Dictionary<string, object> HandleOcr(Dictionary<string, object> body)
    {
        string err;
        using (Bitmap bmp = DecodeBitmap(S(body, "imageBase64", ""), out err))
        {
            if (bmp == null) return Fail(err);
            OcrDoc doc = OcrReader.ReadBitmapLocalOnly(bmp);
            if (doc == null || !doc.Ok) return Fail(doc != null && doc.Info != null && doc.Info.Length > 0 ? doc.Info : "内置 OCR 未识别到文字");
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["ok"] = true; m["engine"] = EngineName + " · Windows OCR"; m["version"] = Version;
            m["text"] = doc.Text ?? ""; m["rawText"] = doc.RawText ?? "";
            m["confidence"] = doc.Confidence > 0 ? doc.Confidence : 0.86;
            List<object> boxes = new List<object>();
            foreach (OcrBox b in OcrReader.GetBoxes(doc))
            {
                if (b == null || string.IsNullOrEmpty(b.Text)) continue;
                Dictionary<string, object> bm = new Dictionary<string, object>();
                bm["text"] = b.Text; bm["x"] = Math.Round(b.X, 1); bm["y"] = Math.Round(b.Y, 1); bm["w"] = Math.Round(b.W, 1); bm["h"] = Math.Round(b.H, 1);
                boxes.Add(bm);
            }
            m["boxes"] = boxes;
            List<object> tables = new List<object>();
            if (doc.Tables != null) foreach (string tb in doc.Tables) tables.Add(tb);
            m["tables"] = tables;
            return m;
        }
    }

    static Dictionary<string, object> HandleLayout(Dictionary<string, object> body)
    {
        string text = S(body, "text", "");
        if (text.Trim().Length == 0) return Fail("缺少 text");
        Dictionary<string, object> an = QuestionAnalyzer.Analyze(text);
        Dictionary<string, object> m = an != null ? new Dictionary<string, object>(an) : new Dictionary<string, object>();
        m["ok"] = true; m["engine"] = EngineName + " · 题目结构分析"; m["version"] = Version;
        return m;
    }

    static string OcrTextFromBody(Dictionary<string, object> body, out string error)
    {
        error = "";
        string text = S(body, "text", "").Trim();
        if (text.Length > 0) return text;
        string b64 = S(body, "imageBase64", "");
        if (b64.Length == 0) { error = "缺少 text 或 imageBase64"; return ""; }
        string err;
        using (Bitmap bmp = DecodeBitmap(b64, out err))
        {
            if (bmp == null) { error = err; return ""; }
            OcrDoc doc = OcrReader.ReadBitmapLocalOnly(bmp);
            if (doc == null || !doc.Ok) { error = "内置 OCR 未能识别图片中的文字"; return ""; }
            return (doc.Text ?? "").Trim();
        }
    }

    static Dictionary<string, object> HandleFormula(Dictionary<string, object> body)
    {
        string error;
        string text = OcrTextFromBody(body, out error);
        if (text.Length == 0) return Fail(error);
        Dictionary<string, object> an = ChemParser.AnalyzeText(text, 0.75);
        List<object> formulas = new List<object>();
        if (an != null && an.ContainsKey("segments") && an["segments"] is List<object>)
        {
            foreach (object so in (List<object>)an["segments"])
            {
                Dictionary<string, object> seg = MiniJson.Obj(so);
                if (seg == null) continue;
                string original = S(seg, "original", "");
                string latex = S(seg, "latex", "");
                if (original.Length == 0 && latex.Length == 0) continue;
                double score = 0.75;
                if (seg.ContainsKey("score")) { try { score = Convert.ToDouble(seg["score"], CultureInfo.InvariantCulture); } catch { score = 0.75; } }
                Dictionary<string, object> fm = new Dictionary<string, object>();
                fm["original"] = original;
                string gx = latex.Length > 0 ? latex : original;
                fm["latex"] = NormalizeLatexEnabled() ? FormulaNormalizer.Normalize(gx) : gx;
                fm["confidence"] = Math.Round(Math.Max(0.3, Math.Min(0.99, score)), 3);
                fm["kind"] = S(seg, "kind", "");
                fm["source"] = "StudyMoon M2 化学规则";
                formulas.Add(fm);
            }
        }
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["ok"] = true; m["engine"] = EngineName + " · 化学公式规则"; m["version"] = Version;
        m["formulas"] = formulas; m["text"] = text;
        if (an != null && an.ContainsKey("summary")) m["summary"] = an["summary"];
        return m;
    }

    static Dictionary<string, object> HandleHandwriting(Dictionary<string, object> body)
    {
        string b64 = S(body, "imageBase64", "");
        if (b64.Length == 0) return Fail("内置网关手写识别需要 imageBase64；无图片时由本地笔迹几何回退");
        string err;
        using (Bitmap bmp = DecodeBitmap(b64, out err))
        {
            if (bmp == null) return Fail(err);
            OcrDoc doc = OcrReader.ReadBitmapLocalOnly(bmp);
            if (doc == null || !doc.Ok || string.IsNullOrWhiteSpace(doc.Text))
                return Fail("内置 OCR 未识别到手写文字，交由本地笔迹几何回退");
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["ok"] = true; m["engine"] = EngineName + " · Windows OCR 手写回退"; m["version"] = Version;
            m["text"] = doc.Text.Trim(); m["latex"] = ""; m["category"] = "text";
            m["confidence"] = 0.72;
            return m;
        }
    }

    static Dictionary<string, object> HandleEmbed(Dictionary<string, object> body)
    {
        string text = S(body, "text", "");
        double[] vec = NoteSemantics.EmbedLocal(text);
        List<object> list = new List<object>();
        for (int i = 0; i < vec.Length; i++) list.Add(Math.Round(vec[i], 6));
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["ok"] = true; m["engine"] = EngineName + " · 本地哈希向量"; m["version"] = Version;
        m["model"] = NoteSemantics.LocalModel; m["dim"] = (long)vec.Length; m["vector"] = list;
        return m;
    }
}