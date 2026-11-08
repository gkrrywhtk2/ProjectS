using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>Read-only odds for one draw, using exactly the eligibility/denominator used by TryRoll.</summary>
public readonly struct ShopBoxDropProbability
{
    public RewardItemData Item { get; }
    public int MinCount { get; }
    public int MaxCount { get; }
    public int Weight { get; }
    public int TotalWeight { get; }
    public double Probability => TotalWeight > 0 ? (double)Weight / TotalWeight : 0;

    public ShopBoxDropProbability(RewardItemData item, int min, int max, int weight, int total)
    {
        Item = item; MinCount = min; MaxCount = max; Weight = weight; TotalWeight = total;
    }

    public string QuantityText => MinCount == MaxCount ? ProjectSLocalization.Format("x{0:N0}", false, ProjectSLocalization.SelectedCode, MinCount)
        : ProjectSLocalization.Format("x{0:N0}–{1:N0}", false, ProjectSLocalization.SelectedCode, MinCount, MaxCount);
    // Do not round a possible outcome to 0% (or a non-guaranteed outcome to 100%).
    public string PercentageText => Probability <= 0 ? "0%"
        : Probability >= 1 ? "100%"
        : Probability * 100 < 0.01 ? "<" + 0.01m.ToString("0.00", ProjectSLocalization.CultureFor()) + "%"
        : Probability * 100 > 99.99 ? ">" + 99.99m.ToString("0.00", ProjectSLocalization.CultureFor()) + "%"
        : (Probability * 100).ToString("0.###", ProjectSLocalization.CultureFor()) + "%";

    public static void Collect(ShopBoxDropPool pool, List<ShopBoxDropProbability> results)
    {
        if (results == null) throw new ArgumentNullException(nameof(results));
        results.Clear();
        if (pool == null || pool.TotalWeight <= 0 || pool.Entries == null) return;
        int total = pool.TotalWeight;
        foreach (WeightedRewardEntry entry in pool.Entries)
        {
            int selectionWeight = pool.GetSelectionWeight(entry);
            if (selectionWeight <= 0) continue;
            int match = results.FindIndex(row => row.Item == entry.Item
                && row.MinCount == entry.MinCount && row.MaxCount == entry.MaxCount);
            // Different quantity ranges remain distinct outcomes; identical outcomes add their weights.
            int weight = selectionWeight + (match >= 0 ? results[match].Weight : 0);
            var result = new ShopBoxDropProbability(entry.Item, entry.MinCount, entry.MaxCount, weight, total);
            if (match < 0) results.Add(result);
            else results[match] = result;
        }
    }
}
