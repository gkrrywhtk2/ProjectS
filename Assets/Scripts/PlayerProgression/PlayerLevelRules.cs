using System;

/// <summary>Account progression only; hero, permanent skill and battle levels are independent.</summary>
public static class PlayerLevelRules
{
    public const int MaxLevel = 30;
    public const int PolicyVersion = 1;

    public static int GetRequiredExp(int level)
    {
        int value = Math.Max(1, level);
        return value >= MaxLevel ? 0 : 5 * value * value + 25 * value + 70;
    }

    public static PlayerLevelChange Grant(int level, int exp, int amount,
        Func<int, int> requiredExp = null)
    {
        level = Math.Max(1, level);
        long remainder = Math.Max(0, exp);
        // Normalize imported residual EXP before describing this award.
        while (level < MaxLevel)
        {
            int cost = Math.Max(1, (requiredExp ?? GetRequiredExp)(level));
            if (remainder < cost) break;
            remainder -= cost;
            level++;
        }
        if (level >= MaxLevel) remainder = 0;
        PlayerLevelChange result = new()
        {
            beforeLevel = level, beforeExp = (int)remainder,
            afterLevel = level, afterExp = (int)remainder,
            awardedExp = Math.Max(0, amount)
        };
        if (level >= MaxLevel || amount <= 0) return result;

        remainder += amount;
        long spent = 0;
        while (level < MaxLevel)
        {
            int cost = Math.Max(1, (requiredExp ?? GetRequiredExp)(level));
            if (remainder < cost) break;
            remainder -= cost;
            spent += cost;
            level++;
        }
        result.afterLevel = level;
        result.afterExp = level >= MaxLevel ? 0 : (int)remainder;
        result.appliedExp = (int)Math.Min(int.MaxValue,
            Math.Max(0L, spent + result.afterExp - result.beforeExp));
        return result;
    }
}
