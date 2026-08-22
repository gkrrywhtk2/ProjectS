using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

public class Barrel_Roll : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    class ContactState
    {
        public int ContactCount { get; set; }
        public float DamageTickTimer { get; set; }
    }

    public Collider2D hitBox;

    readonly Dictionary<Collider2D, IDamageable> activeColliderTargets = new();
    readonly Dictionary<IDamageable, ContactState> activeTargetContacts = new();
    readonly HashSet<IDamageable> initialEffectTargets = new();
    readonly List<IDamageable> damageTickTargets = new();

    Rigidbody2D cachedRigidbody;
    BulletsPolling ownerPool;
    GameObject sourcePrefab;
    GameObject explosionPrefab;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext contactDamageContext;
    DamageContext explosionDamageContext;
    BarrelRollRuntimeData runtimeData;
    Vector3 baseLocalScale;
    float remainingLifetime;
    float explosionTimer;
    float runtimeSpeed;
    bool isInitialized;

    public GameObject BarrelObject => gameObject;
    public Transform BarrelTransform => transform;

    void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
        baseLocalScale = transform.localScale;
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

        if (TryHandleManualDetonation())
        {
            return;
        }

        remainingLifetime -= Time.deltaTime;
        explosionTimer -= Time.deltaTime;

        if (explosionTimer <= 0f || remainingLifetime <= 0f)
        {
            ExplodeAndReturn();
            return;
        }

        ProcessDamageTicks(Time.deltaTime);
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        TryRegisterContact(other);
    }

    void OnTriggerStay2D(Collider2D other)
    {
        TryRegisterContact(other);
    }

    void OnTriggerExit2D(Collider2D other)
    {
        UnregisterContact(other);
    }

    void OnCollisionEnter2D(Collision2D collision)
    {
        TryRegisterContact(collision.collider);
    }

    void OnCollisionStay2D(Collision2D collision)
    {
        TryRegisterContact(collision.collider);
    }

    void OnCollisionExit2D(Collision2D collision)
    {
        UnregisterContact(collision.collider);
    }

    public void ConfigureRuntimePool(BulletsPolling pool, GameObject prefab)
    {
        ownerPool = pool;
        sourcePrefab = prefab;
    }

    public void Initialize(BulletsPolling pool, BarrelRollSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        explosionPrefab = context.ExplosionPrefab;
        contactDamageContext = context.ContactDamageContext;
        explosionDamageContext = context.ExplosionDamageContext;
        ownerRoot = context.OwnerRoot;
        runtimeData = context.RuntimeData;
        transform.position = context.Position;
        SetDirection(context.Direction);
        ApplyScale(runtimeData.ScaleMultiplier);

        runtimeSpeed = runtimeData.Speed;
        remainingLifetime = runtimeData.LifeTime;
        explosionTimer = Random.Range(runtimeData.MinExplosionDelay, runtimeData.MaxExplosionDelay);
        isInitialized = true;
        ClearContactState();

        if (hitBox != null)
        {
            hitBox.enabled = true;
        }

        ActivatePhysics();
    }

    void TryRegisterContact(Collider2D other)
    {
        if (!isInitialized || other == null || !CanImpact(other))
        {
            return;
        }

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null || activeColliderTargets.ContainsKey(other))
        {
            return;
        }

        activeColliderTargets.Add(other, damageable);
        if (!activeTargetContacts.TryGetValue(damageable, out ContactState contactState))
        {
            contactState = new ContactState();
            activeTargetContacts.Add(damageable, contactState);
            DealTickDamage(damageable);
            contactState.DamageTickTimer = runtimeData.DamageTickInterval;
        }

        contactState.ContactCount++;
        TryApplyInitialContactEffects(other, damageable);
    }

    void UnregisterContact(Collider2D other)
    {
        if (other == null || !activeColliderTargets.Remove(other, out IDamageable damageable))
        {
            return;
        }

        if (!activeTargetContacts.TryGetValue(damageable, out ContactState contactState))
        {
            return;
        }

        contactState.ContactCount--;
        if (contactState.ContactCount <= 0)
        {
            activeTargetContacts.Remove(damageable);
        }
    }

    void ProcessDamageTicks(float deltaTime)
    {
        if (activeTargetContacts.Count <= 0)
        {
            return;
        }

        damageTickTargets.Clear();
        foreach (IDamageable damageable in activeTargetContacts.Keys)
        {
            damageTickTargets.Add(damageable);
        }

        foreach (IDamageable damageable in damageTickTargets)
        {
            if (!activeTargetContacts.TryGetValue(damageable, out ContactState contactState))
            {
                continue;
            }

            contactState.DamageTickTimer -= deltaTime;
            while (contactState.DamageTickTimer <= 0f)
            {
                DealTickDamage(damageable);
                contactState.DamageTickTimer += runtimeData.DamageTickInterval;
            }
        }
    }

    void DealTickDamage(IDamageable damageable)
    {
        damageable.TakeDamage(contactDamageContext);
    }

    void TryApplyInitialContactEffects(Collider2D other, IDamageable damageable)
    {
        if (!initialEffectTargets.Add(damageable))
        {
            return;
        }

        MonsterMovement movement = other.GetComponentInParent<MonsterMovement>();
        if (movement != null)
        {
            ApplySideKnockback(other.transform, movement);
        }

        if (!runtimeData.StickyEnabled)
        {
            return;
        }

        if (Random.value > runtimeData.StickyApplyChance)
        {
            return;
        }

        MonsterStatusEffectController statusEffectController = other.GetComponentInParent<MonsterStatusEffectController>();
        statusEffectController?.Apply(runtimeData.StickyRequest);
    }

    bool TryHandleManualDetonation()
    {
        if (!runtimeData.ManualDetonationEnabled || hitBox == null)
        {
            return false;
        }

        if (Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame &&
            IsScreenPointInsideHitBox(Mouse.current.position.ReadValue()))
        {
            ExplodeAndReturn();
            return true;
        }

        if (Touchscreen.current == null)
        {
            return false;
        }

        foreach (var touch in Touchscreen.current.touches)
        {
            if (touch.press.wasPressedThisFrame &&
                IsScreenPointInsideHitBox(touch.position.ReadValue()))
            {
                ExplodeAndReturn();
                return true;
            }
        }

        return false;
    }

    bool IsScreenPointInsideHitBox(Vector2 screenPosition)
    {
        Camera mainCamera = Camera.main;
        if (mainCamera == null)
        {
            return false;
        }

        Vector3 screenPoint = screenPosition;
        screenPoint.z = Mathf.Abs(transform.position.z - mainCamera.transform.position.z);
        Vector3 worldPosition = mainCamera.ScreenToWorldPoint(screenPoint);
        return hitBox.OverlapPoint(worldPosition);
    }

    void ApplySideKnockback(Transform targetTransform, MonsterMovement movement)
    {
        if (runtimeData.KnockbackForce <= 0f || runtimeData.KnockbackDuration <= 0f)
        {
            return;
        }

        Vector2 sideDirection = new(-moveDirection.y, moveDirection.x);
        if (targetTransform != null)
        {
            Vector2 toTarget = targetTransform.position - transform.position;
            float sideDot = Vector2.Dot(toTarget, sideDirection);
            if (Mathf.Abs(sideDot) > 0.001f)
            {
                sideDirection *= Mathf.Sign(sideDot);
            }
            else if (Random.value < 0.5f)
            {
                sideDirection *= -1f;
            }
        }

        movement.ApplyKnockback(sideDirection.normalized * runtimeData.KnockbackForce, runtimeData.KnockbackDuration);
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

    void ExplodeAndReturn()
    {
        SpawnExplosion();
        ReturnToPool();
    }

    void SpawnExplosion()
    {
        if (ownerPool == null || explosionPrefab == null)
        {
            return;
        }

        BarrelRollExplosionSpawnContext explosionContext = new(
            explosionPrefab,
            explosionDamageContext,
            transform.position,
            runtimeData.ExplosionRadius,
            runtimeData.ExplosionLifeTime,
            runtimeData.TargetLayers,
            ownerRoot);

        ownerPool.SpawnBarrelRollExplosion(runtimeData.ExplosionInitialPoolSize, explosionContext);
    }

    void ReturnToPool()
    {
        if (!isInitialized)
        {
            return;
        }

        isInitialized = false;
        explosionPrefab = null;
        contactDamageContext = default;
        explosionDamageContext = default;
        ownerRoot = null;
        runtimeData = default;
        remainingLifetime = 0f;
        explosionTimer = 0f;
        runtimeSpeed = 0f;
        ClearContactState();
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

        ownerPool?.ReleaseBarrelRoll(this, sourcePrefab);
    }

    void ClearContactState()
    {
        activeColliderTargets.Clear();
        activeTargetContacts.Clear();
        initialEffectTargets.Clear();
    }
}
