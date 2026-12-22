using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

/// <summary>
/// V10.5-M Search 2.0：多关键词 AND 匹配 + 字段加权（标题/标签/学科/正文）+ 匹配摘要。
/// 与前端 lib/search.js 使用同一套权重，保证侧栏筛选、命令面板与宿主 RPC 结果一致。
/// </summary>
static class SearchRank
{
    public static List<string> Tokenize(string query)
    {
        List<string> list = new List<string>();
        string raw = (query ?? "").Trim().ToLowerInvariant();
        if (raw.Length == 0) return list;
        foreach (string t in raw.Split(new char[] { ' ', '\t', '\r', '\n', ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string x = t.Trim();
            if (x.Length == 0 || list.Contains(x)) continue;
            list.Add(x);
            if (list.Count >= 8) break;
        }
        return list;
    }

    static int CountOccurrences(string hay, string needle)
    {
        if (string.IsNullOrEmpty(hay) || string.IsNullOrEmpty(needle)) return 0;
        int n = 0, i = 0;
        while (true)
        {
            int p = hay.IndexOf(needle, i, StringComparison.Ordinal);
            if (p < 0) break;
            n++; i = p + needle.Length;
            if (n >= 20) break;
        }
        return n;
    }

    static string S(Dictionary<string, object> n, string key)
    {
        if (n == null || !n.ContainsKey(key) || n[key] == null) return "";
        return Convert.ToString(n[key], CultureInfo.InvariantCulture) ?? "";
    }

    static string TagsText(Dictionary<string, object> n)
    {
        if (n == null || !n.ContainsKey("tags") || n["tags"] == null) return "";
        List<object> arr = n["tags"] as List<object>;
        if (arr != null) return string.Join(" ", arr.Where(x => x != null).Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).ToArray());
        return S(n, "tags");
    }

    public static string Snippet(string text, List<string> tokens, int radius)
    {
        // V10.5-M：搜索摘要去掉 LaTeX/化学式源码标记（$…$、\\ce{}、\\mathrm{}、上下标花括号），只保留可读文本
        string src = (text ?? "")
            .Replace("$", "")
            .Replace("\\ce{", "").Replace("\\mathrm{", "").Replace("\\text{", "")
            .Replace("\\mathbf{", "").Replace("\\operatorname{", "");
        src = System.Text.RegularExpressions.Regex.Replace(src, @"\^\{([^{}]*)\}", "$1");
        src = System.Text.RegularExpressions.Regex.Replace(src, @"_\{([^{}]*)\}", "$1");
        src = System.Text.RegularExpressions.Regex.Replace(src, @"\\frac\{([^{}]*)\}\{([^{}]*)\}", "$1/$2");
        src = System.Text.RegularExpressions.Regex.Replace(src, @"\\(?:to|rightarrow|longrightarrow)", "→");
        src = System.Text.RegularExpressions.Regex.Replace(src, @"\\cdot", "·");
        src = System.Text.RegularExpressions.Regex.Replace(src, @"\\times", "×");
        src = System.Text.RegularExpressions.Regex.Replace(src, @"\\(?:left|right)", "");
        src = System.Text.RegularExpressions.Regex.Replace(src, @"\\[,;!\s]", " ");
        src = System.Text.RegularExpressions.Regex.Replace(src, @"[{}]", "");
        src = System.Text.RegularExpressions.Regex.Replace(src, @"\s+", " ").Trim();
        if (src.Length == 0) return "";
        string low = src.ToLowerInvariant();
        int hit = -1, hitLen = 0;
        foreach (string t in tokens)
        {
            int p = low.IndexOf(t, StringComparison.Ordinal);
            if (p >= 0 && (hit < 0 || p < hit)) { hit = p; hitLen = t.Length; }
        }
        if (hit < 0) return src.Length > radius * 2 ? src.Substring(0, radius * 2) + "…" : src;
        int st = Math.Max(0, hit - radius);
        int en = Math.Min(src.Length, hit + hitLen + radius);
        return (st > 0 ? "…" : "") + src.Substring(st, en - st) + (en < src.Length ? "…" : "");
    }

    public static Dictionary<string, object> Search(List<Dictionary<string, object>> notes, string query, int limit)
    {
        List<string> tokens = Tokenize(query);
        List<Dictionary<string, object>> outList = new List<Dictionary<string, object>>();
        if (tokens.Count > 0)
        {
            string phrase = string.Join(" ", tokens.ToArray());
            foreach (Dictionary<string, object> n in notes ?? new List<Dictionary<string, object>>())
            {
                if (S(n, "deletedAt").Length > 0) continue;
                string title = S(n, "title").ToLowerInvariant();
                string plainRaw = S(n, "plain");
                string plain = plainRaw.ToLowerInvariant();
                string tagStr = TagsText(n).ToLowerInvariant();
                string subject = S(n, "subject").ToLowerInvariant();
                bool all = true;
                int score = 0;
                foreach (string t in tokens)
                {
                    int inTitle = CountOccurrences(title, t);
                    int inTags = CountOccurrences(tagStr, t);
                    int inSubject = CountOccurrences(subject, t);
                    int inBody = CountOccurrences(plain, t);
                    if (inTitle == 0 && inTags == 0 && inSubject == 0 && inBody == 0) { all = false; break; }
                    score += Math.Min(inTitle, 6) * 14;
                    score += Math.Min(inTags, 4) * 9;
                    score += Math.Min(inSubject, 3) * 6;
                    score += Math.Min(inBody, 12) * 2;
                    if (tagStr == t) score += 8;
                    if (subject == t) score += 6;
                }
                if (!all) continue;
                if (tokens.Count > 1)
                {
                    if (title.Contains(phrase)) score += 20;
                    if (plain.Contains(phrase)) score += 8;
                }
                string src = plainRaw.Length > 0 ? plainRaw : S(n, "title");
                Dictionary<string, object> item = new Dictionary<string, object>();
                item["id"] = S(n, "id"); item["title"] = S(n, "title").Length > 0 ? S(n, "title") : "未命名笔记";
                item["subject"] = S(n, "subject"); item["snippet"] = Snippet(src, tokens, 28);
                item["updatedAt"] = S(n, "updatedAt"); item["score"] = (long)score;
                outList.Add(item);
            }
            outList.Sort(delegate (Dictionary<string, object> a, Dictionary<string, object> b)
            {
                long sa = Convert.ToInt64(a["score"], CultureInfo.InvariantCulture), sb = Convert.ToInt64(b["score"], CultureInfo.InvariantCulture);
                int c = sb.CompareTo(sa);
                if (c != 0) return c;
                return string.CompareOrdinal(Convert.ToString(b["updatedAt"]), Convert.ToString(a["updatedAt"]));
            });
        }
        int lim = limit > 0 ? limit : 20;
        if (outList.Count > lim) outList = outList.GetRange(0, lim);
        Dictionary<string, object> res = new Dictionary<string, object>();
        res["results"] = outList.Cast<object>().ToList();
        res["tokens"] = tokens.Cast<object>().ToList();
        return res;
    }
}
