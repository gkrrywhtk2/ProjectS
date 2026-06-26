using System.Collections.Generic;
using UnityEngine;

public class DamageCheck : MonoBehaviour
{
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillDamageRuntimeCache damageRuntimeCache;

    public SkillDamageBlock[] skillDamageBlocks;

    readonly List<SkillManager.RuntimeSkillSlot> activeSlots = new();

    public void Refresh()
    {
        CacheReferences();
        ClearBlocks();

        if (skillManager == null || skillDamageBlocks == null || skillDamageBlocks.Length == 0)
        {
            return;
        }

        BuildActiveSlotList();

        if (activeSlots.Count == 0)
        {
            return;
        }

        activeSlots.Sort(CompareByDamageDescending);

        float totalDamage = damageRuntimeCache != null ? damageRuntimeCache.TotalDamage : 0f;
        int blockCount = Mathf.Min(skillDamageBlocks.Length, activeSlots.Count);

        for (int index = 0; index < blockCount; index++)
        {
            SkillDamageBlock block = skillDamageBlocks[index];
            SkillManager.RuntimeSkillSlot slot = activeSlots[index];
            if (block == null || slot == null)
            {
                continue;
            }

            float damage = damageRuntimeCache != null
                ? damageRuntimeCache.GetDamage(slot.SkillId)
                : 0f;
            float percent = totalDamage > 0f ? damage / totalDamage : 0f;
            int choiceCount = damageRuntimeCache != null
                ? damageRuntimeCache.GetChoiceCount(slot.SkillId)
                : 0;

            block.SetData(slot.SkillDefinition, damage, percent, choiceCount);
        }
    }

    void BuildActiveSlotList()
    {
        activeSlots.Clear();

        foreach (SkillManager.RuntimeSkillSlot slot in skillManager.RuntimeSkillSlots)
        {
            if (slot == null || !slot.IsUnlocked || !slot.IsActive)
            {
                continue;
            }

            activeSlots.Add(slot);
        }
    }

    int CompareByDamageDescending(SkillManager.RuntimeSkillSlot left, SkillManager.RuntimeSkillSlot right)
    {
        float leftDamage = damageRuntimeCache != null ? damageRuntimeCache.GetDamage(left.SkillId) : 0f;
        float rightDamage = damageRuntimeCache != null ? damageRuntimeCache.GetDamage(right.SkillId) : 0f;
        int damageCompare = rightDamage.CompareTo(leftDamage);
        return damageCompare != 0 ? damageCompare : left.SkillId.CompareTo(right.SkillId);
    }

    void ClearBlocks()
    {
        if (skillDamageBlocks == null)
        {
            return;
        }

        foreach (SkillDamageBlock block in skillDamageBlocks)
        {
            block?.SetEmpty();
        }
    }

    void CacheReferences()
    {
        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (damageRuntimeCache == null)
        {
            damageRuntimeCache = SkillDamageRuntimeCache.Instance;
        }
    }
}
