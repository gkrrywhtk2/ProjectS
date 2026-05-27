using UnityEngine;

public static class HeroGrowthStatCalculator
{
    public static int GetAttackPower(HeroData heroData, HeroProgressData progressData)
    {
        if (heroData == null)
        {
            return 0;
        }

        int level = progressData != null ? Mathf.Max(1, progressData.level) : 1;
        return GetAttackPower(heroData, level);
    }

    public static int GetAttackPower(HeroData heroData, int level)
    {
        if (heroData == null)
        {
            return 0;
        }

        int safeLevel = Mathf.Max(1, level);
        int growthPerLevel = GetAttackGrowthPerLevel(heroData.rank);
        return heroData.BaseAttackPower + growthPerLevel * (safeLevel - 1);
    }

    public static int GetAttackGrowthPerLevel(HeroData.Rank rank)
    {
        return rank switch
        {
            HeroData.Rank.Normal => 2,
            HeroData.Rank.Rare => 3,
            HeroData.Rank.Epic => 4,
            HeroData.Rank.Legend => 5,
            _ => 0
        };
    }
}
