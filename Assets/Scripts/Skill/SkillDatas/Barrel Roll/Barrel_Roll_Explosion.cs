using UnityEngine;
using System.Collections.Generic;

public class Barrel_Roll_Explosion : MonoBehaviour
{
    public Collider2D hitBox;

    static readonly Collider2D[] HitBuffer = new Collider2D[64];
    static readonly HashSet<IDamageable> DamagedTargets = new();

    [SerializeField, Min(0.01f)] private float referenceRadius = 1.5f;

    BulletsPolling ownerPool;
    GameObject sourcePrefab;
    Transform ownerRoot;
    DamageContext damageContext;
    LayerMask targetLayers;
    Vector3 baseLocalScale;
    bool isInitialized;

    public GameObject ExplosionObject => gameObject;
    public Transform ExplosionTransform => transform;

    void Awake()
    {
        baseLocalScale = transform.localScale;
        if (hitBox == null)
        {
            hitBox = GetComponentInChildren<Collider2D>();
        }
    }

    public void ConfigureRuntimePool(BulletsPolling pool, GameObject prefab)
    {
        ownerPool = pool;
        sourcePrefab = prefab;
    }

    public void Initialize(BulletsPolling pool, BarrelRollExplosionSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        transform.position = context.Position;
        damageContext = context.DamageContext;
        targetLayers = context.TargetLayers;
        ownerRoot = context.OwnerRoot;
        isInitialized = true;

        ApplyScale(context.Radius);
        DealExplosionDamage();
    }

    public void Release()
    {
        ReturnToPool();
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
            }

            HitBuffer[index] = null;
        }

        DamagedTargets.Clear();
    }

    void ReturnToPool()
    {
        if (!isInitialized)
        {
            return;
        }

        isInitialized = false;
        damageContext = default;
        targetLayers = 0;
        ownerRoot = null;
        transform.localScale = baseLocalScale;

        if (hitBox != null)
        {
            hitBox.enabled = false;
        }

        ownerPool?.ReleaseBarrelRollExplosion(this, sourcePrefab);
    }
}
