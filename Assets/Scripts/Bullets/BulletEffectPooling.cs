using System.Collections.Generic;
using UnityEngine;

public class BulletEffectPooling : MonoBehaviour
{
    [SerializeField] private Transform rootObject;

    readonly Dictionary<GameObject, Queue<PooledParticleEffect>> availableEffects = new();
    readonly Dictionary<GameObject, Transform> poolRoots = new();

    public Transform RootObject => rootObject != null ? rootObject : transform;

    public PooledParticleEffect Spawn(GameObject effectPrefab, Vector3 position, Quaternion rotation)
    {
        if (effectPrefab == null)
        {
            return null;
        }

        Queue<PooledParticleEffect> pool = GetOrCreatePool(effectPrefab);
        PooledParticleEffect effectInstance = pool.Count > 0 ? pool.Dequeue() : CreateInstance(effectPrefab);
        if (effectInstance == null)
        {
            return null;
        }

        effectInstance.gameObject.SetActive(true);
        effectInstance.Play(position, rotation, RootObject);
        return effectInstance;
    }

    public void Release(PooledParticleEffect pooledEffect)
    {
        if (pooledEffect == null || pooledEffect.SourcePrefab == null)
        {
            return;
        }

        Queue<PooledParticleEffect> pool = GetOrCreatePool(pooledEffect.SourcePrefab);
        Transform poolRoot = poolRoots[pooledEffect.SourcePrefab];

        pooledEffect.transform.SetParent(poolRoot, false);
        pooledEffect.gameObject.SetActive(false);
        pool.Enqueue(pooledEffect);
    }

    Queue<PooledParticleEffect> GetOrCreatePool(GameObject effectPrefab)
    {
        if (availableEffects.TryGetValue(effectPrefab, out Queue<PooledParticleEffect> existingPool))
        {
            return existingPool;
        }

        Queue<PooledParticleEffect> newPool = new();
        availableEffects.Add(effectPrefab, newPool);
        poolRoots.Add(effectPrefab, CreatePoolRoot(effectPrefab));

        PooledParticleEffect initialEffect = CreateInstance(effectPrefab);
        if (initialEffect != null)
        {
            initialEffect.gameObject.SetActive(false);
            newPool.Enqueue(initialEffect);
        }

        return newPool;
    }

    Transform CreatePoolRoot(GameObject effectPrefab)
    {
        GameObject rootObject = new($"{effectPrefab.name}_EffectPool");
        rootObject.transform.SetParent(transform, false);
        return rootObject.transform;
    }

    PooledParticleEffect CreateInstance(GameObject effectPrefab)
    {
        Transform poolRoot = poolRoots[effectPrefab];
        GameObject effectObject = Instantiate(effectPrefab, poolRoot);
        PooledParticleEffect pooledEffect = effectObject.GetComponent<PooledParticleEffect>();
        if (pooledEffect == null)
        {
            Debug.LogError($"[BulletEffectPooling] Effect prefab {effectPrefab.name} is missing a PooledParticleEffect component.");
            Destroy(effectObject);
            return null;
        }

        pooledEffect.ConfigurePool(this, effectPrefab);
        effectObject.SetActive(false);
        return pooledEffect;
    }
}
