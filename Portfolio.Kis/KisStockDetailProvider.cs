using Portfolio.Core;

namespace Portfolio.Kis;

// KIS에서 종목 정보를 받아온다 (F-15). 미국 거래소 종목이면 해외주식 시세로 조회한다 (F-17).
// 앱키가 없으면 호출하지 않고 null을 돌려준다.
public sealed class KisStockDetailProvider(KisClient client) : IStockDetailProvider
{
    public Task<StockDetail?> GetAsync(string symbolCode, string? market = null, CancellationToken ct = default)
    {
        if (!client.IsConfigured) return Task.FromResult<StockDetail?>(null);
        return UsMarkets.IsUs(market)
            ? client.GetUsStockDetailAsync(market!, symbolCode, ct)
            : client.GetStockDetailAsync(symbolCode, ct);
    }
}
