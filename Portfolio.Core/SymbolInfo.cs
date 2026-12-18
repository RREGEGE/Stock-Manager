namespace Portfolio.Core;

// 종목 마스터 1건. 코드는 6자리 숫자만이 아니라 영문 혼합(예: 0001A0), ETN 7자리(예: Q500067)도 있다.
// 미국 종목(F-17)은 코드가 티커(예: AAPL, BRK/B)이고 Market이 거래소 코드(NAS, NYS, AMS)다.
public sealed record SymbolInfo(string SymbolCode, string SymbolName, string Market, string? EnglishName = null)
{
    public bool IsUs => UsMarkets.IsUs(Market);
}

// 미국 거래소 (F-17). 코드는 KIS 종목 목록 파일과 해외주식 시세 API가 함께 쓰는 값이다.
public static class UsMarkets
{
    public const string Nasdaq = "NAS";
    public const string Nyse = "NYS";
    public const string Amex = "AMS";

    public static readonly IReadOnlyList<string> All = [Nasdaq, Nyse, Amex];

    public static bool IsUs(string? market) => market is Nasdaq or Nyse or Amex;

    // 화면 표시용 거래소 이름
    public static string KoreanName(string market) => market switch
    {
        Nasdaq => "나스닥",
        Nyse => "뉴욕",
        Amex => "아멕스",
        _ => market,
    };
}
