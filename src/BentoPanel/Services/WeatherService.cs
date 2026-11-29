using System.IO;
using System.Net.Http;
using System.Text.Json;
using BentoPanel.Controls;

namespace BentoPanel.Services;

/// <summary>未来某一天的预报。</summary>
public sealed record WeatherDay(DateTime Date, int Code, double Max, double Min, int Pop)
{
    public string Text => WeatherService.Describe(Code);
}

/// <summary>
/// 当前天气 + 今日高低温 + 16 天预报 + 逐小时降水概率。
/// Days 第 0 项就是今天；HourlyPrecip 是从当前小时起往后的逐小时降水概率（%），给详情页的降水柱状图用。
/// </summary>
public sealed record WeatherNow(
    double Temp, double Max, double Min, string Text, string City, DateTime At,
    IReadOnlyList<WeatherDay> Days, IReadOnlyList<int> HourlyPrecip)
{
    public static WeatherNow Sample()
    {
        int[] codes = [0, 2, 3, 61, 80, 2, 0, 95, 0, 2, 61, 0, 3, 0, 2, 0];
        var rnd = new Random(42);
        var days = new List<WeatherDay>(16);
        for (int i = 0; i < 16; i++)
        {
            var date = DateTime.Today.AddDays(i);
            double max = 27 + rnd.NextDouble() * 3;
            double min = 20 + rnd.NextDouble() * 3;
            days.Add(new WeatherDay(date, codes[i], Math.Round(max), Math.Round(min), 20 + rnd.Next(0, 70)));
        }

        return new WeatherNow(22, days[0].Max, days[0].Min, WeatherService.Describe(days[0].Code),
            WeatherCityStore.Current.Name, DateTime.Now, days, [40, 65, 80, 55, 30, 20]);
    }
}

public static class WeatherService
{
    /// <summary>详情页降水柱状图取多少个小时（现在起往后的逐小时降水概率）。</summary>
    public const int PrecipHours = 6;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    public static async Task<WeatherNow?> FetchAsync(CancellationToken ct = default)
    {
        var city = WeatherCityStore.Current;

        try
        {
            string url = "https://api.open-meteo.com/v1/forecast"
                + $"?latitude={city.Lat.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}"
                + $"&longitude={city.Lon.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}"
                + "&current=temperature_2m,weather_code"
                + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max"
                + "&hourly=precipitation_probability"
                + "&forecast_days=16"
                + "&timezone=Asia%2FShanghai";

            using var stream = await Http.GetStreamAsync(url, ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            var current = doc.RootElement.GetProperty("current");
            double temp = current.GetProperty("temperature_2m").GetDouble();
            int code = current.GetProperty("weather_code").GetInt32();

            var daily = doc.RootElement.GetProperty("daily");
            var dTime = daily.GetProperty("time").EnumerateArray()
                .Select(e => DateTime.Parse(e.GetString()!)).ToArray();
            var dCode = daily.GetProperty("weather_code").EnumerateArray()
                .Select(e => e.ValueKind == JsonValueKind.Null ? (int?)null : e.GetInt32()).ToArray();
            var dMax = daily.GetProperty("temperature_2m_max").EnumerateArray()
                .Select(e => e.ValueKind == JsonValueKind.Null ? (double?)null : e.GetDouble()).ToArray();
            var dMin = daily.GetProperty("temperature_2m_min").EnumerateArray()
                .Select(e => e.ValueKind == JsonValueKind.Null ? (double?)null : e.GetDouble()).ToArray();
            var dPop = daily.GetProperty("precipitation_probability_max").EnumerateArray()
                .Select(e => e.ValueKind == JsonValueKind.Null ? 0 : e.GetInt32()).ToArray();

            // Open-Meteo 拉 16 天时末尾 1~2 天的 weather_code/temperature 常是 null，
            // 只保留所有关键字段都完整的天数，遇到 null 就截断。
            int n = Math.Min(dTime.Length, 16);
            for (int i = 0; i < n; i++)
            {
                if (dCode[i] is null || dMax[i] is null || dMin[i] is null)
                {
                    n = i;
                    break;
                }
            }

            var days = new List<WeatherDay>(n);
            for (int i = 0; i < n; i++)
            {
                days.Add(new WeatherDay(dTime[i], dCode[i]!.Value, dMax[i]!.Value, dMin[i]!.Value, dPop[i]));
            }

            var hourly = ReadHourlyPrecip(doc.RootElement);

            double max = days.Count > 0 ? days[0].Max : temp;
            double min = days.Count > 0 ? days[0].Min : temp;
            return new WeatherNow(temp, max, min, Describe(code), city.Name, DateTime.Now, days, hourly);
        }
        catch (Exception ex)
        {
            Log(ex);
            return null;
        }
    }

    /// <summary>
    /// 城市名 → 经纬度。Open-Meteo 的 geocoding，中文、拼音、英文都认，
    /// language=zh 让返回的 name 也是中文（"hangzhou" 也会回"杭州"）。
    /// 断网/超时返回空表，界面自己显示"没找到"。
    /// </summary>
    public static async Task<IReadOnlyList<WeatherCity>> SearchCitiesAsync(string query, CancellationToken ct = default)
    {
        var q = query.Trim();
        if (q.Length == 0)
        {
            return [];
        }

        try
        {
            string url = "https://geocoding-api.open-meteo.com/v1/search"
                + $"?name={Uri.EscapeDataString(q)}&count=8&language=zh&format=json";

            using var stream = await Http.GetStreamAsync(url, ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return ParseCities(doc.RootElement);
        }
        catch (OperationCanceledException)
        {
            return [];
        }
        catch (Exception ex)
        {
            Log(ex);
            return [];
        }
    }

    /// <summary>
    /// 把 geocoding 的 JSON 翻成城市列表。单独拆出来是为了自检能喂固定 JSON，
    /// 不依赖网络也能验证字段映射（name / admin1 / latitude / longitude）。
    /// </summary>
    internal static IReadOnlyList<WeatherCity> ParseCities(JsonElement root)
    {
        if (!root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<WeatherCity>();

        foreach (var item in results.EnumerateArray())
        {
            if (!item.TryGetProperty("name", out var name) || name.GetString() is not { Length: > 0 } cityName)
            {
                continue;
            }

            if (!item.TryGetProperty("latitude", out var lat) || !item.TryGetProperty("longitude", out var lon))
            {
                continue;
            }

            if (lat.ValueKind != JsonValueKind.Number || lon.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            string admin1 = item.TryGetProperty("admin1", out var a) ? a.GetString() ?? string.Empty : string.Empty;

            list.Add(new WeatherCity
            {
                Name = cityName,
                Admin1 = admin1,
                Lat = lat.GetDouble(),
                Lon = lon.GetDouble(),
            });
        }

        return list;
    }

    /// <summary>临时诊断日志：把被吞掉的异常写到 %TEMP%\bentopanel-weather.log。</summary>
    private static void Log(Exception ex)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(Path.GetTempPath(), "bentopanel-weather.log"),
                $"[{DateTime.Now:HH:mm:ss}] {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (IOException)
        {
        }
    }

    /// <summary>从当前小时起往后取 6 个小时的降水概率。hourly 数组从今天 0 点开始，要对齐当前小时。</summary>
    private static IReadOnlyList<int> ReadHourlyPrecip(JsonElement root)
    {
        try
        {
            if (!root.TryGetProperty("hourly", out var hourly))
            {
                return [];
            }

            var times = hourly.GetProperty("time").EnumerateArray()
                .Select(e => DateTime.Parse(e.GetString()!)).ToArray();
            var pop = hourly.GetProperty("precipitation_probability").EnumerateArray()
                .Select(e => e.ValueKind == JsonValueKind.Null ? 0 : e.GetInt32()).ToArray();

            var now = DateTime.Now;
            int start = 0;
            for (int i = 0; i < times.Length; i++)
            {
                if (times[i] >= now.AddMinutes(-30))
                {
                    start = i;
                    break;
                }
            }

            var result = new List<int>(PrecipHours);
            for (int i = start; i < Math.Min(start + PrecipHours, pop.Length); i++)
            {
                result.Add(pop[i]);
            }

            return result;
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>WMO 天气代码 → 中文。</summary>
    public static string Describe(int code) => code switch
    {
        0 => "晴",
        1 => "少云",
        2 => "多云",
        3 => "阴",
        45 or 48 => "雾",
        51 or 53 or 55 => "毛毛雨",
        56 or 57 => "冻雨",
        61 or 63 or 65 => "雨",
        66 or 67 => "冻雨",
        71 or 73 or 75 => "雪",
        77 => "雪粒",
        80 or 81 or 82 => "阵雨",
        85 or 86 => "阵雪",
        95 => "雷阵雨",
        96 or 99 => "雷暴冰雹",
        _ => "—",
    };

    /// <summary>WMO 天气代码 → 图标。</summary>
    public static IconKind IconOf(int code) => code switch
    {
        0 => IconKind.Sun,
        1 or 2 or 3 => IconKind.Cloud,
        45 or 48 => IconKind.Fog,
        51 or 53 or 55 or 56 or 57 or 61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => IconKind.Rain,
        71 or 73 or 75 or 77 or 85 or 86 => IconKind.Snow,
        95 or 96 or 99 => IconKind.Storm,
        _ => IconKind.Cloud,
    };

    /// <summary>该天气代码在详情页要不要播雨/雪动画。</summary>
    public static bool IsPrecipitating(int code) => code switch
    {
        51 or 53 or 55 or 56 or 57 or 61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 or 95 or 96 or 99 => true,
        _ => false,
    };

    public static bool IsSnow(int code) => code is 71 or 73 or 75 or 77 or 85 or 86;
}
