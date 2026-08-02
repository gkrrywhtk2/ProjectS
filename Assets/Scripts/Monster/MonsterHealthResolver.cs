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

        float baseMaxHealth = monsterData.MaxHealth;
        float stageBaseHealthPlus = spawnProfile != null
            ? spawnProfile.BaseMonsterHealthPlus
            : 0f;
        float waveHealthPlus = baseMaxHealth
            * (GetHealthIncreasePercentPerWave(spawnProfile) / 100f)
            * Mathf.Max(0, waveIndex);

        return Mathf.Max(
            0f,
            baseMaxHealth + stageBaseHealthPlus + waveHealthPlus + Mathf.Max(0f, additionalHealthPlus));
    }

    private static float GetHealthIncreasePercentPerWave(StageSpawnProfile spawnProfile)
    {
        return spawnProfile != null
            ? Mathf.Max(0f, spawnProfile.MonsterHealthIncreasePercentPerWave)
            : 0f;
    }
}
