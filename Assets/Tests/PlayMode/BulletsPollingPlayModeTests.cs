#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class BulletsPollingPlayModeTests
{
    readonly List<GameObject> created = new();

    [SetUp]
    public void RequirePlayMode()
    {
        if (!Application.isPlaying)
            Assert.Ignore("Projectile pooling requires Play Mode lifecycle callbacks.");
    }

    [TearDown]
    public void TearDown()
    {
        for (int index = created.Count - 1; index >= 0; index--)
            if (created[index] != null) Object.DestroyImmediate(created[index]);
        created.Clear();
    }

    [Test]
    public void GuideAndExplosionPoolsKeepTheirRootsAndReuseReleasedInstances()
    {
        BulletsPolling pool = Create("Pool").AddComponent<BulletsPolling>();
        GameObject guidePrefab = Create("Guide Prefab");
        guidePrefab.AddComponent<GuideBullet>();
        GuideBulletSpawnContext guideContext = new(
            guidePrefab, Vector3.zero, Vector2.up, Vector3.one);

        GuideBullet guide = pool.SpawnGuideBullet(1, guideContext);
        Assert.That(guide, Is.Not.Null);
        Assert.That(pool.transform.Find("Guide Prefab_RuntimePool").childCount, Is.EqualTo(1));
        pool.ReleaseGuideBullet(guide, guidePrefab);
        Assert.That(guide.gameObject.activeSelf, Is.False);
        Assert.That(pool.SpawnGuideBullet(0, guideContext), Is.SameAs(guide));

        GameObject explosionPrefab = Create("Explosion Prefab");
        explosionPrefab.AddComponent<FireBall_Explosion>();
        FireBallExplosionSpawnContext explosionContext = new(
            explosionPrefab, default, Vector3.zero, 1f, 100f, 0, null, default, 0f);

        FireBall_Explosion explosion = pool.SpawnFireBallExplosion(1, explosionContext);
        Assert.That(explosion, Is.Not.Null);
        Assert.That(pool.transform.Find("Explosion Prefab_ExplosionPool").childCount, Is.EqualTo(1));
        pool.ReleaseFireBallExplosion(explosion, explosionPrefab);
        Assert.That(explosion.gameObject.activeSelf, Is.False);
        Assert.That(pool.SpawnFireBallExplosion(0, explosionContext), Is.SameAs(explosion));
    }

    GameObject Create(string name)
    {
        GameObject result = new(name);
        created.Add(result);
        return result;
    }
}
#endif
