using UnityEngine;

public class Shuriken : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    [Header("Visual")]
    [SerializeField] private Transform visualRoot;
    [SerializeField] private float rotationSpeed;

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    BulletEffectPooling effectPool;
    GameObject sourcePrefab;
    GameObject[] impactEffectPrefabs;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext damageContext;
    LayerMask runtimeTargetLayers;
    float remainingLifetime;
    int remainingPenetration;
    int piercedTargetCount;
    float runtimeSpeed;
    float damageBonusPerPenetrationPercent;
    bool isInitialized;

    public GameObject BulletObject => gameObject;
    public Transform BulletTransform => transform;

    protected virtual void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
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

    public void SetRotationSpeed(float degreesPerSecond)
    {
        rotationSpeed = degreesPerSecond;
    }

    public void Initialize(BulletsPolling pool, ShurikenSpawnContext context)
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

        RotateVisual();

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

        damageable.TakeDamage(GetCurrentDamageContext());
        SpawnImpactEffect(other, damageable);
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
        piercedTargetCount++;

        if (remainingPenetration >= 0)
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
        return (runtimeTargetLayers.value & layerMask) != 0;
    }

    void SetDirection(Vector2 direction)
    {
        moveDirection = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector2.up;
        transform.up = moveDirection;
    }

    void ApplySpawnContext(ShurikenSpawnContext context)
    {
        damageContext = context.DamageContext;
        ownerRoot = context.OwnerRoot;
        runtimeTargetLayers = context.RuntimeData.TargetLayers;
        transform.position = context.Position;
        SetDirection(context.Direction);

        runtimeSpeed = context.RuntimeData.Speed;
        remainingLifetime = context.RuntimeData.LifeTime;
        remainingPenetration = context.RuntimeData.Penetration;
        piercedTargetCount = 0;
        damageBonusPerPenetrationPercent = context.RuntimeData.DamageBonusPerPenetrationPercent;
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

    void RotateVisual()
    {
        if (Mathf.Approximately(rotationSpeed, 0f))
        {
            return;
        }

        Transform rotateTarget = visualRoot != null ? visualRoot : transform;
        rotateTarget.Rotate(0f, 0f, rotationSpeed * Time.deltaTime, Space.Self);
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

    DamageContext GetCurrentDamageContext()
    {
        if (piercedTargetCount <= 0 || damageBonusPerPenetrationPercent <= 0f)
        {
            return damageContext;
        }

        float damageMultiplier = 1f + (damageBonusPerPenetrationPercent * piercedTargetCount / 100f);
        int finalDamage = Mathf.Max(1, Mathf.RoundToInt(damageContext.FinalDamage * damageMultiplier));

        return new DamageContext(
            damageContext.SkillId,
            damageContext.AttackerRoot,
            damageContext.AttackerAttackPower,
            damageContext.BaseDamage,
            finalDamage,
            damageContext.CanCritical,
            damageContext.IsCritical,
            damageContext.CriticalChance,
            damageContext.CriticalDamageMultiplier);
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
        piercedTargetCount = 0;
        runtimeSpeed = 0f;
        damageBonusPerPenetrationPercent = 0f;
        impactEffectPrefabs = null;
        rotationSpeed = 0f;

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector2.zero;
            cachedRigidbody.angularVelocity = 0f;
            cachedRigidbody.simulated = false;
        }

        ownerPool?.ReleaseShuriken(this, sourcePrefab);
    }
}
