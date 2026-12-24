using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// V11.5：统一 LaTeX 规范化层。规则与前端 web/src/lib/mathtext.js 的 normalizeLatex 保持一致，
/// 覆盖：分式 → \frac（单位/日期门禁）、分段函数 → \begin{cases}、上下标、单位 Å / °、化学式与离子电荷。
/// 只规范化公式 / LaTeX 字符串，不回写 OCR 原文；输入无法识别时原样返回，绝不丢文本。
/// </summary>
static class FormulaNormalizer
{
    static readonly Dictionary<char, string> UniSup = new Dictionary<char, string>
    {
        {'⁰',"0"},{'¹',"1"},{'²',"2"},{'³',"3"},{'⁴',"4"},{'⁵',"5"},{'⁶',"6"},{'⁷',"7"},{'⁸',"8"},{'⁹',"9"},
        {'⁺',"+"},{'⁻',"-"},{'ⁿ',"n"},{'ⁱ',"i"}
    };
    static readonly Dictionary<char, string> UniSub = new Dictionary<char, string>
    {
        {'₀',"0"},{'₁',"1"},{'₂',"2"},{'₃',"3"},{'₄',"4"},{'₅',"5"},{'₆',"6"},{'₇',"7"},{'₈',"8"},{'₉',"9"},
        {'₊',"+"},{'₋',"-"},{'ₐ',"a"},{'ₑ',"e"},{'ₒ',"o"},{'ₓ',"x"},{'ₕ',"h"},{'ₖ',"k"},{'ₗ',"l"},{'ₘ',"m"},
        {'ₙ',"n"},{'ₚ',"p"},{'ₛ',"s"},{'ₜ',"t"}
    };

    // 标准 118 元素符号（大小写严格匹配；No 是元素，NO 不是）
    static readonly HashSet<string> Elements = new HashSet<string>(new string[] {
        "H","He","Li","Be","B","C","N","O","F","Ne","Na","Mg","Al","Si","P","S","Cl","Ar","K","Ca","Sc","Ti","V","Cr","Mn","Fe","Co","Ni","Cu","Zn","Ga","Ge","As","Se","Br","Kr",
        "Rb","Sr","Y","Zr","Nb","Mo","Tc","Ru","Rh","Pd","Ag","Cd","In","Sn","Sb","Te","I","Xe","Cs","Ba","La","Ce","Pr","Nd","Pm","Sm","Eu","Gd","Tb","Dy","Ho","Er","Tm","Yb","Lu",
        "Hf","Ta","W","Re","Os","Ir","Pt","Au","Hg","Tl","Pb","Bi","Po","At","Rn","Fr","Ra","Ac","Th","Pa","U","Np","Pu","Am","Cm","Bk","Cf","Es","Fm","Md","No","Lr","Rf","Db","Sg","Bh","Hs","Mt","Ds","Rg","Cn","Nh","Fl","Mc","Lv","Ts","Og"
    });

    // 常见单位缩写词元（两侧都命中即判定单位斜杠，不转分式；大小写敏感）
    static readonly HashSet<string> UnitTokens = new HashSet<string>(new string[] {
        "mol","mmol","kmol","g","kg","mg","μg","t","L","mL","μL","m","cm","mm","μm","km","s","ms","min","h",
        "N","kN","Pa","kPa","MPa","J","kJ","kWh","cal","W","kW","V","kV","A","mA","Ω","Hz","MHz","ppm","ppb","K",
        "C","S","T","F","Bq","Gy","Sv","lx","cd","rad","eV","keV","MeV","rpm","dB","M","mM"
    });

    static string ConvertUniScripts(string s, Dictionary<char, string> map, string wrap)
    {
        StringBuilder sb = new StringBuilder();
        int i = 0;
        while (i < s.Length)
        {
            string v;
            if (map.TryGetValue(s[i], out v))
            {
                StringBuilder run = new StringBuilder();
                while (i < s.Length && map.TryGetValue(s[i], out v)) { run.Append(v); i++; }
                sb.Append(wrap).Append('{').Append(run).Append('}');
            }
            else { sb.Append(s[i]); i++; }
        }
        return sb.ToString();
    }

    static bool IsSimpleIon(string el, string prev)
    {
        if (!Elements.Contains(el)) return false;
        return prev == "" || Regex.IsMatch(prev, @"[ +\-(\[\]\\]");
    }

    // 保护 \ce{...} / \pu{...} / \text{...} / \mathrm{...} 等包裹内部，避免分式/化学式规则误改
    static string ProtectSpans(string s, List<string> spans, char marker)
    {
        string[] cmds = { "\\ce{", "\\pu{", "\\text{", "\\mathrm{", "\\mathbf{", "\\textbf{", "\\mathit{", "\\operatorname{", "\\unit{", "\\si{" };
        int guard = 0;
        while (guard++ < 64)
        {
            int best = -1, bestLen = 0;
            foreach (string c in cmds)
            {
                int idx = s.IndexOf(c, StringComparison.Ordinal);
                if (idx >= 0 && (best < 0 || idx < best)) { best = idx; bestLen = c.Length; }
            }
            if (best < 0) break;
            int close = best + bestLen;
            int depth = 1, j = close;
            while (j < s.Length && depth > 0)
            {
                if (s[j] == '\\') { j += 2; continue; } // 转义 \{ \} 不计入配对
                if (s[j] == '{') depth++;
                else if (s[j] == '}') depth--;
                j++;
            }
            spans.Add(s.Substring(best, j - best));
            string m = marker.ToString();
            s = s.Substring(0, best) + m + (spans.Count - 1) + m + s.Substring(j);
        }
        return s;
    }

    static string RestoreSpans(string s, List<string> spans, char marker)
    {
        string m = marker.ToString();
        for (int i = 0; i < spans.Count; i++)
            s = s.Replace(m + i + m, spans[i]);
        return s;
    }

    static string StripOuterPair(string x)
    {
        if (x.Length >= 2 && x[0] == '(' && x[x.Length - 1] == ')') return x.Substring(1, x.Length - 2);
        if (x.Length >= 2 && x[0] == '[' && x[x.Length - 1] == ']') return x.Substring(1, x.Length - 2);
        return x;
    }

    static string NormalizeFractions(string s)
    {
        // 三段日期（YYYY/MM/DD、YY/MM/DD、MM/DD/YY，允许前后任意非数字/非斜杠上下文）整段掩码保护，
        // a/b 规则不得从日期内部截取（避免 "日期 2024/06/15" 被打成 2024/0\frac{6}{15}）
        List<string> masked = new List<string>();
        Regex dateRe = new Regex(@"(?<![\d/])\d{1,4}/\d{1,2}/\d{1,2}(?![\d/])");
        string maskedS = dateRe.Replace(s, delegate(Match m)
        {
            masked.Add(m.Value);
            return "\u0002" + (masked.Count - 1) + "\u0002";
        });

        // 单位斜杠表达式掩码抽出（mol/L、g/L、m/s、km/h、N/m、J/(mol·K)…），不参与分式判定
        List<string> tokens = new List<string>(UnitTokens);
        tokens.Sort((a, b) => b.Length.CompareTo(a.Length));
        string alt = string.Join("|", tokens.ToArray());
        string unitGroup = @"\([^()]*\)|\[[^\[\]]*\]|" + alt;
        Regex unitRe = new Regex("(" + alt + ")\\s*/\\s*(" + unitGroup + ")(?![A-Za-z0-9])");
        maskedS = unitRe.Replace(maskedS, delegate(Match m)
        {
            masked.Add(m.Value);
            return "\u0002" + (masked.Count - 1) + "\u0002";
        });

        // 数字段禁止前导 0，避免把日期 2024/06 误当分式
        string num = @"(?:(?!0\d)\d{1,3}(?:\.\d+)?|[A-Za-zπθλμνρσφωΔΩ]|\([^/{}]+\)|\[[^/{}]+\])";
        Regex re = new Regex("(" + num + ")\\s*/\\s*(" + num + ")(?![A-Za-z0-9])");
        string outp = re.Replace(maskedS, delegate(Match m)
        {
            string A = m.Groups[1].Value.Trim(), B = m.Groups[2].Value.Trim();
            if (A == "" || B == "" || A == "0" || B == "0") return m.Value; // 退化 / 除零不转
            return "\\frac{" + StripOuterPair(A) + "}{" + StripOuterPair(B) + "}";
        });
        outp = Regex.Replace(outp, "\u0002(\\d+)\u0002", delegate(Match m)
        {
            return masked[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)];
        });
        return outp;
    }

    static string NormalizeUnitsAndChem(string s)
    {
        // 0.4 Å / 0.4A → 0.4\,\text{Å}
        s = Regex.Replace(s, @"(\d(?:\.\d+)?)\s*Å", "$1\\,\\text{Å}");
        // 裸 A：仅小数/非整数数值按埃 Å（如 0.4 A）；整数 A 视为安培单位，不转（10 A 保留）
        s = Regex.Replace(s, @"(\d+\.\d+)\s+A(?![A-Za-z])", "$1\\,\\text{Å}");
        // 温度：25°C / 37℃ → ^{\circ}\mathrm{C}；90° → ^{\circ}
        s = Regex.Replace(s, @"(\d(?:\.\d+)?)\s*°C", "$1\\,^{\\circ}\\mathrm{C}");
        s = Regex.Replace(s, @"(\d(?:\.\d+)?)\s*℃", "$1\\,^{\\circ}\\mathrm{C}");
        s = Regex.Replace(s, @"(\d(?:\.\d+)?)\s*°", "$1\\,^{\\circ}");

        // 尾随数字 + 电荷：单元素离子数字归电荷；多元素分子式 ≥2 位时末位为电荷、其余为下标，单数字全为下标、电荷 ±1
        s = Regex.Replace(s, @"([A-Z][a-z]?)(\d+)([+-])(?=\s|$|\\)", delegate(Match m)
        {
            string el = m.Groups[1].Value, digits = m.Groups[2].Value, sign = m.Groups[3].Value;
            string prev = m.Index > 0 ? s[m.Index - 1].ToString() : "";
            string sub, sup;
            if (IsSimpleIon(el, prev)) { sub = ""; sup = digits + sign; }
            else if (digits.Length >= 2) { sub = digits.Substring(0, digits.Length - 1); sup = digits[digits.Length - 1] + sign; }
            else { sub = digits; sup = sign; }
            return el + (sub.Length > 0 ? "_{" + sub + "}" : "") + "^{" + sup + "}";
        });

        // 无数字裸电荷：单元素离子（Cl-、OH-、Na+）与多元素词尾（CH3COO-）补 ±1 上标
        s = Regex.Replace(s, @"([A-Z][a-z]?)([+-])(?=\s|$|\\)", delegate(Match m)
        {
            string el = m.Groups[1].Value, sign = m.Groups[2].Value;
            string body = "", tail = el;
            if (!Elements.Contains(el) && el.Length == 2 && Elements.Contains(el[1].ToString()))
            {
                body = el[0].ToString(); tail = el[1].ToString();
            }
            string prev = m.Index > 0 ? s[m.Index - 1].ToString() : "";
            if (Regex.IsMatch(prev, @"[A-Za-z0-9]") || IsSimpleIon(tail, prev)) return body + tail + "^{" + sign + "}";
            return m.Value;
        });

        // 配合物括号收尾电荷：[Fe(CN)6]3- → ]^{3-}
        s = Regex.Replace(s, @"\](\d*)([+-])(?=\s|$|\\)", delegate(Match m)
        {
            return "]^{" + m.Groups[1].Value + m.Groups[2].Value + "}";
        });

        // 剩余元素后数字转下标
        s = Regex.Replace(s, @"([A-Z][a-z]?)(\d+)(?![+-])(?=[A-Za-z\[\]()]|$|\s)", "$1_{$2}");
        // 括号后的计量数转下标：(NH3)4 → (NH3)_{4}
        s = Regex.Replace(s, @"\)(\d+)(?=[A-Za-z\[\]()]|$|\s)", ")_{$1}");
        return s;
    }

    static string NormalizeCases(string s)
    {
        // guard 与规整正则同口径，兼容 \begin {cases} 带空格变体
        if (!Regex.IsMatch(s, @"\\begin\s*\{cases\}")) return s;
        s = Regex.Replace(s, @"\\begin\s*\{cases\}", "\\begin{cases}");
        s = Regex.Replace(s, @"\\end\s*\{cases\}", "\\end{cases}");
        s = Regex.Replace(s, @"\\{2,}", " \\\\ ");
        return s;
    }

    public static string Normalize(string latex)
    {
        string raw = (latex ?? "").Trim();
        if (raw.Length == 0) return "";
        if (raw.IndexOf('\\') < 0 && !Regex.IsMatch(raw, @"[0-9/°ÅA+-⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻₀₁₂₃₄₅₆₇₈₉]")) return raw;
        List<string> spans = new List<string>();
        char marker = '\u0001';
        string t = ProtectSpans(raw, spans, marker);
        t = ConvertUniScripts(t, UniSup, "^");
        t = ConvertUniScripts(t, UniSub, "_");
        t = NormalizeFractions(t);
        t = NormalizeUnitsAndChem(t);
        t = NormalizeCases(t);
        t = Regex.Replace(t, @"\s{2,}", " ").Trim();
        return RestoreSpans(t, spans, marker);
    }
}
