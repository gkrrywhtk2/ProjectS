using System.Collections.Generic;
using UnityEngine;

public class CorruptionBall : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    public Collider2D hitBox;

    readonly HashSet<IDamageable> damagedTargets = new();

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    GameObject sourcePrefab;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext damageContext;
    DamageContext poisonDamageContext;
    CorruptionBallRuntimeData runtimeData;
    Vector3 baseLocalScale;
    float remainingLifetime;
    float runtimeSpeed;
    bool isInitialized;

    public GameObject BallObject => gameObject;
    public Transform BallTransform => transform;

    void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
        baseLocalScale = transform.localScale;
        if (hitBox == null)
        {
            hitBox = GetComponent<Collider2D>();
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

    public void Initialize(BulletsPolling pool, CorruptionBallSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        damageContext = context.DamageContext;
        poisonDamageContext = context.PoisonDamageContext;
        ownerRoot = context.OwnerRoot;
        runtimeData = context.RuntimeData;
        transform.position = context.Position;
        SetDirection(context.Direction);
        ApplyScale(runtimeData.ScaleMultiplier);

        runtimeSpeed = runtimeData.Speed;
        remainingLifetime = runtimeData.LifeTime;
        isInitialized = true;
        damagedTargets.Clear();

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
        if (damageable == null || !damagedTargets.Add(damageable))
        {
            return;
        }

        damageable.TakeDamage(damageContext);

        MonsterMovement movement = other.GetComponentInParent<MonsterMovement>();
        movement?.ApplySlow(runtimeData.SlowSpeedMultiplier, runtimeData.SlowDuration);

        if (runtimeData.PoisonEnabled)
        {
            Monster_Health monsterHealth = other.GetComponentInParent<Monster_Health>();
            monsterHealth?.ApplyPoison(
                poisonDamageContext,
                runtimeData.PoisonDuration,
                runtimeData.PoisonTickInterval);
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

    void SetDirection(Vector2 direction)
    {
        moveDirection = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector2.up;
        transform.up = moveDirection;
    }

    void ApplyScale(float scaleMultiplier)
    {
        float clampedScaleMultiplier = Mathf.Max(0.01f, scaleMultiplier);
        transform.localScale = baseLocalScale * clampedScaleMultiplier;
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
        poisonDamageContext = default;
        ownerRoot = null;
        runtimeData = default;
        remainingLifetime = 0f;
        runtimeSpeed = 0f;
        damagedTargets.Clear();
        transform.localScale = baseLocalScale;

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

        ownerPool?.ReleaseCorruptionBall(this, sourcePrefab);
    }
}
