using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Portfolio.Core;

namespace Portfolio.Data;

// SymbolMaster 갱신 (설계서 5.4-5: 주 1회)
public sealed class SymbolMasterRepository(IDbContextFactory<PortfolioDbContext> dbFactory)
{
    public const string UpdatedAtKey = "SymbolMaster.UpdatedAt";
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromDays(7);

    public static bool IsRefreshDue(DateTimeOffset? updatedAt, DateTimeOffset now) =>
        updatedAt is null || now - updatedAt.Value >= RefreshInterval;

    // 종목명 일부 또는 종목코드 앞부분으로 검색한다 (설계서 5.4-1). 코드가 정확히 맞는 종목, 이름이 검색어로 시작하는 종목 순.
    // includeUs: 미국 종목(F-17)도 찾는다. 미국 종목은 영문 이름(APPLE)과 티커(AAPL)로도 찾는다.
    // 보유 종목 입력에서는 미국 종목을 아직 담을 수 없으므로 빼고 찾는다.
    public async Task<IReadOnlyList<SymbolInfo>> SearchAsync(
        string? query, int limit = 8, CancellationToken ct = default, bool includeUs = false)
    {
        query = (query ?? "").Trim();
        if (query.Length == 0) return [];

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        string upper = query.ToUpperInvariant();
        // LIKE는 영문 대소문자를 구분하지 않는다 (kodex → KODEX). 검색어의 %, _는 문자 그대로 찾는다.
        string like = "%" + query.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        var us = UsMarkets.All.ToList();
        var matches = await db.SymbolMasters.AsNoTracking()
            .Where(s => includeUs || !us.Contains(s.Market))
            .Where(s => EF.Functions.Like(s.SymbolName, like, "\\") || s.SymbolCode.StartsWith(upper)
                        || (s.EnglishName != null && EF.Functions.Like(s.EnglishName, like, "\\")))
            .OrderBy(s => s.SymbolCode)   // 개수를 제한하기 전에 순서를 정해 결과가 매번 같게 한다
            .Take(400)
            .ToListAsync(ct);

        bool StartsWith(SymbolMaster s) =>
            s.SymbolName.StartsWith(query, StringComparison.OrdinalIgnoreCase)
            || (s.EnglishName?.StartsWith(query, StringComparison.OrdinalIgnoreCase) ?? false);

        return matches
            .OrderBy(s => s.SymbolCode == upper ? 0 : 1)
            .ThenBy(s => StartsWith(s) ? 0 : 1)
            .ThenBy(s => s.SymbolName.Length)
            .ThenBy(s => s.SymbolName, StringComparer.Ordinal)
            .Take(limit)
            .Select(s => new SymbolInfo(s.SymbolCode, s.SymbolName, s.Market, s.EnglishName))
            .ToList();
    }

    // 미국 종목 목록을 한 번도 받지 않았는지 (F-17 추가 전에 받은 목록이면 주 1회를 기다리지 않고 바로 받는다)
    public async Task<bool> HasUsSymbolsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var us = UsMarkets.All.ToList();
        return await db.SymbolMasters.AnyAsync(s => us.Contains(s.Market), ct);
    }

    // 종목코드로 한 종목을 찾는다 (종목 정보 화면의 이름 표시용, F-15)
    public async Task<SymbolInfo?> FindAsync(string symbolCode, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var s = await db.SymbolMasters.AsNoTracking().SingleOrDefaultAsync(x => x.SymbolCode == symbolCode, ct);
        return s is null ? null : new SymbolInfo(s.SymbolCode, s.SymbolName, s.Market, s.EnglishName);
    }

    public async Task<DateTimeOffset?> GetUpdatedAtAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await db.AppSettings.AsNoTracking().SingleOrDefaultAsync(s => s.Key == UpdatedAtKey, ct);
        return row is not null && DateTimeOffset.TryParse(row.Value, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var at) ? at : null;
    }

    // 받은 시장(KOSPI/KOSDAQ, 미국 NAS/NYS/AMS)의 행만 통째로 바꾼다. 다른 시장 값(예: 시드 SEED)은 건드리지 않는다.
    public async Task ReplaceAsync(IReadOnlyCollection<SymbolInfo> symbols, DateTimeOffset now, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var markets = symbols.Select(s => s.Market).Distinct().ToList();
        await db.SymbolMasters.Where(s => markets.Contains(s.Market)).ExecuteDeleteAsync(ct);

        // 같은 코드가 두 시장에 있으면 먼저 나온 것을 쓴다
        db.SymbolMasters.AddRange(symbols.DistinctBy(s => s.SymbolCode).Select(s => new SymbolMaster
        {
            SymbolCode = s.SymbolCode,
            SymbolName = s.SymbolName,
            Market = s.Market,
            EnglishName = s.EnglishName,
        }));

        var setting = await db.AppSettings.SingleOrDefaultAsync(s => s.Key == UpdatedAtKey, ct);
        if (setting is null)
        {
            setting = new AppSetting { Key = UpdatedAtKey };
            db.AppSettings.Add(setting);
        }
        setting.Value = now.ToString("O", CultureInfo.InvariantCulture);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
