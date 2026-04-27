using System.Collections.Generic;
using UnityEngine;

public class BulletsPolling : MonoBehaviour
{
    readonly Dictionary<BulletData, Queue<IPoolableBullet>> availableBullets = new();
    readonly Dictionary<BulletData, Transform> poolRoots = new();
    readonly Dictionary<GameObject, Queue<NormalBullet>> availableNormalBullets = new();
    readonly Dictionary<GameObject, Transform> normalBulletPoolRoots = new();

    public IPoolableBullet Spawn(
        BulletData bulletData,
        DamageContext damageContext,
        Vector3 position,
        Vector2 direction,
        Transform ownerRoot = null,
        BulletRuntimeData runtimeData = default)
    {
        if (!IsValid(bulletData))
        {
            return null;
        }

        Queue<IPoolableBullet> pool = GetOrCreatePool(bulletData);
        IPoolableBullet bullet = pool.Count > 0 ? pool.Dequeue() : CreateInstance(bulletData);
        if (bullet == null)
        {
            return null;
        }

        bullet.BulletObject.SetActive(true);
        bullet.Initialize(bulletData, damageContext, runtimeData, position, direction, this, ownerRoot);
        return bullet;
    }

    public void Release(IPoolableBullet bullet)
    {
        if (bullet == null || bullet.Data == null)
        {
            return;
        }

        Queue<IPoolableBullet> pool = GetOrCreatePool(bullet.Data);
        Transform poolRoot = poolRoots[bullet.Data];

        bullet.BulletObject.SetActive(false);
        bullet.BulletTransform.SetParent(poolRoot, false);
        pool.Enqueue(bullet);
    }

    public NormalBullet SpawnNormalBullet(
        GameObject prefab,
        int initialPoolSize,
        DamageContext damageContext,
        NormalBulletRuntimeData runtimeData,
        Vector3 position,
        Vector2 direction,
        Transform ownerRoot = null)
    {
        if (!IsValidNormalBulletPrefab(prefab))
        {
            return null;
        }

        Queue<NormalBullet> pool = GetOrCreateNormalBulletPool(prefab, initialPoolSize);
        NormalBullet bullet = pool.Count > 0 ? pool.Dequeue() : CreateNormalBulletInstance(prefab);
        if (bullet == null)
        {
            return null;
        }

        bullet.BulletObject.SetActive(true);
        bullet.InitializeRuntime(damageContext, runtimeData, position, direction, this, prefab, ownerRoot);
        return bullet;
    }

    public void ReleaseNormalBullet(NormalBullet bullet, GameObject prefab)
    {
        if (bullet == null || prefab == null)
        {
            return;
        }

        Queue<NormalBullet> pool = GetOrCreateNormalBulletPool(prefab, 0);
        Transform poolRoot = normalBulletPoolRoots[prefab];

        bullet.BulletObject.SetActive(false);
        bullet.BulletTransform.SetParent(poolRoot, false);
        pool.Enqueue(bullet);
    }

    Queue<IPoolableBullet> GetOrCreatePool(BulletData bulletData)
    {
        if (availableBullets.TryGetValue(bulletData, out Queue<IPoolableBullet> existingPool))
        {
            return existingPool;
        }

        Queue<IPoolableBullet> newPool = new();
        availableBullets.Add(bulletData, newPool);
        poolRoots.Add(bulletData, CreatePoolRoot(bulletData));

        for (int index = 0; index < bulletData.InitialPoolSize; index++)
        {
            IPoolableBullet bullet = CreateInstance(bulletData);
            if (bullet == null)
            {
                break;
            }

            bullet.BulletObject.SetActive(false);
            newPool.Enqueue(bullet);
        }

        return newPool;
    }

    Transform CreatePoolRoot(BulletData bulletData)
    {
        GameObject rootObject = new($"{bulletData.name}_Pool");
        rootObject.transform.SetParent(transform, false);
        return rootObject.transform;
    }

    IPoolableBullet CreateInstance(BulletData bulletData)
    {
        GameObject bulletObject = Instantiate(bulletData.Prefab, poolRoots[bulletData]);
        IPoolableBullet bullet = FindPoolableBullet(bulletObject);
        if (bullet == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {bulletData.Prefab.name} is missing an IPoolableBullet component.");
            Destroy(bulletObject);
            return null;
        }

        bullet.ConfigurePool(this, bulletData);
        bullet.BulletObject.SetActive(false);
        return bullet;
    }

    IPoolableBullet FindPoolableBullet(GameObject bulletObject)
    {
        MonoBehaviour[] bulletComponents = bulletObject.GetComponents<MonoBehaviour>();
        foreach (MonoBehaviour component in bulletComponents)
        {
            if (component is IPoolableBullet poolableBullet)
            {
                return poolableBullet;
            }
        }

        return null;
    }

    bool IsValid(BulletData bulletData)
    {
        if (bulletData == null)
        {
            Debug.LogError("[BulletsPolling] Bullet data is missing.");
            return false;
        }

        if (bulletData.Prefab == null)
        {
            Debug.LogError($"[BulletsPolling] Bullet prefab is missing on {bulletData.name}.");
            return false;
        }

        return true;
    }

    Queue<NormalBullet> GetOrCreateNormalBulletPool(GameObject prefab, int initialPoolSize)
    {
        if (availableNormalBullets.TryGetValue(prefab, out Queue<NormalBullet> existingPool))
        {
            return existingPool;
        }

        Queue<NormalBullet> newPool = new();
        availableNormalBullets.Add(prefab, newPool);
        normalBulletPoolRoots.Add(prefab, CreateNormalBulletPoolRoot(prefab));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            NormalBullet bullet = CreateNormalBulletInstance(prefab);
            if (bullet == null)
            {
                break;
            }

            bullet.BulletObject.SetActive(false);
            newPool.Enqueue(bullet);
        }

        return newPool;
    }

    Transform CreateNormalBulletPoolRoot(GameObject prefab)
    {
        GameObject rootObject = new($"{prefab.name}_RuntimePool");
        rootObject.transform.SetParent(transform, false);
        return rootObject.transform;
    }

    NormalBullet CreateNormalBulletInstance(GameObject prefab)
    {
        GameObject bulletObject = Instantiate(prefab, normalBulletPoolRoots[prefab]);
        NormalBullet bullet = bulletObject.GetComponent<NormalBullet>();
        if (bullet == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a NormalBullet component.");
            Destroy(bulletObject);
            return null;
        }

        bullet.ConfigureRuntimePool(this, prefab);
        bullet.BulletObject.SetActive(false);
        return bullet;
    }

    bool IsValidNormalBulletPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] NormalBullet prefab is missing.");
            return false;
        }

        return true;
    }
}
