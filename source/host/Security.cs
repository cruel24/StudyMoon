using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// V10.9-M 安全基础设施：API Key 静态加密（Windows DPAPI / CurrentUser）、URL 白名单校验与安全解压。
/// 目标是在不改变现有数据格式的前提下，提升发布版对密钥泄露、恶意链接与压缩包穿越的防护。
/// </summary>
static class SecretProtector
{
    public const string Prefix = "dpapi:";

    public static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        if (plain.StartsWith(Prefix, StringComparison.Ordinal)) return plain;
        try
        {
            byte[] raw = Encoding.UTF8.GetBytes(plain);
            byte[] enc = ProtectedData.Protect(raw, null, DataProtectionScope.CurrentUser);
            return Prefix + Convert.ToBase64String(enc);
        }
        catch
        {
            // 极端环境下 DPAPI 不可用时保持可用性；正常 Windows 用户会话下都会走加密分支。
            return plain;
        }
    }

    public static string Unprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal)) return stored;
        try
        {
            byte[] enc = Convert.FromBase64String(stored.Substring(Prefix.Length));
            byte[] raw = ProtectedData.Unprotect(enc, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(raw);
        }
        catch
        {
            // 换了 Windows 用户或机器后无法解密：按未配置处理，让用户重新输入，而不是把密文当密钥发出去。
            return "";
        }
    }

    static Dictionary<string, object> CloneMap(Dictionary<string, object> src)
    {
        if (src == null) return null;
        return MiniJson.Obj(MiniJson.TryParse(MiniJson.Write(src)));
    }

    public static bool HasPlaintextAiSecrets(Dictionary<string, object> ai)
    {
        if (ai == null) return false;
        Dictionary<string, object> providers = MiniJson.Obj(ai.ContainsKey("providers") ? ai["providers"] : null);
        if (providers == null) return false;
        foreach (KeyValuePair<string, object> kv in providers)
        {
            Dictionary<string, object> p = MiniJson.Obj(kv.Value);
            if (p == null || !p.ContainsKey("apiKey")) continue;
            string key = MiniJson.Str(p, "apiKey", "");
            if (key.Length > 0 && !key.StartsWith(Prefix, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>返回加密后的副本，不修改内存中的明文配置。</summary>
    public static Dictionary<string, object> SealAi(Dictionary<string, object> ai)
    {
        Dictionary<string, object> copy = CloneMap(ai);
        if (copy == null) return null;
        Dictionary<string, object> providers = MiniJson.Obj(copy.ContainsKey("providers") ? copy["providers"] : null);
        if (providers != null)
        {
            foreach (KeyValuePair<string, object> kv in providers)
            {
                Dictionary<string, object> p = MiniJson.Obj(kv.Value);
                if (p == null || !p.ContainsKey("apiKey")) continue;
                string key = MiniJson.Str(p, "apiKey", "");
                if (key.Length > 0) p["apiKey"] = Protect(key);
            }
        }
        return copy;
    }

    /// <summary>就地解密从 SQLite 读出的 AI 配置，供界面显示与宿主调用。</summary>
    public static void UnsealAi(Dictionary<string, object> ai)
    {
        if (ai == null) return;
        Dictionary<string, object> providers = MiniJson.Obj(ai.ContainsKey("providers") ? ai["providers"] : null);
        if (providers == null) return;
        foreach (KeyValuePair<string, object> kv in providers)
        {
            Dictionary<string, object> p = MiniJson.Obj(kv.Value);
            if (p == null || !p.ContainsKey("apiKey")) continue;
            string key = MiniJson.Str(p, "apiKey", "");
            if (key.Length > 0) p["apiKey"] = Unprotect(key);
        }
    }
}

/// <summary>集中式网络地址策略：禁止 file/自定义协议、禁止 URL 内凭据、远程强制 HTTPS。</summary>
static class UrlPolicy
{
    public const string AppOrigin = "https://app.studymoon.local";

    public static bool IsLoopbackHost(Uri u)
    {
        if (u == null) return false;
        if (u.IsLoopback) return true;
        string h = (u.Host ?? "").Trim().Trim('[', ']').ToLowerInvariant();
        return h == "localhost" || h == "127.0.0.1" || h == "::1";
    }

    public static bool IsLoopback(string url)
    {
        Uri u;
        if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out u)) return false;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return false;
        return IsLoopbackHost(u);
    }

    public static bool IsHttpUrl(string url)
    {
        Uri u;
        if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out u)) return false;
        return u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps;
    }

    public static void RequireSafeHttpUrl(string url)
    {
        string raw = (url ?? "").Trim();
        Uri u;
        if (raw.Length == 0 || !Uri.TryCreate(raw, UriKind.Absolute, out u))
            throw new InvalidOperationException("接口地址格式无效");
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("仅支持 http:// 或 https:// 接口地址");
        if (string.IsNullOrEmpty(u.Host))
            throw new InvalidOperationException("接口地址格式无效");
        if (!string.IsNullOrEmpty(u.UserInfo))
            throw new InvalidOperationException("接口地址不能包含用户名或密码");
        if (u.Scheme == Uri.UriSchemeHttp && !IsLoopbackHost(u))
            throw new InvalidOperationException("远程接口必须使用 https://（仅 127.0.0.1 / localhost 允许 http://）");
        if (raw.Length > 2048)
            throw new InvalidOperationException("接口地址过长");
    }

    public static bool IsAppUri(string uri)
    {
        Uri u;
        if (!Uri.TryCreate((uri ?? "").Trim(), UriKind.Absolute, out u)) return false;
        if (u.Scheme != Uri.UriSchemeHttps) return false;
        return u.Host.Equals("app.studymoon.local", StringComparison.OrdinalIgnoreCase) && u.Port == 443;
    }

    public static bool IsMediaUri(string uri)
    {
        Uri u;
        if (!Uri.TryCreate((uri ?? "").Trim(), UriKind.Absolute, out u)) return false;
        if (u.Scheme != Uri.UriSchemeHttps) return false;
        return u.Host.Equals("media.studymoon.local", StringComparison.OrdinalIgnoreCase) && u.Port == 443;
    }

    public static bool IsAllowedFrameUri(string uri)
    {
        return IsAppUri(uri) || IsMediaUri(uri);
    }

    /// <summary>仅允许用系统浏览器打开 https 外链，阻止 file、ms-msdt 等危险协议。</summary>
    public static bool TrySafeExternalUrl(string url, out Uri uri)
    {
        uri = null;
        string raw = (url ?? "").Trim();
        if (raw.Length == 0 || raw.Length > 2048) return false;
        Uri u;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out u)) return false;
        if (u.Scheme != Uri.UriSchemeHttps) return false;
        if (!string.IsNullOrEmpty(u.UserInfo)) return false;
        if (string.IsNullOrEmpty(u.Host)) return false;
        uri = u;
        return true;
    }
}

/// <summary>安全 ZIP 解压：阻止 ../ 路径穿越与超大压缩炸弹。</summary>
static class SafeZip
{
    public const int MaxEntries = 40000;
    public const long MaxTotalBytes = 4L * 1024 * 1024 * 1024;
    public const long MaxEntryBytes = 1024L * 1024 * 1024;

    public static void ExtractToDirectory(string zipPath, string destDir)
    {
        string root = Path.GetFullPath(destDir);
        if (!root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            root += Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);
        using (ZipArchive zip = ZipFile.OpenRead(zipPath))
        {
            int count = 0;
            long total = 0;
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                count++;
                if (count > MaxEntries) throw new InvalidDataException("备份包文件数量超出安全限制");
                string name = (e.FullName ?? "").Replace('\\', '/');
                if (name.IndexOf('\0') >= 0) throw new InvalidDataException("备份包包含非法文件名");
                string rel = name.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                if (rel.Length == 0) continue;
                string full = Path.GetFullPath(Path.Combine(root, rel));
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("备份包包含越界路径：" + name);
                if (name.EndsWith("/", StringComparison.Ordinal) || string.IsNullOrEmpty(e.Name))
                {
                    Directory.CreateDirectory(full);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                long entryBytes = 0;
                using (Stream input = e.Open())
                using (FileStream output = File.Create(full))
                {
                    byte[] buf = new byte[81920];
                    int n;
                    while ((n = input.Read(buf, 0, buf.Length)) > 0)
                    {
                        entryBytes += n;
                        total += n;
                        if (entryBytes > MaxEntryBytes || total > MaxTotalBytes)
                            throw new InvalidDataException("备份包解压后体积超出安全限制");
                        output.Write(buf, 0, n);
                    }
                }
            }
        }
    }
}