using UnityEngine;

public class FireBall : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    public Collider2D hitBox;

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    GameObject sourcePrefab;
    GameObject explosionPrefab;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext directDamageContext;
    DamageContext explosionDamageContext;
    FireBallRuntimeData runtimeData;
    float remainingLifetime;
    int remainingPenetration;
    float runtimeSpeed;
    bool isInitialized;

    public GameObject BulletObject => gameObject;
    public Transform BulletTransform => transform;

    void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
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

    public void Initialize(BulletsPolling pool, FireBallSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        directDamageContext = context.DirectDamageContext;
        explosionDamageContext = context.ExplosionDamageContext;
        ownerRoot = context.OwnerRoot;
        runtimeData = context.RuntimeData;
        explosionPrefab = context.ExplosionPrefab;
        transform.position = context.Position;
        SetDirection(context.Direction);

        runtimeSpeed = runtimeData.Speed;
        remainingLifetime = runtimeData.LifeTime;
        remainingPenetration = runtimeData.Penetration;
        isInitialized = true;

        if (hitBox != null)
        {
            hitBox.enabled = true;
        }

        ActivatePhysics();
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

    void TryImpact(Collider2D other)
    {
        if (!isInitialized || other == null || !CanImpact(other))
        {
            return;
        }

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null)
        {
            return;
        }

        damageable.TakeDamage(directDamageContext);
        remainingPenetration--;

        if (remainingPenetration < 0)
        {
            ExplodeAndReturn();
        }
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

        void ExplodeAndReturn()
    {
        if (!isInitialized)
        {
            return;
        }

        Vector3 explosionPosition = transform.position + transform.up * runtimeData.ExplosionForwardOffset;

        ownerPool?.SpawnFireBallExplosion(
            runtimeData.ExplosionInitialPoolSize,
            new FireBallExplosionSpawnContext(
                explosionPrefab,
                explosionDamageContext,
                explosionPosition,
                runtimeData.ExplosionRadius,
                runtimeData.ExplosionLifeTime,
                runtimeData.TargetLayers,
                ownerRoot,
                runtimeData.BurnDamageContext,
                runtimeData.BurnChance,
                runtimeData.BurnTickInterval));

        ReturnToPool();
    }

    void SetDirection(Vector2 direction)
    {
        moveDirection = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector2.up;
        transform.up = moveDirection;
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
        isInitialized = false;
        directDamageContext = default;
        explosionDamageContext = default;
        ownerRoot = null;
        runtimeData = default;
        remainingPenetration = 0;
        runtimeSpeed = 0f;
        explosionPrefab = null;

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

        ownerPool?.ReleaseFireBall(this, sourcePrefab);
    }
}
