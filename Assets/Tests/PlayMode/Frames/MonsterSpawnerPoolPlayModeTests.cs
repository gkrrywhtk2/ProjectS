#if UNITY_EDITOR
using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class MonsterSpawnerPoolPlayModeTests
{
    // This test assembly cannot reference Assembly-CSharp directly.
    static Type GameType(string name) => Type.GetType(name + ", Assembly-CSharp", true);

    GameObject host;
    Transform root;
    GameObject prefab;
    Component spawner;
    ScriptableObject data;

    [SetUp]
    public void SetUp()
    {
        Assert.That(Application.isPlaying, Is.True);
        prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Monster/Monster.prefab");
        data = Object.Instantiate(AssetDatabase.LoadAssetAtPath<ScriptableObject>(
            "Assets/Scripts/Monster/SO/MonsterData_0.asset"));
        using (var settings = new SerializedObject(data))
        {
            settings.FindProperty("baseHealth").floatValue = 10f;
            settings.FindProperty("expReward").floatValue = 0f;
            settings.FindProperty("deadEffectPrefab").objectReferenceValue = null;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        host = new GameObject("Monster pool fixture");
        root = new GameObject("Monsters").transform;
        root.SetParent(host.transform, false);
        spawner = host.AddComponent(GameType("MonsterSpawner"));
        using (var settings = new SerializedObject(spawner))
        {
            settings.FindProperty("monsterPrefab").objectReferenceValue = prefab;
            settings.FindProperty("monsterRoot").objectReferenceValue = root;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    [TearDown]
    public void TearDown()
    {
        if (host != null) Object.DestroyImmediate(host);
        if (data != null) Object.DestroyImmediate(data);
    }

    GameObject Spawn() => (GameObject)spawner.GetType()
        .GetMethod("Spawn", new[] { data.GetType(), typeof(Vector3) })
        .Invoke(spawner, new object[] { data, Vector3.zero });

    int Alive => (int)spawner.GetType().GetMethod("CountAliveSpawnedMonsters").Invoke(spawner, null);
    float TotalHealth => (float)spawner.GetType().GetMethod("SumAliveSpawnedMonsterHealth").Invoke(spawner, null);
    void DespawnAll() => spawner.GetType().GetMethod("DespawnAllSpawnedMonsters").Invoke(spawner, null);

    [Test]
    public void ReusesInReturnOrderAndDoesNotDuplicateBulkReturns()
    {
        var first = Spawn();
        var second = Spawn();
        var third = Spawn();
        third.SetActive(false);
        first.SetActive(false);
        Assert.That(Alive, Is.EqualTo(1));
        Assert.That(Spawn(), Is.SameAs(third));
        Assert.That(Spawn(), Is.SameAs(first));
        Assert.That(Alive, Is.EqualTo(3));

        DespawnAll();
        DespawnAll();
        Assert.That(Alive, Is.Zero);
        CollectionAssert.AreEquivalent(new[] { first, second, third }, new[] { Spawn(), Spawn(), Spawn() });
        Assert.That(Alive, Is.EqualTo(3));
        Assert.That(root.childCount, Is.EqualTo(3));
    }

    [Test]
    public void FirstSpawnAdoptsPreplacedInactiveMonsterAndIgnoresNonMonster()
    {
        var other = new GameObject("Non-monster");
        other.transform.SetParent(root, false);
        other.SetActive(false);
        var existing = Object.Instantiate(prefab, root);
        existing.SetActive(false);
        Assert.That(Spawn(), Is.SameAs(existing));
        existing.SetActive(false);
        Assert.That(Spawn(), Is.SameAs(existing));
        Assert.That(other.activeSelf, Is.False);
        Assert.That(root.childCount, Is.EqualTo(2));
    }

    [Test]
    public void ParentDisableDoesNotReturnActiveChildren()
    {
        var first = Spawn();
        var second = Spawn();
        root.gameObject.SetActive(false);
        Assert.That(Alive, Is.Zero);
        root.gameObject.SetActive(true);
        Assert.That(Alive, Is.EqualTo(2));
        second.SetActive(false);
        first.SetActive(false);
        Assert.That(Spawn(), Is.SameAs(second));
        Assert.That(Spawn(), Is.SameAs(first));
    }

    [Test]
    public void RecoversReturnWhileParentIsDisabled()
    {
        var first = Spawn();
        var second = Spawn();
        root.gameObject.SetActive(false);
        first.SetActive(false);
        root.gameObject.SetActive(true);
        Assert.That(Spawn(), Is.SameAs(first));
        Assert.That(second.activeSelf, Is.True);
        Assert.That(root.childCount, Is.EqualTo(2));
    }

    [Test]
    public void RecoversMonsterRentedAndReturnedUnderInactiveParent()
    {
        var monster = Spawn();
        monster.SetActive(false);
        root.gameObject.SetActive(false);
        Assert.That(Spawn(), Is.SameAs(monster));
        monster.SetActive(false);
        root.gameObject.SetActive(true);
        Assert.That(Spawn(), Is.SameAs(monster));
        Assert.That(root.childCount, Is.EqualTo(1));
    }

    [Test]
    public void ExternalActivationAndReturnInvalidateEarlierQueueSlot()
    {
        var first = Spawn();
        var second = Spawn();
        first.SetActive(false);
        first.SetActive(true);
        second.SetActive(false);
        first.SetActive(false);
        Assert.That(Spawn(), Is.SameAs(second));
        Assert.That(Spawn(), Is.SameAs(first));
        Assert.That(Alive, Is.EqualTo(2));
    }

    [Test]
    public void SkipsDestroyedMovedAndExternallyActivatedEntries()
    {
        var destroyed = Spawn();
        var moved = Spawn();
        var active = Spawn();
        var available = Spawn();
        destroyed.SetActive(false);
        Object.DestroyImmediate(destroyed);
        moved.SetActive(false);
        moved.transform.SetParent(host.transform, false);
        active.SetActive(false);
        active.SetActive(true);
        available.SetActive(false);
        Assert.That(Spawn(), Is.SameAs(available));
        Assert.That(Alive, Is.EqualTo(2));
        active.SetActive(false);
        Assert.That(Spawn(), Is.SameAs(active));
        Assert.That(moved.activeSelf, Is.False);
        Assert.That(root.childCount, Is.EqualTo(2));
    }

    [Test]
    public void LethalDamageReturnsMonsterAndRespawnRestoresHealth()
    {
        var monster = Spawn();
        var health = monster.GetComponent(GameType("Monster_Health"));
        float fullHealth = TotalHealth;
        Assert.That(fullHealth, Is.Positive);
        // The prefab's viewport gate normally enables damage after the monster enters view.
        health.GetType().GetMethod("SetDamageable").Invoke(health, new object[] { true });
        var hit = Activator.CreateInstance(GameType("DamageContext"),
            0, null, 1f, fullHealth, Mathf.CeilToInt(fullHealth), false, false, 0f, 1f, true);
        health.GetType().GetMethod("TakeDamage").Invoke(health, new[] { hit });
        Assert.That(monster.activeSelf, Is.False);
        Assert.That(Alive, Is.Zero);
        Assert.That(TotalHealth, Is.Zero);
        Assert.That(Spawn(), Is.SameAs(monster));
        Assert.That(Alive, Is.EqualTo(1));
        Assert.That(TotalHealth, Is.EqualTo(fullHealth));
    }
}
#endif
