using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Keeps the runtime mailbox display catalog in sync with RewardItemData assets.
/// A new reward therefore needs no mailbox UI code or scene reference.
/// </summary>
public sealed class MailRewardCatalogBuilder : IPreprocessBuildWithReport
{
    const string CatalogPath = "Assets/Resources/MailRewardCatalog.asset";
    const string RewardsFolder = "Assets/Scripts/Stage/Result/RewardsItem";
    const string SkillFramePath = "Assets/Prefabs/UI/Ingame/SkillFrame_s.prefab";
    const string RewardItemFramePath = "Assets/Scripts/Stage/Result/ItemFrame02_Basic_OffWhite.prefab";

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
        string[] guids = AssetDatabase.FindAssets("t:RewardItemData", new[] { RewardsFolder });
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
        AssetDatabase.SaveAssets();
        Debug.Log($"[Mailbox] Reward catalog updated with {items.Count} item IDs.");
    }

    public void OnPreprocessBuild(BuildReport report) => Rebuild();
}
