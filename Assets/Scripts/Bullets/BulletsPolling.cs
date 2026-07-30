using System.Collections.Generic;
using UnityEngine;

public class BulletsPolling : MonoBehaviour
{
    readonly Dictionary<GameObject, Queue<Shuriken>> availableShurikens = new();
    readonly Dictionary<GameObject, Transform> shurikenPoolRoots = new();
    readonly Dictionary<GameObject, Queue<DiscoBall>> availableDiscoBalls = new();
    readonly Dictionary<GameObject, Transform> discoBallPoolRoots = new();
    readonly Dictionary<GameObject, Queue<FireBall>> availableFireBalls = new();
    readonly Dictionary<GameObject, Transform> fireBallPoolRoots = new();
    readonly Dictionary<GameObject, Queue<FireBall_Explosion>> availableFireBallExplosions = new();
    readonly Dictionary<GameObject, Transform> fireBallExplosionPoolRoots = new();
    readonly Dictionary<GameObject, Queue<CorruptionBall>> availableCorruptionBalls = new();
    readonly Dictionary<GameObject, Transform> corruptionBallPoolRoots = new();
    readonly Dictionary<GameObject, Queue<BallLightning>> availableBallLightnings = new();
    readonly Dictionary<GameObject, Transform> ballLightningPoolRoots = new();
    readonly Dictionary<GameObject, Queue<WaterCannon>> availableWaterCannons = new();
    readonly Dictionary<GameObject, Transform> waterCannonPoolRoots = new();
    readonly Dictionary<GameObject, Queue<FlameBurst>> availableFlameBursts = new();
    readonly Dictionary<GameObject, Transform> flameBurstPoolRoots = new();
    readonly Dictionary<GameObject, Queue<Barrel_Roll>> availableBarrelRolls = new();
    readonly Dictionary<GameObject, Transform> barrelRollPoolRoots = new();
    readonly Dictionary<GameObject, Queue<Barrel_Roll_Explosion>> availableBarrelRollExplosions = new();
    readonly Dictionary<GameObject, Transform> barrelRollExplosionPoolRoots = new();
    readonly Dictionary<GameObject, Queue<Tornado>> availableTornados = new();
    readonly Dictionary<GameObject, Transform> tornadoPoolRoots = new();
    readonly Dictionary<GameObject, Queue<GuideBullet>> availableGuideBullets = new();
    readonly Dictionary<GameObject, Transform> guideBulletPoolRoots = new();

    public Shuriken SpawnShuriken(
        int initialPoolSize,
        ShurikenSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidShurikenPrefab(prefab))
        {
            return null;
        }

        Queue<Shuriken> pool = GetOrCreateShurikenPool(prefab, initialPoolSize);
        Shuriken bullet = pool.Count > 0 ? pool.Dequeue() : CreateShurikenInstance(prefab);
        if (bullet == null)
        {
            return null;
        }

        bullet.BulletObject.SetActive(true);
        bullet.Initialize(this, context);
        return bullet;
    }

    public void ReleaseShuriken(Shuriken bullet, GameObject prefab)
    {
        if (bullet == null || prefab == null)
        {
            return;
        }

        Queue<Shuriken> pool = GetOrCreateShurikenPool(prefab, 0);
        Transform poolRoot = shurikenPoolRoots[prefab];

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

    public FireBall SpawnFireBall(
        int initialPoolSize,
        FireBallSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidFireBallPrefab(prefab))
        {
            return null;
        }

        Queue<FireBall> pool = GetOrCreateFireBallPool(prefab, initialPoolSize);
        FireBall fireBall = pool.Count > 0 ? pool.Dequeue() : CreateFireBallInstance(prefab);
        if (fireBall == null)
        {
            return null;
        }

        fireBall.BulletObject.SetActive(true);
        fireBall.Initialize(this, context);
        return fireBall;
    }

    public void ReleaseFireBall(FireBall fireBall, GameObject prefab)
    {
        if (fireBall == null || prefab == null)
        {
            return;
        }

        Queue<FireBall> pool = GetOrCreateFireBallPool(prefab, 0);
        Transform poolRoot = fireBallPoolRoots[prefab];

        fireBall.BulletObject.SetActive(false);
        fireBall.BulletTransform.SetParent(poolRoot, false);
        pool.Enqueue(fireBall);
    }

    public FireBall_Explosion SpawnFireBallExplosion(
        int initialPoolSize,
        FireBallExplosionSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidFireBallExplosionPrefab(prefab))
        {
            return null;
        }

        Queue<FireBall_Explosion> pool = GetOrCreateFireBallExplosionPool(prefab, initialPoolSize);
        FireBall_Explosion explosion = pool.Count > 0 ? pool.Dequeue() : CreateFireBallExplosionInstance(prefab);
        if (explosion == null)
        {
            return null;
        }

        explosion.ExplosionObject.SetActive(true);
        explosion.Initialize(this, context);
        return explosion;
    }

    public void ReleaseFireBallExplosion(FireBall_Explosion explosion, GameObject prefab)
    {
        if (explosion == null || prefab == null)
        {
            return;
        }

        Queue<FireBall_Explosion> pool = GetOrCreateFireBallExplosionPool(prefab, 0);
        Transform poolRoot = fireBallExplosionPoolRoots[prefab];

        explosion.ExplosionObject.SetActive(false);
        explosion.ExplosionTransform.SetParent(poolRoot, false);
        pool.Enqueue(explosion);
    }

    public CorruptionBall SpawnCorruptionBall(
        int initialPoolSize,
        CorruptionBallSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidCorruptionBallPrefab(prefab))
        {
            return null;
        }

        Queue<CorruptionBall> pool = GetOrCreateCorruptionBallPool(prefab, initialPoolSize);
        CorruptionBall corruptionBall = pool.Count > 0 ? pool.Dequeue() : CreateCorruptionBallInstance(prefab);
        if (corruptionBall == null)
        {
            return null;
        }

        corruptionBall.BallObject.SetActive(true);
        corruptionBall.Initialize(this, context);
        return corruptionBall;
    }

    public void ReleaseCorruptionBall(CorruptionBall corruptionBall, GameObject prefab)
    {
        if (corruptionBall == null || prefab == null)
        {
            return;
        }

        Queue<CorruptionBall> pool = GetOrCreateCorruptionBallPool(prefab, 0);
        Transform poolRoot = corruptionBallPoolRoots[prefab];

        corruptionBall.BallObject.SetActive(false);
        corruptionBall.BallTransform.SetParent(poolRoot, false);
        pool.Enqueue(corruptionBall);
    }

    public BallLightning SpawnBallLightning(
        int initialPoolSize,
        BallLightningSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidBallLightningPrefab(prefab))
        {
            return null;
        }

        Queue<BallLightning> pool = GetOrCreateBallLightningPool(prefab, initialPoolSize);
        BallLightning ballLightning = pool.Count > 0 ? pool.Dequeue() : CreateBallLightningInstance(prefab);
        if (ballLightning == null)
        {
            return null;
        }

        ballLightning.BallObject.SetActive(true);
        ballLightning.Initialize(this, context);
        return ballLightning;
    }

    public void ReleaseBallLightning(BallLightning ballLightning, GameObject prefab)
    {
        if (ballLightning == null || prefab == null)
        {
            return;
        }

        Queue<BallLightning> pool = GetOrCreateBallLightningPool(prefab, 0);
        Transform poolRoot = ballLightningPoolRoots[prefab];

        ballLightning.BallObject.SetActive(false);
        ballLightning.BallTransform.SetParent(poolRoot, false);
        pool.Enqueue(ballLightning);
    }

    public WaterCannon SpawnWaterCannon(
        int initialPoolSize,
        WaterCannonSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidWaterCannonPrefab(prefab))
        {
            return null;
        }

        Queue<WaterCannon> pool = GetOrCreateWaterCannonPool(prefab, initialPoolSize);
        WaterCannon waterCannon = pool.Count > 0 ? pool.Dequeue() : CreateWaterCannonInstance(prefab);
        if (waterCannon == null)
        {
            return null;
        }

        waterCannon.CannonObject.SetActive(true);
        waterCannon.Initialize(this, context);
        return waterCannon;
    }

    public void ReleaseWaterCannon(WaterCannon waterCannon, GameObject prefab)
    {
        if (waterCannon == null || prefab == null)
        {
            return;
        }

        Queue<WaterCannon> pool = GetOrCreateWaterCannonPool(prefab, 0);
        Transform poolRoot = waterCannonPoolRoots[prefab];

        waterCannon.CannonObject.SetActive(false);
        waterCannon.CannonTransform.SetParent(poolRoot, false);
        pool.Enqueue(waterCannon);
    }

    public FlameBurst SpawnFlameBurst(
        int initialPoolSize,
        FlameBurstSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidFlameBurstPrefab(prefab))
        {
            return null;
        }

        Queue<FlameBurst> pool = GetOrCreateFlameBurstPool(prefab, initialPoolSize);
        FlameBurst flameBurst = pool.Count > 0 ? pool.Dequeue() : CreateFlameBurstInstance(prefab);
        if (flameBurst == null)
        {
            return null;
        }

        Transform poolRoot = flameBurstPoolRoots[prefab];
        flameBurst.BurstTransform.SetParent(poolRoot, false);
        flameBurst.BurstTransform.position = context.WorldPosition;
        flameBurst.BurstTransform.rotation = context.WorldRotation;
        flameBurst.BurstTransform.localScale = context.LocalScale;
        flameBurst.BurstObject.SetActive(true);
        flameBurst.Initialize(this, context);
        return flameBurst;
    }

    public void ReleaseFlameBurst(FlameBurst flameBurst, GameObject prefab)
    {
        if (flameBurst == null || prefab == null)
        {
            return;
        }

        Queue<FlameBurst> pool = GetOrCreateFlameBurstPool(prefab, 0);
        Transform poolRoot = flameBurstPoolRoots[prefab];

        flameBurst.BurstObject.SetActive(false);
        flameBurst.BurstTransform.SetParent(poolRoot, false);
        pool.Enqueue(flameBurst);
    }

    public Barrel_Roll SpawnBarrelRoll(
        int initialPoolSize,
        BarrelRollSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidBarrelRollPrefab(prefab))
        {
            return null;
        }

        Queue<Barrel_Roll> pool = GetOrCreateBarrelRollPool(prefab, initialPoolSize);
        Barrel_Roll barrelRoll = pool.Count > 0 ? pool.Dequeue() : CreateBarrelRollInstance(prefab);
        if (barrelRoll == null)
        {
            return null;
        }

        barrelRoll.BarrelObject.SetActive(true);
        barrelRoll.Initialize(this, context);
        return barrelRoll;
    }

    public void ReleaseBarrelRoll(Barrel_Roll barrelRoll, GameObject prefab)
    {
        if (barrelRoll == null || prefab == null)
        {
            return;
        }

        Queue<Barrel_Roll> pool = GetOrCreateBarrelRollPool(prefab, 0);
        Transform poolRoot = barrelRollPoolRoots[prefab];

        barrelRoll.BarrelObject.SetActive(false);
        barrelRoll.BarrelTransform.SetParent(poolRoot, false);
        pool.Enqueue(barrelRoll);
    }

    public Barrel_Roll_Explosion SpawnBarrelRollExplosion(
        int initialPoolSize,
        BarrelRollExplosionSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidBarrelRollExplosionPrefab(prefab))
        {
            return null;
        }

        Queue<Barrel_Roll_Explosion> pool = GetOrCreateBarrelRollExplosionPool(prefab, initialPoolSize);
        Barrel_Roll_Explosion explosion = pool.Count > 0 ? pool.Dequeue() : CreateBarrelRollExplosionInstance(prefab);
        if (explosion == null)
        {
            return null;
        }

        explosion.ExplosionObject.SetActive(true);
        explosion.Initialize(this, context);
        return explosion;
    }

    public void ReleaseBarrelRollExplosion(Barrel_Roll_Explosion explosion, GameObject prefab)
    {
        if (explosion == null || prefab == null)
        {
            return;
        }

        Queue<Barrel_Roll_Explosion> pool = GetOrCreateBarrelRollExplosionPool(prefab, 0);
        Transform poolRoot = barrelRollExplosionPoolRoots[prefab];

        explosion.ExplosionObject.SetActive(false);
        explosion.ExplosionTransform.SetParent(poolRoot, false);
        pool.Enqueue(explosion);
    }

    public Tornado SpawnTornado(
        int initialPoolSize,
        TornadoSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidTornadoPrefab(prefab))
        {
            return null;
        }

        Queue<Tornado> pool = GetOrCreateTornadoPool(prefab, initialPoolSize);
        Tornado tornado = pool.Count > 0 ? pool.Dequeue() : CreateTornadoInstance(prefab);
        if (tornado == null)
        {
            return null;
        }

        tornado.BulletObject.SetActive(true);
        tornado.Initialize(this, context);
        return tornado;
    }

    public void ReleaseTornado(Tornado tornado, GameObject prefab)
    {
        if (tornado == null || prefab == null)
        {
            return;
        }

        Queue<Tornado> pool = GetOrCreateTornadoPool(prefab, 0);
        Transform poolRoot = tornadoPoolRoots[prefab];

        tornado.BulletObject.SetActive(false);
        tornado.BulletTransform.SetParent(poolRoot, false);
        pool.Enqueue(tornado);
    }

    public GuideBullet SpawnGuideBullet(
        int initialPoolSize,
        GuideBulletSpawnContext context)
    {
        GameObject prefab = context.SourcePrefab;
        if (!IsValidGuideBulletPrefab(prefab))
        {
            return null;
        }

        Queue<GuideBullet> pool = GetOrCreateGuideBulletPool(prefab, initialPoolSize);
        GuideBullet guideBullet = pool.Count > 0 ? pool.Dequeue() : CreateGuideBulletInstance(prefab);
        if (guideBullet == null)
        {
            return null;
        }

        guideBullet.BulletObject.SetActive(true);
        guideBullet.Initialize(context);
        return guideBullet;
    }

    public void ReleaseGuideBullet(GuideBullet guideBullet, GameObject prefab)
    {
        if (guideBullet == null || prefab == null)
        {
            return;
        }

        Queue<GuideBullet> pool = GetOrCreateGuideBulletPool(prefab, 0);
        Transform poolRoot = guideBulletPoolRoots[prefab];

        guideBullet.BulletObject.SetActive(false);
        guideBullet.BulletTransform.SetParent(poolRoot, false);
        pool.Enqueue(guideBullet);
    }

    public void ClearAllProjectiles()
    {
        ClearPoolRoots(shurikenPoolRoots);
        ClearPoolRoots(discoBallPoolRoots);
        ClearPoolRoots(fireBallPoolRoots);
        ClearPoolRoots(fireBallExplosionPoolRoots);
        ClearPoolRoots(corruptionBallPoolRoots);
        ClearPoolRoots(ballLightningPoolRoots);
        ClearPoolRoots(waterCannonPoolRoots);
        ClearPoolRoots(flameBurstPoolRoots);
        ClearPoolRoots(barrelRollPoolRoots);
        ClearPoolRoots(barrelRollExplosionPoolRoots);
        ClearPoolRoots(tornadoPoolRoots);
        ClearPoolRoots(guideBulletPoolRoots);
        availableShurikens.Clear();
        shurikenPoolRoots.Clear();
        availableDiscoBalls.Clear();
        discoBallPoolRoots.Clear();
        availableFireBalls.Clear();
        fireBallPoolRoots.Clear();
        availableFireBallExplosions.Clear();
        fireBallExplosionPoolRoots.Clear();
        availableCorruptionBalls.Clear();
        corruptionBallPoolRoots.Clear();
        availableBallLightnings.Clear();
        ballLightningPoolRoots.Clear();
        availableWaterCannons.Clear();
        waterCannonPoolRoots.Clear();
        availableFlameBursts.Clear();
        flameBurstPoolRoots.Clear();
        availableBarrelRolls.Clear();
        barrelRollPoolRoots.Clear();
        availableBarrelRollExplosions.Clear();
        barrelRollExplosionPoolRoots.Clear();
        availableTornados.Clear();
        tornadoPoolRoots.Clear();
        availableGuideBullets.Clear();
        guideBulletPoolRoots.Clear();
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

    Queue<Shuriken> GetOrCreateShurikenPool(GameObject prefab, int initialPoolSize)
    {
        if (availableShurikens.TryGetValue(prefab, out Queue<Shuriken> existingPool))
        {
            return existingPool;
        }

        Queue<Shuriken> newPool = new();
        availableShurikens.Add(prefab, newPool);
        shurikenPoolRoots.Add(prefab, CreateShurikenPoolRoot(prefab));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            Shuriken bullet = CreateShurikenInstance(prefab);
            if (bullet == null)
            {
                break;
            }

            bullet.BulletObject.SetActive(false);
            newPool.Enqueue(bullet);
        }

        return newPool;
    }

    Transform CreateShurikenPoolRoot(GameObject prefab)
    {
        GameObject rootObject = new($"{prefab.name}_RuntimePool");
        rootObject.transform.SetParent(transform, false);
        return rootObject.transform;
    }

    Shuriken CreateShurikenInstance(GameObject prefab)
    {
        GameObject bulletObject = Instantiate(prefab, shurikenPoolRoots[prefab]);
        Shuriken bullet = bulletObject.GetComponent<Shuriken>();
        if (bullet == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a Shuriken component.");
            Destroy(bulletObject);
            return null;
        }

        bullet.ConfigureRuntimePool(this, prefab);
        bullet.BulletObject.SetActive(false);
        return bullet;
    }

    bool IsValidShurikenPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] Shuriken prefab is missing.");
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

    Queue<FireBall> GetOrCreateFireBallPool(GameObject prefab, int initialPoolSize)
    {
        if (availableFireBalls.TryGetValue(prefab, out Queue<FireBall> existingPool))
        {
            return existingPool;
        }

        Queue<FireBall> newPool = new();
        availableFireBalls.Add(prefab, newPool);
        fireBallPoolRoots.Add(prefab, CreatePoolRoot(prefab, "RuntimePool"));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            FireBall fireBall = CreateFireBallInstance(prefab);
            if (fireBall == null)
            {
                break;
            }

            fireBall.BulletObject.SetActive(false);
            newPool.Enqueue(fireBall);
        }

        return newPool;
    }

    FireBall CreateFireBallInstance(GameObject prefab)
    {
        GameObject fireBallObject = Instantiate(prefab, fireBallPoolRoots[prefab]);
        FireBall fireBall = fireBallObject.GetComponent<FireBall>();
        if (fireBall == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a FireBall component.");
            Destroy(fireBallObject);
            return null;
        }

        fireBall.ConfigureRuntimePool(this, prefab);
        fireBall.BulletObject.SetActive(false);
        return fireBall;
    }

    bool IsValidFireBallPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] FireBall prefab is missing.");
            return false;
        }

        return true;
    }

    Queue<FireBall_Explosion> GetOrCreateFireBallExplosionPool(GameObject prefab, int initialPoolSize)
    {
        if (availableFireBallExplosions.TryGetValue(prefab, out Queue<FireBall_Explosion> existingPool))
        {
            return existingPool;
        }

        Queue<FireBall_Explosion> newPool = new();
        availableFireBallExplosions.Add(prefab, newPool);
        fireBallExplosionPoolRoots.Add(prefab, CreatePoolRoot(prefab, "ExplosionPool"));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            FireBall_Explosion explosion = CreateFireBallExplosionInstance(prefab);
            if (explosion == null)
            {
                break;
            }

            explosion.ExplosionObject.SetActive(false);
            newPool.Enqueue(explosion);
        }

        return newPool;
    }

    FireBall_Explosion CreateFireBallExplosionInstance(GameObject prefab)
    {
        GameObject explosionObject = Instantiate(prefab, fireBallExplosionPoolRoots[prefab]);
        FireBall_Explosion explosion = explosionObject.GetComponent<FireBall_Explosion>();
        if (explosion == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a FireBall_Explosion component.");
            Destroy(explosionObject);
            return null;
        }

        explosion.ConfigureRuntimePool(this, prefab);
        explosion.ExplosionObject.SetActive(false);
        return explosion;
    }

    bool IsValidFireBallExplosionPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] FireBall explosion prefab is missing.");
            return false;
        }

        return true;
    }

    Queue<CorruptionBall> GetOrCreateCorruptionBallPool(GameObject prefab, int initialPoolSize)
    {
        if (availableCorruptionBalls.TryGetValue(prefab, out Queue<CorruptionBall> existingPool))
        {
            return existingPool;
        }

        Queue<CorruptionBall> newPool = new();
        availableCorruptionBalls.Add(prefab, newPool);
        corruptionBallPoolRoots.Add(prefab, CreatePoolRoot(prefab, "RuntimePool"));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            CorruptionBall corruptionBall = CreateCorruptionBallInstance(prefab);
            if (corruptionBall == null)
            {
                break;
            }

            corruptionBall.BallObject.SetActive(false);
            newPool.Enqueue(corruptionBall);
        }

        return newPool;
    }

    CorruptionBall CreateCorruptionBallInstance(GameObject prefab)
    {
        GameObject corruptionBallObject = Instantiate(prefab, corruptionBallPoolRoots[prefab]);
        CorruptionBall corruptionBall = corruptionBallObject.GetComponent<CorruptionBall>();
        if (corruptionBall == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a CorruptionBall component.");
            Destroy(corruptionBallObject);
            return null;
        }

        corruptionBall.ConfigureRuntimePool(this, prefab);
        corruptionBall.BallObject.SetActive(false);
        return corruptionBall;
    }

    bool IsValidCorruptionBallPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] CorruptionBall prefab is missing.");
            return false;
        }

        return true;
    }

    Queue<BallLightning> GetOrCreateBallLightningPool(GameObject prefab, int initialPoolSize)
    {
        if (availableBallLightnings.TryGetValue(prefab, out Queue<BallLightning> existingPool))
        {
            return existingPool;
        }

        Queue<BallLightning> newPool = new();
        availableBallLightnings.Add(prefab, newPool);
        ballLightningPoolRoots.Add(prefab, CreatePoolRoot(prefab, "RuntimePool"));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            BallLightning ballLightning = CreateBallLightningInstance(prefab);
            if (ballLightning == null)
            {
                break;
            }

            ballLightning.BallObject.SetActive(false);
            newPool.Enqueue(ballLightning);
        }

        return newPool;
    }

    BallLightning CreateBallLightningInstance(GameObject prefab)
    {
        GameObject ballLightningObject = Instantiate(prefab, ballLightningPoolRoots[prefab]);
        BallLightning ballLightning = ballLightningObject.GetComponent<BallLightning>();
        if (ballLightning == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a BallLightning component.");
            Destroy(ballLightningObject);
            return null;
        }

        ballLightning.ConfigureRuntimePool(this, prefab);
        ballLightning.BallObject.SetActive(false);
        return ballLightning;
    }

    bool IsValidBallLightningPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] BallLightning prefab is missing.");
            return false;
        }

        return true;
    }

    Queue<WaterCannon> GetOrCreateWaterCannonPool(GameObject prefab, int initialPoolSize)
    {
        if (availableWaterCannons.TryGetValue(prefab, out Queue<WaterCannon> existingPool))
        {
            return existingPool;
        }

        Queue<WaterCannon> newPool = new();
        availableWaterCannons.Add(prefab, newPool);
        waterCannonPoolRoots.Add(prefab, CreatePoolRoot(prefab, "RuntimePool"));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            WaterCannon waterCannon = CreateWaterCannonInstance(prefab);
            if (waterCannon == null)
            {
                break;
            }

            waterCannon.CannonObject.SetActive(false);
            newPool.Enqueue(waterCannon);
        }

        return newPool;
    }

    WaterCannon CreateWaterCannonInstance(GameObject prefab)
    {
        GameObject waterCannonObject = Instantiate(prefab, waterCannonPoolRoots[prefab]);
        WaterCannon waterCannon = waterCannonObject.GetComponent<WaterCannon>();
        if (waterCannon == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a WaterCannon component.");
            Destroy(waterCannonObject);
            return null;
        }

        waterCannon.ConfigureRuntimePool(this, prefab);
        waterCannon.CannonObject.SetActive(false);
        return waterCannon;
    }

    bool IsValidWaterCannonPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] WaterCannon prefab is missing.");
            return false;
        }

        return true;
    }

    Queue<FlameBurst> GetOrCreateFlameBurstPool(GameObject prefab, int initialPoolSize)
    {
        if (availableFlameBursts.TryGetValue(prefab, out Queue<FlameBurst> existingPool))
        {
            return existingPool;
        }

        Queue<FlameBurst> newPool = new();
        availableFlameBursts.Add(prefab, newPool);
        flameBurstPoolRoots.Add(prefab, CreatePoolRoot(prefab, "RuntimePool"));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            FlameBurst flameBurst = CreateFlameBurstInstance(prefab);
            if (flameBurst == null)
            {
                break;
            }

            flameBurst.BurstObject.SetActive(false);
            newPool.Enqueue(flameBurst);
        }

        return newPool;
    }

    FlameBurst CreateFlameBurstInstance(GameObject prefab)
    {
        GameObject flameBurstObject = Instantiate(prefab, flameBurstPoolRoots[prefab]);
        FlameBurst flameBurst = flameBurstObject.GetComponent<FlameBurst>();
        if (flameBurst == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a FlameBurst component.");
            Destroy(flameBurstObject);
            return null;
        }

        flameBurst.ConfigureRuntimePool(this, prefab);
        flameBurst.BurstObject.SetActive(false);
        return flameBurst;
    }

    bool IsValidFlameBurstPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] FlameBurst prefab is missing.");
            return false;
        }

        return true;
    }

    Queue<Barrel_Roll> GetOrCreateBarrelRollPool(GameObject prefab, int initialPoolSize)
    {
        if (availableBarrelRolls.TryGetValue(prefab, out Queue<Barrel_Roll> existingPool))
        {
            return existingPool;
        }

        Queue<Barrel_Roll> newPool = new();
        availableBarrelRolls.Add(prefab, newPool);
        barrelRollPoolRoots.Add(prefab, CreatePoolRoot(prefab, "RuntimePool"));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            Barrel_Roll barrelRoll = CreateBarrelRollInstance(prefab);
            if (barrelRoll == null)
            {
                break;
            }

            barrelRoll.BarrelObject.SetActive(false);
            newPool.Enqueue(barrelRoll);
        }

        return newPool;
    }

    Barrel_Roll CreateBarrelRollInstance(GameObject prefab)
    {
        GameObject barrelRollObject = Instantiate(prefab, barrelRollPoolRoots[prefab]);
        Barrel_Roll barrelRoll = barrelRollObject.GetComponent<Barrel_Roll>();
        if (barrelRoll == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a Barrel_Roll component.");
            Destroy(barrelRollObject);
            return null;
        }

        barrelRoll.ConfigureRuntimePool(this, prefab);
        barrelRoll.BarrelObject.SetActive(false);
        return barrelRoll;
    }

    bool IsValidBarrelRollPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] Barrel Roll prefab is missing.");
            return false;
        }

        return true;
    }

    Queue<Barrel_Roll_Explosion> GetOrCreateBarrelRollExplosionPool(GameObject prefab, int initialPoolSize)
    {
        if (availableBarrelRollExplosions.TryGetValue(prefab, out Queue<Barrel_Roll_Explosion> existingPool))
        {
            return existingPool;
        }

        Queue<Barrel_Roll_Explosion> newPool = new();
        availableBarrelRollExplosions.Add(prefab, newPool);
        barrelRollExplosionPoolRoots.Add(prefab, CreatePoolRoot(prefab, "ExplosionPool"));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            Barrel_Roll_Explosion explosion = CreateBarrelRollExplosionInstance(prefab);
            if (explosion == null)
            {
                break;
            }

            explosion.ExplosionObject.SetActive(false);
            newPool.Enqueue(explosion);
        }

        return newPool;
    }

    Barrel_Roll_Explosion CreateBarrelRollExplosionInstance(GameObject prefab)
    {
        GameObject explosionObject = Instantiate(prefab, barrelRollExplosionPoolRoots[prefab]);
        Barrel_Roll_Explosion explosion = explosionObject.GetComponent<Barrel_Roll_Explosion>();
        if (explosion == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a Barrel_Roll_Explosion component.");
            Destroy(explosionObject);
            return null;
        }

        explosion.ConfigureRuntimePool(this, prefab);
        explosion.ExplosionObject.SetActive(false);
        return explosion;
    }

    bool IsValidBarrelRollExplosionPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] Barrel Roll explosion prefab is missing.");
            return false;
        }

        return true;
    }

    Queue<Tornado> GetOrCreateTornadoPool(GameObject prefab, int initialPoolSize)
    {
        if (availableTornados.TryGetValue(prefab, out Queue<Tornado> existingPool))
        {
            return existingPool;
        }

        Queue<Tornado> newPool = new();
        availableTornados.Add(prefab, newPool);
        tornadoPoolRoots.Add(prefab, CreatePoolRoot(prefab, "RuntimePool"));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            Tornado tornado = CreateTornadoInstance(prefab);
            if (tornado == null)
            {
                break;
            }

            tornado.BulletObject.SetActive(false);
            newPool.Enqueue(tornado);
        }

        return newPool;
    }

    Tornado CreateTornadoInstance(GameObject prefab)
    {
        GameObject tornadoObject = Instantiate(prefab, tornadoPoolRoots[prefab]);
        Tornado tornado = tornadoObject.GetComponent<Tornado>();
        if (tornado == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a Tornado component.");
            Destroy(tornadoObject);
            return null;
        }

        tornado.ConfigureRuntimePool(this, prefab);
        tornado.BulletObject.SetActive(false);
        return tornado;
    }

    bool IsValidTornadoPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] Tornado prefab is missing.");
            return false;
        }

        return true;
    }

    Queue<GuideBullet> GetOrCreateGuideBulletPool(GameObject prefab, int initialPoolSize)
    {
        if (availableGuideBullets.TryGetValue(prefab, out Queue<GuideBullet> existingPool))
        {
            return existingPool;
        }

        Queue<GuideBullet> newPool = new();
        availableGuideBullets.Add(prefab, newPool);
        guideBulletPoolRoots.Add(prefab, CreatePoolRoot(prefab, "RuntimePool"));

        int clampedInitialPoolSize = Mathf.Max(0, initialPoolSize);
        for (int index = 0; index < clampedInitialPoolSize; index++)
        {
            GuideBullet guideBullet = CreateGuideBulletInstance(prefab);
            if (guideBullet == null)
            {
                break;
            }

            guideBullet.BulletObject.SetActive(false);
            newPool.Enqueue(guideBullet);
        }

        return newPool;
    }

    GuideBullet CreateGuideBulletInstance(GameObject prefab)
    {
        GameObject guideBulletObject = Instantiate(prefab, guideBulletPoolRoots[prefab]);
        GuideBullet guideBullet = guideBulletObject.GetComponent<GuideBullet>();
        if (guideBullet == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a GuideBullet component.");
            Destroy(guideBulletObject);
            return null;
        }

        guideBullet.BulletObject.SetActive(false);
        return guideBullet;
    }

    bool IsValidGuideBulletPrefab(GameObject prefab)
    {
        if (prefab == null)
        {
            Debug.LogError("[BulletsPolling] GuideBullet prefab is missing.");
            return false;
        }

        return true;
    }

    Transform CreatePoolRoot(GameObject prefab, string suffix)
    {
        GameObject rootObject = new($"{prefab.name}_{suffix}");
        rootObject.transform.SetParent(transform, false);
        return rootObject.transform;
    }
}
