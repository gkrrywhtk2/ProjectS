using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[AddComponentMenu("Monster/Monster Status Effect Profile")]
public class MonsterStatusEffectProfile : MonoBehaviour
{
    [SerializeField] private List<MonsterStatusEffectRule> rules = new();

    public bool TryResolveRequest(MonsterStatusEffectRequest request, out MonsterStatusEffectRequest resolvedRequest)
    {
        MonsterStatusEffectRule rule = GetRule(request.Type);
        if (rule == null)
        {
            resolvedRequest = request;
            return true;
        }

        return rule.TryResolveRequest(request, out resolvedRequest);
    }

    public void ApplyRulesFromMonsterData(MonsterData monsterData)
    {
        if (monsterData == null)
        {
            ApplyRules(null);
            return;
        }

        ApplyRules(monsterData.StatusEffectRules);
    }

    public void ApplyRules(IReadOnlyList<MonsterStatusEffectRule> sourceRules)
    {
        CopyRules(sourceRules, rules);
    }

    public static void EnsureDefaultRules(List<MonsterStatusEffectRule> targetRules)
    {
        if (targetRules == null)
        {
            return;
        }

        AddDefaultRule(targetRules, MonsterStatusEffectType.Burn);
        AddDefaultRule(targetRules, MonsterStatusEffectType.Poison, 0.9f);
        AddDefaultRule(targetRules, MonsterStatusEffectType.Freeze);
        AddDefaultRule(targetRules, MonsterStatusEffectType.Slow);
        AddDefaultRule(targetRules, MonsterStatusEffectType.PlazmaSlow);
        AddDefaultRule(targetRules, MonsterStatusEffectType.TraitSpeedBoost);
        AddDefaultRule(targetRules, MonsterStatusEffectType.NerveToxin);
        AddDefaultRule(targetRules, MonsterStatusEffectType.Paralysis);
        AddDefaultRule(targetRules, MonsterStatusEffectType.Sticky);
    }

    private void Reset()
    {
        EnsureDefaultRules();
    }

    private void OnValidate()
    {
        EnsureDefaultRules();
        for (int i = 0; i < rules.Count; i++)
        {
            rules[i]?.Validate();
        }
    }

    private MonsterStatusEffectRule GetRule(MonsterStatusEffectType type)
    {
        return FindRule(rules, type);
    }

    private void EnsureDefaultRules()
    {
        if (rules == null)
        {
            rules = new List<MonsterStatusEffectRule>();
        }

        EnsureDefaultRules(rules);
    }

    private static void CopyRules(IReadOnlyList<MonsterStatusEffectRule> sourceRules, List<MonsterStatusEffectRule> targetRules)
    {
        if (targetRules == null)
        {
            return;
        }

        // Reuse this instance's rule objects. Never let changes leak into the shared MonsterData.
        int written = 0;
        if (sourceRules != null)
        {
            for (int i = 0; i < sourceRules.Count; i++)
            {
                MonsterStatusEffectRule rule = sourceRules[i];
                if (rule == null)
                {
                    continue;
                }

                if (written == targetRules.Count)
                    targetRules.Add(new MonsterStatusEffectRule(rule));
                else if (targetRules[written] == null)
                    targetRules[written] = new MonsterStatusEffectRule(rule);
                else
                    targetRules[written].CopyFrom(rule);
                written++;
            }
        }

        if (written < targetRules.Count)
            targetRules.RemoveRange(written, targetRules.Count - written);
        EnsureDefaultRules(targetRules);
    }

    private static void AddDefaultRule(
        List<MonsterStatusEffectRule> targetRules,
        MonsterStatusEffectType type,
        float defaultValue = 0f)
    {
        if (FindRule(targetRules, type) != null)
        {
            return;
        }

        targetRules.Add(new MonsterStatusEffectRule(type, defaultValue));
    }

    private static MonsterStatusEffectRule FindRule(
        IReadOnlyList<MonsterStatusEffectRule> targetRules,
        MonsterStatusEffectType type)
    {
        if (targetRules == null)
        {
            return null;
        }

        for (int i = 0; i < targetRules.Count; i++)
        {
            MonsterStatusEffectRule rule = targetRules[i];
            if (rule != null && rule.Type == type)
            {
                return rule;
            }
        }

        return null;
    }
}

[Serializable]
public sealed class MonsterStatusEffectRule
{
    [SerializeField] private MonsterStatusEffectType type;
    [SerializeField] private bool canReceive = true;
    [SerializeField, Min(0f)] private float durationMultiplier = 1f;
    [SerializeField, Min(0f)] private float damageMultiplier = 1f;
    [SerializeField, Min(0f)] private float valueMultiplier = 1f;
    [SerializeField, Min(0f)] private float defaultValue;

    public MonsterStatusEffectType Type => type;

    public MonsterStatusEffectRule(MonsterStatusEffectType type, float defaultValue = 0f)
    {
        this.type = type;
        this.defaultValue = Mathf.Max(0f, defaultValue);
        Validate();
    }

    public MonsterStatusEffectRule(MonsterStatusEffectRule source)
    {
        CopyFrom(source);
    }

    internal void CopyFrom(MonsterStatusEffectRule source)
    {
        if (source == null)
        {
            Validate();
            return;
        }

        type = source.type;
        canReceive = source.canReceive;
        durationMultiplier = source.durationMultiplier;
        damageMultiplier = source.damageMultiplier;
        valueMultiplier = source.valueMultiplier;
        defaultValue = source.defaultValue;
        Validate();
    }

    public bool TryResolveRequest(MonsterStatusEffectRequest request, out MonsterStatusEffectRequest resolvedRequest)
    {
        if (!canReceive)
        {
            resolvedRequest = default;
            return false;
        }

        float resolvedDuration = request.IsPersistent
            ? 0f
            : request.Duration * durationMultiplier;
        int resolvedRawDamage = ResolveRawDamage(request);
        DamageContext resolvedDamageContext = ResolveDamageContext(request);
        float resolvedValue = ResolveValue(request);

        resolvedRequest = request.WithResolvedValues(
            resolvedDuration,
            resolvedRawDamage,
            resolvedDamageContext,
            resolvedValue);
        return true;
    }

    public void Validate()
    {
        durationMultiplier = Mathf.Max(0f, durationMultiplier);
        damageMultiplier = Mathf.Max(0f, damageMultiplier);
        valueMultiplier = Mathf.Max(0f, valueMultiplier);
        defaultValue = Mathf.Max(0f, defaultValue);
    }

    private int ResolveRawDamage(MonsterStatusEffectRequest request)
    {
        if (request.UsesDamageContext)
        {
            return 0;
        }

        return Mathf.Max(0, Mathf.RoundToInt(request.RawDamagePerTick * damageMultiplier));
    }

    private DamageContext ResolveDamageContext(MonsterStatusEffectRequest request)
    {
        if (!request.UsesDamageContext || Mathf.Approximately(damageMultiplier, 1f))
        {
            return request.DamageContext;
        }

        DamageContext damageContext = request.DamageContext;
        return new DamageContext(
            damageContext.SkillId,
            damageContext.AttackerRoot,
            damageContext.AttackerAttackPower,
            damageContext.BaseDamage * damageMultiplier,
            Mathf.Max(0, Mathf.RoundToInt(damageContext.FinalDamage * damageMultiplier)),
            damageContext.CanCritical,
            damageContext.IsCritical,
            damageContext.CriticalChance,
            damageContext.CriticalDamageMultiplier,
            damageContext.IsResolved);
    }

    private float ResolveValue(MonsterStatusEffectRequest request)
    {
        float value = request.Value > 0f ? request.Value : defaultValue;
        return Mathf.Max(0f, value * valueMultiplier);
    }
}
