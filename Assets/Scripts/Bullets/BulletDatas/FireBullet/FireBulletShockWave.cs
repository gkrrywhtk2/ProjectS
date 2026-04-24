using System.Collections.Generic;
using UnityEngine;

public class FireBulletShockWave : MonoBehaviour
{
    const int OverlapBufferSize = 32;
    const float MinBaseWorldRadius = 0.0001f;

    [SerializeField] CircleCollider2D damageCollider;

    readonly Collider2D[] overlapBuffer = new Collider2D[OverlapBufferSize];
    readonly HashSet<Transform> damagedRoots = new();

    Vector3 baseLocalScale;
    float baseWorldRadius = 1f;
    DamageContext damageContext;
    Transform ownerRoot;
    LayerMask targetLayers;
    bool isInitialized;

    void Awake()
    {
        CacheReferences();
    }

    void OnValidate()
    {
        CacheReferences();
    }

    public void Initialize(
        DamageContext shockWaveDamageContext,
        Transform sourceOwnerRoot,
        LayerMask shockWaveTargetLayers,
        float radius,
        float duration)
    {
        CacheReferences();

        damageContext = shockWaveDamageContext;
        ownerRoot = sourceOwnerRoot;
        targetLayers = shockWaveTargetLayers;
        damagedRoots.Clear();
        isInitialized = true;

        ApplyScaleFromRadius(radius);

        ApplyCurrentOverlaps();

        if (duration > 0f)
        {
            Destroy(gameObject, duration);
        }
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        TryApplyDamage(other);
    }

    void ApplyCurrentOverlaps()
    {
        if (!isInitialized || damageCollider == null)
        {
            return;
        }

        ContactFilter2D contactFilter = new();
        contactFilter.SetLayerMask(targetLayers);
        contactFilter.useTriggers = true;

        int hitCount = damageCollider.Overlap(contactFilter, overlapBuffer);
        for (int index = 0; index < hitCount; index++)
        {
            Collider2D hit = overlapBuffer[index];
            overlapBuffer[index] = null;
            TryApplyDamage(hit);
        }
    }

    void TryApplyDamage(Collider2D other)
    {
        if (!isInitialized || other == null)
        {
            return;
        }

        Transform hitRoot = other.transform.root;
        if (hitRoot == null || hitRoot == ownerRoot || damagedRoots.Contains(hitRoot))
        {
            return;
        }

        int layerMask = 1 << other.gameObject.layer;
        if ((targetLayers.value & layerMask) == 0)
        {
            return;
        }

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null)
        {
            return;
        }

        damagedRoots.Add(hitRoot);
        damageable.TakeDamage(damageContext);
    }

    void CacheReferences()
    {
        if (damageCollider == null)
        {
            damageCollider = GetComponent<CircleCollider2D>();
        }

        baseLocalScale = transform.localScale;

        if (damageCollider != null)
        {
            float baseScale = Mathf.Max(Mathf.Abs(baseLocalScale.x), Mathf.Abs(baseLocalScale.y));
            baseWorldRadius = Mathf.Max(MinBaseWorldRadius, damageCollider.radius * baseScale);
        }
    }

    void ApplyScaleFromRadius(float radius)
    {
        float targetRadius = Mathf.Max(0f, radius);
        float scaleMultiplier = targetRadius > 0f ? targetRadius / baseWorldRadius : 0f;
        transform.localScale = baseLocalScale * scaleMultiplier;
    }
}
