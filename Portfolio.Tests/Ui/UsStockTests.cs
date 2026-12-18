using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Portfolio.Core;
using Portfolio.Data;
using Portfolio.Kis;
using Portfolio.Web.Components.Pages;
using Portfolio.Web.Components.Shared;
using Portfolio.Web.Services;

namespace Portfolio.Tests.Ui;

// 미국 종목 검색과 종목 정보 (설계서 F-17)
public class UsSymbolMasterTests
{
    static UsSymbolMasterTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    // 실제 목록 파일(2026-12-18)의 줄 형식: cp949, 탭으로 나뉜 24칸
    private static string Line(string exchange, string exchangeName, string ticker, string korean, string english, string type) =>
        string.Join('\t', ["US", "22", exchange, exchangeName, ticker, exchange + ticker, korean, english, type, "USD", "4", "", "326.5700",
            "1", "1", "930", "1600", "N", "", "730", "0", "0", "    ", "   "]);

    [Fact]
    public void 미국_종목_목록_파일을_읽는다()
    {
        string text = string.Join("\r\n",
            Line("NAS", "나스닥", "AAPL", "애플", "APPLE INC", "2"),
            Line("AMS", "아멕스", "SCHD", "SCHWAB US DIVIDEND EQUITY", "SCHWAB STRATEGIC TR US DIVIDEND EQUITY ETF", "3"),
            Line("NYS", "뉴욕", "BRK/B", "버크셔 해서웨이 B", "BERKSHIRE HATHAWAY INC", "2"),
            Line("NAS", "나스닥", "WARR", "신주인수권", "SOME WARRANT", "4"),   // 주식(2)·ETF(3)가 아니면 뺀다
            "잘못된 줄");

        var symbols = SymbolMasterParser.ParseUs(Encoding.GetEncoding(949).GetBytes(text));

        Assert.Equal(
            [new SymbolInfo("AAPL", "애플", "NAS", "APPLE INC"),
             new SymbolInfo("SCHD", "SCHWAB US DIVIDEND EQUITY", "AMS", "SCHWAB STRATEGIC TR US DIVIDEND EQUITY ETF"),
             new SymbolInfo("BRK/B", "버크셔 해서웨이 B", "NYS", "BERKSHIRE HATHAWAY INC")],
            symbols);
        Assert.All(symbols, s => Assert.True(s.IsUs));
    }

    [Fact]
    public void 종목_목록은_국내_두_곳과_미국_거래소_세_곳에서_받는다()
    {
        Assert.Equal(["KOSPI", "KOSDAQ", "NAS", "NYS", "AMS"], KisSymbolMasterClient.Sources.Select(s => s.Market));
        Assert.All(KisSymbolMasterClient.Sources, s => Assert.Equal("new.real.download.dws.co.kr", s.Url.Host));
    }

    private static async Task<SymbolMasterRepository> RepositoryAsync(TestDb db)
    {
        var repo = new SymbolMasterRepository(db);
        await repo.ReplaceAsync(
        [
            new SymbolInfo("005930", "삼성전자", "KOSPI"),
            new SymbolInfo("AAPL", "애플", "NAS", "APPLE INC"),
            new SymbolInfo("APLE", "애플 호스피탈리티 REIT", "NYS", "APPLE HOSPITALITY REIT INC"),
            new SymbolInfo("SCHD", "SCHWAB US DIVIDEND EQUITY", "AMS", "SCHWAB STRATEGIC TR US DIVIDEND EQUITY ETF"),
        ], DateTimeOffset.UtcNow);
        return repo;
    }

    [Fact]
    public async Task 미국_종목은_한글_이름_영문_이름_티커로_찾는다()
    {
        using var db = new TestDb();
        var repo = await RepositoryAsync(db);

        Assert.Equal(["AAPL", "APLE"], (await repo.SearchAsync("애플", includeUs: true)).Select(s => s.SymbolCode));
        Assert.Equal(["AAPL", "APLE"], (await repo.SearchAsync("apple", includeUs: true)).Select(s => s.SymbolCode));
        Assert.Equal("AAPL", (await repo.SearchAsync("aapl", includeUs: true))[0].SymbolCode);   // 티커가 정확히 맞으면 먼저
        Assert.Equal(["SCHD"], (await repo.SearchAsync("dividend equity", includeUs: true)).Select(s => s.SymbolCode));
        Assert.Equal("APPLE INC", (await repo.FindAsync("AAPL"))!.EnglishName);
    }

    [Fact]
    public async Task 보유_종목_입력에서는_미국_종목을_찾지_않는다()
    {
        using var db = new TestDb();
        var repo = await RepositoryAsync(db);

        Assert.Empty(await repo.SearchAsync("애플"));
        Assert.Equal(["005930"], (await repo.SearchAsync("삼성")).Select(s => s.SymbolCode));
    }

    [Fact]
    public async Task 미국_종목_목록이_없으면_알_수_있다()
    {
        using var db = new TestDb();
        var repo = new SymbolMasterRepository(db);
        await repo.ReplaceAsync([new SymbolInfo("005930", "삼성전자", "KOSPI")], DateTimeOffset.UtcNow);
        Assert.False(await repo.HasUsSymbolsAsync());   // 갱신 서비스가 7일을 기다리지 않고 바로 받는다

        await repo.ReplaceAsync([new SymbolInfo("AAPL", "애플", "NAS", "APPLE INC")], DateTimeOffset.UtcNow);
        Assert.True(await repo.HasUsSymbolsAsync());
        Assert.NotNull(await repo.FindAsync("005930"));   // 다른 시장은 그대로
    }
}

public class UsStockDetailTests
{
    // 실제 응답(2026-12-18, 애플)에서 쓰는 항목만 남긴 것
    private const string Json = """
        {"output":{"rsym":"DNASAAPL","zdiv":"4","curr":"USD","open":"326.0500","high":"329.9000","low":"324.9600","last":"328.7300","base":"326.5700",
        "h52p":"360.8300","h52d":"20261113","l52p":"242.5750","l52d":"20260120","perx":"36.63","pbrx":"42.62","epsx":"8.97",
        "tomv":"4777170106000","t_xprc":"439512","t_rate":"1337.00","e_icod":"컴퓨터전자장비/기기","tvol":"47219566"},
        "rt_cd":"0","msg_cd":"MCA00000","msg1":"정상처리 되었습니다."}
        """;

    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.FromHours(9));

    [Fact]
    public void 미국_종목_정보_응답을_읽는다()
    {
        using var doc = JsonDocument.Parse(Json);

        var d = KisResponseParser.ParseUsStockDetail(doc.RootElement, "AAPL", "나스닥", Now)!;

        Assert.Equal(("USD", 328.73m, 326.57m), (d.Currency, d.Price, d.PrevClose));
        Assert.Equal(2.16m, d.Change);                                    // 현재가 − 전일 종가
        Assert.Equal(Math.Round(2.16m / 326.57m, 6), Math.Round(d.ChangeRate, 6));
        Assert.Equal((326.05m, 329.90m, 324.96m, 47_219_566L), (d.Open, d.High, d.Low, d.Volume));
        Assert.Equal((0m, 0m), (d.UpperLimit, d.LowerLimit));             // 미국에는 상·하한가가 없다
        Assert.Equal(4_777_170_106_000m, d.MarketCap);
        Assert.Equal((36.63m, 42.62m, 8.97m), (d.Per, d.Pbr, d.Eps));
        Assert.Equal((360.83m, new DateOnly(2026, 11, 13), 242.575m, new DateOnly(2026, 1, 20)),
            (d.Week52High, d.Week52HighDate, d.Week52Low, d.Week52LowDate));
        Assert.Equal((439_512m, 1_337m), (d.KrwPrice, d.FxRate));
        Assert.Equal(("나스닥", "컴퓨터전자장비/기기"), (d.Market, d.Sector));
        Assert.True(d.IsUsd);
    }

    [Fact]
    public void 현재가가_없으면_종목_정보로_쓰지_않는다()
    {
        using var doc = JsonDocument.Parse("""{"rt_cd":"0","output":{"last":"","base":""}}""");

        Assert.Null(KisResponseParser.ParseUsStockDetail(doc.RootElement, "ZZZZ", "나스닥", Now));
    }

    [Theory]
    [InlineData("NAS", "AAPL")]
    [InlineData("NYS", "BRK/B")]   // 빗금이 들어간 티커
    public async Task 미국_종목은_해외주식_현재가_상세_주소로_조회한다(string exchange, string ticker)
    {
        var handler = new FakeKisHandler { OnApi = _ => FakeKisHandler.Json(HttpStatusCode.OK, Json) };
        var (_, client) = KisTestFactory.Create(handler, new InMemoryTokenStore(), new ManualClock(Now));

        var detail = await new KisStockDetailProvider(client).GetAsync(ticker, exchange);

        Assert.Equal(328.73m, detail!.Price);
        var call = Assert.Single(handler.ApiRequests);
        var q = HttpUtility.ParseQueryString(call.Query);
        Assert.Equal((KisClient.UsPriceDetailPath, "HHDFS76200200", exchange, ticker),
            (call.Path, call.Headers["tr_id"], q["EXCD"], q["SYMB"]));
        // 이미 허용된 해외 시세 조회 경로다
        Assert.True(KisQuotationOnlyHandler.IsAllowed(HttpMethod.Get, new Uri("https://openapi.koreainvestment.com:9443" + KisClient.UsPriceDetailPath)));
    }

    [Fact]
    public async Task 국내_종목은_지금처럼_국내_현재가로_조회한다()
    {
        var handler = new FakeKisHandler { OnApi = _ => FakeKisHandler.Json(HttpStatusCode.OK, """{"rt_cd":"0","output":{"stck_prpr":"70000"}}""") };
        var (_, client) = KisTestFactory.Create(handler, new InMemoryTokenStore(), new ManualClock(Now));

        await new KisStockDetailProvider(client).GetAsync("005930", "KOSPI");

        Assert.Equal(KisClient.PricePath, Assert.Single(handler.ApiRequests).Path);
    }

    [Fact]
    public void 달러는_두_언어_모두_달러_기호로_쓴다()
    {
        var ko = new Loc();
        var en = new Loc { Language = Loc.English };

        Assert.Equal(("$328.73", "$328.73"), (ko.Usd(328.73m), en.Usd(328.73m)));
        Assert.Equal("-$2.16", ko.Usd(-2.16m));
        Assert.Equal(("$4.78T", "$123.5B", "$56.7M", "$999.00"),
            (ko.LargeUsd(4_777_170_106_000m), ko.LargeUsd(123_456_000_000m), ko.LargeUsd(56_700_000m), ko.LargeUsd(999m)));
    }
}

public class UsStockPageTests : UiTestBase
{
    public UsStockPageTests()
    {
        new SymbolMasterRepository(Db).ReplaceAsync(
            [new SymbolInfo("AAPL", "애플", "NAS", "APPLE INC"), new SymbolInfo("BRK/B", "버크셔 해서웨이 B", "NYS", "BERKSHIRE HATHAWAY INC")],
            DateTimeOffset.UtcNow).GetAwaiter().GetResult();
    }

    [Fact]
    public async Task 종목_검색에서_미국_종목도_찾고_거래소와_영문_이름을_보여_준다()
    {
        var cut = Render<Stocks>();
        cut.WaitForElement("#search");

        cut.Find("#search").Input("apple");
        var result = cut.WaitForElement(".results .result");

        Assert.StartsWith("애플", Text(result));
        Assert.Equal(("AAPL", "미국 · 나스닥", "APPLE INC"),
            (Text(result.QuerySelector(".result-code")!), Text(result.QuerySelector(".result-market")!), Text(result.QuerySelector(".result-english")!)));
        await cut.InvokeAsync(() => result.Click());
        Assert.Equal("http://localhost/stocks/AAPL", Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
    }

    [Fact]
    public void 보유_종목_입력의_검색에서는_미국_종목이_나오지_않는다()
    {
        var model = LoadModelAsync().GetAwaiter().GetResult();
        var cut = Render<HoldingEditor>(p => p.Add(x => x.Model, model));

        cut.Find("#search").Input("애플");

        cut.WaitForAssertion(() => Assert.Equal("검색 결과가 없습니다.", Text(cut.Find(".no-result"))));
    }

    [Fact]
    public void 미국_종목_정보는_달러와_원화_환산으로_보여_준다()
    {
        var cut = Render<Stocks>(p => p.Add(x => x.Code, "AAPL"));
        cut.WaitForElement(".facts");

        Assert.Equal("애플", Text(cut.Find("#h-stock")));
        Assert.Equal("AAPL · 미국 · 나스닥 · 가상 업종 · APPLE INC", Text(cut.Find(".stock-meta")));
        Assert.Equal("$123.45 (약 172,830원)", Text(cut.Find(".price")) + " " + Text(cut.Find(".krw")));
        Assert.Equal("▲ 상승 1.23 (+1.01%)", Text(cut.Find(".change")));
        Assert.EndsWith("· 환율 1,400원 적용", Text(cut.Find(".as-of")));

        var facts = cut.FindAll(".facts > div").ToDictionary(d => Text(d.QuerySelector("dt")!), d => Text(d.QuerySelector("dd")!));
        Assert.Equal(["전일 종가", "시가", "고가", "저가", "거래량", "시가총액", "52주 최고", "52주 최저", "PER", "PBR", "EPS"], facts.Keys);
        Assert.Equal(("$122.22", "$1.23T", "$4.84"), (facts["전일 종가"], facts["시가총액"], facts["EPS"]));

        // 보유할 수 없으므로 보유 현황 대신 안내, 배당 이력은 없음
        Assert.Equal("미국 종목은 아직 보유 종목으로 추가할 수 없습니다. 검색과 시세 보기만 됩니다.",
            Text(cut.Find("section[aria-labelledby=h-mine] .detail-empty")));
        Assert.Empty(cut.FindAll("section[aria-labelledby=h-dividends]"));
    }

    [Fact]
    public void 빗금이_들어간_티커도_종목_정보를_연다()
    {
        var cut = Render<Stocks>(p => p.Add(x => x.Code, "BRK/B"));
        cut.WaitForElement(".facts");

        Assert.Equal("버크셔 해서웨이 B", Text(cut.Find("#h-stock")));
        Assert.StartsWith("BRK/B · 미국 · 뉴욕", Text(cut.Find(".stock-meta")));
    }

    [Fact]
    public void 영어로는_미국_거래소_이름도_영어로_보여_준다()
    {
        T.Language = Loc.English;

        var cut = Render<Stocks>(p => p.Add(x => x.Code, "AAPL"));
        cut.WaitForElement(".facts");

        Assert.StartsWith("AAPL · US · NASDAQ", Text(cut.Find(".stock-meta")));
        Assert.Equal("(about ₩172,830)", Text(cut.Find(".krw")));
        Assert.Equal("US stocks cannot be added to holdings yet. You can only search for them and view their prices.",
            Text(cut.Find("section[aria-labelledby=h-mine] .detail-empty")));
    }
}
