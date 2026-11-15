using System.Net.Http;
using System.Text.Json;

namespace BentoPanel.Services;

public sealed record Quote(string Code, double Price, double ChangePct);

/// <summary>1 单位外币 == Cny 元。</summary>
public sealed record FxRate(string Code, double Cny);

public sealed record MarketSnapshot(IReadOnlyList<Quote> Crypto, IReadOnlyList<FxRate> Fx, DateTime At)
{
    /// <summary>离屏自检与断网兜底用，保证每次截图一致。</summary>
    public static MarketSnapshot Sample() => new(
        [
            new("BTC", 97432.15, 1.24),
            new("ETH", 3418.62, 0.87),
            new("BNB", 702.35, -0.42),
            new("SOL", 198.74, 2.61),
        ],
        [
            new("USD", 7.1234), new("EUR", 7.7482), new("JPY", 0.0461), new("HKD", 0.9148),
            new("GBP", 9.1426), new("AUD", 4.6933), new("CAD", 5.2017), new("SGD", 5.3428),
            new("KRW", 0.00518), new("THB", 0.2043),
        ],
        DateTime.Now);
}

public sealed class MarketService
{
    public static readonly string[] CryptoCodes = ["BTC", "ETH", "BNB", "SOL"];
    public static readonly string[] FxCodes = ["USD", "EUR", "JPY", "HKD", "GBP", "AUD", "CAD", "SGD", "KRW", "THB"];

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(8),
    };

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public MarketSnapshot? Last { get; private set; }

    public async Task<MarketSnapshot?> FetchAsync(CancellationToken ct = default)
    {
        var cryptoTask = FetchCryptoAsync(ct);
        var fxTask = FetchFxAsync(ct);

        try
        {
            await Task.WhenAll(cryptoTask, fxTask);
        }
        catch (Exception)
        {
            // 任一失败就看各自的兜底
        }

        IReadOnlyList<Quote>? crypto = cryptoTask.IsCompletedSuccessfully ? cryptoTask.Result : null;
        IReadOnlyList<FxRate>? fx = fxTask.IsCompletedSuccessfully ? fxTask.Result : null;

        // 断网时保留上一次的值，只更新时间戳不更新数字
        crypto ??= Last?.Crypto;
        fx ??= Last?.Fx;

        if (crypto is null || fx is null)
        {
            return Last;
        }

        Last = new MarketSnapshot(crypto, fx, DateTime.Now);
        return Last;
    }

    private static async Task<List<Quote>?> FetchCryptoAsync(CancellationToken ct)
    {
        try
        {
            var symbols = Uri.EscapeDataString("[\"" + string.Join("\",\"", CryptoCodes.Select(c => c + "USDT")) + "\"]");
            using var resp = await Http.GetAsync($"https://api.binance.com/api/v3/ticker/24hr?symbols={symbols}", ct);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            var list = new List<Quote>();
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var symbol = el.GetProperty("symbol").GetString() ?? string.Empty;
                var code = symbol.Replace("USDT", string.Empty);
                if (double.TryParse(el.GetProperty("lastPrice").GetString(), out var price) &&
                    double.TryParse(el.GetProperty("priceChangePercent").GetString(), out var chg))
                {
                    list.Add(new Quote(code, price, chg));
                }
            }

            var ordered = CryptoCodes
                .Select(c => list.FirstOrDefault(q => q.Code == c))
                .Where(q => q is not null)
                .Select(q => q!)
                .ToList();

            return ordered.Count == CryptoCodes.Length ? ordered : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static async Task<List<FxRate>?> FetchFxAsync(CancellationToken ct)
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
