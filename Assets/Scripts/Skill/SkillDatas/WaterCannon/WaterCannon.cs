using System.Collections.Generic;
using UnityEngine;

public class WaterCannon : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    public Collider2D hitBox;

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    BulletEffectPooling effectPool;
    GameObject sourcePrefab;
    GameObject[] impactEffectPrefabs;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext damageContext;
    WaterCannonRuntimeData runtimeData;
    readonly HashSet<IDamageable> damagedTargets = new();
    float remainingLifetime;
    float runtimeSpeed;
    int hitCount;
    bool isInitialized;

    public GameObject CannonObject => gameObject;
    public Transform CannonTransform => transform;

    protected virtual void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
        if (hitBox == null)
        {
            hitBox = GetComponentInChildren<Collider2D>();
        }
    }

    protected virtual void Update()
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
        }
    }

    protected virtual void OnTriggerEnter2D(Collider2D other)
    {
        TryImpact(other);
    }

    protected virtual void OnCollisionEnter2D(Collision2D collision)
    {
        TryImpact(collision.collider);
    }

    public void ConfigureRuntimePool(BulletsPolling pool, GameObject prefab)
    {
        ownerPool = pool;
        sourcePrefab = prefab;
    }

    public void SetImpactEffectPrefabs(GameObject[] effectPrefabs)
    {
        impactEffectPrefabs = effectPrefabs;
    }

    public void Initialize(BulletsPolling pool, WaterCannonSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        damageContext = context.DamageContext;
        ownerRoot = context.OwnerRoot;
        runtimeData = context.RuntimeData;
        transform.position = context.Position;
        SetDirection(context.Direction);

        runtimeSpeed = runtimeData.Speed;
        remainingLifetime = runtimeData.LifeTime;
        hitCount = 0;
        damagedTargets.Clear();
        isInitialized = true;

        if (hitBox != null)
        {
            hitBox.enabled = true;
        }

        ActivatePhysics();
    }

    void TryImpact(Collider2D other)
    {
        if (!isInitialized || other == null || !CanImpact(other))
        {
            return;
        }

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null || damagedTargets.Contains(damageable))
        {
            return;
        }

        damagedTargets.Add(damageable);
        hitCount++;
        damageable.TakeDamage(damageContext);
        SpawnImpactEffect(other, damageable);

        if (hitCount >= MaxHitCount)
        {
            ReturnToPool();
        }
    }

    int MaxHitCount => Mathf.Max(1, runtimeData.Penetration + 1);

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
        transform.right = -moveDirection;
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

    void SpawnImpactEffect(Collider2D other, IDamageable damageable)
    {
        GameObject impactEffectPrefab = ImpactEffectUtility.SelectRandomPrefab(impactEffectPrefabs);
        if (impactEffectPrefab == null)
        {
            return;
        }

        if (effectPool == null && ownerPool != null)
        {
            effectPool = ownerPool.GetComponent<BulletEffectPooling>();
            if (effectPool == null)
            {
                effectPool = ownerPool.gameObject.AddComponent<BulletEffectPooling>();
            }
        }

        if (effectPool == null)
        {
            return;
        }

        Vector3 effectPosition = ImpactEffectUtility.GetTargetPosition(damageable, other, transform.position);
        PooledParticleEffect effect = effectPool.Spawn(impactEffectPrefab, effectPosition, transform.rotation);
        ImpactEffectUtility.ApplySortingAboveTarget(effect, damageable, other);
    }

    void ReturnToPool()
    {
        if (!isInitialized)
        {
            return;
        }

        isInitialized = false;
        damageContext = default;
        ownerRoot = null;
        runtimeData = default;
        damagedTargets.Clear();
        remainingLifetime = 0f;
        runtimeSpeed = 0f;
        hitCount = 0;
        impactEffectPrefabs = null;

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

        ownerPool?.ReleaseWaterCannon(this, sourcePrefab);
    }
}
