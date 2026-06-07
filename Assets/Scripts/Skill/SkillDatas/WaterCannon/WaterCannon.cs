using UnityEngine;

public class WaterCannon : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    public Collider2D hitBox;

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    GameObject sourcePrefab;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext damageContext;
    WaterCannonRuntimeData runtimeData;
    float remainingLifetime;
    float runtimeSpeed;
    bool isInitialized;
    bool hasHit;

    public GameObject CannonObject => gameObject;
    public Transform CannonTransform => transform;

    void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
        if (hitBox == null)
        {
            hitBox = GetComponentInChildren<Collider2D>();
        }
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

    public void ConfigureRuntimePool(BulletsPolling pool, GameObject prefab)
    {
        ownerPool = pool;
        sourcePrefab = prefab;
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
        hasHit = false;
        isInitialized = true;

        if (hitBox != null)
        {
            hitBox.enabled = true;
        }

        ActivatePhysics();
    }

    void TryImpact(Collider2D other)
    {
        if (!isInitialized || hasHit || other == null || !CanImpact(other))
        {
            return;
        }

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null)
        {
            return;
        }

        hasHit = true;
        damageable.TakeDamage(damageContext);
        ReturnToPool();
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
        remainingLifetime = 0f;
        runtimeSpeed = 0f;
        hasHit = false;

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
