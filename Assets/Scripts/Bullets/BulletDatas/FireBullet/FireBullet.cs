using UnityEngine;

public class FireBullet : MonoBehaviour, IPoolableBullet
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext damageContext;
    float remainingLifetime;
    int remainingPenetration;
    float runtimeSpeed;
    FireBulletBurnRuntimeData runtimeBurnData;
    FireBulletShockWaveRuntimeData runtimeShockWaveData;
    GameObject shockWaveEffectPrefab;
    float shockWaveEffectDuration;
    Vector2 shockWaveSpawnOffset;
    bool isInitialized;

    public BulletData Data { get; private set; }
    public GameObject BulletObject => gameObject;
    public Transform BulletTransform => transform;

    void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
    }

    public void ConfigurePool(BulletsPolling pool, BulletData bulletData)
    {
        ownerPool = pool;
        Data = bulletData;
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

    void Update()
    {
        if (!isInitialized || Data == null)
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

    void OnTriggerEnter2D(Collider2D other)
    {
        TryImpact(other);
    }

    void OnCollisionEnter2D(Collision2D collision)
    {
        TryImpact(collision.collider);
    }

    bool ApplyImpact(Collider2D other)
    {
        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null)
        {
            return false;
        }

        damageable.TakeDamage(damageContext);

        if (runtimeBurnData.EnableBurnEffect)
        {
            IFireStatusReceiver fireStatusReceiver = other.GetComponentInParent<IFireStatusReceiver>();
            fireStatusReceiver?.ApplyBurn(
                runtimeBurnData.ResolveBurnDamage(damageContext.AttackerAttackPower),
                runtimeBurnData.BurnDuration,
                runtimeBurnData.BurnTickInterval);
        }

        return true;
    }

    public void SetRuntimeBurnData(FireBulletBurnRuntimeData burnRuntimeData)
    {
        runtimeBurnData = burnRuntimeData;
    }

    public void SetRuntimeShockWaveData(FireBulletShockWaveRuntimeData shockWaveRuntimeData)
    {
        runtimeShockWaveData = shockWaveRuntimeData;
    }

    public void SetShockWaveEffect(GameObject effectPrefab, float effectDuration, Vector2 spawnOffset)
    {
        shockWaveEffectPrefab = effectPrefab;
        shockWaveEffectDuration = Mathf.Max(0f, effectDuration);
        shockWaveSpawnOffset = spawnOffset;
    }

    void TryImpact(Collider2D other)
    {
        if (!isInitialized || Data == null || other == null || !CanImpact(other))
        {
            return;
        }

        if (!ApplyImpact(other))
        {
            return;
        }

        Vector2 impactPoint = other.ClosestPoint(transform.position);
        remainingPenetration--;

        if (remainingPenetration > 0)
        {
            return;
        }

        TriggerShockWave(impactPoint);
        ReturnToPool();
    }

    bool CanImpact(Collider2D other)
    {
        if (ownerRoot != null && other.transform.root == ownerRoot)
        {
            return false;
        }

        int layerMask = 1 << other.gameObject.layer;
        return (Data.TargetLayers.value & layerMask) != 0;
    }

    void SetDirection(Vector2 direction)
    {
        moveDirection = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector2.left;
        transform.right = -moveDirection;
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
        remainingPenetration = 0;
        runtimeSpeed = 0f;
        runtimeBurnData = new FireBulletBurnRuntimeData(false, 0f, 0f, 0.5f);
        runtimeShockWaveData = new FireBulletShockWaveRuntimeData(false, 0f, 0f);
        shockWaveEffectPrefab = null;
        shockWaveEffectDuration = 0f;
        shockWaveSpawnOffset = Vector2.zero;

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector2.zero;
            cachedRigidbody.angularVelocity = 0f;
            cachedRigidbody.simulated = false;
        }

        ownerPool?.Release(this);
    }

    void OnEnable()
    {
        runtimeBurnData = new FireBulletBurnRuntimeData(false, 0f, 0f, 0.5f);
        runtimeShockWaveData = new FireBulletShockWaveRuntimeData(false, 0f, 0f);
        shockWaveEffectPrefab = null;
        shockWaveEffectDuration = 0f;
        shockWaveSpawnOffset = Vector2.zero;
    }

    void TriggerShockWave(Vector2 center)
    {
        if (!runtimeShockWaveData.EnableShockWave || runtimeShockWaveData.Radius <= 0f)
        {
            return;
        }

        SpawnShockWave(center, BuildShockWaveDamageContext());
    }

    DamageContext BuildShockWaveDamageContext()
    {
        float baseDamage = Mathf.Max(0f, damageContext.AttackerAttackPower) * (runtimeShockWaveData.DamageCoefficientPercent / 100f);
        int finalDamage = runtimeShockWaveData.ResolveDamage(damageContext.AttackerAttackPower);

        return new DamageContext(
            damageContext.SourceBulletData,
            damageContext.AttackerRoot,
            damageContext.AttackerAttackPower,
            baseDamage,
            finalDamage,
            false,
            false,
            0f,
            1f);
    }

    void SpawnShockWave(Vector2 center, DamageContext shockWaveDamageContext)
    {
        if (shockWaveEffectPrefab == null)
        {
            return;
        }

        Vector2 spawnPosition = center + ResolveShockWaveWorldOffset();
        GameObject shockWaveEffect = Instantiate(shockWaveEffectPrefab, spawnPosition, Quaternion.identity);
        FireBulletShockWave shockWave = shockWaveEffect.GetComponent<FireBulletShockWave>();
        if (shockWave != null)
        {
            shockWave.Initialize(
                shockWaveDamageContext,
                ownerRoot,
                Data != null ? Data.TargetLayers : Physics2D.DefaultRaycastLayers,
                runtimeShockWaveData.Radius,
                shockWaveEffectDuration);
            return;
        }

        if (shockWaveEffectDuration > 0f)
        {
            Destroy(shockWaveEffect, shockWaveEffectDuration);
        }
    }

    Vector2 ResolveShockWaveWorldOffset()
    {
        Vector2 forward = moveDirection.sqrMagnitude > MinDirectionSqrMagnitude ? moveDirection.normalized : Vector2.right;
        Vector2 right = new(forward.y, -forward.x);
        return (right * shockWaveSpawnOffset.x) + (forward * shockWaveSpawnOffset.y);
    }
}
