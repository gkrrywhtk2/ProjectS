using System;
using System.Collections.Generic;
using UnityEngine;

public readonly struct ShopStorePrice
{
    public readonly string ProductId;
    public readonly string LocalizedPrice;
    public readonly string CurrencyCode;
    public ShopStorePrice(string productId, string localizedPrice, string currencyCode)
    { ProductId = productId; LocalizedPrice = localizedPrice; CurrencyCode = currencyCode; }
    public bool IsValid => !string.IsNullOrWhiteSpace(ProductId) && !string.IsNullOrWhiteSpace(LocalizedPrice)
        && !string.IsNullOrWhiteSpace(CurrencyCode) && CurrencyCode.Length == 3;
}

/// <summary>
/// Price-display boundary for a future Unity IAP adapter. Publish only successfully fetched store
/// metadata (localizedPriceString / StoreKit displayPrice / Play formattedPrice), on the main thread.
/// This component never charges money, verifies receipts, or grants currency.
/// </summary>
public sealed class ShopStorePriceFeed : MonoBehaviour
{
    readonly Dictionary<string, ShopStorePrice> prices = new(StringComparer.Ordinal);
    public event Action Changed;
    public bool TryGet(string storeProductId, out ShopStorePrice price)
    {
        price = default;
        return !string.IsNullOrWhiteSpace(storeProductId) && prices.TryGetValue(storeProductId, out price);
    }
    public void ReplacePrices(IEnumerable<ShopStorePrice> fetchedPrices)
    {
        // Reject partial/ambiguous snapshots rather than retaining prices from another storefront.
        var next = new Dictionary<string, ShopStorePrice>(StringComparer.Ordinal);
        if (fetchedPrices != null)
            foreach (var price in fetchedPrices)
                if (!price.IsValid || !next.TryAdd(price.ProductId, price))
                { Clear(); throw new ArgumentException("Invalid or duplicate store product metadata."); }
        prices.Clear();
        foreach (var pair in next) prices.Add(pair.Key, pair.Value);
        Changed?.Invoke();
    }
    // Call before switching store account/storefront, or after losing product availability.
    public void Clear() { prices.Clear(); Changed?.Invoke(); }
}
