using System;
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
        SkillAudioFeedback.ReportCast(1);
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
        SkillAudioFeedback.ReportCast(3);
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
        SkillAudioFeedback.ReportCast(4);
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
        SkillAudioFeedback.ReportCast(5);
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
        SkillAudioFeedback.ReportCast(6);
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
        SkillAudioFeedback.ReportCast(7);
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
        SkillAudioFeedback.ReportCast(8);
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
        SkillAudioFeedback.ReportCast(9);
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

    Queue<Shuriken> GetOrCreateShurikenPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableShurikens, shurikenPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(Shuriken));

    Shuriken CreateShurikenInstance(GameObject prefab) =>
        CreateInstance<Shuriken>(prefab, shurikenPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(Shuriken));

    bool IsValidShurikenPrefab(GameObject prefab) => IsValidPrefab(prefab, nameof(Shuriken));

    Queue<DiscoBall> GetOrCreateDiscoBallPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableDiscoBalls, discoBallPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(DiscoBall));

    DiscoBall CreateDiscoBallInstance(GameObject prefab) =>
        CreateInstance<DiscoBall>(prefab, discoBallPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(DiscoBall));

    bool IsValidDiscoBallPrefab(GameObject prefab) => IsValidPrefab(prefab, nameof(DiscoBall));

    Queue<FireBall> GetOrCreateFireBallPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableFireBalls, fireBallPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(FireBall));

    FireBall CreateFireBallInstance(GameObject prefab) =>
        CreateInstance<FireBall>(prefab, fireBallPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(FireBall));

    bool IsValidFireBallPrefab(GameObject prefab) => IsValidPrefab(prefab, nameof(FireBall));

    Queue<FireBall_Explosion> GetOrCreateFireBallExplosionPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableFireBallExplosions, fireBallExplosionPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(FireBall_Explosion), "ExplosionPool");

    FireBall_Explosion CreateFireBallExplosionInstance(GameObject prefab) =>
        CreateInstance<FireBall_Explosion>(prefab, fireBallExplosionPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(FireBall_Explosion));

    bool IsValidFireBallExplosionPrefab(GameObject prefab) => IsValidPrefab(prefab, "FireBall explosion");

    Queue<CorruptionBall> GetOrCreateCorruptionBallPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableCorruptionBalls, corruptionBallPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(CorruptionBall));

    CorruptionBall CreateCorruptionBallInstance(GameObject prefab) =>
        CreateInstance<CorruptionBall>(prefab, corruptionBallPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(CorruptionBall));

    bool IsValidCorruptionBallPrefab(GameObject prefab) => IsValidPrefab(prefab, nameof(CorruptionBall));

    Queue<BallLightning> GetOrCreateBallLightningPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableBallLightnings, ballLightningPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(BallLightning));

    BallLightning CreateBallLightningInstance(GameObject prefab) =>
        CreateInstance<BallLightning>(prefab, ballLightningPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(BallLightning));

    bool IsValidBallLightningPrefab(GameObject prefab) => IsValidPrefab(prefab, nameof(BallLightning));

    Queue<WaterCannon> GetOrCreateWaterCannonPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableWaterCannons, waterCannonPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(WaterCannon));

    WaterCannon CreateWaterCannonInstance(GameObject prefab) =>
        CreateInstance<WaterCannon>(prefab, waterCannonPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(WaterCannon));

    bool IsValidWaterCannonPrefab(GameObject prefab) => IsValidPrefab(prefab, nameof(WaterCannon));

    Queue<FlameBurst> GetOrCreateFlameBurstPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableFlameBursts, flameBurstPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(FlameBurst));

    FlameBurst CreateFlameBurstInstance(GameObject prefab) =>
        CreateInstance<FlameBurst>(prefab, flameBurstPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(FlameBurst));

    bool IsValidFlameBurstPrefab(GameObject prefab) => IsValidPrefab(prefab, nameof(FlameBurst));

    Queue<Barrel_Roll> GetOrCreateBarrelRollPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableBarrelRolls, barrelRollPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(Barrel_Roll));

    Barrel_Roll CreateBarrelRollInstance(GameObject prefab) =>
        CreateInstance<Barrel_Roll>(prefab, barrelRollPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(Barrel_Roll));

    bool IsValidBarrelRollPrefab(GameObject prefab) => IsValidPrefab(prefab, "Barrel Roll");

    Queue<Barrel_Roll_Explosion> GetOrCreateBarrelRollExplosionPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableBarrelRollExplosions, barrelRollExplosionPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(Barrel_Roll_Explosion), "ExplosionPool");

    Barrel_Roll_Explosion CreateBarrelRollExplosionInstance(GameObject prefab) =>
        CreateInstance<Barrel_Roll_Explosion>(prefab, barrelRollExplosionPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(Barrel_Roll_Explosion));

    bool IsValidBarrelRollExplosionPrefab(GameObject prefab) => IsValidPrefab(prefab, "Barrel Roll explosion");

    Queue<Tornado> GetOrCreateTornadoPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableTornados, tornadoPoolRoots,
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(Tornado));

    Tornado CreateTornadoInstance(GameObject prefab) =>
        CreateInstance<Tornado>(prefab, tornadoPoolRoots[prefab],
            static (item, owner, source) => item.ConfigureRuntimePool(owner, source), nameof(Tornado));

    bool IsValidTornadoPrefab(GameObject prefab) => IsValidPrefab(prefab, nameof(Tornado));

    Queue<GuideBullet> GetOrCreateGuideBulletPool(GameObject prefab, int initialPoolSize) =>
        GetOrCreatePool(prefab, initialPoolSize, availableGuideBullets, guideBulletPoolRoots,
            null, nameof(GuideBullet));

    GuideBullet CreateGuideBulletInstance(GameObject prefab) =>
        CreateInstance<GuideBullet>(prefab, guideBulletPoolRoots[prefab],
            null, nameof(GuideBullet));

    bool IsValidGuideBulletPrefab(GameObject prefab) => IsValidPrefab(prefab, nameof(GuideBullet));

    Queue<T> GetOrCreatePool<T>(
        GameObject prefab,
        int initialPoolSize,
        Dictionary<GameObject, Queue<T>> available,
        Dictionary<GameObject, Transform> roots,
        Action<T, BulletsPolling, GameObject> configure,
        string projectileName,
        string poolSuffix = "RuntimePool") where T : Component
    {
        if (available.TryGetValue(prefab, out Queue<T> existingPool))
        {
            return existingPool;
        }

        Queue<T> pool = new();
        available.Add(prefab, pool);
        Transform root = CreatePoolRoot(prefab, poolSuffix);
        roots.Add(prefab, root);

        for (int index = 0; index < Mathf.Max(0, initialPoolSize); index++)
        {
            T projectile = CreateInstance(prefab, root, configure, projectileName);
            if (projectile == null)
            {
                break;
            }

            pool.Enqueue(projectile);
        }

        return pool;
    }

    T CreateInstance<T>(
        GameObject prefab,
        Transform root,
        Action<T, BulletsPolling, GameObject> configure,
        string projectileName) where T : Component
    {
        GameObject instance = Instantiate(prefab, root);
        T projectile = instance.GetComponent<T>();
        if (projectile == null)
        {
            Debug.LogError($"[BulletsPolling] Prefab {prefab.name} is missing a {projectileName} component.");
            Destroy(instance);
            return null;
        }

        configure?.Invoke(projectile, this, prefab);
        instance.SetActive(false);
        return projectile;
    }

    static bool IsValidPrefab(GameObject prefab, string projectileName)
    {
        if (prefab != null)
        {
            return true;
        }

        Debug.LogError($"[BulletsPolling] {projectileName} prefab is missing.");
        return false;
    }

    Transform CreatePoolRoot(GameObject prefab, string suffix)
    {
        GameObject rootObject = new($"{prefab.name}_{suffix}");
        rootObject.transform.SetParent(transform, false);
        return rootObject.transform;
    }
}
