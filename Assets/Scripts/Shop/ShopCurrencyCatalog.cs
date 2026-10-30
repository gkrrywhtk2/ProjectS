using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "ProjectS/Shop/Currency Catalog", fileName = "ShopCurrencyCatalog")]
public sealed class ShopCurrencyCatalog : ScriptableObject
{
    public ShopCurrencyProduct[] products = Array.Empty<ShopCurrencyProduct>();
    [Header("에디터 전용 가격 미리보기")]
    [Tooltip("실제 앱에서는 무시됩니다. 실제 가격은 스토어 조회 결과로 표시합니다.")]
    public bool previewPlannedPrices = true;
    [Tooltip("게임 언어와 별개입니다. KR, US, JP 중 등록한 국가를 선택하세요.")]
    public string previewCountryCode = "KR";

    public List<string> Validate()
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var apple = new HashSet<string>(StringComparer.Ordinal);
        var google = new HashSet<string>(StringComparer.Ordinal);
        foreach (var product in products ?? Array.Empty<ShopCurrencyProduct>())
        {
            if (product == null) { errors.Add("카탈로그에 비어 있는 상품이 있습니다."); continue; }
            product.Validate(errors);
            if (!ids.Add(product.productId)) errors.Add("중복 상품 ID: " + product.productId);
            if (product.payment != ShopCurrencyPayment.Store) continue;
            if (!apple.Add(product.StoreId(ShopMobileStore.Apple))) errors.Add("중복 Apple 상품 ID: " + product.StoreId(ShopMobileStore.Apple));
            if (!google.Add(product.StoreId(ShopMobileStore.Google))) errors.Add("중복 Google 상품 ID: " + product.StoreId(ShopMobileStore.Google));
        }
        return errors;
    }
}
