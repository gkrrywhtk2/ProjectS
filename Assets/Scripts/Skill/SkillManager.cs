using System;
using System.Collections.Generic;
using UnityEngine;

public class SkillManager : MonoBehaviour
{
    [Serializable]
    public class RuntimeSkillSlot
    {
        [SerializeField] private SkillDefinitionSO skillDefinition;
        [SerializeField] private int skillId;
        [SerializeField] private MonoBehaviour runtimeManager;
        [SerializeField] private bool isUnlocked;
        [SerializeField] private bool isActive;

        public SkillDefinitionSO SkillDefinition => skillDefinition;
        public int SkillId => skillDefinition != null ? skillDefinition.SkillId : skillId;
        public MonoBehaviour RuntimeManagerComponent => runtimeManager;
        public bool IsUnlocked => isUnlocked;
        public bool IsActive => isActive;

        public bool TryGetRuntimeManager(out ISkillRuntimeManager skillRuntimeManager)
        {
            skillRuntimeManager = runtimeManager as ISkillRuntimeManager;
            return skillRuntimeManager != null;
        }

        public void SetUnlocked(bool value)
        {
            isUnlocked = value;
            if (!isUnlocked)
            {
                isActive = false;
            }
        }

        public void SetActive(bool value)
        {
            isActive = value;
        }
    }

    [Header("Runtime Skills")]
    [SerializeField] private List<RuntimeSkillSlot> runtimeSkillSlots = new();

    readonly List<ISkillRuntimeManager> unlockedRuntimeManagers = new();

    public IReadOnlyList<RuntimeSkillSlot> RuntimeSkillSlots => runtimeSkillSlots;

    void Awake()
    {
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

    public bool IsSkillUnlocked(int skillId)
    {
        RuntimeSkillSlot slot = FindSlot(skillId);
        return slot != null && slot.IsUnlocked;
    }

    public bool IsSkillActive(int skillId)
    {
        RuntimeSkillSlot slot = FindSlot(skillId);
        return slot != null && slot.IsUnlocked && slot.IsActive;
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
}
