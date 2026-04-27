using UnityEngine;

public class NormalBullet : MonoBehaviour, IPoolableBullet
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    BulletEffectPooling effectPool;
    GameObject sourcePrefab;
    GameObject impactEffectPrefab;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext damageContext;
    LayerMask runtimeTargetLayers;
    float remainingLifetime;
    int remainingPenetration;
    float runtimeSpeed;
    bool isInitialized;

    public BulletData Data { get; private set; }
    public GameObject BulletObject => gameObject;
    public Transform BulletTransform => transform;

    protected virtual void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
    }

    public void ConfigurePool(BulletsPolling pool, BulletData bulletData)
    {
        ownerPool = pool;
        Data = bulletData;
        sourcePrefab = null;
    }

    public void ConfigureRuntimePool(BulletsPolling pool, GameObject prefab)
    {
        ownerPool = pool;
        sourcePrefab = prefab;
        Data = null;
    }

    public void SetImpactEffectPrefab(GameObject effectPrefab)
    {
        impactEffectPrefab = effectPrefab;
    }

    public void Initialize(
        BulletData bulletData,
        DamageContext bulletDamageContext,
        BulletRuntimeData runtimeData,
        Vector3 position,
        Vector2 direction,
        BulletsPolling pool,
        Transform spawnOwnerRoot)
    {
        ConfigurePool(pool, bulletData);

        damageContext = bulletDamageContext;
        ownerRoot = spawnOwnerRoot;
        transform.position = position;
        SetDirection(direction);

        runtimeSpeed = runtimeData.ResolveSpeed(Data);
        remainingLifetime = runtimeData.ResolveLifeTime(Data);
        remainingPenetration = runtimeData.ResolvePenetration(Data);
        isInitialized = true;

        if (cachedRigidbody != null)
        {
            cachedRigidbody.simulated = true;
            cachedRigidbody.linearVelocity = moveDirection * runtimeSpeed;
            cachedRigidbody.angularVelocity = 0f;
        }
    }

    // public void InitializeRuntime(
    //     DamageContext bulletDamageContext,
    //     NormalBulletRuntimeData runtimeData,
    //     Vector3 position,
    //     Vector2 direction,
    //     BulletsPolling pool,
    //     GameObject prefab,
    //     Transform spawnOwnerRoot)
    // {
    //     ConfigureRuntimePool(pool, prefab);

    //     damageContext = bulletDamageContext;
    //     ownerRoot = spawnOwnerRoot;
    //     runtimeTargetLayers = runtimeData.TargetLayers;
    //     transform.position = position;
    //     SetDirection(direction);

    //     runtimeSpeed = runtimeData.Speed;
    //     remainingLifetime = runtimeData.LifeTime;
    //     remainingPenetration = runtimeData.Penetration;
    //     isInitialized = true;

    //     if (cachedRigidbody != null)
    //     {
    //         cachedRigidbody.simulated = true;
    //         cachedRigidbody.linearVelocity = moveDirection * runtimeSpeed;
    //         cachedRigidbody.angularVelocity = 0f;
    //     }
    // }

    public void Initialize(BulletsPolling pool, NormalBulletSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        ApplySpawnContext(context);
        ActivatePhysics();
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

    protected virtual bool ApplyImpact(Collider2D other)
    {
        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null)
        {
            return false;
        }

        damageable.TakeDamage(damageContext);
        SpawnImpactEffect(other);
        return true;
    }

    void TryImpact(Collider2D other)
    {
        if (!isInitialized || other == null || !CanImpact(other))
        {
            return;
        }

        if (!ApplyImpact(other))
        {
            return;
        }

        remainingPenetration--;

        if (remainingPenetration > 0)
        {
            return;
        }

        ReturnToPool();
    }

    bool CanImpact(Collider2D other)
    {
        if (ownerRoot != null && other.transform.root == ownerRoot)
        {
            return false;
        }

        int layerMask = 1 << other.gameObject.layer;
        LayerMask targetLayers = Data != null ? Data.TargetLayers : runtimeTargetLayers;
        return (targetLayers.value & layerMask) != 0;
    }

    void SetDirection(Vector2 direction)
    {
        moveDirection = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector2.up;
        transform.up = moveDirection;
    }

    void ApplySpawnContext(NormalBulletSpawnContext context)
    {
        damageContext = context.DamageContext;
        ownerRoot = context.OwnerRoot;
        runtimeTargetLayers = context.RuntimeData.TargetLayers;
        transform.position = context.Position;
        SetDirection(context.Direction);

        runtimeSpeed = context.RuntimeData.Speed;
        remainingLifetime = context.RuntimeData.LifeTime;
        remainingPenetration = context.RuntimeData.Penetration;
        isInitialized = true;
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

    void SpawnImpactEffect(Collider2D other)
    {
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

        Vector3 effectPosition = other.ClosestPoint(transform.position);
        effectPool.Spawn(impactEffectPrefab, effectPosition, transform.rotation);
    }

    protected void ReturnToPool()
    {
        if (!isInitialized)
        {
            return;
        }

        isInitialized = false;
        damageContext = default;
        ownerRoot = null;
        runtimeTargetLayers = 0;
        remainingPenetration = 0;
        runtimeSpeed = 0f;
        impactEffectPrefab = null;

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector2.zero;
            cachedRigidbody.angularVelocity = 0f;
            cachedRigidbody.simulated = false;
        }

        if (Data != null)
        {
            ownerPool?.Release(this);
            return;
        }

        ownerPool?.ReleaseNormalBullet(this, sourcePrefab);
    }
}
