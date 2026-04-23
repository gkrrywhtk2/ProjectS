using System.Collections.Generic;
using UnityEngine;

public class BulletsPolling : MonoBehaviour
{
    readonly Dictionary<BulletData, Queue<IPoolableBullet>> availableBullets = new();
    readonly Dictionary<BulletData, Transform> poolRoots = new();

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
}
