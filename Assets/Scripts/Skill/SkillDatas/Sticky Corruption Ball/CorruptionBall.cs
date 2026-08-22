using System.Collections.Generic;
using UnityEngine;

public class CorruptionBall : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    class ContactState
    {
        public int ContactCount { get; set; }
        public float DamageTickTimer { get; set; }
    }

    public Collider2D hitBox;

    readonly Dictionary<Collider2D, IDamageable> activeColliderTargets = new();
    readonly Dictionary<IDamageable, ContactState> activeTargetContacts = new();
    readonly HashSet<IDamageable> initialEffectTargets = new();
    readonly List<IDamageable> damageTickTargets = new();

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    GameObject sourcePrefab;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext damageContext;
    DamageContext poisonDamageContext;
    CorruptionBallRuntimeData runtimeData;
    Vector3 baseLocalScale;
    float remainingLifetime;
    float runtimeSpeed;
    bool isInitialized;

    public GameObject BallObject => gameObject;
    public Transform BallTransform => transform;

    void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
        baseLocalScale = transform.localScale;
        if (hitBox == null)
        {
            hitBox = GetComponent<Collider2D>();
        }
    }

    void Update()
    {
        if (!isInitialized)
        {
            return;
        }

        if (cachedRigidbody == null)
        {
            transform.position += (Vector3)(moveDirection * runtimeSpeed * Time.deltaTime);
        }

        remainingLifetime -= Time.deltaTime;
        if (remainingLifetime <= 0f)
        {
            ReturnToPool();
            return;
        }

        ProcessDamageTicks(Time.deltaTime);
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        TryRegisterContact(other);
    }

    void OnTriggerStay2D(Collider2D other)
    {
        TryRegisterContact(other);
    }

    void OnTriggerExit2D(Collider2D other)
    {
        UnregisterContact(other);
    }

    void OnCollisionEnter2D(Collision2D collision)
    {
        TryRegisterContact(collision.collider);
    }

    void OnCollisionStay2D(Collision2D collision)
    {
        TryRegisterContact(collision.collider);
    }

    void OnCollisionExit2D(Collision2D collision)
    {
        UnregisterContact(collision.collider);
    }

    public void ConfigureRuntimePool(BulletsPolling pool, GameObject prefab)
    {
        ownerPool = pool;
        sourcePrefab = prefab;
    }

    public void Initialize(BulletsPolling pool, CorruptionBallSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        damageContext = context.DamageContext;
        poisonDamageContext = context.PoisonDamageContext;
        ownerRoot = context.OwnerRoot;
        runtimeData = context.RuntimeData;
        transform.position = context.Position;
        SetDirection(context.Direction);
        ApplyScale(runtimeData.ScaleMultiplier);

        runtimeSpeed = runtimeData.Speed;
        remainingLifetime = runtimeData.LifeTime;
        isInitialized = true;
        ClearContactState();

        if (hitBox != null)
        {
            hitBox.enabled = true;
        }

        ActivatePhysics();
    }

    void TryRegisterContact(Collider2D other)
    {
        if (!isInitialized || other == null || !CanImpact(other))
        {
            return;
        }

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null || activeColliderTargets.ContainsKey(other))
        {
            return;
        }

        activeColliderTargets.Add(other, damageable);
        if (!activeTargetContacts.TryGetValue(damageable, out ContactState contactState))
        {
            contactState = new ContactState();
            activeTargetContacts.Add(damageable, contactState);
            DealTickDamage(damageable);
            contactState.DamageTickTimer = runtimeData.DamageTickInterval;
        }

        contactState.ContactCount++;
        TryApplyInitialEffects(other, damageable);
    }

    void UnregisterContact(Collider2D other)
    {
        if (other == null || !activeColliderTargets.Remove(other, out IDamageable damageable))
        {
            return;
        }

        if (!activeTargetContacts.TryGetValue(damageable, out ContactState contactState))
        {
            return;
        }

        contactState.ContactCount--;
        if (contactState.ContactCount <= 0)
        {
            activeTargetContacts.Remove(damageable);
        }
    }

    void ProcessDamageTicks(float deltaTime)
    {
        if (activeTargetContacts.Count <= 0)
        {
            return;
        }

        damageTickTargets.Clear();
        foreach (IDamageable damageable in activeTargetContacts.Keys)
        {
            damageTickTargets.Add(damageable);
        }

        foreach (IDamageable damageable in damageTickTargets)
        {
            if (!activeTargetContacts.TryGetValue(damageable, out ContactState contactState))
            {
                continue;
            }

            contactState.DamageTickTimer -= deltaTime;
            while (contactState.DamageTickTimer <= 0f)
            {
                DealTickDamage(damageable);
                contactState.DamageTickTimer += runtimeData.DamageTickInterval;
            }
        }
    }

    void DealTickDamage(IDamageable damageable)
    {
        damageable.TakeDamage(GetTickDamageContext(damageable));
    }

    DamageContext GetTickDamageContext(IDamageable damageable)
    {
        if (runtimeData.NerveToxinDamageBonusPercent <= 0f || !HasNerveToxinStatus(damageable))
        {
            return damageContext;
        }

        float damageMultiplier = 1f + runtimeData.NerveToxinDamageBonusPercent / 100f;
        DamageContext nerveToxinDamageContext = new(
            damageContext.SkillId,
            damageContext.AttackerRoot,
            damageContext.AttackerAttackPower,
            damageContext.BaseDamage * damageMultiplier,
            Mathf.Max(1, Mathf.RoundToInt(damageContext.FinalDamage * damageMultiplier)),
            damageContext.CanCritical,
            damageContext.IsCritical,
            damageContext.CriticalChance,
            damageContext.CriticalDamageMultiplier);

        Debug.Log(
            $"[CorruptionBall] NerveToxin damage bonus applied. BaseDamageWithoutNerveToxin: {damageContext.FinalDamage}, CurrentDamage: {nerveToxinDamageContext.FinalDamage}, BonusPercent: {runtimeData.NerveToxinDamageBonusPercent}%",
            this);

        return nerveToxinDamageContext;
    }

    void TryApplyInitialEffects(Collider2D other, IDamageable damageable)
    {
        if (!initialEffectTargets.Add(damageable))
        {
            return;
        }

        MonsterMovement movement = other.GetComponentInParent<MonsterMovement>();
        if (movement != null)
        {
            ApplyInitialKnockback(other.transform, movement);
            movement.ApplySlow(runtimeData.SlowSpeedMultiplier, runtimeData.SlowDuration);
        }

        if (runtimeData.PoisonEnabled)
        {
            ApplyPoisonStatuses(other);
        }
    }

    void ApplyPoisonStatuses(Collider2D targetCollider)
    {
        MonsterStatusEffectController statusController = targetCollider.GetComponentInParent<MonsterStatusEffectController>();
        if (statusController != null)
        {
            bool poisonApplied = statusController.Apply(MonsterStatusEffectRequest.DamageContextTick(
                MonsterStatusEffectType.Poison,
                poisonDamageContext,
                runtimeData.PoisonDuration,
                runtimeData.PoisonTickInterval));

            if (poisonApplied && runtimeData.NerveToxinDamageBonusPercent > 0f)
            {
                statusController.Apply(MonsterStatusEffectRequest.Timed(
                    MonsterStatusEffectType.NerveToxin,
                    runtimeData.PoisonDuration,
                    value: runtimeData.NerveToxinDamageBonusPercent));
            }

            return;
        }

        Monster_Health monsterHealth = targetCollider.GetComponentInParent<Monster_Health>();
        monsterHealth?.ApplyPoison(
            poisonDamageContext,
            runtimeData.PoisonDuration,
            runtimeData.PoisonTickInterval);
    }

    bool HasNerveToxinStatus(IDamageable damageable)
    {
        if (damageable is not Monster_Health monsterHealth)
        {
            return false;
        }

        MonsterStatusEffectController statusController = monsterHealth.GetComponentInParent<MonsterStatusEffectController>();
        if (statusController != null)
        {
            return statusController.HasStatus(MonsterStatusEffectType.NerveToxin);
        }

        return monsterHealth.IsPoisoned;
    }

    void ApplyInitialKnockback(Transform targetTransform, MonsterMovement movement)
    {
        if (runtimeData.InitialKnockbackForce <= 0f || runtimeData.InitialKnockbackDuration <= 0f)
        {
            return;
        }

        Vector2 knockbackDirection = moveDirection;
        if (targetTransform != null)
        {
            Vector2 awayFromBall = targetTransform.position - transform.position;
            if (awayFromBall.sqrMagnitude > MinDirectionSqrMagnitude)
            {
                knockbackDirection = awayFromBall.normalized;
            }
        }

        movement.ApplyKnockback(
            knockbackDirection.normalized * runtimeData.InitialKnockbackForce,
            runtimeData.InitialKnockbackDuration);
    }

    bool CanImpact(Collider2D other)
    {
        if (ownerRoot != null && other.transform.root == ownerRoot)
        {
            return false;
        }

        int layerMask = 1 << other.gameObject.layer;
        return (runtimeData.TargetLayers.value & layerMask) != 0;
    }

    void SetDirection(Vector2 direction)
    {
        moveDirection = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector2.up;
        transform.up = moveDirection;
    }

    void ApplyScale(float scaleMultiplier)
    {
        float clampedScaleMultiplier = Mathf.Max(0.01f, scaleMultiplier);
        transform.localScale = baseLocalScale * clampedScaleMultiplier;
    }

    void ActivatePhysics()
    {
        if (cachedRigidbody == null)
        {
            return;
        }

        cachedRigidbody.simulated = true;
        cachedRigidbody.linearVelocity = moveDirection * runtimeSpeed;
        cachedRigidbody.angularVelocity = 0f;
    }

    void ReturnToPool()
    {
        if (!isInitialized)
        {
            return;
        }

        isInitialized = false;
        damageContext = default;
        poisonDamageContext = default;
        ownerRoot = null;
        runtimeData = default;
        remainingLifetime = 0f;
        runtimeSpeed = 0f;
        ClearContactState();
        transform.localScale = baseLocalScale;

        if (hitBox != null)
        {
            hitBox.enabled = false;
        }

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector2.zero;
            cachedRigidbody.angularVelocity = 0f;
            cachedRigidbody.simulated = false;
        }

        ownerPool?.ReleaseCorruptionBall(this, sourcePrefab);
    }

    void ClearContactState()
    {
        activeColliderTargets.Clear();
        activeTargetContacts.Clear();
        initialEffectTargets.Clear();
    }
}
