using BentoPanel.State;

namespace BentoPanel.Services;

/// <summary>
/// 天气卡片看的那个城市。存 state.json 的 weatherCity，老存档没有就回落到深圳福田。
/// Admin1 是省/州（"浙江"），只用来在搜索结果里区分同名地点，卡片上不显示。
/// </summary>
public sealed class WeatherCity
{
    public string Name { get; set; } = "深圳";

    public string Admin1 { get; set; } = "广东";

    public double Lat { get; set; } = 22.541;

    public double Lon { get; set; } = 114.055;

    /// <summary>搜索结果的第二行：浙江 · 中国。算出来的，不写进存档。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Sub => string.IsNullOrWhiteSpace(Admin1) ? "中国" : $"{Admin1} · 中国";

    public bool SameAs(WeatherCity other) =>
        Name == other.Name && Math.Abs(Lat - other.Lat) < 0.001 && Math.Abs(Lon - other.Lon) < 0.001;
}

/// <summary>
/// 当前城市 + 8 个常用城市。换城市走 <see cref="Apply"/>：改内存、写存档，然后由调用方刷新天气。
/// 只做"记住选的是哪儿"，不发请求 —— 网络的事留给 WeatherService/Feeds。
/// </summary>
public static class WeatherCityStore
{
    /// <summary>没选过城市时的默认：深圳福田。</summary>
    public static WeatherCity Default { get; } = new();

    /// <summary>
    /// 点一下就换的 8 个城市。东北/西北各留一个，覆盖大多数人；
    /// 不在表里的一律靠搜索，不往这儿堆。
    /// </summary>
    public static IReadOnlyList<WeatherCity> Common { get; } =
    [
        new() { Name = "北京", Admin1 = "北京", Lat = 39.9042, Lon = 116.4074 },
        new() { Name = "上海", Admin1 = "上海", Lat = 31.2304, Lon = 121.4737 },
        new() { Name = "广州", Admin1 = "广东", Lat = 23.1291, Lon = 113.2644 },
        new() { Name = "深圳", Admin1 = "广东", Lat = 22.541, Lon = 114.055 },
        new() { Name = "杭州", Admin1 = "浙江", Lat = 30.29365, Lon = 120.16142 },
        new() { Name = "成都", Admin1 = "四川", Lat = 30.5728, Lon = 104.0668 },
        new() { Name = "武汉", Admin1 = "湖北", Lat = 30.5928, Lon = 114.3055 },
        new() { Name = "西安", Admin1 = "陕西", Lat = 34.3416, Lon = 108.9398 },
    ];

    private static WeatherCity? _current;

    public static WeatherCity Current => _current ??= Default;

    /// <summary>启动时把存档里的城市装进来。没存过就保持默认。</summary>
    public static void Initialize(AppState state)
    {
        if (state.WeatherCity is { } saved && saved.Lat is > -90 and < 90 && saved.Lon is > -180 and < 180)
        {
            _current = saved;
        }
    }

    /// <summary>选中一个城市：换内存 + 落盘。天气刷新由调用方接着做（见 Feeds.RefreshWeatherAsync）。</summary>
    public static void Apply(WeatherCity city, bool persist = true)
    {
        _current = city;

        if (!persist)
        {
            return;
        }

        if (Store.Current is { } state)
        {
            state.WeatherCity = city;
            Store.SaveCurrent();
        }
    }

    /// <summary>自检用：只改内存，不落盘。</summary>
    internal static void UseForTest(WeatherCity city) => _current = city;

    /// <summary>自检用：恢复默认，别把测试城市漏到后面。</summary>
    internal static void ResetForTest() => _current = null;
}
