using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

/// <summary>
/// V10.5-M 宿主后台任务管线：把耗时识别 / 索引 / 探活从 RPC 同步等待改为可轮询、可取消的后台任务。
/// 最多 2 个任务并发，任务结果保留最近 40 条；只保存在内存，应用退出即清空。
/// </summary>
static class BackgroundTasks
{
    class BgTask
    {
        public string id = "", type = "", label = "", status = "queued", summary = "", error = "";
        public long progress = 0, createdAt = 0, startedAt = 0, finishedAt = 0;
        public bool cancel = false;
        public Dictionary<string, object> result = null;
    }

    static readonly object Sync = new object();
    static readonly Dictionary<string, BgTask> All = new Dictionary<string, BgTask>();
    static readonly List<string> Order = new List<string>();
    static readonly SemaphoreSlim Gate = new SemaphoreSlim(2, 2);
    static StudyStore store;
    static int seq = 0;
    static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    static long NowMs() { return (long)(DateTime.UtcNow - Epoch).TotalMilliseconds; }

    public static void Init(StudyStore s) { store = s; }

    static Dictionary<string, object> Snapshot(BgTask t)
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["id"] = t.id; m["type"] = t.type; m["label"] = t.label; m["status"] = t.status;
        m["statusLabel"] = StatusLabel(t.status, t.cancel);
        m["progress"] = t.progress; m["summary"] = t.summary; m["error"] = t.error;
        m["createdAt"] = t.createdAt; m["startedAt"] = t.startedAt; m["finishedAt"] = t.finishedAt;
        m["cancelRequested"] = t.cancel;
        m["durationMs"] = t.startedAt > 0 ? (t.finishedAt > 0 ? t.finishedAt - t.startedAt : NowMs() - t.startedAt) : 0;
        m["result"] = t.result;
        return m;
    }

    static string StatusLabel(string status, bool cancel)
    {
        switch (status)
        {
            case "queued": return cancel ? "已取消" : "排队中";
            case "running": return cancel ? "正在取消…" : "进行中";
            case "done": return "已完成";
            case "failed": return "失败";
            case "cancelled": return "已取消";
            default: return status;
        }
    }

    static Dictionary<string, object> TaskResult(BgTask t)
    {
        Dictionary<string, object> r = new Dictionary<string, object>();
        r["ok"] = true; r["task"] = Snapshot(t); return r;
    }

    static string LabelFor(string type, Dictionary<string, object> p)
    {
        string text = p != null && p.ContainsKey("text") && p["text"] != null ? Convert.ToString(p["text"], CultureInfo.InvariantCulture) : "";
        switch (type)
        {
            case "semanticRebuild": return "重建语义向量索引";
            case "engineProbeAll": return "批量探活 5 个识别引擎";
            case "engineProbe": return "探活识别引擎 · " + (p != null && p.ContainsKey("key") ? Convert.ToString(p["key"], CultureInfo.InvariantCulture) : "ocr");
            case "noteAnalyze": return "题目结构分析" + (text.Trim().Length > 0 ? " · " + text.Trim().Substring(0, Math.Min(14, text.Trim().Length)) : "");
            default: return type;
        }
    }

    public static Dictionary<string, object> Submit(string type, Dictionary<string, object> p)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        type = (type ?? "").Trim();
        if (type != "semanticRebuild" && type != "engineProbeAll" && type != "engineProbe" && type != "noteAnalyze")
        {
            res["ok"] = false; res["error"] = "不支持的后台任务类型：" + type; return res;
        }
        if (store == null) { res["ok"] = false; res["error"] = "宿主存储尚未初始化"; return res; }
        BgTask t = new BgTask();
        lock (Sync)
        {
            seq++;
            t.id = "bg_" + NowMs().ToString(CultureInfo.InvariantCulture) + "_" + seq.ToString(CultureInfo.InvariantCulture);
            t.type = type; t.label = LabelFor(type, p); t.status = "queued"; t.createdAt = NowMs();
            t.result = new Dictionary<string, object>();
            All[t.id] = t; Order.Add(t.id);
            while (Order.Count > 40)
            {
                int victim = -1;
                for (int i = 0; i < Order.Count; i++)
                {
                    BgTask ot;
                    if (All.TryGetValue(Order[i], out ot) && ot.status != "running" && ot.status != "queued") { victim = i; break; }
                }
                if (victim < 0) break;
                All.Remove(Order[victim]); Order.RemoveAt(victim);
            }
        }
        string id = t.id;
        Dictionary<string, object> copy = p != null ? MiniJson.Obj(MiniJson.TryParse(MiniJson.Write(p))) : new Dictionary<string, object>();
        System.Threading.Tasks.Task.Run(delegate { Run(id, copy); });
        lock (Sync) { return TaskResult(t); }
    }

    static void SetProgress(string id, long progress, string summary)
    {
        lock (Sync)
        {
            BgTask t;
            if (!All.TryGetValue(id, out t)) return;
            t.progress = Math.Max(0, Math.Min(100, progress));
            if (summary != null) t.summary = summary;
        }
    }

    static bool IsCancelled(string id)
    {
        lock (Sync) { BgTask t; return All.TryGetValue(id, out t) && t.cancel; }
    }

    static void Run(string id, Dictionary<string, object> p)
    {
        try { Gate.Wait(); }
        catch { return; }
        try
        {
            lock (Sync)
            {
                BgTask t;
                if (!All.TryGetValue(id, out t)) return;
                if (t.cancel) { t.status = "cancelled"; t.finishedAt = NowMs(); t.summary = "任务在开始前已取消"; return; }
                t.status = "running"; t.startedAt = NowMs(); t.progress = 2; t.summary = "正在执行…";
            }
            Stopwatch sw = Stopwatch.StartNew();
            Dictionary<string, object> result = null;
            try
            {
                string type;
                lock (Sync) { type = All[id].type; }
                if (type == "semanticRebuild")
                {
                    SetProgress(id, 8, "正在按当前模型重建笔记向量…");
                    result = NoteSemantics.RebuildAll(store, delegate { return IsCancelled(id); });
                }
                else if (type == "engineProbeAll")
                {
                    result = new Dictionary<string, object>(); result["ok"] = true;
                    List<object> probes = new List<object>(); int okCount = 0, failCount = 0;
                    string[] keys = EngineClient.Keys;
                    for (int i = 0; i < keys.Length; i++)
                    {
                        if (IsCancelled(id)) { result["cancelled"] = true; break; }
                        string k = keys[i];
                        SetProgress(id, 10 + i * 16, "探活 " + EngineClient.LabelFor(k) + "（" + (i + 1) + "/" + keys.Length + "）…");
                        Dictionary<string, object> pr = EngineClient.Probe(store, k, "");
                        if (pr.ContainsKey("ok") && pr["ok"] is bool && (bool)pr["ok"]) okCount++; else failCount++;
                        probes.Add(pr);
                    }
                    result["probes"] = probes; result["okCount"] = (long)okCount; result["failCount"] = (long)failCount;
                    result["summary"] = "5 个引擎探活完成：" + okCount + " 成功 / " + failCount + " 失败";
                }
                else if (type == "engineProbe")
                {
                    string key = p.ContainsKey("key") && p["key"] != null ? Convert.ToString(p["key"], CultureInfo.InvariantCulture) : "ocr";
                    string url = p.ContainsKey("url") && p["url"] != null ? Convert.ToString(p["url"], CultureInfo.InvariantCulture) : "";
                    SetProgress(id, 25, "正在连接 " + EngineClient.LabelFor(key) + "…");
                    result = EngineClient.Probe(store, key, url);
                    result["summary"] = (result.ContainsKey("ok") && result["ok"] is bool && (bool)result["ok"]) ? "探活成功" : "探活失败：" + (result.ContainsKey("error") ? Convert.ToString(result["error"], CultureInfo.InvariantCulture) : "未知错误");
                }
                else if (type == "noteAnalyze")
                {
                    string text = p.ContainsKey("text") && p["text"] != null ? Convert.ToString(p["text"], CultureInfo.InvariantCulture) : "";
                    bool useExisting = !p.ContainsKey("useExisting") || !(p["useExisting"] is bool) || (bool)p["useExisting"];
                    SetProgress(id, 20, "正在解析题目结构…");
                    Dictionary<string, object> a = NoteSemantics.AnalyzeQuestion(store, text, new List<string>(), useExisting);
                    SetProgress(id, 70, "正在生成结构化笔记并校验…");
                    a["structuredNote"] = NoteSemantics.BuildStructuredNote(a);
                    a["validation"] = NoteSemantics.ValidateNote(store, NoteSemantics.BuildStructuredNote(a), text, "");
                    result = a;
                    result["summary"] = "题目结构分析完成";
                }
            }
            catch (Exception ex)
            {
                result = new Dictionary<string, object>(); result["ok"] = false; result["error"] = ex.Message;
            }
            sw.Stop();
            lock (Sync)
            {
                BgTask t;
                if (!All.TryGetValue(id, out t)) return;
                bool cancelled = t.cancel || (result != null && result.ContainsKey("cancelled") && result["cancelled"] is bool && (bool)result["cancelled"]);
                bool ok = result != null && (!result.ContainsKey("ok") || !(result["ok"] is bool) || (bool)result["ok"]);
                t.result = result;
                t.finishedAt = NowMs();
                if (cancelled) { t.status = "cancelled"; t.summary = "任务已取消，已完成的部分结果保留"; t.progress = 0; }
                else if (!ok)
                {
                    t.status = "failed"; t.error = result != null && result.ContainsKey("error") && result["error"] != null ? Convert.ToString(result["error"], CultureInfo.InvariantCulture) : "任务失败";
                    t.summary = "失败：" + t.error;
                }
                else
                {
                    t.status = "done"; t.progress = 100;
                    string s = result != null && result.ContainsKey("summary") && result["summary"] != null ? Convert.ToString(result["summary"], CultureInfo.InvariantCulture) : "";
                    if (s.Length == 0 && result != null && result.ContainsKey("info") && result["info"] != null) s = Convert.ToString(result["info"], CultureInfo.InvariantCulture);
                    t.summary = s.Length > 0 ? s : ("完成 · " + sw.ElapsedMilliseconds + " ms");
                }
            }
        }
        finally { try { Gate.Release(); } catch { } }
    }

    public static Dictionary<string, object> List(int limit)
    {
        if (limit <= 0) limit = 20;
        List<object> items = new List<object>();
        int active = 0;
        lock (Sync)
        {
            for (int i = Order.Count - 1; i >= 0 && items.Count < limit; i--)
            {
                BgTask t;
                if (All.TryGetValue(Order[i], out t)) items.Add(Snapshot(t));
            }
            active = CountActive();
        }
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true; res["tasks"] = items; res["running"] = (long)active;
        return res;
    }

    static int CountActive()
    {
        int n = 0; foreach (BgTask t in All.Values) if (t.status == "queued" || t.status == "running") n++; return n;
    }

    public static Dictionary<string, object> Status(string id)
    {
        lock (Sync)
        {
            BgTask t;
            if (id == null || !All.TryGetValue(id, out t)) { Dictionary<string, object> nf = new Dictionary<string, object>(); nf["ok"] = false; nf["error"] = "后台任务不存在或已过期"; return nf; }
            return TaskResult(t);
        }
    }

    public static Dictionary<string, object> Cancel(string id)
    {
        lock (Sync)
        {
            BgTask t;
            if (id == null || !All.TryGetValue(id, out t)) { Dictionary<string, object> nf = new Dictionary<string, object>(); nf["ok"] = false; nf["error"] = "后台任务不存在或已过期"; return nf; }
            if (t.status == "done" || t.status == "failed" || t.status == "cancelled")
            {
                Dictionary<string, object> r = TaskResult(t); r["info"] = "任务已结束，无需取消"; return r;
            }
            t.cancel = true;
            if (t.status == "queued") { t.status = "cancelled"; t.finishedAt = NowMs(); t.summary = "任务在开始前已取消"; }
            Dictionary<string, object> outMap = TaskResult(t); outMap["info"] = t.status == "cancelled" ? "已取消" : "已请求取消，正在等待当前步骤结束";
            return outMap;
        }
    }
}
