using UnityEngine;

public class NormalBullet : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    float remainingLifetime;
    int remainingPenetration;
    bool isInitialized;

    public BulletData Data { get; private set; }

    protected virtual void Awake()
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
        Vector3 position,
        Vector2 direction,
        BulletsPolling pool,
        Transform spawnOwnerRoot)
    {
        ConfigurePool(pool, bulletData);

        ownerRoot = spawnOwnerRoot;
        transform.position = position;
        SetDirection(direction);

        remainingLifetime = Data != null ? Data.LifeTime : 0f;
        remainingPenetration = Data != null ? Mathf.Max(0, Data.Penetration) : 0;
        isInitialized = true;

        if (cachedRigidbody != null)
        {
            cachedRigidbody.simulated = true;
            cachedRigidbody.linearVelocity = moveDirection * Data.Speed;
            cachedRigidbody.angularVelocity = 0f;
        }
    }

    protected virtual void Update()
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

    protected virtual void OnTriggerEnter2D(Collider2D other)
    {
        TryImpact(other);
    }

    protected virtual void OnCollisionEnter2D(Collision2D collision)
    {
        TryImpact(collision.collider);
    }

    protected virtual void ApplyImpact(Collider2D other)
    {
        IDamageable damageable = other.GetComponent<IDamageable>();
        damageable?.TakeDamage(Data.Damage);
    }

    void TryImpact(Collider2D other)
    {
        if (!isInitialized || Data == null || other == null || !CanImpact(other))
        {
            return;
        }

        ApplyImpact(other);

        if (remainingPenetration > 0)
        {
            remainingPenetration--;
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

    protected void ReturnToPool()
    {
        if (!isInitialized)
        {
            return;
        }

        isInitialized = false;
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
