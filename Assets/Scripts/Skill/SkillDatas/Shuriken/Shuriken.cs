using UnityEngine;
using UnityEngine.Rendering;

public class Shuriken : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;
    const string RuntimeVisualRootName = "Visual";

    [Header("Visual")]
    [SerializeField] private Transform visualRoot;
    [SerializeField] private float rotationSpeed;

    [Header("Trail")]
    [SerializeField] private bool createTrailOnAwake = true;
    [SerializeField] private TrailRenderer[] trailRenderers;
    [SerializeField] private Material trailMaterial;
    [SerializeField] private float trailTime = 0.24f;
    [SerializeField] private float trailMinVertexDistance = 0.03f;
    [SerializeField] private float trailStartWidth = 0.22f;
    [SerializeField] private float trailMiddleWidth = 0.1f;
    [SerializeField] private Color trailHeadColor = new(0.78f, 0.98f, 1f, 0.95f);
    [SerializeField] private Color trailBodyColor = new(0.12f, 0.52f, 1f, 0.45f);
    [SerializeField] private Color trailTailColor = new(0.02f, 0.12f, 0.8f, 0f);

    static Material fallbackTrailMaterial;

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
        EnsureVisualRoot();
        EnsureTrailRenderers();
        ConfigureTrails();
        StopTrails();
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
        ResetVisualRotation();
        ResetTrails();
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

    void ResetVisualRotation()
    {
        if (visualRoot != null)
        {
            visualRoot.localRotation = Quaternion.identity;
        }
    }

    void EnsureVisualRoot()
    {
        if (visualRoot != null)
        {
            return;
        }

        SpriteRenderer rootRenderer = GetComponent<SpriteRenderer>();
        if (rootRenderer == null)
        {
            return;
        }

        Transform existingVisualRoot = transform.Find(RuntimeVisualRootName);
        if (existingVisualRoot != null)
        {
            visualRoot = existingVisualRoot;
            rootRenderer.enabled = false;
            return;
        }

        GameObject visualObject = new(RuntimeVisualRootName);
        Transform visualTransform = visualObject.transform;
        visualTransform.SetParent(transform, false);
        visualTransform.localPosition = Vector3.zero;
        visualTransform.localRotation = Quaternion.identity;
        visualTransform.localScale = Vector3.one;

        SpriteRenderer visualRenderer = visualObject.AddComponent<SpriteRenderer>();
        CopySpriteRenderer(rootRenderer, visualRenderer);

        visualRoot = visualTransform;
        rootRenderer.enabled = false;
    }

    static void CopySpriteRenderer(SpriteRenderer source, SpriteRenderer target)
    {
        target.sprite = source.sprite;
        target.sharedMaterial = source.sharedMaterial;
        target.color = source.color;
        target.flipX = source.flipX;
        target.flipY = source.flipY;
        target.drawMode = source.drawMode;
        target.size = source.size;
        target.adaptiveModeThreshold = source.adaptiveModeThreshold;
        target.tileMode = source.tileMode;
        target.maskInteraction = source.maskInteraction;
        target.sortingLayerID = source.sortingLayerID;
        target.sortingOrder = source.sortingOrder;
        target.spriteSortPoint = source.spriteSortPoint;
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

        SpriteRenderer visualRenderer = visualRoot != null
            ? visualRoot.GetComponentInChildren<SpriteRenderer>(true)
            : GetComponentInChildren<SpriteRenderer>(true);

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
            new Keyframe(0.45f, Mathf.Max(0f, trailMiddleWidth)),
            new Keyframe(1f, 0f));
    }

    Gradient CreateTrailColorGradient()
    {
        Gradient gradient = new();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(trailHeadColor, 0f),
                new GradientColorKey(trailBodyColor, 0.4f),
                new GradientColorKey(trailTailColor, 1f),
            },
            new[]
            {
                new GradientAlphaKey(trailHeadColor.a, 0f),
                new GradientAlphaKey(trailBodyColor.a, 0.4f),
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
            name = "Runtime Shuriken Blue Trail",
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
        StopTrails();

        if (cachedRigidbody != null)
        {
            cachedRigidbody.linearVelocity = Vector2.zero;
            cachedRigidbody.angularVelocity = 0f;
            cachedRigidbody.simulated = false;
        }

        ownerPool?.ReleaseShuriken(this, sourcePrefab);
    }
}
