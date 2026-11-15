using System.Net.Http;
using System.Text.Json;

namespace BentoPanel.Services;

/// <summary>1 单位外币 == Cny 元。</summary>
public sealed record FxRate(string Code, double Cny);

public sealed record FxSnapshot(IReadOnlyList<FxRate> Fx, DateTime At)
{
    /// <summary>离屏自检与断网兜底用，保证每次截图一致。</summary>
    public static FxSnapshot Sample() => new(
        [
            new("USD", 7.1234), new("EUR", 7.7482), new("JPY", 0.0461), new("HKD", 0.9148),
            new("GBP", 9.1426), new("AUD", 4.6933), new("CAD", 5.2017), new("SGD", 5.3428),
            new("KRW", 0.00518), new("THB", 0.2043),
        ],
        DateTime.Now);
}

/// <summary>
/// 汇率源：open.er-api.com 以 USD 为基准，折算成「1 外币 = 多少人民币」。
/// 只做汇率，不含任何加密货币行情。
/// </summary>
public sealed class FxService
{
    public static readonly string[] FxCodes = ["USD", "EUR", "JPY", "HKD", "GBP", "AUD", "CAD", "SGD", "KRW", "THB"];

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(8),
    };

    public FxSnapshot? Last { get; private set; }

    public async Task<FxSnapshot?> FetchAsync(CancellationToken ct = default)
    {
        IReadOnlyList<FxRate>? fx = await FetchRatesAsync(ct);

        // 断网时保留上一次的值，只更新时间戳不更新数字
        fx ??= Last?.Fx;

        if (fx is null)
        {
            return Last;
        }

        Last = new FxSnapshot(fx, DateTime.Now);
        return Last;
    }

    private static async Task<List<FxRate>?> FetchRatesAsync(CancellationToken ct)
    {
        try
        {
            using var stream = await Http.GetStreamAsync("https://open.er-api.com/v6/latest/USD", ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            if (!doc.RootElement.TryGetProperty("rates", out var rates))
            {
                return null;
            }

            if (!rates.TryGetProperty("CNY", out var cnyEl))
            {
                return null;
            }

            double cnyPerUsd = cnyEl.GetDouble();

            var list = new List<FxRate>();
            foreach (var code in FxCodes)
            {
                if (rates.TryGetProperty(code, out var el) && el.GetDouble() > 0)
                {
                    list.Add(new FxRate(code, cnyPerUsd / el.GetDouble()));
                }
            }

            return list.Count == FxCodes.Length ? list : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
