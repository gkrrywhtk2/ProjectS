using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(BossRankRewardTable))]
public sealed class BossRankRewardTableEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("sourceWorkbookPath"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("itemCatalog"), true);
        serializedObject.ApplyModifiedProperties();

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("seasonId"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("tiers"), true);
        }
        EditorGUILayout.Space();
        if (GUILayout.Button("Import Rewards From Excel"))
            BossRankRewardWorkbookImporter.Import((BossRankRewardTable)target);
    }
}

/// <summary>Imports the Excel authoring file into a runtime ScriptableObject.</summary>
public sealed class BossRankRewardWorkbookImporter : AssetPostprocessor
{
    private static readonly XNamespace SpreadsheetNs =
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    [MenuItem("Tools/ProjectS/Boss/Import Rank Rewards")]
    public static void ImportAll()
    {
        foreach (BossRankRewardTable table in FindTables())
            Import(table);
    }

    private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
        string[] movedAssets, string[] movedFromAssetPaths)
    {
        if (!importedAssets.Any(path => path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) &&
            !movedAssets.Any(path => path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)))
            return;

        // Let the AssetDatabase finish importing the workbook before writing table assets.
        string[] changedPaths = importedAssets.Concat(movedAssets).ToArray();
        EditorApplication.delayCall += () =>
        {
            foreach (BossRankRewardTable table in FindTables())
            {
                if (changedPaths.Contains(table.SourceWorkbookPath))
                    Import(table);
            }
        };
    }

    public static bool Import(BossRankRewardTable table)
    {
        if (table == null)
            return false;

        try
        {
            string path = table.SourceWorkbookPath;
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("Assets/", StringComparison.Ordinal))
                throw new InvalidDataException("Source Workbook Path must start with Assets/.");

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string absolutePath = Path.Combine(projectRoot, path);
            List<string> sharedStrings;
            XDocument worksheet;
            int lastDataRow;
            using (ZipArchive archive = ZipFile.OpenRead(absolutePath))
            {
                ZipArchiveEntry sheetEntry = archive.GetEntry("xl/worksheets/sheet1.xml")
                    ?? throw new InvalidDataException("The Rewards worksheet is missing.");
                worksheet = LoadXml(sheetEntry);

                ZipArchiveEntry stringsEntry = archive.GetEntry("xl/sharedStrings.xml");
                sharedStrings = stringsEntry == null
                    ? new List<string>()
                    : LoadXml(stringsEntry).Descendants(SpreadsheetNs + "si")
                        .Select(si => string.Concat(si.Descendants(SpreadsheetNs + "t")
                            .Select(t => t.Value))).ToList();
                lastDataRow = ReadTableLastRow(archive);
            }

            Dictionary<string, string> cells = ReadCells(worksheet, sharedStrings);
            string[] expectedHeaders =
            {
                "tierOrder", "rankMin", "rankMax", "topPercent", "rewardItemId", "quantity"
            };
            for (int column = 0; column < expectedHeaders.Length; column++)
            {
                string address = $"{(char)('A' + column)}5";
                if (Get(cells, address) != expectedHeaders[column])
                    throw new InvalidDataException($"Expected '{expectedHeaders[column]}' in {address}.");
            }

            string seasonId = Get(cells, "B2");
            if (string.IsNullOrWhiteSpace(seasonId))
                throw new InvalidDataException("Season ID in B2 is empty.");

            Dictionary<string, RewardItemData> catalog = BuildCatalog(table);
            Dictionary<int, TierRows> groups = new();
            for (int row = 6; row <= lastDataRow; row++)
            {
                if (string.IsNullOrWhiteSpace(Get(cells, $"A{row}")))
                    throw new InvalidDataException($"A{row} is empty inside the Rewards table.");

                int order = ReadInt(cells, $"A{row}", true);
                int rankMin = ReadInt(cells, $"B{row}", false);
                int rankMax = ReadInt(cells, $"C{row}", false);
                int percent = ReadInt(cells, $"D{row}", false);
                string itemId = Get(cells, $"E{row}");
                int quantity = ReadInt(cells, $"F{row}", true);
                if (quantity < 0)
                    throw new InvalidDataException($"F{row} must be zero or greater; zero disables the reward item.");
                if (!catalog.TryGetValue(itemId, out RewardItemData item))
                    throw new InvalidDataException($"E{row} item ID '{itemId}' is not in the Item Catalog.");

                if (!groups.TryGetValue(order, out TierRows group))
                {
                    group = new TierRows(order, rankMin, rankMax, percent);
                    groups.Add(order, group);
                }
                else if (group.RankMin != rankMin || group.RankMax != rankMax ||
                         group.TopPercent != percent)
                {
                    throw new InvalidDataException($"Tier {order} has different rank rules across its rows.");
                }

                if (group.Rewards.Any(reward => reward.Item == item))
                    throw new InvalidDataException($"Tier {order} repeats item ID '{itemId}'.");
                group.Rewards.Add(new RewardItemStack(item, quantity));
                if (group.Rewards.Count > 2)
                    throw new InvalidDataException($"Tier {order} has more than two rewards; the popup has two slots.");
            }

            List<TierRows> sorted = groups.Values.OrderBy(group => group.Order).ToList();
            ValidateTiers(sorted);
            List<BossRankRewardTier> tiers = sorted.Select(group =>
                new BossRankRewardTier(group.Order, group.RankMin, group.RankMax,
                    group.TopPercent, group.Rewards.Where(reward => reward.Count > 0).ToList())).ToList();

            Undo.RecordObject(table, "Import Boss Rank Rewards");
            table.ReplaceImportedData(seasonId, tiers);
            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssetIfDirty(table);
            ProjectSBossRankRewardsInstaller.RefreshPreview(table);
            Debug.Log($"[BossRankRewards] Imported {tiers.Count} tiers from {path}.", table);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError($"[BossRankRewards] Excel import failed for {table.name}: {exception.Message}", table);
            return false;
        }
    }

    private static IEnumerable<BossRankRewardTable> FindTables()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:BossRankRewardTable"))
        {
            BossRankRewardTable table = AssetDatabase.LoadAssetAtPath<BossRankRewardTable>(
                AssetDatabase.GUIDToAssetPath(guid));
            if (table != null)
                yield return table;
        }
    }

    private static Dictionary<string, RewardItemData> BuildCatalog(BossRankRewardTable table)
    {
        Dictionary<string, RewardItemData> catalog = new(StringComparer.Ordinal);
        if (table.ItemCatalog == null)
            throw new InvalidDataException("Item Catalog is empty.");
        foreach (RewardItemData item in table.ItemCatalog)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.ItemId))
                throw new InvalidDataException("Item Catalog contains an empty reward item.");
            if (!catalog.TryAdd(item.ItemId, item))
                throw new InvalidDataException($"Item Catalog has duplicate ID '{item.ItemId}'.");
        }
        return catalog;
    }

    private static void ValidateTiers(List<TierRows> tiers)
    {
        if (tiers.Count == 0)
            throw new InvalidDataException("The workbook has no reward tiers.");

        int lastFixedMax = 0;
        int lastPercent = 0;
        for (int index = 0; index < tiers.Count; index++)
        {
            TierRows tier = tiers[index];
            if (!tier.Rewards.Any(reward => reward.Count > 0))
                throw new InvalidDataException($"Tier {tier.Order} must contain at least one positive reward.");
            if (tier.Order != index + 1)
                throw new InvalidDataException("Tier order must be consecutive, starting at 1.");

            if (tier.RankMin > 0)
            {
                if (lastPercent > 0 || tier.RankMax < tier.RankMin ||
                    tier.RankMin <= lastFixedMax || tier.TopPercent != 0)
                    throw new InvalidDataException($"Tier {tier.Order} has an invalid or overlapping fixed rank range.");
                lastFixedMax = tier.RankMax;
            }
            else if (tier.RankMax != 0 || tier.TopPercent <= lastPercent || tier.TopPercent > 100)
            {
                throw new InvalidDataException($"Tier {tier.Order} has an invalid top percent.");
            }
            else
            {
                lastPercent = tier.TopPercent;
            }
        }
    }

    private static XDocument LoadXml(ZipArchiveEntry entry)
    {
        using (Stream stream = entry.Open())
            return XDocument.Load(stream);
    }

    private static int ReadTableLastRow(ZipArchive archive)
    {
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (!entry.FullName.StartsWith("xl/tables/", StringComparison.Ordinal) ||
                !entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                continue;

            XElement table = LoadXml(entry).Root;
            if ((string)table?.Attribute("name") != "BossRankRewardRows")
                continue;

            string reference = (string)table.Attribute("ref");
            string[] endpoints = reference?.Split(':');
            if (endpoints == null || endpoints.Length != 2 || endpoints[0] != "A5" ||
                GetRowNumber(endpoints[1]) < 6)
                throw new InvalidDataException("BossRankRewardRows must start at A5 and contain reward rows.");

            int totalRows = int.TryParse((string)table.Attribute("totalsRowCount"), out int count)
                ? count : 0;
            return GetRowNumber(endpoints[1]) - totalRows;
        }

        throw new InvalidDataException("Excel table BossRankRewardRows is missing.");
    }

    private static Dictionary<string, string> ReadCells(XDocument worksheet, List<string> strings)
    {
        Dictionary<string, string> cells = new(StringComparer.Ordinal);
        foreach (XElement cell in worksheet.Descendants(SpreadsheetNs + "c"))
        {
            string address = (string)cell.Attribute("r");
            if (string.IsNullOrWhiteSpace(address))
                continue;

            string value = (string)cell.Element(SpreadsheetNs + "v") ??
                           string.Concat(cell.Descendants(SpreadsheetNs + "is")
                               .Descendants(SpreadsheetNs + "t").Select(t => t.Value));
            if ((string)cell.Attribute("t") == "s")
            {
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture,
                        out int index) || index < 0 || index >= strings.Count)
                    throw new InvalidDataException($"Shared string index is invalid at {address}.");
                value = strings[index];
            }
            cells[address] = value?.Trim() ?? string.Empty;
        }
        return cells;
    }

    private static string Get(Dictionary<string, string> cells, string address)
    {
        return cells.TryGetValue(address, out string value) ? value : string.Empty;
    }

    private static int ReadInt(Dictionary<string, string> cells, string address, bool required)
    {
        string value = Get(cells, address);
        if (!required && string.IsNullOrWhiteSpace(value))
            return 0;
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
            throw new InvalidDataException($"{address} must be a whole number.");
        return number;
    }

    private static int GetRowNumber(string address)
    {
        string digits = new(address.SkipWhile(char.IsLetter).ToArray());
        return int.TryParse(digits, out int row) ? row : 0;
    }

    private sealed class TierRows
    {
        public readonly int Order;
        public readonly int RankMin;
        public readonly int RankMax;
        public readonly int TopPercent;
        public readonly List<RewardItemStack> Rewards = new();

        public TierRows(int order, int rankMin, int rankMax, int topPercent)
        {
            Order = order;
            RankMin = rankMin;
            RankMax = rankMax;
            TopPercent = topPercent;
        }
    }
}
