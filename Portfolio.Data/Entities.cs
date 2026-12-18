namespace Portfolio.Data;

// 설계서 5.1 테이블 (DailySnapshot은 F-08에서 추가)

// 계좌 (F-11). 이름과 표시 순서만 저장하고 계좌번호는 저장하지 않는다.
public class TradingAccount
{
    public const int DefaultId = 1;          // 처음부터 있는 계좌
    public const string DefaultName = "기본 계좌";

    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    // 배당 세금 방식 (F-16): 일반 / ISA / 연금. 세후 예상 배당금 계산에만 쓴다.
    public Core.AccountTaxType TaxType { get; set; } = Core.AccountTaxType.Taxable;
}

// 종목별 배당 이력 (F-16). KIS에서 하루 한 번 받아 저장한다. 계좌와 무관하다.
public class DividendRow
{
    public int Id { get; set; }
    public string SymbolCode { get; set; } = "";
    public DateOnly RecordDate { get; set; }
    public DateOnly? PayDate { get; set; }
    public decimal PerShare { get; set; }
    public string Kind { get; set; } = "";
}

// 종목별 배당 이력을 마지막으로 받은 시각 (배당이 없는 종목도 다시 조회하지 않도록 따로 둔다)
public class DividendFetch
{
    public string SymbolCode { get; set; } = "";
    public DateTimeOffset FetchedAt { get; set; }
}

public class Holding
{
    public int AccountId { get; set; } = TradingAccount.DefaultId;   // 같은 종목을 계좌마다 따로 보유할 수 있다
    public string SymbolCode { get; set; } = "";
    public string SymbolName { get; set; } = "";
    public long Quantity { get; set; }
    public decimal AvgPrice { get; set; }
    public int? GroupId { get; set; }   // null = 미분류
    public AssetGroup? Group { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class SymbolMaster
{
    public string SymbolCode { get; set; } = "";
    public string SymbolName { get; set; } = "";
    public string Market { get; set; } = "";
    // 미국 종목의 영문 이름 (F-17). 한글 이름과 함께 검색에 쓴다. 국내 종목은 비어 있다.
    public string? EnglishName { get; set; }
}

public class CashBalance
{
    public int Id { get; set; }
    public int AccountId { get; set; } = TradingAccount.DefaultId;   // 계좌마다 1행
    public decimal Amount { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class AssetGroup
{
    public int Id { get; set; }
    public int AccountId { get; set; } = TradingAccount.DefaultId;   // 그룹과 목표 비중은 계좌마다 따로 둔다
    public string Name { get; set; } = "";
    public string Color { get; set; } = "";
    public int SortOrder { get; set; }
    public decimal TargetWeight { get; set; }   // 0~1
}

public class PriceCache
{
    public string SymbolCode { get; set; } = "";
    public decimal Price { get; set; }
    public decimal PrevClose { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
}

public class ApiToken
{
    public int Id { get; set; }
    public string AccessToken { get; set; } = "";   // Data Protection으로 암호화한 값 (설계서 7.2)
    public DateTimeOffset ExpiresAt { get; set; }
}

public class AppSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}
