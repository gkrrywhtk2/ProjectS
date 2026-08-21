using UnityEngine;

public static class MonsterHealthResolver
{
    public static MonsterSpawnRuntimeStats Resolve(
        MonsterData monsterData,
        StageSpawnProfile spawnProfile,
        int waveIndex,
        float additionalHealthPlus)
    {
        return new MonsterSpawnRuntimeStats(
            monsterData,
            ResolveMaxHealth(monsterData, spawnProfile, waveIndex, additionalHealthPlus));
    }

    public static float ResolveMaxHealth(
        MonsterData monsterData,
        StageSpawnProfile spawnProfile,
        int waveIndex,
        float additionalHealthPlus)
    {
        if (monsterData == null)
        {
            return 0f;
        }

        float baseHealth = monsterData.BaseHealth;
        float stageBaseHealthMultiplier = spawnProfile != null
            ? spawnProfile.BaseMonsterHealthMultiplier
            : 1f;
        float stageBaseHealthPlus = spawnProfile != null
            ? spawnProfile.BaseMonsterHealthPlus
            : 0f;
        float waveHealthMultiplier = 1f
            + (GetHealthIncreasePercentPerWave(spawnProfile) / 100f * Mathf.Max(0, waveIndex));

        float resolvedMaxHealth = Mathf.Max(
            0f,
            (baseHealth * stageBaseHealthMultiplier * waveHealthMultiplier)
            + stageBaseHealthPlus
            + Mathf.Max(0f, additionalHealthPlus));
        return ApplyMaxHealthTraits(monsterData, resolvedMaxHealth);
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
