using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class FlameBurst : MonoBehaviour
{
    [SerializeField] private Collider2D hitBox;
    [SerializeField] private Animator animator;

    static readonly Collider2D[] HitBuffer = new Collider2D[64];
    readonly HashSet<IDamageable> damagedTargets = new();

    Transform ownerRoot;
    BulletsPolling ownerPool;
    BulletEffectPooling effectPool;
    GameObject sourcePrefab;
    DamageContext damageContext;
    FlameBurstRuntimeData runtimeData;
    Vector3 baseLocalPosition;
    Quaternion baseLocalRotation;
    Vector3 baseLocalScale;
    Coroutine activeRoutine;
    bool isInitialized;
    bool isReturningToPool;

    public GameObject BurstObject => gameObject;
    public Transform BurstTransform => transform;

    void Awake()
    {
        CacheReferences();
        baseLocalPosition = transform.localPosition;
        baseLocalRotation = transform.localRotation;
        baseLocalScale = transform.localScale;
        SetHitBoxEnabled(false);
    }

    void OnDisable()
    {
        if (isInitialized && !isReturningToPool)
        {
            ReturnToPool();
            return;
        }

        ClearRuntimeState();
    }

    public void ConfigureRuntimePool(BulletsPolling pool, GameObject prefab)
    {
        ownerPool = pool;
        sourcePrefab = prefab;
    }

    public void Initialize(BulletsPolling pool, FlameBurstSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        StopActiveRoutine();

        ownerRoot = context.OwnerRoot;
        damageContext = context.DamageContext;
        runtimeData = context.RuntimeData;
        damagedTargets.Clear();
        isInitialized = true;

        transform.position = context.WorldPosition;
        transform.rotation = context.WorldRotation;
        transform.localScale = Vector3.Scale(context.LocalScale, Vector3.one * runtimeData.RangeMultiplier);
        SetHitBoxEnabled(true);

        if (animator != null)
        {
            animator.Rebind();
            animator.Update(0f);
        }

        DealOverlapDamage();
        activeRoutine = StartCoroutine(DeactivateAfterDelay());
    }

    IEnumerator DeactivateAfterDelay()
    {
        yield return new WaitForSeconds(runtimeData.ActiveDuration);
        activeRoutine = null;
        ReturnToPool();
    }

    public void Release()
    {
        ReturnToPool();
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        TryDamage(other);
    }

    void OnTriggerStay2D(Collider2D other)
    {
        TryDamage(other);
    }

    void DealOverlapDamage()
    {
        if (hitBox == null)
        {
            return;
        }

        Physics2D.SyncTransforms();

        ContactFilter2D filter = new();
        filter.SetLayerMask(runtimeData.TargetLayers);
        filter.useTriggers = true;

        int hitCount = hitBox.Overlap(filter, HitBuffer);
        for (int index = 0; index < hitCount; index++)
        {
            TryDamage(HitBuffer[index]);
            HitBuffer[index] = null;
        }
    }

    bool TryDamage(Collider2D other)
    {
        if (!CanDamage(other))
        {
            return false;
        }

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null || !damagedTargets.Add(damageable))
        {
            return false;
        }

        Monster_Health monsterHealth = GetMonsterHealth(other, damageable);
        bool shouldIncinerate = ShouldIncinerate(monsterHealth);
        damageable.TakeDamage(damageContext);
        TryIncinerate(monsterHealth, other, damageable, shouldIncinerate);
        return true;
    }

    Monster_Health GetMonsterHealth(Collider2D other, IDamageable damageable)
    {
        if (damageable is Monster_Health monsterHealth)
        {
            return monsterHealth;
        }

        return other != null ? other.GetComponentInParent<Monster_Health>() : null;
    }

    bool ShouldIncinerate(Monster_Health monsterHealth)
    {
        return runtimeData.CanIncinerate &&
            monsterHealth != null &&
            monsterHealth.IsBurning &&
            monsterHealth.CanBeExecuted &&
            Random.value < runtimeData.IncinerationChancePercent / 100f;
    }

    void TryIncinerate(
        Monster_Health monsterHealth,
        Collider2D other,
        IDamageable damageable,
        bool shouldIncinerate)
    {
        if (!shouldIncinerate || monsterHealth == null || monsterHealth.IsDead)
        {
            return;
        }

        DamageContext incinerationDamageContext = CreateIncinerationDamageContext(monsterHealth);
        monsterHealth.TakeDamage(incinerationDamageContext);
        SpawnIncinerationEffect(other, damageable);
    }

    DamageContext CreateIncinerationDamageContext(Monster_Health monsterHealth)
    {
        int remainingHealthDamage = Mathf.Max(1, Mathf.CeilToInt(monsterHealth.CurrentHealth));
        return new DamageContext(
            damageContext.SkillId,
            damageContext.AttackerRoot,
            damageContext.AttackerAttackPower,
            remainingHealthDamage,
            remainingHealthDamage,
            true,
            true,
            100f,
            1f);
    }

    void SpawnIncinerationEffect(Collider2D other, IDamageable damageable)
    {
        GameObject impactEffectPrefab = ImpactEffectUtility.SelectRandomPrefab(runtimeData.ImpactEffectPrefabs);
        if (impactEffectPrefab == null || ownerPool == null)
        {
            return;
        }

        if (effectPool == null)
        {
            effectPool = ownerPool.GetComponent<BulletEffectPooling>();
            if (effectPool == null)
            {
                effectPool = ownerPool.gameObject.AddComponent<BulletEffectPooling>();
            }
        }

        Vector3 effectPosition = ImpactEffectUtility.GetTargetPosition(damageable, other, transform.position);
        PooledParticleEffect effect = effectPool.Spawn(impactEffectPrefab, effectPosition, impactEffectPrefab.transform.rotation);
        ImpactEffectUtility.ApplySortingAboveTarget(effect, damageable, other);
    }

    bool CanDamage(Collider2D other)
    {
        if (other == null || !other.isActiveAndEnabled)
        {
            return false;
        }

        if (ownerRoot != null && other.transform.root == ownerRoot)
        {
            return false;
        }

        int layerMask = 1 << other.gameObject.layer;
        return (runtimeData.TargetLayers.value & layerMask) != 0;
    }

    void StopActiveRoutine()
    {
        if (activeRoutine == null)
        {
            return;
        }

        StopCoroutine(activeRoutine);
        activeRoutine = null;
    }

    void ClearRuntimeState()
    {
        damagedTargets.Clear();
        ownerRoot = null;
        damageContext = default;
        runtimeData = default;
        effectPool = null;
        isInitialized = false;
        transform.localPosition = baseLocalPosition;
        transform.localRotation = baseLocalRotation;
        transform.localScale = baseLocalScale;
        SetHitBoxEnabled(false);
    }

    void ReturnToPool()
    {
        if (!isInitialized)
        {
            return;
        }

        StopActiveRoutine();

        if (ownerPool == null || sourcePrefab == null)
        {
            ClearRuntimeState();
            gameObject.SetActive(false);
            return;
        }

        isReturningToPool = true;
        ownerPool.ReleaseFlameBurst(this, sourcePrefab);
        isReturningToPool = false;
    }

    void SetHitBoxEnabled(bool value)
    {
        if (hitBox != null)
        {
            hitBox.enabled = value;
        }
    }

    void CacheReferences()
    {
        if (hitBox == null)
        {
            hitBox = GetComponentInChildren<Collider2D>(true);
        }

        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }
    }

    void Reset()
    {
        CacheReferences();
    }
}
