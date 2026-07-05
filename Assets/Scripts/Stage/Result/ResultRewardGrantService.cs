using System.Collections.Generic;
using UnityEngine;

public class ResultRewardGrantService : MonoBehaviour
{
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private GameDataSaveManager gameDataSaveManager;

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
    }
}
