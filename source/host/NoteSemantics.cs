using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// V10.2-M M5 note semantics: local hashed semantic embedding (optional external BGE HTTP adapter),
/// SQLite vector index, duplicate / related note detection, question structure analysis,
/// knowledge-topic clustering and structured note validation. Everything works offline.
/// </summary>
static class NoteSemantics
{
    public const int LocalDim = 192;
    public const string LocalModel = "studymoon-hash-zh-v1";
    public const double DupThreshold = 0.92;
    public const double MergeThreshold = 0.80;
    public const double RelatedThreshold = 0.65;

    // concept expansion groups improve short Chinese study notes that use different wording for the same topic
    static readonly string[][] Concepts = new string[][] {
        new string[] { "concept:complex", @"配合物|配位|配体|中心离子|内轨|外轨|络合|complex" },
        new string[] { "concept:hybrid", @"杂化|sp3|sp2|dsp2|d2sp3|sp3d2|VSEPR|构型|hybrid" },
        new string[] { "concept:crystalfield", @"晶体场|分裂能|高自旋|低自旋|t2g|CFSE|场强" },
        new string[] { "concept:orbital", @"分子轨道|键级|反键|成键|σ|π|大π键|离域" },
        new string[] { "concept:electron", @"电子排布|电子构型|洪特|泡利|核外电子|3d|4s" },
        new string[] { "concept:equilibrium", @"化学平衡|平衡常数|勒夏特列|转化率|Ksp|K°" },
        new string[] { "concept:electrochem", @"电化学|电极|原电池|电解|电动势|能斯特|E°|φ°" },
        new string[] { "concept:redox", @"氧化还原|氧化剂|还原剂|化合价|氧化数" },
        new string[] { "concept:bond", @"化学键|离子键|共价键|电负性|键能|键长" },
        new string[] { "concept:solution", @"溶液|浓度|pH|缓冲|水解|沉淀溶解|溶度积" },
        new string[] { "concept:thermo", @"热力学|焓|熵|吉布斯|ΔG|ΔH|ΔS" },
        new string[] { "concept:kinetics", @"动力学|速率|活化能|阿伦尼乌斯" },
        new string[] { "concept:organic", @"有机|官能团|同分异构|烃|醇|醛|酮|羧酸|酯|苯环" },
        new string[] { "concept:experiment", @"实验|误差|滴定|光谱|红外|核磁|质谱|XRD" },
        new string[] { "concept:calculus", @"极限|导数|微分|积分|级数|泰勒|偏导" },
        new string[] { "concept:probability", @"概率|分布|期望|方差|贝叶斯|回归" },
        new string[] { "concept:linalg", @"矩阵|特征值|特征向量|行列式|线性方程组" },
        new string[] { "concept:mechanics", @"力学|动量|刚体|磨损|Archard|受力|能量守恒" }
    };

    static uint Hash(string s)
    {
        uint h = 2166136261u;
        for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619u; }
        return h;
    }

    static string Normalize(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        StringBuilder sb = new StringBuilder();
        foreach (char c in text.Normalize(NormalizationForm.FormKC).ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == '[' || c == ']' || c == '(' || c == ')' || c == '^' || c == '+' || c == '-' || c == '=' || c == '°' || c == 'π' || c == 'σ')
                sb.Append(c);
            else if (char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsSymbol(c)) sb.Append(' ');
        }
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    static bool IsCjk(char c) { return c >= 0x4E00 && c <= 0x9FFF; }

    static void AddFeature(Dictionary<string, double> feats, string key, double weight)
    {
        double old; feats.TryGetValue(key, out old); feats[key] = old + weight;
    }

    /// <summary>Deterministic local semantic embedding: CJK unigram/bigram + ASCII word + formula tokens + concept expansion.</summary>
    public static double[] EmbedLocal(string text)
    {
        double[] v = new double[LocalDim];
        string norm = Normalize(text);
        if (norm.Length == 0) { v[0] = 0; return v; }
        Dictionary<string, double> feats = new Dictionary<string, double>();
        string compact = norm.Replace(" ", "");
        // CJK unigrams + bigrams
        for (int i = 0; i < compact.Length; i++)
        {
            char c = compact[i];
            if (IsCjk(c)) AddFeature(feats, "u:" + c, 0.85);
            if (i + 1 < compact.Length && IsCjk(c) && IsCjk(compact[i + 1]))
                AddFeature(feats, "b:" + c + compact[i + 1], 1.15);
        }
        // ASCII words / formulas / notation
        foreach (Match m in Regex.Matches(norm, @"[a-z0-9]+(?:[\[\]\(\)\+\-\^][a-z0-9]*)*"))
        {
            string w = m.Value;
            if (w.Length == 0) continue;
            AddFeature(feats, "w:" + w, w.Length <= 2 ? 0.35 : 1.25);
            if (w.Length >= 4) for (int i = 0; i + 3 <= w.Length; i++) AddFeature(feats, "c3:" + w.Substring(i, 3), 0.55);
        }
        foreach (string[] con in Concepts)
        {
            MatchCollection ms = Regex.Matches(norm, con[1], RegexOptions.IgnoreCase);
            if (ms.Count > 0) AddFeature(feats, con[0], 2.2 + 0.3 * Math.Min(3, ms.Count));
        }
        // signed feature hashing -> L2 normalized vector
        foreach (KeyValuePair<string, double> kv in feats)
        {
            uint h = Hash(kv.Key);
            int idx = (int)(h % (uint)LocalDim);
            double sign = ((h >> 31) & 1u) == 0 ? 1.0 : -1.0;
            v[idx] += sign * kv.Value;
        }
        NormalizeVector(v);
        return v;
    }

    static double Norm(double[] v)
    {
        if (v == null) return 0;
        double s = 0; foreach (double x in v) s += x * x; return Math.Sqrt(s);
    }

    static void NormalizeVector(double[] v)
    {
        double n = Norm(v); if (n <= 1e-12) return;
        for (int i = 0; i < v.Length; i++) v[i] /= n;
    }

    public static double Cosine(double[] a, double[] b)
    {
        if (a == null || b == null) return 0;
        int n = Math.Min(a.Length, b.Length); double dot = 0, na = 0, nb = 0;
        for (int i = 0; i < n; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
        if (na <= 1e-12 || nb <= 1e-12) return 0;
        return dot / Math.Sqrt(na * nb);
    }

    public static double Cosine(string a, string b)
    {
        return Cosine(EmbedLocal(a), EmbedLocal(b));
    }

    static List<double> ParseVector(object raw)
    {
        List<double> res = new List<double>();
        List<object> arr = raw as List<object>;
        if (arr != null)
        {
            foreach (object o in arr) { try { res.Add(Convert.ToDouble(o, CultureInfo.InvariantCulture)); } catch { } }
            return res;
        }
        string s = raw as string;
        if (s != null)
        {
            List<object> parsed = MiniJson.TryParse(s) as List<object>;
            if (parsed != null) foreach (object o in parsed) { try { res.Add(Convert.ToDouble(o, CultureInfo.InvariantCulture)); } catch { } }
        }
        return res;
    }

    public static Dictionary<string, object> Embed(StudyStore store, string text)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        RecognitionPolicy policy = RecognitionPolicy.Load(store);
        if (policy.ExternalEmbedConfigured)
        {
            try
            {
                string err;
                Dictionary<string, object> ext = EngineClient.Embed(store, text ?? "", 8000, out err);
                if (ext != null && ext.ContainsKey("vector"))
                {
                    List<double> vec = ParseVector(ext["vector"]);
                    if (vec.Count >= 16)
                    {
                        double[] a = vec.ToArray(); NormalizeVector(a);
                        string emModel = ext.ContainsKey("model") ? Convert.ToString(ext["model"], CultureInfo.InvariantCulture) : "external-embed";
                        RecordEmbedMeta(store, "external:" + EngineClient.Url(policy, "embed"), emModel);
                        res["vector"] = a; res["model"] = emModel;
                        res["dim"] = (long)a.Length; res["fallback"] = false; res["error"] = "";
                        return res;
                    }
                }
            }
            catch { }
        }
        double[] lv = EmbedLocal(text);
        RecordEmbedMeta(store, "local", LocalModel);
        res["vector"] = lv; res["model"] = LocalModel; res["dim"] = (long)lv.Length; res["fallback"] = true; res["error"] = "";
        return res;
    }

    static string LastEmbedSource = null, LastEmbedModel = null;
    static void RecordEmbedMeta(StudyStore store, string source, string model)
    {
        if (store == null) return;
        try
        {
            if (LastEmbedSource == source && LastEmbedModel == model && store.GetMeta("embed_last_model") == model && store.GetMeta("embed_last_source") == source) return;
            store.SetMeta("embed_last_source", source ?? "local");
            store.SetMeta("embed_last_model", model ?? LocalModel);
            LastEmbedSource = source; LastEmbedModel = model;
        }
        catch { }
    }

    static string CurrentSource(RecognitionPolicy p)
    {
        return p != null && p.ExternalEmbedConfigured ? "external:" + EngineClient.Url(p, "embed") : "local";
    }

    static string ExpectedModel(StudyStore store, RecognitionPolicy p, out bool sourceChanged)
    {
        string storedSource = "local", storedModel = LocalModel;
        try { if (store != null) { string ss = store.GetMeta("embed_last_source"); string sm = store.GetMeta("embed_last_model"); if (!string.IsNullOrEmpty(ss)) storedSource = ss; if (!string.IsNullOrEmpty(sm)) storedModel = sm; } } catch { }
        string cur = CurrentSource(p);
        sourceChanged = cur != storedSource;
        if (sourceChanged) return cur == "local" ? LocalModel : "待识别的外部嵌入模型";
        return storedModel;
    }

    public static Dictionary<string, object> ClassifySimilarity(double sim)
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["similarity"] = Math.Round(sim, 4);
        if (sim >= DupThreshold) { m["action"] = "duplicate"; m["actionLabel"] = "可能重复"; m["recommendation"] = "提示可能重复"; }
        else if (sim >= MergeThreshold) { m["action"] = "merge"; m["actionLabel"] = "推荐增量合并"; m["recommendation"] = "推荐增量合并"; }
        else if (sim >= RelatedThreshold) { m["action"] = "related"; m["actionLabel"] = "建立关联候选"; m["recommendation"] = "建立关联候选"; }
        else { m["action"] = "new"; m["actionLabel"] = "建议新建笔记"; m["recommendation"] = "建议新建笔记"; }
        return m;
    }

    // ---------------- SQLite vector index ----------------

    static SQLiteConnection Open(StudyStore store)
    {
        if (store == null || string.IsNullOrEmpty(store.DbPath)) return null;
        SQLiteConnection c = new SQLiteConnection("Data Source=" + store.DbPath + ";Version=3;");
        c.Open();
        return c;
    }

    public static void EnsureSchema(StudyStore store)
    {
        using (SQLiteConnection c = Open(store))
        {
            if (c == null) return;
            using (SQLiteCommand cmd = c.CreateCommand())
            {
                cmd.CommandText = "CREATE TABLE IF NOT EXISTS note_vectors(note_id TEXT PRIMARY KEY, model TEXT, dim INTEGER, vector TEXT, text_hash TEXT, updated_at TEXT);" +
                    "CREATE TABLE IF NOT EXISTS note_vectors_v2(note_id TEXT, model TEXT, dim INTEGER, vector TEXT, text_hash TEXT, updated_at TEXT, PRIMARY KEY(note_id, model));" +
                    "CREATE INDEX IF NOT EXISTS idx_vectors_v2_model ON note_vectors_v2(model);";
                cmd.ExecuteNonQuery();
                // 旧版单模型表 → V10.5-M 多模型分桶表迁移，保留原有向量不丢失
                try
                {
                    using (SQLiteCommand mig = c.CreateCommand())
                    {
                        mig.CommandText = "INSERT OR IGNORE INTO note_vectors_v2(note_id,model,dim,vector,text_hash,updated_at) SELECT note_id,model,dim,vector,text_hash,updated_at FROM note_vectors WHERE model IS NOT NULL AND model <> ''";
                        mig.ExecuteNonQuery();
                    }
                }
                catch { }
            }
        }
    }

    static string TextHash(string s)
    {
        using (SHA1 sha = SHA1.Create())
        {
            byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
            return Convert.ToBase64String(h);
        }
    }

    static string VecJson(double[] v)
    {
        StringBuilder sb = new StringBuilder(); sb.Append('[');
        for (int i = 0; i < v.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Math.Round(v[i], 6).ToString("0.######", CultureInfo.InvariantCulture));
        }
        sb.Append(']'); return sb.ToString();
    }

    public static string NoteText(Dictionary<string, object> note)
    {
        if (note == null) return "";
        string title = note.ContainsKey("title") ? Convert.ToString(note["title"], CultureInfo.InvariantCulture) : "";
        string plain = "";
        if (note.ContainsKey("plain") && note["plain"] != null) plain = Convert.ToString(note["plain"], CultureInfo.InvariantCulture);
        if (plain.Trim().Length == 0 && note.ContainsKey("doc")) plain = StudyStore.ExtractPlain(note["doc"]);
        if (plain.Trim().Length == 0 && note.ContainsKey("docText")) plain = Convert.ToString(note["docText"], CultureInfo.InvariantCulture);
        return ((title ?? "") + "\n" + (plain ?? "")).Trim();
    }

    public static Dictionary<string, object> IndexNote(StudyStore store, string noteId, string text)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = false; res["noteId"] = noteId ?? "";
        if (store == null || string.IsNullOrEmpty(store.DbPath) || string.IsNullOrEmpty(noteId)) { res["error"] = "索引存储不可用"; return res; }
        try
        {
            EnsureSchema(store);
            Dictionary<string, object> em = Embed(store, text ?? "");
            double[] vec = em["vector"] as double[];
            string model = Convert.ToString(em["model"], CultureInfo.InvariantCulture);
            string hash = TextHash((text ?? "") + "|" + model);
            string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            using (SQLiteConnection c = Open(store))
            {
                using (SQLiteTransaction tx = c.BeginTransaction())
                {
                    using (SQLiteCommand cmd = c.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = @"INSERT INTO note_vectors_v2(note_id,model,dim,vector,text_hash,updated_at) VALUES(@id,@m,@d,@v,@h,@u)
ON CONFLICT(note_id,model) DO UPDATE SET dim=excluded.dim,vector=excluded.vector,text_hash=excluded.text_hash,updated_at=excluded.updated_at";
                        cmd.Parameters.AddWithValue("@id", noteId); cmd.Parameters.AddWithValue("@m", model);
                        cmd.Parameters.AddWithValue("@d", vec.Length); cmd.Parameters.AddWithValue("@v", VecJson(vec));
                        cmd.Parameters.AddWithValue("@h", hash); cmd.Parameters.AddWithValue("@u", now);
                        cmd.ExecuteNonQuery();
                    }
                    // 兼容旧版本读取：单模型表镜像当前模型的向量
                    using (SQLiteCommand legacy = c.CreateCommand())
                    {
                        legacy.Transaction = tx;
                        legacy.CommandText = @"INSERT INTO note_vectors(note_id,model,dim,vector,text_hash,updated_at) VALUES(@id,@m,@d,@v,@h,@u)
ON CONFLICT(note_id) DO UPDATE SET model=excluded.model,dim=excluded.dim,vector=excluded.vector,text_hash=excluded.text_hash,updated_at=excluded.updated_at";
                        legacy.Parameters.AddWithValue("@id", noteId); legacy.Parameters.AddWithValue("@m", model);
                        legacy.Parameters.AddWithValue("@d", vec.Length); legacy.Parameters.AddWithValue("@v", VecJson(vec));
                        legacy.Parameters.AddWithValue("@h", hash); legacy.Parameters.AddWithValue("@u", now);
                        legacy.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
            }
            res["ok"] = true; res["model"] = model; res["dim"] = (long)vec.Length; res["fallback"] = em["fallback"]; res["textLength"] = (long)(text ?? "").Length;
            return res;
        }
        catch (Exception ex) { res["error"] = ex.Message; return res; }
    }

    public static void IndexNoteObject(StudyStore store, Dictionary<string, object> note)
    {
        if (store == null || note == null) return;
        string id = note.ContainsKey("id") ? Convert.ToString(note["id"], CultureInfo.InvariantCulture) : "";
        if (id.Length == 0) return;
        try { IndexNote(store, id, NoteText(note)); } catch { }
    }

    public static void RemoveIndex(StudyStore store, string noteId)
    {
        if (store == null || string.IsNullOrEmpty(store.DbPath) || string.IsNullOrEmpty(noteId)) return;
        try
        {
            EnsureSchema(store);
            using (SQLiteConnection c = Open(store))
            {
                using (SQLiteCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = "DELETE FROM note_vectors WHERE note_id=@id; DELETE FROM note_vectors_v2 WHERE note_id=@id";
                    cmd.Parameters.AddWithValue("@id", noteId); cmd.ExecuteNonQuery();
                }
            }
        }
        catch { }
    }

    class VecRow { public string noteId = "", model = ""; public double[] vec; }

    static List<VecRow> LoadVectors(StudyStore store, string model)
    {
        List<VecRow> list = new List<VecRow>();
        try
        {
            EnsureSchema(store);
            using (SQLiteConnection c = Open(store))
            {
                if (c == null) return list;
                using (SQLiteCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = "SELECT note_id,model,vector FROM note_vectors_v2 WHERE model=@m";
                    cmd.Parameters.AddWithValue("@m", model ?? "");
                    using (SQLiteDataReader r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            List<double> v = ParseVector(r.IsDBNull(2) ? "" : r.GetString(2));
                            if (v.Count == 0) continue;
                            VecRow row = new VecRow(); row.noteId = r.IsDBNull(0) ? "" : r.GetString(0); row.model = r.IsDBNull(1) ? "" : r.GetString(1); row.vec = v.ToArray();
                            list.Add(row);
                        }
                    }
                }
            }
        }
        catch { }
        return list;
    }

    static List<VecRow> LoadAllVectors(StudyStore store)
    {
        List<VecRow> list = new List<VecRow>();
        try
        {
            EnsureSchema(store);
            using (SQLiteConnection c = Open(store))
            {
                if (c == null) return list;
                using (SQLiteCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = "SELECT note_id,model,vector FROM note_vectors_v2";
                    using (SQLiteDataReader r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            List<double> v = ParseVector(r.IsDBNull(2) ? "" : r.GetString(2));
                            if (v.Count == 0) continue;
                            VecRow row = new VecRow(); row.noteId = r.IsDBNull(0) ? "" : r.GetString(0); row.model = r.IsDBNull(1) ? "" : r.GetString(1); row.vec = v.ToArray();
                            list.Add(row);
                        }
                    }
                }
            }
        }
        catch { }
        return list;
    }

    public static List<object> Buckets(StudyStore store)
    {
        Dictionary<string, Dictionary<string, object>> agg = new Dictionary<string, Dictionary<string, object>>();
        List<VecRow> rows = LoadAllVectors(store);
        foreach (VecRow row in rows)
        {
            Dictionary<string, object> b;
            if (!agg.TryGetValue(row.model, out b)) { b = new Dictionary<string, object>(); b["model"] = row.model; b["count"] = 0L; b["dim"] = (long)row.vec.Length; agg[row.model] = b; }
            b["count"] = Convert.ToInt64(b["count"]) + 1;
        }
        List<Dictionary<string, object>> list = agg.Values.ToList();
        list.Sort(delegate (Dictionary<string, object> x, Dictionary<string, object> y) { return Convert.ToInt64(y["count"]).CompareTo(Convert.ToInt64(x["count"])); });
        return list.Cast<object>().ToList();
    }

    static int ActiveNoteCount(StudyStore store)
    {
        int n = 0;
        try
        {
            foreach (Dictionary<string, object> note in store.LoadNotes())
            {
                string del = note.ContainsKey("deletedAt") && note["deletedAt"] != null ? Convert.ToString(note["deletedAt"], CultureInfo.InvariantCulture) : "";
                if (del.Length == 0) n++;
            }
        }
        catch { }
        return n;
    }

    public static Dictionary<string, object> RebuildAll(StudyStore store)
    {
        return RebuildAll(store, null);
    }

    public static Dictionary<string, object> RebuildAll(StudyStore store, Func<bool> cancelled)
    {
        Stopwatch sw = Stopwatch.StartNew();
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = false; res["indexed"] = 0L; res["removed"] = 0L; res["cancelled"] = false;
        if (store == null || string.IsNullOrEmpty(store.DbPath)) { res["error"] = "索引存储不可用"; return res; }
        try
        {
            EnsureSchema(store);
            List<Dictionary<string, object>> notes = store.LoadNotes();
            HashSet<string> active = new HashSet<string>();
            string model = LocalModel; long dim = LocalDim; int indexed = 0; int failed = 0; bool stopped = false;
            foreach (Dictionary<string, object> note in notes)
            {
                if (cancelled != null && cancelled()) { stopped = true; break; }
                string id = note.ContainsKey("id") ? Convert.ToString(note["id"], CultureInfo.InvariantCulture) : "";
                string del = note.ContainsKey("deletedAt") && note["deletedAt"] != null ? Convert.ToString(note["deletedAt"], CultureInfo.InvariantCulture) : "";
                if (id.Length == 0 || del.Length > 0) continue;
                active.Add(id);
                Dictionary<string, object> ir = IndexNote(store, id, NoteText(note));
                if (ir.ContainsKey("ok") && (bool)ir["ok"]) { indexed++; if (ir.ContainsKey("model")) model = Convert.ToString(ir["model"], CultureInfo.InvariantCulture); if (ir.ContainsKey("dim")) dim = Convert.ToInt64(ir["dim"]); }
                else failed++;
            }
            int removed = 0;
            if (!stopped)
            {
                List<VecRow> all = LoadAllVectors(store);
                using (SQLiteConnection c = Open(store))
                {
                    foreach (VecRow row in all)
                    {
                        if (active.Contains(row.noteId)) continue;
                        using (SQLiteCommand cmd = c.CreateCommand())
                        {
                            cmd.CommandText = "DELETE FROM note_vectors_v2 WHERE note_id=@id; DELETE FROM note_vectors WHERE note_id=@id";
                            cmd.Parameters.AddWithValue("@id", row.noteId); cmd.ExecuteNonQuery(); removed++;
                        }
                    }
                }
            }
            sw.Stop();
            res["ok"] = true; res["indexed"] = (long)indexed; res["failed"] = (long)failed; res["removed"] = (long)removed;
            res["model"] = model; res["dim"] = dim; res["durationMs"] = (long)sw.ElapsedMilliseconds;
            res["cancelled"] = stopped; res["buckets"] = Buckets(store);
            res["info"] = (stopped ? "已取消，已完成 " : "已为 ") + indexed + " 篇笔记重建语义向量（" + model + " · " + dim + " 维）";
            return res;
        }
        catch (Exception ex) { res["error"] = ex.Message; return res; }
    }

    static void EnsureIndexedForModel(StudyStore store, string model)
    {
        if (store == null || string.IsNullOrEmpty(store.DbPath) || string.IsNullOrEmpty(model)) return;
        try
        {
            List<VecRow> rows = LoadVectors(store, model);
            HashSet<string> have = new HashSet<string>();
            foreach (VecRow r in rows) have.Add(r.noteId);
            int active = 0;
            foreach (Dictionary<string, object> note in store.LoadNotes())
            {
                string id = note.ContainsKey("id") ? Convert.ToString(note["id"], CultureInfo.InvariantCulture) : "";
                string del = note.ContainsKey("deletedAt") && note["deletedAt"] != null ? Convert.ToString(note["deletedAt"], CultureInfo.InvariantCulture) : "";
                if (id.Length == 0 || del.Length > 0) continue;
                active++;
                if (!have.Contains(id))
                {
                    Dictionary<string, object> ir = IndexNote(store, id, NoteText(note));
                    if (ir.ContainsKey("model") && Convert.ToString(ir["model"]) == model) have.Add(id);
                }
            }
        }
        catch { }
    }

    static string EnsureIndexed(StudyStore store)
    {
        if (store == null || string.IsNullOrEmpty(store.DbPath)) return LocalModel;
        bool changed;
        string model = ExpectedModel(store, RecognitionPolicy.Load(store), out changed);
        if (model.StartsWith("待识别")) return model;
        EnsureIndexedForModel(store, model);
        return model;
    }

    public static Dictionary<string, object> RelatedNotes(StudyStore store, string text, string excludeNoteId, int limit)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true; res["matches"] = new List<object>(); res["thresholds"] = new Dictionary<string, object> {
            {"duplicate", DupThreshold}, {"merge", MergeThreshold}, {"related", RelatedThreshold}
        };
        if (store == null || string.IsNullOrEmpty(store.DbPath)) { res["matches"] = new List<object>(); res["model"] = LocalModel; res["info"] = "索引存储不可用，仅本地演示"; return res; }
        Dictionary<string, object> em = Embed(store, text ?? "");
        double[] qv = em["vector"] as double[];
        string qModel = Convert.ToString(em["model"], CultureInfo.InvariantCulture);
        EnsureIndexedForModel(store, qModel);
        res["model"] = em["model"]; res["dim"] = em["dim"]; res["fallback"] = em["fallback"];
        List<VecRow> rows = LoadVectors(store, qModel);
        Dictionary<string, Dictionary<string, object>> noteMap = new Dictionary<string, Dictionary<string, object>>();
        foreach (Dictionary<string, object> n in store.LoadNotes())
        {
            string id = n.ContainsKey("id") ? Convert.ToString(n["id"], CultureInfo.InvariantCulture) : "";
            if (id.Length > 0) noteMap[id] = n;
        }
        List<Dictionary<string, object>> matches = new List<Dictionary<string, object>>();
        foreach (VecRow row in rows)
        {
            if (!string.IsNullOrEmpty(excludeNoteId) && row.noteId == excludeNoteId) continue;
            Dictionary<string, object> note;
            if (!noteMap.TryGetValue(row.noteId, out note)) continue;
            string del = note.ContainsKey("deletedAt") && note["deletedAt"] != null ? Convert.ToString(note["deletedAt"], CultureInfo.InvariantCulture) : "";
            if (del.Length > 0) continue;
            double sim = Cosine(qv, row.vec);
            Dictionary<string, object> cls = ClassifySimilarity(sim);
            Dictionary<string, object> mm = new Dictionary<string, object>();
            mm["noteId"] = row.noteId;
            mm["title"] = note.ContainsKey("title") ? note["title"] : "未命名笔记";
            mm["subject"] = note.ContainsKey("subject") ? note["subject"] : "";
            mm["similarity"] = cls["similarity"]; mm["action"] = cls["action"]; mm["actionLabel"] = cls["actionLabel"]; mm["recommendation"] = cls["recommendation"];
            matches.Add(mm);
        }
        matches.Sort(delegate (Dictionary<string, object> a, Dictionary<string, object> b) { return Convert.ToDouble(b["similarity"]).CompareTo(Convert.ToDouble(a["similarity"])); });
        List<object> top = new List<object>();
        int max = limit <= 0 ? 5 : limit;
        for (int i = 0; i < matches.Count && i < max; i++) top.Add(matches[i]);
        res["matches"] = top; res["totalCandidates"] = (long)matches.Count;
        res["topAction"] = top.Count > 0 ? MiniJson.Obj(top[0])["action"] : "new";
        res["info"] = top.Count == 0 ? "还没有可比对的已有笔记，先保存几篇笔记或重建索引" : "已比对 " + matches.Count + " 篇笔记，返回最相似的 " + top.Count + " 篇";
        return res;
    }

    /// <summary>Question structure analysis with optional history and existing-note comparison.</summary>
    public static Dictionary<string, object> AnalyzeQuestion(StudyStore store, string text, List<string> history, bool useExistingNotes)
    {
        List<string> hist = history != null ? new List<string>(history) : new List<string>();
        if (useExistingNotes && store != null)
        {
            try
            {
                int added = 0;
                foreach (Dictionary<string, object> note in store.LoadNotes())
                {
                    if (added >= 20) break;
                    string del = note.ContainsKey("deletedAt") && note["deletedAt"] != null ? Convert.ToString(note["deletedAt"], CultureInfo.InvariantCulture) : "";
                    if (del.Length > 0) continue;
                    string nt = NoteText(note);
                    if (nt.Length > 10 && !hist.Contains(nt)) { hist.Add(nt); added++; }
                }
            }
            catch { }
        }
        Dictionary<string, object> res = QuestionAnalyzer.CompareHistory(text ?? "", hist);
        res["historyCount"] = (long)hist.Count;
        if (store != null && !string.IsNullOrEmpty(store.DbPath))
        {
            Dictionary<string, object> rel = RelatedNotes(store, text ?? "", "", 5);
            res["relatedNotes"] = rel.ContainsKey("matches") ? rel["matches"] : new List<object>();
            res["relatedInfo"] = rel.ContainsKey("info") ? rel["info"] : "";
        }
        else { res["relatedNotes"] = new List<object>(); res["relatedInfo"] = ""; }
        return res;
    }

    public static Dictionary<string, object> BuildStructuredNote(Dictionary<string, object> analysis)
    {
        Dictionary<string, object> note = new Dictionary<string, object>();
        string stem = analysis != null && analysis.ContainsKey("stem") ? Convert.ToString(analysis["stem"], CultureInfo.InvariantCulture) : "";
        string title = stem.Length > 0 ? stem.Replace("\n", " ") : "未命名题目";
        if (title.Length > 24) title = title.Substring(0, 24) + "…";
        note["title"] = title;
        note["subject"] = analysis != null && analysis.ContainsKey("subject") ? analysis["subject"] : "其他";
        note["chapter"] = analysis != null && analysis.ContainsKey("chapter") ? analysis["chapter"] : "未分类";
        note["original_question"] = stem;
        note["user_answer"] = analysis != null && analysis.ContainsKey("userAnswer") ? analysis["userAnswer"] : "";
        note["correct_answer"] = analysis != null && analysis.ContainsKey("correctAnswer") ? analysis["correctAnswer"] : "";
        note["knowledge_points"] = analysis != null && analysis.ContainsKey("knowledgePoints") ? analysis["knowledgePoints"] : new List<object>();
        note["reasoning_steps"] = analysis != null && analysis.ContainsKey("reasoningSteps") ? analysis["reasoningSteps"] : new List<object>();
        note["common_mistakes"] = analysis != null && analysis.ContainsKey("commonMistakes") ? analysis["commonMistakes"] : new List<object>();
        note["formulas"] = analysis != null && analysis.ContainsKey("formulas") ? analysis["formulas"] : new List<object>();
        note["related_notes"] = new List<object>();
        note["practice_questions"] = analysis != null && analysis.ContainsKey("derivedQuestions") ? analysis["derivedQuestions"] : new List<object>();
        note["sources"] = analysis != null && analysis.ContainsKey("sources") ? analysis["sources"] : new List<object>();
        return note;
    }

    static string Str(Dictionary<string, object> d, string key)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
        if (d[key] is List<object>) return MiniJson.Write(d[key]);
        return Convert.ToString(d[key], CultureInfo.InvariantCulture);
    }

    static bool HasNonEmptyField(Dictionary<string, object> d, string key)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return false;
        if (d[key] is string) return ((string)d[key]).Trim().Length > 0;
        if (d[key] is List<object>) return ((List<object>)d[key]).Count > 0;
        return true;
    }

    /// <summary>Validate structured note fields, formulas, original-text coverage and duplicate risk.</summary>
    public static Dictionary<string, object> ValidateNote(StudyStore store, Dictionary<string, object> note, string sourceText, string excludeNoteId)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        List<object> issues = new List<object>(), warnings = new List<object>(), valid = new List<object>(), missing = new List<object>();
        if (note == null) note = new Dictionary<string, object>();
        string[] required = new string[] { "title", "subject", "chapter", "original_question" };
        string[] listFields = new string[] { "knowledge_points", "reasoning_steps", "common_mistakes", "formulas", "related_notes", "practice_questions", "sources" };
        string[] allFields = new string[] { "title", "subject", "chapter", "original_question", "user_answer", "correct_answer", "knowledge_points", "reasoning_steps", "common_mistakes", "formulas", "related_notes", "practice_questions", "sources" };
        foreach (string f in allFields)
        {
            if (!note.ContainsKey(f)) { missing.Add(f); continue; }
            bool ok = true;
            if (Array.IndexOf(listFields, f) >= 0 && !(note[f] is List<object>)) ok = false;
            if (!ok) AddIssue(issues, "error", f, "字段类型应为数组");
            else valid.Add(f);
        }
        foreach (string f in required)
        {
            if (!HasNonEmptyField(note, f)) AddIssue(issues, "error", f, "必填字段为空");
        }
        if (string.IsNullOrEmpty(Str(note, "original_question"))) AddIssue(issues, "error", "original_question", "缺少原文，无法核对题目原意");
        if (note.ContainsKey("formulas") && note["formulas"] is List<object>)
        {
            int count = 0, bad = 0;
            foreach (object fo in (List<object>)note["formulas"])
            {
                string f = Convert.ToString(fo, CultureInfo.InvariantCulture); if (string.IsNullOrWhiteSpace(f)) continue;
                count++;
                if (!BracketsBalanced(f)) { bad++; AddIssue(warnings, "warning", "formulas", "公式括号不配对：" + f); continue; }
                try
                {
                    Dictionary<string, object> chem = ChemParser.AnalyzeText(f, 0.75);
                    Dictionary<string, object> sum = chem != null && chem.ContainsKey("summary") ? MiniJson.Obj(chem["summary"]) : null;
                    if (sum != null && sum.ContainsKey("needsConfirm") && (bool)sum["needsConfirm"] && (!sum.ContainsKey("hasChemistry") || !(bool)sum["hasChemistry"]))
                        AddIssue(warnings, "warning", "formulas", "公式疑似存在歧义，需人工确认：" + f);
                }
                catch { }
            }
            res["formulaCount"] = (long)count; res["formulaWarnings"] = (long)bad;
        }
        // original coverage: if source text is supplied, original_question must be a trimmed substring of normalized source
        if (sourceText != null && sourceText.Trim().Length > 0)
        {
            string oq = Str(note, "original_question");
            string srcN = Regex.Replace(sourceText, @"\s+", "");
            string oqN = Regex.Replace(oq, @"\s+", "");
            if (oqN.Length > 0 && srcN.IndexOf(oqN, StringComparison.OrdinalIgnoreCase) < 0)
            {
                // allow shorter first line match / OCR punctuation differences
                string head = oqN.Length > 18 ? oqN.Substring(0, 18) : oqN;
                if (srcN.IndexOf(head, StringComparison.OrdinalIgnoreCase) < 0)
                    AddIssue(warnings, "warning", "original_question", "结构化原文与输入文本不能逐字对应，请检查是否被改写");
            }
        }
        Dictionary<string, object> dup = null;
        if (store != null && !string.IsNullOrEmpty(store.DbPath))
        {
            string candidateText = Str(note, "title") + "\n" + Str(note, "original_question") + "\n" + Str(note, "correct_answer") + "\n" + Str(note, "knowledge_points");
            dup = RelatedNotes(store, candidateText, excludeNoteId, 3);
            if (dup.ContainsKey("matches") && dup["matches"] is List<object>)
            {
                foreach (object mo in (List<object>)dup["matches"])
                {
                    Dictionary<string, object> mm = MiniJson.Obj(mo); if (mm == null) continue;
                    string action = Convert.ToString(mm["action"]);
                    if (action == "duplicate") AddIssue(warnings, "warning", "duplicate", "与笔记「" + mm["title"] + "」相似度 " + Math.Round(Convert.ToDouble(mm["similarity"]) * 100) + "%，可能重复");
                    else if (action == "merge") AddIssue(warnings, "warning", "duplicate", "与笔记「" + mm["title"] + "」相似度 " + Math.Round(Convert.ToDouble(mm["similarity"]) * 100) + "%，推荐增量合并");
                }
            }
        }
        int errors = issues.Count(x => Convert.ToString(MiniJson.Obj(x)["level"]) == "error");
        res["ok"] = errors == 0;
        res["issues"] = issues; res["warnings"] = warnings; res["validFields"] = valid; res["missingFields"] = missing;
        res["duplicate"] = dup;
        int total = allFields.Length; int score = Math.Max(0, total - missing.Count - (errors + warnings.Count) / 2);
        res["completeness"] = Math.Round((double)score / total, 3);
        res["summary"] = errors == 0 ? (warnings.Count == 0 ? "字段与公式校验通过" : "必填字段通过，" + warnings.Count + " 条提醒") : errors + " 个错误需修正";
        return res;
    }

    static void AddIssue(List<object> list, string level, string field, string message)
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["level"] = level; m["field"] = field; m["message"] = message; list.Add(m);
    }

    static bool BracketsBalanced(string s)
    {
        int b = 0, p = 0;
        foreach (char c in s)
        {
            if (c == '[') b++; else if (c == ']') { b--; if (b < 0) return false; }
            else if (c == '(') p++; else if (c == ')') { p--; if (p < 0) return false; }
        }
        return b == 0 && p == 0;
    }

    public static Dictionary<string, object> BackfillNote(StudyStore store, Dictionary<string, object> note)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        if (note == null) note = new Dictionary<string, object>();
        string plain = "";
        if (note.ContainsKey("plain") && note["plain"] != null) plain = Convert.ToString(note["plain"], CultureInfo.InvariantCulture);
        if (plain.Trim().Length == 0 && note.ContainsKey("doc")) plain = StudyStore.ExtractPlain(note["doc"]);
        Dictionary<string, object> a = QuestionAnalyzer.Analyze(plain);
        Dictionary<string, object> structured = BuildStructuredNote(a);
        string title = note.ContainsKey("title") ? Convert.ToString(note["title"], CultureInfo.InvariantCulture) : "";
        if (!string.IsNullOrWhiteSpace(title)) structured["title"] = title;
        if (note.ContainsKey("subject") && Convert.ToString(note["subject"]).Length > 0 && Convert.ToString(note["subject"]) != "其他") structured["subject"] = note["subject"];
        res["ok"] = true; res["note"] = structured; res["analysis"] = a;
        string exclude = note.ContainsKey("id") ? Convert.ToString(note["id"], CultureInfo.InvariantCulture) : "";
        res["validation"] = ValidateNote(store, structured, plain, exclude);
        return res;
    }

    public static Dictionary<string, object> TopicClusters(StudyStore store, double threshold)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true; res["clusters"] = new List<object>(); res["singletons"] = 0L; res["threshold"] = Math.Round(threshold, 2);
        if (store == null || string.IsNullOrEmpty(store.DbPath)) { res["info"] = "索引存储不可用"; return res; }
        RecognitionPolicy tp = RecognitionPolicy.Load(store);
        string tModel;
        if (tp.ExternalEmbedConfigured)
        {
            Dictionary<string, object> tem = Embed(store, "");
            tModel = Convert.ToString(tem["model"], CultureInfo.InvariantCulture);
            EnsureIndexedForModel(store, tModel);
        }
        else tModel = EnsureIndexed(store);
        List<VecRow> rows = LoadVectors(store, tModel); Dictionary<string, Dictionary<string, object>> notes = new Dictionary<string, Dictionary<string, object>>();
        foreach (Dictionary<string, object> n in store.LoadNotes())
        {
            string id = n.ContainsKey("id") ? Convert.ToString(n["id"], CultureInfo.InvariantCulture) : "";
            string del = n.ContainsKey("deletedAt") && n["deletedAt"] != null ? Convert.ToString(n["deletedAt"], CultureInfo.InvariantCulture) : "";
            if (id.Length > 0 && del.Length == 0) notes[id] = n;
        }
        rows = rows.Where(r => notes.ContainsKey(r.noteId)).ToList();
        int nRows = rows.Count; int[] parent = new int[nRows]; for (int i = 0; i < nRows; i++) parent[i] = i;
        Func<int, int> find = null; find = delegate (int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
        double th = threshold > 0 ? threshold : RelatedThreshold;
        for (int i = 0; i < nRows; i++)
            for (int j = i + 1; j < nRows; j++)
                if (Cosine(rows[i].vec, rows[j].vec) >= th) { int a = find(i), b = find(j); if (a != b) parent[b] = a; }
        Dictionary<int, List<int>> groups = new Dictionary<int, List<int>>();
        for (int i = 0; i < nRows; i++) { int r = find(i); if (!groups.ContainsKey(r)) groups[r] = new List<int>(); groups[r].Add(i); }
        List<Dictionary<string, object>> clusters = new List<Dictionary<string, object>>(); int singles = 0;
        foreach (KeyValuePair<int, List<int>> g in groups)
        {
            if (g.Value.Count < 2) { singles += g.Value.Count; continue; }
            List<object> ids = new List<object>(), titles = new List<object>(); double sum = 0; int pairs = 0;
            foreach (int idx in g.Value)
            {
                string id = rows[idx].noteId; ids.Add(id); titles.Add(notes[id].ContainsKey("title") ? notes[id]["title"] : "未命名笔记");
                for (int j = 0; j < g.Value.Count; j++) if (j > g.Value.IndexOf(idx)) { sum += Cosine(rows[idx].vec, rows[j].vec); pairs++; }
            }
            Dictionary<string, object> cl = new Dictionary<string, object>();
            cl["topic"] = titles.Count > 0 ? titles[0] : "学习主题";
            cl["noteIds"] = ids; cl["titles"] = titles; cl["count"] = (long)ids.Count;
            cl["avgSimilarity"] = pairs > 0 ? Math.Round(sum / pairs, 3) : 0;
            cl["suggestion"] = "建议合并整理为同一主题，并保留 " + ids.Count + " 道原题";
            clusters.Add(cl);
        }
        clusters.Sort(delegate (Dictionary<string, object> a, Dictionary<string, object> b) { return Convert.ToInt64(b["count"]).CompareTo(Convert.ToInt64(a["count"])); });
        List<object> outClusters = new List<object>(); foreach (Dictionary<string, object> c in clusters) outClusters.Add(c);
        res["clusters"] = outClusters; res["singletons"] = (long)singles;
        res["info"] = clusters.Count > 0 ? "发现 " + clusters.Count + " 个可合并主题" : "暂未发现可合并的相似笔记主题";
        return res;
    }

    public static Dictionary<string, object> Status(StudyStore store)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true; res["localModel"] = LocalModel; res["localDim"] = (long)LocalDim;
        res["thresholds"] = new Dictionary<string, object> { {"duplicate", DupThreshold}, {"merge", MergeThreshold}, {"related", RelatedThreshold} };
        RecognitionPolicy p = RecognitionPolicy.Load(store);
        res["externalEmbedConfigured"] = p.ExternalEmbedConfigured;
        res["mode"] = p.Mode; res["modeLabel"] = p.ModeLabel;
        int indexed = 0; int active = 0; int orphaned = 0; int stale = 0; string model = LocalModel; bool sourceChanged = false;
        List<object> buckets = new List<object>();
        if (store != null && !string.IsNullOrEmpty(store.DbPath))
        {
            try
            {
                EnsureSchema(store);
                model = ExpectedModel(store, p, out sourceChanged);
                List<VecRow> all = LoadAllVectors(store);
                Dictionary<string, int> counts = new Dictionary<string, int>();
                HashSet<string> activeIds = new HashSet<string>();
                foreach (Dictionary<string, object> n in store.LoadNotes())
                {
                    string del = n.ContainsKey("deletedAt") && n["deletedAt"] != null ? Convert.ToString(n["deletedAt"], CultureInfo.InvariantCulture) : "";
                    if (del.Length == 0 && n.ContainsKey("id")) activeIds.Add(Convert.ToString(n["id"], CultureInfo.InvariantCulture));
                }
                active = activeIds.Count;
                foreach (VecRow row in all)
                {
                    int c; counts.TryGetValue(row.model, out c); counts[row.model] = c + 1;
                    if (!activeIds.Contains(row.noteId)) orphaned++;
                }
                counts.TryGetValue(model, out indexed);
                stale = Math.Max(0, active - indexed);
                buckets = Buckets(store);
            }
            catch { }
        }
        res["indexed"] = (long)indexed; res["activeNotes"] = (long)active; res["model"] = model;
        res["stale"] = (long)stale; res["staleCount"] = (long)stale; res["orphaned"] = (long)orphaned;
        res["sourceChanged"] = sourceChanged; res["buckets"] = buckets; res["bucketCount"] = (long)buckets.Count;
        string bucketText = buckets.Count > 0 ? " · " + buckets.Count + " 个模型桶" : "";
        res["info"] = "本地向量索引 " + indexed + "/" + active + " 篇 · " + model + bucketText
            + (stale > 0 ? " · 有 " + stale + " 篇待重建（模型分桶已过期）" : "")
            + (p.ExternalEmbedConfigured ? "（已配置外部嵌入接口）" : "（离线本地向量，BGE 接口可配置）");
        return res;
    }
}