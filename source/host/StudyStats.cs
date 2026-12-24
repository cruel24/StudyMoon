using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

/// <summary>Reads the V8 study timer CSV and merges V9 foreground study time.</summary>
class StudyStats
{
    public class Brief
    {
        public long V8TodaySeconds, V8TotalSeconds, V9TodaySeconds, V9TotalSeconds;
        public string TopCategory = "";
        public string Date = "";
        public string DetectState = "idle", CurrentCategory = "", CurrentApp = "", CurrentAppLabel = "";
        public string CurrentProcess = "", CurrentHost = "", CurrentPageTitle = "", CurrentScene = "", MatchSource = "", MatchReason = "", MatchedRule = "";
        public double MatchConfidence = 0;
        public int IdleSeconds = 0;
        public Dictionary<string, long> V9CategorySeconds = new Dictionary<string, long>();
        public Dictionary<string, long> TodayGroups = new Dictionary<string, long>();
        public Dictionary<string, long> TodayDetail = new Dictionary<string, long>();
        public Dictionary<string, long> ContextSeconds = new Dictionary<string, long>();
        public Dictionary<string, long> TodayContext = new Dictionary<string, long>();
        public long[] Hourly = new long[24];
        public List<Dictionary<string, object>> Days = new List<Dictionary<string, object>>();
        public long TodaySeconds { get { return V8TodaySeconds + V9TodaySeconds; } }
        public long TotalSeconds { get { return V8TotalSeconds + V9TotalSeconds; } }
        public Dictionary<string, object> ToMap()
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["todaySeconds"] = TodaySeconds;
            m["todayMinutes"] = TodaySeconds / 60;
            m["totalSeconds"] = TotalSeconds;
            m["v8TodaySeconds"] = V8TodaySeconds;
            m["v9TodaySeconds"] = V9TodaySeconds;
            m["topCategory"] = TopCategory;
            m["date"] = Date;
            m["source"] = "V8 学习计时 + V9 前台/学习检测计时";
            Dictionary<string, object> cats = new Dictionary<string, object>();
            foreach (KeyValuePair<string, long> kv in V9CategorySeconds) cats[kv.Key] = kv.Value;
            m["v9CategorySeconds"] = cats;
            m["detectState"] = DetectState; m["currentCategory"] = CurrentCategory;
            m["currentApp"] = CurrentApp; m["currentAppLabel"] = CurrentAppLabel;
            m["currentProcess"] = CurrentProcess; m["currentHost"] = CurrentHost;
            m["currentPageTitle"] = CurrentPageTitle; m["currentScene"] = CurrentScene;
            m["matchSource"] = MatchSource; m["matchReason"] = MatchReason; m["matchedRule"] = MatchedRule;
            m["matchConfidence"] = MatchConfidence;
            m["idleSeconds"] = IdleSeconds;
            Dictionary<string, object> tg = new Dictionary<string, object>();
            foreach (KeyValuePair<string, long> kv in TodayGroups) tg[kv.Key] = kv.Value;
            Dictionary<string, object> td = new Dictionary<string, object>();
            foreach (KeyValuePair<string, long> kv in TodayDetail) td[kv.Key] = kv.Value;
            m["todayGroups"] = tg; m["todayDetail"] = td;
            Dictionary<string, object> cs2 = new Dictionary<string, object>();
            foreach (KeyValuePair<string, long> kv in ContextSeconds) cs2[kv.Key] = kv.Value;
            Dictionary<string, object> tc2 = new Dictionary<string, object>();
            foreach (KeyValuePair<string, long> kv in TodayContext) tc2[kv.Key] = kv.Value;
            m["contextSeconds"] = cs2; m["todayContext"] = tc2;
            List<object> hr = new List<object>();
            for (int i = 0; i < 24; i++) hr.Add(Hourly[i]);
            m["hourly"] = hr;
            m["days"] = Days;
            return m;
        }
    }

    static readonly string[] StudyCols = { "document", "ai", "pdf", "study_other" };

    static readonly string[] GroupKeys = { "study", "chat", "entertainment", "work", "browse", "other" };
    static readonly string[] DetailKeys = { "document", "ai", "pdf", "studymoon", "web", "study_other" };
    static readonly string[] ContextKeys = { "chat", "browse", "work", "entertainment", "other" };

    static Dictionary<string, long> EmptyDict(string[] keys)
    {
        Dictionary<string, long> d = new Dictionary<string, long>();
        foreach (string k in keys) d[k] = 0;
        return d;
    }

    static long SumDict(Dictionary<string, long> d)
    {
        long t = 0; foreach (KeyValuePair<string, long> kv in d) t += kv.Value; return t;
    }

    static long[] ParseHourly(object v)
    {
        long[] h = new long[24];
        long[] direct = v as long[];
        if (direct != null) { for (int i = 0; i < 24 && i < direct.Length; i++) h[i] = direct[i]; return h; }
        List<object> arr = v as List<object>;
        if (arr == null) return h;
        for (int i = 0; i < 24 && i < arr.Count; i++) h[i] = ParseLong(arr[i]);
        return h;
    }

    public static Brief Read(string v8Csv, string v9File)
    {
        Brief b = new Brief();
        b.Date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Dictionary<string, long> categoryTotals = new Dictionary<string, long>();
        // V8 CSV: day -> raw column seconds (document / ai / pdf / study_other / chat / entertainment / work / browse / other)
        Dictionary<string, Dictionary<string, long>> v8Days = new Dictionary<string, Dictionary<string, long>>();
        try
        {
            if (File.Exists(v8Csv))
            {
                string[] lines = File.ReadAllLines(v8Csv, Encoding.UTF8);
                string[] header = null;
                foreach (string raw in lines)
                {
                    string line = raw.Trim().TrimStart('\uFEFF');
                    if (line.Length == 0) continue;
                    if (line.StartsWith("date,", StringComparison.OrdinalIgnoreCase)) { header = line.Split(','); continue; }
                    if (header == null) continue;
                    string[] cells = line.Split(',');
                    if (cells.Length < 2) continue;
                    string date = cells[0].Trim();
                    if (date.Length < 8) continue;
                    Dictionary<string, long> dayRaw;
                    if (!v8Days.TryGetValue(date, out dayRaw)) { dayRaw = new Dictionary<string, long>(); v8Days[date] = dayRaw; }
                    for (int i = 1; i < header.Length && i < cells.Length; i++)
                    {
                        string col = header[i].Trim().ToLowerInvariant();
                        long val;
                        if (!long.TryParse(cells[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out val)) continue;
                        if (val < 0) continue;
                        long cur;
                        categoryTotals.TryGetValue(col, out cur);
                        categoryTotals[col] = cur + val;
                        if (Array.IndexOf(StudyCols, col) >= 0)
                        {
                            b.V8TotalSeconds += val;
                            if (date == b.Date) b.V8TodaySeconds += val;
                        }
                        long rc; dayRaw.TryGetValue(col, out rc); dayRaw[col] = rc + val;
                    }
                }
            }
        }
        catch { }
        string topCol = "";
        long topVal = 0;
        foreach (KeyValuePair<string, long> kv in categoryTotals)
        {
            if (kv.Value > topVal) { topVal = kv.Value; topCol = kv.Key; }
        }
        b.TopCategory = Label(topCol);

        // V9/V10 clock + daily history (study-v9.json)
        Dictionary<string, Dictionary<string, object>> v9History = new Dictionary<string, Dictionary<string, object>>();
        try
        {
            if (File.Exists(v9File))
            {
                Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(File.ReadAllText(v9File, Encoding.UTF8)));
                if (d != null)
                {
                    object v;
                    if (d.TryGetValue("todayDate", out v) && Convert.ToString(v) == b.Date)
                    {
                        if (d.TryGetValue("todaySeconds", out v)) b.V9TodaySeconds = ParseLong(v);
                    }
                    if (d.TryGetValue("totalSeconds", out v)) b.V9TotalSeconds = ParseLong(v);
                    if (d.TryGetValue("categorySeconds", out v))
                    {
                        Dictionary<string, object> cats = MiniJson.Obj(v);
                        if (cats != null) foreach (KeyValuePair<string, object> kv in cats) b.V9CategorySeconds[kv.Key] = ParseLong(kv.Value);
                    }
                    if (d.TryGetValue("history", out v))
                    {
                        Dictionary<string, object> hist = MiniJson.Obj(v);
                        if (hist != null) foreach (KeyValuePair<string, object> kv in hist)
                        {
                            Dictionary<string, object> entry = MiniJson.Obj(kv.Value);
                            if (entry != null) v9History[kv.Key] = entry;
                        }
                    }
                    if (d.TryGetValue("state", out v)) b.DetectState = Convert.ToString(v);
                    if (d.TryGetValue("currentCategory", out v)) b.CurrentCategory = Convert.ToString(v);
                    if (d.TryGetValue("currentApp", out v)) b.CurrentApp = Convert.ToString(v);
                    if (d.TryGetValue("currentProcess", out v)) b.CurrentProcess = Convert.ToString(v);
                    if (d.TryGetValue("currentHost", out v)) b.CurrentHost = Convert.ToString(v);
                    if (d.TryGetValue("currentPageTitle", out v)) b.CurrentPageTitle = Convert.ToString(v);
                    if (d.TryGetValue("currentScene", out v)) b.CurrentScene = Convert.ToString(v);
                    if (d.TryGetValue("matchSource", out v)) b.MatchSource = Convert.ToString(v);
                    if (d.TryGetValue("matchReason", out v)) b.MatchReason = Convert.ToString(v);
                    if (d.TryGetValue("matchedRule", out v)) b.MatchedRule = Convert.ToString(v);
                    if (d.TryGetValue("matchConfidence", out v)) { try { b.MatchConfidence = Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { } }
                    if (d.TryGetValue("contextSeconds", out v))
                    {
                        Dictionary<string, object> cx = MiniJson.Obj(v);
                        if (cx != null) foreach (KeyValuePair<string, object> kv in cx) b.ContextSeconds[kv.Key] = ParseLong(kv.Value);
                    }
                    if (d.TryGetValue("idleSeconds", out v)) { try { b.IdleSeconds = (int)ParseLong(v); } catch { } }
                    b.CurrentAppLabel = !string.IsNullOrEmpty(b.CurrentScene) ? b.CurrentScene : CategoryLabel(b.CurrentCategory);
                }
            }
        }
        catch { }
        // Backward compatibility: old clock files without history fall back to today's categorySeconds.
        if (!v9History.ContainsKey(b.Date) && b.V9TodaySeconds > 0)
        {
            Dictionary<string, object> cats = new Dictionary<string, object>();
            foreach (KeyValuePair<string, long> kv in b.V9CategorySeconds) cats[kv.Key] = kv.Value;
            Dictionary<string, object> fake = new Dictionary<string, object>();
            fake["categories"] = cats;
            v9History[b.Date] = fake;
        }

        // Merge V8 + V9 daily rows into unified groups/details for time visualization.
        HashSet<string> allDates = new HashSet<string>();
        foreach (string d in v8Days.Keys) allDates.Add(d);
        foreach (string d in v9History.Keys) allDates.Add(d);
        List<string> sorted = new List<string>(allDates);
        sorted.Sort(StringComparer.Ordinal);
        foreach (string date in sorted)
        {
            Dictionary<string, long> groups = EmptyDict(GroupKeys);
            Dictionary<string, long> detail = EmptyDict(DetailKeys);
            Dictionary<string, long> context = EmptyDict(ContextKeys);
            long[] hourly = new long[24];
            long legacyStudy = 0;
            Dictionary<string, long> raw;
            if (v8Days.TryGetValue(date, out raw))
            {
                long v;
                raw.TryGetValue("document", out v); detail["document"] += v; legacyStudy += v;
                raw.TryGetValue("ai", out v); detail["ai"] += v; legacyStudy += v;
                raw.TryGetValue("pdf", out v); detail["pdf"] += v; legacyStudy += v;
                raw.TryGetValue("study_other", out v); detail["study_other"] += v; legacyStudy += v;
                groups["study"] += legacyStudy;
                raw.TryGetValue("chat", out v); groups["chat"] += v;
                raw.TryGetValue("entertainment", out v); groups["entertainment"] += v;
                raw.TryGetValue("work", out v); groups["work"] += v;
                raw.TryGetValue("browse", out v); groups["browse"] += v;
                raw.TryGetValue("other", out v); groups["other"] += v;
            }
            Dictionary<string, object> ve;
            if (v9History.TryGetValue(date, out ve))
            {
                object cv;
                if (ve.TryGetValue("categories", out cv))
                {
                    Dictionary<string, object> cats = MiniJson.Obj(cv);
                    if (cats != null) foreach (KeyValuePair<string, object> kv in cats)
                    {
                        long sec = ParseLong(kv.Value); if (sec <= 0) continue;
                        string k = kv.Key ?? "";
                        if (k == "wps") detail["document"] += sec;
                        else if (k == "studymoon") detail["studymoon"] += sec;
                        else if (k == "pdf") detail["pdf"] += sec;
                        else if (k == "chatgpt") detail["ai"] += sec;
                        else if (k == "web_study") detail["web"] += sec;
                        else detail["study_other"] += sec;
                        groups["study"] += sec;
                    }
                }
                if (ve.TryGetValue("hourly", out cv)) hourly = ParseHourly(cv);
                if (ve.TryGetValue("context", out cv))
                {
                    Dictionary<string, object> cx = MiniJson.Obj(cv);
                    if (cx != null) foreach (KeyValuePair<string, object> kv in cx)
                    {
                        long sec = ParseLong(kv.Value); if (sec <= 0) continue;
                        string k = kv.Key ?? "other";
                        if (k != "chat" && k != "browse" && k != "work" && k != "entertainment") k = "other";
                        context[k] += sec;
                    }
                }
            }
            long total = 0;
            foreach (string g in GroupKeys) total += groups[g];
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["date"] = date; row["total"] = total;
            Dictionary<string, object> gm = new Dictionary<string, object>(); foreach (string g in GroupKeys) gm[g] = groups[g];
            Dictionary<string, object> dm = new Dictionary<string, object>(); foreach (string g in DetailKeys) dm[g] = detail[g];
            Dictionary<string, object> cm = new Dictionary<string, object>(); foreach (string g in ContextKeys) cm[g] = context[g];
            List<object> hl = new List<object>(); for (int i = 0; i < 24; i++) hl.Add(hourly[i]);
            row["groups"] = gm; row["detail"] = dm; row["hourly"] = hl; row["context"] = cm;
            b.Days.Add(row);
            if (date == b.Date)
            {
                b.TodayGroups = groups; b.TodayDetail = detail; b.Hourly = hourly; b.TodayContext = context;
            }
        }
        // 兼容旧版 clock 文件：history 里还没有 context 时，用顶层 contextSeconds 兜底今日展示
        if (b.TodayContext == null || b.TodayContext.Count == 0)
        {
            if (b.ContextSeconds.Count > 0)
            {
                b.TodayContext = new Dictionary<string, long>();
                foreach (string k in ContextKeys) { long v; b.ContextSeconds.TryGetValue(k, out v); b.TodayContext[k] = v; }
            }
        }
        // Keep payload bounded for the UI (last 120 days).
        if (b.Days.Count > 120) b.Days.RemoveRange(0, b.Days.Count - 120);
        return b;
    }

    static long ParseLong(object v)
    {
        if (v == null) return 0;
        long l;
        if (v is long) return (long)v;
        if (long.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out l)) return l;
        return 0;
    }

    public static string CategoryLabel(string col)
    {
        switch (col)
        {
            case "studymoon": return "StudyMoon 整理笔记";
            case "wps": return "文档 / 笔记整理";
            case "pdf": return "PDF / 文献阅读";
            case "chatgpt": return "AI 学习问答";
            case "web_study": return "学习网页 / 在线课程";
            case "chat": return "聊天沟通";
            case "browse": return "网页浏览";
            case "work": return "工作办公";
            case "entertainment": return "娱乐游戏";
            case "other": return "其他应用";
            case "locked": return "锁屏";
            default: return col ?? "";
        }
    }

    static string Label(string col)
    {
        switch (col)
        {
            case "document": return "文档学习";
            case "ai": return "AI 协作学习";
            case "pdf": return "PDF 阅读";
            case "study_other": return "其他学习";
            case "chat": return "聊天";
            case "entertainment": return "娱乐";
            case "work": return "工作";
            case "browse": return "浏览";
            case "other": return "其他";
            default: return col.Length > 0 ? col : "学习";
        }
    }
}

/// <summary>V9/V10 learning clock: active study seconds per category + detector status + daily/hourly history (study-v9.json).</summary>
class StudyClock
{
    readonly string file;
    readonly object gate = new object();
    string date = "";
    long todaySeconds = 0, totalSeconds = 0;
    Dictionary<string, long> categorySeconds = new Dictionary<string, long>();
    Dictionary<string, long> contextSeconds = new Dictionary<string, long>();
    Dictionary<string, Dictionary<string, object>> history = new Dictionary<string, Dictionary<string, object>>();
    string state = "idle", currentCategory = "", currentApp = "";
    string currentProcess = "", currentHost = "", currentPageTitle = "", currentScene = "", matchSource = "", matchReason = "", matchedRule = "";
    double matchConfidence = 0;
    int idleSeconds = 0;
    Dictionary<string, object> behavior = null;
    string lastWriteKey = "";

    public StudyClock(string file)
    {
        this.file = file;
        Load();
    }

    void Load()
    {
        try
        {
            if (!File.Exists(file)) { date = Today(); EnsureDayLocked(date); return; }
            Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(File.ReadAllText(file, Encoding.UTF8)));
            if (d == null) { date = Today(); EnsureDayLocked(date); return; }
            object v;
            date = d.TryGetValue("todayDate", out v) && v != null ? Convert.ToString(v) : Today();
            if (d.TryGetValue("todaySeconds", out v) && v != null) todaySeconds = Convert.ToInt64(v, CultureInfo.InvariantCulture);
            if (d.TryGetValue("totalSeconds", out v) && v != null) totalSeconds = Convert.ToInt64(v, CultureInfo.InvariantCulture);
            if (d.TryGetValue("categorySeconds", out v))
            {
                Dictionary<string, object> cs = MiniJson.Obj(v);
                if (cs != null) foreach (KeyValuePair<string, object> kv in cs)
                {
                    try { categorySeconds[kv.Key] = Convert.ToInt64(kv.Value, CultureInfo.InvariantCulture); } catch { }
                }
            }
            if (d.TryGetValue("contextSeconds", out v))
            {
                Dictionary<string, object> csx = MiniJson.Obj(v);
                if (csx != null) foreach (KeyValuePair<string, object> kv in csx)
                {
                    try { contextSeconds[kv.Key] = Convert.ToInt64(kv.Value, CultureInfo.InvariantCulture); } catch { }
                }
            }
            if (d.TryGetValue("history", out v))
            {
                Dictionary<string, object> hs = MiniJson.Obj(v);
                if (hs != null) foreach (KeyValuePair<string, object> kv in hs)
                {
                    Dictionary<string, object> entry = MiniJson.Obj(kv.Value);
                    if (entry != null) history[kv.Key] = entry;
                }
            }
            string today = Today();
            if (date != today)
            {
                // Keep yesterday's numbers inside history before rolling today's counters over.
                SealDayLocked(date);
                date = Today(); todaySeconds = 0; categorySeconds.Clear(); contextSeconds.Clear();
            }
            EnsureDayLocked(date);
            // Older clock files may not have history yet; seed today's row from categorySeconds.
            Dictionary<string, object> todayEntry = history[date];
            Dictionary<string, object> todayCats = todayEntry.ContainsKey("categories") ? MiniJson.Obj(todayEntry["categories"]) : null;
            if (todayCats == null) { todayCats = new Dictionary<string, object>(); todayEntry["categories"] = todayCats; }
            if (todayCats.Count == 0 && categorySeconds.Count > 0)
            {
                foreach (KeyValuePair<string, long> kv in categorySeconds) todayCats[kv.Key] = kv.Value;
            }
            if (!todayEntry.ContainsKey("hourly")) todayEntry["hourly"] = new long[24];
            PruneLocked();
        }
        catch { date = Today(); EnsureDayLocked(date); }
    }

    static string Today() { return DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

    void EnsureDayLocked(string d)
    {
        if (string.IsNullOrEmpty(d)) return;
        if (!history.ContainsKey(d))
        {
            Dictionary<string, object> entry = new Dictionary<string, object>();
            entry["categories"] = new Dictionary<string, object>();
            entry["context"] = new Dictionary<string, object>();
            entry["hourly"] = new long[24];
            history[d] = entry;
        }
        else if (!history[d].ContainsKey("context")) history[d]["context"] = new Dictionary<string, object>();
    }

    void SealDayLocked(string oldDate)
    {
        if (string.IsNullOrEmpty(oldDate)) return;
        if (categorySeconds.Count == 0 && contextSeconds.Count == 0) return;
        EnsureDayLocked(oldDate);
        Dictionary<string, object> entry = history[oldDate];
        if (!entry.ContainsKey("categories")) entry["categories"] = new Dictionary<string, object>();
        Dictionary<string, object> cats = MiniJson.Obj(entry["categories"]);
        foreach (KeyValuePair<string, long> kv in categorySeconds)
        {
            if (kv.Value <= 0) continue;
            long cur = 0; object cv;
            if (cats.TryGetValue(kv.Key, out cv)) { try { cur = Convert.ToInt64(cv, CultureInfo.InvariantCulture); } catch { } }
            // Sealing is idempotent: keep the larger of recorded vs snapshot, never double count.
            if (kv.Value > cur) cats[kv.Key] = kv.Value;
        }
        // contextSeconds（聊天/浏览/工作/娱乐等非学习场景停留）与 categorySeconds 走同一套幂等封存口径，
        // 跨天补封进旧日 history 的 context；读取侧（Days 行构造）已回读 history.context。
        if (!entry.ContainsKey("context")) entry["context"] = new Dictionary<string, object>();
        Dictionary<string, object> ctx = MiniJson.Obj(entry["context"]);
        foreach (KeyValuePair<string, long> kv in contextSeconds)
        {
            if (kv.Value <= 0) continue;
            long cur = 0; object cv;
            if (ctx.TryGetValue(kv.Key, out cv)) { try { cur = Convert.ToInt64(cv, CultureInfo.InvariantCulture); } catch { } }
            if (kv.Value > cur) ctx[kv.Key] = kv.Value;
        }
    }

    void PruneLocked()
    {
        if (history.Count <= 100) return;
        DateTime cutoff = DateTime.Today.AddDays(-120);
        List<string> remove = new List<string>();
        foreach (string k in history.Keys)
        {
            DateTime dt;
            if (DateTime.TryParseExact(k, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) && dt < cutoff) remove.Add(k);
        }
        foreach (string k in remove) history.Remove(k);
    }

    public void Add(int seconds) { Record("studymoon", seconds); }

    /// <summary>Adds active study seconds for one category and persists the clock file.</summary>
    public void Record(string category, int seconds)
    {
        if (seconds <= 0) return;
        if (string.IsNullOrEmpty(category)) category = "studymoon";
        lock (gate)
        {
            string now = Today();
            if (date != now) { SealDayLocked(date); date = now; todaySeconds = 0; categorySeconds.Clear(); contextSeconds.Clear(); }
            todaySeconds += seconds;
            totalSeconds += seconds;
            long cur;
            categorySeconds.TryGetValue(category, out cur);
            categorySeconds[category] = cur + seconds;
            EnsureDayLocked(date);
            Dictionary<string, object> entry = history[date];
            Dictionary<string, object> cats = MiniJson.Obj(entry["categories"]);
            if (cats == null) { cats = new Dictionary<string, object>(); entry["categories"] = cats; }
            long hc = 0; object hv;
            if (cats.TryGetValue(category, out hv)) { try { hc = Convert.ToInt64(hv, CultureInfo.InvariantCulture); } catch { } }
            cats[category] = hc + seconds;
            long[] hours = entry.ContainsKey("hourly") ? ToHours(entry["hourly"]) : new long[24];
            int hour = DateTime.Now.Hour;
            if (hour < 0 || hour > 23) hour = 0;
            hours[hour] += seconds;
            entry["hourly"] = hours;
            currentCategory = category;
            PruneLocked();
            SaveLocked();
        }
    }

    /// <summary>记录聊天 / 网页浏览 / 工作 / 娱乐等非学习场景停留秒数，仅用于识别诊断，不计入学习总时长。</summary>
    public void RecordContext(string category, int seconds)
    {
        if (seconds <= 0) return;
        string c = string.IsNullOrEmpty(category) ? "other" : category;
        if (c != "chat" && c != "browse" && c != "work" && c != "entertainment") c = "other";
        lock (gate)
        {
            string now = Today();
            if (date != now) { SealDayLocked(date); date = now; todaySeconds = 0; categorySeconds.Clear(); contextSeconds.Clear(); }
            long cur;
            contextSeconds.TryGetValue(c, out cur);
            contextSeconds[c] = cur + seconds;
            EnsureDayLocked(date);
            Dictionary<string, object> entry = history[date];
            Dictionary<string, object> ctx = MiniJson.Obj(entry.ContainsKey("context") ? entry["context"] : null);
            if (ctx == null) { ctx = new Dictionary<string, object>(); entry["context"] = ctx; }
            long hc = 0; object hv;
            if (ctx.TryGetValue(c, out hv)) { try { hc = Convert.ToInt64(hv, CultureInfo.InvariantCulture); } catch { } }
            ctx[c] = hc + seconds;
            PruneLocked();
            SaveLocked();
        }
    }

    static long[] ToHours(object v)
    {
        long[] h = new long[24];
        long[] direct = v as long[];
        if (direct != null) { for (int i = 0; i < 24 && i < direct.Length; i++) h[i] = direct[i]; return h; }
        List<object> arr = v as List<object>;
        if (arr == null) return h;
        for (int i = 0; i < 24 && i < arr.Count; i++)
        {
            try { h[i] = Convert.ToInt64(arr[i], CultureInfo.InvariantCulture); } catch { }
        }
        return h;
    }

    public void SetStatus(string newState, string category, string app, int idleSec, string winTitle = "", string host = "", string scene = "", string source = "", string reason = "", double confidence = 0, string rule = "", string process = "")
    {
        lock (gate)
        {
            string key = newState + "|" + category + "|" + app + "|" + (idleSec / 5) + "|" + host + "|" + scene + "|" + source + "|" + rule;
            if (key == lastWriteKey) return;
            lastWriteKey = key;
            state = newState ?? "idle"; currentCategory = category ?? ""; currentApp = app ?? ""; idleSeconds = idleSec;
            currentProcess = process ?? ""; currentHost = host ?? ""; currentPageTitle = winTitle ?? ""; currentScene = scene ?? "";
            matchSource = source ?? ""; matchReason = reason ?? ""; matchedRule = rule ?? ""; matchConfidence = confidence;
            SaveLocked();
        }
    }

    public void SetBehavior(Dictionary<string, object> b)
    {
        lock (gate) { behavior = b; }
    }

    void SaveLocked()
    {
        try
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["todayDate"] = date; d["todaySeconds"] = todaySeconds; d["totalSeconds"] = totalSeconds;
            Dictionary<string, object> cs = new Dictionary<string, object>();
            foreach (KeyValuePair<string, long> kv in categorySeconds) cs[kv.Key] = kv.Value;
            d["categorySeconds"] = cs;
            Dictionary<string, object> cx = new Dictionary<string, object>();
            foreach (KeyValuePair<string, long> kv in contextSeconds) cx[kv.Key] = kv.Value;
            d["contextSeconds"] = cx;
            d["history"] = history;
            d["state"] = state; d["currentCategory"] = currentCategory; d["currentApp"] = currentApp; d["idleSeconds"] = idleSeconds;
            d["currentProcess"] = currentProcess; d["currentHost"] = currentHost; d["currentPageTitle"] = currentPageTitle;
            d["currentScene"] = currentScene; d["matchSource"] = matchSource; d["matchReason"] = matchReason;
            d["matchedRule"] = matchedRule; d["matchConfidence"] = matchConfidence;
            if (behavior != null) d["behavior"] = behavior;
            d["updatedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            File.WriteAllText(file, MiniJson.Write(d), Encoding.UTF8);
        }
        catch { }
    }
}
