#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class BossColliderOverrideTests
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> created = new();
    static readonly Vector2 OriginalSize = new(0.8f, 1.3f);
    static readonly Vector2 OriginalOffset = new(0.1f, -0.2f);
    static readonly Vector2 BossSize = new(0.55f, 0.9f);
    static readonly Vector2 BossOffset = new(-0.15f, 0.35f);

    [TearDown]
    public void TearDown()
    {
        for (int index = created.Count - 1; index >= 0; index--)
            if (created[index] != null)
                Object.DestroyImmediate(created[index]);
        created.Clear();
        Time.timeScale = 1f;
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ActualSeasonBossSpawnAppliesOnlyEnabledOverrideAndPreservesArtworkScale(bool enabled)
    {
        MonsterManager manager = CreateBossManager(false, false,
            out MonsterSpawner spawner, out BossRunSession session, out CapsuleCollider2D prefabCollider);
        Set(session.Content, "overrideCollider", enabled);

        Invoke(manager, "SpawnFixedScoreBossIfNeeded");
        GameObject boss = spawner.transform.GetChild(0).gameObject;
        CapsuleCollider2D collider = boss.GetComponent<CapsuleCollider2D>();

        Assert.That(boss.GetComponent<Monster_Health>().IsFixedBoss, Is.True);
        Assert.That(collider.size, Is.EqualTo(enabled ? BossSize : OriginalSize));
        Assert.That(collider.offset, Is.EqualTo(enabled ? BossOffset : OriginalOffset));
        Assert.That(boss.transform.localScale, Is.EqualTo(Vector3.Scale(
            session.Content.BossData.MonsterScale, Vector3.one * session.Content.BossScaleMultiplier)));
        Assert.That(boss.transform.Find("Graphics").localScale, Is.EqualTo(new Vector3(0.7f, 0.8f, 1f)));
        Assert.That(prefabCollider.size, Is.EqualTo(OriginalSize), "The shared prefab must stay unchanged.");
        Assert.That(prefabCollider.offset, Is.EqualTo(OriginalOffset));
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void SamePooledBossBecomesNormalMonsterWithOriginalCollider(bool hasRuntime, bool activeHierarchy)
    {
        MonsterManager manager = CreateBossManager(hasRuntime, activeHierarchy,
            out MonsterSpawner spawner, out BossRunSession session, out _);
        Invoke(manager, "SpawnFixedScoreBossIfNeeded");
        GameObject boss = spawner.transform.GetChild(0).gameObject;
        CapsuleCollider2D collider = boss.GetComponent<CapsuleCollider2D>();
        Assert.That(collider.size, Is.EqualTo(BossSize));
        Assert.That(collider.offset, Is.EqualTo(BossOffset));

        // EditMode does not dispatch ordinary MonoBehaviour lifecycle callbacks automatically.
        // Exercise the runtime callback explicitly, and also cover pool reuse without that callback.
        boss.SetActive(false);
        if (activeHierarchy)
        {
            Invoke(boss.GetComponent<MonsterColliderOverride>(), "OnDisable");
            Assert.That(collider.size, Is.EqualTo(OriginalSize), "Returning a live boss to the pool restores its shape immediately.");
            Assert.That(collider.offset, Is.EqualTo(OriginalOffset));
        }
        Invoke(session, "SetPhase", BossRunPhase.Finished);
        MonsterData normalData = CreateData(new Vector3(0.6f, 0.75f, 1f));
        GameObject normalMonster = manager.SpawnMonster(normalData, null);

        Assert.That(normalMonster, Is.SameAs(boss), "The test must exercise actual pooled-object reuse.");
        Assert.That(spawner.transform.childCount, Is.EqualTo(1));
        Assert.That(collider.size, Is.EqualTo(OriginalSize));
        Assert.That(collider.offset, Is.EqualTo(OriginalOffset));
        Assert.That(normalMonster.transform.localScale, Is.EqualTo(normalData.MonsterScale));
        Assert.That(normalMonster.GetComponent<Monster_Health>().IsFixedBoss, Is.False);
    }

    [Test]
    public void ChildCapsuleOffsetChangesActualHitRegionAndRepeatedOverridesRestoreOriginalShape()
    {
        GameObject root = CreateRoot("Child Collider Monster");
        root.transform.SetPositionAndRotation(new Vector3(5f, 7f, 0f), Quaternion.identity);
        root.transform.localScale = new Vector3(2f, 3f, 1f);
        GameObject child = new("Collider Child");
        child.transform.SetParent(root.transform, false);
        CapsuleCollider2D collider = child.AddComponent<CapsuleCollider2D>();
        collider.size = OriginalSize;
        collider.offset = Vector2.zero;
        collider.isTrigger = true;
        root.SetActive(true);
        Vector3 originalRootScale = root.transform.localScale;
        Vector2 firstOffset = new(4f, 0f);
        Vector2 secondOffset = new(-4f, 0f);
        Vector2 firstWorldCenter = child.transform.TransformPoint(firstOffset);
        Vector2 secondWorldCenter = child.transform.TransformPoint(secondOffset);

        Assert.That(MonsterColliderOverride.TryApply(root, new Vector2(0.5f, 1f), firstOffset), Is.True);
        Physics2D.SyncTransforms();
        Assert.That(collider.OverlapPoint(firstWorldCenter), Is.True);
        Assert.That(collider.OverlapPoint(root.transform.position), Is.False, "Offset must move the physics hit region.");

        Assert.That(MonsterColliderOverride.TryApply(root, new Vector2(0.6f, 1.2f), secondOffset), Is.True);
        Physics2D.SyncTransforms();
        Assert.That(collider.OverlapPoint(firstWorldCenter), Is.False);
        Assert.That(collider.OverlapPoint(secondWorldCenter), Is.True);
        Assert.That(root.GetComponents<MonsterColliderOverride>(), Has.Length.EqualTo(1));

        root.GetComponent<MonsterColliderOverride>().RestoreDefaults();
        Physics2D.SyncTransforms();
        Assert.That(collider.size, Is.EqualTo(OriginalSize));
        Assert.That(collider.offset, Is.EqualTo(Vector2.zero));
        Assert.That(collider.OverlapPoint(root.transform.position), Is.True);
        Assert.That(collider.OverlapPoint(secondWorldCenter), Is.False);
        Assert.That(root.transform.localScale, Is.EqualTo(originalRootScale));
    }

    [Test]
    public void RootCapsuleTakesPriorityWithoutChangingOtherColliders()
    {
        GameObject root = CreateRoot("Multiple Colliders");
        CapsuleCollider2D main = root.AddComponent<CapsuleCollider2D>();
        main.size = OriginalSize;
        main.offset = OriginalOffset;
        BoxCollider2D box = root.AddComponent<BoxCollider2D>();
        box.size = new Vector2(3f, 5f);
        GameObject child = new("Child Collider");
        child.transform.SetParent(root.transform, false);
        CapsuleCollider2D secondary = child.AddComponent<CapsuleCollider2D>();
        secondary.size = new Vector2(2f, 3f);
        secondary.offset = new Vector2(1f, 2f);

        Assert.That(MonsterColliderOverride.TryApply(root, BossSize, BossOffset), Is.True);

        Assert.That(main.size, Is.EqualTo(BossSize));
        Assert.That(main.offset, Is.EqualTo(BossOffset));
        Assert.That(secondary.size, Is.EqualTo(new Vector2(2f, 3f)));
        Assert.That(secondary.offset, Is.EqualTo(new Vector2(1f, 2f)));
        Assert.That(box.size, Is.EqualTo(new Vector2(3f, 5f)));
    }

    [Test]
    public void MissingCapsuleLeavesOtherMonsterCollidersUntouched()
    {
        GameObject root = CreateRoot("No Capsule");
        BoxCollider2D box = root.AddComponent<BoxCollider2D>();
        box.size = new Vector2(3f, 5f);

        Assert.That(MonsterColliderOverride.TryApply(root, BossSize, BossOffset), Is.False);

        Assert.That(box.size, Is.EqualTo(new Vector2(3f, 5f)));
        Assert.That(root.GetComponent<MonsterColliderOverride>(), Is.Null);
    }

    [Test]
    public void ContentDefaultsKeepOverrideOptionalAndSanitizeInvalidInspectorValues()
    {
        BossContentConfig content = Track(ScriptableObject.CreateInstance<BossContentConfig>());
        Assert.That(content.OverrideCollider, Is.False);
        Assert.That(content.ColliderSize, Is.EqualTo(new Vector2(1f, 1.1f)));
        Assert.That(content.ColliderOffset, Is.EqualTo(Vector2.zero));

        Set(content, "colliderSize", new Vector2(-1f, float.NaN));
        Set(content, "colliderOffset", new Vector2(float.PositiveInfinity, float.NaN));
        AssertFinitePositive(content.ColliderSize.x);
        AssertFinitePositive(content.ColliderSize.y);
        Assert.That(float.IsNaN(content.ColliderOffset.x) || float.IsInfinity(content.ColliderOffset.x), Is.False);
        Assert.That(float.IsNaN(content.ColliderOffset.y) || float.IsInfinity(content.ColliderOffset.y), Is.False);
    }

    MonsterManager CreateBossManager(bool hasRuntime, bool activeHierarchy,
        out MonsterSpawner spawner, out BossRunSession session, out CapsuleCollider2D prefabCollider)
    {
        MonsterManager manager = CreateComponent<MonsterManager>();
        spawner = CreateComponent<MonsterSpawner>();
        Monster_Health template = CreateComponent<Monster_Health>();
        prefabCollider = template.gameObject.AddComponent<CapsuleCollider2D>();
        prefabCollider.size = OriginalSize;
        prefabCollider.offset = OriginalOffset;
        prefabCollider.isTrigger = true;
        GameObject graphics = new("Graphics");
        graphics.transform.SetParent(template.transform, false);
        graphics.transform.localScale = new Vector3(0.7f, 0.8f, 1f);
        if (hasRuntime)
            template.gameObject.AddComponent<MonsterRuntime>();
        Set(spawner, "monsterPrefab", template.gameObject);
        spawner.gameObject.SetActive(activeHierarchy);
        Set(manager, "monsterSpawner", spawner);

        StageSpawnProfile profile = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(profile, "playMode", StagePlayMode.TimedSurvival);
        Set(profile, "targetDurationSeconds", 180f);
        Set(profile, "endImmediatelyAtDuration", true);
        Set(profile, "recordStageClearProgress", false);
        Set(profile, "localOnlyResult", true);
        BossContentConfig content = Track(ScriptableObject.CreateInstance<BossContentConfig>());
        Set(content, "combatProfile", profile);
        Set(content, "bossData", CreateData(new Vector3(0.5f, 0.6f, 1f)));
        Set(content, "bossScaleMultiplier", 2.5f);
        Set(content, "overrideCollider", true);
        Set(content, "colliderSize", BossSize);
        Set(content, "colliderOffset", BossOffset);
        session = CreateComponent<BossRunSession>();
        Set(session, "content", content);
        Invoke(session, "SetPhase", BossRunPhase.Running);
        Set(manager, "bossRunSession", session);
        manager.ApplyStageSpawnProfile(profile);
        return manager;
    }

    MonsterData CreateData(Vector3 scale)
    {
        MonsterData data = Track(ScriptableObject.CreateInstance<MonsterData>());
        Set(data, "monsterScale", scale);
        Set(data, "baseHealth", 100f);
        return data;
    }

    GameObject CreateRoot(string name)
    {
        GameObject root = Track(new GameObject(name));
        root.SetActive(false);
        return root;
    }

    T CreateComponent<T>() where T : Component => CreateRoot(typeof(T).Name).AddComponent<T>();

    T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    static void AssertFinitePositive(float value)
    {
        Assert.That(float.IsNaN(value) || float.IsInfinity(value), Is.False);
        Assert.That(value, Is.GreaterThanOrEqualTo(0.01f));
    }

    static object Invoke(object target, string name, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(name, PrivateInstance);
        Assert.That(method, Is.Not.Null, name);
        return method.Invoke(target, arguments);
    }

    static void Set(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, PrivateInstance);
        Assert.That(field, Is.Not.Null, name);
        field.SetValue(target, value);
    }
}
#endif
