using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

/// <summary>
/// V11.2：从 Chrome / Edge / Firefox 等浏览器地址栏读取当前 URL（只读地址栏 ValuePattern，不读取页面正文）。
/// 读取在后台线程执行并按窗口缓存 3.5 秒，失败时返回空字符串，调用方回退到标题识别，不阻塞学习检测定时器。
/// </summary>
static class BrowserUrlReader
{
    static readonly string[] AddressNameHints = { "address", "地址", "url", "omnibox", "urlbar", "搜索或输入", "search or type", "搜索栏", "地址栏" };
    static readonly string[] AddressIdHints = { "address", "omnibox", "urlbar", "editbox" };

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    public static string ReadUrl(IntPtr hwnd, string procName)
    {
        if (hwnd == IntPtr.Zero) return "";
        try
        {
            AutomationElement root = AutomationElement.FromHandle(hwnd);
            if (root == null) return "";
            string best = "";
            int bestScore = -1;
            try
            {
                Condition cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit);
                AutomationElementCollection edits = root.FindAll(TreeScope.Descendants, cond);
                int count = Math.Min(edits.Count, 50);
                for (int i = 0; i < count; i++)
                {
                    AutomationElement el = edits[i];
                    if (el == null) continue;
                    string name = "", aid = "", val = "";
                    try { name = el.Current.Name ?? ""; } catch { }
                    try { aid = el.Current.AutomationId ?? ""; } catch { }
                    try
                    {
                        object vp;
                        if (el.TryGetCurrentPattern(ValuePattern.Pattern, out vp))
                        {
                            ValuePattern pattern = vp as ValuePattern;
                            if (pattern != null) val = pattern.Current.Value ?? "";
                        }
                    }
                    catch { }
                    val = (val ?? "").Trim();
                    if (val.Length == 0 || val.Length > 4096) continue;
                    string nl = name.ToLowerInvariant();
                    string al = aid.ToLowerInvariant();
                    int score = 0;
                    foreach (string h in AddressIdHints) if (al.IndexOf(h, StringComparison.Ordinal) >= 0) { score += 4; break; }
                    foreach (string h in AddressNameHints) if (nl.IndexOf(h, StringComparison.Ordinal) >= 0) { score += 3; break; }
                    if (LooksLikeAddress(val)) score += 6;
                    if (score > bestScore) { bestScore = score; best = val; }
                }
            }
            catch { }
            if (bestScore >= 3 && best.Length > 0) return best;

            // 兜底：部分浏览器（例如旧版 Firefox / 定制 Chromium）地址栏 ValuePattern 不可用时，尝试 Document 的 Value
            try
            {
                Condition docCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document);
                AutomationElement doc = root.FindFirst(TreeScope.Descendants, docCond);
                if (doc != null)
                {
                    object vp;
                    if (doc.TryGetCurrentPattern(ValuePattern.Pattern, out vp))
                    {
                        ValuePattern pattern = vp as ValuePattern;
                        string v = pattern != null ? (pattern.Current.Value ?? "") : "";
                        if (LooksLikeAddress(v)) return v.Trim();
                    }
                }
            }
            catch { }
        }
        catch { }
        return "";
    }

    static bool LooksLikeAddress(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim();
        if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return true;
        if (s.IndexOf("://", StringComparison.Ordinal) > 0) return true;
        if (s.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) || s.StartsWith("127.0.0.1")) return true;
        if (s.IndexOf(' ') >= 0) return false;
        // 只有域名 / 域名+路径
        int slash = s.IndexOf('/');
        string first = slash > 0 ? s.Substring(0, slash) : s;
        int colon = first.IndexOf(':');
        if (colon > 0) first = first.Substring(0, colon);
        return first.IndexOf('.') > 0 && first.Length <= 253;
    }

    public static string WindowClass(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero) return "";
            StringBuilder sb = new StringBuilder(256);
            int n = GetClassName(hwnd, sb, sb.Capacity);
            return n > 0 ? sb.ToString(0, n) : "";
        }
        catch { return ""; }
    }
}

/// <summary>浏览器地址栏后台缓存：标题变化时保留上一地址并异步刷新，避免 AI 回答流式更新标题导致识别闪烁。</summary>
class BrowserUrlCache
{
    readonly object gate = new object();
    IntPtr hwnd = IntPtr.Zero;
    string proc = "";
    string title = "";
    string url = "";
    DateTime fetchedAt = DateTime.MinValue;
    bool busy = false;

    public string Get(IntPtr h, string procName, string winTitle)
    {
        string ret;
        IntPtr fetchH = IntPtr.Zero;
        string fetchProc = "";
        DateTime now = DateTime.Now;
        lock (gate)
        {
            if (h != hwnd || procName != proc)
            {
                hwnd = h; proc = procName ?? ""; title = ""; url = ""; fetchedAt = DateTime.MinValue;
            }
            if ((winTitle ?? "") != title)
            {
                title = winTitle ?? "";
                // 标题变了（可能已跳转 / 切换标签），但保留旧 URL 直到后台刷新完成，防止界面瞬间退化成低置信度
                if (!busy) fetchedAt = DateTime.MinValue;
            }
            ret = url;
            bool need = !busy && (fetchedAt == DateTime.MinValue || (now - fetchedAt).TotalMilliseconds > 3500);
            if (need && h != IntPtr.Zero)
            {
                busy = true; fetchH = h; fetchProc = procName ?? "";
            }
        }
        if (fetchH != IntPtr.Zero)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string got = "";
                try { got = BrowserUrlReader.ReadUrl(fetchH, fetchProc); } catch { }
                lock (gate)
                {
                    if (hwnd == fetchH && proc == fetchProc)
                    {
                        url = got ?? "";
                        fetchedAt = DateTime.Now;
                    }
                    busy = false;
                }
            });
        }
        return ret;
    }

    public void Reset()
    {
        lock (gate) { hwnd = IntPtr.Zero; proc = ""; title = ""; url = ""; fetchedAt = DateTime.MinValue; busy = false; }
    }
}