using BentoPanel.Services;

namespace BentoPanel;

/// <summary>
/// 网络数据的后台泵：行情 60 秒、天气 10 分钟拉一次，结果放静态字段。
/// 卡片每秒只读缓存，不直接发请求；断网就保留上一次的值并标灰。
/// </summary>
internal static class Feeds
{
    private static readonly MarketService Market = new();
    private static readonly CancellationTokenSource Stop = new();

    public static MarketSnapshot? Snapshot { get; private set; }

    public static WeatherNow? Weather { get; private set; }

    public static DateTime MarketAt { get; private set; }

    public static DateTime WeatherAt { get; private set; }

    public static bool MarketFailed { get; private set; }

    public static bool WeatherFailed { get; private set; }

    public static void Start()
    {
        if (Snapshot is not null)
        {
            return;
        }

        _ = LoopMarketAsync();
        _ = LoopWeatherAsync();
    }

    /// <summary>自检/离屏截图用：直接塞一份固定数据，保证每次截出来一样。</summary>
    public static void SeedSample()
    {
        Snapshot = MarketSnapshot.Sample();
        Weather = WeatherNow.Sample();
        MarketAt = DateTime.Now;
        WeatherAt = DateTime.Now;
        MarketFailed = false;
        WeatherFailed = false;
    }

    private static async Task LoopMarketAsync()
    {
        while (!Stop.IsCancellationRequested)
        {
            try
            {
                var result = await Market.FetchAsync(Stop.Token);
                if (result is not null)
                {
                    Snapshot = result;
                    MarketAt = DateTime.Now;
                    MarketFailed = false;
                }
                else
                {
                    MarketFailed = true;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                MarketFailed = true;
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(60), Stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static async Task LoopWeatherAsync()
    {
        while (!Stop.IsCancellationRequested)
        {
            try
            {
                var result = await WeatherService.FetchAsync(Stop.Token);
                if (result is not null)
                {
                    Weather = result;
                    WeatherAt = DateTime.Now;
                    WeatherFailed = false;
                }
                else
                {
                    WeatherFailed = true;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                WeatherFailed = true;
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(10), Stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
