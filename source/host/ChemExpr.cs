using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// M2 chemical expression parser / validator (priority module of the V10 model plan).
/// Scores a candidate as S = 0.65*Pv + 0.20*Pg + 0.15*Pc (Pv = visual confidence,
/// Pg = grammar score, Pc = context score). The original text is never rewritten:
/// corrections are produced only as separate candidates with needsConfirm=true.
/// </summary>
class ChemIssue
{
    public string code = "";
    public string message = "";
    public string severity = "info"; // info | warn | error
    public int start = -1, length = 0;
    public string suggestion = "";
    public Dictionary<string, object> ToMap()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["code"] = code; m["message"] = message; m["severity"] = severity;
        if (start >= 0) { m["start"] = start; m["length"] = length; }
        if (!string.IsNullOrEmpty(suggestion)) m["suggestion"] = suggestion;
        return m;
    }
}

class ChemCandidate
{
    public string original = "", latex = "", reason = "", kind = "";
    public string plain = "";
    public double score = 0;
    public Dictionary<string, object> ToMap()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["original"] = original; m["latex"] = latex; m["plain"] = plain; m["reason"] = reason; m["kind"] = kind;
        m["score"] = Math.Round(score, 3); m["needsConfirm"] = true;
        return m;
    }
}

class ChemParseResult
{
    public bool ok = true;
    public bool isChemistry = false;
    public string original = "", latex = "", kind = "plain", display = "";
    public double score = 0, visual = 1, grammar = 0, context = 0;
    public bool needsConfirm = false;
    public List<ChemIssue> issues = new List<ChemIssue>();
    public List<ChemCandidate> candidates = new List<ChemCandidate>();
    public Dictionary<string, object> extra = new Dictionary<string, object>();

    public Dictionary<string, object> ToMap()
    {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["ok"] = ok; m["isChemistry"] = isChemistry; m["original"] = original;
        m["latex"] = latex; m["display"] = display; m["kind"] = kind;
        m["score"] = Math.Round(score, 3);
        m["visual"] = Math.Round(visual, 3); m["grammar"] = Math.Round(grammar, 3); m["context"] = Math.Round(context, 3);
        m["needsConfirm"] = needsConfirm;
        List<object> iss = new List<object>();
        foreach (ChemIssue i in issues) iss.Add(i.ToMap());
        m["issues"] = iss;
        List<object> cands = new List<object>();
        foreach (ChemCandidate c in candidates) cands.Add(c.ToMap());
        m["candidates"] = cands;
        m["extra"] = extra;
        return m;
    }
}

static class ChemFormat
{
    static readonly HashSet<string> Elements = new HashSet<string>(new string[] {
        "H","He","Li","Be","B","C","N","O","F","Ne","Na","Mg","Al","Si","P","S","Cl","Ar","K","Ca","Sc","Ti","V","Cr","Mn","Fe","Co","Ni","Cu","Zn","Ga","Ge","As","Se","Br","Kr",
        "Rb","Sr","Y","Zr","Nb","Mo","Tc","Ru","Rh","Pd","Ag","Cd","In","Sn","Sb","Te","I","Xe","Cs","Ba","La","Ce","Pr","Nd","Pm","Sm","Eu","Gd","Tb","Dy","Ho","Er","Tm","Yb","Lu",
        "Hf","Ta","W","Re","Os","Ir","Pt","Au","Hg","Tl","Pb","Bi","Po","At","Rn","Fr","Ra","Ac","Th","Pa","U","Np","Pu","Am","Cm","Bk","Cf","Es","Fm","Md","No","Lr","Rf","Db","Sg","Bh","Hs","Mt","Ds","Rg","Cn","Nh","Fl","Mc","Lv","Ts","Og"
    });

    public static bool IsElement(string s) { return s != null && Elements.Contains(s); }
    public static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }
    public static double Round3(double v) { return Math.Round(Clamp(v, 0, 1), 3); }
    public static string NormDigits(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        StringBuilder sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c >= '０' && c <= '９') sb.Append((char)('0' + (c - '０')));
            else if (c == '－' || c == '−' || c == '–' || c == '—') sb.Append('-');
            else if (c == '＋') sb.Append('+');
            else if (c == '＝' || c == '⟶' || c == '➝' || c == '⟹' || c == '⇒' || c == '↔' || c == '⇄') sb.Append('→');
            else if (c == '（') sb.Append('(');
            else if (c == '）') sb.Append(')');
            else if (c == '［') sb.Append('[');
            else if (c == '］') sb.Append(']');
            else if (c == '·' || c == '•' || c == '∙' || c == '⋅' || c == '・') sb.Append('·');
            else if (c == '　' || c == '\t') sb.Append(' ');
            else if (c == 'π') sb.Append('π');
            else if (c == 'Π') sb.Append('Π');
            else sb.Append(c);
        }
        return sb.ToString();
    }

    // Unicode sub/superscripts -> plain ASCII forms: ₄ -> 4 (inside formula), ²⁺ -> ^{2+}
    public static string PreNorm(string s)
    {
        string n = NormDigits(s ?? "");
        StringBuilder sb = new StringBuilder(n.Length + 8);
        for (int i = 0; i < n.Length; i++)
        {
            char c = n[i];
            int d = "₀₁₂₃₄₅₆₇₈₉".IndexOf(c);
            if (d >= 0) { sb.Append((char)('0' + d)); continue; }
            int u = "⁰¹²³⁴⁵⁶⁷⁸⁹".IndexOf(c);
            if (u >= 0)
            {
                sb.Append("^{"); int j = i; bool any = false;
                while (j < n.Length)
                {
                    char cj = n[j];
                    int k = "⁰¹²³⁴⁵⁶⁷⁸⁹".IndexOf(cj);
                    if (k >= 0) { sb.Append((char)('0' + k)); any = true; j++; continue; }
                    if (cj == '⁺') { sb.Append('+'); any = true; j++; continue; }
                    if (cj == '⁻') { sb.Append('-'); any = true; j++; continue; }
                    break;
                }
                if (!any) { sb.Append('^'); sb.Remove(sb.Length - 2, 1); }
                else { sb.Append('}'); i = j - 1; }
                continue;
            }
            if (c == '⁺') { sb.Append("^{+}"); continue; }
            if (c == '⁻') { sb.Append("^{-}"); continue; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    // Strip $...$, \(...\), \ce{...} wrappers for parsing.
    public static string Unwrap(string raw)
    {
        string s = (raw ?? "").Trim();
        bool changed = true;
        while (changed && s.Length > 0)
        {
            changed = false;
            if (s.Length >= 2 && s.StartsWith("$$") && s.EndsWith("$$") && s.Length > 4) { s = s.Substring(2, s.Length - 4).Trim(); changed = true; continue; }
            if (s.Length >= 2 && s.StartsWith("$") && s.EndsWith("$") && s.Length > 2) { s = s.Substring(1, s.Length - 2).Trim(); changed = true; continue; }
            if (s.Length >= 4 && s.StartsWith("\\(") && s.EndsWith("\\)")) { s = s.Substring(2, s.Length - 4).Trim(); changed = true; continue; }
            if (s.Length >= 4 && s.StartsWith("\\[") && s.EndsWith("\\]")) { s = s.Substring(2, s.Length - 4).Trim(); changed = true; continue; }
            if (s.StartsWith("\\ce{") && s.EndsWith("}"))
            {
                int depth = 0, end = -1;
                for (int i = 3; i < s.Length; i++)
                {
                    if (s[i] == '{') depth++;
                    else if (s[i] == '}') { depth--; if (depth == 0) { end = i; break; } }
                }
                if (end == s.Length - 1) { s = s.Substring(4, s.Length - 5).Trim(); changed = true; continue; }
            }
            if (s.StartsWith("\\mathrm{") && s.EndsWith("}")) { s = s.Substring(8, s.Length - 9).Trim(); changed = true; continue; }
            if (s.StartsWith("\\text{") && s.EndsWith("}")) { s = s.Substring(6, s.Length - 7).Trim(); changed = true; continue; }
        }
        return s;
    }
}

class ChemParser
{
    // ---- intermediate AST for a formula/equation term ----
    class TermParse
    {
        public string original = "", normalized = "", phase = "", latexInner = "";
        public int coeff = 1;
        public bool isElectron = false;
        public int charge = 0;
        public bool hasCharge = false;
        public Dictionary<string, int> counts = new Dictionary<string, int>();
        public List<ChemIssue> issues = new List<ChemIssue>();
        public bool fatal = false;
        public string normRaw = ""; // original-ish term without charge, after PreNorm, for confusions
    }
    class EquationParse
    {
        public bool isEquation = false;
        public string arrow = "";
        public List<TermParse> left = new List<TermParse>();
        public List<TermParse> right = new List<TermParse>();
        public List<string> leftOps = new List<string>();
        public List<string> rightOps = new List<string>();
        public List<ChemIssue> issues = new List<ChemIssue>();
        public bool balanced = true;
    }

    static void AddIssue(List<ChemIssue> list, string code, string msg, string severity, int start, int len, string suggestion)
    {
        ChemIssue it = new ChemIssue();
        it.code = code; it.message = msg; it.severity = severity; it.start = start; it.length = len; it.suggestion = suggestion ?? "";
        list.Add(it);
    }

    static bool IsUpper(char c) { return c >= 'A' && c <= 'Z'; }
    static bool IsLower(char c) { return c >= 'a' && c <= 'z'; }
    static bool IsDigit(char c) { return c >= '0' && c <= '9'; }

    static string NormalizeSpaces(string s) { return Regex.Replace(s ?? "", "\\s+", " ").Trim(); }

    // ------------------------------------------------------------------ public entry
    public static ChemParseResult Parse(string raw, double visualHint)
    {
        return ParseInternal(raw, visualHint, true);
    }

    public static Dictionary<string, object> ParseMap(string raw, double visualHint)
    {
        return Parse(raw, visualHint).ToMap();
    }

    static ChemParseResult ParseInternal(string raw, double visualHint, bool allowCandidates)
    {
        ChemParseResult res = new ChemParseResult();
        res.original = raw ?? "";
        res.visual = ChemFormat.Clamp(visualHint <= 0 ? 1.0 : visualHint, 0, 1);
        string s = ChemFormat.PreNorm(ChemFormat.Unwrap(raw));
        s = NormalizeSpaces(s);
        if (s.Length == 0)
        {
            res.ok = false; res.grammar = 0; res.context = 0; res.score = 0; res.needsConfirm = true;
            AddIssue(res.issues, "empty", "没有可解析的化学表达式", "error", 0, 0, "");
            return res;
        }

        // 1) big pi bond: Π34 / π_3^4
        ChemParseResult special;
        if (TryBigPi(s, res.visual, out special)) { if (allowCandidates) AddCandidates(res, special, raw, visualHint); return special; }
        // 2) hybridization: d2sp3 / sp3d2 / dsp2
        if (TryHybrid(s, res.visual, out special)) { if (allowCandidates) AddCandidates(res, special, raw, visualHint); return special; }
        // 3) crystal field: t2g6eg2
        if (TryCrystalField(s, res.visual, out special)) { if (allowCandidates) AddCandidates(res, special, raw, visualHint); return special; }
        // 4) electron configuration: 1s22s22p6 / 3d8
        if (TryElectronConfig(s, res.visual, out special)) { if (allowCandidates) AddCandidates(res, special, raw, visualHint); return special; }

        // 5) formula / complex / equation
        EquationParse ep = ParseEquation(s);
        if (ep == null) { res.ok = false; res.needsConfirm = true; res.score = 0; return res; }

        CollectIssues(ep, res.issues);
        bool hasIssueHard = res.issues.Any(i => i.severity == "error" || i.severity == "warn");
        bool anyAtoms = ep.left.Any(t => t.counts.Count > 0 && !t.fatal) || ep.right.Any(t => t.counts.Count > 0 && !t.fatal);
        if (!anyAtoms && !ep.left.Any(t => t.isElectron) && !ep.right.Any(t => t.isElectron))
        {
            res.isChemistry = false; res.ok = false; res.grammar = 0; res.context = 0; res.score = 0; res.needsConfirm = true;
            return res;
        }
        res.isChemistry = true;
        res.kind = ep.isEquation ? (ep.left.Count <= 1 && ep.right.Count <= 1 ? "equation" : "equation") : (s.Contains("[") ? "complex" : "formula");
        res.latex = BuildEquationLatex(ep);
        res.display = "$" + res.latex + "$";
        res.grammar = ComputeGrammar(ep, res.issues);
        res.context = ComputeContext(ep, res.issues);
        res.score = WeightedScore(res.visual, res.grammar, res.context);
        res.needsConfirm = hasIssueHard || res.score < 0.85;

        if (allowCandidates && res.issues.Count > 0) AddCandidates(res, null, raw, visualHint);
        // extra summary
        if (ep.isEquation)
        {
            res.extra["leftTerms"] = ep.left.Count; res.extra["rightTerms"] = ep.right.Count;
            res.extra["balanced"] = ep.balanced; res.extra["arrow"] = ep.arrow;
        }
        if (res.issues.Any(i => i.code == "cl_confusion")) res.extra["clConfusion"] = true;
        if (res.issues.Any(i => i.code == "o_zero_confusion")) res.extra["oZeroConfusion"] = true;
        return res;
    }

    public static double WeightedScore(double pv, double pg, double pc)
    {
        return ChemFormat.Round3(0.65 * ChemFormat.Clamp(pv, 0, 1) + 0.20 * ChemFormat.Clamp(pg, 0, 1) + 0.15 * ChemFormat.Clamp(pc, 0, 1));
    }

    static void AddCandidates(ChemParseResult res, ChemParseResult special, string raw, double visualHint)
    {
        if (special != null)
        {
            // special forms generally have no alternative candidates unless flagged
            return;
        }
        string pre = ChemFormat.PreNorm(ChemFormat.Unwrap(raw ?? ""));
        pre = NormalizeSpaces(pre);
        List<KeyValuePair<string, string>> transforms = new List<KeyValuePair<string, string>>();
        foreach (ChemIssue it in res.issues)
        {
            if (it.code == "cl_confusion") transforms.Add(new KeyValuePair<string, string>("cl", "CI|C1"));
            else if (it.code == "co_case_ambiguity") transforms.Add(new KeyValuePair<string, string>("co", "CO(?=\\()"));
            else if (it.code == "o_zero_confusion") transforms.Add(new KeyValuePair<string, string>("oz", "0"));
        }
        HashSet<string> seenCodes = new HashSet<string>();
        HashSet<string> seen = new HashSet<string>();
        foreach (KeyValuePair<string, string> tr in transforms)
        {
            if (!seenCodes.Add(tr.Key)) continue;
            string changed = pre;
            string reason = "";
            if (tr.Key == "cl")
            {
                changed = Regex.Replace(pre, "CI(?![a-z])", "Cl");
                changed = Regex.Replace(changed, "C1(?![0-9])", "Cl");
                reason = "「CI / C1」疑似将氯元素 Cl 误识别，保留原文，提供 Cl 候选";
            }
            else if (tr.Key == "co")
            {
                changed = Regex.Replace(pre, "CO(?=\\()", "Co");
                reason = "配合物中的「CO(」疑似把 Co 误识别为一氧化碳，保留原文，提供 Co 候选";
            }
            else
            {
                changed = Regex.Replace(changed, "([A-Z][a-z]?)0([1-9])(?![0-9])", "$1O$2"); // C02 -> CO2
                changed = Regex.Replace(changed, "([A-Z][a-z]?[2-9])0(?![0-9])", "$1O"); // H20 -> H2O
                changed = Regex.Replace(changed, "([A-Z][a-z]?)0(?![0-9])", "$1O"); // C0 -> CO
                changed = Regex.Replace(changed, "(^|[+>=\\s])02(?=$|[+>=\\s-])", "$1O2"); // 2H2+02 -> 2H2+O2
                changed = Regex.Replace(changed, "(^|[+>=\\s])0(?=$|[+>=\\s-])", "$1O");
                reason = "「0」疑似字母「O」误识别，保留原文并提供候选（如 H20→H2O、C02→CO2、02→O2）";
            }
            if (changed == pre) continue;
            if (!seen.Add(changed)) continue;
            ChemParseResult alt = ParseInternal(changed, Math.Min(1.0, res.visual + 0.05), false);
            if (!alt.isChemistry) continue;
            ChemCandidate c = new ChemCandidate();
            c.original = res.original; c.latex = alt.latex; c.plain = changed; c.reason = reason; c.kind = alt.kind;
            c.score = alt.score;
            res.candidates.Add(c);
        }
    }

    static void CollectIssues(EquationParse ep, List<ChemIssue> issues)
    {
        foreach (ChemIssue i in ep.issues) issues.Add(i);
        foreach (TermParse t in ep.left) foreach (ChemIssue i in t.issues) issues.Add(i);
        foreach (TermParse t in ep.right) foreach (ChemIssue i in t.issues) issues.Add(i);
    }

    static double ComputeGrammar(EquationParse ep, List<ChemIssue> issues)
    {
        double g = 1.0;
        foreach (ChemIssue i in issues)
        {
            if (i.severity == "error") g -= 0.30;
            else if (i.severity == "warn") g -= 0.10;
        }
        if (ep.isEquation && !ep.balanced) g -= 0.10;
        return ChemFormat.Clamp(g, 0, 1);
    }

    static double ComputeContext(EquationParse ep, List<ChemIssue> issues)
    {
        double c = 0.95;
        foreach (ChemIssue i in issues)
        {
            if (i.code == "cl_confusion") c -= 0.18;
            else if (i.code == "co_case_ambiguity") c -= 0.08;
            else if (i.code == "o_zero_confusion") c -= 0.16;
            else if (i.code == "invalid_element") c -= 0.20;
            else if (i.code == "paren_unbalanced" || i.code == "bracket_unbalanced") c -= 0.22;
            else if (i.code == "charge_invalid") c -= 0.15;
        }
        if (ep.isEquation && ep.balanced) c += 0.05;
        return ChemFormat.Clamp(c, 0, 1);
    }

    // ------------------------------------------------------------------ special forms
    static bool TryBigPi(string s, double pv, out ChemParseResult res)
    {
        res = null;
        string compact = Regex.Replace(s, "\\s+", "");
        Match m = Regex.Match(compact, "^(?:\\\\Pi|\\\\pi|Π|π|pi|Pi)[_\\^\\{\\}]*(\\d)[_\\^\\{\\}]+(\\d)[\\}\\^_]*$");
        int sub = 0, sup = 0;
        if (m.Success)
        {
            sub = m.Groups[1].Value[0] - '0'; sup = m.Groups[2].Value[0] - '0';
        }
        else
        {
            m = Regex.Match(compact, "^(?:\\\\Pi|\\\\pi|Π|π|pi|Pi)[_\\^\\{\\}]*([2-8])([2-8])[\\}\\^_]*$");
            if (!m.Success) return false;
            sub = m.Groups[1].Value[0] - '0'; sup = m.Groups[2].Value[0] - '0';
        }
        res = new ChemParseResult();
        res.original = s; res.isChemistry = true; res.kind = "big_pi"; res.visual = pv;
        bool valid = sub >= 2 && sub <= 8 && sup >= 2 && sup <= 8 && sup <= 2 * sub;
        res.latex = "\\Pi_{" + sub + "}^{" + sup + "}";
        res.display = "$" + res.latex + "$";
        res.extra["atoms"] = sub; res.extra["electrons"] = sup;
        res.grammar = valid ? 1.0 : 0.65;
        res.context = valid ? 0.95 : 0.70;
        if (!valid) AddIssue(res.issues, "bigpi_range", "大 π 键的原子数/电子数超出常见范围，请核对上下标位置", "warn", 0, s.Length, "");
        res.score = WeightedScore(pv, res.grammar, res.context);
        res.needsConfirm = !valid || res.score < 0.85;
        return true;
    }

    static bool TryHybrid(string s, double pv, out ChemParseResult res)
    {
        res = null;
        string c = Regex.Replace(s, "\\s+", "").ToLowerInvariant();
        // Avoid catching ordinary words / formulas. Must consist of s/p/d + optional digits and contain s or p.
        if (!Regex.IsMatch(c, "^(?:d[0-3]?|s[0-3]?|p[0-5]?)+$")) return false;
        if (!c.Contains("s") && !c.Contains("p") && !c.Contains("d")) return false;
        if (!c.Contains("s") && !c.Contains("p")) return false;
        // Require a recognizable hybridization shape (at least 2 orbitals or digit, not a single element letter)
        if (c.Length < 2) return false;
        // Electron configuration starts with digit so never reaches here.
        List<string> tokens = new List<string>();
        StringBuilder latex = new StringBuilder();
        int i = 0, total = 0;
        while (i < c.Length)
        {
            char orb = c[i++];
            if (orb != 's' && orb != 'p' && orb != 'd') return false;
            string num = "";
            while (i < c.Length && char.IsDigit(c[i])) { num += c[i]; i++; }
            int n = num.Length == 0 ? 1 : int.Parse(num, CultureInfo.InvariantCulture);
            if (n <= 0) return false;
            tokens.Add(orb + (num.Length > 0 ? num : ""));
            if (latex.Length > 0) { }
            latex.Append(orb);
            if (num.Length > 0 && num != "1") latex.Append("^{").Append(n.ToString(CultureInfo.InvariantCulture)).Append('}');
            total += n;
        }
        // must contain 's' and at least one of p/d, or be a single sp3-like form; total hybrid orbitals typically 2..6
        if (!tokens.Any(t => t.StartsWith("s"))) return false;
        if (tokens.Count == 1) return false; // e.g. "sp3" is 1 token "sp3"? tokenizer sees s then p(digit) => tokens = [s, p3], count=2, okay
        res = new ChemParseResult();
        res.original = s; res.isChemistry = true; res.kind = "hybridization"; res.visual = pv;
        res.latex = latex.ToString(); res.display = "$" + res.latex + "$";
        res.extra["orbitals"] = tokens; res.extra["hybridOrbitals"] = total;
        bool orderOk = true;
        string order = string.Join("", tokens.Select(t => t.Substring(0, 1)).ToArray());
        if (!(order.StartsWith("sp") || order.StartsWith("dsp") || order.StartsWith("d2sp") || order.StartsWith("dsp2") || order.StartsWith("sp3d"))) orderOk = false;
        bool valid = total >= 2 && total <= 6 && orderOk;
        res.grammar = valid ? 1.0 : 0.72;
        res.context = valid ? 0.95 : 0.72;
        if (!valid) AddIssue(res.issues, "hybrid_shape", "杂化轨道组合不常见，请核对 d/s/p 顺序与上标数量", "warn", 0, s.Length, "");
        res.score = WeightedScore(pv, res.grammar, res.context);
        res.needsConfirm = !valid || res.score < 0.85;
        return true;
    }

    static bool TryCrystalField(string s, double pv, out ChemParseResult res)
    {
        res = null;
        string before = Regex.Replace(s, "\\s+", "");
        if (before.Length < 3) return false;
        // normalize e_g / t_{2g} forms
        string c = before.Replace("{", "").Replace("}", "").Replace("^", "").Replace("_", "");
        Match m = Regex.Match(c, "^(?:(?:t2g|t1g|eg|a1g)[0-9]?)+$");
        if (!m.Success) return false;
        // Must include at least one label + digit, or two labels
        List<string> labels = new List<string>(); List<int> occ = new List<int>();
        int i = 0;
        while (i < c.Length)
        {
            string lab = null;
            foreach (string cand in new string[] { "t2g", "t1g", "a1g", "eg" })
                if (i + cand.Length <= c.Length && c.Substring(i, cand.Length) == cand) { lab = cand; break; }
            if (lab == null) return false;
            i += lab.Length;
            string d = "";
            while (i < c.Length && char.IsDigit(c[i])) { d += c[i]; i++; }
            labels.Add(lab); occ.Add(d.Length == 0 ? 0 : int.Parse(d, CultureInfo.InvariantCulture));
        }
        if (labels.Count == 0) return false;
        if (occ.All(x => x == 0) && labels.Count == 1) return false; // single "eg" not enough context
        int capT2g = 6, capEg = 4, capA1g = 2, capT1g = 6;
        StringBuilder latex = new StringBuilder();
        List<object> summary = new List<object>();
        bool valid = true;
        for (int k = 0; k < labels.Count; k++)
        {
            string lab = labels[k], ltx;
            if (lab == "t2g") { ltx = "t_{2g}"; if (occ[k] > capT2g) valid = false; }
            else if (lab == "t1g") { ltx = "t_{1g}"; if (occ[k] > capT1g) valid = false; }
            else if (lab == "a1g") { ltx = "a_{1g}"; if (occ[k] > capA1g) valid = false; }
            else { ltx = "e_{g}"; if (occ[k] > capEg) valid = false; }
            if (latex.Length > 0) latex.Append(' ');
            latex.Append(ltx).Append("^{").Append(occ[k]).Append('}');
            Dictionary<string, object> o = new Dictionary<string, object>();
            o["orbital"] = lab; o["electrons"] = occ[k]; summary.Add(o);
        }
        res = new ChemParseResult();
        res.original = s; res.isChemistry = true; res.kind = "crystal_field"; res.visual = pv;
        res.latex = latex.ToString(); res.display = "$" + res.latex + "$";
        res.extra["levels"] = summary;
        res.grammar = valid ? 1.0 : 0.68;
        res.context = valid ? 0.95 : 0.70;
        if (!valid) AddIssue(res.issues, "crystal_field_capacity", "晶体场轨道电子数超过容量（t2g ≤ 6，eg ≤ 4），请核对 d 电子总数", "warn", 0, s.Length, "");
        res.score = WeightedScore(pv, res.grammar, res.context);
        res.needsConfirm = !valid || res.score < 0.85;
        return true;
    }

    static bool TryElectronConfig(string s, double pv, out ChemParseResult res)
    {
        res = null;
        string c = Regex.Replace(s, "\\s+", "").Replace("{", "").Replace("}", "").Replace("^", "");
        if (c.Length < 3 || !char.IsDigit(c[0])) return false;
        if (!Regex.IsMatch(c, "^[1-7][spdf][0-9]+(?:[1-7][spdf][0-9]+)*$")) return false;
        // tokenize with disambiguation of compact digits: 1s22s22p6 / 3d84s2 / 3d10
        List<int> shells = new List<int>(); List<char> orbs = new List<char>(); List<int> occ = new List<int>();
        int i = 0; bool ok = true;
        while (i < c.Length)
        {
            if (i + 2 >= c.Length) { ok = false; break; }
            int shell = c[i] - '0'; char orb = c[i + 1];
            if (shell < 1 || shell > 7 || "spdf".IndexOf(orb) < 0) { ok = false; break; }
            int cap = orb == 's' ? 2 : orb == 'p' ? 6 : orb == 'd' ? 10 : 14;
            int j = i + 2; string run = "";
            while (j < c.Length && char.IsDigit(c[j]) && run.Length < 2) { run += c[j]; j++; }
            if (run.Length == 0) { ok = false; break; }
            // choose longest prefix whose value <= cap and leaves a valid next token (or end)
            int chosenLen = -1, chosenVal = 0;
            for (int len = run.Length; len >= 1; len--)
            {
                int val = int.Parse(run.Substring(0, len), CultureInfo.InvariantCulture);
                if (val <= 0 || val > cap) continue;
                int next = i + 2 + len;
                if (next == c.Length) { chosenLen = len; chosenVal = val; break; }
                if (next + 1 < c.Length && c[next] >= '1' && c[next] <= '7' && "spdf".IndexOf(c[next + 1]) >= 0) { chosenLen = len; chosenVal = val; break; }
            }
            if (chosenLen < 0) { ok = false; break; }
            shells.Add(shell); orbs.Add(orb); occ.Add(chosenVal);
            i = i + 2 + chosenLen;
        }
        if (!ok || shells.Count == 0) return false;
        bool valid = true;
        HashSet<string> seen = new HashSet<string>(); int prevShell = 0;
        for (int k = 0; k < shells.Count; k++)
        {
            string key = shells[k] + "" + orbs[k];
            if (!seen.Add(key)) valid = false;
            if (shells[k] < prevShell) valid = false;
            prevShell = shells[k];
        }
        res = new ChemParseResult();
        res.original = s; res.isChemistry = true; res.kind = "electron_config"; res.visual = pv;
        StringBuilder ltx = new StringBuilder();
        List<object> arr = new List<object>();
        for (int k = 0; k < shells.Count; k++)
        {
            if (ltx.Length > 0) ltx.Append("\\,");
            ltx.Append(shells[k]).Append(orbs[k]).Append("^{").Append(occ[k]).Append('}');
            Dictionary<string, object> t = new Dictionary<string, object>();
            t["shell"] = shells[k]; t["orbital"] = orbs[k].ToString(); t["electrons"] = occ[k]; arr.Add(t);
        }
        res.latex = ltx.ToString(); res.display = "$" + res.latex + "$";
        res.extra["terms"] = arr;
        if (!valid) AddIssue(res.issues, "config_order", "电子排布顺序或重复轨道异常，请核对", "warn", 0, s.Length, "");
        res.grammar = valid ? 1.0 : 0.7; res.context = valid ? 0.95 : 0.72;
        res.score = WeightedScore(pv, res.grammar, res.context);
        res.needsConfirm = !valid || res.score < 0.85;
        return true;
    }

    // ------------------------------------------------------------------ equations
    static string FindTopLevelArrow(string s, out int pos)
    {
        pos = -1;
        int depthP = 0, depthB = 0;
        string[] arrows = new string[] { "<=>", "<->", "\\rightarrow", "\\to", "->", "→", "⇌", "=" };
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '(') depthP++; else if (c == ')') depthP--;
            else if (c == '[') depthB++; else if (c == ']') depthB--;
            if (depthP != 0 || depthB != 0) continue;
            foreach (string a in arrows)
            {
                if (i + a.Length <= s.Length && string.CompareOrdinal(s, i, a, 0, a.Length) == 0)
                {
                    pos = i; return a;
                }
            }
        }
        return null;
    }

    // split top-level on '+' / '-' / '+' separators; returns operator list in ops.
    static List<string> SplitTopLevelTerms(string s, out int dropLeadingChargeIdx)
    {
        // Kept for potential future use; actual splitting is done in SplitSide.
        dropLeadingChargeIdx = -1;
        return new List<string>();
    }

    static List<string> SplitSide(string s, out List<string> ops, out bool badParen)
    {
        List<string> terms = new List<string>(); ops = new List<string>();
        badParen = false;
        StringBuilder cur = new StringBuilder();
        int depthP = 0, depthB = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '(') depthP++; else if (c == ')') depthP--;
            else if (c == '[') depthB++; else if (c == ']') depthB--;
            bool top = depthP == 0 && depthB == 0;
            bool isOp = false;
            if (top && (c == '+' || c == '-'))
            {
                char prev = i > 0 ? s[i - 1] : ' ';
                char next = i + 1 < s.Length ? s[i + 1] : ' ';
                char nextNs = ' '; int j = i + 1; while (j < s.Length && s[j] == ' ') { j++; if (j < s.Length) { nextNs = s[j]; break; } }
                bool prevSpace = char.IsWhiteSpace(prev) || i == 0;
                bool nextSpace = char.IsWhiteSpace(next) || i == s.Length - 1;
                // '-' directly attached before a term with whitespace before it: e.g. "Zn - 2e-" is a separator.
                // '+' directly attached to a preceding formula with next whitespace/end is a charge: "Zn2+ + ..."
                if (c == '+')
                {
                    if (prevSpace) isOp = true;
                    else if (!nextSpace && (IsUpper(next) || IsDigit(next) || next == '(' || next == '[')) isOp = true;
                    else isOp = false; // charge
                }
                else
                {
                    // minus: charge only when directly attached and next is whitespace/end and not formula start; "OH-", "e-"
                    if (prevSpace) isOp = true;
                    else if (!nextSpace && (IsDigit(next) || IsUpper(next) || next == '(' || next == '[')) isOp = true;
                    else isOp = false; // charge
                }
            }
            if (isOp)
            {
                string t = cur.ToString().Trim(); if (t.Length > 0) { terms.Add(t); ops.Add(c.ToString()); }
                cur.Length = 0;
            }
            else cur.Append(c);
        }
        if (cur.ToString().Trim().Length > 0) terms.Add(cur.ToString().Trim());
        if (depthP != 0 || depthB != 0) badParen = true;
        return terms;
    }

    static EquationParse ParseEquation(string s)
    {
        EquationParse ep = new EquationParse();
        int arrowPos;
        string arrow = FindTopLevelArrow(s, out arrowPos);
        bool isEq = arrow != null;
        if (isEq)
        {
            ep.isEquation = true; ep.arrow = arrow;
            string leftS = s.Substring(0, arrowPos), rightS = s.Substring(arrowPos + arrow.Length);
            // handle arrow with conditions [..] / {..} immediately following (e.g. <=>[高温][催化剂])
            rightS = Regex.Replace(rightS, "^\\s*(?:\\[[^\\]]*\\]|\\{[^}]*\\})+", " ");
            bool badL, badR; List<string> opsL, opsR;
            List<string> lt = SplitSide(leftS, out opsL, out badL);
            List<string> rt = SplitSide(rightS, out opsR, out badR);
            if (lt.Count == 0 || rt.Count == 0) return null;
            if (badL || badR) AddIssue(ep.issues, "paren_unbalanced", "方程式中括号未配对（( ) 或 [ ]）", "error", 0, s.Length, "");
            ep.leftOps = opsL ?? new List<string>(); ep.rightOps = opsR ?? new List<string>();
            foreach (string t in lt) { TermParse tp = ParseTerm(t); ep.left.Add(tp); }
            foreach (string t in rt) { TermParse tp = ParseTerm(t); ep.right.Add(tp); }
            ep.balanced = CheckBalance(ep);
            if (!ep.balanced) AddIssue(ep.issues, "equation_unbalanced", "反应前后元素或电荷不守恒（可能是错误选项或 OCR 误识别，系统不会自动改写原式）", "warn", 0, s.Length, "");
            return ep;
        }
        List<string> ops;
        bool bad;
        List<string> only = SplitSide(s, out ops, out bad);
        if (only.Count == 0) return null;
        if (bad) AddIssue(ep.issues, "paren_unbalanced", "括号未配对（( ) 或 [ ]）", "error", 0, s.Length, "");
        // Multiple terms without an arrow (e.g. "NaOH + HCl"): format as a mixture, not an equation.
        foreach (string t in only) ep.left.Add(ParseTerm(t));
        ep.leftOps = ops ?? new List<string>();
        ep.isEquation = false;
        ep.balanced = true;
        return ep;
    }

    static bool CheckBalance(EquationParse ep)
    {
        if (ep.left.Any(t => t.fatal) || ep.right.Any(t => t.fatal)) return false;
        Dictionary<string, int> lc = new Dictionary<string, int>(), rc = new Dictionary<string, int>();
        int lq = 0, rq = 0;
        for (int i = 0; i < ep.left.Count; i++)
        {
            TermParse t = ep.left[i]; int sign = (i > 0 && i - 1 < ep.leftOps.Count && ep.leftOps[i - 1] == "-") ? -1 : 1;
            foreach (KeyValuePair<string, int> kv in t.counts) { int v; lc.TryGetValue(kv.Key, out v); lc[kv.Key] = v + sign * kv.Value * t.coeff; }
            lq += sign * t.charge * t.coeff;
        }
        for (int i = 0; i < ep.right.Count; i++)
        {
            TermParse t = ep.right[i]; int sign = (i > 0 && i - 1 < ep.rightOps.Count && ep.rightOps[i - 1] == "-") ? -1 : 1;
            foreach (KeyValuePair<string, int> kv in t.counts) { int v; rc.TryGetValue(kv.Key, out v); rc[kv.Key] = v + sign * kv.Value * t.coeff; }
            rq += sign * t.charge * t.coeff;
        }
        if (lq != rq) return false;
        HashSet<string> keys = new HashSet<string>(lc.Keys); foreach (string k in rc.Keys) keys.Add(k);
        foreach (string k in keys)
        {
            int a, b; lc.TryGetValue(k, out a); rc.TryGetValue(k, out b);
            if (a != b) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ term parser
    static TermParse ParseTerm(string original)
    {
        TermParse t = new TermParse();
        t.original = original;
        string x = original.Trim();
        // leading coefficient
        Match cm = Regex.Match(x, "^(\\d+)(?=[A-Za-z\\[\\(])");
        if (cm.Success)
        {
            t.coeff = int.Parse(cm.Groups[1].Value, CultureInfo.InvariantCulture);
            if (t.coeff <= 0) t.coeff = 1;
            x = x.Substring(cm.Length).Trim();
        }
        // electron terms: e-, e^-, 2e- (coefficient already stripped)
        if (Regex.IsMatch(x, "^(?:e|e\\^\\{|e\\^)[-−]\\}?$"))
        {
            t.isElectron = true; t.normalized = (t.coeff > 1 ? t.coeff.ToString(CultureInfo.InvariantCulture) : "") + "e^-";
            t.latexInner = t.normalized; t.charge = -1; t.hasCharge = true;
            t.counts.Clear(); t.normRaw = original;
            return t;
        }
        // phases
        Match pm = Regex.Match(x, "\\((aq|g|l|s)\\)$");
        if (pm.Success) { t.phase = pm.Groups[1].Value; x = x.Substring(0, pm.Index).Trim(); }
        // charge in LaTeX form ^{4-} / ^2+ / ^+
        int chargeSign = 0, chargeMag = 0; bool hasCharge = false;
        Match lm = Regex.Match(x, "\\^\\{?(\\d*)([+-])\\}?$");
        if (lm.Success)
        {
            chargeMag = lm.Groups[1].Value.Length == 0 ? 1 : int.Parse(lm.Groups[1].Value, CultureInfo.InvariantCulture);
            chargeSign = lm.Groups[2].Value == "+" ? 1 : -1;
            hasCharge = true;
            x = x.Substring(0, lm.Index).Trim();
        }
        else
        {
            Match tm = Regex.Match(x, "(\\d*)([+-])$");
            if (tm.Success)
            {
                string digits = tm.Groups[1].Value;
                chargeSign = tm.Groups[2].Value == "+" ? 1 : -1;
                // tm.Index is the start of the digits (the regex anchors the sign at end).
                // Disambiguate "Fe2+" / "[Fe(CN)6]4-" (digits = charge) from "NH4+" / "MnO4-" (digits = subscript, charge ±1).
                string beforeDigits = tm.Index > 0 ? x.Substring(0, tm.Index) : "";
                bool bracketCharge = digits.Length > 0 && (beforeDigits.EndsWith("]") || (beforeDigits.EndsWith(")") && beforeDigits.StartsWith("[")));
                bool simpleIon = Regex.IsMatch(x, "^[A-Z][a-z]?\\d*[+-]$");
                if (digits.Length > 0 && (simpleIon || bracketCharge))
                {
                    chargeMag = int.Parse(digits, CultureInfo.InvariantCulture);
                    x = x.Substring(0, tm.Index).Trim();
                }
                else
                {
                    // 多元素分子式：末位数字为电荷，其余保留为 body 下标；单数字则 body 全留、电荷 ±1
                    if (digits.Length >= 2)
                    {
                        chargeMag = int.Parse(digits[digits.Length - 1].ToString(), CultureInfo.InvariantCulture);
                        string keep = digits.Substring(0, digits.Length - 1);
                        x = x.Substring(0, tm.Index) + keep;
                    }
                    else
                    {
                        chargeMag = 1;
                        x = x.Substring(0, tm.Index + digits.Length).Trim();
                    }
                }
                hasCharge = true;
            }
        }
        t.hasCharge = hasCharge; t.charge = hasCharge ? chargeSign * chargeMag : 0;
        if (hasCharge && chargeMag > 8) AddIssue(t.issues, "charge_invalid", "离子电荷数量异常（" + chargeMag + "），请核对", "warn", 0, original.Length, "");
        t.normRaw = x;
        if (x.Length == 0) { t.fatal = true; AddIssue(t.issues, "empty_term", "存在空白的反应项", "error", 0, original.Length, ""); return t; }

        // recursive descent body -> normalized text + counts
        StringBuilder norm = new StringBuilder();
        int pos = 0;
        bool fatal = false;
        ParseBody(x, ref pos, norm, t, 0, false, ref fatal);
        if (pos < x.Length) { t.issues.Add(MakeIssue("invalid_char", "无法解析的字符：" + x.Substring(pos), "error", pos, x.Length - pos, "")); fatal = true; }
        t.fatal = fatal;
        // bracket / parenthesis balance check at term level (ParseBody may catch too)
        int dp = 0, db = 0;
        foreach (char c in x) { if (c == '(') dp++; else if (c == ')') dp--; else if (c == '[') db++; else if (c == ']') db--; if (dp < 0 || db < 0) break; }
        if (dp != 0) AddIssue(t.issues, "paren_unbalanced", "圆括号 ( ) 未配对", "error", 0, original.Length, "");
        if (db != 0) AddIssue(t.issues, "bracket_unbalanced", "方括号 [ ] 未配对", "error", 0, original.Length, "");
        // Build normalized formula text (charge outside)
        string body = norm.ToString();
        t.normRaw = body;
        string full = body;
        if (hasCharge)
        {
            string mag = chargeMag == 1 ? "" : chargeMag.ToString(CultureInfo.InvariantCulture);
            string sign = chargeSign > 0 ? "+" : "-";
            full = body + "^{" + mag + sign + "}";
        }
        if (!string.IsNullOrEmpty(t.phase)) full += "(" + t.phase + ")";
        t.normalized = (t.coeff > 1 ? t.coeff.ToString(CultureInfo.InvariantCulture) : "") + full;
        t.latexInner = (t.coeff > 1 ? t.coeff.ToString(CultureInfo.InvariantCulture) : "") + full;
        if (t.counts.Count == 0 && !fatal)
        {
            AddIssue(t.issues, "invalid_formula", "未识别到有效元素符号：" + original, "error", 0, original.Length, "");
            t.fatal = true;
        }
        return t;
    }

    static ChemIssue MakeIssue(string code, string msg, string sev, int start, int len, string suggestion)
    {
        ChemIssue i = new ChemIssue(); i.code = code; i.message = msg; i.severity = sev; i.start = start; i.length = len; i.suggestion = suggestion ?? "";
        return i;
    }

    static void AddCount(TermParse t, string el, int n)
    {
        int cur; t.counts.TryGetValue(el, out cur); t.counts[el] = cur + n;
    }

    // Parse body chars. Writes normalized formula text where groups are fully expanded with subscripts only when >1.
    static void ParseBody(string x, ref int pos, StringBuilder norm, TermParse t, int depth, bool insideBracket, ref bool fatal)
    {
        if (depth > 8) { fatal = true; AddIssue(t.issues, "depth_limit", "括号嵌套过深", "error", 0, x.Length, ""); return; }
        while (pos < x.Length)
        {
            char c = x[pos];
            if (c == ')')
            {
                if (!insideBracket && depth > 0) return; // handled by caller
                AddIssue(t.issues, "paren_unbalanced", "多余的右括号 ')'", "error", pos, 1, "");
                fatal = true; pos++; continue;
            }
            if (c == ']')
            {
                if (insideBracket) return;
                AddIssue(t.issues, "bracket_unbalanced", "多余的右方括号 ']'", "error", pos, 1, "");
                fatal = true; pos++; continue;
            }
            if (c == '(')
            {
                int st = pos; pos++;
                int save = norm.Length;
                Dictionary<string, int> before = new Dictionary<string, int>(t.counts);
                int innerStart = pos; StringBuilder inner = new StringBuilder();
                ParseBody(x, ref pos, inner, t, depth + 1, false, ref fatal);
                if (pos >= x.Length || x[pos] != ')')
                {
                    AddIssue(t.issues, "paren_unbalanced", "圆括号 '(' 未闭合", "error", st, 1, "");
                    fatal = true;
                }
                else pos++; // consume ')'
                string sub = ReadCount(x, ref pos, t, st);
                norm.Append('(').Append(inner.ToString()).Append(')');
                if (sub != "1" && sub.Length > 0) norm.Append(sub);
                // counts: ParseBody already added inner atoms once; multiply remainder (sub-1) for each element in group
                int mult = sub.Length == 0 ? 1 : int.Parse(sub, CultureInfo.InvariantCulture);
                if (mult > 1)
                {
                    // compute group deltas and add (mult-1) extra
                    foreach (string el in new List<string>(t.counts.Keys))
                    {
                        int had; before.TryGetValue(el, out had);
                        int delta = t.counts[el] - had;
                        if (delta > 0) t.counts[el] += delta * (mult - 1);
                    }
                }
                continue;
            }
            if (c == '[')
            {
                int st = pos; pos++;
                StringBuilder inner = new StringBuilder();
                Dictionary<string, int> before = new Dictionary<string, int>(t.counts);
                ParseBody(x, ref pos, inner, t, depth + 1, true, ref fatal);
                if (pos >= x.Length || x[pos] != ']')
                {
                    AddIssue(t.issues, "bracket_unbalanced", "方括号 '[' 未闭合", "error", st, 1, "");
                    fatal = true;
                }
                else pos++;
                string sub = ReadCount(x, ref pos, t, st);
                norm.Append('[').Append(inner.ToString()).Append(']');
                int mult = sub.Length == 0 ? 1 : int.Parse(sub, CultureInfo.InvariantCulture);
                if (sub != "1" && sub.Length > 0) norm.Append(sub);
                if (mult > 1)
                {
                    foreach (string el in new List<string>(t.counts.Keys))
                    {
                        int had; before.TryGetValue(el, out had);
                        int delta = t.counts[el] - had;
                        if (delta > 0) t.counts[el] += delta * (mult - 1);
                    }
                }
                continue;
            }
            if (c == '·' || c == '*' || c == '.')
            {
                // hydrate dot e.g. CuSO4·5H2O: copy dot + following coefficient + continue parsing next formula
                norm.Append('·');
                pos++;
                int ds = pos; while (pos < x.Length && IsDigit(x[pos])) pos++;
                if (pos > ds) norm.Append(x.Substring(ds, pos - ds));
                continue;
            }
            if (IsUpper(c))
            {
                int st = pos; string sym = c.ToString(); pos++;
                if (pos < x.Length && IsLower(x[pos]))
                {
                    string two = sym + x[pos];
                    if (ChemFormat.IsElement(two)) { sym = two; pos++; }
                    else
                    {
                        // uppercase+lowercase unknown: could be OCR 'l'→'I'? e.g. "CI"? handled elsewhere. Flag invalid lowercase element.
                        AddIssue(t.issues, "invalid_element", "元素符号不合法：「" + two + "」", "error", st, 2, "");
                        fatal = true;
                        // consume to avoid infinite loop
                        pos++;
                    }
                }
                else if (!ChemFormat.IsElement(sym))
                {
                    AddIssue(t.issues, "invalid_element", "元素符号不合法：「" + sym + "」", "error", st, 1, "");
                    fatal = true;
                }
                // Confusion checks inside raw uppercase stream. Detect "CI" where I was parsed as a separate element.
                if (sym == "C" && pos < x.Length && x[pos] == 'I' && (pos + 1 >= x.Length || !IsLower(x[pos + 1])))
                {
                    // CI sequence: C + I is technically valid (carbon + iodine) but overwhelmingly likely Cl in OCR of chemistry.
                    AddIssue(t.issues, "cl_confusion", "「CI」疑似 OCR 将氯元素「Cl」误识别为 C+I，标记待确认而非自动改写", "warn", st, 2, "Cl");
                    // Continue normal parse: will process I next iteration; candidate builder will replace CI->Cl.
                }
                // C0 / H20 / S02 style zero confusion in counts handled in ReadCount.
                int st2 = pos;
                string sub = ReadCount(x, ref pos, t, st);
                if (sym == "C" && sub == "1")
                {
                    // "C1" is almost always OCR of chlorine "Cl" (lower-case l read as digit 1).
                    AddIssue(t.issues, "cl_confusion", "「C1」疑似 OCR 将氯元素「Cl」误识别为 C+1，标记待确认而非自动改写", "warn", st, 2, "Cl");
                }
                if (sub == "1" && sym != "C") norm.Append(sym);
                else if (sub.Length == 0) norm.Append(sym);
                else norm.Append(sym).Append(sub);
                AddCount(t, sym, sub.Length == 0 ? 1 : int.Parse(sub, CultureInfo.InvariantCulture));
                // CO(...) inside bracket ambiguity (e.g. [CO(NH3)6] likely [Co(NH3)6])
                if (sym == "C" && sub.Length == 0 && pos < x.Length && x[pos] == 'O' && pos + 1 < x.Length && x[pos + 1] == '(' && insideBracket)
                {
                    AddIssue(t.issues, "co_case_ambiguity", "配合物中的「CO(」可能把钴「Co」误识别为一氧化碳 C+O，保留原文并提供候选", "warn", st, 2, "Co");
                }
                continue;
            }
            if (IsDigit(c))
            {
                // A stray digit (not consumed as subscript, e.g. leading 0 or bad placement)
                int st = pos; string run = "";
                while (pos < x.Length && IsDigit(x[pos])) { run += x[pos]; pos++; }
                if (run.StartsWith("0"))
                {
                    AddIssue(t.issues, "o_zero_confusion", "数字「0」紧跟在元素后，疑似字母「O」误识别，标记待确认", "warn", st, run.Length, "O" + (run.Length > 1 ? run.Substring(1) : ""));
                    fatal = true;
                }
                else
                {
                    AddIssue(t.issues, "digit_misplaced", "数字位置异常：「" + run + "」前没有元素或括号", "error", st, run.Length, "");
                    fatal = true;
                }
                norm.Append(run);
                continue;
            }
            if (c == ' ' || c == '\t') { pos++; continue; }
            if (c == '_' || c == '^')
            {
                // raw LaTeX-ish leftover without braces
                pos++;
                continue;
            }
            AddIssue(t.issues, "invalid_char", "无法解析的字符：「" + c + "」", "error", pos, 1, "");
            fatal = true; pos++;
        }
    }

    static string ReadCount(string x, ref int pos, TermParse t, int anchor)
    {
        int start = pos;
        while (pos < x.Length && IsDigit(x[pos])) pos++;
        if (pos == start) return "";
        string run = x.Substring(start, pos - start);
        if (run.StartsWith("0"))
        {
            // e.g. C02 / C0 -> zero likely is O
            string repl = "O" + (run.Length > 1 ? run.Substring(1) : "");
            AddIssue(t.issues, "o_zero_confusion", "「" + run + "」中的 0 疑似字母 O 误识别（如 C0→CO 或 C02→CO2），标记待确认", "warn", start, run.Length, repl);
            // Preserve literal text (do not silently repair); candidate generation offers CO / CO2.
            return run;
        }
        // two-digit count ending with 0 (H20, Mg20, C60): possible O/0 confusion, flag for confirmation only.
        if (run.Length == 2 && run[1] == '0' && run[0] >= '2' && run[0] <= '9')
        {
            AddIssue(t.issues, "o_zero_confusion", "下标「" + run + "」末尾的 0 疑似字母 O 误识别（如 H20→H2O），标记待确认", "warn", start, run.Length, run.Substring(0, run.Length - 1) + "O");
            return run;
        }
        return run;
    }

    static string BuildEquationLatex(EquationParse ep)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("\\ce{");
        for (int i = 0; i < ep.left.Count; i++)
        {
            if (i > 0) sb.Append(i - 1 < ep.leftOps.Count && ep.leftOps[i - 1] == "-" ? " - " : " + ");
            sb.Append(ep.left[i].latexInner);
        }
        if (ep.isEquation)
        {
            string arrow = ep.arrow == "=" || ep.arrow == "⇌" || ep.arrow == "<=>" || ep.arrow == "<->" ? " <=> " : " -> ";
            sb.Append(arrow);
            for (int i = 0; i < ep.right.Count; i++)
            {
                if (i > 0) sb.Append(i - 1 < ep.rightOps.Count && ep.rightOps[i - 1] == "-" ? " - " : " + ");
                sb.Append(ep.right[i].latexInner);
            }
        }
        else
        {
            for (int i = 0; i < ep.right.Count; i++)
            {
                if (ep.left.Count > 0 || i > 0) sb.Append(" + ");
                sb.Append(ep.right[i].latexInner);
            }
        }
        sb.Append('}');
        return sb.ToString();
    }

    // ------------------------------------------------------------------ text scanning
    static readonly Regex TokenRx = new Regex("[A-Za-z0-9\\[\\]\\(\\)\\{\\}\\^\\+\\-·_=<>→⇌πΠ\\\\]+", RegexOptions.Compiled);

    static bool LooksLikeChemToken(string tok)
    {
        if (tok.Length < 2) return false;
        if (tok.Contains("\\ce") || tok.Contains("\\Pi") || tok.Contains("\\pi")) return true;
        bool hasUpper = false, hasDigit = false, hasBracket = false, hasArrow = false;
        foreach (char c in tok)
        {
            if (IsUpper(c)) hasUpper = true;
            else if (IsDigit(c)) hasDigit = true;
            else if (c == '[' || c == '(') hasBracket = true;
            else if (c == '>' || c == '=' || c == '→' || c == '⇌') hasArrow = true;
        }
        if (hasUpper && (hasDigit || hasBracket || hasArrow)) return true;
        if (Regex.IsMatch(tok, "^[A-Z]{2}$")) return true;   // CO / NO / CI 等双大写字母候选
        if (Regex.IsMatch(tok, "^[A-Z][0-9]$")) return true;  // C1 / O2 等
        if (tok.StartsWith("π") || tok.StartsWith("Π")) return true;
        // lowercase special forms: sp3 / dsp2 / d2sp3 / t2g6eg2 / 1s22s22p6
        if (Regex.IsMatch(tok, "^(?:d[0-3]?|s[0-3]?|p[0-5]?)+$") && tok.Length >= 2) return true;
        if (Regex.IsMatch(tok, "^(?:t2g|t1g|eg|a1g)[0-9]")) return true;
        if (Regex.IsMatch(tok, "^[1-7][spdf][0-9]")) return true;
        return false;
    }

    /// <summary>Scans OCR text for chemical segments; never modifies the input text.</summary>
    public static Dictionary<string, object> AnalyzeText(string text, double visualHint)
    {
        List<object> segs = new List<object>();
        double minScore = 1.0, maxScore = 0; bool anyReview = false, anyChem = false;
        string src = text ?? "";
        string[] lines = src.Replace("\r", "").Split('\n');
        HashSet<string> seen = new HashSet<string>();
        int lineNo = 0;
        foreach (string rawLine in lines)
        {
            lineNo++;
            string line = rawLine.Trim();
            if (line.Length == 0) continue;
            // Whole line first if it's short and ASCII-ish (formula / equation typed directly)
            bool hasCjk = Regex.IsMatch(line, "[\\u4e00-\\u9fff]");
            List<string> tokens = new List<string>();
            if (!hasCjk && line.Length <= 80 && !line.Contains(";") && !line.Contains("；"))
            {
                ChemParseResult whole = Parse(line, visualHint);
                if (whole.isChemistry) tokens.Add(line);
            }
            if (tokens.Count == 0)
            {
                foreach (Match m in TokenRx.Matches(line))
                {
                    string tok = m.Value.Trim().TrimStart('<', '>', '→', '⇌');
                    if (LooksLikeChemToken(tok)) tokens.Add(tok);
                }
            }
            foreach (string tok in tokens)
            {
                if (tok.Length < 2) continue;
                if (seen.Contains(tok)) continue;
                ChemParseResult pr = Parse(tok, visualHint);
                if (!pr.isChemistry) continue;
                // Plain single-letter+digit fragments like "A4" or "B2" are usually option labels, not chemistry.
                if (Regex.IsMatch(tok, "^[ABCD][0-9]$")) continue;
                // OCR 数字选项（如 A.040C / B.0.50C）切出的片段不是化学式
                if (Regex.IsMatch(tok, "^0[0-9]")) continue;
                if (Regex.IsMatch(tok, "^[0-9]{2,}[A-Z][a-z]?$")) continue;
                if (pr.kind == "formula" && Regex.IsMatch(tok, "^[A-Za-z]{1,2}[0-9]?$") && !Regex.IsMatch(tok, "^(H|O|N|C|S|P|Fe|Cu|Zn|Ni|Co|Cl|CI|C1|Na|Mg|Al|Ag|F|I|Br|K|Ca|Mn|Cr|NH|OH|CH|CO|NO|SO|CN)[0-9]?$")) continue;
                seen.Add(tok); anyChem = true;
                Dictionary<string, object> sr = pr.ToMap();
                sr["line"] = lineNo;
                segs.Add(sr);
                if (pr.needsConfirm) anyReview = true;
                if (pr.score < minScore) minScore = pr.score;
                if (pr.score > maxScore) maxScore = pr.score;
            }
        }
        Dictionary<string, object> sum = new Dictionary<string, object>();
        sum["count"] = segs.Count;
        sum["hasChemistry"] = anyChem;
        sum["needsConfirm"] = anyReview;
        sum["minScore"] = segs.Count > 0 ? Math.Round(minScore, 3) : 0;
        sum["maxScore"] = segs.Count > 0 ? Math.Round(maxScore, 3) : 0;
        Dictionary<string, object> outMap = new Dictionary<string, object>();
        outMap["ok"] = true; outMap["segments"] = segs; outMap["summary"] = sum;
        return outMap;
    }
}