using System.Collections.Generic;
using UnityEngine;

public class PlazmaBall : MonoBehaviour
{
    [SerializeField] private Collider2D hitBox;
    [SerializeField] private ParticleSystem visual;

    BallLightningRuntimeData runtimeData;
    readonly Dictionary<IDamageable, float> tickTimers = new();
    float remainingLifeTime;
    bool isInitialized;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        CacheReferences();
    }

    void OnDisable()
    {
        isInitialized = false;
        tickTimers.Clear();
    }

    void Update()
    {
        if (!isInitialized)
        {
            return;
        }

        remainingLifeTime -= Time.deltaTime;
        TickDamageTimers(Time.deltaTime);
        PollAreaEffects();

        if (remainingLifeTime <= 0f)
        {
            Destroy(gameObject);
        }
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        ApplyAreaEffect(other);
    }

    void OnTriggerStay2D(Collider2D other)
    {
        ApplyAreaEffect(other);
    }

    void PollAreaEffects()
    {
        if (hitBox == null)
        {
            return;
        }

        Bounds bounds = hitBox.bounds;
        Collider2D[] overlaps = Physics2D.OverlapAreaAll(
            bounds.min,
            bounds.max,
            runtimeData.TargetLayers);

        for (int i = 0; i < overlaps.Length; i++)
        {
            ApplyAreaEffect(overlaps[i]);
        }
    }

    public void Initialize(BallLightningRuntimeData data)
    {
        runtimeData = data;
        remainingLifeTime = runtimeData.PlazmaBallLifeTime;
        tickTimers.Clear();
        isInitialized = true;

        CacheReferences();
        if (hitBox != null)
        {
            hitBox.enabled = true;
        }

        if (visual != null)
        {
            visual.Play(true);
        }
    }

    void ApplyAreaEffect(Collider2D other)
    {
        if (!isInitialized || other == null || !CanAffect(other))
        {
            return;
        }

        MonsterMovement movement = other.GetComponentInParent<MonsterMovement>();
        float speedMultiplier = 1f - runtimeData.PlazmaBallSlowPercent / 100f;
        movement?.ApplyPlazmaSlow(speedMultiplier, runtimeData.PlazmaBallSlowRefreshDuration);

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null)
        {
            return;
        }

        if (tickTimers.TryGetValue(damageable, out float remainingTickTime) && remainingTickTime > 0f)
        {
            return;
        }

        damageable.TakeDamage(runtimeData.PlazmaBallDamageContext);
        tickTimers[damageable] = runtimeData.PlazmaBallTickInterval;
    }

    void TickDamageTimers(float deltaTime)
    {
        if (tickTimers.Count == 0)
        {
            return;
        }

        List<IDamageable> keys = new List<IDamageable>(tickTimers.Keys);
        for (int i = 0; i < keys.Count; i++)
        {
            tickTimers[keys[i]] = tickTimers[keys[i]] - deltaTime;
        }
    }

    bool CanAffect(Collider2D other)
    {
        int layerMask = 1 << other.gameObject.layer;
        return (runtimeData.TargetLayers.value & layerMask) != 0;
    }

    void CacheReferences()
    {
        if (hitBox == null)
        {
            hitBox = GetComponentInChildren<Collider2D>(true);
        }

        if (visual == null)
        {
            visual = GetComponentInChildren<ParticleSystem>(true);
        }
    }
}
