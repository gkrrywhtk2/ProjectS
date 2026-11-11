using System.Collections.Generic;
using UnityEngine;

public class Tornado : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    class ContactState
    {
        public int ContactCount { get; set; }
        public float DamageTickTimer { get; set; }
        public Transform TargetTransform { get; set; }
        public MonsterMovement Movement { get; set; }
        public Monster_Health MonsterHealth { get; set; }
    }

    [Header("Hitbox")]
    [SerializeField] private Collider2D hitbox;

    [Header("Random Movement")]
    [SerializeField, Min(0.05f)] private float randomDirectionInterval = 0.8f;
    [SerializeField, Range(0f, 180f)] private float randomTurnAngle = 85f;
    [SerializeField, Range(0f, 1f)] private float initialDirectionWeight = 0.35f;
    [SerializeField, Range(0f, 0.5f)] private float viewportPadding = 0.06f;

    [Header("Movement Pause")]
    [SerializeField, Range(0f, 1f)] private float pauseChanceOnDirectionChange = 0.25f;
    [SerializeField, Min(0f)] private float minPauseDuration = 0.15f;
    [SerializeField, Min(0f)] private float maxPauseDuration = 0.45f;

    [Header("End Visual")]
    [SerializeField, Min(0.01f)] private float shrinkDuration = 0.25f;

    readonly Dictionary<Collider2D, IDamageable> activeColliderTargets = new();
    readonly Dictionary<IDamageable, ContactState> activeTargetContacts = new();
    readonly List<IDamageable> targetBuffer = new();

    [Header("Visuals")]
    public ParticleSystem[] visuals;

    Rigidbody2D hitboxRigidbody;
    ParticleSystem[] particleSystems;
    BulletsPolling ownerPool;
    GameObject sourcePrefab;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext damageContext;
    TornadoRuntimeData runtimeData;
    Vector3 baseLocalScale;
    Quaternion baseLocalRotation;
    Vector3 activeLocalScale;
    float spawnMinY;
    float remainingLifetime;
    float randomDirectionTimer;
    float pauseTimer;
    float shrinkTimer;
    bool isInitialized;
    bool isEndingLifetime;

    public GameObject BulletObject => gameObject;
    public Transform BulletTransform => transform;
    public float ExpectedTotalDuration => isInitialized
        ? Mathf.Max(0f, runtimeData.LifeTime) + Mathf.Max(0f, shrinkDuration)
        : 0f;

    protected virtual void Awake()
    {
        baseLocalScale = transform.localScale;
        baseLocalRotation = transform.localRotation;
        CacheHitbox();
        SetHitboxEnabled(false);
        CacheParticles();
        StopParticles();
    }

    public void ConfigureRuntimePool(BulletsPolling pool, GameObject prefab)
    {
        ownerPool = pool;
        sourcePrefab = prefab;
    }

    public void Initialize(BulletsPolling pool, TornadoSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        ApplySpawnContext(context);
        ClearContactState();
        SetHitboxEnabled(true);
        PlayParticles();
        ActivatePhysics();
        TornadoWindAudio.Register(this);
    }

    protected virtual void Update()
    {
        if (!isInitialized)
        {
            return;
        }

        if (isEndingLifetime)
        {
            UpdateShrink();
            return;
        }

        UpdateRandomMovement(Time.deltaTime);
        ProcessDamageTicks(Time.deltaTime);
        ApplyPullToContacts();

        remainingLifetime -= Time.deltaTime;
        if (remainingLifetime <= 0f)
        {
            StartLifetimeEnd();
        }
    }

    public void HandleHitboxEnter(Collider2D other)
    {
        TryRegisterContact(other);
    }

    public void HandleHitboxStay(Collider2D other)
    {
        TryRegisterContact(other);
    }

    public void HandleHitboxExit(Collider2D other)
    {
        UnregisterContact(other);
    }

    void ApplySpawnContext(TornadoSpawnContext context)
    {
        damageContext = context.DamageContext;
        ownerRoot = context.OwnerRoot;
        runtimeData = context.RuntimeData;
        transform.position = context.Position;
        transform.localRotation = baseLocalRotation;
        spawnMinY = context.Position.y;
        SetDirection(CreateInitialDirection(context.Direction));
        activeLocalScale = baseLocalScale * runtimeData.RangeMultiplier;
        transform.localScale = activeLocalScale;

        remainingLifetime = runtimeData.LifeTime;
        randomDirectionTimer = randomDirectionInterval;
        pauseTimer = 0f;
        shrinkTimer = 0f;
        isInitialized = true;
        isEndingLifetime = false;
    }

    Vector2 CreateInitialDirection(Vector2 requestedDirection)
    {
        Vector2 safeRequestedDirection = requestedDirection.sqrMagnitude > MinDirectionSqrMagnitude
            ? requestedDirection.normalized
            : Vector2.up;
        Vector2 randomDirection = Random.insideUnitCircle;
        if (randomDirection.sqrMagnitude <= MinDirectionSqrMagnitude)
        {
            randomDirection = Vector2.up;
        }

        return Vector2.Lerp(randomDirection.normalized, safeRequestedDirection, initialDirectionWeight).normalized;
    }

    void UpdateRandomMovement(float deltaTime)
    {
        if (pauseTimer > 0f)
        {
            pauseTimer -= deltaTime;
            if (pauseTimer <= 0f)
            {
                PickRandomDirection();
            }

            return;
        }

        randomDirectionTimer -= deltaTime;
        if (randomDirectionTimer <= 0f)
        {
            randomDirectionTimer = randomDirectionInterval;
            if (ShouldPauseMovement())
            {
                pauseTimer = Random.Range(minPauseDuration, maxPauseDuration);
                return;
            }

            PickRandomDirection();
        }

        Vector3 nextPosition = transform.position + (Vector3)(moveDirection * runtimeData.MoveSpeed * deltaTime);
        transform.position = ClampToScreenAndSpawnFloor(nextPosition);
    }

    void PickRandomDirection()
    {
        float angleOffset = Random.Range(-randomTurnAngle, randomTurnAngle);
        SetDirection((Vector2)(Quaternion.Euler(0f, 0f, angleOffset) * moveDirection));
    }

    bool ShouldPauseMovement()
    {
        return maxPauseDuration > 0f
            && pauseChanceOnDirectionChange > 0f
            && Random.value < pauseChanceOnDirectionChange;
    }

    Vector3 ClampToScreenAndSpawnFloor(Vector3 worldPosition)
    {
        Camera camera = Camera.main;
        if (camera == null)
        {
            if (worldPosition.y < spawnMinY)
            {
                worldPosition.y = spawnMinY;
                moveDirection.y = Mathf.Abs(moveDirection.y);
                SetDirection(moveDirection);
            }

            return worldPosition;
        }

        float distance = Mathf.Abs(camera.transform.position.z - worldPosition.z);
        Vector3 viewportPosition = camera.WorldToViewportPoint(worldPosition);
        float maxViewportY = 1f - viewportPadding;
        float minViewportY = Mathf.Min(
            maxViewportY,
            Mathf.Max(
                viewportPadding,
                camera.WorldToViewportPoint(new Vector3(worldPosition.x, spawnMinY, worldPosition.z)).y));
        bool bounced = false;

        if (viewportPosition.x < viewportPadding)
        {
            viewportPosition.x = viewportPadding;
            moveDirection.x = Mathf.Abs(moveDirection.x);
            bounced = true;
        }
        else if (viewportPosition.x > 1f - viewportPadding)
        {
            viewportPosition.x = 1f - viewportPadding;
            moveDirection.x = -Mathf.Abs(moveDirection.x);
            bounced = true;
        }

        if (viewportPosition.y < minViewportY)
        {
            viewportPosition.y = minViewportY;
            moveDirection.y = Mathf.Abs(moveDirection.y);
            bounced = true;
        }
        else if (viewportPosition.y > maxViewportY)
        {
            viewportPosition.y = maxViewportY;
            moveDirection.y = -Mathf.Abs(moveDirection.y);
            bounced = true;
        }

        if (bounced)
        {
            SetDirection(moveDirection);
        }

        Vector3 clampedWorldPosition = camera.ViewportToWorldPoint(new Vector3(
            viewportPosition.x,
            viewportPosition.y,
            distance));
        clampedWorldPosition.z = worldPosition.z;
        return clampedWorldPosition;
    }

    void TryRegisterContact(Collider2D other)
    {
        if (!isInitialized || isEndingLifetime || other == null || !CanImpact(other))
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
            Transform targetTransform = other.attachedRigidbody != null
                ? other.attachedRigidbody.transform
                : other.transform;
            contactState = new ContactState
            {
                TargetTransform = targetTransform,
                Movement = other.GetComponentInParent<MonsterMovement>(),
                MonsterHealth = other.GetComponentInParent<Monster_Health>()
            };
            activeTargetContacts.Add(damageable, contactState);
            DealTickDamage(damageable);
            contactState.DamageTickTimer = runtimeData.DamageTickInterval;
        }

        contactState.ContactCount++;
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

        targetBuffer.Clear();
        foreach (IDamageable damageable in activeTargetContacts.Keys)
        {
            targetBuffer.Add(damageable);
        }

        foreach (IDamageable damageable in targetBuffer)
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
        damageable.TakeDamage(damageContext);
        TryApplyBurn(damageable);
    }

    void TryApplyBurn(IDamageable damageable)
    {
        if (!runtimeData.CanApplyBurn || damageable is not Monster_Health monsterHealth)
        {
            return;
        }

        MonsterStatusEffectController statusEffectController =
            monsterHealth.GetComponentInParent<MonsterStatusEffectController>();
        statusEffectController?.Apply(runtimeData.BurnRequest);
    }

    void ApplyPullToContacts()
    {
        if (runtimeData.PullForce <= 0f || runtimeData.PullDuration <= 0f || activeTargetContacts.Count <= 0)
        {
            return;
        }

        targetBuffer.Clear();
        foreach (IDamageable damageable in activeTargetContacts.Keys)
        {
            targetBuffer.Add(damageable);
        }

        foreach (IDamageable damageable in targetBuffer)
        {
            if (!activeTargetContacts.TryGetValue(damageable, out ContactState contactState))
            {
                continue;
            }

            TryApplyPull(contactState);
        }
    }

    void TryApplyPull(ContactState contactState)
    {
        if (contactState == null
            || contactState.Movement == null
            || contactState.TargetTransform == null
            || contactState.MonsterHealth == null
            || !contactState.MonsterHealth.CanBeExecuted)
        {
            return;
        }

        Vector2 toCenter = transform.position - contactState.TargetTransform.position;
        if (toCenter.sqrMagnitude <= MinDirectionSqrMagnitude)
        {
            return;
        }

        contactState.Movement.ApplyKnockback(
            toCenter.normalized * runtimeData.PullForce,
            runtimeData.PullDuration);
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
    }

    void CacheHitbox()
    {
        if (hitbox == null)
        {
            hitbox = GetComponentInChildren<Collider2D>(true);
        }

        if (hitbox == null)
        {
            return;
        }

        hitbox.isTrigger = true;
        hitboxRigidbody = hitbox.attachedRigidbody;
        if (hitboxRigidbody != null)
        {
            hitboxRigidbody.bodyType = RigidbodyType2D.Kinematic;
            hitboxRigidbody.gravityScale = 0f;
            hitboxRigidbody.linearVelocity = Vector2.zero;
            hitboxRigidbody.angularVelocity = 0f;
        }

        TornadoHitboxRelay relay = hitbox.GetComponent<TornadoHitboxRelay>();
        if (relay == null)
        {
            relay = hitbox.gameObject.AddComponent<TornadoHitboxRelay>();
        }

        relay.Configure(this);
    }

    void CacheParticles()
    {
        particleSystems = GetComponentsInChildren<ParticleSystem>(true);
    }

    void PlayParticles()
    {
        StopParticles();

        ParticleSystem activeVisual = GetActiveVisual();
        if (activeVisual != null)
        {
            PlayParticleSystem(activeVisual);
            return;
        }

        if (particleSystems == null)
        {
            return;
        }

        foreach (ParticleSystem particleSystem in particleSystems)
        {
            PlayParticleSystem(particleSystem);
        }
    }

    ParticleSystem GetActiveVisual()
    {
        if (visuals == null || visuals.Length == 0)
        {
            return null;
        }

        int visualIndex = runtimeData.IsFireTornado ? 1 : 0;
        if (visualIndex < visuals.Length && visuals[visualIndex] != null)
        {
            return visuals[visualIndex];
        }

        return visuals[0];
    }

    static void PlayParticleSystem(ParticleSystem particleSystem)
    {
        if (particleSystem == null)
        {
            return;
        }

        SetParticleSystemActive(particleSystem, true);
        particleSystem.Clear(true);
        particleSystem.Play(true);
    }

    void StopParticles(bool clear = true)
    {
        if (particleSystems == null)
        {
            return;
        }

        foreach (ParticleSystem particleSystem in particleSystems)
        {
            if (particleSystem != null)
            {
                ParticleSystemStopBehavior stopBehavior = clear
                    ? ParticleSystemStopBehavior.StopEmittingAndClear
                    : ParticleSystemStopBehavior.StopEmitting;
                particleSystem.Stop(true, stopBehavior);
            }
        }

        SetVisualRootsActive(false);
    }

    static void SetParticleSystemActive(ParticleSystem particleSystem, bool isActive)
    {
        if (particleSystem != null && particleSystem.gameObject.activeSelf != isActive)
        {
            particleSystem.gameObject.SetActive(isActive);
        }
    }

    void SetVisualRootsActive(bool isActive)
    {
        if (visuals == null)
        {
            return;
        }

        for (int i = 0; i < visuals.Length; i++)
        {
            SetParticleSystemActive(visuals[i], isActive);
        }
    }

    void ActivatePhysics()
    {
        if (hitboxRigidbody == null)
        {
            return;
        }

        hitboxRigidbody.simulated = true;
        hitboxRigidbody.linearVelocity = Vector2.zero;
        hitboxRigidbody.angularVelocity = 0f;
    }

    void SetHitboxEnabled(bool isEnabled)
    {
        if (hitbox != null)
        {
            hitbox.enabled = isEnabled;
        }

        if (hitboxRigidbody != null)
        {
            hitboxRigidbody.simulated = isEnabled;
        }
    }

    void StartLifetimeEnd()
    {
        if (isEndingLifetime)
        {
            return;
        }

        TornadoWindAudio.Unregister(this);
        isEndingLifetime = true;
        shrinkTimer = 0f;
        SetHitboxEnabled(false);
        ClearContactState();
        StopParticles(false);
    }

    void UpdateShrink()
    {
        shrinkTimer += Time.deltaTime;
        float progress = Mathf.Clamp01(shrinkTimer / shrinkDuration);
        transform.localScale = Vector3.Lerp(activeLocalScale, Vector3.zero, progress);

        if (progress >= 1f)
        {
            ReturnToPool();
        }
    }

    void ReturnToPool()
    {
        if (!isInitialized)
        {
            return;
        }

        isInitialized = false;
        isEndingLifetime = false;
        damageContext = default;
        ownerRoot = null;
        runtimeData = default;
        spawnMinY = 0f;
        remainingLifetime = 0f;
        randomDirectionTimer = 0f;
        pauseTimer = 0f;
        shrinkTimer = 0f;
        transform.localScale = baseLocalScale;
        transform.localRotation = baseLocalRotation;
        ClearContactState();
        StopParticles();
        SetHitboxEnabled(false);

        if (hitboxRigidbody != null)
        {
            hitboxRigidbody.linearVelocity = Vector2.zero;
            hitboxRigidbody.angularVelocity = 0f;
            hitboxRigidbody.simulated = false;
        }

        ownerPool?.ReleaseTornado(this, sourcePrefab);
    }

    void ClearContactState()
    {
        activeColliderTargets.Clear();
        activeTargetContacts.Clear();
        targetBuffer.Clear();
    }

    protected virtual void OnDisable() => TornadoWindAudio.Unregister(this);

    void OnValidate()
    {
        randomDirectionInterval = Mathf.Max(0.05f, randomDirectionInterval);
        randomTurnAngle = Mathf.Clamp(randomTurnAngle, 0f, 180f);
        initialDirectionWeight = Mathf.Clamp01(initialDirectionWeight);
        viewportPadding = Mathf.Clamp(viewportPadding, 0f, 0.5f);
        pauseChanceOnDirectionChange = Mathf.Clamp01(pauseChanceOnDirectionChange);
        minPauseDuration = Mathf.Max(0f, minPauseDuration);
        maxPauseDuration = Mathf.Max(minPauseDuration, maxPauseDuration);
        shrinkDuration = Mathf.Max(0.01f, shrinkDuration);
    }
}
