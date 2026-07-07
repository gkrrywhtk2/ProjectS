using System.Collections.Generic;
using UnityEngine;

public class ResultRewardGrantService : MonoBehaviour
{
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private GameDataSaveManager gameDataSaveManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;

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
            case RewardItemType.Energe:
                GrantEnerge(stack.Count);
                break;
            case RewardItemType.SkillPiece:
                GrantSkillPiece(stack.Item, stack.Count);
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
    }
}
