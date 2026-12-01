using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Hero level-up gold cost table loaded from HeroUpgradeGoldCost.csv (editable in Excel).
/// Cost at level L = baseGoldCost + increaseGoldCostPerLevel * (L - 1), per rank.
/// The same CSV feeds the backend content export so client and server stay in sync.
/// </summary>
public static class HeroUpgradeGoldCostTable
{
    public const string ResourcePath = "Tables/HeroUpgradeGoldCost";

    public readonly struct Entry
    {
        public readonly string Rank;
        public readonly int BaseGoldCost;
        public readonly int IncreaseGoldCostPerLevel;

        public Entry(string rank, int baseGoldCost, int increaseGoldCostPerLevel)
        {
            Rank = rank;
            BaseGoldCost = baseGoldCost;
            IncreaseGoldCostPerLevel = increaseGoldCostPerLevel;
        }
    }

    public static TextAsset LoadDefaultAsset()
    {
        return Resources.Load<TextAsset>(ResourcePath);
    }

    /// <summary>Parses "rank,baseGoldCost,increaseGoldCostPerLevel" rows. Header, blank and '#' lines are skipped.</summary>
    public static bool TryParse(string csvText, out Dictionary<string, Entry> entriesByRank)
    {
        entriesByRank = null;
        if (string.IsNullOrWhiteSpace(csvText))
        {
            return false;
        }

        Dictionary<string, Entry> parsed = new(StringComparer.OrdinalIgnoreCase);
        string[] lines = csvText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim().Trim('﻿');
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
            {
                continue;
            }

            string[] columns = line.Split(',');
            if (columns.Length < 3)
            {
                continue; // Excel may leave empty rows like ",,"
            }

            string rank = columns[0].Trim().Trim('"');
            if (rank.Length == 0 || rank.Equals("rank", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!TryParseCost(columns[1], out int baseCost) || !TryParseCost(columns[2], out int increase))
            {
                return false;
            }

            parsed[rank] = new Entry(rank, Mathf.Max(0, baseCost), Mathf.Max(0, increase));
        }

        if (parsed.Count == 0)
        {
            return false;
        }

        entriesByRank = parsed;
        return true;
    }

    static bool TryParseCost(string text, out int value)
    {
        return int.TryParse(text.Trim().Trim('"'), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
