using System.Collections.Generic;
using UnityEngine;

public class DamageCheck : MonoBehaviour
{
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillDamageRuntimeCache damageRuntimeCache;

    public SkillDamageBlock[] skillDamageBlocks;

    readonly List<SkillManager.RuntimeSkillSlot> battleSlots = new();

    public void Refresh()
    {
        CacheReferences();
        ClearBlocks();

        if (skillManager == null || skillDamageBlocks == null || skillDamageBlocks.Length == 0)
        {
            return;
        }

        BuildBattleSlotList();

        if (battleSlots.Count == 0)
        {
            return;
        }

        battleSlots.Sort(CompareByDamageDescending);

        float totalDamage = damageRuntimeCache != null ? damageRuntimeCache.TotalDamage : 0f;
        int blockCount = Mathf.Min(skillDamageBlocks.Length, battleSlots.Count);

        for (int index = 0; index < blockCount; index++)
        {
            SkillDamageBlock block = skillDamageBlocks[index];
            SkillManager.RuntimeSkillSlot slot = battleSlots[index];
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

    void BuildBattleSlotList()
    {
        battleSlots.Clear();

        foreach (SkillManager.RuntimeSkillSlot slot in skillManager.RuntimeSkillSlots)
        {
            if (slot == null)
            {
                continue;
            }

            // Settlement reapplies account ownership and deactivates runtime slots.
            // Battle records survive until the next run, including hero starting skills
            // that the account does not own and selected skills that have not hit yet.
            bool hasBattleRecord = damageRuntimeCache != null
                && (damageRuntimeCache.GetDamage(slot.SkillId) > 0f
                    || damageRuntimeCache.GetChoiceCount(slot.SkillId) > 0);
            if (hasBattleRecord || (slot.IsUnlocked && slot.IsActive))
            {
                battleSlots.Add(slot);
            }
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
