using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

/// <summary>WebView2 hosting: embedded web bundle, virtual host, media streaming.</summary>
static class WebCore
{
    public const string Host = "app.studymoon.local";
    public const string BaseUrl = "https://app.studymoon.local/app/index.html";
    public const string CaptureUrl = "https://app.studymoon.local/app/index.html?capture=1";

    /// <summary>Extract the embedded web bundle (web.zip) to the data folder when its content hash changes.</summary>
    public static void ExtractBundle(StudyStore store)
    {
        Assembly asm = Assembly.GetExecutingAssembly();
        using (Stream res = asm.GetManifestResourceStream("web.zip"))
        {
            if (res == null) throw new Exception("缺少内嵌前端资源 web.zip");
            byte[] bytes;
            using (MemoryStream ms = new MemoryStream())
            {
                res.CopyTo(ms);
                bytes = ms.ToArray();
            }
            string want;
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(h.Length * 2);
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                want = sb.ToString();
            }
            string markerFile = Path.Combine(store.Root, "web.version2");
            string appDir = Path.Combine(store.WebDir, "app");
            string have = File.Exists(markerFile) ? File.ReadAllText(markerFile).Trim() : "";
            if (!Directory.Exists(appDir) || !File.Exists(Path.Combine(appDir, "index.html")) || have != want)
            {
                // 逐文件覆盖解压（不先删目录），即使旧前端资源被占用也能完成升级；marker 用内容 SHA256，前端一改必更新
                Directory.CreateDirectory(appDir);
                string fullApp = Path.GetFullPath(appDir);
                if (!fullApp.EndsWith(Path.DirectorySeparatorChar.ToString())) fullApp += Path.DirectorySeparatorChar;
                using (MemoryStream zms = new MemoryStream(bytes))
                using (ZipArchive za = new ZipArchive(zms, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in za.Entries)
                    {
                        string rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                        if (rel.Length == 0) continue;
                        string dest = Path.GetFullPath(Path.Combine(appDir, rel));
                        if (!dest.StartsWith(fullApp, StringComparison.OrdinalIgnoreCase)) continue;
                        if (entry.Name.Length == 0)
                        {
                            Directory.CreateDirectory(dest);
                            continue;
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        using (Stream es = entry.Open())
                        using (FileStream fs = File.Create(dest)) es.CopyTo(fs);
                    }
                }
                File.WriteAllText(markerFile, want);
            }
        }
    }

    public static async Task<CoreWebView2> InitAsync(WebView2 web, StudyStore store)
    {
        EnsureMediaLink(store);
        Directory.CreateDirectory(store.WebViewDir);
        string dbg = "--enable-gpu-rasterization --enable-zero-copy --enable-features=CanvasOopRasterization";
#if DEBUG
        dbg += " --remote-debugging-port=9333";
#endif
        CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, store.WebViewDir, new CoreWebView2EnvironmentOptions(dbg));
        await web.EnsureCoreWebView2Async(env);
        CoreWebView2 core = web.CoreWebView2;
        // V11.1.0：保留自定义右键菜单能力；默认右键由前端统一接管为场景化菜单。DevTools / 浏览器快捷键 / 自动填充仍保持禁用。
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        core.Settings.IsPinchZoomEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsBuiltInErrorPageEnabled = false;
        // V11.0 资料库：WebView2 默认允许外部文件拖入（AllowExternalDrop 默认 true），前端监听 drag/drop 导入 PDF / Word
        core.SetVirtualHostNameToFolderMapping(Host, store.WebDir, CoreWebView2HostResourceAccessKind.Allow);
        core.SetVirtualHostNameToFolderMapping("media.studymoon.local", store.AssetsDir, CoreWebView2HostResourceAccessKind.Allow);
        core.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!UrlPolicy.IsAppUri(e.Uri)) e.Cancel = true;
        };
        core.FrameNavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!UrlPolicy.IsAllowedFrameUri(e.Uri)) e.Cancel = true;
        };
        core.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            OpenExternalSafely(e.Uri);
        };
        core.PermissionRequested += delegate(object s, CoreWebView2PermissionRequestedEventArgs e)
        {
            // 应用只需要本机截图 / 文件对话框，不需要摄像头、麦克风、定位、剪贴板读取等浏览器权限。
            e.State = CoreWebView2PermissionState.Deny;
            e.SavesInProfile = false;
            e.Handled = true;
        };
        core.DownloadStarting += delegate(object s, CoreWebView2DownloadStartingEventArgs e)
        {
            e.Cancel = true;
            e.Handled = true;
        };
        core.ServerCertificateErrorDetected += delegate(object s, CoreWebView2ServerCertificateErrorDetectedEventArgs e)
        {
            e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
        };
        core.BasicAuthenticationRequested += delegate(object s, CoreWebView2BasicAuthenticationRequestedEventArgs e)
        {
            e.Cancel = true;
        };
        return core;
    }

    public static bool IsTrustedSource(string source)
    {
        return UrlPolicy.IsAppUri(source);
    }

    public static void OpenExternalSafely(string url)
    {
        Uri uri;
        if (!UrlPolicy.TrySafeExternalUrl(url, out uri)) return;
        try { using (Process p = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })) { } }
        catch { }
    }


    /// <summary>Expose the runtime assets folder at /media/* by an NTFS directory junction inside the mapped site root.</summary>
    public static void EnsureMediaLink(StudyStore store)
    {
        try
        {
            string link = Path.Combine(store.WebDir, "media");
            if (Directory.Exists(link)) return;
            if (File.Exists(link)) File.Delete(link);
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + store.AssetsDir + "\"");
            psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(psi)) { if (p != null) p.WaitForExit(4000); }
        }
        catch { }
    }
    static string Mime(string file)
    {
        string ext = Path.GetExtension(file).ToLowerInvariant();
        switch (ext)
        {
            case ".png": return "image/png";
            case ".jpg": case ".jpeg": return "image/jpeg";
            case ".gif": return "image/gif";
            case ".webp": return "image/webp";
            case ".svg": return "image/svg+xml";
            case ".bmp": return "image/bmp";
            default: return "application/octet-stream";
        }
    }

    public static void SendResult(WebView2 web, object id, object result, string error)
    {
        try
        {
            // 通道已断（控件释放 / CoreWebView2 为空）时直接返回，避免触碰已释放对象抛二次异常。
            if (web == null || web.IsDisposed || web.CoreWebView2 == null) return;
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["id"] = id;
            if (!string.IsNullOrEmpty(error)) msg["error"] = error; else msg["result"] = result;
            web.CoreWebView2.PostWebMessageAsJson(MiniJson.Write(msg));
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("SendResult 回包失败（通道可能已断）: " + ex.Message); }
    }

    public static void SendEvent(WebView2 web, string name, object payload)
    {
        try
        {
            if (web == null || web.CoreWebView2 == null) return;
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["event"] = name; msg["payload"] = payload;
            web.CoreWebView2.PostWebMessageAsJson(MiniJson.Write(msg));
        }
        catch { }
    }

    public static string ReadMessage(CoreWebView2WebMessageReceivedEventArgs e)
    {
        try { if (!IsTrustedSource(e.Source)) return null; } catch { return null; }
        try { return e.TryGetWebMessageAsString(); } catch { }
        return e.WebMessageAsJson;
    }
}