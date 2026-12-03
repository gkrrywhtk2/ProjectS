using System;
using System.Collections.Generic;

/// <summary>
/// Operator-tunable values published by the server (hero/box level-up gold costs and a few named
/// settings such as rename gem cost, entry costs and energy). The server stays authoritative for what
/// is charged; this cache only decides what the UI shows and which local checks apply.
/// Empty until the first server response, in which case callers fall back to local defaults.
/// </summary>
public static class ServerBalanceCache
{
    public const string ProfileRenameGemCostKey = "profile_rename_gem_cost";
    public const string StageEntryEnergyCostKey = "stage_entry_energy_cost";
    public const string DailyDungeonKeyCostKey = "daily_dungeon_key_cost";
    public const string EnergyMaxKey = "energy_max";
    public const string EnergyRecoverySecondsKey = "energy_recovery_seconds";

    static readonly object Gate = new();
    static RemoteHeroUpgradeGoldTable[] heroUpgradeGold = Array.Empty<RemoteHeroUpgradeGoldTable>();
    static int[] boxUpgradeGold = Array.Empty<int>();
    static RemoteDungeonRewardTable[] dungeonRewards = Array.Empty<RemoteDungeonRewardTable>();
    static RemoteStageBoxReward[] stageBoxRewards = Array.Empty<RemoteStageBoxReward>();
    static int[] skillUpgradeGold = Array.Empty<int>();
    static int[] skillUpgradeExp = Array.Empty<int>();
    static int[] runeFusionGold = Array.Empty<int>();
    static Dictionary<string, int> settings = new(StringComparer.Ordinal);

    public static int Version { get; private set; }

    public static void Apply(RemoteBalanceSnapshot balance)
    {
        if (balance == null)
        {
            return;
        }

        bool hasHero = balance.heroUpgradeGold != null && balance.heroUpgradeGold.Length > 0;
        bool hasBox = balance.boxUpgradeGold != null && balance.boxUpgradeGold.Length > 0;
        bool hasSettings = balance.settings != null && balance.settings.Length > 0;
        bool hasDungeon = balance.dungeonRewards != null && balance.dungeonRewards.Length > 0;
        bool hasSkill = balance.skillUpgradeGold != null && balance.skillUpgradeGold.Length > 0
            && balance.skillUpgradeExp != null && balance.skillUpgradeExp.Length > 0;
        bool hasStageBox = balance.stageBoxRewards != null && balance.stageBoxRewards.Length > 0;
        bool hasRuneFusion = balance.runeFusionGold != null && balance.runeFusionGold.Length == 5
            && Array.TrueForAll(balance.runeFusionGold, amount => amount >= 0 && amount <= 100_000_000);
        if (!hasHero && !hasBox && !hasSettings && !hasDungeon && !hasSkill && !hasStageBox && !hasRuneFusion)
        {
            return; // Never replace known values with an absent/failed read.
        }

        lock (Gate)
        {
            if (hasHero)
            {
                heroUpgradeGold = balance.heroUpgradeGold;
            }

            if (hasBox)
            {
                boxUpgradeGold = balance.boxUpgradeGold;
            }

            if (hasDungeon)
            {
                dungeonRewards = balance.dungeonRewards;
            }

            if (hasStageBox)
            {
                stageBoxRewards = balance.stageBoxRewards;
            }

            if (hasSkill)
            {
                skillUpgradeGold = balance.skillUpgradeGold;
                skillUpgradeExp = balance.skillUpgradeExp;
            }

            if (hasRuneFusion)
                runeFusionGold = (int[])balance.runeFusionGold.Clone();

            if (hasSettings)
            {
                var next = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (RemoteBalanceSetting setting in balance.settings)
                {
                    if (setting != null && !string.IsNullOrEmpty(setting.key))
                    {
                        next[setting.key] = setting.value;
                    }
                }

                settings = next;
            }

            Version = balance.version;
        }
    }

    /// <summary>Gold needed to upgrade a hero of <paramref name="rank"/> from <paramref name="level"/> to level + 1.</summary>
    public static bool TryGetHeroUpgradeGold(string rank, int level, out int cost)
    {
        cost = 0;
        if (string.IsNullOrEmpty(rank) || level < 1)
        {
            return false;
        }

        lock (Gate)
        {
            foreach (RemoteHeroUpgradeGoldTable table in heroUpgradeGold)
            {
                if (table == null || table.costs == null
                    || !string.Equals(table.rank, rank, StringComparison.Ordinal))
                {
                    continue;
                }

                int index = level - 1;
                if (index >= table.costs.Length || table.costs[index] < 0)
                {
                    return false;
                }

                cost = table.costs[index];
                return true;
            }
        }

        return false;
    }

    /// <summary>Gold needed to upgrade the box from <paramref name="level"/> to level + 1 (false at max level or unknown).</summary>
    public static bool TryGetBoxUpgradeGold(int level, out int cost)
    {
        cost = 0;
        if (level < 1)
        {
            return false;
        }

        lock (Gate)
        {
            int index = level - 1;
            if (index >= boxUpgradeGold.Length || boxUpgradeGold[index] <= 0)
            {
                return false;
            }

            cost = boxUpgradeGold[index];
            return true;
        }
    }

    /// <summary>Published items of a stage-clear reward box; false until the server sends them (keep the local asset).</summary>
    public static bool TryGetStageBoxRewards(int stageNumber, int stageLevel, int box, out RemoteStageBoxItem[] items)
    {
        items = null;
        string stageId = stageNumber + "-" + stageLevel;
        lock (Gate)
        {
            foreach (RemoteStageBoxReward reward in stageBoxRewards)
            {
                if (reward != null && reward.box == box && reward.items != null && reward.items.Length > 0
                    && string.Equals(reward.stageId, stageId, StringComparison.Ordinal))
                {
                    items = reward.items;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Gold and skill pieces to raise any skill from <paramref name="level"/> to level + 1 (false until the server sends them).</summary>
    public static bool TryGetSkillUpgradeCost(int level, out int gold, out int exp)
    {
        gold = 0;
        exp = 0;
        if (level < 1)
        {
            return false;
        }

        lock (Gate)
        {
            int index = level - 1;
            if (index >= skillUpgradeGold.Length || index >= skillUpgradeExp.Length
                || skillUpgradeGold[index] <= 0 || skillUpgradeExp[index] <= 0)
            {
                return false;
            }

            gold = skillUpgradeGold[index];
            exp = skillUpgradeExp[index];
            return true;
        }
    }

    public static bool TryGetRuneFusionGold(int level, out int gold)
    {
        gold = 0;
        if (level < 1 || level > 5) return false;
        lock (Gate)
        {
            if (runeFusionGold.Length != 5) return false;
            gold = runeFusionGold[level - 1];
            return true;
        }
    }

    public static void ApplyRuneFusionGold(int[] values)
    {
        // Older servers have no fusion table and use the original free recipe.
        values ??= new int[5];
        if (values.Length != 5 || !Array.TrueForAll(values, amount => amount >= 0 && amount <= 100_000_000))
            throw new ArgumentException("The server returned an invalid rune fusion cost table.", nameof(values));
        lock (Gate) runeFusionGold = (int[])values.Clone();
    }

    /// <summary>
    /// Published daily-dungeon reward for stage <paramref name="stageNumber"/> (101 gold, 102 gem) at
    /// <paramref name="level"/>. False when the server has not sent it, so callers keep the local asset value.
    /// </summary>
    public static bool TryGetDungeonReward(int stageNumber, int level, bool perfect, out string itemId, out int count)
    {
        itemId = null;
        count = 0;
        if (level < 1)
        {
            return false;
        }

        lock (Gate)
        {
            foreach (RemoteDungeonRewardTable table in dungeonRewards)
            {
                int[] amounts = table == null ? null : perfect ? table.perfect : table.clear;
                if (amounts == null || table.dungeon != stageNumber || level > amounts.Length || amounts[level - 1] <= 0)
                {
                    continue;
                }

                itemId = table.itemId;
                count = amounts[level - 1];
                return true;
            }
        }

        return false;
    }

    /// <summary>A published setting, or <paramref name="fallback"/> when the server has not sent it yet.</summary>
    public static int GetSetting(string key, int fallback)
    {
        lock (Gate)
        {
            return key != null && settings.TryGetValue(key, out int value) ? value : fallback;
        }
    }

    public static void ResetForTests()
    {
        lock (Gate)
        {
            heroUpgradeGold = Array.Empty<RemoteHeroUpgradeGoldTable>();
            boxUpgradeGold = Array.Empty<int>();
            dungeonRewards = Array.Empty<RemoteDungeonRewardTable>();
            stageBoxRewards = Array.Empty<RemoteStageBoxReward>();
            skillUpgradeGold = Array.Empty<int>();
            skillUpgradeExp = Array.Empty<int>();
            runeFusionGold = Array.Empty<int>();
            settings = new Dictionary<string, int>(StringComparer.Ordinal);
            Version = 0;
        }
    }
}
