using System.Collections.Generic;
using UnityEngine;

public class BulletsPolling : MonoBehaviour
{
    readonly Dictionary<GameObject, Queue<NormalBullet>> availableNormalBullets = new();
    readonly Dictionary<GameObject, Transform> normalBulletPoolRoots = new();
    readonly Dictionary<GameObject, Queue<DiscoBall>> availableDiscoBalls = new();
    readonly Dictionary<GameObject, Transform> discoBallPoolRoots = new();

    public NormalBullet SpawnNormalBullet(
        int initialPoolSize,
        NormalBulletSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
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
        bullet.Initialize(this, context);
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

    public DiscoBall SpawnDiscoBall(
        int initialPoolSize,
        DiscoBallSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidDiscoBallPrefab(prefab))
        {
            return null;
        }

        Queue<DiscoBall> pool = GetOrCreateDiscoBallPool(prefab, initialPoolSize);
        DiscoBall discoBall = pool.Count > 0 ? pool.Dequeue() : CreateDiscoBallInstance(prefab);
        if (discoBall == null)
        {
            return null;
        }

        discoBall.BulletObject.SetActive(true);
        discoBall.Initialize(this, context);
        return discoBall;
    }

    public void ReleaseDiscoBall(DiscoBall discoBall, GameObject prefab)
    {
        if (discoBall == null || prefab == null)
        {
            return;
        }

        Queue<DiscoBall> pool = GetOrCreateDiscoBallPool(prefab, 0);
        Transform poolRoot = discoBallPoolRoots[prefab];

        discoBall.BulletObject.SetActive(false);
        discoBall.BulletTransform.SetParent(poolRoot, false);
        pool.Enqueue(discoBall);
    }

    public void ClearAllProjectiles()
    {
        ClearPoolRoots(normalBulletPoolRoots);
        ClearPoolRoots(discoBallPoolRoots);
        availableNormalBullets.Clear();
        normalBulletPoolRoots.Clear();
        availableDiscoBalls.Clear();
        discoBallPoolRoots.Clear();
    }

    static void ClearPoolRoots(Dictionary<GameObject, Transform> poolRoots)
    {
        foreach (Transform poolRoot in poolRoots.Values)
        {
            if (poolRoot == null)
            {
                continue;
            }

            Destroy(poolRoot.gameObject);
        }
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

    Queue<DiscoBall> GetOrCreateDiscoBallPool(GameObject prefab, int initialPoolSize)
    {
        if (availableDiscoBalls.TryGetValue(prefab, out Queue<DiscoBall> existingPool))
        {
            return existingPool;
        }

        Queue<DiscoBall> newPool = new();
        availableDiscoBalls.Add(prefab, newPool);
        discoBallPoolRoots.Add(prefab, CreateDiscoBallPoolRoot(prefab));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            DiscoBall discoBall = CreateDiscoBallInstance(prefab);
            if (discoBall == null)
            {
                break;
            }

            discoBall.BulletObject.SetActive(false);
            newPool.Enqueue(discoBall);
        }

        return newPool;
    }

    Transform CreateDiscoBallPoolRoot(GameObject prefab)
    {
        GameObject rootObject = new($"{prefab.name}_RuntimePool");
        rootObject.transform.SetParent(transform, false);
        return rootObject.transform;
    }

    DiscoBall CreateDiscoBallInstance(GameObject prefab)
    {
        GameObject bulletObject = Instantiate(prefab, discoBallPoolRoots[prefab]);
        DiscoBall discoBall = bulletObject.GetComponent<DiscoBall>();
        if (discoBall == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a DiscoBall component.");
            Destroy(bulletObject);
            return null;
        }

        discoBall.ConfigureRuntimePool(this, prefab);
        discoBall.BulletObject.SetActive(false);
        return discoBall;
    }

    bool IsValidDiscoBallPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] DiscoBall prefab is missing.");
            return false;
        }

        return true;
    }
}
