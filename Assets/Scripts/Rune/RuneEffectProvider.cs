using System.Collections.Generic;
using UnityEngine;

public class RuneEffectProvider : MonoBehaviour
{
    [SerializeField] private RuneManager runeManager;
    [SerializeField] private HeroManager heroManager;

    public string CurrentHeroId
    {
        get
        {
            EnsureReferences();
            HeroData selectedHeroData = heroManager != null ? heroManager.GetSelectedHeroData() : null;
            return selectedHeroData != null ? selectedHeroData.HeroId : string.Empty;
        }
    }

    public float GetFlat(RuneEffectType effectType)
    {
        return SumEffectValue(effectType, 0, false);
    }

    public float GetPercent(RuneEffectType effectType)
    {
        return SumEffectValue(effectType, 0, false);
    }

    public float GetSkillDamageBonusPercent(int skillId)
    {
        float total = GetPercent(RuneEffectType.AllSkillDamagePercent);
        total += SumEffectValue(RuneEffectType.SkillDamagePercent, skillId, true);
        return total;
    }

    public float GetRewardMultiplier(RuneEffectType effectType)
    {
        float multiplier = 1f;
        IReadOnlyList<RuneData> equippedRunes = GetCurrentHeroEquippedRunes();
        foreach (RuneData runeData in equippedRunes)
        {
            if (runeData == null || runeData.Effects == null)
            {
                continue;
            }

            foreach (RuneEffect effect in runeData.Effects)
            {
                if (effect.EffectType == effectType)
                {
                    multiplier *= Mathf.Max(0f, effect.Value);
                }
            }
        }

        return multiplier;
    }

    public IReadOnlyList<RuneData> GetCurrentHeroEquippedRunes()
    {
        if (CombatSessionContext.IsTutorial) return System.Array.Empty<RuneData>();
        EnsureReferences();
        if (runeManager == null || string.IsNullOrWhiteSpace(CurrentHeroId))
        {
            return System.Array.Empty<RuneData>();
        }

        return runeManager.GetEquippedRunes(CurrentHeroId);
    }

    float SumEffectValue(RuneEffectType effectType, int skillId, bool matchSkillId)
    {
        float total = 0f;
        IReadOnlyList<RuneData> equippedRunes = GetCurrentHeroEquippedRunes();
        foreach (RuneData runeData in equippedRunes)
        {
            if (runeData == null || runeData.Effects == null)
            {
                continue;
            }

            foreach (RuneEffect effect in runeData.Effects)
            {
                if (effect.EffectType != effectType)
                {
                    continue;
                }

                if (matchSkillId && effect.SkillId != skillId)
                {
                    continue;
                }

                total += effect.Value;
            }
        }

        return total;
    }

    void EnsureReferences()
    {
        if (runeManager == null)
        {
            runeManager = FindFirstObjectByType<RuneManager>();
        }

        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>();
        }
    }
}
