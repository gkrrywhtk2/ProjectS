using UnityEngine;
using UnityEngine.Rendering;

public class DiscoBall : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    [Header("Trail")]
    [SerializeField] private bool createTrailOnAwake = true;
    [SerializeField] private bool clearTrailOnBounce = true;
    [SerializeField] private TrailRenderer[] trailRenderers;
    [SerializeField] private Material trailMaterial;
    [SerializeField] private float trailTime = 0.14f;
    [SerializeField] private float trailMinVertexDistance = 0.025f;
    [SerializeField] private float trailStartWidth = 0.18f;
    [SerializeField] private float trailMiddleWidth = 0.06f;
    [SerializeField] private Color trailHeadColor = new(1f, 1f, 1f, 0.88f);
    [SerializeField] private Color trailBodyColor = new(0.92f, 0.96f, 1f, 0.38f);
    [SerializeField] private Color trailTailColor = new(0.75f, 0.86f, 1f, 0f);

    static Material fallbackTrailMaterial;

    Rigidbody2D cachedRigidbody;
    Collider2D[] cachedColliders;
    DiscoBallVisualModule visualModule;
    BulletsPolling ownerPool;
    BulletEffectPooling effectPool;
    GameObject sourcePrefab;
    GameObject[] impactEffectPrefabs;
    Vector2 moveDirection = Vector2.up;
    Transform ownerRoot;
    DamageContext damageContext;
    LayerMask runtimeTargetLayers;
    float remainingLifetime;
    float runtimeSpeed;
    int bounceCount;
    float damageBonusPerBouncePercent;
    bool isInitialized;
    bool isEndingLifetime;

    public GameObject BulletObject => gameObject;
    public Transform BulletTransform => transform;

    protected virtual void Awake()
    {
        cachedRigidbody = GetComponent<Rigidbody2D>();
        cachedColliders = GetComponents<Collider2D>();
        visualModule = GetComponentInChildren<DiscoBallVisualModule>();
        EnsureTrailRenderers();
        ConfigureTrails();
        StopTrails();
        SetCollidersAsTriggers();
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

    public void Initialize(BulletsPolling pool, DiscoBallSpawnContext context)
    {
        ConfigureRuntimePool(pool, context.SourcePrefab);
        visualModule?.ResetVisual();
        ApplySpawnContext(context);
        ResetTrails();
        SetCollidersEnabled(true);
        SetCollidersAsTriggers();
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

        BounceFromScreenBounds();

        if (!isEndingLifetime)
        {
            remainingLifetime -= Time.deltaTime;
            if (remainingLifetime <= 0f)
            {
                StartLifetimeEnd();
            }
        }
    }

    protected virtual void OnTriggerEnter2D(Collider2D other)
    {
        TryImpactAndBounce(other, null);
    }

    protected virtual void OnCollisionEnter2D(Collision2D collision)
    {
        Vector2? normal = collision.contactCount > 0 ? collision.GetContact(0).normal : null;
        TryImpactAndBounce(collision.collider, normal);
    }

    void TryImpactAndBounce(Collider2D other, Vector2? collisionNormal)
    {
        if (!isInitialized || isEndingLifetime || other == null || !CanImpact(other))
        {
            return;
        }

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null)
        {
            return;
        }

        damageable.TakeDamage(GetCurrentDamageContext());
        SpawnImpactEffect(other, damageable);
        BounceFromCollider(other, collisionNormal);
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

    void BounceFromCollider(Collider2D other, Vector2? collisionNormal)
    {
        Vector2 normal = collisionNormal ?? GetApproximateNormal(other);
        if (normal.sqrMagnitude <= MinDirectionSqrMagnitude)
        {
            normal = -moveDirection;
        }

        SetDirection(Vector2.Reflect(moveDirection, normal.normalized));
        ApplyVelocity();
        ClearTrailsForBounce();
        RegisterBounce();
    }

    Vector2 GetApproximateNormal(Collider2D other)
    {
        Vector2 closestPoint = other.ClosestPoint(transform.position);
        Vector2 normal = (Vector2)transform.position - closestPoint;
        return normal.sqrMagnitude > MinDirectionSqrMagnitude ? normal.normalized : -moveDirection;
    }

    void BounceFromScreenBounds()
    {
        Camera camera = Camera.main;
        if (camera == null)
        {
            return;
        }

        float distance = Mathf.Abs(camera.transform.position.z - transform.position.z);
        Vector3 min = camera.ViewportToWorldPoint(new Vector3(0f, 0f, distance));
        Vector3 max = camera.ViewportToWorldPoint(new Vector3(1f, 1f, distance));
        Vector3 position = transform.position;
        bool bounced = false;

        if (position.x < min.x)
        {
            position.x = min.x;
            moveDirection.x = Mathf.Abs(moveDirection.x);
            bounced = true;
        }
        else if (position.x > max.x)
        {
            position.x = max.x;
            moveDirection.x = -Mathf.Abs(moveDirection.x);
            bounced = true;
        }

        if (position.y < min.y)
        {
            position.y = min.y;
            moveDirection.y = Mathf.Abs(moveDirection.y);
            bounced = true;
        }
        else if (position.y > max.y)
        {
            position.y = max.y;
            moveDirection.y = -Mathf.Abs(moveDirection.y);
            bounced = true;
        }

        if (!bounced)
        {
            return;
        }

        transform.position = position;
        SetDirection(moveDirection);
        ApplyVelocity();
        ClearTrailsForBounce();
        RegisterBounce();
    }

    void SetDirection(Vector2 direction)
    {
        moveDirection = direction.sqrMagnitude > MinDirectionSqrMagnitude ? direction.normalized : Vector2.up;
        transform.up = moveDirection;
    }

    void ApplySpawnContext(DiscoBallSpawnContext context)
    {
        damageContext = context.DamageContext;
        ownerRoot = context.OwnerRoot;
        runtimeTargetLayers = context.RuntimeData.TargetLayers;
        transform.position = context.Position;
        SetDirection(context.Direction);

        runtimeSpeed = context.RuntimeData.Speed;
        remainingLifetime = context.RuntimeData.LifeTime;
        bounceCount = 0;
        damageBonusPerBouncePercent = context.RuntimeData.DamageBonusPerBouncePercent;
        isInitialized = true;
        isEndingLifetime = false;
    }

    void ActivatePhysics()
    {
        if (cachedRigidbody == null)
        {
            return;
        }

        cachedRigidbody.simulated = true;
        cachedRigidbody.angularVelocity = 0f;
        ApplyVelocity();
    }

    void SetCollidersAsTriggers()
    {
        if (cachedColliders == null)
        {
            return;
        }

        foreach (Collider2D cachedCollider in cachedColliders)
        {
            if (cachedCollider != null)
            {
                cachedCollider.isTrigger = true;
            }
        }
    }

    void ApplyVelocity()
    {
        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = moveDirection * runtimeSpeed;
        }
    }

    void EnsureTrailRenderers()
    {
        trailRenderers = GetComponentsInChildren<TrailRenderer>(true);
        if ((trailRenderers == null || trailRenderers.Length == 0) && createTrailOnAwake)
        {
            trailRenderers = new[] { gameObject.AddComponent<TrailRenderer>() };
        }
    }

    void ConfigureTrails()
    {
        if (trailRenderers == null)
        {
            return;
        }

        SpriteRenderer visualRenderer = GetComponentInChildren<SpriteRenderer>(true);

        foreach (TrailRenderer trail in trailRenderers)
        {
            if (trail == null)
            {
                continue;
            }

            trail.time = Mathf.Max(0.01f, trailTime);
            trail.minVertexDistance = Mathf.Max(0.001f, trailMinVertexDistance);
            trail.alignment = LineAlignment.View;
            trail.textureMode = LineTextureMode.Stretch;
            trail.numCapVertices = 2;
            trail.numCornerVertices = 2;
            trail.widthCurve = CreateTrailWidthCurve();
            trail.colorGradient = CreateTrailColorGradient();
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.autodestruct = false;

            if (visualRenderer != null)
            {
                trail.sortingLayerID = visualRenderer.sortingLayerID;
                trail.sortingOrder = visualRenderer.sortingOrder - 1;
            }

            Material material = trailMaterial != null ? trailMaterial : GetFallbackTrailMaterial();
            if (material != null)
            {
                trail.sharedMaterial = material;
            }
        }
    }

    AnimationCurve CreateTrailWidthCurve()
    {
        return new AnimationCurve(
            new Keyframe(0f, Mathf.Max(0f, trailStartWidth)),
            new Keyframe(0.5f, Mathf.Max(0f, trailMiddleWidth)),
            new Keyframe(1f, 0f));
    }

    Gradient CreateTrailColorGradient()
    {
        Gradient gradient = new();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(trailHeadColor, 0f),
                new GradientColorKey(trailBodyColor, 0.45f),
                new GradientColorKey(trailTailColor, 1f),
            },
            new[]
            {
                new GradientAlphaKey(trailHeadColor.a, 0f),
                new GradientAlphaKey(trailBodyColor.a, 0.45f),
                new GradientAlphaKey(trailTailColor.a, 1f),
            });

        return gradient;
    }

    void ResetTrails()
    {
        if (trailRenderers == null)
        {
            return;
        }

        foreach (TrailRenderer trail in trailRenderers)
        {
            if (trail == null)
            {
                continue;
            }

            trail.Clear();
            trail.emitting = true;
        }
    }

    void StopTrails()
    {
        if (trailRenderers == null)
        {
            return;
        }

        foreach (TrailRenderer trail in trailRenderers)
        {
            if (trail == null)
            {
                continue;
            }

            trail.emitting = false;
            trail.Clear();
        }
    }

    void ClearTrailsForBounce()
    {
        if (!clearTrailOnBounce || isEndingLifetime)
        {
            return;
        }

        ResetTrails();
    }

    static Material GetFallbackTrailMaterial()
    {
        if (fallbackTrailMaterial != null)
        {
            return fallbackTrailMaterial;
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        if (shader == null)
        {
            return null;
        }

        fallbackTrailMaterial = new Material(shader)
        {
            name = "Runtime DiscoBall Neutral Trail",
            hideFlags = HideFlags.DontSave
        };
        ConfigureTransparentAdditive(fallbackTrailMaterial);
        return fallbackTrailMaterial;
    }

    static void ConfigureTransparentAdditive(Material material)
    {
        if (material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface", 1f);
        }

        if (material.HasProperty("_Blend"))
        {
            material.SetFloat("_Blend", 2f);
        }

        if (material.HasProperty("_SrcBlend"))
        {
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        }

        if (material.HasProperty("_DstBlend"))
        {
            material.SetFloat("_DstBlend", (float)BlendMode.One);
        }

        if (material.HasProperty("_ZWrite"))
        {
            material.SetFloat("_ZWrite", 0f);
        }

        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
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
        if (bounceCount <= 0 || damageBonusPerBouncePercent <= 0f)
        {
            return damageContext;
        }

        float damageMultiplier = 1f + (damageBonusPerBouncePercent * bounceCount / 100f);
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

    void RegisterBounce()
    {
        if (damageBonusPerBouncePercent <= 0f)
        {
            return;
        }

        bounceCount++;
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
        runtimeTargetLayers = 0;
        runtimeSpeed = 0f;
        bounceCount = 0;
        damageBonusPerBouncePercent = 0f;
        impactEffectPrefabs = null;
        StopTrails();

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector2.zero;
            cachedRigidbody.angularVelocity = 0f;
            cachedRigidbody.simulated = false;
        }

        ownerPool?.ReleaseDiscoBall(this, sourcePrefab);
    }

    void StartLifetimeEnd()
    {
        if (isEndingLifetime)
        {
            return;
        }

        isEndingLifetime = true;
        SetCollidersEnabled(false);
        StopTrails();

        if (visualModule != null && visualModule.PlaySmallAnimation())
        {
            return;
        }

        ReturnToPool();
    }

    public void CompleteLifetimeVisual()
    {
        ReturnToPool();
    }

    void SetCollidersEnabled(bool isEnabled)
    {
        if (cachedColliders == null)
        {
            return;
        }

        foreach (Collider2D cachedCollider in cachedColliders)
        {
            if (cachedCollider != null)
            {
                cachedCollider.enabled = isEnabled;
            }
        }
    }
}
