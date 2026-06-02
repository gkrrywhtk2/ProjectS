using System.Collections.Generic;
using UnityEngine;

public class SkillProgressManager : MonoBehaviour
{
    ISkillProgressDataStore dataStore;
    SkillProgressService progressService;
    bool isLoaded;

    public bool HasUnsavedChanges => progressService != null && progressService.HasUnsavedChanges;

    void Awake()
    {
        EnsureService();
    }

    public UserSkillCollectionData EnsureLoaded(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        EnsureService();

        if (!isLoaded)
        {
            UserSkillCollectionData loadedData = progressService.Load(skillDefinitions);
            isLoaded = true;
            return loadedData;
        }

        return progressService.LoadAndInitialize(skillDefinitions);
    }

    public UserSkillCollectionData Load(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        EnsureService();
        UserSkillCollectionData data = progressService.Load(skillDefinitions);
        isLoaded = true;
        return data;
    }

    public void Save(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        EnsureLoaded(skillDefinitions);
        progressService.Save();
    }

    public SkillProgressData GetProgress(IEnumerable<SkillDefinitionSO> skillDefinitions, int skillId)
    {
        EnsureLoaded(skillDefinitions);
        return progressService.GetProgress(skillDefinitions, skillId);
    }

    public bool TryAddExp(IEnumerable<SkillDefinitionSO> skillDefinitions, int skillId, int amount)
    {
        EnsureLoaded(skillDefinitions);
        return progressService.TryAddExp(skillDefinitions, skillId, amount);
    }

    public bool TrySetOwned(IEnumerable<SkillDefinitionSO> skillDefinitions, int skillId, bool isOwned)
    {
        EnsureLoaded(skillDefinitions);
        return progressService.TrySetOwned(skillDefinitions, skillId, isOwned);
    }

    public bool TryUpgrade(IEnumerable<SkillDefinitionSO> skillDefinitions, int skillId, int requiredExp, int maxLevel)
    {
        EnsureLoaded(skillDefinitions);
        return progressService.TryUpgrade(skillDefinitions, skillId, requiredExp, maxLevel);
    }

    void EnsureService()
    {
        dataStore ??= new LocalSkillProgressDataStore();
        progressService ??= new SkillProgressService(dataStore);
    }
}
