using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class BallLightning : MonoBehaviour
{
    const float MinDirectionSqrMagnitude = 0.0001f;

    public Collider2D hitBox;

    [Header("Trail")]
    [SerializeField] private bool createTrailOnAwake = true;
    [SerializeField] private TrailRenderer[] trailRenderers;
    [SerializeField] private Material trailMaterial;
    [SerializeField] private float trailTime = 0.2f;
    [SerializeField] private float trailMinVertexDistance = 0.025f;
    [SerializeField] private float trailStartWidth = 0.24f;
    [SerializeField] private float trailMiddleWidth = 0.1f;
    [SerializeField] private Color trailHeadColor = new(1f, 1f, 1f, 0.92f);
    [SerializeField] private Color trailBodyColor = new(0.42f, 0.9f, 1f, 0.48f);
    [SerializeField] private Color trailTailColor = new(0.18f, 0.36f, 1f, 0f);

    static Material fallbackTrailMaterial;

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

        EnsureTrailRenderers();
        ConfigureTrails();
        StopTrails();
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
        ResetTrails();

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

        MonsterStatusEffectController statusEffectController = other.GetComponentInParent<MonsterStatusEffectController>();
        statusEffectController?.Apply(runtimeData.ParalysisRequest);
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

        SpriteRenderer visualRenderer = GetComponent<SpriteRenderer>();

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
            name = "Runtime BallLightning Trail",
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
        StopTrails();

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
