using System.Collections.Generic;
using UnityEngine;

public class ResultRewardGrantService : MonoBehaviour
{
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private RuneManager runeManager;

    public bool CanGrant(IReadOnlyList<RewardItemStack> rewards)
    {
        // A server-only player may only receive a reward through the command
        // that established its source (stage settlement, reward-box claim,
        // and later shop/daily-deal commands). Letting a presentation object
        // mutate CurrencyManager here would recreate a local source of truth.
        if (BackendSession.UsesServerOnlyStorage)
        {
            Debug.LogWarning(
                "[ResultRewardGrantService] Local reward grant is blocked for SERVER_ONLY_V1. Use a server command.",
                this);
            return false;
        }

        CacheReferences();

        if (rewards == null)
        {
            return false;
        }

        bool hasValidReward = false;
        List<RuneData> runesToGrant = new();
        for (int i = 0; i < rewards.Count; i++)
        {
            RewardItemStack stack = rewards[i];
            if (!stack.IsValid)
            {
                Debug.LogWarning("[ResultRewardGrantService] Reward list contains an invalid stack.", this);
                return false;
            }

            hasValidReward = true;
            switch (stack.Item.ItemType)
            {
                case RewardItemType.Gold:
                case RewardItemType.Gem:
                case RewardItemType.Energe:
                case RewardItemType.DungeonKey:
                    if (currencyManager == null)
                    {
                        Debug.LogWarning("[ResultRewardGrantService] CurrencyManager reference is missing.", this);
                        return false;
                    }

                    break;
                case RewardItemType.SkillPiece:
                    if (stack.Item.SkillDefinition == null || skillProgressManager == null)
                    {
                        Debug.LogWarning("[ResultRewardGrantService] SkillPiece reward cannot be granted because its definition or progress manager is missing.", this);
                        return false;
                    }

                    break;
                case RewardItemType.Rune:
                    if (stack.Item.RuneData == null || runeManager == null)
                    {
                        Debug.LogWarning("[ResultRewardGrantService] Rune reward cannot be granted because its definition or inventory manager is missing.", this);
                        return false;
                    }

                    for (int count = 0; count < stack.Count; count++)
                    {
                        runesToGrant.Add(stack.Item.RuneData);
                    }

                    break;
                default:
                    Debug.LogWarning($"[ResultRewardGrantService] Unsupported reward type: {stack.Item.ItemType}", this);
                    return false;
            }
        }

        if (!hasValidReward)
        {
            return false;
        }

        return runeManager == null || runeManager.CanAddRunesToInventory(runesToGrant);
    }

    public bool TryGrant(IReadOnlyList<RewardItemStack> rewards)
    {
        if (!CanGrant(rewards))
        {
            return false;
        }

        for (int i = 0; i < rewards.Count; i++)
        {
            Grant(rewards[i]);
        }

        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.All);
        return true;
    }

    public void Grant(IReadOnlyList<RewardItemStack> rewards)
    {
        TryGrant(rewards);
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
