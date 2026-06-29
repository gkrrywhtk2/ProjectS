using UnityEngine;

public class PooledParticleEffect : MonoBehaviour
{
    [SerializeField] bool forceDisableLoopingOnPlay = true;

    ParticleSystem[] cachedParticleSystems;
    bool[] originalLoopStates;
    BulletEffectPooling ownerPool;
    bool isPlaying;
    Transform sortingTarget;
    int sortingOrderOffset = 1;

    public GameObject SourcePrefab { get; private set; }

    void Awake()
    {
        CacheParticleSystems();
        CacheOriginalLoopStates();
        ResetParticles();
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

        ImpactEffectUtility.ApplySortingAboveTarget(this, sortingTarget, sortingOrderOffset);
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
            ImpactEffectUtility.ApplySortingAboveTarget(this, sortingTarget, sortingOrderOffset);
        }
    }

    public void ClearSortingTarget()
    {
        sortingTarget = null;
        sortingOrderOffset = 1;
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
