using System.Collections.Generic;
using UnityEngine;

public class FireBall_Explosion : MonoBehaviour
{
    public Collider2D hitBox;

    static readonly Collider2D[] HitBuffer = new Collider2D[64];
    static readonly HashSet<IDamageable> DamagedTargets = new();

    [SerializeField, Min(0.01f)] private float referenceRadius = 1.5f;

    BulletsPolling ownerPool;
    GameObject sourcePrefab;
    Transform ownerRoot;
    DamageContext damageContext;
    MonsterStatusEffectRequest burnRequest;
    LayerMask targetLayers;
    Vector3 baseLocalScale;
    float burnChance;
    float remainingLifetime;
    bool isInitialized;

    public GameObject ExplosionObject => gameObject;
    public Transform ExplosionTransform => transform;

    void Awake()
    {
        baseLocalScale = transform.localScale;
        if (hitBox == null)
        {
            hitBox = GetComponent<Collider2D>();
        }
    }

    public void ConfigureRuntimePool(BulletsPolling pool, GameObject prefab)
    {
        ownerPool = pool;
        sourcePrefab = prefab;
    }

    public void Initialize(BulletsPolling pool, FireBallExplosionSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        transform.position = context.Position;
        damageContext = context.DamageContext;
        burnRequest = context.BurnRequest;
        burnChance = context.BurnChance;
        targetLayers = context.TargetLayers;
        ownerRoot = context.OwnerRoot;
        remainingLifetime = context.LifeTime;
        isInitialized = true;

        ApplyScale(context.Radius);
        DealExplosionDamage();
    }

    void Update()
    {
        if (!isInitialized)
        {
            return;
        }

        remainingLifetime -= Time.deltaTime;
        if (remainingLifetime <= 0f)
        {
            ReturnToPool();
        }
    }

    void ApplyScale(float radius)
    {
        float scaleMultiplier = Mathf.Max(0.01f, radius) / referenceRadius;
        transform.localScale = new Vector3(
            baseLocalScale.x * scaleMultiplier,
            baseLocalScale.y * scaleMultiplier,
            baseLocalScale.z);
    }

    void DealExplosionDamage()
    {
        if (hitBox == null)
        {
            return;
        }

        hitBox.enabled = true;
        Physics2D.SyncTransforms();

        ContactFilter2D filter = new();
        filter.SetLayerMask(targetLayers);
        filter.useTriggers = true;

        int hitCount = hitBox.Overlap(filter, HitBuffer);

        DamagedTargets.Clear();

        for (int index = 0; index < hitCount; index++)
        {
            Collider2D hit = HitBuffer[index];
            if (hit == null)
            {
                continue;
            }

            if (ownerRoot != null && hit.transform.root == ownerRoot)
            {
                continue;
            }

            IDamageable damageable = hit.GetComponentInParent<IDamageable>();
            if (damageable != null && DamagedTargets.Add(damageable))
            {
                damageable.TakeDamage(damageContext);
                TryApplyBurn(hit);
            }

            HitBuffer[index] = null;
        }

        DamagedTargets.Clear();
    }

    void TryApplyBurn(Collider2D hit)
    {
        if (burnChance <= 0f ||
            !burnRequest.UsesDamageContext ||
            burnRequest.DamageContext.FinalDamage <= 0 ||
            Random.value > burnChance)
        {
            return;
        }

        MonsterStatusEffectController statusEffectController = hit.GetComponentInParent<MonsterStatusEffectController>();
        if (statusEffectController == null)
        {
            return;
        }

        statusEffectController.Apply(burnRequest);
    }

    void ReturnToPool()
    {
        isInitialized = false;
        damageContext = default;
        burnRequest = default;
        burnChance = 0f;
        targetLayers = 0;
        ownerRoot = null;
        remainingLifetime = 0f;
        transform.localScale = baseLocalScale;

        if (hitBox != null)
        {
            hitBox.enabled = false;
        }

        ownerPool?.ReleaseFireBallExplosion(this, sourcePrefab);
    }
}
