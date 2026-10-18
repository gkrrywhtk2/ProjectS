using UnityEngine;

public static class MonsterHealthResolver
{
    public static MonsterSpawnRuntimeStats Resolve(
        MonsterData monsterData,
        StageSpawnProfile spawnProfile,
        int waveIndex,
        float additionalHealthPlus,
        bool applyStageDifficultyMultiplier = true)
    {
        return new MonsterSpawnRuntimeStats(
            monsterData,
            ResolveMaxHealth(
                monsterData,
                spawnProfile,
                waveIndex,
                additionalHealthPlus,
                applyStageDifficultyMultiplier));
    }

    public static float ResolveMaxHealth(
        MonsterData monsterData,
        StageSpawnProfile spawnProfile,
        int waveIndex,
        float additionalHealthPlus,
        bool applyStageDifficultyMultiplier = true)
    {
        if (monsterData == null)
        {
            return 0f;
        }

        return ResolveMaxHealthWithIncrease(
            monsterData, spawnProfile,
            GetHealthIncreasePercentPerWave(spawnProfile) * Mathf.Max(0, waveIndex),
            additionalHealthPlus, applyStageDifficultyMultiplier);
    }

    public static MonsterSpawnRuntimeStats ResolveTimed(
        MonsterData monsterData,
        StageSpawnProfile spawnProfile,
        float elapsedSeconds,
        float additionalHealthPlus)
    {
        float increasePercent = spawnProfile != null
            ? spawnProfile.TimedMonsterHealthIncreasePercentPerMinute
                * Mathf.Max(0f, elapsedSeconds) / 60f
            : 0f;
        return new MonsterSpawnRuntimeStats(monsterData,
            ResolveMaxHealthWithIncrease(monsterData, spawnProfile, increasePercent,
                additionalHealthPlus, true));
    }

    private static float ResolveMaxHealthWithIncrease(
        MonsterData monsterData,
        StageSpawnProfile spawnProfile,
        float healthIncreasePercent,
        float additionalHealthPlus,
        bool applyStageDifficultyMultiplier)
    {
        if (monsterData == null)
            return 0f;

        float baseHealth = monsterData.BaseHealth;
        float stageBaseHealthMultiplier = spawnProfile != null
            ? spawnProfile.BaseMonsterHealthMultiplier
            : 1f;
        float stageBaseHealthPlus = spawnProfile != null
            ? spawnProfile.BaseMonsterHealthPlus
            : 0f;
        float healthMultiplier = 1f + Mathf.Max(0f, healthIncreasePercent) / 100f;

        float resolvedMaxHealth = Mathf.Max(
            0f,
            (baseHealth * stageBaseHealthMultiplier * healthMultiplier)
            + stageBaseHealthPlus
            + Mathf.Max(0f, additionalHealthPlus));
        resolvedMaxHealth = ApplyMaxHealthTraits(monsterData, resolvedMaxHealth);

        if (applyStageDifficultyMultiplier && spawnProfile != null)
        {
            resolvedMaxHealth *= spawnProfile.StageDifficultyMultiplier;
        }

        return Mathf.Max(0f, resolvedMaxHealth);
    }

    private static float GetHealthIncreasePercentPerWave(StageSpawnProfile spawnProfile)
    {
        return spawnProfile != null
            ? Mathf.Max(0f, spawnProfile.MonsterHealthIncreasePercentPerWave)
            : 0f;
    }

    private static float ApplyMaxHealthTraits(MonsterData monsterData, float currentMaxHealth)
    {
        if (monsterData?.Traits == null)
        {
            return currentMaxHealth;
        }

        float resolvedMaxHealth = currentMaxHealth;
        foreach (MonsterTraitSO trait in monsterData.Traits)
        {
            if (trait == null)
            {
                continue;
            }

            resolvedMaxHealth = trait.ModifyMaxHealth(monsterData, resolvedMaxHealth);
        }

        return Mathf.Max(0f, resolvedMaxHealth);
    }
}
