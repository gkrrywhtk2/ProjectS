using System.Collections.Generic;
using UnityEngine;

public class ResultRewardGrantService : MonoBehaviour
{
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private RuneManager runeManager;
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroProgressManager heroProgressManager;

    public bool CanGrant(IReadOnlyList<RewardItemStack> rewards, bool logWarnings = true)
    {
        CacheReferences();

        if (rewards == null)
        {
            return false;
        }

        bool hasValidReward = false;
        List<RuneData> runesToGrant = new();
        Dictionary<string, long> heroExpToGrant = new();
        Dictionary<int, long> skillExpToGrant = null;
        for (int i = 0; i < rewards.Count; i++)
        {
            RewardItemStack stack = rewards[i];
            if (!stack.IsValid)
            {
                if (logWarnings) Debug.LogWarning("[ResultRewardGrantService] Reward list contains an invalid stack.", this);
                return false;
            }

            hasValidReward = true;
            switch (stack.Item.ItemType)
            {
                case RewardItemType.Gold:
                case RewardItemType.Energe:
                case RewardItemType.DungeonKey:
                case RewardItemType.NormalKey:
                case RewardItemType.EpicKey:
                    if (currencyManager == null)
                    {
                        if (logWarnings) Debug.LogWarning("[ResultRewardGrantService] CurrencyManager reference is missing.", this);
                        return false;
                    }

                    break;
                case RewardItemType.Gem:
                    // Until the server has a command for each reward source,
                    // do not claim a mixed reward or report success after a
                    // locally suppressed gem grant.
                    if (currencyManager == null || BackendSession.UsesServerOwnedGem)
                    {
                        if (logWarnings) Debug.LogWarning("[ResultRewardGrantService] Gem reward is not available in the server-owned test mode.", this);
                        return false;
                    }
                    break;
                case RewardItemType.SkillPiece:
                    if (stack.Item.SkillDefinition == null || skillProgressManager == null)
                    {
                        if (logWarnings) Debug.LogWarning("[ResultRewardGrantService] SkillPiece reward cannot be granted because its definition or progress manager is missing.", this);
                        return false;
                    }

                    int skillId = stack.Item.SkillDefinition.SkillId;
                    var skillProgress = skillProgressManager.GetProgress(GetSkillDefinitionsForReward(stack.Item), skillId);
                    skillExpToGrant ??= new Dictionary<int, long>();
                    skillExpToGrant.TryGetValue(skillId, out long pendingSkillExp);
                    pendingSkillExp += stack.Count;
                    if (skillProgress == null || skillProgress.exp < 0 || skillProgress.exp + pendingSkillExp > 1_000_000_000)
                    {
                        if (logWarnings) Debug.LogWarning("[ResultRewardGrantService] Skill piece reward exceeds the storage limit.", this);
                        return false;
                    }
                    skillExpToGrant[skillId] = pendingSkillExp;

                    break;
                case RewardItemType.Rune:
                    if (stack.Item.RuneData == null || runeManager == null)
                    {
                        if (logWarnings) Debug.LogWarning("[ResultRewardGrantService] Rune reward cannot be granted because its definition or inventory manager is missing.", this);
                        return false;
                    }

                    for (int count = 0; count < stack.Count; count++)
                    {
                        runesToGrant.Add(stack.Item.RuneData);
                    }

                    break;
                case RewardItemType.HeroExp:
                    if (stack.Item.HeroData == null || heroManager == null || heroProgressManager == null)
                    {
                        if (logWarnings) Debug.LogWarning("[ResultRewardGrantService] Hero EXP reward is missing its hero or progress manager.", this);
                        return false;
                    }

                    HeroData[] heroes = heroManager.HeroDataSO;
                    bool heroExists = false;
                    if (heroes != null)
                    {
                        foreach (HeroData hero in heroes)
                        {
                            if (hero != null && hero.HeroId == stack.Item.HeroData.HeroId)
                            {
                                heroExists = true;
                                break;
                            }
                        }
                    }
                    string heroId = stack.Item.HeroData.HeroId;
                    HeroProgressData progress = heroExists ? heroProgressManager.GetProgress(heroes, heroId) : null;
                    if (progress == null)
                    {
                        if (logWarnings) Debug.LogWarning("[ResultRewardGrantService] Hero EXP reward target is not in the player hero collection.", this);
                        return false;
                    }

                    heroExpToGrant.TryGetValue(heroId, out long pendingExp);
                    pendingExp += stack.Count;
                    if (progress.exp < 0 || progress.exp + pendingExp > HeroProgressService.MaxStoredExp)
                    {
                        if (logWarnings) Debug.LogWarning("[ResultRewardGrantService] Hero EXP reward exceeds the storage limit.", this);
                        return false;
                    }
                    heroExpToGrant[heroId] = pendingExp;

                    break;
                default:
                    if (logWarnings) Debug.LogWarning($"[ResultRewardGrantService] Unsupported reward type: {stack.Item.ItemType}", this);
                    return false;
            }
        }

        if (!hasValidReward)
        {
            return false;
        }

        return runesToGrant.Count == 0 || runeManager.CanAddRunesToInventory(runesToGrant);
    }

    public bool TryGrant(IReadOnlyList<RewardItemStack> rewards, bool requestSave = true)
    {
        if (!CanGrant(rewards))
        {
            return false;
        }

        for (int i = 0; i < rewards.Count; i++)
        {
            Grant(rewards[i]);
        }

        if (requestSave) PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.All);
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
            case RewardItemType.NormalKey:
                currencyManager.AddNormalKey(stack.Count);
                break;
            case RewardItemType.EpicKey:
                currencyManager.AddEpicKey(stack.Count);
                break;
            case RewardItemType.HeroExp:
                heroProgressManager.TryAddExp(
                    heroManager.HeroDataSO, stack.Item.HeroData.HeroId, stack.Count);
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

        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>();
        }

        if (heroProgressManager == null)
        {
            heroProgressManager = FindFirstObjectByType<HeroProgressManager>();
        }
    }
}
