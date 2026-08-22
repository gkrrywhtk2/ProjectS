using UnityEngine;

public readonly struct MonsterStatusEffectRequest
{
    public MonsterStatusEffectType Type { get; }
    public float Duration { get; }
    public float TickInterval { get; }
    public int RawDamagePerTick { get; }
    public DamageContext DamageContext { get; }
    public bool UsesDamageContext { get; }
    public bool IsPersistent { get; }
    public bool ReplaceExisting { get; }
    public float Value { get; }

    private MonsterStatusEffectRequest(
        MonsterStatusEffectType type,
        float duration,
        float tickInterval,
        int rawDamagePerTick,
        DamageContext damageContext,
        bool usesDamageContext,
        bool isPersistent,
        bool replaceExisting,
        float value)
    {
        Type = type;
        Duration = Mathf.Max(0f, duration);
        TickInterval = Mathf.Max(0.01f, tickInterval);
        RawDamagePerTick = Mathf.Max(0, rawDamagePerTick);
        DamageContext = damageContext;
        UsesDamageContext = usesDamageContext;
        IsPersistent = isPersistent;
        ReplaceExisting = replaceExisting;
        Value = Mathf.Max(0f, value);
    }

    public static MonsterStatusEffectRequest RawDamage(
        MonsterStatusEffectType type,
        int damagePerTick,
        float duration,
        float tickInterval,
        bool replaceExisting = true,
        float value = 0f)
    {
        return new MonsterStatusEffectRequest(
            type,
            duration,
            tickInterval,
            damagePerTick,
            default,
            false,
            false,
            replaceExisting,
            value);
    }

    public static MonsterStatusEffectRequest DamageContextTick(
        MonsterStatusEffectType type,
        DamageContext damageContext,
        float duration,
        float tickInterval,
        bool isPersistent = false,
        bool replaceExisting = true,
        float value = 0f)
    {
        return new MonsterStatusEffectRequest(
            type,
            duration,
            tickInterval,
            0,
            damageContext,
            true,
            isPersistent,
            replaceExisting,
            value);
    }

    public static MonsterStatusEffectRequest Timed(
        MonsterStatusEffectType type,
        float duration,
        bool replaceExisting = true,
        float value = 0f)
    {
        return new MonsterStatusEffectRequest(
            type,
            duration,
            0.01f,
            0,
            default,
            false,
            false,
            replaceExisting,
            value);
    }

    public MonsterStatusEffectRequest WithResolvedValues(
        float duration,
        int rawDamagePerTick,
        DamageContext damageContext,
        float value)
    {
        return new MonsterStatusEffectRequest(
            Type,
            IsPersistent ? 0f : duration,
            TickInterval,
            rawDamagePerTick,
            damageContext,
            UsesDamageContext,
            IsPersistent,
            ReplaceExisting,
            value);
    }
}
