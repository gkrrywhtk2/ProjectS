using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public enum ShopCurrencyReward { Gem, Gold }
public enum ShopCurrencyPayment { Store, Gem, Free }
public enum ShopMobileStore { Apple, Google }

[Serializable]
public sealed class ShopPlannedRegionalPrice
{
    [Tooltip("스토어 국가 코드. 게임 언어와 독립적입니다. 예: KR, US, JP")]
    public string countryCode = "KR";
    public string currencyCode = "KRW";
    [Tooltip("최소 화폐 단위의 기획 가격. KRW/JPY는 원/엔, USD는 센트입니다.")]
    public long amountMinor;
    [Range(0, 3)] public int fractionDigits;

    public decimal Amount => amountMinor / (fractionDigits == 0 ? 1m : fractionDigits == 1 ? 10m : fractionDigits == 2 ? 100m : 1000m);
    public string PreviewText => currencyCode switch
    {
        "KRW" => "₩" + Amount.ToString("N0", CultureInfo.InvariantCulture),
        "JPY" => "¥" + Amount.ToString("N0", CultureInfo.InvariantCulture),
        "USD" => "US$" + Amount.ToString("N2", CultureInfo.InvariantCulture),
        _ => currencyCode + " " + Amount.ToString("N" + fractionDigits, CultureInfo.InvariantCulture)
    };
}

/// <summary>Merchandising data. Planned prices never authorize a real-money charge or a reward grant.</summary>
[CreateAssetMenu(menuName = "ProjectS/Shop/Currency Product", fileName = "CurrencyProduct")]
public sealed class ShopCurrencyProduct : ScriptableObject
{
    [Header("상품")]
    public string productId;
    public bool isEnabled = true;
    public string displayName;
    public string nameLocalizationKey;
    public Sprite icon;

    [Header("지급 재화 / 수량")]
    public ShopCurrencyReward rewardCurrency;
    [Min(1)] public int baseAmount = 1;
    [Min(0), Tooltip("상시 추가 지급량. 첫 구매 보너스가 아닙니다.")]
    public int bonusAmount;
    [Min(0), Tooltip("0은 제한 없음. 무료 상품의 횟수 제한은 지급 서비스에서 검증해야 합니다.")]
    public int dailyPurchaseLimit;

    [Header("결제 방식")]
    public ShopCurrencyPayment payment;
    [Min(0)] public int gemCost;

    [Header("스토어 소모성 상품 ID")]
    [Tooltip("양쪽 스토어에서 등록할 공통 ID. 지급량을 바꿔도 기존 ID는 함부로 변경하지 않습니다.")]
    public string storeProductId;
    [Tooltip("비어 있으면 공통 ID 사용")]
    public string appleProductId;
    [Tooltip("비어 있으면 공통 ID 사용")]
    public string googleProductId;

    [Header("기획 / 에디터 미리보기 가격 — 스토어 콘솔에 별도 등록")]
    public ShopPlannedRegionalPrice[] plannedPrices = Array.Empty<ShopPlannedRegionalPrice>();

    public int TotalAmount => (int)Math.Min(int.MaxValue, Math.Max(0L, (long)baseAmount + bonusAmount));
    public string DisplayName => ShopLocalization.Get(nameLocalizationKey, displayName);
    public string StoreId(ShopMobileStore store) => store == ShopMobileStore.Apple
        ? string.IsNullOrWhiteSpace(appleProductId) ? storeProductId : appleProductId
        : string.IsNullOrWhiteSpace(googleProductId) ? storeProductId : googleProductId;

    public ShopPlannedRegionalPrice PlannedPrice(string countryCode)
    {
        foreach (var price in plannedPrices ?? Array.Empty<ShopPlannedRegionalPrice>())
            if (price != null && string.Equals(price.countryCode, countryCode, StringComparison.OrdinalIgnoreCase)) return price;
        return null; // No fallback conversion or language-based currency selection.
    }

    public void Validate(List<string> errors)
    {
        string prefix = string.IsNullOrWhiteSpace(productId) ? name : productId;
        if (string.IsNullOrWhiteSpace(productId)) errors.Add(prefix + ": 상품 ID가 필요합니다.");
        if (baseAmount <= 0 || bonusAmount < 0 || (long)baseAmount + bonusAmount > int.MaxValue)
            errors.Add(prefix + ": 지급량이 유효하지 않습니다.");
        if (payment == ShopCurrencyPayment.Gem && gemCost <= 0) errors.Add(prefix + ": 젬 가격은 1 이상이어야 합니다.");
        if (payment == ShopCurrencyPayment.Free && dailyPurchaseLimit <= 0) errors.Add(prefix + ": 무료 상품에는 일일 제한을 지정하세요.");
        if (payment == ShopCurrencyPayment.Store && (string.IsNullOrWhiteSpace(StoreId(ShopMobileStore.Apple)) || string.IsNullOrWhiteSpace(StoreId(ShopMobileStore.Google))))
            errors.Add(prefix + ": 양쪽 스토어의 상품 ID가 필요합니다.");
        var countries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var price in plannedPrices ?? Array.Empty<ShopPlannedRegionalPrice>())
        {
            if (price == null || string.IsNullOrWhiteSpace(price.countryCode) || price.countryCode.Length != 2
                || string.IsNullOrWhiteSpace(price.currencyCode) || price.currencyCode.Length != 3
                || price.amountMinor <= 0 || price.fractionDigits < 0 || price.fractionDigits > 3)
            { errors.Add(prefix + ": 국가별 기획 가격을 확인하세요."); continue; }
            if (!countries.Add(price.countryCode)) errors.Add(prefix + ": 중복 국가 " + price.countryCode);
            if ((price.currencyCode == "KRW" || price.currencyCode == "JPY") && price.fractionDigits != 0
                || price.currencyCode == "USD" && price.fractionDigits != 2)
                errors.Add(prefix + ": 화폐 최소 단위 설정을 확인하세요: " + price.currencyCode);
        }
        if (payment == ShopCurrencyPayment.Store && (plannedPrices == null || plannedPrices.Length == 0))
            errors.Add(prefix + ": 기획 가격을 하나 이상 지정하세요.");
    }
}
