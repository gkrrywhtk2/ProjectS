using System.Collections.Generic;
using UnityEngine;

public class ResultRewardGrantService : MonoBehaviour
{
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private GameDataSaveManager gameDataSaveManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private RuneManager runeManager;

    public void Grant(IReadOnlyList<RewardItemStack> rewards)
    {
        CacheReferences();

        if (rewards == null)
        {
            return;
        }

        for (int i = 0; i < rewards.Count; i++)
        {
            Grant(rewards[i]);
        }

        gameDataSaveManager?.SaveAll();
    }

    private void Grant(RewardItemStack stack)
    {
        if (!stack.IsValid)
        {
            return;
        }

        switch (stack.Item.ItemType)
        {
            case RewardItemType.Gold:
                GrantGold(stack.Count);
                break;
            case RewardItemType.Gem:
                GrantGem(stack.Count);
                break;
            case RewardItemType.Energe:
                GrantEnerge(stack.Count);
                break;
            case RewardItemType.SkillPiece:
                GrantSkillPiece(stack.Item, stack.Count);
                break;
            case RewardItemType.Rune:
                GrantRune(stack.Item, stack.Count);
                break;
            case RewardItemType.DungeonKey:
                GrantDungeonKey(stack.Count);
                break;
            default:
                Debug.LogWarning($"[ResultRewardGrantService] Unsupported reward type: {stack.Item.ItemType}", this);
                break;
        }
    }

    private void GrantGold(int count)
    {
        if (currencyManager == null)
        {
            Debug.LogWarning("[ResultRewardGrantService] CurrencyManager reference is missing.", this);
            return;
        }

        currencyManager.AddGold(count);
    }

    private void GrantGem(int count)
    {
        if (currencyManager == null)
        {
            Debug.LogWarning("[ResultRewardGrantService] CurrencyManager reference is missing.", this);
            return;
        }

        currencyManager.AddGem(count);
    }

    private void GrantEnerge(int count)
    {
        if (currencyManager == null)
        {
            Debug.LogWarning("[ResultRewardGrantService] CurrencyManager reference is missing.", this);
            return;
        }

        currencyManager.AddEnerge(count);
    }

    private void GrantSkillPiece(RewardItemData item, int count)
    {
        if (item == null || item.SkillDefinition == null)
        {
            Debug.LogWarning("[ResultRewardGrantService] SkillPiece reward is missing SkillDefinition.", this);
            return;
        }

        if (skillProgressManager == null)
        {
            Debug.LogWarning("[ResultRewardGrantService] SkillProgressManager reference is missing.", this);
            return;
        }

        skillProgressManager.TryAddExp(
            GetSkillDefinitionsForReward(item),
            item.SkillDefinition.SkillId,
            count);
    }

    private void GrantRune(RewardItemData item, int count)
    {
        if (item == null || item.RuneData == null)
        {
            Debug.LogWarning("[ResultRewardGrantService] Rune reward is missing RuneData.", this);
            return;
        }

        if (runeManager == null)
        {
            Debug.LogWarning("[ResultRewardGrantService] RuneManager reference is missing.", this);
            return;
        }

        int grantedCount = 0;
        for (int i = 0; i < count; i++)
        {
            if (runeManager.TryAddRuneToInventory(item.RuneData))
            {
                grantedCount++;
            }
        }

        int overflowCount = count - grantedCount;
        if (overflowCount > 0)
        {
            Debug.LogWarning($"[ResultRewardGrantService] Rune inventory is full. RuneId: {item.RuneData.RuneId}, OverflowCount: {overflowCount}. Mailbox fallback is not implemented yet.", this);
        }
    }

    private void GrantDungeonKey(int count)
    {
        if (currencyManager == null)
        {
            Debug.LogWarning("[ResultRewardGrantService] CurrencyManager reference is missing.", this);
            return;
        }

        currencyManager.AddDungeonKey(count);
    }

    private IEnumerable<SkillDefinitionSO> GetSkillDefinitionsForReward(RewardItemData item)
    {
        if (skillManager != null)
        {
            return skillManager.GetSkillDefinitions();
        }

        return new[] { item.SkillDefinition };
    }

    private void CacheReferences()
    {
        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        if (gameDataSaveManager == null)
        {
            gameDataSaveManager = FindFirstObjectByType<GameDataSaveManager>();
        }

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (skillProgressManager == null)
        {
            skillProgressManager = FindFirstObjectByType<SkillProgressManager>();
        }

        if (skillProgressManager == null)
        {
            GameObject managerObject = new GameObject(nameof(SkillProgressManager));
            skillProgressManager = managerObject.AddComponent<SkillProgressManager>();
        }

        if (runeManager == null)
        {
            runeManager = FindFirstObjectByType<RuneManager>();
        }
    }
}
