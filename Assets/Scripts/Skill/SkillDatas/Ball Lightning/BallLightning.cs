using System.Collections.Generic;
using UnityEngine;

public class BallLightning : MonoBehaviour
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
    BallLightningRuntimeData runtimeData;
    float remainingLifetime;
    float runtimeSpeed;
    int remainingPenetration;
    bool isInitialized;

    public GameObject BallObject => gameObject;
    public Transform BallTransform => transform;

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

    public void Initialize(BulletsPolling pool, BallLightningSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        damageContext = context.DamageContext;
        ownerRoot = context.OwnerRoot;
        runtimeData = context.RuntimeData;
        transform.position = context.Position;
        SetDirection(context.Direction);

        runtimeSpeed = runtimeData.Speed;
        remainingLifetime = runtimeData.LifeTime;
        remainingPenetration = Mathf.Max(0, runtimeData.Penetration);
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

        Monster_Health monsterHealth = other.GetComponentInParent<Monster_Health>();
        bool wasDead = monsterHealth != null && monsterHealth.IsDead;
        Vector3 impactPosition = monsterHealth != null ? monsterHealth.transform.position : other.transform.position;

        damageable.TakeDamage(damageContext);
        TrySpawnPlazmaBall(monsterHealth, wasDead, impactPosition);
        TryApplyParalysis(other);

        remainingPenetration--;
        if (remainingPenetration < 0)
        {
            ReturnToPool();
        }
    }

    void TryApplyParalysis(Collider2D other)
    {
        if (runtimeData.ParalysisChance <= 0f || Random.value > runtimeData.ParalysisChance)
        {
            return;
        }

        MonsterMovement movement = other.GetComponentInParent<MonsterMovement>();
        movement?.ApplyFreeze(runtimeData.ParalysisDuration);
    }

    void TrySpawnPlazmaBall(Monster_Health monsterHealth, bool wasDead, Vector3 position)
    {
        if (!runtimeData.PlazmaBallEnabled ||
            runtimeData.PlazmaBallPrefab == null ||
            monsterHealth == null ||
            wasDead ||
            !monsterHealth.IsDead)
        {
            return;
        }

        GameObject plazmaBallObject = Instantiate(
            runtimeData.PlazmaBallPrefab,
            position,
            runtimeData.PlazmaBallPrefab.transform.rotation,
            GetEffectRootObject());

        PlazmaBall plazmaBall = plazmaBallObject.GetComponentInChildren<PlazmaBall>(true);
        if (plazmaBall != null)
        {
            plazmaBall.Initialize(runtimeData);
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
        transform.right = moveDirection;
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
        remainingPenetration = 0;
        damagedTargets.Clear();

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

        ownerPool?.ReleaseBallLightning(this, sourcePrefab);
    }

    Transform GetEffectRootObject()
    {
        BulletEffectPooling effectPooling = FindFirstObjectByType<BulletEffectPooling>();
        return effectPooling != null ? effectPooling.RootObject : null;
    }
}
