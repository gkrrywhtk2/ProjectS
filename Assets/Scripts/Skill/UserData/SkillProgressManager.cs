using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class SkillProgressManager : MonoBehaviour
{
    ISkillProgressDataStore dataStore;
    SkillProgressService progressService;
    bool isLoaded;
    bool hasInitializedLevelUnlocks;
    UserProfileManager profileManager;

    void OnEnable() => BindProfile();
    void Start() => BindProfile();
    void OnDisable()
    {
        if (profileManager != null) profileManager.ProfileChanged -= HandlePlayerProfileChanged;
    }

    void BindProfile()
    {
        profileManager ??= FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        if (profileManager == null) return;
        profileManager.ProfileChanged -= HandlePlayerProfileChanged;
        profileManager.ProfileChanged += HandlePlayerProfileChanged;
    }

    void HandlePlayerProfileChanged(UserProfileData profile)
    {
        if (BackendSession.UsesServerOnlyStorage) return;
        SkillManager skills = FindFirstObjectByType<SkillManager>(FindObjectsInactive.Include);
        if (skills == null) return;
        IReadOnlyList<SkillDefinitionSO> definitions = skills.GetSkillDefinitions();
        UserSkillCollectionData data = EnsureLoaded(definitions);
        skills.ApplyUserProgressOwnership(data);
        ApplyUnlockedMilestoneEffects(definitions, skills);
    }

    UserSkillCollectionData ApplyLocalLevelUnlocks(UserSkillCollectionData data,
        IEnumerable<SkillDefinitionSO> definitions)
    {
        if (BackendSession.UsesServerOnlyStorage || definitions == null) return data;
        BindProfile();
        int level = profileManager != null ? profileManager.Level : 1;
        int[] unlocked = progressService.ApplyPlayerLevelUnlocks(definitions, level);
        if (hasInitializedLevelUnlocks) MarkNewlyUnlocked(unlocked);
        hasInitializedLevelUnlocks = true;
        return data;
    }

    public void MarkNewlyUnlocked(IEnumerable<int> skillIds)
    {
        if (skillIds == null) return;
        foreach (int id in skillIds)
            if (PlayerContentAccess.IsSkillReleased(id)) SkillUnlockNotifications.MarkNew(id);
    }

    internal void ApplyPlayerLevelUnlocksForTest(int playerLevel)
    {
        if (!Application.isPlaying || (!Application.isEditor && !Debug.isDebugBuild))
            return;

        SkillManager skills = FindFirstObjectByType<SkillManager>(FindObjectsInactive.Include);
        if (skills == null)
            return;

        IReadOnlyList<SkillDefinitionSO> definitions = skills.GetSkillDefinitions();
        UserSkillCollectionData data = EnsureLoaded(definitions);
        // Preview level-based unlocks in the live cache even in a server-owned session.
        // Authoritative server snapshots can replace these test changes later.
        int[] unlocked = progressService.ApplyPlayerLevelUnlocks(definitions, playerLevel);
        MarkNewlyUnlocked(unlocked);
        skills.ApplyUserProgressOwnership(data);
        ApplyUnlockedMilestoneEffects(definitions, skills);
    }

    public bool HasUnsavedChanges => progressService != null && progressService.HasUnsavedChanges;

    void Awake()
    {
        EnsureService();
    }

    public UserSkillCollectionData EnsureLoaded(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        EnsureService();

        if (!isLoaded && TryApplyServerOnlySnapshot(skillDefinitions))
        {
            return progressService.CurrentData;
        }

        if (!isLoaded)
        {
            UserSkillCollectionData loadedData = progressService.Load(skillDefinitions);
            isLoaded = true;
            return ApplyLocalLevelUnlocks(loadedData, skillDefinitions);
        }

        return ApplyLocalLevelUnlocks(progressService.LoadAndInitialize(skillDefinitions), skillDefinitions);
    }

    public async Task<UserSkillCollectionData> EnsureLoadedAsync(
        IEnumerable<SkillDefinitionSO> skillDefinitions,
        CancellationToken cancellationToken = default)
    {
        EnsureService();

        if (!isLoaded && TryApplyServerOnlySnapshot(skillDefinitions))
        {
            return progressService.CurrentData;
        }

        if (!isLoaded)
        {
            UserSkillCollectionData loadedData = await progressService.LoadAsync(skillDefinitions, cancellationToken);
            isLoaded = true;
            return ApplyLocalLevelUnlocks(loadedData, skillDefinitions);
        }

        return ApplyLocalLevelUnlocks(progressService.LoadAndInitialize(skillDefinitions), skillDefinitions);
    }

    public UserSkillCollectionData Load(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        EnsureService();

        if (BackendSession.UsesServerOnlyStorage)
        {
            TryApplyServerOnlySnapshot(skillDefinitions);
            return progressService.CurrentData;
        }

        UserSkillCollectionData data = progressService.Load(skillDefinitions);
        isLoaded = true;
        return data;
    }

    public async Task<UserSkillCollectionData> LoadAsync(
        IEnumerable<SkillDefinitionSO> skillDefinitions,
        CancellationToken cancellationToken = default)
    {
        EnsureService();

        if (BackendSession.UsesServerOnlyStorage)
        {
            TryApplyServerOnlySnapshot(skillDefinitions);
            return progressService.CurrentData;
        }

        UserSkillCollectionData data = await progressService.LoadAsync(skillDefinitions, cancellationToken);
        isLoaded = true;
        return data;
    }

    public void Save(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        EnsureLoaded(skillDefinitions);
        progressService.Save();
    }

    public async Task SaveAsync(
        IEnumerable<SkillDefinitionSO> skillDefinitions,
        CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(skillDefinitions, cancellationToken);
        await progressService.SaveAsync(cancellationToken);
    }

    public void ApplyAuthoritativeSkillSnapshot(
        RemoteSkillState remoteSkills,
        IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        if (remoteSkills == null)
        {
            throw new System.ArgumentNullException(nameof(remoteSkills));
        }

        EnsureService();
        progressService.ApplyAuthoritative(
            RemoteEconomyProjection.CreateAuthoritativeSkillCollection(remoteSkills),
            skillDefinitions);
        isLoaded = true;
    }

    public void SetDataStore(ISkillProgressDataStore nextDataStore)
    {
        dataStore = nextDataStore;
        if (dataStore == null && !BackendSession.UsesServerOnlyStorage)
        {
            dataStore = new LocalSkillProgressDataStore();
        }

        progressService = new SkillProgressService(dataStore);
        isLoaded = false;
        hasInitializedLevelUnlocks = false;
    }

    public UserSkillCollectionData ResetToInitialState(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        EnsureService();
        return progressService.ResetToInitialState(skillDefinitions);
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

    public bool TrySetProgress(
        IEnumerable<SkillDefinitionSO> skillDefinitions,
        int skillId,
        bool isOwned,
        int level,
        int exp)
    {
        EnsureLoaded(skillDefinitions);
        bool changed = progressService.TrySetProgress(skillDefinitions, skillId, isOwned, level, exp);
        if (changed)
        {
            ProfileIconUnlockProgressNotifier.Notify(ProfileIconUnlockType.SkillLevel, skillId);
        }

        return changed;
    }

    public int UnlockAllSkills(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        EnsureLoaded(skillDefinitions);
        return progressService.UnlockAllSkills(skillDefinitions);
    }

    [ContextMenu("Unlock All Skills For Test")]
    public void UnlockAllSkillsForTest()
    {
        SkillManager skillManager = FindFirstObjectByType<SkillManager>();
        if (skillManager == null)
        {
            Debug.LogWarning("[SkillProgressManager] SkillManager reference is missing.", this);
            return;
        }

        IReadOnlyList<SkillDefinitionSO> skillDefinitions = skillManager.GetSkillDefinitions();
        int changedCount = UnlockAllSkills(skillDefinitions);
        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Skills);
        UserSkillCollectionData userSkillData = EnsureLoaded(skillDefinitions);
        skillManager.ApplyUserProgressOwnership(userSkillData);
        ApplyUnlockedMilestoneEffects(skillDefinitions, skillManager);

        SkillPage skillPage = FindFirstObjectByType<SkillPage>(FindObjectsInactive.Include);
        skillPage?.Refresh();

        Debug.Log($"[SkillProgressManager] Unlocked all skills for test. Changed: {changedCount}", this);
    }

    public bool TryUpgrade(IEnumerable<SkillDefinitionSO> skillDefinitions, int skillId, int requiredExp, int maxLevel)
    {
        EnsureLoaded(skillDefinitions);
        bool upgraded = progressService.TryUpgrade(skillDefinitions, skillId, requiredExp, maxLevel);
        if (upgraded)
        {
            ProfileIconUnlockProgressNotifier.Notify(ProfileIconUnlockType.SkillLevel, skillId);
        }

        return upgraded;
    }

    public void ApplyUnlockedMilestoneEffects(
        IEnumerable<SkillDefinitionSO> skillDefinitions,
        SkillManager skillManager)
    {
        if (skillManager == null || skillDefinitions == null)
        {
            return;
        }

        List<SkillDefinitionSO> skillDefinitionSnapshot = new(skillDefinitions);
        UserSkillCollectionData data = EnsureLoaded(skillDefinitionSnapshot);
        if (data == null)
        {
            return;
        }

        ResetPermanentEffects(skillDefinitionSnapshot, skillManager);

        foreach (SkillDefinitionSO skillDefinition in skillDefinitionSnapshot)
        {
            if (skillDefinition == null)
            {
                continue;
            }

            SkillProgressData progressData = FindProgressData(data, skillDefinition.SkillId);
            if (progressData == null || !progressData.isOwned)
            {
                continue;
            }

            ISkillRuntimeManager runtimeManager = FindRuntimeManager(skillManager, skillDefinition.SkillId);
            IReadOnlyList<SkillMilestoneDefinition> milestones = skillDefinition.Milestones;
            if (milestones == null)
            {
                continue;
            }

            List<SkillMilestoneDefinition> milestoneSnapshot = new(milestones);
            foreach (SkillMilestoneDefinition milestone in milestoneSnapshot)
            {
                if (milestone == null || milestone.Effect == null)
                {
                    continue;
                }

                if (progressData.level >= milestone.UnlockLevel)
                {
                    milestone.Effect.Apply(runtimeManager);
                }
            }
        }
    }

    static void ResetPermanentEffects(IEnumerable<SkillDefinitionSO> skillDefinitions, SkillManager skillManager)
    {
        PermanentFlagRegistry.Clear();

        GlobalStat globalStat = FindFirstObjectByType<GlobalStat>();
        globalStat?.ResetPermanentBonusStats();

        foreach (SkillDefinitionSO skillDefinition in skillDefinitions)
        {
            if (skillDefinition == null)
            {
                continue;
            }

            if (FindRuntimeManager(skillManager, skillDefinition.SkillId) is ISkillPermanentEffectReceiver receiver)
            {
                receiver.ResetPermanentEffects();
            }
        }
    }

    static ISkillRuntimeManager FindRuntimeManager(SkillManager skillManager, int skillId)
    {
        if (skillManager == null)
        {
            return null;
        }

        List<SkillManager.RuntimeSkillSlot> runtimeSlotSnapshot = new(skillManager.RuntimeSkillSlots);
        foreach (SkillManager.RuntimeSkillSlot slot in runtimeSlotSnapshot)
        {
            if (slot == null || slot.SkillId != skillId)
            {
                continue;
            }

            return slot.TryGetRuntimeManager(out ISkillRuntimeManager runtimeManager)
                ? runtimeManager
                : null;
        }

        return null;
    }

    static SkillProgressData FindProgressData(UserSkillCollectionData data, int skillId)
    {
        if (data?.skills == null)
        {
            return null;
        }

        foreach (SkillProgressData progressData in data.skills)
        {
            if (progressData != null && progressData.skillId == skillId)
            {
                return progressData;
            }
        }

        return null;
    }

    void EnsureService()
    {
        if (dataStore == null && !BackendSession.UsesServerOnlyStorage)
        {
            dataStore = new LocalSkillProgressDataStore();
        }

        progressService ??= new SkillProgressService(dataStore);
    }

    bool TryApplyServerOnlySnapshot(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        if (!BackendSession.UsesServerOnlyStorage)
        {
            return false;
        }

        if (isLoaded)
        {
            return true;
        }

        RemoteSkillState skills = BackendSession.GetServerOnlyEconomySnapshotOrThrow().skills;
        if (skills == null)
        {
            throw new System.InvalidOperationException(
                "The server-only startup snapshot is missing its skill aggregate.");
        }

        ApplyAuthoritativeSkillSnapshot(skills, skillDefinitions);
        return true;
    }
}
