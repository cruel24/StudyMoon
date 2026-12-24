using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>皮肤包 manifest 解析结果（纯数据）。</summary>
public sealed class PackManifest
{
    /// <summary>包 id。</summary>
    public string Id;
    /// <summary>展示名。</summary>
    public string Name;
    /// <summary>作者。</summary>
    public string Author;
    /// <summary>版本字符串。</summary>
    public string Version;
    /// <summary>描述。</summary>
    public string Description;
    /// <summary>继承的内置形态。</summary>
    public string Base;
    /// <summary>包内相对文件清单（校验通过后的归一化路径）。</summary>
    public string[] Files;
    /// <summary>原始字典（未知键保留，供后续扩展）。</summary>
    public Dictionary<string, object> Raw;
}

/// <summary>皮肤包校验常量与 manifest 纯逻辑校验。</summary>
public static class PetPack
{
    /// <summary>原始 zip 体积上限 8MB。</summary>
    public const long MaxZipBytes = 8L * 1024 * 1024;
    /// <summary>解压后总量上限 24MB。</summary>
    public const long MaxTotalBytes = 24L * 1024 * 1024;
    /// <summary>文件数上限 200。</summary>
    public const int MaxFiles = 200;
    /// <summary>单帧/单条目大小上限 256KB。</summary>
    public const long MaxFrameBytes = 256L * 1024;

    private static readonly Regex IdRegex = new Regex("^[a-z0-9][a-z0-9_-]{1,31}$", RegexOptions.Compiled);
    private static readonly string[] ReservedIds = { "builtin", "classic", "capsule", "full", "ring", "whale", "default", "system", "admin" };
    private static readonly string[] BaseKinds = { "whale", "classic", "capsule", "full", "ring" };
    private static readonly HashSet<string> ExtWhitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".png", ".jpg", ".jpeg", ".webp", ".txt"
    };

    /// <summary>id 是否合法（包目录名/卸载入参共用）。</summary>
    public static bool IsSafeId(string id)
    {
        return !string.IsNullOrEmpty(id) && IdRegex.IsMatch(id) &&
               Array.IndexOf(ReservedIds, id) < 0;
    }

    /// <summary>
    /// 校验 manifest 与条目清单；通过返回 true 并填充 m，失败返回稳定 errorCode。
    /// errorCode ∈ bad_manifest|bad_id|bad_name|bad_base|missing_file|bad_ext|bad_path|too_many。
    /// </summary>
    public static bool TryValidate(string manifestJson, string[] entryNames, out PackManifest m, out string errorCode)
    {
        m = null;
        errorCode = "";
        if (entryNames == null) { errorCode = "bad_manifest"; return false; }

        object parsed = MiniJson.TryParse(manifestJson);
        Dictionary<string, object> raw = MiniJson.Obj(parsed);
        if (raw == null) { errorCode = "bad_manifest"; return false; }

        object schemaObj;
        if (!raw.TryGetValue("schema", out schemaObj) || PetGrowth.AsLong(schemaObj, 0) != 1)
        {
            errorCode = "bad_manifest"; return false;
        }

        string id = PetGrowth.AsStr(PetGrowth.GetOr(raw, "id"));
        if (!IsSafeId(id)) { errorCode = "bad_id"; return false; }

        string name = PetGrowth.AsStr(PetGrowth.GetOr(raw, "name"));
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 24) { errorCode = "bad_name"; return false; }

        string baseKind = PetGrowth.AsStr(PetGrowth.GetOr(raw, "base"));
        if (string.IsNullOrEmpty(baseKind) || Array.IndexOf(BaseKinds, baseKind.ToLowerInvariant()) < 0)
        {
            errorCode = "bad_base"; return false;
        }

        var entries = new HashSet<string>(entryNames, StringComparer.Ordinal);
        if (!entries.Contains("manifest.json")) { errorCode = "bad_manifest"; return false; }

        var referenced = new List<string>();
        string avatar = PetGrowth.AsStr(PetGrowth.GetOr(raw, "avatar"));
        string preview = PetGrowth.AsStr(PetGrowth.GetOr(raw, "preview"));
        if (!string.IsNullOrEmpty(avatar)) referenced.Add(avatar);
        if (!string.IsNullOrEmpty(preview)) referenced.Add(preview);

        Dictionary<string, object> frames = MiniJson.Obj(PetGrowth.GetOr(raw, "frames"));
        if (frames != null)
        {
            foreach (KeyValuePair<string, object> fk in frames)
            {
                List<object> arr = fk.Value as List<object>;
                if (arr == null) continue;
                if (arr.Count > 64) { errorCode = "too_many"; return false; }
                foreach (object fo in arr)
                {
                    string p = PetGrowth.AsStr(fo);
                    if (!string.IsNullOrEmpty(p)) referenced.Add(p);
                }
            }
        }

        foreach (string rel in referenced)
        {
            string why;
            if (!IsSafeRelPath(rel, out why)) { errorCode = why; return false; }
            if (!entries.Contains(rel)) { errorCode = "missing_file"; return false; }
        }

        // 条目层：扩展名白名单 + 条数护栏（路径安全由 PetPackZip 二次复核）。
        foreach (string e in entryNames)
        {
            string why;
            if (!IsSafeRelPath(e, out why)) { errorCode = why; return false; }
            if (!ExtWhitelist.Contains(Path.GetExtension(e))) { errorCode = "bad_ext"; return false; }
        }
        if (entryNames.Length > MaxFiles) { errorCode = "too_many"; return false; }

        m = new PackManifest
        {
            Id = id,
            Name = name.Trim(),
            Author = PetGrowth.AsStr(PetGrowth.GetOr(raw, "author")) ?? "",
            Version = PetGrowth.AsStr(PetGrowth.GetOr(raw, "version")) ?? "",
            Description = PetGrowth.AsStr(PetGrowth.GetOr(raw, "description")) ?? "",
            Base = baseKind.ToLowerInvariant(),
            Files = entryNames.ToArray(),
            Raw = raw
        };
        return true;
    }

    /// <summary>包内相对路径安全与扩展名校验；why 给出错误码。</summary>
    public static bool IsSafeRelPath(string rel, out string why)
    {
        why = "";
        if (string.IsNullOrEmpty(rel)) { why = "bad_path"; return false; }
        if (rel.IndexOf('\\') >= 0 || rel.IndexOf('\0') >= 0 || rel.IndexOf(':') >= 0)
        {
            why = "bad_path"; return false;
        }
        if (rel.StartsWith("/", StringComparison.Ordinal)) { why = "bad_path"; return false; }
        string[] segments = rel.Split('/');
        foreach (string seg in segments)
        {
            if (seg == ".." || seg.Length == 0) { why = "bad_path"; return false; }
        }
        string ext = Path.GetExtension(rel).ToLowerInvariant();
        if (ext == ".zip" || ext == ".gz" || ext == ".svg" || ext == ".dll" || ext == ".exe" ||
            ext == ".js" || ext == ".html" || ext == ".htm" || ext == ".bat" || ext == ".ps1" || ext == ".lnk")
        {
            why = "bad_ext"; return false;
        }
        if (!ExtWhitelist.Contains(ext)) { why = "bad_ext"; return false; }
        return true;
    }
}

/// <summary>zip 轻校验：大小/条目数/路径穿越/扩展名护栏，仅收集条目名，不落盘。</summary>
public static class PetPackZip
{
    /// <summary>列出 zip 内条目名；任一护栏违规则返回 null。</summary>
    public static List<string> ListEntryNames(byte[] zipBytes)
    {
        if (zipBytes == null || zipBytes.Length == 0) return null;
        if (zipBytes.Length > PetPack.MaxZipBytes) return null;

        var names = new List<string>();
        long total = 0;
        try
        {
            using (var ms = new MemoryStream(zipBytes, false))
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Read, false))
            {
                if (zip.Entries.Count > PetPack.MaxFiles) return null;
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    string name = (e.FullName ?? "").Replace('\\', '/');
                    if (name.EndsWith("/", StringComparison.Ordinal)) continue; // 目录条目跳过
                    string why;
                    if (!PetPack.IsSafeRelPath(name, out why)) return null;
                    if (e.Length > PetPack.MaxFrameBytes) return null;
                    total += e.Length;
                    if (total > PetPack.MaxTotalBytes) return null;
                    names.Add(name);
                }
            }
        }
        catch (InvalidDataException) { return null; }
        catch (IOException) { return null; }
        return names;
    }
}

/// <summary>已安装皮肤包元信息。</summary>
public sealed class PetPackInfo
{
    /// <summary>包 id。</summary>
    public string Id;
    /// <summary>展示名。</summary>
    public string Name;
    /// <summary>作者。</summary>
    public string Author;
    /// <summary>版本。</summary>
    public string Version;
    /// <summary>继承形态。</summary>
    public string Base;
    /// <summary>是否内置形态（导入包恒为 false）。</summary>
    public bool Builtin;
    /// <summary>是否有预览图。</summary>
    public bool HasPreview;
    /// <summary>安装目录。</summary>
    public string Dir;
}

/// <summary>皮肤包本地目录存储：列表/导入/卸载；仅 System.IO/Compression，无网络。</summary>
public sealed class PetPackStore
{
    private readonly string _root;

    /// <summary>构造存储；根目录下建 packs 子目录。</summary>
    public PetPackStore(string rootDir)
    {
        _root = rootDir ?? "";
        Directory.CreateDirectory(PacksDir);
    }

    /// <summary>包安装根目录。</summary>
    public string PacksDir
    {
        get { return Path.Combine(_root, "packs"); }
    }

    /// <summary>列出已导入包（内置形态由上层拼装）。</summary>
    public List<PetPackInfo> List()
    {
        var result = new List<PetPackInfo>();
        if (!Directory.Exists(PacksDir)) return result;
        foreach (string dir in Directory.GetDirectories(PacksDir))
        {
            string id = Path.GetFileName(dir);
            if (!PetPack.IsSafeId(id)) continue;
            string manifestPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(manifestPath)) continue;
            PackManifest m; string code;
            string json = SafeReadAllText(manifestPath);
            if (!PetPack.TryValidate(json, Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                    .Select(f => RelPath(dir, f)).ToArray(), out m, out code))
            {
                continue;
            }
            result.Add(new PetPackInfo
            {
                Id = m.Id,
                Name = m.Name,
                Author = m.Author,
                Version = m.Version,
                Base = m.Base,
                Builtin = false,
                HasPreview = File.Exists(Path.Combine(dir, "preview.png")),
                Dir = dir
            });
        }
        return result;
    }

    /// <summary>
    /// 导入 zip；校验通过后落盘，失败回滚不留半成品。replace=false 时同 id 冲突返回 error="conflict"。
    /// </summary>
    public string Import(string fileName, byte[] zipBytes, bool replace, out string error)
    {
        error = "";
        List<string> entries = PetPackZip.ListEntryNames(zipBytes);
        if (entries == null) { error = "bad_zip"; return null; }

        string manifestJson = ExtractEntryText(zipBytes, "manifest.json");
        PackManifest m; string code;
        if (!PetPack.TryValidate(manifestJson, entries.ToArray(), out m, out code))
        {
            error = code; return null;
        }

        string finalDir = Path.Combine(PacksDir, m.Id);
        if (Directory.Exists(finalDir))
        {
            if (!replace) { error = "conflict"; return null; }
            Directory.Delete(finalDir, true);
        }

        string tempDir = Path.Combine(PacksDir, "_tmp_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            ExtractAll(zipBytes, tempDir);

            // 落盘前复核：每条解压路径必须在 tempDir 内。
            foreach (string f in Directory.GetFiles(tempDir, "*", SearchOption.AllDirectories))
            {
                string full = Path.GetFullPath(f);
                if (!full.StartsWith(Path.GetFullPath(tempDir), StringComparison.OrdinalIgnoreCase))
                {
                    error = "bad_path"; return null;
                }
            }

            Directory.Move(tempDir, finalDir);
            return m.Id;
        }
        catch (Exception ex)
        {
            error = "import_failed:" + ex.GetType().Name;
            TryDelete(tempDir);
            return null;
        }
    }

    /// <summary>卸载包；id 不合法或目录越界拒绝删除。</summary>
    public bool Remove(string id, out string error)
    {
        error = "";
        if (!PetPack.IsSafeId(id)) { error = "bad_id"; return false; }
        string dir = Path.GetFullPath(Path.Combine(PacksDir, id));
        string root = Path.GetFullPath(PacksDir);
        if (!dir.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(dir))
        {
            error = "not_found"; return false;
        }
        try
        {
            Directory.Delete(dir, true);
            return true;
        }
        catch (Exception ex)
        {
            error = "remove_failed:" + ex.GetType().Name;
            return false;
        }
    }

    private void ExtractAll(byte[] zipBytes, string destDir)
    {
        using (var ms = new MemoryStream(zipBytes, false))
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Read, false))
        {
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                string name = (e.FullName ?? "").Replace('\\', '/');
                if (name.EndsWith("/", StringComparison.Ordinal)) continue;
                string why;
                if (!PetPack.IsSafeRelPath(name, out why)) throw new InvalidDataException(why);
                string full = Path.GetFullPath(Path.Combine(destDir, name));
                if (!full.StartsWith(Path.GetFullPath(destDir), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("bad_path");
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                using (Stream input = e.Open())
                using (FileStream output = File.Create(full))
                {
                    byte[] buf = new byte[81920];
                    int n;
                    while ((n = input.Read(buf, 0, buf.Length)) > 0) output.Write(buf, 0, n);
                }
            }
        }
    }

    private static string ExtractEntryText(byte[] zipBytes, string entryName)
    {
        using (var ms = new MemoryStream(zipBytes, false))
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Read, false))
        {
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                if (string.Equals(e.FullName, entryName, StringComparison.Ordinal))
                {
                    using (Stream s = e.Open())
                    using (var reader = new StreamReader(s))
                    return reader.ReadToEnd();
                }
            }
        }
        return null;
    }

    private static string SafeReadAllText(string path)
    {
        try { return File.ReadAllText(path); }
        catch { return ""; }
    }

    private static string RelPath(string root, string full)
    {
        string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        string f = Path.GetFullPath(full);
        if (f.StartsWith(r, StringComparison.OrdinalIgnoreCase))
            return f.Substring(r.Length).TrimStart(Path.DirectorySeparatorChar).Replace('\\', '/');
        return Path.GetFileName(full);
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch { /* 保留待下次清理 */ }
    }
}
