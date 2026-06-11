using UnityEngine;

public class PooledParticleEffect : MonoBehaviour
{
    [SerializeField] bool forceDisableLoopingOnPlay = true;

    ParticleSystem[] cachedParticleSystems;
    bool[] originalLoopStates;
    BulletEffectPooling ownerPool;
    bool isPlaying;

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

    void OnDisable()
    {
        isPlaying = false;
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

    void ReturnToPool()
    {
        if (!isPlaying)
        {
            return;
        }

        isPlaying = false;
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
