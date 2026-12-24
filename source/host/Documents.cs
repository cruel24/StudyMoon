using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

/// <summary>StudyMoon V11.0 资料库：PDF / Word 原始文件存储、分片上传、按块读取与旧版 .doc 转换。</summary>
static class DocCenter
{
    static readonly object Gate = new object();
    static readonly Dictionary<string, UploadState> Uploads = new Dictionary<string, UploadState>();
    // 分片会话空闲 TTL：超过该时长无分片活动即判定失效并清理临时目录（绝不删除仍在活动的会话）
    const int SessionTtlMinutes = 30;

    class UploadState
    {
        public string Id, DocId, Name, Ext, TempFile, FinalFile;
        public long Expected, Received;
        public FileStream Stream;
        public DateTime LastActive;
    }

    static string DocsDir
    {
        get
        {
            string d = Path.Combine(App.Store.Root, "docs");
            Directory.CreateDirectory(d);
            return d;
        }
    }

    static string IndexFile { get { return Path.Combine(DocsDir, "index.json"); } }

    static Dictionary<string, object> Ok() { return new Dictionary<string, object> { { "ok", true } }; }
    static Dictionary<string, object> Fail(string msg) { return new Dictionary<string, object> { { "ok", false }, { "error", msg ?? "操作失败" } }; }

    static string SafeId(string raw)
    {
        StringBuilder sb = new StringBuilder();
        string s = raw ?? "";
        for (int i = 0; i < s.Length && sb.Length < 72; i++)
        {
            char c = s[i];
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-') sb.Append(c);
        }
        return sb.ToString();
    }

    static string SafeExt(string raw)
    {
        string e = (raw ?? "").Trim().ToLowerInvariant();
        if (e.Length > 0 && e[0] != '.') e = "." + e;
        if (e == ".pdf" || e == ".docx" || e == ".doc" ||
            e == ".png" || e == ".jpeg" || e == ".jpg" || e == ".webp" || e == ".bmp") return e;
        return "";
    }

    static string Stamp()
    {
        return DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    static DocCenter() { try { CleanupOrphans(); } catch { } }

    static void CleanupSessionDir(UploadState up)
    {
        if (up == null) return;
        try { if (up.Stream != null) { up.Stream.Close(); up.Stream = null; } } catch { }
        try { if (File.Exists(up.TempFile)) File.Delete(up.TempFile); } catch { }
        try
        {
            string dir = Path.GetDirectoryName(up.TempFile);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir) && Directory.GetFiles(dir).Length == 0)
                Directory.Delete(dir, true);
        } catch { }
    }

    // 清扫超过 TTL 无活动的在内存会话并回收其临时目录；调用方在锁外执行目录删除
    static void SweepExpiredSessions()
    {
        List<UploadState> expired = new List<UploadState>();
        lock (Gate)
        {
            DateTime cutoff = DateTime.Now.AddMinutes(-SessionTtlMinutes);
            foreach (KeyValuePair<string, UploadState> kv in Uploads)
                if (kv.Value != null && kv.Value.LastActive < cutoff) { expired.Add(kv.Value); Uploads.Remove(kv.Key); }
        }
        foreach (UploadState up in expired) CleanupSessionDir(up);
    }

    // 启动时清理上次异常退出遗留的 upload.part 孤儿目录（进行中的会话目录受 Uploads 保护）
    static void CleanupOrphans()
    {
        try
        {
            if (!Directory.Exists(DocsDir)) return;
            foreach (string dir in Directory.GetDirectories(DocsDir))
            {
                string docId = Path.GetFileName(dir);
                bool active = false;
                lock (Gate)
                {
                    foreach (KeyValuePair<string, UploadState> kv in Uploads)
                        if (kv.Value != null && kv.Value.DocId == docId) { active = true; break; }
                }
                if (active) continue;
                bool hasPart = File.Exists(Path.Combine(dir, "upload.part"));
                bool hasFinal = Directory.GetFiles(dir, "original.*").Length > 0;
                if (hasPart && !hasFinal)
                {
                    try { Directory.Delete(dir, true); } catch { }
                }
            }
        } catch { }
    }

    static string NewId()
    {
        return "doc_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
    }

    static List<object> ReadIndex()
    {
        try
        {
            if (!File.Exists(IndexFile)) return new List<object>();
            object parsed = MiniJson.TryParse(File.ReadAllText(IndexFile, Encoding.UTF8));
            Dictionary<string, object> root = parsed as Dictionary<string, object>;
            if (root != null && root.ContainsKey("docs"))
            {
                List<object> arr = root["docs"] as List<object>;
                return arr ?? new List<object>();
            }
            return parsed as List<object> ?? new List<object>();
        }
        catch { return new List<object>(); }
    }

    static void WriteIndex(List<object> docs)
    {
        Dictionary<string, object> root = new Dictionary<string, object>();
        root["version"] = 1;
        root["docs"] = docs;
        string tmp = IndexFile + ".tmp";
        File.WriteAllText(tmp, MiniJson.Write(root), new UTF8Encoding(false));
        // 原子替换：避免进程在删除旧索引与移动新索引之间崩溃/并发读取时把资料库索引读成空
        if (File.Exists(IndexFile))
        {
            try { File.Replace(tmp, IndexFile, null); }
            catch
            {
                File.Copy(IndexFile, IndexFile + ".bak", true);
                File.Delete(IndexFile);
                File.Move(tmp, IndexFile);
            }
        }
        else File.Move(tmp, IndexFile);
    }

    static void UpsertMeta(Dictionary<string, object> meta)
    {
        if (meta == null) return;
        string id = MiniJson.Str(meta, "id", "");
        if (id.Length == 0) return;
        lock (Gate)
        {
            List<object> list = ReadIndex();
            int at = -1;
            for (int i = 0; i < list.Count; i++)
            {
                Dictionary<string, object> d = list[i] as Dictionary<string, object>;
                if (d != null && MiniJson.Str(d, "id", "") == id) { at = i; break; }
            }
            if (at >= 0) list[at] = meta; else list.Insert(0, meta);
            WriteIndex(list);
        }
    }

    static string FindOriginal(string docId, string ext)
    {
        string dir = Path.Combine(DocsDir, SafeId(docId));
        if (!Directory.Exists(dir)) return null;
        string exact = Path.Combine(dir, "original" + SafeExt(ext));
        if (File.Exists(exact)) return exact;
        string[] files = Directory.GetFiles(dir, "original.*");
        return files.Length > 0 ? files[0] : null;
    }

    public static Dictionary<string, object> List()
    {
        Dictionary<string, object> res = Ok();
        lock (Gate) { res["docs"] = ReadIndex(); }
        return res;
    }

    public static Dictionary<string, object> SaveMeta(Dictionary<string, object> p)
    {
        try
        {
            Dictionary<string, object> meta = MiniJson.Obj(p != null && p.ContainsKey("doc") ? p["doc"] : null);
            if (meta == null) return Fail("缺少文档信息");
            string id = MiniJson.Str(meta, "id", "");
            if (id.Length == 0) return Fail("缺少文档编号");
            meta["id"] = SafeId(id);
            meta["updatedAt"] = Stamp();
            UpsertMeta(meta);
            Dictionary<string, object> res = Ok();
            res["doc"] = meta;
            return res;
        }
        catch (Exception ex) { return Fail(ex.Message); }
    }

    public static Dictionary<string, object> Delete(Dictionary<string, object> p)
    {
        try
        {
            string id = SafeId(p != null && p.ContainsKey("id") ? MiniJson.Str(p, "id", "") : "");
            if (id.Length == 0) return Fail("缺少文档编号");
            lock (Gate)
            {
                List<object> list = ReadIndex();
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    Dictionary<string, object> d = list[i] as Dictionary<string, object>;
                    if (d != null && MiniJson.Str(d, "id", "") == id) list.RemoveAt(i);
                }
                WriteIndex(list);
            }
            try
            {
                string dir = Path.Combine(DocsDir, id);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
            return Ok();
        }
        catch (Exception ex) { return Fail(ex.Message); }
    }

    // ---------- 旧版 .doc 转换（检测本机 Word / WPS，失败则明确提示另存为 .docx） ----------
    static bool TryConvertLegacyDoc(string srcFile, string dstFile)
    {
        string[] progIds = new string[] { "Word.Application", "KWps.Application", "WPS.Application" };
        foreach (string progId in progIds)
        {
            object app = null;
            try
            {
                Type t = Type.GetTypeFromProgID(progId);
                if (t == null) continue;
                app = Activator.CreateInstance(t);
                if (app == null) continue;
                try { t.InvokeMember("Visible", BindingFlags.SetProperty, null, app, new object[] { false }); } catch { }
                try { t.InvokeMember("DisplayAlerts", BindingFlags.SetProperty, null, app, new object[] { 0 }); } catch { }
                object docs = t.InvokeMember("Documents", BindingFlags.GetProperty, null, app, null);
                if (docs == null) continue;
                object doc = docs.GetType().InvokeMember("Open", BindingFlags.InvokeMethod, null, docs,
                    new object[] { srcFile, false, true, false, "", "", false, "", "", 0, 0, false, false, 0, false, false });
                if (doc == null) continue;
                object[] args = new object[] { dstFile, 16 };
                try { doc.GetType().InvokeMember("SaveAs2", BindingFlags.InvokeMethod, null, doc, args); }
                catch
                {
                    object[] a12 = new object[] { dstFile, 16, Type.Missing, Type.Missing, Type.Missing, Type.Missing, false, Type.Missing, Type.Missing, Type.Missing, Type.Missing, Type.Missing };
                    doc.GetType().InvokeMember("SaveAs", BindingFlags.InvokeMethod, null, doc, a12);
                }
                try { doc.GetType().InvokeMember("Close", BindingFlags.InvokeMethod, null, doc, new object[] { false }); } catch { }
                if (File.Exists(dstFile) && new FileInfo(dstFile).Length > 0) return true;
            }
            catch { }
            finally
            {
                if (app != null)
                {
                    try { app.GetType().InvokeMember("Quit", BindingFlags.InvokeMethod, null, app, new object[] { false }); } catch { }
                    try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(app); } catch { }
                }
            }
        }
        return false;
    }

    static Dictionary<string, object> CreateFromLocalFile(string file, string displayName)
    {
        string ext = SafeExt(Path.GetExtension(file));
        if (ext.Length == 0) return Fail("请选择 PDF、Word 或照片（JPG、PNG、WebP、BMP）");
        string id = NewId();
        string dir = Path.Combine(DocsDir, id);
        Directory.CreateDirectory(dir);
        string name = string.IsNullOrEmpty(displayName) ? Path.GetFileName(file) : displayName;
        string title = Path.GetFileNameWithoutExtension(name);
        string dst = Path.Combine(dir, "original" + ext);
        string warning = "";
        try
        {
            File.Copy(file, dst, true);
            if (ext == ".doc")
            {
                string conv = Path.Combine(dir, "original.docx");
                if (TryConvertLegacyDoc(dst, conv))
                {
                    ext = ".docx";
                    dst = conv;
                    try { File.Delete(Path.Combine(dir, "original.doc")); } catch { }
                }
                else
                {
                    warning = "未检测到可用的 Word / WPS，旧版 .doc 无法直接解析，请用 Word/WPS 另存为 .docx 后再导入";
                }
            }
        }
        catch (Exception ex)
        {
            try { Directory.Delete(dir, true); } catch { }
            return Fail("复制文件失败：" + ex.Message);
        }
        long size = 0;
        try { size = new FileInfo(dst).Length; } catch { }
        Dictionary<string, object> meta = new Dictionary<string, object>();
        meta["id"] = id;
        meta["title"] = title;
        meta["filename"] = name;
        meta["ext"] = ext;
        meta["size"] = size;
        meta["createdAt"] = Stamp();
        meta["updatedAt"] = Stamp();
        meta["subject"] = "";
        meta["folderId"] = "";
        meta["status"] = warning.Length > 0 ? "error" : "uploaded";
        meta["parseError"] = warning;
        meta["pages"] = new List<object>();
        meta["blocks"] = new List<object>();
        meta["progress"] = new Dictionary<string, object>();
        meta["stats"] = new Dictionary<string, object>();
        UpsertMeta(meta);
        if (warning.Length > 0) meta["warning"] = warning;
        return meta;
    }

    public static Dictionary<string, object> ImportPick(Form source)
    {
        Dictionary<string, object> res = new Dictionary<string, object>();
        try
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "导入照片、PDF 或 Word 资料";
                d.Filter = "全部学习资料|*.pdf;*.docx;*.doc;*.png;*.jpg;*.jpeg;*.webp;*.bmp|照片与截图|*.png;*.jpg;*.jpeg;*.webp;*.bmp|PDF 文档|*.pdf|Word 文档|*.docx;*.doc";
                d.Multiselect = true;
                if (d.ShowDialog(source != null && source.Visible ? source : App.MainWin) != DialogResult.OK) { res["canceled"] = true; return res; }
                List<object> items = new List<object>();
                List<string> errors = new List<string>();
                foreach (string file in d.FileNames)
                {
                    Dictionary<string, object> meta = CreateFromLocalFile(file, Path.GetFileName(file));
                    if (meta.ContainsKey("ok") && meta["ok"] is bool && !(bool)meta["ok"]) { errors.Add(Path.GetFileName(file) + "：" + MiniJson.Str(meta, "error", "导入失败")); continue; }
                    items.Add(meta);
                }
                res["canceled"] = false;
                res["items"] = items;
                res["errors"] = errors;
                return res;
            }
        }
        catch (Exception ex) { res["canceled"] = true; res["error"] = ex.Message; return res; }
    }

    // ---------- 拖入文件：分片上传（避免 WebView2 大 JSON / 一次性内存占用） ----------
    public static Dictionary<string, object> UploadBegin(Dictionary<string, object> p)
    {
        try
        {
            string name = Path.GetFileName(MiniJson.Str(p, "name", "未命名"));
            if (name.Length == 0) name = "未命名";
            string ext = SafeExt(Path.GetExtension(name));
            if (ext.Length == 0) return Fail("请选择 PDF、Word 或照片（JPG、PNG、WebP、BMP）");
            string id = NewId();
            string dir = Path.Combine(DocsDir, id);
            Directory.CreateDirectory(dir);
            UploadState up = new UploadState();
            up.Id = Guid.NewGuid().ToString("N");
            up.DocId = id;
            up.Name = name;
            up.Ext = ext;
            up.TempFile = Path.Combine(dir, "upload.part");
            up.FinalFile = Path.Combine(dir, "original" + ext);
            up.Expected = 0;
            try { if (p.ContainsKey("size")) up.Expected = Convert.ToInt64(p["size"], CultureInfo.InvariantCulture); } catch { }
            up.LastActive = DateTime.Now;
            SweepExpiredSessions();
            up.Stream = new FileStream(up.TempFile, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20);
            lock (Gate) Uploads[up.Id] = up;
            Dictionary<string, object> res = Ok();
            res["uploadId"] = up.Id;
            res["docId"] = up.DocId;
            return res;
        }
        catch (Exception ex) { return Fail(ex.Message); }
    }

    public static Dictionary<string, object> UploadChunk(Dictionary<string, object> p)
    {
        string upId = "";
        UploadState up = null;
        try
        {
            upId = MiniJson.Str(p, "uploadId", "");
            SweepExpiredSessions();
            lock (Gate) Uploads.TryGetValue(upId, out up);
            if (up == null || up.Stream == null)
            {
                Dictionary<string, object> dead = Fail("上传会话已失效，请重新拖入文件");
                dead["aborted"] = true;
                return dead;
            }
            string b64 = MiniJson.Str(p, "dataBase64", "");
            if (b64.Length == 0) return Fail("缺少分片数据");
            byte[] data = Convert.FromBase64String(b64);
            if (up.Received + data.Length > 360L * 1024 * 1024) return Fail("文件超过 360MB 上限");
            up.Stream.Write(data, 0, data.Length);
            // V12.0.0：分片写入交给 1MB FileStream 缓冲与 UploadFinish 的 Flush 落盘，避免每片强制 flush 拖慢大文件上传。
            up.Received += data.Length;
            up.LastActive = DateTime.Now;
            Dictionary<string, object> res = Ok();
            res["received"] = up.Received;
            return res;
        }
        catch (Exception ex)
        {
            // 分片解码/写入失败时会话作废并释放句柄，避免后续分片在错误偏移上追加
            try { if (up != null && up.Stream != null) { up.Stream.Close(); up.Stream = null; } } catch { }
            lock (Gate) Uploads.Remove(upId);
            if (up != null) CleanupSessionDir(up);
            Dictionary<string, object> dead = Fail(ex.Message);
            dead["aborted"] = true;
            return dead;
        }
    }

    public static Dictionary<string, object> UploadFinish(Dictionary<string, object> p)
    {
        string upId = MiniJson.Str(p, "uploadId", "");
        UploadState up = null;
        lock (Gate) Uploads.TryGetValue(upId, out up);
        if (up == null)
        {
            Dictionary<string, object> dead = Fail("上传会话已失效");
            dead["aborted"] = true;
            return dead;
        }
        lock (Gate) Uploads.Remove(upId);
        try
        {
            if (up.Stream != null) { up.Stream.Flush(); up.Stream.Close(); up.Stream = null; }
            if (up.Received <= 0) { CleanupSessionDir(up); Dictionary<string, object> empty = Fail("文件内容为空"); empty["aborted"] = true; return empty; }
            if (up.Expected > 0 && up.Received != up.Expected)
            {
                CleanupSessionDir(up);
                Dictionary<string, object> incomplete = Fail("上传不完整：期望 " + up.Expected + " 字节，实际 " + up.Received + " 字节，请重新拖入文件");
                incomplete["aborted"] = true;
                return incomplete;
            }
            string ext = up.Ext;
            string final = up.FinalFile;
            string warning = "";
            bool converted = false;
            if (ext == ".doc")
            {
                string conv = Path.Combine(DocsDir, up.DocId, "original.docx");
                if (TryConvertLegacyDoc(up.TempFile, conv) && File.Exists(conv) && new FileInfo(conv).Length > 0)
                {
                    ext = ".docx";
                    final = conv;
                    converted = true;
                    try { File.Delete(up.TempFile); } catch { }
                }
                else
                {
                    warning = "未检测到可用的 Word / WPS，旧版 .doc 无法直接解析，请用 Word/WPS 另存为 .docx 后再导入";
                }
            }
            if (!converted)
            {
                if (File.Exists(up.FinalFile)) File.Delete(up.FinalFile);
                File.Move(up.TempFile, up.FinalFile);
                final = up.FinalFile;
            }
            long size = 0;
            try { size = new FileInfo(final).Length; } catch { }
            Dictionary<string, object> meta = new Dictionary<string, object>();
            meta["id"] = up.DocId;
            meta["title"] = Path.GetFileNameWithoutExtension(up.Name);
            meta["filename"] = up.Name;
            meta["ext"] = ext;
            meta["size"] = size;
            meta["createdAt"] = Stamp();
            meta["updatedAt"] = Stamp();
            meta["subject"] = "";
            meta["folderId"] = "";
            meta["status"] = warning.Length > 0 ? "error" : "uploaded";
            meta["parseError"] = warning;
            meta["pages"] = new List<object>();
            meta["blocks"] = new List<object>();
            meta["progress"] = new Dictionary<string, object>();
            meta["stats"] = new Dictionary<string, object>();
            UpsertMeta(meta);
            if (warning.Length > 0) meta["warning"] = warning;
            return meta;
        }
        catch (Exception ex)
        {
            // 仅清理当前失败会话；其他并发在传会话不受影响
            try { if (up != null && up.Stream != null) { up.Stream.Close(); up.Stream = null; } } catch { }
            if (up != null) CleanupSessionDir(up);
            return Fail(ex.Message);
        }
    }

    public static Dictionary<string, object> ReadChunk(Dictionary<string, object> p)
    {
        try
        {
            string id = SafeId(MiniJson.Str(p, "id", ""));
            string ext = MiniJson.Str(p, "ext", "");
            long offset = 0, size = 2 * 1024 * 1024;
            try { if (p.ContainsKey("offset")) offset = Convert.ToInt64(p["offset"], CultureInfo.InvariantCulture); } catch { }
            try { if (p.ContainsKey("size")) size = Convert.ToInt64(p["size"], CultureInfo.InvariantCulture); } catch { }
            if (size <= 0) size = 2 * 1024 * 1024;
            if (size > 4 * 1024 * 1024) size = 4 * 1024 * 1024;
            string file = FindOriginal(id, ext);
            if (file == null) return Fail("原始文档不存在，可能已被移动或删除");
            FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            try
            {
                long len = fs.Length;
                if (offset < 0) offset = 0;
                if (offset > len) offset = len;
                int want = (int)Math.Min(size, len - offset);
                byte[] buf = new byte[want];
                fs.Seek(offset, SeekOrigin.Begin);
                int read = 0;
                while (read < want)
                {
                    int n = fs.Read(buf, read, want - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read != buf.Length) { byte[] cut = new byte[read]; Buffer.BlockCopy(buf, 0, cut, 0, read); buf = cut; }
                Dictionary<string, object> res = Ok();
                res["base64"] = Convert.ToBase64String(buf);
                res["bytes"] = read;
                res["offset"] = offset;
                res["next"] = offset + read;
                res["total"] = len;
                res["eof"] = offset + read >= len;
                return res;
            }
            finally { fs.Close(); }
        }
        catch (Exception ex) { return Fail(ex.Message); }
    }
}
