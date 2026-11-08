using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

/// <summary>Pure display logic: remote values never enter RuneData or local combat calculators.</summary>
public static class PublicProfilePresentation
{
    public static string Grade(int grade) => grade >= 1 && grade <= 6
        ? new[] { "I", "II", "III", "IV", "V", "VI" }[grade - 1] : "?";

    public static string Country(string code) => string.IsNullOrEmpty(code)
        ? PublicProfileLocalization.Get("country.unavailable", "Country unavailable")
        : PublicProfileLocalization.Get("country." + code.ToUpperInvariant(), code.ToUpperInvariant());

    public static bool KnownEffect(string type) => Enum.TryParse(type, out RuneEffectType parsed)
        && Enum.IsDefined(typeof(RuneEffectType), parsed) && parsed.ToString() == type;

    public static string Effect(PublicRuneEffect effect)
        => ValidEffect(effect) ? EffectLabel(effect) + "  " + EffectValue(effect) : EffectLabel(effect);

    static bool ValidEffect(PublicRuneEffect effect) => effect != null && KnownEffect(effect.effectType)
        && !float.IsNaN(effect.value) && !float.IsInfinity(effect.value);

    public static string EffectLabel(PublicRuneEffect effect)
    {
        if (!ValidEffect(effect))
            return PublicProfileLocalization.Get("effect.unavailable", "Effect unavailable");
        string fallback = effect.effectType switch
        {
            "AttackFlat" => "Attack", "AttackPercent" => "Attack bonus",
            "AttackSpeedFlat" => "Attack speed", "AttackSpeedPercent" => "Attack speed bonus",
            "CriticalChanceFlat" => "Critical chance", "CriticalChancePercent" => "Critical chance bonus",
            "CriticalDamageFlat" => "Critical damage", "CriticalDamagePercent" => "Critical damage bonus",
            "AllSkillDamagePercent" => "All skill damage", "SkillDamagePercent" => "Skill {0} damage bonus",
            "EndGameGoldRewardMultiplier" => "Gold reward", "EndGameExpRewardMultiplier" => "EXP reward",
            _ => effect.effectType
        };
        return PublicProfileLocalization.Get("effect." + effect.effectType, fallback, effect.skillId);
    }

    public static string EffectValue(PublicRuneEffect effect)
    {
        if (!ValidEffect(effect)) return "—";
        bool multiplier = effect.effectType.EndsWith("Multiplier", StringComparison.Ordinal);
        bool percent = effect.effectType.EndsWith("Percent", StringComparison.Ordinal)
            || effect.effectType == "CriticalChanceFlat" || effect.effectType == "CriticalDamageFlat";
        return (multiplier ? "×" : "+") + effect.value.ToString("0.##", ProjectSLocalization.CultureFor()) + (percent ? "%" : "");
    }

    public static PublicRuneEffect[] Sum(PublicRuneSlot[] slots)
    {
        var result = new Dictionary<string, PublicRuneEffect>(StringComparer.Ordinal);
        var seen = new HashSet<int>();
        foreach (var slot in slots ?? Array.Empty<PublicRuneSlot>())
        {
            if (slot == null || slot.status != "EQUIPPED" || !seen.Add(slot.slotIndex)) continue;
            foreach (var effect in slot.effects ?? Array.Empty<PublicRuneEffect>())
            {
                if (effect == null || !KnownEffect(effect.effectType) || effect.value < 0
                    || float.IsNaN(effect.value) || float.IsInfinity(effect.value)) continue;
                int skillId = effect.effectType == "SkillDamagePercent" ? effect.skillId : 0;
                string key = effect.effectType + ":" + skillId;
                bool multiply = effect.effectType.EndsWith("Multiplier", StringComparison.Ordinal);
                if (!result.TryGetValue(key, out var sum))
                    result[key] = sum = new PublicRuneEffect { effectType = effect.effectType, skillId = skillId, value = multiply ? 1 : 0 };
                if (multiply) sum.value *= effect.value;
                else sum.value += effect.value;
            }
        }
        return result.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value).ToArray();
    }
}
