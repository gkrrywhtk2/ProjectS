using System.Collections.Generic;
using UnityEngine;

public class SkillPage : MonoBehaviour
{
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField, Min(1)] private int fallbackRequiredExp = 100;
    [SerializeField, Min(0)] private int fallbackUpgradeGoldCost = 100;
    [SerializeField, Min(1)] private int fallbackMaxLevel = 10;
    [SerializeField] private SkillFrame skillFramePrefab;
    [SerializeField] private Transform content;

    readonly List<SkillDefinitionSO> skillDefinitions = new();
    readonly List<SkillFrame> skillFrames = new();

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        Refresh();
    }

    public void Refresh()
    {
        CacheReferences();

        if (skillManager == null || skillFramePrefab == null || content == null)
        {
            Debug.LogWarning("[SkillPage] Missing reference for skill page refresh.", this);
            return;
        }

        EnsureSkillProgressManager();
        BuildSkillDefinitionList();

        UserSkillCollectionData userSkillCollectionData =
            skillProgressManager.EnsureLoaded(skillDefinitions);

        Dictionary<int, SkillProgressData> progressBySkillId = BuildProgressLookup(userSkillCollectionData);

        EnsureFrameCount(skillDefinitions.Count);

        for (int index = 0; index < skillFrames.Count; index++)
        {
            SkillFrame frame = skillFrames[index];
            if (frame == null)
            {
                continue;
            }

            if (index >= skillDefinitions.Count)
            {
                frame.gameObject.SetActive(false);
                continue;
            }

            SkillDefinitionSO skillDefinition = skillDefinitions[index];
            progressBySkillId.TryGetValue(skillDefinition.SkillId, out SkillProgressData progressData);

            int currentLevel = progressData != null ? progressData.level : 1;
            int requiredExp = skillDefinition.GetRequiredExpForLevel(currentLevel, fallbackRequiredExp);
            int upgradeGoldCost = skillDefinition.GetUpgradeGoldCostForLevel(currentLevel, fallbackUpgradeGoldCost);
            int maxLevel = Mathf.Max(fallbackMaxLevel, skillDefinition.MaxPermanentLevel);

            frame.Refresh(new SkillFrameViewData(
                skillDefinition,
                progressData,
                requiredExp,
                upgradeGoldCost,
                maxLevel));
        }
    }

    void EnsureFrameCount(int requiredCount)
    {
        while (skillFrames.Count < requiredCount)
        {
            SkillFrame frame = Instantiate(skillFramePrefab, content);
            skillFrames.Add(frame);
        }
    }

    void BuildSkillDefinitionList()
    {
        skillDefinitions.Clear();

        IReadOnlyList<SkillDefinitionSO> definitions = skillManager.GetSkillDefinitions();
        foreach (SkillDefinitionSO skillDefinition in definitions)
        {
            if (skillDefinition != null)
            {
                skillDefinitions.Add(skillDefinition);
            }
        }
    }

    static Dictionary<int, SkillProgressData> BuildProgressLookup(UserSkillCollectionData userSkillCollectionData)
    {
        Dictionary<int, SkillProgressData> progressBySkillId = new();

        if (userSkillCollectionData?.skills == null)
        {
            return progressBySkillId;
        }

        foreach (SkillProgressData progressData in userSkillCollectionData.skills)
        {
            if (progressData != null)
            {
                progressBySkillId[progressData.skillId] = progressData;
            }
        }

        return progressBySkillId;
    }

    void EnsureSkillProgressManager()
    {
        if (skillProgressManager != null)
        {
            return;
        }

        skillProgressManager = FindFirstObjectByType<SkillProgressManager>();
        if (skillProgressManager != null)
        {
            return;
        }

        GameObject managerObject = new(nameof(SkillProgressManager));
        skillProgressManager = managerObject.AddComponent<SkillProgressManager>();
    }

    void CacheReferences()
    {
        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (skillProgressManager == null)
        {
            skillProgressManager = FindFirstObjectByType<SkillProgressManager>();
        }

        if (content == null)
        {
            content = transform;
        }
    }
}
