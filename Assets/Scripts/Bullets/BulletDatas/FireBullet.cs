using UnityEngine;

public class FireBullet : MonoBehaviour, IPoolableBullet
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    [Header("Burn Settings")]
    [SerializeField] int burnDamage = 1;
    [SerializeField] float burnDuration = 2f;
    [SerializeField] float burnTickInterval = 0.5f;

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext damageContext;
    float remainingLifetime;
    int remainingPenetration;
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

        remainingLifetime = Data != null ? Data.LifeTime : 0f;
        remainingPenetration = Data != null ? Mathf.Max(1, Data.Penetration) : 1;
        isInitialized = true;

        if (cachedRigidbody != null)
        {
            cachedRigidbody.simulated = true;
            cachedRigidbody.linearVelocity = moveDirection * Data.Speed;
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
            transform.position += (Vector3)(moveDirection * Data.Speed * Time.deltaTime);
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

        IFireStatusReceiver fireStatusReceiver = other.GetComponentInParent<IFireStatusReceiver>();
        fireStatusReceiver?.ApplyBurn(
            burnDamage,
            burnDuration,
            burnTickInterval);

        return true;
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
        return (Data.TargetLayers.value & layerMask) != 0;
    }

    void SetDirection(Vector2 direction)
    {
        moveDirection = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector2.up;
        transform.up = moveDirection;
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

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector2.zero;
            cachedRigidbody.angularVelocity = 0f;
            cachedRigidbody.simulated = false;
        }

        ownerPool?.Release(this);
    }
}
