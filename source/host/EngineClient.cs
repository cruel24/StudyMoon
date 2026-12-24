using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

/// <summary>
/// V10.2-M external engine adapter. Every optional local model service (PaddleOCR / PP-Structure /
/// PP-FormulaNet / Pix2Tex / TrOCR / BGE etc.) is reached through a tiny local HTTP JSON contract.
/// Nothing is bundled and nothing is called unless the user configures an endpoint in settings.
///
/// Contract (all POST unless stated):
///   GET  &lt;url&gt;                    health probe -> { "ok": true, "engine": "..." }
///   POST ocr endpoint          { "imageBase64": "...", "mode": "balanced" } -> { "ok": true, "text": "...", "boxes": [...], "tables": [...], "confidence": 0.95 }
///   POST layout endpoint       { "text": "...", "boxes": [...] } -> { "ok": true, "stem": "...", "options": [...], ... }
///   POST formula endpoint      { "imageBase64": "...", "text": "..." } -> { "ok": true, "formulas": [ { "original": "...", "latex": "...", "confidence": 0.9 } ] }
///   POST handwriting endpoint  { "imageBase64": "...", "strokes": [...], "bounds": {...} } -> { "ok": true, "text": "...", "latex": "...", "category": "formula|text|diagram|annotation", "confidence": 0.9 }
///   POST embed endpoint        { "text": "..." } -> { "ok": true, "vector": [0.1, ...], "model": "bge-small-zh" }
/// </summary>
static class EngineClient
{
    public static readonly string[] Keys = new string[] { "ocr", "layout", "formula", "handwriting", "embed" };

    static EngineClient()
    {
        try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
    }

    public static string LabelFor(string key)
    {
        switch (key)
        {
            case "ocr": return "PaddleOCR / 外部 OCR";
            case "layout": return "PP-Structure / 版面";
            case "formula": return "PP-FormulaNet / Pix2Tex";
            case "handwriting": return "TrOCR / 手写";
            case "embed": return "BGE / 语义向量";
            default: return key;
        }
    }

    public static Dictionary<string, object> Endpoints(StudyStore store)
    {
        RecognitionPolicy p = RecognitionPolicy.Load(store);
        Dictionary<string, object> res = new Dictionary<string, object>();
        foreach (string k in Keys)
        {
            string url = Url(p, k);
            Dictionary<string, object> m = new Dictionary<string, object>();
            string raw = (p.Engines != null && p.Engines.ContainsKey(k) && p.Engines[k] != null)
                ? Convert.ToString(p.Engines[k], CultureInfo.InvariantCulture).Trim() : "";
            m["url"] = url; m["configuredUrl"] = raw; m["configured"] = url.Length > 0; m["label"] = LabelFor(k);
            res[k] = m;
        }
        return res;
    }

    /// <summary>
    /// V10.6-M：设置页既可以填完整端点（http://127.0.0.1:8767/ocr），也可以只填服务根地址
    /// （http://127.0.0.1:8767）。根地址自动补全 /ocr、/layout、/formula、/handwriting、/embed；
    /// 已带自定义路径的地址保持原样，避免破坏用户自建网关的路径前缀。
    /// </summary>
    public static string ResolveUrl(string raw, string key)
    {
        string u = (raw ?? "").Trim();
        if (u.Length == 0) return "";
        if (!IsHttpUrl(u)) return u;
        Uri uri;
        if (!Uri.TryCreate(u, UriKind.Absolute, out uri)) return u.TrimEnd('/');
        string path = (uri.AbsolutePath ?? "").Trim();
        if (path.Length == 0 || path == "/")
        {
            string k = (key ?? "").Trim().Trim('/');
            if (k.Length == 0) return u.TrimEnd('/');
            return u.TrimEnd('/') + "/" + k;
        }
        return u;
    }

    public static string Url(RecognitionPolicy p, string key)
    {
        if (p == null || p.Engines == null || !p.Engines.ContainsKey(key) || p.Engines[key] == null) return "";
        return ResolveUrl(Convert.ToString(p.Engines[key], CultureInfo.InvariantCulture), key);
    }

    public static bool IsHttpUrl(string url)
    {
        return UrlPolicy.IsHttpUrl(url);
    }

    static bool IsBuiltInGatewayUrl(string url)
    {
        if (LocalEngineGateway.Port <= 0) return false;
        Uri u;
        if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out u)) return false;
        return u.Port == LocalEngineGateway.Port && UrlPolicy.IsLoopbackHost(u);
    }

    static string ReadResponse(WebResponse resp)
    {
        const int MaxChars = 32 * 1024 * 1024;
        using (Stream s = resp.GetResponseStream())
        using (StreamReader r = new StreamReader(s, Encoding.UTF8))
        {
            char[] buf = new char[65536];
            StringBuilder sb = new StringBuilder();
            int n;
            while ((n = r.Read(buf, 0, buf.Length)) > 0)
            {
                if (sb.Length + n > MaxChars) throw new InvalidDataException("外部引擎响应过大");
                sb.Append(buf, 0, n);
            }
            return sb.ToString();
        }
    }

    // 外部引擎令牌：读进程环境变量 SM_TOKEN；宿主设置中无独立服务令牌配置项，故不读设置、不新增设置项。
    // 无令牌时返回空串，调用方不加令牌头，请求与基线逐字节等价。
    static string ReadEngineToken()
    {
        try { return (Environment.GetEnvironmentVariable("SM_TOKEN") ?? "").Trim(); }
        catch { return ""; }
    }

    public static Dictionary<string, object> HttpJson(string method, string url, Dictionary<string, object> body, int timeoutMs, out string error, out int statusCode)
    {
        error = ""; statusCode = 0;
        if (!IsHttpUrl(url)) { error = "未配置有效的 HTTP 地址"; return null; }
        HttpWebRequest req = null;
        try
        {
            UrlPolicy.RequireSafeHttpUrl(url);
            req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = false;
            req.Proxy = UrlPolicy.IsLoopback(url) ? null : WebRequest.DefaultWebProxy;
            req.ContentType = "application/json; charset=utf-8";
            req.Accept = "application/json";
            req.UserAgent = "StudyMoon/10.9";
            if (IsBuiltInGatewayUrl(url)) req.Headers["X-StudyMoon-Token"] = LocalEngineGateway.Token;
            else { string engineToken = ReadEngineToken(); if (engineToken.Length > 0) req.Headers["X-StudyMoon-Token"] = engineToken; }
            if (method == "POST")
            {
                string payload = MiniJson.Write(body ?? new Dictionary<string, object>());
                byte[] bytes = Encoding.UTF8.GetBytes(payload);
                req.ContentLength = bytes.Length;
                using (Stream s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
            }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                statusCode = (int)resp.StatusCode;
                string text = ReadResponse(resp);
                Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(text));
                if (d == null) { error = "返回内容不是 JSON 对象"; return null; }
                return d;
            }
        }
        catch (WebException we)
        {
            try
            {
                if (we.Response is HttpWebResponse)
                {
                    HttpWebResponse hr = (HttpWebResponse)we.Response;
                    statusCode = (int)hr.StatusCode;
                    string bodyText = ReadResponse(hr);
                    Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(bodyText));
                    if (d != null && d.ContainsKey("error")) error = Convert.ToString(d["error"], CultureInfo.InvariantCulture);
                }
            }
            catch { }
            if (error.Length == 0) error = we.Message;
            return null;
        }
        catch (Exception ex) { error = ex.Message; return null; }
    }

    // ---------------------------------------------------------------- V10.5-M engine result cache
    // 对相同 URL + 请求体（OCR 图片 / 题目文本 / 手写笔迹 / 嵌入文本）的重复调用直接复用结果，
    // 失败与超时不缓存；每次命中记录节省耗时，供设置页识别中心展示与清理。
    const int CacheTtlMs = 15 * 60 * 1000;
    const int CacheMaxEntries = 96;
    const long CacheMaxBytes = 64L * 1024 * 1024;
    const int CacheMaxPayloadChars = 16 * 1024 * 1024;
    class CacheEntry { public string key, label; public Dictionary<string, object> value; public long expiresAt, savedMs, size; }
    static readonly object CacheLock = new object();
    static readonly Dictionary<string, CacheEntry> Cache = new Dictionary<string, CacheEntry>();
    static long CacheHits = 0, CacheMisses = 0, CacheSavedMs = 0, CacheEvictions = 0, CacheBytes = 0;

    static string HashKey(string url, string payload)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes((url ?? "") + "\n" + (payload ?? "")));
            return Convert.ToBase64String(h);
        }
    }

    static void CacheEvictLocked()
    {
        long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;
        List<string> expired = new List<string>();
        foreach (KeyValuePair<string, CacheEntry> kv in Cache) if (kv.Value.expiresAt <= now) expired.Add(kv.Key);
        foreach (string k in expired) { CacheBytes -= Cache[k].size; Cache.Remove(k); }
        while ((Cache.Count > CacheMaxEntries || CacheBytes > CacheMaxBytes) && Cache.Count > 0)
        {
            string oldestKey = null; long oldest = long.MaxValue;
            foreach (KeyValuePair<string, CacheEntry> kv in Cache)
            {
                long used = kv.Value.expiresAt - CacheTtlMs;
                if (used < oldest) { oldest = used; oldestKey = kv.Key; }
            }
            if (oldestKey == null) break;
            CacheBytes -= Cache[oldestKey].size; Cache.Remove(oldestKey); CacheEvictions++;
        }
    }

    public static Dictionary<string, object> CacheStats()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        lock (CacheLock)
        {
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;
            List<string> expired = new List<string>();
            foreach (KeyValuePair<string, CacheEntry> kv in Cache) if (kv.Value.expiresAt <= now) expired.Add(kv.Key);
            foreach (string k in expired) { CacheBytes -= Cache[k].size; Cache.Remove(k); }
            long total = CacheHits + CacheMisses;
            m["ok"] = true; m["entries"] = (long)Cache.Count; m["hits"] = CacheHits; m["misses"] = CacheMisses;
            m["hitRate"] = total > 0 ? Math.Round((double)CacheHits / total, 3) : 0.0;
            m["savedMs"] = CacheSavedMs; m["evictions"] = CacheEvictions;
            m["usedBytes"] = CacheBytes; m["usedMB"] = Math.Round((double)CacheBytes / (1024 * 1024), 2);
            m["ttlMin"] = (long)(CacheTtlMs / 60000); m["maxEntries"] = (long)CacheMaxEntries; m["maxMB"] = (long)(CacheMaxBytes / (1024 * 1024));
            m["info"] = Cache.Count > 0
                ? "已缓存 " + Cache.Count + " 个引擎结果，命中 " + CacheHits + " 次，节省约 " + (CacheSavedMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " 秒"
                : "暂无缓存结果；重复识别同一图片 / 题目 / 笔迹时会自动复用";
        }
        return m;
    }

    public static Dictionary<string, object> ClearCache()
    {
        lock (CacheLock)
        {
            Cache.Clear(); CacheBytes = 0; CacheEvictions = 0;
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["ok"] = true; m["cleared"] = true; m["info"] = "已清空外部引擎结果缓存";
            return m;
        }
    }

    static Dictionary<string, object> CloneObj(Dictionary<string, object> d)
    {
        if (d == null) return null;
        return MiniJson.Obj(MiniJson.TryParse(MiniJson.Write(d)));
    }

    static Dictionary<string, object> HttpJsonCached(string label, string method, string url, Dictionary<string, object> body, int timeoutMs, out string error, out int statusCode, out bool cached)
    {
        cached = false;
        error = ""; statusCode = 0;
        string payload = method == "POST" ? MiniJson.Write(body ?? new Dictionary<string, object>()) : "";
        bool cacheable = method == "POST" && payload.Length > 0 && payload.Length <= CacheMaxPayloadChars;
        string key = cacheable ? HashKey(url, payload) : "";
        long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;
        if (cacheable)
        {
            lock (CacheLock)
            {
                CacheEntry hit;
                if (Cache.TryGetValue(key, out hit))
                {
                    if (hit.expiresAt > now)
                    {
                        CacheHits++; CacheSavedMs += hit.savedMs;
                        cached = true;
                        return CloneObj(hit.value);
                    }
                    CacheBytes -= hit.size; Cache.Remove(key);
                }
            }
        }
        Stopwatch sw = Stopwatch.StartNew();
        Dictionary<string, object> d = HttpJson(method, url, body, timeoutMs, out error, out statusCode);
        sw.Stop();
        if (d == null)
        {
            if (cacheable) lock (CacheLock) { CacheMisses++; }
            return null;
        }
        bool ok = !(d.ContainsKey("ok") && d["ok"] is bool && !(bool)d["ok"]);
        if (cacheable && ok)
        {
            lock (CacheLock)
            {
                CacheMisses++;
                CacheEntry entry = new CacheEntry();
                entry.key = key; entry.label = label; entry.value = CloneObj(d); entry.expiresAt = now + CacheTtlMs;
                entry.savedMs = Math.Max(1, sw.ElapsedMilliseconds); entry.size = payload.Length + (long)Math.Max(64, entry.value != null ? MiniJson.Write(entry.value).Length : 64);
                if (CacheBytes + entry.size > CacheMaxBytes) CacheEvictLocked();
                Cache[key] = entry; CacheBytes += entry.size;
                CacheEvictLocked();
            }
        }
        return d;
    }

    public static Dictionary<string, object> Probe(StudyStore store, string key, string urlOverride)
    {
        string rawUrl = (urlOverride ?? "").Trim();
        if (rawUrl.Length == 0) rawUrl = Url(RecognitionPolicy.Load(store), key);
        string url = ResolveUrl(rawUrl, key);
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = false; res["key"] = key; res["label"] = LabelFor(key); res["url"] = url; res["configuredUrl"] = rawUrl;
        if (url.Length == 0) { res["error"] = "尚未配置该引擎地址"; return res; }
        if (!IsHttpUrl(url)) { res["error"] = "地址必须以 http:// 或 https:// 开头"; return res; }
        Stopwatch sw = Stopwatch.StartNew();
        string err; int code;
        Dictionary<string, object> d = HttpJson("GET", url, null, 4500, out err, out code);
        sw.Stop();
        res["latencyMs"] = (long)sw.ElapsedMilliseconds; res["statusCode"] = (long)code;
        if (d == null) { res["error"] = err.Length > 0 ? err : "无法连接外部引擎"; return res; }
        bool ok = !d.ContainsKey("ok") || (d["ok"] is bool ? (bool)d["ok"] : true);
        res["ok"] = ok;
        if (d.ContainsKey("engine")) res["engine"] = d["engine"];
        if (d.ContainsKey("version")) res["engineVersion"] = d["version"];
        if (d.ContainsKey("features")) res["features"] = d["features"];
        if (d.ContainsKey("capabilities")) res["capabilities"] = d["capabilities"];
        if (d.ContainsKey("providers")) res["providers"] = d["providers"];
        if (d.ContainsKey("models")) res["models"] = d["models"];
        if (d.ContainsKey("mode")) res["engineMode"] = d["mode"];
        if (d.ContainsKey("catalog")) res["catalog"] = d["catalog"];
        if (d.ContainsKey("profiles")) res["profiles"] = d["profiles"];
        if (d.ContainsKey("readiness")) res["readiness"] = d["readiness"];
        if (d.ContainsKey("recommendedProfile")) res["recommendedProfile"] = d["recommendedProfile"];
        if (d.ContainsKey("recommendedReason")) res["recommendedReason"] = d["recommendedReason"];
        if (d.ContainsKey("providers")) res["providers"] = d["providers"];
        if (!ok) res["error"] = d.ContainsKey("error") ? Convert.ToString(d["error"], CultureInfo.InvariantCulture) : "外部引擎返回 ok=false";
        return res;
    }

    public static Dictionary<string, object> Ocr(StudyStore store, string imageBase64, string mode, int timeoutMs)
    {
        RecognitionPolicy p = RecognitionPolicy.Load(store);
        string url = Url(p, "ocr");
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = false; res["engine"] = "external-ocr";
        if (url.Length == 0) { res["error"] = "未配置外部 OCR 地址"; return res; }
        Dictionary<string, object> body = new Dictionary<string, object>();
        body["imageBase64"] = imageBase64 ?? ""; body["mode"] = mode ?? p.Mode;
        body["wantLines"] = true; body["preprocess"] = true;
        // V11.5：缓存键纳入识别档位与全局公式开关，避免用户改设置后命中旧策略缓存
        body["_policy"] = p.Mode + "|" + (p.GlobalFormula ? "g" : "n") + "|" + (p.NormalizeLatex ? "z" : "p");
        string err; int code; Stopwatch sw = Stopwatch.StartNew();
        bool cached; Dictionary<string, object> d = HttpJsonCached("ocr", "POST", url, body, timeoutMs, out err, out code, out cached);
        sw.Stop();
        res["latencyMs"] = (long)sw.ElapsedMilliseconds; res["statusCode"] = (long)code;
        if (d == null) { res["error"] = err; return res; } res["cached"] = cached;
        if (d.ContainsKey("ok") && d["ok"] is bool && !(bool)d["ok"]) { res["error"] = d.ContainsKey("error") ? Convert.ToString(d["error"], CultureInfo.InvariantCulture) : "外部 OCR 失败"; return res; }
        string text = d.ContainsKey("text") ? Convert.ToString(d["text"], CultureInfo.InvariantCulture) : "";
        if (text == null) text = "";
        res["ok"] = true; res["text"] = text; res["raw"] = d.ContainsKey("raw") ? d["raw"] : text;
        res["confidence"] = d.ContainsKey("confidence") ? d["confidence"] : 0.90;
        res["boxes"] = d.ContainsKey("boxes") ? d["boxes"] : new List<object>();
        res["lines"] = d.ContainsKey("lines") ? d["lines"] : new List<object>();
        res["tables"] = d.ContainsKey("tables") ? d["tables"] : new List<object>();
        if (d.ContainsKey("engine")) res["engine"] = d["engine"];
        if (d.ContainsKey("model")) res["model"] = d["model"];
        if (d.ContainsKey("preprocessed")) res["preprocessed"] = d["preprocessed"];
        if (d.ContainsKey("engines")) res["engines"] = d["engines"];
        if (d.ContainsKey("fusion")) res["fusion"] = d["fusion"];
        if (d.ContainsKey("note")) res["note"] = d["note"];
        return res;
    }

    public static Dictionary<string, object> Layout(StudyStore store, string text, int timeoutMs)
    {
        return Layout(store, text, null, timeoutMs);
    }

    public static Dictionary<string, object> Layout(StudyStore store, string text, List<object> boxes, int timeoutMs)
    {
        RecognitionPolicy p = RecognitionPolicy.Load(store);
        string url = Url(p, "layout");
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = false; res["engine"] = "external-layout";
        if (url.Length == 0) { res["error"] = "未配置版面引擎地址"; return res; }
        Dictionary<string, object> body = new Dictionary<string, object>();
        body["text"] = text ?? "";
        if (boxes != null && boxes.Count > 0) body["boxes"] = boxes;
        body["_policy"] = p.Mode + "|" + (p.GlobalFormula ? "g" : "n") + "|" + (p.NormalizeLatex ? "z" : "p");
        string err; int code;
        bool cached; Dictionary<string, object> d = HttpJsonCached("layout", "POST", url, body, timeoutMs, out err, out code, out cached);
        if (d == null) { res["error"] = err; return res; } res["cached"] = cached;
        if (d.ContainsKey("ok") && d["ok"] is bool && !(bool)d["ok"]) { res["error"] = d.ContainsKey("error") ? Convert.ToString(d["error"], CultureInfo.InvariantCulture) : "版面引擎失败"; return res; }
        res["ok"] = true;
        foreach (KeyValuePair<string, object> kv in d) if (!res.ContainsKey(kv.Key)) res[kv.Key] = kv.Value;
        return res;
    }

    public static Dictionary<string, object> Formula(StudyStore store, string imageBase64, string text, int timeoutMs)
    {
        RecognitionPolicy p = RecognitionPolicy.Load(store);
        string url = Url(p, "formula");
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = false; res["engine"] = "external-formula";
        if (url.Length == 0) { res["error"] = "未配置公式识别引擎地址"; return res; }
        Dictionary<string, object> body = new Dictionary<string, object>();
        body["imageBase64"] = imageBase64 ?? ""; body["text"] = text ?? "";
        body["_policy"] = p.Mode + "|" + (p.GlobalFormula ? "g" : "n") + "|" + (p.NormalizeLatex ? "z" : "p");
        string err; int code;
        bool cached; Dictionary<string, object> d = HttpJsonCached("formula", "POST", url, body, timeoutMs, out err, out code, out cached);
        if (d == null) { res["error"] = err; return res; } res["cached"] = cached;
        if (d.ContainsKey("ok") && d["ok"] is bool && !(bool)d["ok"]) { res["error"] = d.ContainsKey("error") ? Convert.ToString(d["error"], CultureInfo.InvariantCulture) : "公式引擎失败"; return res; }
        res["ok"] = true;
        res["formulas"] = d.ContainsKey("formulas") ? d["formulas"] : new List<object>();
        if (d.ContainsKey("engine")) res["engine"] = d["engine"];
        if (d.ContainsKey("model")) res["model"] = d["model"];
        if (d.ContainsKey("text")) res["text"] = d["text"];
        if (d.ContainsKey("note")) res["note"] = d["note"];
        return res;
    }

    public static Dictionary<string, object> Handwriting(StudyStore store, string imageBase64, List<object> strokes, Dictionary<string, object> bounds, int timeoutMs)
    {
        RecognitionPolicy p = RecognitionPolicy.Load(store);
        string url = Url(p, "handwriting");
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = false; res["engine"] = "external-handwriting";
        if (url.Length == 0) { res["error"] = "未配置手写识别引擎地址"; return res; }
        Dictionary<string, object> body = new Dictionary<string, object>();
        body["imageBase64"] = imageBase64 ?? ""; body["strokes"] = strokes ?? new List<object>(); body["bounds"] = bounds ?? new Dictionary<string, object>();
        body["_policy"] = p.Mode + "|" + (p.GlobalFormula ? "g" : "n") + "|" + (p.NormalizeLatex ? "z" : "p");
        string err; int code;
        bool cached; Dictionary<string, object> d = HttpJsonCached("handwriting", "POST", url, body, timeoutMs, out err, out code, out cached);
        if (d == null) { res["error"] = err; return res; } res["cached"] = cached;
        if (d.ContainsKey("ok") && d["ok"] is bool && !(bool)d["ok"]) { res["error"] = d.ContainsKey("error") ? Convert.ToString(d["error"], CultureInfo.InvariantCulture) : "手写引擎失败"; return res; }
        foreach (KeyValuePair<string, object> kv in d) if (!res.ContainsKey(kv.Key)) res[kv.Key] = kv.Value;
        if (d.ContainsKey("engine") && d["engine"] != null) res["engine"] = d["engine"];
        res["ok"] = true;
        return res;
    }

    public static Dictionary<string, object> Embed(StudyStore store, string text, int timeoutMs, out string error)
    {
        error = "";
        RecognitionPolicy p = RecognitionPolicy.Load(store);
        string url = Url(p, "embed");
        if (!p.ExternalEmbedConfigured || url.Length == 0) { error = "未配置向量引擎"; return null; }
        Dictionary<string, object> body = new Dictionary<string, object>();
        body["text"] = text ?? "";
        body["_policy"] = p.Mode + "|" + (p.GlobalFormula ? "g" : "n") + "|" + (p.NormalizeLatex ? "z" : "p");
        int code;
        bool cached; Dictionary<string, object> d = HttpJsonCached("embed", "POST", url, body, timeoutMs, out error, out code, out cached);
        if (d == null) return null; d["cached"] = cached;
        if (d.ContainsKey("ok") && d["ok"] is bool && !(bool)d["ok"]) { error = d.ContainsKey("error") ? Convert.ToString(d["error"], CultureInfo.InvariantCulture) : "向量引擎失败"; return null; }
        return d;
    }
}