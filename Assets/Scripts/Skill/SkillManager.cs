using System;
using System.Collections.Generic;
using UnityEngine;

public class SkillManager : MonoBehaviour
{
    struct InitialRuntimeSkillSlotState
    {
        public int SkillId { get; }
        public bool IsUnlocked { get; }

        public InitialRuntimeSkillSlotState(int skillId, bool isUnlocked)
        {
            SkillId = skillId;
            IsUnlocked = isUnlocked;
        }
    }

    [Serializable]
    public class RuntimeSkillSlot
    {
        [SerializeField] private SkillDefinitionSO skillDefinition;
        [SerializeField] private int skillId;
        [SerializeField] private MonoBehaviour runtimeManager;
        [SerializeField] private bool isUnlocked;
        [SerializeField] private bool isActive;
        [NonSerialized] bool isHeroStartingSkill;

        public SkillDefinitionSO SkillDefinition => skillDefinition;
        public int SkillId => skillDefinition != null ? skillDefinition.SkillId : skillId;
        public MonoBehaviour RuntimeManagerComponent => runtimeManager;
        public bool IsUnlocked => isUnlocked || isHeroStartingSkill;
        public bool IsCommonUnlocked => isUnlocked;
        public bool IsHeroStartingSkill => isHeroStartingSkill;
        public bool IsActive => isActive;

        public bool TryGetRuntimeManager(out ISkillRuntimeManager skillRuntimeManager)
        {
            skillRuntimeManager = runtimeManager as ISkillRuntimeManager;
            return skillRuntimeManager != null;
        }

        public void SetUnlocked(bool value)
        {
            isUnlocked = value;
            if (!IsUnlocked)
            {
                isActive = false;
            }
        }

        public void SetActive(bool value)
        {
            isActive = value;
        }

        public void SetState(bool unlocked, bool active)
        {
            isHeroStartingSkill = false;
            isUnlocked = unlocked;
            isActive = unlocked && active;
        }

        public void SetHeroStartingSkill()
        {
            isHeroStartingSkill = true;
            isActive = true;
        }
    }

    [Header("Runtime Skills")]
    [SerializeField] private List<RuntimeSkillSlot> runtimeSkillSlots = new();

    readonly List<ISkillRuntimeManager> unlockedRuntimeManagers = new();
    readonly List<SkillDefinitionSO> skillDefinitions = new();
    readonly List<InitialRuntimeSkillSlotState> initialSlotStates = new();

    public IReadOnlyList<RuntimeSkillSlot> RuntimeSkillSlots => runtimeSkillSlots;
    bool trainingLoadout;
    UserSkillCollectionData deferredOwnership;

    public void BeginTrainingLoadout()
    {
        trainingLoadout = true;
        foreach (var slot in runtimeSkillSlots)
        {
            if (slot == null) continue;
            int id = slot.SkillId;
            slot.SetState(id == 0 || id == 3 || id == 5 || id == 6, id == 0);
            if (slot.RuntimeManagerComponent is ISkillPermanentEffectReceiver receiver) receiver.ResetPermanentEffects();
        }
        ApplyAllSlotStates();
    }

    public void EndTrainingLoadout(bool restoreOwnership = true)
    {
        trainingLoadout = false;
        if (!restoreOwnership) deferredOwnership = null;
        if (deferredOwnership != null)
        { var latest = deferredOwnership; deferredOwnership = null; ApplyUserProgressOwnership(latest); }
        else ResetToBaseUnlockedInactiveState();
    }

    void Awake()
    {
        CaptureInitialSlotStates();
        ApplyAllSlotStates();
    }

    void OnValidate()
    {
        ApplyAllSlotStates();
    }

    public IReadOnlyList<ISkillRuntimeManager> GetUnlockedRuntimeManagers()
    {
        unlockedRuntimeManagers.Clear();

        foreach (RuntimeSkillSlot slot in runtimeSkillSlots)
        {
            if (slot == null || !slot.IsUnlocked)
            {
                continue;
            }

            if (slot.TryGetRuntimeManager(out ISkillRuntimeManager runtimeManager))
            {
                unlockedRuntimeManagers.Add(runtimeManager);
            }
        }

        return unlockedRuntimeManagers;
    }

    public IReadOnlyList<SkillDefinitionSO> GetSkillDefinitions()
    {
        skillDefinitions.Clear();

        foreach (RuntimeSkillSlot slot in runtimeSkillSlots)
        {
            if (slot == null || slot.SkillDefinition == null || !slot.SkillDefinition.IsReleased)
            {
                continue;
            }

            skillDefinitions.Add(slot.SkillDefinition);
        }

        return skillDefinitions;
    }

    [ContextMenu("Log Active Skill Slots")]
    public void LogActiveSkillSlots()
    {
        int activeCount = 0;

        foreach (RuntimeSkillSlot slot in runtimeSkillSlots)
        {
            if (slot == null || !slot.IsUnlocked || !slot.IsActive)
            {
                continue;
            }

            activeCount++;
            string skillName = slot.SkillDefinition != null
                ? slot.SkillDefinition.name
                : "Missing SkillDefinition";

            Debug.Log(
                $"[SkillManager] Active Skill {activeCount}: skillId={slot.SkillId}, definition={skillName}",
                this);
        }

        if (activeCount == 0)
        {
            Debug.Log("[SkillManager] Active Skill Slots: 0", this);
            return;
        }

        Debug.Log($"[SkillManager] Active Skill Slots: {activeCount}", this);
    }

    public bool RegisterSkill(RuntimeSkillSlot slot)
    {
        if (slot == null)
        {
            Debug.LogWarning("[SkillManager] Cannot register a null skill slot.", this);
            return false;
        }

        if (!slot.TryGetRuntimeManager(out ISkillRuntimeManager runtimeManager))
        {
            Debug.LogWarning("[SkillManager] Skill slot runtimeManager must implement ISkillRuntimeManager.", this);
            return false;
        }

        if (FindSlot(slot.SkillId) != null)
        {
            Debug.LogWarning($"[SkillManager] SkillId {slot.SkillId} is already registered.", this);
            return false;
        }

        runtimeSkillSlots.Add(slot);
        ApplySlotState(slot, runtimeManager);
        return true;
    }

    public bool UnlockSkill(int skillId)
    {
        RuntimeSkillSlot slot = FindSlot(skillId);
        if (slot == null)
        {
            Debug.LogWarning($"[SkillManager] Missing skill slot for skillId {skillId}.", this);
            return false;
        }

        slot.SetUnlocked(true);
        ApplySlotState(slot);
        return true;
    }

    public bool LockSkill(int skillId)
    {
        RuntimeSkillSlot slot = FindSlot(skillId);
        if (slot == null)
        {
            Debug.LogWarning($"[SkillManager] Missing skill slot for skillId {skillId}.", this);
            return false;
        }

        slot.SetUnlocked(false);
        ApplySlotState(slot);
        return true;
    }

    public bool SetSkillActive(int skillId, bool isActive)
    {
        RuntimeSkillSlot slot = FindSlot(skillId);
        if (slot == null)
        {
            Debug.LogWarning($"[SkillManager] Missing skill slot for skillId {skillId}.", this);
            return false;
        }

        if (isActive && !slot.IsUnlocked)
        {
            Debug.LogWarning($"[SkillManager] Cannot activate locked skillId {skillId}.", this);
            return false;
        }

        slot.SetActive(isActive);
        ApplySlotState(slot);
        return true;
    }

    public bool PrepareOnlySkillAcquireCandidateForTest(int skillId)
    {
        RuntimeSkillSlot targetSlot = FindSlot(skillId);
        if (targetSlot == null)
        {
            Debug.LogWarning($"[SkillManager] Missing skill slot for test skillId {skillId}.", this);
            return false;
        }

        foreach (RuntimeSkillSlot slot in runtimeSkillSlots)
        {
            if (slot == null)
            {
                continue;
            }

            slot.SetState(true, false);
        }

        ApplyAllSlotStates();
        Debug.Log($"[SkillManager] Prepared skill choice test for skillId {skillId}.", this);
        return true;
    }

    public bool IsSkillUnlocked(int skillId)
    {
        RuntimeSkillSlot slot = FindSlot(skillId);
        return slot != null && slot.IsUnlocked;
    }

    public bool IsSkillCommonUnlocked(int skillId) => FindSlot(skillId)?.IsCommonUnlocked == true;

    public bool IsSkillActive(int skillId)
    {
        RuntimeSkillSlot slot = FindSlot(skillId);
        return slot != null && slot.IsUnlocked && slot.IsActive;
    }

    public int GetActiveSkillCount()
    {
        int activeCount = 0;
        foreach (RuntimeSkillSlot slot in runtimeSkillSlots)
        {
            if (slot != null && slot.IsUnlocked && slot.IsActive)
            {
                activeCount++;
            }
        }

        return activeCount;
    }

    public ISkillRuntimeManager FindRuntimeManager(int skillId)
    {
        RuntimeSkillSlot slot = FindSlot(skillId);
        if (slot == null)
        {
            return null;
        }

        if (!slot.IsUnlocked)
        {
            return null;
        }

        return slot.TryGetRuntimeManager(out ISkillRuntimeManager runtimeManager)
            ? runtimeManager
            : null;
    }

    public SkillDefinitionSO FindSkillDefinition(int skillId)
    {
        RuntimeSkillSlot slot = FindSlot(skillId);
        return slot != null ? slot.SkillDefinition : null;
    }

    public void ApplyStartingSkills(IReadOnlyList<HeroStartingSkillState> startingSkills)
    {
        ResetToBaseUnlockedInactiveState();

        if (startingSkills != null)
        {
            foreach (HeroStartingSkillState startingSkill in startingSkills)
            {
                RuntimeSkillSlot slot = FindSlot(startingSkill.SkillId);
                if (slot == null)
                {
                    Debug.LogWarning($"[SkillManager] Missing starting skill slot for skillId {startingSkill.SkillId}.", this);
                    continue;
                }

                slot.SetHeroStartingSkill();
            }
        }

        ApplyAllSlotStates();
    }

    public void ApplyUserProgressOwnership(UserSkillCollectionData userSkillCollectionData)
    {
        if (trainingLoadout) { deferredOwnership = userSkillCollectionData; return; }
        if (userSkillCollectionData == null || userSkillCollectionData.skills == null)
        {
            return;
        }

        foreach (RuntimeSkillSlot slot in runtimeSkillSlots)
        {
            if (slot == null)
            {
                continue;
            }

            SkillProgressData progressData = FindProgressData(userSkillCollectionData, slot.SkillId);
            slot.SetState(progressData != null && progressData.isOwned, false);
        }

        CaptureInitialSlotStates();
        ApplyAllSlotStates();
    }

    public void ResetToBaseUnlockedInactiveState()
    {
        if (initialSlotStates.Count == 0)
        {
            CaptureInitialSlotStates();
        }

        foreach (RuntimeSkillSlot slot in runtimeSkillSlots)
        {
            if (slot == null)
            {
                continue;
            }

            slot.SetState(GetInitialUnlockedState(slot.SkillId), false);
        }

        ApplyAllSlotStates();
    }

    RuntimeSkillSlot FindSlot(int skillId)
    {
        foreach (RuntimeSkillSlot slot in runtimeSkillSlots)
        {
            if (slot != null && slot.SkillId == skillId)
            {
                return slot;
            }
        }

        return null;
    }

    void ApplyAllSlotStates()
    {
        foreach (RuntimeSkillSlot slot in runtimeSkillSlots)
        {
            ApplySlotState(slot);
        }
    }

    void ApplySlotState(RuntimeSkillSlot slot)
    {
        if (slot == null)
        {
            return;
        }

        if (!slot.TryGetRuntimeManager(out ISkillRuntimeManager runtimeManager))
        {
            if (slot.RuntimeManagerComponent != null)
            {
                Debug.LogWarning(
                    $"[SkillManager] {slot.RuntimeManagerComponent.name} does not implement ISkillRuntimeManager.",
                    slot.RuntimeManagerComponent);
            }

            return;
        }

        ApplySlotState(slot, runtimeManager);
    }

    void ApplySlotState(RuntimeSkillSlot slot, ISkillRuntimeManager runtimeManager)
    {
        bool shouldBeActive = slot.IsUnlocked && slot.IsActive;
        runtimeManager.SetActive(shouldBeActive);
    }

    void CaptureInitialSlotStates()
    {
        initialSlotStates.Clear();

        foreach (RuntimeSkillSlot slot in runtimeSkillSlots)
        {
            if (slot == null)
            {
                continue;
            }

            initialSlotStates.Add(new InitialRuntimeSkillSlotState(slot.SkillId, slot.IsCommonUnlocked));
        }
    }

    bool GetInitialUnlockedState(int skillId)
    {
        foreach (InitialRuntimeSkillSlotState initialState in initialSlotStates)
        {
            if (initialState.SkillId == skillId)
            {
                return initialState.IsUnlocked;
            }
        }

        return false;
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

}
