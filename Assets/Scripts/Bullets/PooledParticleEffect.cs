using UnityEngine;
using Unity.Profiling;

[DefaultExecutionOrder(11000)] // Read the current frame's monster orders after the sorting manager (10000).
public class PooledParticleEffect : MonoBehaviour
{
    [SerializeField] bool forceDisableLoopingOnPlay = true;

    ParticleSystem[] cachedParticleSystems;
    bool[] originalLoopStates;
    BulletEffectPooling ownerPool;
    bool isPlaying;
    Transform sortingTarget;
    int sortingOrderOffset = 1;
    Renderer[] sortingRenderers;
    int[] relativeSortingOrders;
    readonly ImpactEffectUtility.TargetSortingBinding sortingBinding = new();
    int lastSortingLayer;
    int lastSortingOrder;
    bool hasAppliedSorting;
    static readonly ProfilerMarker SortingMarker = new("ProjectS.ImpactEffect.FollowSorting");

    public GameObject SourcePrefab { get; private set; }

    void Awake()
    {
        CacheParticleSystems();
        CacheOriginalLoopStates();
        ResetParticles();
        CacheSortingRenderers();
    }

    void OnEnable()
    {
        CacheParticleSystems();
        CacheOriginalLoopStates();
    }

    void Update()
    {
        if (!isPlaying || cachedParticleSystems == null || cachedParticleSystems.Length == 0)
        {
            return;
        }

        for (int index = 0; index < cachedParticleSystems.Length; index++)
        {
            ParticleSystem particleSystem = cachedParticleSystems[index];
            if (particleSystem != null && particleSystem.IsAlive(true))
            {
                return;
            }
        }

        ReturnToPool();
    }

    void LateUpdate()
    {
        if (!isPlaying || sortingTarget == null)
        {
            return;
        }

        ApplyTargetSorting(sortingTarget, sortingOrderOffset);
    }

    void OnDisable()
    {
        isPlaying = false;
        ClearSortingTarget();
        ResetParticles();
    }

    public void ConfigurePool(BulletEffectPooling pool, GameObject sourcePrefab)
    {
        ownerPool = pool;
        SourcePrefab = sourcePrefab;
        CacheParticleSystems();
        CacheOriginalLoopStates();
        ResetParticles();
    }

    public void Play(Vector3 position, Quaternion rotation, Transform parent)
    {
        transform.SetParent(parent, true);
        transform.SetPositionAndRotation(position, rotation);

        ClearSortingTarget();
        CacheParticleSystems();
        CacheOriginalLoopStates();
        ResetParticles();

        for (int index = 0; index < cachedParticleSystems.Length; index++)
        {
            ParticleSystem particleSystem = cachedParticleSystems[index];
            if (particleSystem != null)
            {
                if (forceDisableLoopingOnPlay)
                {
                    ParticleSystem.MainModule main = particleSystem.main;
                    main.loop = false;
                }

                particleSystem.Play(true);
            }
        }

        isPlaying = true;
    }

    public void FollowSortingTarget(Transform target, int orderOffset = 1)
    {
        sortingTarget = target;
        sortingOrderOffset = orderOffset;

        if (isPlaying && sortingTarget != null)
        {
            ApplyTargetSorting(sortingTarget, sortingOrderOffset);
        }
    }

    public void ClearSortingTarget()
    {
        sortingTarget = null;
        sortingOrderOffset = 1;
        sortingBinding.Clear();
        hasAppliedSorting = false;
    }

    internal void ApplyTargetSorting(Transform target, int orderOffset)
    {
        using var scope = SortingMarker.Auto();
        sortingBinding.Bind(target);
        if (!sortingBinding.TryRead(out int layer, out int targetOrder)) return;
        CacheSortingRenderers();
        int order = targetOrder + orderOffset;
        if (hasAppliedSorting && layer == lastSortingLayer && order == lastSortingOrder) return;
        for (int index = 0; index < sortingRenderers.Length; index++)
        {
            Renderer renderer = sortingRenderers[index];
            if (renderer == null) continue;
            renderer.sortingLayerID = layer;
            renderer.sortingOrder = order + relativeSortingOrders[index];
        }
        lastSortingLayer = layer;
        lastSortingOrder = order;
        hasAppliedSorting = true;
    }

    void CacheSortingRenderers()
    {
        if (sortingRenderers != null) return;
        sortingRenderers = GetComponentsInChildren<Renderer>(true);
        relativeSortingOrders = new int[sortingRenderers.Length];
        int lowest = int.MaxValue;
        foreach (Renderer renderer in sortingRenderers)
            if (renderer != null) lowest = Mathf.Min(lowest, renderer.sortingOrder);
        for (int index = 0; index < sortingRenderers.Length; index++)
            if (sortingRenderers[index] != null) relativeSortingOrders[index] = sortingRenderers[index].sortingOrder - lowest;
    }

    void ReturnToPool()
    {
        if (!isPlaying)
        {
            return;
        }

        isPlaying = false;
        ClearSortingTarget();
        ownerPool?.Release(this);
    }

    void CacheParticleSystems()
    {
        if (cachedParticleSystems == null || cachedParticleSystems.Length == 0)
        {
            cachedParticleSystems = GetComponentsInChildren<ParticleSystem>(true);
        }
    }

    void CacheOriginalLoopStates()
    {
        if (cachedParticleSystems == null)
        {
            return;
        }

        if (originalLoopStates != null && originalLoopStates.Length == cachedParticleSystems.Length)
        {
            return;
        }

        originalLoopStates = new bool[cachedParticleSystems.Length];
        for (int index = 0; index < cachedParticleSystems.Length; index++)
        {
            ParticleSystem particleSystem = cachedParticleSystems[index];
            if (particleSystem == null)
            {
                continue;
            }

            originalLoopStates[index] = particleSystem.main.loop;
        }
    }

    void ResetParticles()
    {
        if (cachedParticleSystems == null)
        {
            return;
        }

        for (int index = 0; index < cachedParticleSystems.Length; index++)
        {
            ParticleSystem particleSystem = cachedParticleSystems[index];
            if (particleSystem == null)
            {
                continue;
            }

            if (originalLoopStates != null && index < originalLoopStates.Length)
            {
                ParticleSystem.MainModule main = particleSystem.main;
                main.loop = originalLoopStates[index];
            }

            particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particleSystem.Clear(true);
        }
    }
}
