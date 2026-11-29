using BentoPanel.Services;

namespace BentoPanel;

/// <summary>
/// 网络数据的后台泵：汇率 60 秒、天气 10 分钟拉一次，结果放静态字段。
/// 卡片每秒只读缓存，不直接发请求；断网就保留上一次的值并标灰。
/// </summary>
internal static class Feeds
{
    private static readonly FxService Service = new();
    private static readonly CancellationTokenSource Stop = new();

    public static FxSnapshot? Fx { get; private set; }

    public static WeatherNow? Weather { get; private set; }

    public static DateTime FxAt { get; private set; }

    public static DateTime WeatherAt { get; private set; }

    public static bool FxFailed { get; private set; }

    public static bool WeatherFailed { get; private set; }

    /// <summary>
    /// 正在为刚选中的城市拉数据。卡片据此把旧温度压暗、写"正在获取"，
    /// 而不是先清空再等 —— 清空会闪一下空白横杠。
    /// </summary>
    public static bool WeatherSwitching { get; private set; }

    /// <summary>换城市后立刻拉一次，别等下一个 10 分钟周期。</summary>
    public static async Task RefreshWeatherAsync()
    {
        WeatherSwitching = true;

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
            // 关窗退出，保持原样
        }
        catch (Exception)
        {
            WeatherFailed = true;
        }
        finally
        {
            WeatherSwitching = false;
        }
    }

    public static void Start()
    {
        if (Fx is not null)
        {
            return;
        }

        _ = LoopFxAsync();
        _ = LoopWeatherAsync();
    }

    /// <summary>自检/离屏截图用：直接塞一份固定数据，保证每次截出来一样。</summary>
    public static void SeedSample()
    {
        Fx = FxSnapshot.Sample();
        Weather = WeatherNow.Sample();
        FxAt = DateTime.Now;
        WeatherAt = DateTime.Now;
        FxFailed = false;
        WeatherFailed = false;
    }

    private static async Task LoopFxAsync()
    {
        while (!Stop.IsCancellationRequested)
        {
            try
            {
                var result = await Service.FetchAsync(Stop.Token);
                if (result is not null)
                {
                    Fx = result;
                    FxAt = DateTime.Now;
                    FxFailed = false;
                }
                else
                {
                    FxFailed = true;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                FxFailed = true;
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
