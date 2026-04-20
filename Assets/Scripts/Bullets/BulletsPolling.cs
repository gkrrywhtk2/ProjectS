using System.Collections.Generic;
using UnityEngine;

public class BulletsPolling : MonoBehaviour
{
    readonly Dictionary<BulletData, Queue<NormalBullet>> availableBullets = new();
    readonly Dictionary<BulletData, Transform> poolRoots = new();

    public NormalBullet Spawn(BulletData bulletData, Vector3 position, Vector2 direction, Transform ownerRoot = null)
    {
        if (!IsValid(bulletData))
        {
            return null;
        }

        Queue<NormalBullet> pool = GetOrCreatePool(bulletData);
        NormalBullet bullet = pool.Count > 0 ? pool.Dequeue() : CreateInstance(bulletData);
        if (bullet == null)
        {
            return null;
        }

        bullet.gameObject.SetActive(true);
        bullet.Initialize(bulletData, position, direction, this, ownerRoot);
        return bullet;
    }

    public void Release(NormalBullet bullet)
    {
        if (bullet == null || bullet.Data == null)
        {
            return;
        }

        Queue<NormalBullet> pool = GetOrCreatePool(bullet.Data);
        Transform poolRoot = poolRoots[bullet.Data];

        bullet.gameObject.SetActive(false);
        bullet.transform.SetParent(poolRoot, false);
        pool.Enqueue(bullet);
    }

    Queue<NormalBullet> GetOrCreatePool(BulletData bulletData)
    {
        if (availableBullets.TryGetValue(bulletData, out Queue<NormalBullet> existingPool))
        {
            return existingPool;
        }

        Queue<NormalBullet> newPool = new();
        availableBullets.Add(bulletData, newPool);
        poolRoots.Add(bulletData, CreatePoolRoot(bulletData));

        for (int index = 0; index < bulletData.InitialPoolSize; index++)
        {
            NormalBullet bullet = CreateInstance(bulletData);
            if (bullet == null)
            {
                break;
            }

            bullet.gameObject.SetActive(false);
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

    NormalBullet CreateInstance(BulletData bulletData)
    {
        GameObject bulletObject = Instantiate(bulletData.Prefab, poolRoots[bulletData]);
        NormalBullet bullet = bulletObject.GetComponent<NormalBullet>();
        if (bullet == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {bulletData.Prefab.name} is missing a NormalBullet-derived component.");
            Destroy(bulletObject);
            return null;
        }

        bullet.ConfigurePool(this, bulletData);
        bullet.gameObject.SetActive(false);
        return bullet;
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
