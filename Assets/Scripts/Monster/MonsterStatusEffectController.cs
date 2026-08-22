using System.Collections.Generic;
using UnityEngine;

public enum MonsterStatusEffectType
{
    Burn = 0,
    Poison = 1,
    Freeze = 2,
    Slow = 3,
    PlazmaSlow = 5,
    TraitSpeedBoost = 6,
    NerveToxin = 7,
    Paralysis = 8,
    Sticky = 9
}

public readonly struct MonsterStatusEffectSnapshot
{
    public MonsterStatusEffectType Type { get; }
    public float RemainingDuration { get; }
    public float TickInterval { get; }
    public bool IsPersistent { get; }
    public int DamagePerTick { get; }
    public float Value { get; }

    public MonsterStatusEffectSnapshot(
        MonsterStatusEffectType type,
        float remainingDuration,
        float tickInterval = 0f,
        bool isPersistent = false,
        int damagePerTick = 0,
        float value = 0f)
    {
        Type = type;
        RemainingDuration = Mathf.Max(0f, remainingDuration);
        TickInterval = Mathf.Max(0f, tickInterval);
        IsPersistent = isPersistent;
        DamagePerTick = Mathf.Max(0, damagePerTick);
        Value = value;
    }
}

[System.Serializable]
public struct MonsterStatusEffectDebugView
{
    [SerializeField] private MonsterStatusEffectType type;
    [SerializeField] private float remainingDuration;
    [SerializeField] private float tickInterval;
    [SerializeField] private bool isPersistent;
    [SerializeField] private int damagePerTick;
    [SerializeField] private float value;

    public MonsterStatusEffectDebugView(MonsterStatusEffectSnapshot snapshot)
    {
        type = snapshot.Type;
        remainingDuration = snapshot.IsPersistent ? -1f : snapshot.RemainingDuration;
        tickInterval = snapshot.TickInterval;
        isPersistent = snapshot.IsPersistent;
        damagePerTick = snapshot.DamagePerTick;
        value = snapshot.Value;
    }
}

[System.Serializable]
public sealed class MonsterStatusEffectVisualBinding
{
    [SerializeField] private MonsterStatusEffectType type;
    [SerializeField] private GameObject effectObject;

    public MonsterStatusEffectType Type => type;
    public GameObject EffectObject => effectObject;
}

public sealed class MonsterStatusEffectInstance
{
    private readonly DamageContext damageContext;

    public MonsterStatusEffectType Type { get; }
    public float RemainingDuration { get; private set; }
    public float TickInterval { get; }
    public float TickTimer { get; private set; }
    public bool IsPersistent { get; }
    public int RawDamagePerTick { get; }
    public bool UsesDamageContext { get; }
    public float Value { get; }

    private MonsterStatusEffectInstance(
        MonsterStatusEffectType type,
        float duration,
        float tickInterval,
        int rawDamagePerTick,
        DamageContext damageContext,
        bool usesDamageContext,
        bool isPersistent,
        float value)
    {
        Type = type;
        RemainingDuration = Mathf.Max(0f, duration);
        TickInterval = Mathf.Max(0.01f, tickInterval);
        TickTimer = TickInterval;
        RawDamagePerTick = Mathf.Max(0, rawDamagePerTick);
        this.damageContext = damageContext;
        UsesDamageContext = usesDamageContext;
        IsPersistent = isPersistent;
        Value = Mathf.Max(0f, value);
    }

    public static MonsterStatusEffectInstance FromRequest(MonsterStatusEffectRequest request)
    {
        return new MonsterStatusEffectInstance(
            request.Type,
            request.Duration,
            request.TickInterval,
            request.RawDamagePerTick,
            request.DamageContext,
            request.UsesDamageContext,
            request.IsPersistent,
            request.Value);
    }

    public bool Update(float deltaTime, Monster_Health monsterHealth)
    {
        if (monsterHealth == null)
        {
            return true;
        }

        if (HasTickDamage)
        {
            TickTimer -= deltaTime;
            while (TickTimer <= 0f)
            {
                ApplyTick(monsterHealth);
                TickTimer += TickInterval;
            }
        }

        if (!IsPersistent)
        {
            RemainingDuration -= deltaTime;
        }

        return !IsPersistent && RemainingDuration <= 0f;
    }

    public MonsterStatusEffectSnapshot ToSnapshot()
    {
        int damagePerTick = UsesDamageContext ? damageContext.FinalDamage : RawDamagePerTick;
        return new MonsterStatusEffectSnapshot(
            Type,
            RemainingDuration,
            TickInterval,
            IsPersistent,
            damagePerTick,
            Value);
    }

    private bool HasTickDamage =>
        UsesDamageContext || RawDamagePerTick > 0;

    private void ApplyTick(Monster_Health monsterHealth)
    {
        if (!monsterHealth.IsActiveForStatusEffects)
        {
            return;
        }

        if (UsesDamageContext)
        {
            monsterHealth.ApplyStatusDamage(damageContext);
            return;
        }

        monsterHealth.ApplyStatusDamage(RawDamagePerTick);
    }
}

public class MonsterStatusEffectController : MonoBehaviour
{
    [SerializeField] private Monster_Health monsterHealth;
    [SerializeField] private MonsterMovement monsterMovement;
    [SerializeField] private MonsterStatusEffectProfile statusEffectProfile;

    [Header("Visuals")]
    [SerializeField] private List<MonsterStatusEffectVisualBinding> visualBindings = new();

    [Header("Runtime Debug")]
    [SerializeField] private List<MonsterStatusEffectDebugView> activeStatusDebugViews = new();

    private readonly List<MonsterStatusEffectInstance> activeEffects = new();
    private readonly List<MonsterStatusEffectSnapshot> statusSnapshotBuffer = new();

    public IReadOnlyList<MonsterStatusEffectInstance> ActiveEffects => activeEffects;
    public IReadOnlyList<MonsterStatusEffectSnapshot> ActiveStatusEffects
    {
        get
        {
            RefreshStatusEffectSnapshots();
            return statusSnapshotBuffer;
        }
    }

    private void Awake()
    {
        CacheReferences();
    }

    private void Update()
    {
        UpdateActiveEffects();
        RefreshStatusDebugViews();
    }

    private void UpdateActiveEffects()
    {
        float deltaTime = Time.deltaTime;
        for (int i = activeEffects.Count - 1; i >= 0; i--)
        {
            MonsterStatusEffectInstance effect = activeEffects[i];
            bool isExpired = effect.Update(deltaTime, monsterHealth);
            if (i >= activeEffects.Count || !ReferenceEquals(activeEffects[i], effect))
            {
                continue;
            }

            if (isExpired)
            {
                activeEffects.RemoveAt(i);
                CleanupStatus(effect.Type);
            }
        }
    }

    private void OnDisable()
    {
        ClearAll();
    }

    public void Initialize(Monster_Health health, MonsterMovement movement)
    {
        monsterHealth = health;
        monsterMovement = movement;
        CacheReferences();
    }

    public bool HasStatus(MonsterStatusEffectType type)
    {
        for (int i = 0; i < activeEffects.Count; i++)
        {
            if (activeEffects[i].Type == type)
            {
                return true;
            }
        }

        return false;
    }

    public void CollectStatusEffectSnapshots(List<MonsterStatusEffectSnapshot> results)
    {
        if (results == null)
        {
            return;
        }

        for (int i = 0; i < activeEffects.Count; i++)
        {
            results.Add(activeEffects[i].ToSnapshot());
        }

        CacheReferences();
        monsterMovement?.CollectStatusEffectSnapshots(results);
    }

    public float GetMoveSpeedMultiplier()
    {
        float multiplier = 1f;
        for (int i = 0; i < activeEffects.Count; i++)
        {
            MonsterStatusEffectInstance effect = activeEffects[i];
            if (!ModifiesMoveSpeed(effect.Type))
            {
                continue;
            }

            multiplier *= GetMoveSpeedMultiplier(effect);
        }

        return Mathf.Max(0f, multiplier);
    }

    private float GetMoveSpeedMultiplier(MonsterStatusEffectInstance effect)
    {
        if (effect.Type == MonsterStatusEffectType.Poison && effect.Value <= 0f)
        {
            return monsterHealth != null
                ? monsterHealth.LegacyPoisonStatusSpeedMultiplier
                : 1f;
        }

        return effect.Value;
    }

    public void ApplyBurn(int damagePerTick, float duration, float tickInterval)
    {
        Apply(MonsterStatusEffectRequest.RawDamage(
            MonsterStatusEffectType.Burn,
            damagePerTick,
            duration,
            tickInterval));
    }

    public void ApplyPersistentBurn(DamageContext damageContext, float tickInterval)
    {
        Apply(MonsterStatusEffectRequest.DamageContextTick(
            MonsterStatusEffectType.Burn,
            damageContext,
            0f,
            tickInterval,
            true,
            false));
    }

    public void ApplyPoison(DamageContext damageContext, float duration, float tickInterval)
    {
        Apply(MonsterStatusEffectRequest.DamageContextTick(
            MonsterStatusEffectType.Poison,
            damageContext,
            duration,
            tickInterval));
    }

    public bool Apply(MonsterStatusEffectRequest request)
    {
        CacheReferences();
        if (!TryResolveRequest(request, out MonsterStatusEffectRequest resolvedRequest) ||
            !CanApply(resolvedRequest))
        {
            return false;
        }

        if (TryApplyImmediateMovementStatus(resolvedRequest))
        {
            return true;
        }

        if (resolvedRequest.ReplaceExisting)
        {
            RemoveStatus(resolvedRequest.Type);
        }
        else if (HasStatus(resolvedRequest.Type))
        {
            return false;
        }

        activeEffects.Add(MonsterStatusEffectInstance.FromRequest(resolvedRequest));
        ApplyStatusStartEffects(resolvedRequest);
        RefreshStatusDebugViews();
        return true;
    }

    public void RemoveStatus(MonsterStatusEffectType type)
    {
        bool removedAny = false;
        for (int i = activeEffects.Count - 1; i >= 0; i--)
        {
            if (activeEffects[i].Type != type)
            {
                continue;
            }

            activeEffects.RemoveAt(i);
            removedAny = true;
        }

        if (removedAny)
        {
            CleanupStatus(type);
            RefreshStatusDebugViews();
        }
    }

    public void ClearAll()
    {
        if (activeEffects.Count == 0)
        {
            DeactivateAllStatusVisuals();
            RefreshStatusDebugViews();
            return;
        }

        HashSet<MonsterStatusEffectType> clearedTypes = new();
        for (int i = 0; i < activeEffects.Count; i++)
        {
            clearedTypes.Add(activeEffects[i].Type);
        }

        activeEffects.Clear();
        foreach (MonsterStatusEffectType type in clearedTypes)
        {
            CleanupStatus(type);
        }

        RefreshStatusDebugViews();
    }

    private void CleanupStatus(MonsterStatusEffectType type)
    {
        CacheReferences();
        SetStatusVisualActive(type, false);

        switch (type)
        {
            case MonsterStatusEffectType.Burn:
                break;

            case MonsterStatusEffectType.Poison:
                break;

            case MonsterStatusEffectType.Sticky:
                break;
        }
    }

    private bool TryResolveRequest(MonsterStatusEffectRequest request, out MonsterStatusEffectRequest resolvedRequest)
    {
        resolvedRequest = default;
        if (monsterHealth == null || !monsterHealth.IsActiveForStatusEffects)
        {
            return false;
        }

        if (statusEffectProfile != null)
        {
            return statusEffectProfile.TryResolveRequest(request, out resolvedRequest);
        }

        if (!CanReceiveLegacyStatus(request.Type))
        {
            return false;
        }

        resolvedRequest = request;
        return true;
    }

    private bool CanReceiveLegacyStatus(MonsterStatusEffectType type)
    {
        switch (type)
        {
            case MonsterStatusEffectType.Burn:
                return monsterHealth.CanReceiveBurnStatus;

            case MonsterStatusEffectType.Poison:
                return monsterHealth.CanReceivePoisonStatus;

            default:
                return true;
        }
    }

    private bool CanApply(MonsterStatusEffectRequest request)
    {
        if (request.UsesDamageContext && request.DamageContext.FinalDamage <= 0)
        {
            return false;
        }

        if (!request.UsesDamageContext && request.RawDamagePerTick <= 0 && RequiresTickDamage(request.Type))
        {
            return false;
        }

        return request.IsPersistent || request.Duration > 0f;
    }

    private static bool RequiresTickDamage(MonsterStatusEffectType type)
    {
        return type == MonsterStatusEffectType.Burn ||
            type == MonsterStatusEffectType.Poison;
    }

    private void ApplyStatusStartEffects(MonsterStatusEffectRequest request)
    {
        SetStatusVisualActive(request.Type, true);

        switch (request.Type)
        {
            case MonsterStatusEffectType.Burn:
                break;

            case MonsterStatusEffectType.Poison:
                break;

        }
    }

    private static bool ModifiesMoveSpeed(MonsterStatusEffectType type)
    {
        return type == MonsterStatusEffectType.Poison ||
            type == MonsterStatusEffectType.Sticky;
    }

    private bool TryApplyImmediateMovementStatus(MonsterStatusEffectRequest request)
    {
        if (monsterMovement == null)
        {
            return false;
        }

        switch (request.Type)
        {
            case MonsterStatusEffectType.Freeze:
                monsterMovement.ApplyFreeze(request.Duration);
                return true;

            case MonsterStatusEffectType.Paralysis:
                monsterMovement.ApplyParalysis(request.Duration);
                return true;

            case MonsterStatusEffectType.Slow:
                monsterMovement.ApplySlow(GetStatusValue(request, 1f), request.Duration);
                return true;

            case MonsterStatusEffectType.PlazmaSlow:
                monsterMovement.ApplyPlazmaSlow(GetStatusValue(request, 1f), request.Duration);
                return true;

            case MonsterStatusEffectType.TraitSpeedBoost:
                monsterMovement.ApplyTraitSpeedBoost(GetStatusValue(request, 1f), request.Duration);
                return true;

            default:
                return false;
        }
    }

    private bool SetStatusVisualActive(MonsterStatusEffectType type, bool active)
    {
        if (visualBindings != null)
        {
            for (int i = 0; i < visualBindings.Count; i++)
            {
                MonsterStatusEffectVisualBinding binding = visualBindings[i];
                if (binding == null || binding.Type != type || binding.EffectObject == null)
                {
                    continue;
                }

                SetVisualObjectActive(binding.EffectObject, active);
                return true;
            }
        }

        return SetLegacyStatusVisualActive(type, active);
    }

    private bool SetLegacyStatusVisualActive(MonsterStatusEffectType type, bool active)
    {
        if (monsterHealth == null)
        {
            return false;
        }

        switch (type)
        {
            case MonsterStatusEffectType.Burn:
                monsterHealth.SetBurnStatusVisual(active);
                return true;

            case MonsterStatusEffectType.Poison:
                monsterHealth.SetPoisonStatusVisual(active);
                return true;

            default:
                return false;
        }
    }

    private void DeactivateAllStatusVisuals()
    {
        if (visualBindings == null)
        {
            return;
        }

        for (int i = 0; i < visualBindings.Count; i++)
        {
            MonsterStatusEffectVisualBinding binding = visualBindings[i];
            if (binding?.EffectObject != null)
            {
                SetVisualObjectActive(binding.EffectObject, false);
            }
        }
    }

    private static void SetVisualObjectActive(GameObject effectObject, bool active)
    {
        if (effectObject == null)
        {
            return;
        }

        if (active)
        {
            effectObject.SetActive(true);
            PlayParticles(effectObject);
            return;
        }

        StopParticles(effectObject);
        effectObject.SetActive(false);
    }

    private static void PlayParticles(GameObject effectObject)
    {
        ParticleSystem[] particleSystems = effectObject.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            ParticleSystem particleSystem = particleSystems[i];
            if (particleSystem == null)
            {
                continue;
            }

            particleSystem.Clear(true);
            particleSystem.Play(true);
        }
    }

    private static void StopParticles(GameObject effectObject)
    {
        ParticleSystem[] particleSystems = effectObject.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            ParticleSystem particleSystem = particleSystems[i];
            if (particleSystem == null)
            {
                continue;
            }

            particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    private static float GetStatusValue(MonsterStatusEffectRequest request, float fallbackValue)
    {
        return request.Value > 0f ? request.Value : fallbackValue;
    }

    private void RefreshStatusEffectSnapshots()
    {
        statusSnapshotBuffer.Clear();
        CollectStatusEffectSnapshots(statusSnapshotBuffer);
    }

    private void RefreshStatusDebugViews()
    {
        activeStatusDebugViews.Clear();
        RefreshStatusEffectSnapshots();
        for (int i = 0; i < statusSnapshotBuffer.Count; i++)
        {
            activeStatusDebugViews.Add(new MonsterStatusEffectDebugView(statusSnapshotBuffer[i]));
        }
    }

    private void CacheReferences()
    {
        if (monsterHealth == null)
        {
            monsterHealth = GetComponent<Monster_Health>();
        }

        if (monsterMovement == null)
        {
            monsterMovement = GetComponent<MonsterMovement>();
            if (monsterMovement == null)
            {
                monsterMovement = GetComponentInParent<MonsterMovement>();
            }
        }

        if (statusEffectProfile == null)
        {
            statusEffectProfile = GetComponent<MonsterStatusEffectProfile>();
        }
    }
}
