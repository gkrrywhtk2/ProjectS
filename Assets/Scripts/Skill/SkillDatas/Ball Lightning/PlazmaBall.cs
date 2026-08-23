using System.Collections.Generic;
using UnityEngine;

public class PlazmaBall : MonoBehaviour
{
    [SerializeField] private Collider2D hitBox;
    [SerializeField] private ParticleSystem visual;

    BallLightningRuntimeData runtimeData;
    readonly Dictionary<IDamageable, float> tickTimers = new();
    readonly Dictionary<MonsterStatusEffectController, float> slowRequestTimers = new();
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
        slowRequestTimers.Clear();
    }

    void Update()
    {
        if (!isInitialized)
        {
            return;
        }

        remainingLifeTime -= Time.deltaTime;
        TickDamageTimers(Time.deltaTime);
        TickSlowRequestTimers(Time.deltaTime);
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
        slowRequestTimers.Clear();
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

        MonsterStatusEffectController statusEffectController = other.GetComponentInParent<MonsterStatusEffectController>();
        TryApplyPlazmaSlow(statusEffectController);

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

    void TryApplyPlazmaSlow(MonsterStatusEffectController statusEffectController)
    {
        if (statusEffectController == null)
        {
            return;
        }

        if (slowRequestTimers.TryGetValue(statusEffectController, out float remainingRequestTime) &&
            remainingRequestTime > 0f)
        {
            return;
        }

        statusEffectController.Apply(runtimeData.PlazmaSlowRequest);
        slowRequestTimers[statusEffectController] = runtimeData.PlazmaSlowRequestInterval;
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

    void TickSlowRequestTimers(float deltaTime)
    {
        if (slowRequestTimers.Count == 0)
        {
            return;
        }

        List<MonsterStatusEffectController> keys = new List<MonsterStatusEffectController>(slowRequestTimers.Keys);
        for (int i = 0; i < keys.Count; i++)
        {
            MonsterStatusEffectController statusEffectController = keys[i];
            if (statusEffectController == null)
            {
                slowRequestTimers.Remove(statusEffectController);
                continue;
            }

            slowRequestTimers[statusEffectController] = slowRequestTimers[statusEffectController] - deltaTime;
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
