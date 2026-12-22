using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

/// <summary>
/// V10.0 unified AI bridge (B 方案): local Ollama / LM Studio, OpenAI-compatible custom API,
/// offline / copy-bridge modes. All network calls are explicit user actions; nothing is sent
/// unless a real provider is selected. Supports SSE / NDJSON streaming and cancellation.
/// </summary>
static class AiBridge
{
    class Endpoint
    {
        public string Mode = "offline";
        public string ProviderId = "offline";
        public string ProviderName = "离线（本地整理）";
        public string Kind = "offline"; // ollama | openai | manual | offline
        public string BaseUrl = "";
        public string ApiKey = "";
        public string Model = "";
        public bool Local = true;
        public bool Paid = false;
        public string CostLabel = "免费 · 本地";
        public string CostHint = "不联网，不产生费用";
    }

    static readonly object gate = new object();
    static readonly Dictionary<string, bool> cancelled = new Dictionary<string, bool>();
    static readonly Dictionary<string, HttpWebRequest> active = new Dictionary<string, HttpWebRequest>();

    static AiBridge()
    {
        // V10.9-M：仅启用 TLS 1.2+，禁用已过时的 TLS 1.0/1.1
        try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
    }

    static string S(Dictionary<string, object> d, string k, string def) { return d != null ? MiniJson.Str(d, k, def) : def; }
    static Dictionary<string, object> Obj(object o) { return MiniJson.Obj(o); }

    static Dictionary<string, object> Err(string msg)
    {
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["ok"] = false; d["error"] = msg; return d;
    }

    static string TrimUrl(string s)
    {
        s = (s ?? "").Trim().TrimEnd('/');
        return s;
    }

    static string OllamaBase(string s)
    {
        s = TrimUrl(s);
        if (s.EndsWith("/api/tags", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - "/api/tags".Length);
        if (s.EndsWith("/api/chat", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - "/api/chat".Length);
        if (s.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 3);
        return TrimUrl(s);
    }

    static string DefaultBase(string mode)
    {
        switch (mode)
        {
            case "ollama": return "http://127.0.0.1:11434";
            case "lmstudio": return "http://127.0.0.1:1234/v1";
            case "ark": return "https://ark.cn-beijing.volces.com/api/v3";
            case "deepseek": return "https://api.deepseek.com";
            default: return "";
        }
    }

    static string DefaultModel(string mode)
    {
        switch (mode)
        {
            case "ollama": return "qwen2.5:7b";
            case "lmstudio": return "local-model";
            case "ark": return "doubao-1-5-pro-32k";
            case "deepseek": return "deepseek-flash";
            default: return "";
        }
    }

    static string ModeName(string id)
    {
        switch (id)
        {
            case "auto": return "自动（推荐）";
            case "ark": return "豆包 · 火山方舟";
            case "manual": return "豆包工作（复制桥接）";
            case "deepseek": return "DeepSeek";
            case "ollama": return "Ollama 本地";
            case "lmstudio": return "LM Studio 本地";
            case "custom": return "自定义接口";
            case "offline": return "离线（本地整理）";
            default: return id;
        }
    }

    static string OpenAiBase(string baseUrl, string mode)
    {
        string b = TrimUrl(baseUrl);
        if (b.Length == 0) b = TrimUrl(DefaultBase(mode));
        if (b.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) return b.Substring(0, b.Length - "/chat/completions".Length);
        if (b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) || b.EndsWith("/api/v3", StringComparison.OrdinalIgnoreCase)
            || b.EndsWith("/api/v1", StringComparison.OrdinalIgnoreCase) || b.Contains("/openai/v1")) return b;
        return b + "/v1";
    }

    static bool IsLocalUrl(string url)
    {
        // V10.9-M：严格按 URI 主机判断回环地址，避免 https://evil/?127.0.0.1 被误判为本机
        return UrlPolicy.IsLoopback(url);
    }

    static Endpoint EndpointFromConfig(string mode, Dictionary<string, object> saved, Dictionary<string, object> draft, string modelOverride)
    {
        Endpoint ep = new Endpoint();
        ep.Mode = string.IsNullOrEmpty(mode) ? "auto" : mode;
        ep.ProviderId = ep.Mode;
        ep.ProviderName = ModeName(ep.Mode);
        if (ep.Mode == "manual") { ep.Kind = "manual"; ep.Local = false; ep.CostLabel = "复制桥接 · 不产生费用"; ep.CostHint = "只准备提示词，由你手动复制到其它模型"; return ep; }
        if (ep.Mode == "offline" || ep.Mode == "auto") { ep.Kind = "offline"; ep.CostLabel = "离线 · 不产生费用"; ep.CostHint = "使用内置规则，不联网"; return ep; }

        Dictionary<string, object> prov = Obj(saved != null && saved.ContainsKey(ep.Mode) ? saved[ep.Mode] : null);
        if (prov == null) prov = new Dictionary<string, object>();
        string baseUrl = TrimUrl(S(draft, "baseUrl", S(prov, "baseUrl", DefaultBase(ep.Mode))));
        string apiKey = S(draft, "apiKey", S(prov, "apiKey", ""));
        string model = S(draft, "model", S(prov, "model", DefaultModel(ep.Mode)));
        if (!string.IsNullOrEmpty(modelOverride)) model = modelOverride;
        ep.BaseUrl = baseUrl; ep.ApiKey = apiKey; ep.Model = model;
        if (ep.Mode == "ollama")
        {
            ep.Kind = "ollama"; ep.ProviderName = "Ollama 本地";
            ep.BaseUrl = OllamaBase(ep.BaseUrl);
            if (ep.BaseUrl.Length == 0) ep.BaseUrl = DefaultBase("ollama");
            ep.Local = IsLocalUrl(ep.BaseUrl); ep.Paid = false;
            ep.CostLabel = ep.Local ? "免费 · 本地模型" : "自建/远程 Ollama";
            ep.CostHint = ep.Local ? "请求只发往本机 Ollama，不联网" : "请求发往自定义的 Ollama 地址";
        }
        else
        {
            ep.Kind = "openai";
            ep.ProviderName = ModeName(ep.Mode);
            if (ep.Mode == "lmstudio") { ep.ProviderName = "LM Studio 本地"; ep.BaseUrl = OpenAiBase(ep.BaseUrl, "lmstudio"); }
            else if (ep.Mode == "custom") { ep.BaseUrl = OpenAiBase(ep.BaseUrl, "custom"); ep.ProviderName = "自定义接口"; }
            else if (ep.Mode == "ark") ep.BaseUrl = OpenAiBase(ep.BaseUrl, "ark");
            else if (ep.Mode == "deepseek")
            {
                // Official DeepSeek endpoint: tolerate legacy/invalid paths such as /flash or /v1 saved by older builds.
                string b = TrimUrl(ep.BaseUrl);
                if (b.Length == 0 || b.IndexOf("api.deepseek.com", StringComparison.OrdinalIgnoreCase) >= 0)
                    ep.BaseUrl = "https://api.deepseek.com";
                else ep.BaseUrl = OpenAiBase(b, "deepseek");
            }
            ep.Local = IsLocalUrl(ep.BaseUrl);
            ep.Paid = !ep.Local && (ep.Mode == "ark" || ep.Mode == "deepseek" || ep.Mode == "custom");
            ep.CostLabel = ep.Local ? "免费 · 本地模型" : (ep.Mode == "ark" || ep.Mode == "deepseek" ? "按量计费 · 云端 API" : "自定义接口 · 可能计费");
            ep.CostHint = ep.Local ? "请求只发往本机服务，不联网" : "请求会发送到云端接口，可能产生费用";
        }
        return ep;
    }

    // ---------------- HTTP helpers ----------------

    static string GetJson(string url, string apiKey, int timeoutMs)
    {
        UrlPolicy.RequireSafeHttpUrl(url);
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = "GET";
        req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs;
        req.AllowAutoRedirect = false;
        req.Proxy = IsLocalUrl(url) ? null : WebRequest.DefaultWebProxy;
        req.UserAgent = "StudyMoon-V10/1.0";
        if (!string.IsNullOrEmpty(apiKey)) req.Headers["Authorization"] = "Bearer " + apiKey;
        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
        using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
        {
            char[] buf = new char[8192];
            StringBuilder sb = new StringBuilder();
            int n;
            while ((n = sr.Read(buf, 0, buf.Length)) > 0)
            {
                if (sb.Length + n > 4 * 1024 * 1024) throw new InvalidDataException("模型服务返回内容过大");
                sb.Append(buf, 0, n);
            }
            return sb.ToString();
        }
    }

    static string ReadErrorBody(WebException we)
    {
        try
        {
            if (we.Response == null)
            {
                if (we.Status == WebExceptionStatus.ConnectFailure) return "无法连接模型服务，请检查网络、接口地址或本地服务是否已启动";
                if (we.Status == WebExceptionStatus.Timeout) return "请求超时，请检查网络或稍后重试";
                return we.Message;
            }
            using (StreamReader sr = new StreamReader(we.Response.GetResponseStream(), Encoding.UTF8))
            {
                string body = sr.ReadToEnd();
                if (body.Length > 600) body = body.Substring(0, 600);
                // Prefer a concise upstream error.message over raw JSON.
                Dictionary<string, object> d = Obj(MiniJson.TryParse(body));
                if (d != null && d.ContainsKey("error"))
                {
                    Dictionary<string, object> err = Obj(d["error"]);
                    string em = err != null ? S(err, "message", "") : Convert.ToString(d["error"]);
                    if (!string.IsNullOrEmpty(em)) return em;
                }
                if (d != null && d.ContainsKey("message")) { string mm = S(d, "message", ""); if (mm.Length > 0) return mm; }
                return body.Length > 0 ? body : we.Message;
            }
        }
        catch { return we.Message; }
    }

    static List<string> ModelsOllama(string baseUrl, int timeoutMs, out string error)
    {
        error = "";
        List<string> list = new List<string>();
        try
        {
            string json = GetJson(OllamaBase(baseUrl) + "/api/tags", "", timeoutMs);
            Dictionary<string, object> d = Obj(MiniJson.TryParse(json));
            List<object> models = d != null && d.ContainsKey("models") ? d["models"] as List<object> : null;
            if (models != null)
                foreach (object o in models)
                {
                    Dictionary<string, object> m = Obj(o);
                    string name = S(m, "name", S(m, "model", ""));
                    if (name.Length > 0) list.Add(name);
                }
        }
        catch (WebException we) { error = we.Status == WebExceptionStatus.ConnectFailure ? "无法连接 Ollama（请确认已启动 ollama serve）" : ReadErrorBody(we); }
        catch (Exception ex) { error = ex.Message; }
        return list;
    }

    static List<string> ModelsOpenAi(string baseUrl, string apiKey, int timeoutMs, out string error)
    {
        error = "";
        List<string> list = new List<string>();
        try
        {
            string json = GetJson(OpenAiBase(baseUrl, "custom") + "/models", apiKey, timeoutMs);
            Dictionary<string, object> d = Obj(MiniJson.TryParse(json));
            List<object> data = d != null && d.ContainsKey("data") ? d["data"] as List<object> : null;
            if (data != null)
                foreach (object o in data)
                {
                    Dictionary<string, object> m = Obj(o);
                    string id = S(m, "id", "");
                    if (id.Length > 0) list.Add(id);
                }
            if (list.Count == 0 && d != null && d.ContainsKey("models"))
            {
                List<object> ms = d["models"] as List<object>;
                if (ms != null) foreach (object o in ms)
                {
                    Dictionary<string, object> m = Obj(o);
                    string id = S(m, "name", S(m, "id", ""));
                    if (id.Length > 0) list.Add(id);
                }
            }
        }
        catch (WebException we) { error = we.Status == WebExceptionStatus.ConnectFailure ? "无法连接 " + OpenAiBase(baseUrl, "custom") : ReadErrorBody(we); }
        catch (Exception ex) { error = ex.Message; }
        return list;
    }

    // ---------------- status / models / test ----------------

    class Probe
    {
        public List<string> Models = new List<string>();
        public string Error = "";
        readonly string baseUrl, apiKey; readonly bool ollama; readonly int timeout;
        public Probe(string baseUrl, string apiKey, bool ollama, int timeout) { this.baseUrl = baseUrl; this.apiKey = apiKey; this.ollama = ollama; this.timeout = timeout; }
        public void Run()
        {
            if (ollama) Models = ModelsOllama(baseUrl, timeout, out Error);
            else Models = ModelsOpenAi(baseUrl, apiKey, timeout, out Error);
        }
    }

    public static Dictionary<string, object> Status(StudyStore store, Dictionary<string, object> draft)
    {
        Dictionary<string, object> ai = store.LoadAi();
        Dictionary<string, object> providers = Obj(ai.ContainsKey("providers") ? ai["providers"] : null);
        Dictionary<string, object> ollamaProv = Obj(providers != null && providers.ContainsKey("ollama") ? providers["ollama"] : null);
        Dictionary<string, object> lmProv = Obj(providers != null && providers.ContainsKey("lmstudio") ? providers["lmstudio"] : null);
        string oBase = OllamaBase(S(draft, "ollamaBase", S(ollamaProv, "baseUrl", DefaultBase("ollama"))));
        string lBase = OpenAiBase(S(draft, "lmstudioBase", S(lmProv, "baseUrl", DefaultBase("lmstudio"))), "lmstudio");
        // Probe local services in parallel so the settings panel and status strip refresh quickly (max ~0.9s).
        Probe po = new Probe(oBase, "", true, 900);
        Probe pl = new Probe(lBase, S(lmProv, "apiKey", ""), false, 900);
        Thread t1 = new Thread(po.Run); Thread t2 = new Thread(pl.Run);
        t1.IsBackground = true; t2.IsBackground = true;
        t1.Start(); t2.Start();
        t1.Join(1400); t2.Join(1400);
        List<string> oModels = po.Models; string errO = po.Error;
        List<string> lModels = pl.Models; string errL = pl.Error;

        Dictionary<string, object> o = new Dictionary<string, object>();
        o["reachable"] = oModels.Count > 0; o["baseUrl"] = oBase; o["models"] = ToObjList(oModels); o["error"] = oModels.Count > 0 ? "" : errO;
        Dictionary<string, object> l = new Dictionary<string, object>();
        l["reachable"] = lModels.Count > 0; l["baseUrl"] = lBase; l["models"] = ToObjList(lModels); l["error"] = lModels.Count > 0 ? "" : errL;

        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true;
        res["ollama"] = o; res["lmstudio"] = l;
        res["savedMode"] = S(ai, "mode", "manual");
        res["savedModeTitle"] = S(ai, "modeTitle", ModeName(S(ai, "mode", "manual")));
        res["hasLocal"] = oModels.Count > 0 || lModels.Count > 0;
        // Snapshot of resolver result for saved mode
        Endpoint ep = ResolveSaved(ai, null, null);
        res["active"] = EpMap(ep);
        return res;
    }

    static List<object> ToObjList(List<string> list)
    {
        List<object> l = new List<object>();
        foreach (string s in list) l.Add(s);
        return l;
    }

    static Dictionary<string, object> EpMap(Endpoint ep)
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["mode"] = ep.Mode; m["providerId"] = ep.ProviderId; m["provider"] = ep.ProviderName;
        m["kind"] = ep.Kind; m["model"] = ep.Model; m["baseUrl"] = ep.BaseUrl;
        m["local"] = ep.Local; m["paid"] = ep.Paid; m["cost"] = ep.CostLabel; m["costHint"] = ep.CostHint;
        return m;
    }

    public static Dictionary<string, object> FetchModels(StudyStore store, Dictionary<string, object> draft)
    {
        Dictionary<string, object> ai = store.LoadAi();
        string mode = S(draft, "mode", S(ai, "mode", "offline"));
        Dictionary<string, object> providers = Obj(ai.ContainsKey("providers") ? ai["providers"] : null);
        if (mode == "auto")
        {
            // auto: report every detected local model list flattened
            List<object> all = new List<object>();
            string e1, e2;
            List<string> om = ModelsOllama(DefaultBase("ollama"), 900, out e1);
            List<string> lm = ModelsOpenAi(DefaultBase("lmstudio"), "", 900, out e2);
            foreach (string s in om) all.Add(s);
            foreach (string s in lm) all.Add(s);
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["ok"] = all.Count > 0; r["models"] = all;
            if (all.Count == 0) r["error"] = "未检测到本地模型服务（Ollama / LM Studio）。请先启动本地服务或手动填写模型名称。";
            return r;
        }
        if (mode == "manual" || mode == "offline") { Dictionary<string, object> r = new Dictionary<string, object>(); r["ok"] = true; r["models"] = new List<object>(); return r; }
        Dictionary<string, object> prov = Obj(providers != null && providers.ContainsKey(mode) ? providers[mode] : null);
        Endpoint ep = EndpointFromConfig(mode, providers != null && providers.ContainsKey(mode) ? prov : null, draft, null);
        string err = ""; List<string> models;
        if (ep.Kind == "ollama") models = ModelsOllama(ep.BaseUrl, 4000, out err);
        else models = ModelsOpenAi(ep.BaseUrl, ep.ApiKey, 6000, out err);
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = models.Count > 0; res["models"] = ToObjList(models); res["provider"] = ep.ProviderName; res["error"] = err;
        return res;
    }

    public static Dictionary<string, object> Test(StudyStore store, Dictionary<string, object> draft)
    {
        Dictionary<string, object> modelsRes = FetchModels(store, draft);
        Dictionary<string, object> res = new Dictionary<string, object>();
        bool ok = modelsRes.ContainsKey("ok") && Convert.ToBoolean(modelsRes["ok"]);
        res["ok"] = ok;
        List<object> models = modelsRes.ContainsKey("models") ? modelsRes["models"] as List<object> : null;
        if (ok) res["info"] = "连接成功：" + S(modelsRes, "provider", S(draft, "mode", "模型")) + "，发现 " + (models != null ? models.Count : 0) + " 个模型";
        else res["info"] = "连接失败：" + S(modelsRes, "error", "未检测到可用模型");
        res["models"] = models ?? new List<object>();
        return res;
    }

    // ---------------- endpoint resolution for saved config ----------------

    static Endpoint ResolveSaved(Dictionary<string, object> ai, string modeOverride, string modelOverride)
    {
        string mode = string.IsNullOrEmpty(modeOverride) ? S(ai, "mode", "manual") : modeOverride;
        Dictionary<string, object> providers = Obj(ai != null && ai.ContainsKey("providers") ? ai["providers"] : null);
        if (mode == "auto")
        {
            // Prefer local services first. If a local service is reachable, use it (never silently sends to a paid API).
            string err;
            string oBase = DefaultBase("ollama");
            Dictionary<string, object> op = Obj(providers != null && providers.ContainsKey("ollama") ? providers["ollama"] : null);
            if (op != null && S(op, "baseUrl", "").Length > 0) oBase = OllamaBase(S(op, "baseUrl", oBase));
            List<string> om = ModelsOllama(oBase, 800, out err);
            if (om.Count > 0)
            {
                Endpoint ep = EndpointFromConfig("ollama", providers, null, modelOverride);
                if (ep.Model.Length == 0) ep.Model = om[0];
                return ep;
            }
            string lBase = DefaultBase("lmstudio");
            Dictionary<string, object> lp = Obj(providers != null && providers.ContainsKey("lmstudio") ? providers["lmstudio"] : null);
            if (lp != null && S(lp, "baseUrl", "").Length > 0) lBase = S(lp, "baseUrl", lBase);
            List<string> lm = ModelsOpenAi(lBase, lp != null ? S(lp, "apiKey", "") : "", 800, out err);
            if (lm.Count > 0)
            {
                Endpoint ep = EndpointFromConfig("lmstudio", providers, null, modelOverride);
                if (ep.Model.Length == 0) ep.Model = lm[0];
                return ep;
            }
            // Next: configured custom local endpoint (reachable and no key / local URL)
            foreach (string id in new string[] { "custom", "deepseek", "ark" })
            {
                Dictionary<string, object> p = Obj(providers != null && providers.ContainsKey(id) ? providers[id] : null);
                if (p == null) continue;
                string baseUrl = S(p, "baseUrl", "");
                string apiKey = S(p, "apiKey", "");
                if (baseUrl.Length == 0) continue;
                if ((id == "deepseek" || id == "ark") && apiKey.Length == 0) continue;
                Endpoint ep = EndpointFromConfig(id, providers, null, modelOverride);
                return ep;
            }
            Endpoint off = new Endpoint(); off.Mode = "offline"; off.ProviderId = "offline"; off.Kind = "offline"; off.ProviderName = "离线（本地整理）";
            return off;
        }
        if (mode == "manual" || mode == "offline")
        {
            Endpoint ep = new Endpoint(); ep.Mode = mode; ep.ProviderId = mode; ep.Kind = mode; ep.ProviderName = ModeName(mode);
            return ep;
        }
        Dictionary<string, object> prov = Obj(providers != null && providers.ContainsKey(mode) ? providers[mode] : null);
        return EndpointFromConfig(mode, providers, null, string.IsNullOrEmpty(modelOverride) ? null : modelOverride);
    }

    static string TaskModel(Dictionary<string, object> ai, string providerKey, string task, string fallback)
    {
        Dictionary<string, object> tm = Obj(ai != null && ai.ContainsKey("taskModels") ? ai["taskModels"] : null);
        if (tm == null) return fallback;
        // Preferred layout: taskModels[providerId] = { chat, solve, organize, vision, tag }
        Dictionary<string, object> pd = Obj(tm.ContainsKey(providerKey) ? tm[providerKey] : null);
        if (pd != null)
        {
            string m = S(pd, task, "");
            if (m.Length > 0 && m != "auto") return m;
            return fallback;
        }
        // Backward-compatible flat layout taskModels[task] = "model"
        string legacy = S(tm, task, "");
        if (legacy.Length > 0 && legacy != "auto") return legacy;
        return fallback;
    }

    // ---------------- legacy non-stream aiTask ----------------

    public static Dictionary<string, object> Task(StudyStore store, Dictionary<string, object> p)
    {
        Dictionary<string, object> ai = store.LoadAi();
        string task = S(p, "task", "followup");
        string modeOverride = S(p, "mode", "");
        string modelOverride = S(p, "model", "");
        string modelKey = S(p, "modelKey", task);
        Endpoint ep = ResolveSaved(ai, modeOverride.Length > 0 ? modeOverride : null, modelOverride.Length > 0 ? modelOverride : null);
        if (ep.Kind == "manual")
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["ok"] = true; m["manual"] = true; m["provider"] = "豆包工作（复制桥接）";
            m["prompt"] = S(p, "prompt", ""); return m;
        }
        if (ep.Kind == "offline")
        {
            Dictionary<string, object> o = new Dictionary<string, object>();
            o["ok"] = false; o["offline"] = true; o["local"] = true; o["provider"] = "离线（本地整理）";
            o["error"] = S(ai, "mode", "offline") == "auto" ? "未检测到可用的本地模型服务" : ""; return o;
        }
        if (string.IsNullOrEmpty(modelOverride)) ep.Model = TaskModel(ai, ep.Mode, modelKey, ep.Model);
        List<Dictionary<string, object>> messages = BuildMessages(p);
        string error; string text = Complete(ep, messages, null, out error);
        Dictionary<string, object> res = new Dictionary<string, object>();
        if (text == null)
        {
            res["ok"] = false; res["error"] = error; res["provider"] = ep.ProviderName; res["model"] = ep.Model;
            return res;
        }
        res["ok"] = true; res["text"] = text; res["provider"] = ep.ProviderName; res["model"] = ep.Model;
        res["local"] = ep.Local; res["paid"] = ep.Paid; res["cost"] = ep.CostLabel;
        return res;
    }

    static List<Dictionary<string, object>> BuildMessages(Dictionary<string, object> p)
    {
        List<Dictionary<string, object>> messages = new List<Dictionary<string, object>>();
        List<object> raw = p != null && p.ContainsKey("messages") ? p["messages"] as List<object> : null;
        if (raw != null)
        {
            foreach (object o in raw)
            {
                Dictionary<string, object> m = Obj(o);
                if (m != null) messages.Add(m);
            }
        }
        if (messages.Count == 0)
        {
            Dictionary<string, object> sys = new Dictionary<string, object>();
            sys["role"] = "system"; sys["content"] = "你是 StudyMoon 星月助手，用简洁准确的中文回答学习问题，公式使用 LaTeX（$...$ / $$...$$），化学式可使用 mhchem（\\ce{...}）。";
            messages.Add(sys);
            Dictionary<string, object> usr = new Dictionary<string, object>();
            usr["role"] = "user"; usr["content"] = S(p, "question", S(p, "prompt", ""));
            messages.Add(usr);
        }
        return messages;
    }

    // ---------------- streaming chat ----------------

    public static Dictionary<string, object> BeginChat(StudyStore store, Dictionary<string, object> p, WebView2 web)
    {
        Dictionary<string, object> ai = store.LoadAi();
        string requestId = S(p, "requestId", Guid.NewGuid().ToString("N"));
        string task = S(p, "task", "followup");
        string modeOverride = S(p, "mode", "");
        string modelOverride = S(p, "model", "");
        Endpoint ep = ResolveSaved(ai, modeOverride.Length > 0 ? modeOverride : null, modelOverride.Length > 0 ? modelOverride : null);
        if (ep.Kind == "manual" || ep.Kind == "offline")
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["ok"] = false; m["streaming"] = false; m["requestId"] = requestId;
            m["manual"] = ep.Kind == "manual"; m["offline"] = ep.Kind == "offline"; m["local"] = ep.Kind == "offline";
            m["provider"] = ep.ProviderName; m["error"] = ep.Kind == "offline" ? "当前没有可用的在线模型，已使用离线本地整理" : "";
            m["prompt"] = S(p, "prompt", "");
            return m;
        }
        if (string.IsNullOrEmpty(modelOverride)) ep.Model = TaskModel(ai, ep.Mode, S(p, "modelKey", task), ep.Model);
        if (string.IsNullOrEmpty(ep.Model))
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["ok"] = false; m["streaming"] = false; m["requestId"] = requestId; m["offline"] = true; m["local"] = true;
            m["provider"] = ep.ProviderName; m["error"] = "尚未选择模型，请先在 AI 设置中拉取并选择模型"; return m;
        }
        List<Dictionary<string, object>> messages = BuildMessages(p);
        lock (gate) { cancelled[requestId] = false; }
        Thread t = new Thread(delegate()
        {
            try { RunStream(ep, messages, requestId, web); }
            catch (Exception ex) { Emit(web, requestId, "error", "", ep, ex.Message, false); }
            finally
            {
                lock (gate) { cancelled.Remove(requestId); active.Remove(requestId); }
            }
        });
        t.IsBackground = true;
        t.Start();
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true; res["streaming"] = true; res["requestId"] = requestId;
        res["provider"] = ep.ProviderName; res["model"] = ep.Model; res["mode"] = ep.Mode;
        res["local"] = ep.Local; res["paid"] = ep.Paid; res["cost"] = ep.CostLabel;
        return res;
    }

    public static Dictionary<string, object> Abort(Dictionary<string, object> p)
    {
        string requestId = S(p, "requestId", "");
        HttpWebRequest req = null;
        lock (gate)
        {
            if (!string.IsNullOrEmpty(requestId))
            {
                cancelled[requestId] = true;
                active.TryGetValue(requestId, out req);
            }
        }
        try { if (req != null) req.Abort(); } catch { }
        Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = true; return res;
    }

    static bool IsCancelled(string requestId)
    {
        lock (gate) { return !string.IsNullOrEmpty(requestId) && cancelled.ContainsKey(requestId) && cancelled[requestId]; }
    }

    static void RegisterActive(string requestId, HttpWebRequest req)
    {
        if (string.IsNullOrEmpty(requestId)) return;
        lock (gate)
        {
            if (cancelled.ContainsKey(requestId) && cancelled[requestId]) { try { req.Abort(); } catch { } return; }
            active[requestId] = req;
        }
    }

    static void Emit(WebView2 web, string requestId, string kind, string text, Endpoint ep, string error, bool aborted)
    {
        Dictionary<string, object> payload = new Dictionary<string, object>();
        payload["requestId"] = requestId; payload["kind"] = kind;
        if (text != null) payload["text"] = text;
        if (error != null && error.Length > 0) payload["error"] = error;
        payload["aborted"] = aborted;
        if (ep != null)
        {
            payload["provider"] = ep.ProviderName; payload["model"] = ep.Model;
            payload["local"] = ep.Local; payload["paid"] = ep.Paid; payload["cost"] = ep.CostLabel; payload["mode"] = ep.Mode;
        }
        try
        {
            if (App.MainWin != null && App.MainWin.IsHandleCreated)
                App.MainWin.BeginInvoke((MethodInvoker)delegate
                {
                    try { App.MainWin.PostEvent("aiStream", payload); } catch { }
                    if (kind != "chunk") App.SyncPetAfterAi();
                });
        }
        catch { }
    }

    static string ChatUrl(Endpoint ep)
    {
        if (ep.Kind == "ollama") return OllamaBase(ep.BaseUrl) + "/api/chat";
        return OpenAiBase(ep.BaseUrl, ep.Mode) + "/chat/completions";
    }

    static List<Dictionary<string, object>> NormalizeMessages(Endpoint ep, List<Dictionary<string, object>> messages)
    {
        List<Dictionary<string, object>> outList = new List<Dictionary<string, object>>();
        foreach (Dictionary<string, object> m in messages)
        {
            Dictionary<string, object> x = new Dictionary<string, object>();
            x["role"] = S(m, "role", "user");
            object content = m != null && m.ContainsKey("content") ? m["content"] : "";
            if (content is string)
            {
                x["content"] = content;
            }
            else if (content is List<object>)
            {
                List<object> items = (List<object>)content;
                if (ep != null && ep.Kind == "ollama")
                {
                    // Ollama /api/chat：文本内容 + images[]（纯 base64，不带 data URL 前缀）
                    StringBuilder sb = new StringBuilder();
                    List<object> images = new List<object>();
                    foreach (object io in items)
                    {
                        Dictionary<string, object> im = Obj(io);
                        if (im == null) continue;
                        string type = S(im, "type", "");
                        if (type == "text")
                        {
                            string tx = S(im, "text", "");
                            if (tx.Length > 0) { if (sb.Length > 0) sb.Append("\n\n"); sb.Append(tx); }
                        }
                        else if (type == "image_url")
                        {
                            Dictionary<string, object> iu = Obj(im.ContainsKey("image_url") ? im["image_url"] : null);
                            string url = iu != null ? S(iu, "url", "") : "";
                            int comma = url.IndexOf(',');
                            if (comma >= 0) url = url.Substring(comma + 1);
                            if (url.Length > 0) images.Add(url);
                        }
                    }
                    x["content"] = sb.ToString();
                    if (images.Count > 0) x["images"] = images;
                }
                else
                {
                    // OpenAI 兼容多模态 content 数组（image_url / text）
                    x["content"] = items;
                }
            }
            else
            {
                x["content"] = content == null ? "" : content;
            }
            outList.Add(x);
        }
        return outList;
    }

    static HttpWebRequest OpenStreamRequest(Endpoint ep, List<Dictionary<string, object>> messages, bool stream)
    {
        string url = ChatUrl(ep);
        UrlPolicy.RequireSafeHttpUrl(url);
        Dictionary<string, object> body = new Dictionary<string, object>();
        body["model"] = ep.Model;
        body["messages"] = NormalizeMessages(ep, messages);
        body["stream"] = stream;
        if (ep.Kind == "openai") body["temperature"] = 0.4;

        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = "POST";
        req.AllowAutoRedirect = false;
        req.ContentType = "application/json; charset=utf-8";
        req.Accept = stream ? (ep.Kind == "ollama" ? "application/x-ndjson" : "text/event-stream") : "application/json";
        req.Timeout = 30000; req.ReadWriteTimeout = 180000;
        req.Proxy = IsLocalUrl(url) ? null : WebRequest.DefaultWebProxy;
        req.UserAgent = "StudyMoon-V10/1.0";
        if (!string.IsNullOrEmpty(ep.ApiKey)) req.Headers["Authorization"] = "Bearer " + ep.ApiKey;
        byte[] bytes = Encoding.UTF8.GetBytes(MiniJson.Write(body));
        req.ContentLength = bytes.Length;
        using (Stream s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
        return req;
    }

    static string Complete(Endpoint ep, List<Dictionary<string, object>> messages, string requestId, out string error)
    {
        error = "";
        try
        {
            HttpWebRequest req = OpenStreamRequest(ep, messages, false);
            if (!string.IsNullOrEmpty(requestId)) RegisterActive(requestId, req);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string body = sr.ReadToEnd();
                Dictionary<string, object> d = Obj(MiniJson.TryParse(body));
                if (ep.Kind == "ollama")
                {
                    Dictionary<string, object> msg = Obj(d != null && d.ContainsKey("message") ? d["message"] : null);
                    return S(msg, "content", "");
                }
                List<object> choices = d != null && d.ContainsKey("choices") ? d["choices"] as List<object> : null;
                if (choices != null && choices.Count > 0)
                {
                    Dictionary<string, object> c = Obj(choices[0]);
                    Dictionary<string, object> msg = Obj(c != null && c.ContainsKey("message") ? c["message"] : null);
                    return S(msg, "content", "");
                }
                error = "模型返回为空或格式无法识别";
                return null;
            }
        }
        catch (WebException we)
        {
            if (IsCancelled(requestId)) { error = "已中断生成"; return null; }
            error = ReadErrorBody(we);
            return null;
        }
        catch (Exception ex) { error = ex.Message; return null; }
    }

    static void RunStream(Endpoint ep, List<Dictionary<string, object>> messages, string requestId, WebView2 web)
    {
        StringBuilder full = new StringBuilder();
        bool aborted = false;
        try
        {
            HttpWebRequest req = OpenStreamRequest(ep, messages, true);
            RegisterActive(requestId, req);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (IsCancelled(requestId)) { aborted = true; break; }
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    string chunk = "";
                    if (ep.Kind == "ollama")
                    {
                        Dictionary<string, object> d = Obj(MiniJson.TryParse(line));
                        if (d != null)
                        {
                            Dictionary<string, object> msg = Obj(d.ContainsKey("message") ? d["message"] : null);
                            chunk = S(msg, "content", "");
                            bool done = d.ContainsKey("done") && d["done"] is bool && (bool)d["done"];
                            if (chunk.Length > 0) { full.Append(chunk); Emit(web, requestId, "chunk", chunk, ep, null, false); }
                            if (done) break;
                        }
                    }
                    else
                    {
                        if (line.StartsWith("event:", StringComparison.OrdinalIgnoreCase) || line.StartsWith(":", StringComparison.Ordinal)) continue;
                        if (line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) line = line.Substring(5).Trim();
                        if (line.Length == 0) continue;
                        if (line == "[DONE]") break;
                        Dictionary<string, object> d = Obj(MiniJson.TryParse(line));
                        if (d == null)
                        {
                            // some providers return a plain JSON error without SSE framing
                            if (line.StartsWith("{")) continue;
                            continue;
                        }
                        if (d.ContainsKey("error"))
                        {
                            string em = S(Obj(d["error"]), "message", Convert.ToString(d["error"]));
                            Emit(web, requestId, "error", full.ToString(), ep, em, false); return;
                        }
                        List<object> choices = d.ContainsKey("choices") ? d["choices"] as List<object> : null;
                        if (choices != null && choices.Count > 0)
                        {
                            Dictionary<string, object> c = Obj(choices[0]);
                            Dictionary<string, object> delta = Obj(c != null && c.ContainsKey("delta") ? c["delta"] : null);
                            if (delta == null) delta = Obj(c != null && c.ContainsKey("message") ? c["message"] : null);
                            chunk = S(delta, "content", "");
                        }
                        if (chunk.Length > 0) { full.Append(chunk); Emit(web, requestId, "chunk", chunk, ep, null, false); }
                    }
                }
            }
            if (aborted || IsCancelled(requestId))
                Emit(web, requestId, "done", full.ToString(), ep, null, true);
            else
                Emit(web, requestId, "done", full.ToString(), ep, null, false);
        }
        catch (WebException we)
        {
            if (IsCancelled(requestId))
                Emit(web, requestId, "done", full.ToString(), ep, null, true);
            else
            {
                string partial = full.ToString();
                Emit(web, requestId, "error", partial, ep, ReadErrorBody(we), false);
            }
        }
        catch (Exception ex)
        {
            Emit(web, requestId, "error", full.ToString(), ep, ex.Message, false);
        }
    }
}