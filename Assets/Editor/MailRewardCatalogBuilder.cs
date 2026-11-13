using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Localization.Settings;

/// <summary>
/// Keeps the runtime mailbox display catalog in sync with RewardItemData assets.
/// A new reward therefore needs no mailbox UI code or scene reference.
/// </summary>
public sealed class MailRewardCatalogBuilder : IPreprocessBuildWithReport
{
    const string CatalogPath = "Assets/Resources/MailRewardCatalog.asset";
    const string RewardsFolder = "Assets/Scripts/Stage/Result/RewardsItem";
    public const string ExportPath = "Docs/BackendContent/mail-rewards.v1.json";
    const string SkillFramePath = "Assets/Prefabs/UI/Ingame/SkillFrame_s.prefab";
    const string RewardItemFramePath = "Assets/Scripts/Stage/Result/ItemFrame02_Basic_OffWhite.prefab";
    // Legacy admin catalog labels only; gameplay resolves item IDs locally.
    // Releasing a client language must not require rebuilding or deploying this catalog.
    static readonly string[] AdminDisplayLocales = { "en", "ko", "ja", "pt-PT", "pt-BR" };

    public int callbackOrder => 0;

    [MenuItem("ProjectS/Mail/Rebuild Reward Catalog")]
    public static void Rebuild()
    {
        MailRewardCatalog catalog = AssetDatabase.LoadAssetAtPath<MailRewardCatalog>(CatalogPath);
        if (catalog == null)
        {
            throw new BuildFailedException($"Mailbox catalog is missing: {CatalogPath}");
        }
        GameObject skillFrameObject = AssetDatabase.LoadAssetAtPath<GameObject>(SkillFramePath);
        SkillFrame_s skillFrame = skillFrameObject != null
            ? skillFrameObject.GetComponent<SkillFrame_s>() : null;
        if (skillFrame == null)
        {
            throw new BuildFailedException($"Mailbox skill frame is missing: {SkillFramePath}");
        }
        GameObject rewardItemFrameObject = AssetDatabase.LoadAssetAtPath<GameObject>(RewardItemFramePath);
        ItemFrameData rewardItemFrame = rewardItemFrameObject != null
            ? rewardItemFrameObject.GetComponent<ItemFrameData>() : null;
        if (rewardItemFrame == null)
        {
            throw new BuildFailedException($"Mailbox reward item frame is missing: {RewardItemFramePath}");
        }
        EnsureRuneRewards();
        string[] guids = AssetDatabase.FindAssets("t:RewardItemData");
        Array.Sort(guids, (left, right) => string.CompareOrdinal(
            AssetDatabase.GUIDToAssetPath(left), AssetDatabase.GUIDToAssetPath(right)));
        var items = new List<RewardItemData>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string guid in guids)
        {
            RewardItemData item = AssetDatabase.LoadAssetAtPath<RewardItemData>(
                AssetDatabase.GUIDToAssetPath(guid));
            if (item == null || string.IsNullOrWhiteSpace(item.ItemId)) continue;
            if (ids.Add(item.ItemId)) items.Add(item);
        }
        items.Sort((left, right) => string.CompareOrdinal(left.ItemId, right.ItemId));
        ExportMailCatalog(items);
        SerializedObject serialized = new SerializedObject(catalog);
        SerializedProperty property = serialized.FindProperty("items");
        SerializedProperty skillFrameProperty = serialized.FindProperty("skillFramePrefab");
        SerializedProperty rewardItemFrameProperty = serialized.FindProperty("rewardItemFramePrefab");
        bool itemsChanged = property.arraySize != items.Count;
        if (!itemsChanged)
        {
            for (int index = 0; index < items.Count; index++)
            {
                if (property.GetArrayElementAtIndex(index).objectReferenceValue == items[index]) continue;
                itemsChanged = true;
                break;
            }
        }
        bool skillFrameChanged = skillFrameProperty.objectReferenceValue != skillFrame;
        bool rewardItemFrameChanged = rewardItemFrameProperty.objectReferenceValue != rewardItemFrame;
        if (!itemsChanged && !skillFrameChanged && !rewardItemFrameChanged) return;
        if (itemsChanged)
        {
            property.arraySize = items.Count;
            for (int index = 0; index < items.Count; index++)
                property.GetArrayElementAtIndex(index).objectReferenceValue = items[index];
        }
        skillFrameProperty.objectReferenceValue = skillFrame;
        rewardItemFrameProperty.objectReferenceValue = rewardItemFrame;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssetIfDirty(catalog);
        Debug.Log($"[Mailbox] Reward catalog updated with {items.Count} item IDs.");
    }

    public void OnPreprocessBuild(BuildReport report) => Rebuild();

    static void EnsureRuneRewards()
    {
        var rewards = AssetDatabase.FindAssets("t:RewardItemData").Select(g =>
            AssetDatabase.LoadAssetAtPath<RewardItemData>(AssetDatabase.GUIDToAssetPath(g))).ToList();
        foreach (var rune in AssetDatabase.FindAssets("t:RuneData").Select(g =>
            AssetDatabase.LoadAssetAtPath<RuneData>(AssetDatabase.GUIDToAssetPath(g))).OrderBy(r => r.RuneId))
        {
            if (rewards.Any(r => r.ItemType == RewardItemType.Rune && r.RuneData != null && r.RuneData.RuneId == rune.RuneId)) continue;
            var template = rewards.FirstOrDefault(r => r.ItemType == RewardItemType.Rune
                && r.RuneData != null && r.RuneData.Grade == rune.Grade);
            if (template == null) throw new BuildFailedException($"No reward presentation template for rune grade {rune.Grade}.");
            var item = ScriptableObject.CreateInstance<RewardItemData>();
            EditorUtility.CopySerialized(template, item);
            var serialized = new SerializedObject(item);
            serialized.FindProperty("itemId").stringValue = "rune_" + rune.RuneId;
            serialized.FindProperty("runeData").objectReferenceValue = rune;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            string path = RewardsFolder + "/Rune/RewardItem_Rune_" + rune.RuneId + ".asset";
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) throw new BuildFailedException("Rune reward path is occupied: " + path);
            AssetDatabase.CreateAsset(item, path);
            rewards.Add(item);
        }
    }

    [Serializable] public sealed class MailCatalogExport { public int schemaVersion = 1; public List<MailItemExport> items = new(); }
    [Serializable] public sealed class MailItemExport
    {
        public string itemId, itemType, heroId, runeId;
        public int skillId, maxQuantity;
        public Dictionary<string, string> names = new();
    }
    static void ExportMailCatalog(List<RewardItemData> items)
    {
        LocalizationSettings.InitializationOperation.WaitForCompletion();
        var previous = LocalizationSettings.SelectedLocale;
        var document = new MailCatalogExport();
        try
        {
            foreach (var item in items)
            {
                var entry = new MailItemExport { itemId = item.ItemId, itemType = item.ItemType.ToString(),
                    heroId = item.HeroData != null ? item.HeroData.HeroId : "",
                    runeId = item.RuneData != null ? item.RuneData.RuneId : "",
                    skillId = item.SkillDefinition != null ? item.SkillDefinition.SkillId : -1,
                    maxQuantity = item.ItemType == RewardItemType.Rune ? 10 : item.ItemType == RewardItemType.Energe ? 30 : 1_000_000 };
                foreach (string code in AdminDisplayLocales)
                {
                    var locale = LocalizationSettings.AvailableLocales.GetLocale(code);
                    if (locale == null) throw new BuildFailedException("Missing mail catalog locale: " + code);
                    LocalizationSettings.SelectedLocale = locale;
                    var reference = item.ItemType == RewardItemType.Rune && item.RuneData != null
                        ? item.RuneData.LocalizedName : item.LocalizedName;
                    var table = string.IsNullOrWhiteSpace(reference.TableKey) ? null
                        : LocalizationSettings.StringDatabase.GetTable(reference.TableKey, locale);
                    var translated = table != null && !string.IsNullOrWhiteSpace(reference.Key) ? table.GetEntry(reference.Key) : null;
                    if (translated == null || string.IsNullOrWhiteSpace(translated.LocalizedValue))
                        throw new BuildFailedException($"Missing actual {code} mail item translation: {item.ItemId}");
                    string name = item.ItemName;
                    if (string.IsNullOrWhiteSpace(name)) throw new BuildFailedException("Missing mail display name: " + item.ItemId);
                    entry.names.Add(code, name);
                }
                document.items.Add(entry);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ExportPath));
            string json = JsonConvert.SerializeObject(document, Formatting.Indented);
            if (!File.Exists(ExportPath) || File.ReadAllText(ExportPath) != json) File.WriteAllText(ExportPath, json);
        }
        finally { LocalizationSettings.SelectedLocale = previous; }
    }
}
