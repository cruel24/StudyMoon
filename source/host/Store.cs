using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

/// <summary>
/// StudyMoon V9 local data layer: SQLite + assets + V8 migration + backups.
/// One short-lived connection per operation keeps the database safe across restores.
/// </summary>
class StudyStore
{
    public readonly string Root, DbPath, AssetsDir, BackupDir, WebViewDir, WebDir, SettingsFile, StudyFile;
    public static readonly string[] Subjects = { "化学", "数学", "物理", "生物", "英语", "语文", "政治", "历史", "地理", "计算机", "专业课", "其他" };

    public StudyStore(string root)
    {
        Root = root;
        DbPath = Path.Combine(root, "studymoon.db");
        AssetsDir = Path.Combine(root, "assets");
        BackupDir = Path.Combine(root, "backups");
        WebViewDir = Path.Combine(root, "webview2");
        WebDir = Path.Combine(root, "web");
        SettingsFile = Path.Combine(root, "settings.json");
        StudyFile = Path.Combine(root, "study-v9.json");
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(AssetsDir);
        Directory.CreateDirectory(BackupDir);
        EnsureSchema();
        ProtectSecretsAtRest();
    }

    /// <summary>V10.9-M：把旧版本以明文存放在 SQLite 里的 API Key 迁移为 DPAPI 密文。</summary>
    void ProtectSecretsAtRest()
    {
        try
        {
            string raw = GetMeta("ai");
            if (raw == null) return;
            Dictionary<string, object> ai = MiniJson.Obj(MiniJson.TryParse(raw));
            if (ai == null || !SecretProtector.HasPlaintextAiSecrets(ai)) return;
            SetMeta("ai", Json(SecretProtector.SealAi(ai)));
        }
        catch { }
    }

    // ------------------------------------------------------------------ SQLite core
    SQLiteConnection Open()
    {
        SQLiteConnection c = new SQLiteConnection("Data Source=" + DbPath + ";Version=3;");
        c.Open();
        try
        {
            using (SQLiteCommand pc = c.CreateCommand())
            {
                pc.CommandText = "PRAGMA busy_timeout=5000; PRAGMA synchronous=NORMAL;";
                pc.ExecuteNonQuery();
            }
        }
        catch { }
        return c;
    }

    void EnsureSchema()
    {
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS kv(key TEXT PRIMARY KEY, value TEXT);
CREATE TABLE IF NOT EXISTS notes(id TEXT PRIMARY KEY, data TEXT, title TEXT, subject TEXT, folder_id TEXT, favorite INTEGER DEFAULT 0, deleted INTEGER DEFAULT 0, updated_at TEXT, created_at TEXT);
CREATE TABLE IF NOT EXISTS history(id INTEGER PRIMARY KEY AUTOINCREMENT, note_id TEXT, data TEXT, title TEXT, saved_at TEXT);
CREATE TABLE IF NOT EXISTS folders(id TEXT PRIMARY KEY, data TEXT, sort INTEGER DEFAULT 0);
CREATE TABLE IF NOT EXISTS mistakes(id TEXT PRIMARY KEY, data TEXT, due_at TEXT, subject TEXT, updated_at TEXT);
CREATE TABLE IF NOT EXISTS inbox(id TEXT PRIMARY KEY, data TEXT, created_at TEXT);
CREATE TABLE IF NOT EXISTS note_vectors(note_id TEXT PRIMARY KEY, model TEXT, dim INTEGER, vector TEXT, text_hash TEXT, updated_at TEXT);
CREATE TABLE IF NOT EXISTS note_vectors_v2(note_id TEXT, model TEXT, dim INTEGER, vector TEXT, text_hash TEXT, updated_at TEXT, PRIMARY KEY(note_id, model));
CREATE INDEX IF NOT EXISTS idx_notes_updated ON notes(updated_at);
CREATE INDEX IF NOT EXISTS idx_notes_subject ON notes(subject);
CREATE INDEX IF NOT EXISTS idx_notes_deleted ON notes(deleted);
CREATE INDEX IF NOT EXISTS idx_history_note ON history(note_id);
CREATE INDEX IF NOT EXISTS idx_vectors_v2_model ON note_vectors_v2(model);
";
            cmd.ExecuteNonQuery();
            try
            {
                using (SQLiteCommand w = c.CreateCommand())
                {
                    w.CommandText = "PRAGMA journal_mode=WAL;";
                    w.ExecuteNonQuery();
                }
            }
            catch { }
        }
    }

    /// <summary>FULL WAL checkpoint；返回是否未遇到 busy 阻塞。失败/busy 由调用方决定降级策略，不再静默吞掉。</summary>
    bool Checkpoint()
    {
        try
        {
            using (SQLiteConnection c = Open())
            using (SQLiteCommand cmd = c.CreateCommand())
            {
                cmd.CommandText = "PRAGMA wal_checkpoint(FULL);";
                object busy = cmd.ExecuteScalar();
                long busyFlag = busy == null || busy == DBNull.Value ? 0 : Convert.ToInt64(busy, CultureInfo.InvariantCulture);
                if (busyFlag == 1)
                {
                    System.Threading.Thread.Sleep(200);
                    busy = cmd.ExecuteScalar();
                    busyFlag = busy == null || busy == DBNull.Value ? 0 : Convert.ToInt64(busy, CultureInfo.InvariantCulture);
                }
                return busyFlag == 0;
            }
        }
        catch { return false; }
    }

    /// <summary>
    /// 用 SQLite 自身的 VACUUM INTO 生成一致性快照（在线备份，不拷贝半写的主库/WAL 文件）。
    /// 目标文件必须不存在；失败返回 false，由调用方降级为主库文件拷贝并标注警告。
    /// </summary>
    bool TrySnapshotDb(string dstFile)
    {
        try
        {
            if (File.Exists(dstFile)) File.Delete(dstFile);
            using (SQLiteConnection c = Open())
            using (SQLiteCommand cmd = c.CreateCommand())
            {
                cmd.CommandText = "VACUUM INTO @dst;";
                cmd.Parameters.AddWithValue("@dst", dstFile);
                cmd.ExecuteNonQuery();
            }
            return File.Exists(dstFile) && new FileInfo(dstFile).Length > 0;
        }
        catch { return false; }
    }

    void DeleteDbSidecars()
    {
        try { if (File.Exists(DbPath + "-wal")) File.Delete(DbPath + "-wal"); } catch { }
        try { if (File.Exists(DbPath + "-shm")) File.Delete(DbPath + "-shm"); } catch { }
    }

    public string GetMeta(string key)
    {
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT value FROM kv WHERE key=@k";
            cmd.Parameters.AddWithValue("@k", key);
            object v = cmd.ExecuteScalar();
            return v == null || v == DBNull.Value ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
        }
    }

    public void SetMeta(string key, string value)
    {
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO kv(key,value) VALUES(@k,@v) ON CONFLICT(key) DO UPDATE SET value=excluded.value";
            cmd.Parameters.AddWithValue("@k", key);
            cmd.Parameters.AddWithValue("@v", (object)value ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
    }

    static string Now() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); }

    static string S(Dictionary<string, object> o, string k, string def)
    {
        if (o == null) return def;
        object v;
        if (!o.TryGetValue(k, out v) || v == null) return def;
        string s = v as string;
        if (s != null) return s;
        return Convert.ToString(v, CultureInfo.InvariantCulture);
    }

    static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }
    static List<object> Arr(object o) { return o as List<object>; }

    static string Json(object o) { return MiniJson.Write(o); }

    // ------------------------------------------------------------------ notes
    public List<Dictionary<string, object>> LoadNotes()
    {
        List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT data FROM notes ORDER BY updated_at DESC";
            using (SQLiteDataReader r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(r.GetString(0)));
                    if (d != null) list.Add(d);
                }
            }
        }
        return list;
    }

    void UpsertNote(Dictionary<string, object> n)
    {
        string id = S(n, "id", "");
        if (id.Length == 0) return;
        string now = Now();
        if (S(n, "createdAt", "").Length == 0) n["createdAt"] = now;
        if (S(n, "updatedAt", "").Length == 0) n["updatedAt"] = now;
        n["folderId"] = n.ContainsKey("folderId") && n["folderId"] != null ? n["folderId"] : null;
        n["favorite"] = IsTruthy(n.ContainsKey("favorite") ? n["favorite"] : null);
        n["deletedAt"] = n.ContainsKey("deletedAt") ? n["deletedAt"] : null;
        List<object> tags = n.ContainsKey("tags") ? AsStringList(n["tags"]) : new List<object>();
        n["tags"] = tags;
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = @"INSERT INTO notes(id,data,title,subject,folder_id,favorite,deleted,updated_at,created_at)
VALUES(@id,@data,@title,@subject,@folder,@fav,@del,@upd,@crt)
ON CONFLICT(id) DO UPDATE SET data=excluded.data,title=excluded.title,subject=excluded.subject,folder_id=excluded.folder_id,favorite=excluded.favorite,deleted=excluded.deleted,updated_at=excluded.updated_at,created_at=excluded.created_at";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@data", Json(n));
            cmd.Parameters.AddWithValue("@title", S(n, "title", "未命名笔记"));
            cmd.Parameters.AddWithValue("@subject", S(n, "subject", "其他"));
            cmd.Parameters.AddWithValue("@folder", n["folderId"] ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@fav", IsTruthy(n["favorite"]) ? 1 : 0);
            cmd.Parameters.AddWithValue("@del", S(n, "deletedAt", "").Length > 0 ? 1 : 0);
            cmd.Parameters.AddWithValue("@upd", S(n, "updatedAt", now));
            cmd.Parameters.AddWithValue("@crt", S(n, "createdAt", now));
            cmd.ExecuteNonQuery();
        }
    }

    public Dictionary<string, object> SaveNote(Dictionary<string, object> raw)
    {
        Dictionary<string, object> n = MiniJson.Obj(MiniJson.TryParse(Json(raw)));
        if (n == null) n = raw;
        string id = S(n, "id", "");
        if (id.Length == 0) { id = "n" + DateTime.Now.ToString("yyyyMMddHHmmssfff"); n["id"] = id; }
        string now = Now();
        if (S(n, "createdAt", "").Length == 0) n["createdAt"] = now;
        n["updatedAt"] = now;
        n["folderId"] = n.ContainsKey("folderId") && n["folderId"] != null ? n["folderId"] : null;
        n["favorite"] = IsTruthy(n.ContainsKey("favorite") ? n["favorite"] : null);
        n["deletedAt"] = n.ContainsKey("deletedAt") ? n["deletedAt"] : null;
        List<object> tags = n.ContainsKey("tags") ? AsStringList(n["tags"]) : new List<object>();
        n["tags"] = tags;
        // 笔记写入与历史版本写入放在同一事务：崩溃/回滚时两者一致，不会出现“笔记已改、历史未追加”
        string docJson = Json(n.ContainsKey("doc") ? n["doc"] : null);
        using (SQLiteConnection c = Open())
        using (SQLiteTransaction tx = c.BeginTransaction())
        {
            try
            {
                using (SQLiteCommand cmd = c.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"INSERT INTO notes(id,data,title,subject,folder_id,favorite,deleted,updated_at,created_at)
VALUES(@id,@data,@title,@subject,@folder,@fav,@del,@upd,@crt)
ON CONFLICT(id) DO UPDATE SET data=excluded.data,title=excluded.title,subject=excluded.subject,folder_id=excluded.folder_id,favorite=excluded.favorite,deleted=excluded.deleted,updated_at=excluded.updated_at,created_at=excluded.created_at";
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.Parameters.AddWithValue("@data", Json(n));
                    cmd.Parameters.AddWithValue("@title", S(n, "title", "未命名笔记"));
                    cmd.Parameters.AddWithValue("@subject", S(n, "subject", "其他"));
                    cmd.Parameters.AddWithValue("@folder", n["folderId"] ?? (object)DBNull.Value);
                    cmd.Parameters.AddWithValue("@fav", IsTruthy(n["favorite"]) ? 1 : 0);
                    cmd.Parameters.AddWithValue("@del", S(n, "deletedAt", "").Length > 0 ? 1 : 0);
                    cmd.Parameters.AddWithValue("@upd", S(n, "updatedAt", now));
                    cmd.Parameters.AddWithValue("@crt", S(n, "createdAt", now));
                    cmd.ExecuteNonQuery();
                }
                long lastId = -1; string lastDoc = null;
                using (SQLiteCommand q = c.CreateCommand())
                {
                    q.Transaction = tx;
                    q.CommandText = "SELECT id,data FROM history WHERE note_id=@id ORDER BY id DESC LIMIT 1";
                    q.Parameters.AddWithValue("@id", id);
                    using (SQLiteDataReader r = q.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            lastId = r.GetInt64(0);
                            Dictionary<string, object> hd = MiniJson.Obj(MiniJson.TryParse(r.IsDBNull(1) ? "" : r.GetString(1)));
                            lastDoc = Json(hd != null && hd.ContainsKey("doc") ? hd["doc"] : null);
                        }
                    }
                }
                // 仅当内容完全相同时跳过版本；内容不同一律新增快照（不再用 90s 窗口 UPDATE 覆盖上一条，中间版本可回滚），仍受 40 条上限裁剪
                bool sameDoc = lastId >= 0 && lastDoc == docJson;
                if (!sameDoc)
                {
                    using (SQLiteCommand ins = c.CreateCommand())
                    {
                        ins.Transaction = tx;
                        ins.CommandText = "INSERT INTO history(note_id,data,title,saved_at) VALUES(@nid,@data,@title,@at)";
                        ins.Parameters.AddWithValue("@nid", id);
                        ins.Parameters.AddWithValue("@data", Json(n));
                        ins.Parameters.AddWithValue("@title", S(n, "title", "未命名笔记"));
                        ins.Parameters.AddWithValue("@at", now);
                        ins.ExecuteNonQuery();
                    }
                }
                using (SQLiteCommand t = c.CreateCommand())
                {
                    t.Transaction = tx;
                    t.CommandText = "DELETE FROM history WHERE note_id=@id AND id NOT IN (SELECT id FROM history WHERE note_id=@id ORDER BY id DESC LIMIT 40)";
                    t.Parameters.AddWithValue("@id", id);
                    t.ExecuteNonQuery();
                }
                tx.Commit();
            }
            catch
            {
                try { tx.Rollback(); } catch { }
                throw;
            }
        }
        return n;
    }

    static bool IsTruthy(object v)
    {
        if (v == null) return false;
        if (v is bool) return (bool)v;
        if (v is long) return (long)v != 0;
        if (v is int) return (int)v != 0;
        if (v is double) return (double)v != 0;
        string s = Convert.ToString(v, CultureInfo.InvariantCulture).ToLowerInvariant();
        return s == "1" || s == "true" || s == "yes";
    }

    static List<object> AsStringList(object v)
    {
        List<object> list = new List<object>();
        if (v == null) return list;
        List<object> l = v as List<object>;
        if (l != null) { foreach (object o in l) if (o != null) list.Add(Convert.ToString(o, CultureInfo.InvariantCulture)); return list; }
        string s = v as string;
        if (s == null) { list.Add(Convert.ToString(v, CultureInfo.InvariantCulture)); return list; }
        s = s.Trim();
        if (s.Length == 0) return list;
        if (s.StartsWith("[") || s.StartsWith("{"))
        {
            List<object> parsed = MiniJson.TryParse(s) as List<object>;
            if (parsed != null) { foreach (object o in parsed) if (o != null) list.Add(Convert.ToString(o, CultureInfo.InvariantCulture)); return list; }
        }
        foreach (string part in s.Split(new char[] { '\n', '，', ',', '；', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string t = part.Trim();
            if (t.Length > 0) list.Add(t);
        }
        return list;
    }

    public Dictionary<string, object> DeleteNote(string id, bool delete)
    {
        Dictionary<string, object> note = FindNote(id);
        if (note != null)
        {
            note["deletedAt"] = delete ? Now() : null;
            UpsertNote(note);
        }
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["ok"] = true;
        return res;
    }

    Dictionary<string, object> FindNote(string id)
    {
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT data FROM notes WHERE id=@id";
            cmd.Parameters.AddWithValue("@id", id);
            object v = cmd.ExecuteScalar();
            if (v == null || v == DBNull.Value) return null;
            return MiniJson.Obj(MiniJson.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture)));
        }
    }

    public Dictionary<string, object> PurgeNote(string id)
    {
        using (SQLiteConnection c = Open())
        {
            using (SQLiteCommand cmd = c.CreateCommand()) { cmd.CommandText = "DELETE FROM notes WHERE id=@id"; cmd.Parameters.AddWithValue("@id", id); cmd.ExecuteNonQuery(); }
            using (SQLiteCommand cmd = c.CreateCommand()) { cmd.CommandText = "DELETE FROM history WHERE note_id=@id"; cmd.Parameters.AddWithValue("@id", id); cmd.ExecuteNonQuery(); }
        }
        Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = true; return res;
    }

    public Dictionary<string, object> GetHistory(string noteId)
    {
        List<object> versions = new List<object>();
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT id,data,title,saved_at FROM history WHERE note_id=@id ORDER BY id DESC LIMIT 40";
            cmd.Parameters.AddWithValue("@id", noteId);
            using (SQLiteDataReader r = cmd.ExecuteReader())
            {
                while (r.Read())
                {
                    Dictionary<string, object> hd = MiniJson.Obj(MiniJson.TryParse(r.IsDBNull(1) ? "" : r.GetString(1)));
                    Dictionary<string, object> v = new Dictionary<string, object>();
                    v["id"] = r.GetInt64(0);
                    v["noteId"] = noteId;
                    v["title"] = r.IsDBNull(2) ? (hd != null ? S(hd, "title", "") : "") : r.GetString(2);
                    v["savedAt"] = r.IsDBNull(3) ? "" : r.GetString(3);
                    v["wordCount"] = hd != null && hd.ContainsKey("wordCount") ? hd["wordCount"] : 0;
                    v["preview"] = hd != null ? S(hd, "preview", "") : "";
                    versions.Add(v);
                }
            }
        }
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["versions"] = versions;
        return res;
    }

    public Dictionary<string, object> GetHistoryVersion(object vidObj)
    {
        long vid;
        if (!long.TryParse(Convert.ToString(vidObj, CultureInfo.InvariantCulture), out vid)) { vid = -1; }
        Dictionary<string, object> res = new Dictionary<string, object>();
        if (vid < 0) { res["error"] = "版本不存在"; return res; }
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT data FROM history WHERE id=@id";
            cmd.Parameters.AddWithValue("@id", vid);
            object v = cmd.ExecuteScalar();
            if (v == null || v == DBNull.Value) { res["error"] = "版本不存在"; return res; }
            Dictionary<string, object> hd = MiniJson.Obj(MiniJson.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture)));
            res["doc"] = hd != null && hd.ContainsKey("doc") ? hd["doc"] : null;
            res["title"] = hd != null ? S(hd, "title", "") : "";
            res["savedAt"] = hd != null ? S(hd, "savedAt", "") : "";
        }
        return res;
    }

    // ------------------------------------------------------------------ folders / mistakes / inbox
    public List<Dictionary<string, object>> LoadFolders()
    {
        List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            // 排序以独立的 sort 列为准，并覆盖写回 data JSON，避免 reorderFolders 只更新列后前端仍按旧 data.sort 排序而刷新回退
            cmd.CommandText = "SELECT data, sort FROM folders ORDER BY sort ASC, rowid ASC";
            using (SQLiteDataReader r = cmd.ExecuteReader())
                while (r.Read())
                {
                    Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(r.GetString(0)));
                    if (d == null) continue;
                    long sort = 0;
                    try { sort = Convert.ToInt64(r.GetValue(1), CultureInfo.InvariantCulture); } catch { }
                    d["sort"] = sort;
                    list.Add(d);
                }
        }
        return list;
    }

    public Dictionary<string, object> SaveFolder(Dictionary<string, object> f)
    {
        if (f == null) return Fail("文件夹为空");
        string id = S(f, "id", "");
        if (id.Length == 0) { id = "f" + DateTime.Now.ToString("yyyyMMddHHmmssfff"); f["id"] = id; }
        if (!f.ContainsKey("parentId")) f["parentId"] = null;
        if (!f.ContainsKey("sort")) f["sort"] = 0;
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO folders(id,data,sort) VALUES(@id,@data,@sort) ON CONFLICT(id) DO UPDATE SET data=excluded.data,sort=excluded.sort";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@data", Json(f));
            long sort = 0; long.TryParse(S(f, "sort", "0"), out sort);
            cmd.Parameters.AddWithValue("@sort", sort);
            cmd.ExecuteNonQuery();
        }
        Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = true; res["folder"] = f; return res;
    }

    public Dictionary<string, object> DeleteFolder(string id)
    {
        // 递归收集所有后代文件夹（兼容旧数据中可能存在的多层目录/悬空父级），避免删顶层后留下孤儿文件夹
        List<Dictionary<string, object>> folders = LoadFolders();
        HashSet<string> idSet = new HashSet<string>();
        idSet.Add(id);
        bool added = true;
        while (added)
        {
            added = false;
            foreach (Dictionary<string, object> f in folders)
            {
                string fid = S(f, "id", "");
                if (idSet.Contains(fid)) continue;
                if (idSet.Contains(S(f, "parentId", ""))) { idSet.Add(fid); added = true; }
            }
        }
        List<string> ids = new List<string>(idSet);
        using (SQLiteConnection c = Open())
        using (SQLiteTransaction tx = c.BeginTransaction())
        {
            try
            {
                foreach (Dictionary<string, object> n in LoadNotes())
                {
                    if (!idSet.Contains(S(n, "folderId", ""))) continue;
                    n["folderId"] = null;
                    using (SQLiteCommand uc = c.CreateCommand())
                    {
                        uc.Transaction = tx;
                        uc.CommandText = "UPDATE notes SET data=@data WHERE id=@id";
                        uc.Parameters.AddWithValue("@data", Json(n));
                        uc.Parameters.AddWithValue("@id", S(n, "id", ""));
                        uc.ExecuteNonQuery();
                    }
                }
                foreach (string fid in ids)
                {
                    using (SQLiteCommand cmd = c.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = "DELETE FROM folders WHERE id=@id";
                        cmd.Parameters.AddWithValue("@id", fid);
                        cmd.ExecuteNonQuery();
                    }
                }
                tx.Commit();
            }
            catch
            {
                try { tx.Rollback(); } catch { }
                throw;
            }
        }
        Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = true; return res;
    }

    public Dictionary<string, object> ReorderFolders(List<object> ids)
    {
        int i = 0;
        using (SQLiteConnection c = Open())
        using (SQLiteTransaction tx = c.BeginTransaction())
        {
            try
            {
                foreach (object o in ids)
                {
                    string fid = Convert.ToString(o, CultureInfo.InvariantCulture);
                    int sort = i++;
                    object raw = null;
                    using (SQLiteCommand sel = c.CreateCommand())
                    {
                        sel.Transaction = tx;
                        sel.CommandText = "SELECT data FROM folders WHERE id=@id";
                        sel.Parameters.AddWithValue("@id", fid);
                        raw = sel.ExecuteScalar();
                    }
                    if (raw == null || raw == DBNull.Value) continue;
                    Dictionary<string, object> fd = MiniJson.Obj(MiniJson.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture)));
                    using (SQLiteCommand cmd = c.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        if (fd != null)
                        {
                            fd["sort"] = sort;
                            cmd.CommandText = "UPDATE folders SET sort=@sort, data=@data WHERE id=@id";
                            cmd.Parameters.AddWithValue("@data", Json(fd));
                        }
                        else
                        {
                            cmd.CommandText = "UPDATE folders SET sort=@sort WHERE id=@id";
                        }
                        cmd.Parameters.AddWithValue("@sort", sort);
                        cmd.Parameters.AddWithValue("@id", fid);
                        cmd.ExecuteNonQuery();
                    }
                }
                tx.Commit();
            }
            catch
            {
                try { tx.Rollback(); } catch { }
                throw;
            }
        }
        Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = true; return res;
    }

    public List<Dictionary<string, object>> LoadMistakes()
    {
        List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT data FROM mistakes ORDER BY updated_at DESC";
            using (SQLiteDataReader r = cmd.ExecuteReader())
                while (r.Read()) { Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(r.GetString(0))); if (d != null) list.Add(d); }
        }
        return list;
    }

    public Dictionary<string, object> SaveMistake(Dictionary<string, object> m)
    {
        if (m == null) return Fail("错题内容为空");
        string id = S(m, "id", "");
        if (id.Length == 0) { id = "m" + DateTime.Now.ToString("yyyyMMddHHmmssfff"); m["id"] = id; }
        string now = Now();
        m["updatedAt"] = now;
        string due = S(m, "due", S(m, "dueAt", ""));
        if (due.Length == 0 && m.ContainsKey("fsrs") && Obj(m["fsrs"]) != null) due = S(Obj(m["fsrs"]), "due", "");
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = @"INSERT INTO mistakes(id,data,due_at,subject,updated_at) VALUES(@id,@data,@due,@subj,@upd)
ON CONFLICT(id) DO UPDATE SET data=excluded.data,due_at=excluded.due_at,subject=excluded.subject,updated_at=excluded.updated_at";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@data", Json(m));
            cmd.Parameters.AddWithValue("@due", due);
            cmd.Parameters.AddWithValue("@subj", S(m, "subject", "其他"));
            cmd.Parameters.AddWithValue("@upd", now);
            cmd.ExecuteNonQuery();
        }
        Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = true; res["mistake"] = m; return res;
    }

    public List<Dictionary<string, object>> LoadInbox()
    {
        List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT data FROM inbox ORDER BY created_at DESC";
            using (SQLiteDataReader r = cmd.ExecuteReader())
                while (r.Read()) { Dictionary<string, object> d = MiniJson.Obj(MiniJson.TryParse(r.GetString(0))); if (d != null) list.Add(d); }
        }
        return list;
    }

    public Dictionary<string, object> SaveInboxItem(Dictionary<string, object> it)
    {
        if (it == null) return Fail("条目为空");
        string id = S(it, "id", "");
        if (id.Length == 0) { id = "ib" + DateTime.Now.ToString("yyyyMMddHHmmssfff"); it["id"] = id; }
        if (S(it, "createdAt", "").Length == 0) it["createdAt"] = Now();
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO inbox(id,data,created_at) VALUES(@id,@data,@at) ON CONFLICT(id) DO UPDATE SET data=excluded.data,created_at=excluded.created_at";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@data", Json(it));
            cmd.Parameters.AddWithValue("@at", S(it, "createdAt", Now()));
            cmd.ExecuteNonQuery();
        }
        Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = true; res["item"] = it; return res;
    }

    public Dictionary<string, object> DeleteSimple(string table, string id)
    {
        using (SQLiteConnection c = Open())
        using (SQLiteCommand cmd = c.CreateCommand())
        {
            cmd.CommandText = "DELETE FROM " + table + " WHERE id=@id";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
        }
        Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = true; return res;
    }

    // ------------------------------------------------------------------ settings / AI
    public Dictionary<string, object> DefaultSettings()
    {
        Dictionary<string, object> shortcuts = new Dictionary<string, object>();
        shortcuts["capture"] = "Alt+Q";
        shortcuts["selection"] = "Alt+Shift+S";
        Dictionary<string, object> s = new Dictionary<string, object>();
        s["shortcuts"] = shortcuts;
        s["dailyReviewLimit"] = 20L;
        s["animations"] = true;
        s["theme"] = "dark";
        Dictionary<string, object> sd = new Dictionary<string, object>();
        sd["enabled"] = true;
        sd["wps"] = true; sd["pdf"] = true; sd["studymoon"] = true; sd["chatgpt"] = true; sd["aiChat"] = true; sd["webStudy"] = true;
        sd["customRules"] = new List<object>();
        sd["idleObserve"] = 60L; sd["idleRemind"] = 180L; sd["idlePause"] = 300L;
        sd["entertainmentPause"] = true; sd["petHints"] = true;
        s["studyDetect"] = sd;
        Dictionary<string, object> engines = new Dictionary<string, object>();
        engines["ocr"] = ""; engines["layout"] = ""; engines["formula"] = ""; engines["handwriting"] = ""; engines["embed"] = "";
        Dictionary<string, object> rec = new Dictionary<string, object>();
        rec["mode"] = "balanced"; rec["engines"] = engines;
        s["recognition"] = rec;
        return s;
    }

    public Dictionary<string, object> DefaultAi()
    {
        Dictionary<string, object> a = new Dictionary<string, object>();
        a["mode"] = "manual";
        a["modeTitle"] = "豆包工作（复制桥接）";
        a["modes"] = AiModes();
        a["providers"] = new Dictionary<string, object>();
        a["taskModels"] = new Dictionary<string, object>();
        a["editProvider"] = "manual";
        return a;
    }

    static List<object> AiModes()
    {
        string[,] pairs = { { "deepseek", "DeepSeek（主用）" }, { "auto", "自动（推荐）" }, { "manual", "豆包工作（复制桥接）" }, { "offline", "离线（只用本地整理）" }, { "ark", "豆包 · 火山方舟" }, { "ollama", "Ollama 本地" }, { "lmstudio", "LM Studio 本地" }, { "custom", "自定义接口" } };
        List<object> list = new List<object>();
        for (int i = 0; i < pairs.GetLength(0); i++)
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["id"] = pairs[i, 0]; m["name"] = pairs[i, 1]; list.Add(m);
        }
        return list;
    }

    public Dictionary<string, object> LoadSettings()
    {
        string raw = GetMeta("settings");
        Dictionary<string, object> def = DefaultSettings();
        Dictionary<string, object> saved = raw != null ? MiniJson.Obj(MiniJson.TryParse(raw)) : null;
        if (saved == null) return def;
        foreach (KeyValuePair<string, object> kv in saved) def[kv.Key] = kv.Value;
        // merge studyDetect defaults so older settings keep working after V9.4 upgrade
        Dictionary<string, object> defSd = Obj(DefaultSettings()["studyDetect"]);
        Dictionary<string, object> savedSd = Obj(def.ContainsKey("studyDetect") ? def["studyDetect"] : null);
        if (savedSd != null) foreach (KeyValuePair<string, object> kv in savedSd) defSd[kv.Key] = kv.Value;
        def["studyDetect"] = defSd;
        // merge recognition defaults (mode + external engine endpoints) so upgrades keep working
        Dictionary<string, object> defRec = Obj(DefaultSettings()["recognition"]);
        Dictionary<string, object> savedRec = Obj(def.ContainsKey("recognition") ? def["recognition"] : null);
        if (savedRec != null) foreach (KeyValuePair<string, object> kv in savedRec) defRec[kv.Key] = kv.Value;
        Dictionary<string, object> defEng = Obj(Obj(DefaultSettings()["recognition"])["engines"]);
        Dictionary<string, object> savedEng = Obj(defRec.ContainsKey("engines") ? defRec["engines"] : null);
        if (savedEng != null) foreach (KeyValuePair<string, object> kv in savedEng) defEng[kv.Key] = kv.Value;
        defRec["engines"] = defEng;
        def["recognition"] = defRec;
        return def;
    }

    public Dictionary<string, object> SaveSettings(Dictionary<string, object> incoming)
    {
        Dictionary<string, object> cur = LoadSettings();
        if (incoming != null) foreach (KeyValuePair<string, object> kv in incoming) cur[kv.Key] = kv.Value;
        SetMeta("settings", Json(cur));
        Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = true; res["settings"] = cur; return res;
    }

    public Dictionary<string, object> LoadAi()
    {
        string raw = GetMeta("ai");
        Dictionary<string, object> def = DefaultAi();
        Dictionary<string, object> saved = raw != null ? MiniJson.Obj(MiniJson.TryParse(raw)) : null;
        if (saved != null)
        {
            foreach (KeyValuePair<string, object> kv in saved) def[kv.Key] = kv.Value;
        }
        def["modes"] = AiModes();
        if (!def.ContainsKey("taskModels") || !(def["taskModels"] is Dictionary<string, object>)) def["taskModels"] = new Dictionary<string, object>();
        // Repair DeepSeek base URL saved by older builds (e.g. https://api.deepseek.com/flash → official endpoint).
        Dictionary<string, object> provs = Obj(def.ContainsKey("providers") ? def["providers"] : null);
        Dictionary<string, object> dsProv = Obj(provs != null && provs.ContainsKey("deepseek") ? provs["deepseek"] : null);
        if (dsProv != null)
        {
            string dsUrl = S(dsProv, "baseUrl", "");
            if (dsUrl.Length == 0 || dsUrl.IndexOf("api.deepseek.com", StringComparison.OrdinalIgnoreCase) >= 0) dsProv["baseUrl"] = "https://api.deepseek.com";
            // V8 遗留的 deepseek-chat 已不在官方 /models 列表中；升级到当前官方模型名（deepseek-flash 已在真实接口验证）
            string dsModel = S(dsProv, "model", "");
            if (dsModel.Length == 0 || dsModel.Equals("deepseek-chat", StringComparison.OrdinalIgnoreCase)) dsProv["model"] = "deepseek-flash";
        }
        string mode = S(def, "mode", "manual");
        string title = mode;
        foreach (object o in AiModes())
        {
            Dictionary<string, object> m = Obj(o);
            if (m != null && S(m, "id", "") == mode) title = S(m, "name", mode);
        }
        def["modeTitle"] = title;
        // V10.9-M：数据库内保存 DPAPI 密文，这里解密为运行时明文供现有 UI / AI 桥接使用。
        SecretProtector.UnsealAi(def);
        return def;
    }

    public Dictionary<string, object> SaveAi(Dictionary<string, object> config)
    {
        Dictionary<string, object> ai = LoadAi();
        if (config != null)
        {
            string mode = S(config, "mode", "");
            if (mode.Length > 0) ai["mode"] = mode;
            string pid = S(config, "providerId", S(config, "id", ""));
            if (pid.Length > 0)
            {
                Dictionary<string, object> providers = Obj(ai["providers"]);
                if (providers == null) { providers = new Dictionary<string, object>(); ai["providers"] = providers; }
                Dictionary<string, object> p = Obj(providers.ContainsKey(pid) ? providers[pid] : null);
                if (p == null) p = new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> kv in config) p[kv.Key] = kv.Value;
                providers[pid] = p;
            }
            Dictionary<string, object> tm = Obj(config.ContainsKey("taskModels") ? config["taskModels"] : null);
            if (tm != null)
            {
                Dictionary<string, object> curTm = Obj(ai["taskModels"]);
                if (curTm == null) { curTm = new Dictionary<string, object>(); ai["taskModels"] = curTm; }
                foreach (KeyValuePair<string, object> kv in tm) curTm[kv.Key] = kv.Value;
            }
        }
        string curMode = S(ai, "mode", "manual");
        string curTitle = curMode;
        foreach (object o in AiModes())
        {
            Dictionary<string, object> m = Obj(o);
            if (m != null && S(m, "id", "") == curMode) curTitle = S(m, "name", curMode);
        }
        ai["modeTitle"] = curTitle;
        // V10.9-M：写库前只加密副本，返回值仍是解密后的运行时配置
        Dictionary<string, object> sealedAi = SecretProtector.SealAi(ai);
        SetMeta("ai", Json(sealedAi != null ? sealedAi : ai));
        Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = true; res["ai"] = LoadAi(); return res;
    }

    // ------------------------------------------------------------------ bootstrap / search
    public Dictionary<string, object> Bootstrap(StudyStats.Brief studyBrief)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        List<Dictionary<string, object>> notes = LoadNotes();
        Dictionary<string, object> last = null;
        foreach (Dictionary<string, object> n in notes) if (S(n, "deletedAt", "").Length == 0) { last = n; break; }
        res["notes"] = notes;
        res["folders"] = LoadFolders();
        res["mistakes"] = LoadMistakes();
        res["inbox"] = LoadInbox();
        res["settings"] = LoadSettings();
        res["ai"] = LoadAi();
        Dictionary<string, object> paths = new Dictionary<string, object>();
        paths["dataDir"] = Root; paths["assetsDir"] = AssetsDir; paths["backupDir"] = BackupDir;
        paths["dbPath"] = DbPath; paths["webDir"] = WebDir;
        paths["v8Dir"] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StudyTrackerV2");
        res["paths"] = paths;
        res["study"] = studyBrief.ToMap();
        res["migration"] = GetMeta("migration") != null ? MiniJson.TryParse(GetMeta("migration")) : null;
        string demo = GetMeta("demo");
        res["demo"] = demo == "1";
        bool first = GetMeta("first_run") == null;
        res["firstRun"] = first;
        res["empty"] = notes.Count == 0;
        res["lastNote"] = last;
        if (GetMeta("first_run") == null) SetMeta("first_run", "1");
        return res;
    }

    public Dictionary<string, object> Search(string query)
    {
        return SearchRank.Search(LoadNotes(), query, 20);
    }

    // ------------------------------------------------------------------ demo state
    public void SeedDemo(Dictionary<string, object> state)
    {
        if (state == null) return;
        using (SQLiteConnection c = Open())
        {
            foreach (string t in new string[] { "notes", "history", "folders", "mistakes", "inbox" })
                using (SQLiteCommand cmd = c.CreateCommand()) { cmd.CommandText = "DELETE FROM " + t; cmd.ExecuteNonQuery(); }
        }
        List<object> folders = Arr(state.ContainsKey("folders") ? state["folders"] : null);
        if (folders != null)
        {
            int sort = 0;
            foreach (object o in folders)
            {
                Dictionary<string, object> f = Obj(o); if (f == null) continue;
                if (!f.ContainsKey("sort")) f["sort"] = sort;
                SaveFolder(f); sort++;
            }
        }
        List<object> notes = Arr(state.ContainsKey("notes") ? state["notes"] : null);
        if (notes != null)
        {
            foreach (object o in notes)
            {
                Dictionary<string, object> n = Obj(o); if (n == null) continue;
                string plain = S(n, "plain", "");
                if (plain.Length == 0 && n.ContainsKey("doc")) plain = ExtractPlain(n["doc"]);
                n["plain"] = plain;
                if (!n.ContainsKey("wordCount") || n["wordCount"] == null) n["wordCount"] = (long)plain.Length;
                if (S(n, "preview", "").Length == 0) n["preview"] = plain.Length > 78 ? plain.Substring(0, 78) : plain;
                UpsertNote(n);
            }
        }
        List<object> mistakes = Arr(state.ContainsKey("mistakes") ? state["mistakes"] : null);
        if (mistakes != null) foreach (object o in mistakes) { Dictionary<string, object> m = Obj(o); if (m != null) SaveMistake(m); }
        List<object> inbox = Arr(state.ContainsKey("inbox") ? state["inbox"] : null);
        if (inbox != null) foreach (object o in inbox) { Dictionary<string, object> it = Obj(o); if (it != null) SaveInboxItem(it); }
        Dictionary<string, object> settings = Obj(state.ContainsKey("settings") ? state["settings"] : null);
        if (settings != null) SetMeta("settings", Json(settings));
        Dictionary<string, object> ai = Obj(state.ContainsKey("ai") ? state["ai"] : null);
        if (ai != null) SetMeta("ai", Json(ai));
        try
        {
            string src = Path.Combine(WebDir, "app", "demo-assets", "demo-question.png");
            if (File.Exists(src)) File.Copy(src, Path.Combine(AssetsDir, "demo-question.png"), true);
        }
        catch { }
        SetMeta("demo", "1");
    }

    public static string ExtractPlain(object doc)
    {
        StringBuilder sb = new StringBuilder();
        WalkPlain(doc, sb);
        return sb.ToString().Trim();
    }

    static void WalkPlain(object nodeObj, StringBuilder sb)
    {
        Dictionary<string, object> node = Obj(nodeObj);
        if (node == null) return;
        string type = S(node, "type", "");
        if (type == "text") { sb.Append(S(node, "text", "")); return; }
        if (type == "studyCard")
        {
            Dictionary<string, object> attrs = Obj(node.ContainsKey("attrs") ? node["attrs"] : null);
            if (attrs != null) sb.Append(S(attrs, "title", "")).Append(' ');
        }
        if (type == "mathInline" || type == "mathBlock")
        {
            Dictionary<string, object> attrs = Obj(node.ContainsKey("attrs") ? node["attrs"] : null);
            if (attrs != null) sb.Append(S(attrs, "latex", "")).Append(' ');
            return;
        }
        List<object> content = Arr(node.ContainsKey("content") ? node["content"] : null);
        if (content != null) foreach (object ch in content) WalkPlain(ch, sb);
        if (type == "paragraph" || type == "heading" || type == "listItem") sb.Append('\n');
    }

    // ------------------------------------------------------------------ V8 migration
    public void EnsureMigration(StudyStore store)
    {
        if (GetMeta("v8_migrated") != null) return;
        string v8 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StudyTrackerV2");
        string notesDir = Path.Combine(v8, "notes");
        string notesJson = Path.Combine(notesDir, "notes.json");
        if (!File.Exists(notesJson)) { SetMeta("v8_migrated", "none"); return; }
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string backup = Path.Combine(BackupDir, "v8_backup_" + stamp);
        Directory.CreateDirectory(backup);
        CopyFileSafe(notesJson, Path.Combine(backup, "notes", "notes.json"));
        CopyFileSafe(Path.Combine(notesDir, "ai-config.json"), Path.Combine(backup, "notes", "ai-config.json"));
        CopyFileSafe(Path.Combine(notesDir, "handwriting.json"), Path.Combine(backup, "notes", "handwriting.json"));
        CopyFileSafe(Path.Combine(v8, "time-v4.csv"), Path.Combine(backup, "time-v4.csv"));
        CopyDirectory(Path.Combine(notesDir, "assets"), Path.Combine(backup, "notes", "assets"));
        int images = CopyDirectory(Path.Combine(notesDir, "assets"), AssetsDir); // copies, never moves

        int count = 0;
        try
        {
            object parsed = MiniJson.TryParse(File.ReadAllText(notesJson, Encoding.UTF8));
            List<object> arr = parsed as List<object>;
            if (arr == null)
            {
                Dictionary<string, object> wrapper = Obj(parsed);
                if (wrapper != null) arr = Arr(wrapper.ContainsKey("notes") ? wrapper["notes"] : wrapper.ContainsKey("items") ? wrapper["items"] : null);
            }
            if (arr != null)
            {
                foreach (object o in arr)
                {
                    Dictionary<string, object> raw = Obj(o);
                    if (raw == null) continue;
                    Dictionary<string, object> note = ConvertV8Note(raw);
                    UpsertNote(note);
                    count++;
                }
            }
        }
        catch (Exception ex)
        {
            SetMeta("migration_error", ex.Message);
        }
        // import V8 ai config if present (kept as bridge config, model calls stay untouched)
        try
        {
            string aiPath = Path.Combine(notesDir, "ai-config.json");
            if (File.Exists(aiPath))
            {
                Dictionary<string, object> old = MiniJson.Obj(MiniJson.TryParse(File.ReadAllText(aiPath, Encoding.UTF8)));
                if (old != null && GetMeta("ai") == null)
                {
                    Dictionary<string, object> ai = LoadAi();
                    foreach (KeyValuePair<string, object> kv in old) ai[kv.Key] = kv.Value;
                    Dictionary<string, object> sealedAi = SecretProtector.SealAi(ai);
                    SetMeta("ai", Json(sealedAi != null ? sealedAi : ai));
                }
            }
        }
        catch { }

        Dictionary<string, object> mig = new Dictionary<string, object>();
        mig["fromV8"] = true;
        mig["count"] = count;
        mig["images"] = images;
        mig["migratedAt"] = Now();
        mig["backup"] = backup;
        mig["v8Dir"] = v8;
        SetMeta("migration", Json(mig));
        SetMeta("v8_migrated", "1");
    }

    static void CopyFileSafe(string src, string dst)
    {
        try
        {
            if (!File.Exists(src)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, true);
        }
        catch { }
    }

    static void CopyDocuments(string src, string dst)
    {
        if ((File.GetAttributes(src) & FileAttributes.ReparsePoint) != 0) return;
        if (Directory.Exists(dst) && (File.GetAttributes(dst) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("资料目录为链接，无法安全备份或恢复");
        Directory.CreateDirectory(dst);
        foreach (string sub in Directory.GetDirectories(src))
            CopyDocuments(sub, Path.Combine(dst, Path.GetFileName(sub)));
        foreach (string file in Directory.GetFiles(src))
        {
            string target = Path.Combine(dst, Path.GetFileName(file));
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
            if (File.Exists(target) && (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("资料文件为链接，无法安全覆盖");
            File.Copy(file, target, true);
        }
    }

    /// <summary>恢复前把现有目录挪到带时间戳的 .bak 旁目录；返回备份路径，失败返回 null。</summary>
    static string MoveAside(string dir, string stamp)
    {
        if (!Directory.Exists(dir)) return null;
        string bak = dir + ".bak_" + stamp;
        try { Directory.Move(dir, bak); return bak; } catch { return null; }
    }

    static int CopyDirectory(string src, string dst)
    {
        int n = 0;
        try
        {
            if (!Directory.Exists(src)) return 0;
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
            {
                string target = Path.Combine(dst, Path.GetFileName(f));
                if (!File.Exists(target)) { File.Copy(f, target, false); n++; }
            }
        }
        catch { }
        return n;
    }

    static string StripJsonPrefix(string raw, out Dictionary<string, object> parsed)
    {
        parsed = null;
        if (string.IsNullOrEmpty(raw)) return raw ?? "";
        string t = raw.Trim();
        if (!t.StartsWith("{")) return raw;
        parsed = MiniJson.Obj(MiniJson.TryParse(t));
        if (parsed != null) return "";
        // V8 occasionally stored a valid JSON object followed by trailing OCR/notes text.
        int depth = 0; bool inStr = false, esc = false;
        for (int i = 0; i < t.Length; i++)
        {
            char c = t[i];
            if (inStr)
            {
                if (esc) esc = false;
                else if (c == '\\') esc = true;
                else if (c == '"') inStr = false;
            }
            else if (c == '"') inStr = true;
            else if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0)
                {
                    parsed = MiniJson.Obj(MiniJson.TryParse(t.Substring(0, i + 1)));
                    break;
                }
            }
        }
        return parsed != null ? "" : raw;
    }

    static string ListEntryText(object o)
    {
        if (o == null) return "";
        Dictionary<string, object> d = o as Dictionary<string, object>;
        if (d != null)
        {
            // V8 的 definitions 是 {term, definition} 对象数组，不能直接 Convert.ToString 成类型名
            string term = MiniJson.Str(d, "term", "").Trim();
            string def = MiniJson.Str(d, "definition", "").Trim();
            if (def.Length == 0) def = MiniJson.Str(d, "def", "").Trim();
            if (term.Length > 0 && def.Length > 0) return term + "：" + def;
            if (def.Length > 0) return def;
            if (term.Length > 0) return term;
            return "";
        }
        return Convert.ToString(o);
    }

    static List<string> ListFrom(object v)
    {
        List<string> list = new List<string>();
        if (v == null) return list;
        List<object> l = v as List<object>;
        if (l != null)
        {
            foreach (object o in l)
            {
                string t = ListEntryText(o).Trim();
                if (t.Length > 0) list.Add(t);
            }
            return list;
        }
        string s = Convert.ToString(v).Trim();
        if (s.StartsWith("{")) return list; // garbled JSON fragment, not a real list
        if (s.StartsWith("["))
        {
            List<object> parsed = MiniJson.TryParse(s) as List<object>;
            if (parsed != null) return ListFrom(parsed);
        }
        foreach (string part in s.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            string t = part.Trim();
            if (t.Length > 0) list.Add(t);
        }
        return list;
    }

    static List<string> FieldList(Dictionary<string, object> raw, string key, Dictionary<string, object> embedded)
    {
        List<string> outList = new List<string>();
        if (embedded != null && embedded.ContainsKey(key))
        {
            outList = ListFrom(embedded[key]);
            if (outList.Count > 0) return outList.Distinct().ToList();
        }
        object v = raw != null && raw.ContainsKey(key) ? raw[key] : null;
        return ListFrom(v).Distinct().ToList();
    }

    Dictionary<string, object> ConvertV8Note(Dictionary<string, object> raw)
    {
        Dictionary<string, object> et; Dictionary<string, object> eb;
        string titleRaw = MiniJson.Str(raw, "title", "");
        string textRaw = MiniJson.Str(raw, "text", "");
        StripJsonPrefix(titleRaw, out et);
        StripJsonPrefix(textRaw, out eb);
        Dictionary<string, object> meta = et ?? eb;
        string title = et != null ? MiniJson.Str(et, "title", "") : (titleRaw.TrimStart().StartsWith("{") ? "" : titleRaw);
        if (title.Trim().Length == 0 && meta != null) title = MiniJson.Str(meta, "title", "");
        if (title.Trim().Length == 0) title = "V8 笔记";
        string subject = MiniJson.Str(raw, "subject", "");
        if (subject.Trim().Length == 0 && meta != null) subject = MiniJson.Str(meta, "subject", "");
        if (subject.Trim().Length == 0) subject = "其他";
        string summaryRaw = MiniJson.Str(raw, "summary", "");
        string summary = summaryRaw.TrimStart().StartsWith("{") ? "" : summaryRaw;
        if (summary.Trim().Length == 0 && meta != null) summary = MiniJson.Str(meta, "summary", "");
        List<string> points = FieldList(raw, "points", meta);
        List<string> pitfalls = FieldList(raw, "pitfalls", meta);
        List<string> definitions = FieldList(raw, "definitions", meta);
        List<string> tags = FieldList(raw, "tags", meta);
        string question = eb == null ? textRaw : "";
        if (summary.Trim().Length == 0 && eb != null) summary = MiniJson.Str(eb, "summary", "");
        if (points.Count == 0 && eb != null) points = FieldList(eb, "points", null);
        if (pitfalls.Count == 0 && eb != null) pitfalls = FieldList(eb, "pitfalls", null);
        if (definitions.Count == 0 && eb != null) definitions = FieldList(eb, "definitions", null);

        List<object> imageRels = new List<object>();
        List<string> imageRaw = MiniJson.Strings(raw.ContainsKey("images") ? raw["images"] : null);
        foreach (string im in imageRaw)
        {
            string name = Path.GetFileName(im.Replace('\\', '/'));
            if (name.Length == 0) continue;
            string src = Path.Combine(Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StudyTrackerV2"), "notes"), "assets", name);
            string dst = Path.Combine(AssetsDir, name);
            try { if (File.Exists(src) && !File.Exists(dst)) { Directory.CreateDirectory(Path.GetDirectoryName(dst)); File.Copy(src, dst, false); } } catch { }
            Dictionary<string, object> img = new Dictionary<string, object>();
            img["rel"] = "assets/" + name; img["caption"] = name;
            imageRels.Add(img);
        }
        // some V8 notes store rich JSON in points where each entry starts with 【...】
        List<object> docContent = BuildV8Doc(question, summary, points, pitfalls, definitions, imageRels);
        string plain = ExtractPlain(docContent.Count > 0 ? WrapDoc(docContent) : null);
        if (plain.Length == 0) plain = summary.Length > 0 ? summary : string.Join(" ", points.ToArray());
        string stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        string created = MiniJson.Str(raw, "createdAt", stamp);
        string updated = MiniJson.Str(raw, "updatedAt", stamp);
        if (created.Length == 0) created = stamp;
        if (updated.Length == 0) updated = created;

        Dictionary<string, object> n = new Dictionary<string, object>();
        n["id"] = "v8-" + (MiniJson.Str(raw, "id", DateTime.Now.Ticks.ToString())).Replace("/", "_").Replace(":", "_");
        n["title"] = title;
        n["subject"] = subject;
        n["folderId"] = null;
        n["tags"] = tags.Cast<object>().ToList();
        n["favorite"] = false;
        n["createdAt"] = created;
        n["updatedAt"] = updated;
        n["deletedAt"] = null;
        n["doc"] = WrapDoc(docContent);
        n["plain"] = plain;
        n["wordCount"] = (long)plain.Length;
        n["preview"] = plain.Length > 78 ? plain.Substring(0, 78) + "…" : plain;
        n["source"] = "V8 迁移" + (MiniJson.Str(raw, "source", "").Length > 0 ? " · " + MiniJson.Str(raw, "source", "") : "");
        n["migratedFrom"] = "v8";
        n["legacyImages"] = imageRels;
        return n;
    }

    static Dictionary<string, object> WrapDoc(List<object> content)
    {
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["type"] = "doc"; d["content"] = content; return d;
    }

    static Dictionary<string, object> P(string text)
    {
        Dictionary<string, object> p = new Dictionary<string, object>();
        p["type"] = "paragraph";
        List<object> c = new List<object>();
        if (!string.IsNullOrEmpty(text))
        {
            Dictionary<string, object> t = new Dictionary<string, object>();
            t["type"] = "text"; t["text"] = text; c.Add(t);
        }
        p["content"] = c;
        return p;
    }

    static List<object> Paragraphs(string text)
    {
        List<object> list = new List<object>();
        if (string.IsNullOrEmpty(text)) return list;
        foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
        {
            string t = line.Trim();
            if (t.Length > 0) list.Add(P(t));
        }
        return list;
    }

    static Dictionary<string, object> BulletList(List<string> items)
    {
        Dictionary<string, object> ul = new Dictionary<string, object>();
        ul["type"] = "bulletList";
        List<object> lis = new List<object>();
        foreach (string it in items)
        {
            Dictionary<string, object> li = new Dictionary<string, object>();
            li["type"] = "listItem";
            List<object> body = new List<object>(); body.Add(P(it));
            li["content"] = body; lis.Add(li);
        }
        ul["content"] = lis;
        return ul;
    }

    static Dictionary<string, object> Card(string kind, string title, List<object> images, List<object> body)
    {
        Dictionary<string, object> attrs = new Dictionary<string, object>();
        attrs["kind"] = kind; attrs["title"] = title; attrs["icon"] = ""; attrs["collapsed"] = false;
        attrs["images"] = images != null ? images : new List<object>();
        attrs["annotationPages"] = new List<object>(); attrs["badge"] = "";
        Dictionary<string, object> card = new Dictionary<string, object>();
        card["type"] = "studyCard"; card["attrs"] = attrs;
        if (body == null || body.Count == 0) body = new List<object> { P("") };
        card["content"] = body;
        return card;
    }

    static List<object> BuildV8Doc(string question, string summary, List<string> points, List<string> pitfalls, List<string> definitions, List<object> images)
    {
        List<object> doc = new List<object>();
        List<object> qBody = Paragraphs(question);
        if (qBody.Count > 0 || (images != null && images.Count > 0))
        {
            if (qBody.Count == 0) qBody.Add(P("V8 保存的题目截图"));
            doc.Add(Card("question", "原始题目", images, qBody));
        }
        List<object> coreBody = new List<object>();
        if (!string.IsNullOrWhiteSpace(summary)) coreBody.Add(P(summary.Trim()));
        if (points.Count > 0) coreBody.Add(BulletList(points));
        if (coreBody.Count > 0) doc.Add(Card("core", "核心知识点", null, coreBody));
        if (pitfalls.Count > 0) doc.Add(Card("pitfall", "易错提醒", null, new List<object> { BulletList(pitfalls) }));
        if (definitions.Count > 0) doc.Add(Card("core", "关键概念", null, new List<object> { BulletList(definitions) }));
        if (doc.Count == 0) doc.Add(P("（V8 笔记内容为空）"));
        return doc;
    }

    // ------------------------------------------------------------------ export / backup
    public string ExportAllMarkdown(List<Dictionary<string, object>> notes, out int count)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("# 星月学习工作台 · 笔记导出").AppendLine();
        count = 0;
        foreach (Dictionary<string, object> n in notes)
        {
            if (S(n, "deletedAt", "").Length > 0) continue;
            count++;
            sb.AppendLine("---").AppendLine();
            sb.AppendLine("# " + S(n, "title", "未命名笔记")).AppendLine();
            sb.AppendLine("- 学科：" + S(n, "subject", "其他"));
            List<object> tags = AsStringList(n.ContainsKey("tags") ? n["tags"] : null);
            if (tags.Count > 0) sb.AppendLine("- 标签：" + string.Join(" / ", tags.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).ToArray()));
            sb.AppendLine("- 更新时间：" + S(n, "updatedAt", ""));
            sb.AppendLine();
            sb.AppendLine(S(n, "plain", ""));
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public Dictionary<string, object> Backup(out string path)
    {
        return BackupWithPrefix("studymoon_backup_", out path);
    }

    Dictionary<string, object> BackupWithPrefix(string prefix, out string path)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        path = Path.Combine(BackupDir, prefix + stamp + ".zip");
        string staging = Path.Combine(Path.GetTempPath(), "studymoon_backup_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            List<string> backupWarnings = new List<string>();
            string stagedDb = Path.Combine(staging, "studymoon.db");
            if (File.Exists(DbPath))
            {
                bool cpOk = Checkpoint();
                if (!TrySnapshotDb(stagedDb))
                {
                    if (File.Exists(stagedDb)) File.Delete(stagedDb);
                    File.Copy(DbPath, stagedDb, true);
                    backupWarnings.Add("数据库快照走降级拷贝，建议在无写入时复核备份");
                }
                if (!cpOk) backupWarnings.Add("WAL checkpoint 被阻塞，备份可能不含最近事务");
            }
            CopyDirectory(AssetsDir, Path.Combine(staging, "assets"));
            string docsDir = Path.Combine(Root, "docs");
            if (Directory.Exists(docsDir)) CopyDocuments(docsDir, Path.Combine(staging, "docs"));
            if (File.Exists(StudyFile)) File.Copy(StudyFile, Path.Combine(staging, "study-v9.json"), true);
            if (File.Exists(SettingsFile)) File.Copy(SettingsFile, Path.Combine(staging, "settings.json"), true);
            if (File.Exists(path)) File.Delete(path);
            ZipFile.CreateFromDirectory(staging, path, CompressionLevel.Optimal, false, Encoding.UTF8);
            string backupInfo = "已备份数据库、图片和资料库";
            if (backupWarnings.Count > 0) backupInfo += "；" + string.Join("；", backupWarnings);
            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ok"] = true; res["path"] = path; res["info"] = backupInfo;
            return res;
        }
        catch (Exception ex)
        {
            Dictionary<string, object> res = new Dictionary<string, object>(); res["ok"] = false; res["error"] = ex.Message; return res;
        }
        finally { try { Directory.Delete(staging, true); } catch { } }
    }

    /// <summary>
    /// V10.5-M 自动备份：启动时后台检查，距上次自动备份超过 intervalHours 才生成 autobackup_*.zip，
    /// 自动保留最近 keep 份；手动备份与恢复前安全备份使用独立前缀，不参与轮转。
    /// </summary>
    public Dictionary<string, object> AutoBackupIfDue(int intervalHours, int keep)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        try
        {
            if (intervalHours <= 0) intervalHours = 24;
            if (keep <= 0) keep = 5;
            Directory.CreateDirectory(BackupDir);
            string[] files = Directory.GetFiles(BackupDir, "autobackup_*.zip");
            DateTime newest = DateTime.MinValue;
            foreach (string f in files)
            {
                DateTime t = File.GetLastWriteTimeUtc(f);
                if (t > newest) newest = t;
            }
            if (newest != DateTime.MinValue && (DateTime.UtcNow - newest).TotalHours < intervalHours)
            {
                res["ok"] = true; res["skipped"] = true; res["lastAutoBackup"] = newest.ToString("yyyy-MM-dd HH:mm:ss");
                res["info"] = "最近已有自动备份，跳过本次";
                return res;
            }
            string path;
            Dictionary<string, object> b = BackupWithPrefix("autobackup_", out path);
            if (!(b.ContainsKey("ok") && (bool)b["ok"])) return b;
            int pruned = 0;
            string[] after = Directory.GetFiles(BackupDir, "autobackup_*.zip");
            Array.Sort(after, delegate (string x, string y) { return File.GetLastWriteTimeUtc(y).CompareTo(File.GetLastWriteTimeUtc(x)); });
            for (int i = keep; i < after.Length; i++)
            {
                try { File.Delete(after[i]); pruned++; } catch { }
            }
            res["ok"] = true; res["skipped"] = false; res["path"] = path; res["pruned"] = (long)pruned;
            res["info"] = "已自动备份并保留最近 " + keep + " 份" + (pruned > 0 ? "（清理旧备份 " + pruned + " 份）" : "");
            return res;
        }
        catch (Exception ex)
        {
            res["ok"] = false; res["error"] = ex.Message; return res;
        }
    }


    public Dictionary<string, object> RestoreBackup(string zipPath)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath)) { res["ok"] = false; res["canceled"] = true; return res; }
        string staging = Path.Combine(Path.GetTempPath(), "studymoon_restore_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            SafeZip.ExtractToDirectory(zipPath, staging);
            string db = Path.Combine(staging, "studymoon.db");
            if (!File.Exists(db)) { res["ok"] = false; res["error"] = "备份中缺少 studymoon.db，无法恢复"; return res; }
            string safety = Path.Combine(BackupDir, "before_restore_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip");
            string dummy; var before = Backup(out dummy); if (!true.Equals(before["ok"])) return Fail("无法备份现有数据，恢复已中止"); if (File.Exists(dummy)) File.Copy(dummy, safety, true);
            SQLiteConnection.ClearAllPools();
            DeleteDbSidecars();
            File.Copy(db, DbPath, true);
            DeleteDbSidecars();
            string restoreStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string bakAssets = MoveAside(AssetsDir, restoreStamp);
            string targetDocs = Path.Combine(Root, "docs");
            string bakDocs = MoveAside(targetDocs, restoreStamp);
            try
            {
                string assets = Path.Combine(staging, "assets");
                if (Directory.Exists(assets)) CopyDirectory(assets, AssetsDir);
                else Directory.CreateDirectory(AssetsDir);
                string docsDir = Path.Combine(staging, "docs");
                if (Directory.Exists(docsDir)) CopyDocuments(docsDir, targetDocs);
                else Directory.CreateDirectory(targetDocs);
                try { if (bakAssets != null && Directory.Exists(bakAssets)) Directory.Delete(bakAssets, true); } catch { }
                try { if (bakDocs != null && Directory.Exists(bakDocs)) Directory.Delete(bakDocs, true); } catch { }
            }
            catch
            {
                try { if (bakAssets != null && Directory.Exists(bakAssets) && !Directory.Exists(AssetsDir)) Directory.Move(bakAssets, AssetsDir); } catch { }
                try { if (bakDocs != null && Directory.Exists(bakDocs) && !Directory.Exists(targetDocs)) Directory.Move(bakDocs, targetDocs); } catch { }
                throw;
            }
            if (File.Exists(Path.Combine(staging, "study-v9.json"))) File.Copy(Path.Combine(staging, "study-v9.json"), StudyFile, true);
            if (File.Exists(Path.Combine(staging, "settings.json"))) File.Copy(Path.Combine(staging, "settings.json"), SettingsFile, true);
            res["ok"] = true; res["path"] = zipPath; res["info"] = "已恢复，恢复前数据已自动备份";
        }
        catch (Exception ex) { res["ok"] = false; res["error"] = ex.Message; }
        finally { try { Directory.Delete(staging, true); } catch { } }
        return res;
    }

    public static Dictionary<string, object> Fail(string message)
    {
        Dictionary<string, object> d = new Dictionary<string, object>();
        d["ok"] = false; d["error"] = message; return d;
    }
}