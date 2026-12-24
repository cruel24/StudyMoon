// ============================================================================
// StudyMoon V11.8.0「鲸鱼娘」· PetWhaleWeather.cs
// 移植上游 _get_weather（wttr.in）：同步请求 j1 天气 JSON，解析 current_condition。
// 全局命名空间，C# 7.0，net48 BCL；不使用 System.Text.Json / 外部 NuGet。
// Fetch 捕获所有异常，永不抛给调用方。
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

/// <summary>鲸鱼娘天气助手：拉取 wttr.in 实时天气并格式化为中文台词。</summary>
public static class PetWhaleWeather
{
    private const string DefaultCity = "哈尔滨";
    private const int TimeoutMs = 8000;
    private const string UserAgent = "Mozilla/5.0";

    static PetWhaleWeather()
    {
        // 仅启用 TLS 1.2（3072），禁用已过时的 TLS 1.0/1.1；与 AiBridge/EngineClient 保持一致。
        try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
    }

    // 英文天气描述 → 中文（OrdinalIgnoreCase 匹配）；未知描述保留英文。
    private static readonly Dictionary<string, string> DescMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Sunny", "晴" },
            { "Clear", "晴" },
            { "Partly cloudy", "多云" },
            { "Cloudy", "阴" },
            { "Overcast", "阴" },
            { "Light rain", "小雨" },
            { "Moderate rain", "中雨" },
            { "Heavy rain", "大雨" },
            { "Light snow", "小雪" },
            { "Moderate snow", "中雪" },
            { "Heavy snow", "大雪" },
            { "Mist", "雾" },
            { "Fog", "雾" },
            { "Freezing fog", "冻雾" },
            { "Haze", "霾" },
            { "Smoky haze", "烟霾" },
            { "Thunderstorm", "雷阵雨" },
            { "Patchy rain possible", "小阵雨" },
            { "Patchy rain nearby", "小阵雨" },
            { "Light drizzle", "毛毛雨" },
            { "Light freezing rain", "冻雨" },
            { "Light rain shower", "阵雨" },
            { "Moderate or heavy rain shower", "强阵雨" },
            { "Patchy sleet possible", "雨夹雪" },
            { "Light sleet", "小雨夹雪" },
            { "Blowing snow", "风雪" },
            { "Blizzard", "暴风雪" },
            { "Patchy snow nearby", "零星小雪" },
        };

    /// <summary>
    /// 同步请求 wttr.in j1 接口（由调用方放后台线程）。成功返回中文天气台词；
    /// 任意失败均返回 "天气获取失败"，不抛异常。城市为空默认 "哈尔滨"。
    /// </summary>
    public static string Fetch(string city)
    {
        try
        {
            string name = string.IsNullOrEmpty(city) ? DefaultCity : city.Trim();
            if (name.Length == 0) name = DefaultCity;

            string url = "https://wttr.in/" + Uri.EscapeDataString(name) + "?format=j1";
            string body = GetBody(url);
            if (string.IsNullOrEmpty(body)) return "天气获取失败";

            string tempC;
            string desc;
            if (!TryParseJ1(body, out tempC, out desc)) return "天气获取失败";

            return Format(name, tempC, desc);
        }
        catch
        {
            return "天气获取失败";
        }
    }

    /// <summary>
    /// 纯函数：英文描述映射中文，拼接 "{city}今天{tempC}°，天气{desc}"。
    /// 未知描述保留英文；城市为空默认 "哈尔滨"。
    /// </summary>
    public static string Format(string city, string tempC, string rawWeatherDesc)
    {
        string name = string.IsNullOrEmpty(city) ? DefaultCity : city.Trim();
        if (name.Length == 0) name = DefaultCity;

        string t = tempC == null ? "" : tempC.Trim();
        string raw = rawWeatherDesc == null ? "" : rawWeatherDesc.Trim();

        string desc;
        string mapped;
        if (raw.Length == 0) desc = "";
        else desc = DescMap.TryGetValue(raw, out mapped) ? mapped : raw;

        return name + "今天" + t + "°，天气" + desc;
    }

    // ---------------- 内部实现 ----------------

    private static string GetBody(string url)
    {
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = "GET";
        req.Timeout = TimeoutMs;
        req.ReadWriteTimeout = TimeoutMs;
        req.UserAgent = UserAgent;
        req.Accept = "application/json";

        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
        using (Stream stream = resp.GetResponseStream())
        {
            if (stream == null) return "";
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                char[] buf = new char[8192];
                StringBuilder sb = new StringBuilder();
                int n;
                while ((n = reader.Read(buf, 0, buf.Length)) > 0)
                {
                    if (sb.Length + n > 4 * 1024 * 1024) throw new InvalidDataException("天气返回内容过大");
                    sb.Append(buf, 0, n);
                }
                return sb.ToString();
            }
        }
    }

    private static bool TryParseJ1(string body, out string tempC, out string desc)
    {
        tempC = "";
        desc = "";

        Dictionary<string, object> root = MiniJson.Obj(MiniJson.TryParse(body));
        if (root == null) return false;

        List<object> conditions = root["current_condition"] as List<object>;
        if (conditions == null || conditions.Count == 0) return false;

        Dictionary<string, object> cur = MiniJson.Obj(conditions[0]);
        if (cur == null) return false;

        tempC = MiniJson.Str(cur, "temp_C", "");

        List<object> descs = cur["weatherDesc"] as List<object>;
        if (descs != null && descs.Count > 0)
        {
            Dictionary<string, object> d0 = MiniJson.Obj(descs[0]);
            if (d0 != null) desc = MiniJson.Str(d0, "value", "");
        }

        return tempC.Length > 0 || desc.Length > 0;
    }
}
