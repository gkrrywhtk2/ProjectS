#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class MonsterSpawnOptimizationPlayModeTests
{
    // This test assembly cannot reference Assembly-CSharp directly.
    static Type GameType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static T Read<T>(object target, string name) => (T)target.GetType().GetProperty(name).GetValue(target);
    static object Call(object target, string name, params object[] args) =>
        target.GetType().GetMethod(name).Invoke(target, args);

    GameObject host;
    Component spawner;
    ScriptableObject normal;
    ScriptableObject armored;
    float previousTimeScale;

    [SetUp]
    public void SetUp()
    {
        previousTimeScale = Time.timeScale;
        Assert.That(Application.isPlaying, Is.True);
        host = new GameObject("Monster reuse fixture");
        spawner = host.AddComponent(GameType("MonsterSpawner"));
        using (var settings = new SerializedObject(spawner))
        {
            settings.FindProperty("monsterPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Monster/Monster.prefab");
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        normal = Object.Instantiate(AssetDatabase.LoadAssetAtPath<ScriptableObject>(
            "Assets/Scripts/Monster/SO/MonsterData_0.asset"));
        armored = Object.Instantiate(normal);
        using (var settings = new SerializedObject(armored))
        {
            settings.FindProperty("monsterScale").vector3Value = Vector3.one * 2f;
            var traits = settings.FindProperty("traits");
            traits.arraySize = 1;
            traits.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/Scripts/Monster/Traits/SOs/AttackBlockCountMonsterTrait.asset");
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    [TearDown]
    public void TearDown()
    {
        Time.timeScale = previousTimeScale;
        if (host != null) Object.DestroyImmediate(host);
        if (normal != null) Object.DestroyImmediate(normal);
        if (armored != null) Object.DestroyImmediate(armored);
    }

    GameObject Spawn(ScriptableObject model, float health = 30f, int splitDepth = 0)
    {
        var type = GameType("MonsterSpawnRuntimeStats");
        var stats = Activator.CreateInstance(type, model, health, splitDepth, null);
        return (GameObject)spawner.GetType()
            .GetMethod("Spawn", new[] { type, typeof(Vector3), typeof(Quaternion) })
            .Invoke(spawner, new[] { stats, Vector3.zero, Quaternion.identity });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ReuseFindsInactiveChildrenAddedAfterFirstSpawn(bool hasRuntime)
    {
        var monster = Spawn(normal);
        monster.SetActive(false);
        if (!hasRuntime)
            Object.DestroyImmediate(monster.GetComponent(GameType("MonsterRuntime")));
        var branch = new GameObject("Inactive branch");
        branch.transform.SetParent(monster.transform, false);
        branch.SetActive(false);
        var leaf = new GameObject("Late trait");
        leaf.transform.SetParent(branch.transform, false);
        var block = leaf.AddComponent(GameType("AttackBlockCountMonsterTraitRuntime"));
        Call(block, "Initialize", 3);
        monster.layer = LayerMask.NameToLayer("Default");

        Assert.That(Spawn(normal), Is.SameAs(monster));
        int layer = LayerMask.NameToLayer("Monster");
        Assert.That(monster.layer, Is.EqualTo(layer));
        Assert.That(branch.layer, Is.EqualTo(layer));
        Assert.That(leaf.layer, Is.EqualTo(layer));
        Assert.That(branch.activeSelf, Is.False);
        Assert.That(Read<int>(block, "RemainingBlockCount"), Is.Zero);
    }

    [Test]
    public void SwitchingTypesResetsStatsAndReappliesTraitsOnlyWhenPresent()
    {
        var monster = Spawn(armored, 80f, 2);
        var health = monster.GetComponent(GameType("Monster_Health"));
        var movement = monster.GetComponent(GameType("MonsterMovement"));
        var block = monster.GetComponent(GameType("AttackBlockCountMonsterTraitRuntime"));
        int initialBlocks = Read<int>(block, "RemainingBlockCount");
        Assert.That(initialBlocks, Is.Positive);
        Assert.That(Call(block, "TryConsumeBlock"), Is.True);
        Call(health, "SetFixedBoss", true);
        Call(movement, "SetAttackTargetInRange", true);
        monster.SetActive(false);

        Assert.That(Spawn(normal), Is.SameAs(monster));
        Assert.That(Read<ScriptableObject>(health, "MonsterData"), Is.SameAs(normal));
        Assert.That(Read<float>(health, "CurrentHealth"), Is.EqualTo(30f));
        Assert.That(Read<float>(health, "MaxHealth"), Is.EqualTo(30f));
        Assert.That(Read<int>(health, "SplitDepth"), Is.Zero);
        Assert.That(Read<bool>(health, "IsFixedBoss"), Is.False);
        Assert.That(Read<bool>(movement, "HasAttackTargetInRange"), Is.False);
        Assert.That(monster.transform.localScale, Is.EqualTo(Read<Vector3>(normal, "MonsterScale")));
        Assert.That(Read<int>(block, "RemainingBlockCount"), Is.Zero);
        Assert.That(Call(block, "ConsumeBlockedIncomingDamage"), Is.False);
        monster.SetActive(false);

        Assert.That(Spawn(armored, 80f, 2), Is.SameAs(monster));
        Assert.That(Read<float>(health, "CurrentHealth"), Is.EqualTo(80f));
        Assert.That(Read<int>(health, "SplitDepth"), Is.EqualTo(2));
        Assert.That(monster.transform.localScale, Is.EqualTo(Vector3.one * 2f));
        Assert.That(monster.GetComponents(block.GetType()), Has.Length.EqualTo(1));
        Assert.That(Read<int>(block, "RemainingBlockCount"), Is.EqualTo(initialBlocks));
    }

    [Test]
    public void StatusRulesAreIndependentPerMonsterAndReplacedOnReuse()
    {
        var type = Enum.Parse(GameType("MonsterStatusEffectType"), "Burn");
        using (var settings = new SerializedObject(armored))
        {
            var rules = settings.FindProperty("statusEffectRules");
            for (int i = 0; i < rules.arraySize; i++)
            {
                var rule = rules.GetArrayElementAtIndex(i);
                if (rule.FindPropertyRelative("type").intValue == (int)type)
                    rule.FindPropertyRelative("canReceive").boolValue = false;
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
        var request = GameType("MonsterStatusEffectRequest").GetMethod("Timed")
            .Invoke(null, new object[] { type, 3f, true, 0f });
        bool AcceptsBurn(GameObject target) => (bool)Call(
            target.GetComponent(GameType("MonsterStatusEffectProfile")), "TryResolveRequest", request, null);

        var shielded = Spawn(armored);
        var other = Spawn(normal);
        Assert.That(AcceptsBurn(shielded), Is.False);
        Assert.That(AcceptsBurn(other), Is.True);
        shielded.SetActive(false);
        Assert.That(Spawn(normal), Is.SameAs(shielded));
        Assert.That(AcceptsBurn(shielded), Is.True);
        shielded.SetActive(false);
        Assert.That(Spawn(armored), Is.SameAs(shielded));
        Assert.That(AcceptsBurn(shielded), Is.False);
        Assert.That(AcceptsBurn(other), Is.True);
    }

    [UnityTest]
    public IEnumerator ReusedMonsterWaitsForViewportEntryThenBecomesDamageable()
    {
        Time.timeScale = 1f;
        var monster = Spawn(normal);
        monster.SetActive(false);
        var camera = new GameObject("Viewport").AddComponent<Camera>();
        camera.transform.SetParent(host.transform, false);
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        var health = monster.GetComponent(GameType("Monster_Health"));
        var gate = monster.GetComponent(GameType("MonsterDamageVisibilityGate"));
        using (var settings = new SerializedObject(gate))
        {
            settings.FindProperty("targetCamera").objectReferenceValue = camera;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        for (int i = 0; i < 2; i++)
        {
            camera.transform.position = new Vector3(0f, -100f, -10f);
            Assert.That(Spawn(normal), Is.SameAs(monster));
            Assert.That(Read<bool>(health, "CanTakeDamage"), Is.False);
            camera.transform.position = new Vector3(0f, 0f, -10f);
            float deadline = Time.realtimeSinceStartup + 2f;
            while (!Read<bool>(health, "CanTakeDamage") && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(Read<bool>(health, "CanTakeDamage"), Is.True);
            monster.SetActive(false);
        }
    }

    [UnityTest]
    public IEnumerator InactiveParentRearmsGateAndPendingEntryWaitsForResume()
    {
        var monster = Spawn(normal);
        var health = monster.GetComponent(GameType("Monster_Health"));
        var gate = (Behaviour)monster.GetComponent(GameType("MonsterDamageVisibilityGate"));
        monster.SetActive(false);
        gate.enabled = false; // A visible monster disarms the gate after entry.
        Call(health, "SetDamageable", true);

        var camera = new GameObject("Viewport").AddComponent<Camera>();
        camera.transform.SetParent(host.transform, false);
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.transform.position = new Vector3(0f, -100f, -10f);
        using (var settings = new SerializedObject(gate))
        {
            settings.FindProperty("targetCamera").objectReferenceValue = camera;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        host.SetActive(false);
        Assert.That(Spawn(normal), Is.SameAs(monster));
        Assert.That(monster.activeInHierarchy, Is.False);
        Time.timeScale = 0f;
        host.SetActive(true);
        Assert.That(Read<bool>(health, "CanTakeDamage"), Is.False);
        camera.transform.position = new Vector3(0f, 0f, -10f);
        for (int frame = 0; frame < 3; frame++)
            yield return null;
        Assert.That(Read<bool>(health, "CanTakeDamage"), Is.False);

        Time.timeScale = 1f;
        float deadline = Time.realtimeSinceStartup + 2f;
        while (!Read<bool>(health, "CanTakeDamage") && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.That(Read<bool>(health, "CanTakeDamage"), Is.True);
    }

    [Test]
    public void ReusingRenamedBossRestoresPrefabNameEvenWithSameModel()
    {
        var monster = Spawn(normal);
        var health = monster.GetComponent(GameType("Monster_Health"));
        Call(health, "SetFixedBoss", true);
        monster.name = "Season Boss";
        monster.SetActive(false);

        Assert.That(Spawn(normal), Is.SameAs(monster));
        Assert.That(Read<bool>(health, "IsFixedBoss"), Is.False);
        Assert.That(monster.name, Is.EqualTo(AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefabs/Monster/Monster.prefab").name));
    }

    [Test]
    public void ReusedSorterTracksReplacementRendererWithUnchangedChildCount()
    {
        var monster = Spawn(normal);
        var body = monster.GetComponent<SpriteRenderer>();
        monster.SetActive(false);
        var detail = new GameObject("Armor");
        detail.transform.SetParent(monster.transform, false);
        var original = detail.AddComponent<SpriteRenderer>();
        original.sortingOrder = body.sortingOrder + 3;
        Assert.That(Spawn(normal), Is.SameAs(monster));

        var other = Spawn(normal);
        other.transform.position = Vector3.up * 3f;
        monster.SetActive(false);
        Object.DestroyImmediate(original);
        var replacement = detail.AddComponent<SpriteRenderer>();
        replacement.sortingOrder = body.sortingOrder + 3;
        Assert.That(Spawn(normal), Is.SameAs(monster));
        GameType("MonsterSortingOrderManager").GetMethod("ApplyNow").Invoke(null, null);
        Assert.That(body.sortingOrder, Is.GreaterThan(other.GetComponent<SpriteRenderer>().sortingOrder));
        Assert.That(replacement.sortingOrder, Is.EqualTo(body.sortingOrder + 3));
    }

    [Test]
    public void ReturningBurningMonsterClearsParticlesAndStatusBeforeReuse()
    {
        var monster = Spawn(normal);
        var controller = monster.GetComponent(GameType("MonsterStatusEffectController"));
        var burn = Enum.Parse(GameType("MonsterStatusEffectType"), "Burn");
        GameObject fire = null;
        using (var settings = new SerializedObject(controller))
        {
            var entries = settings.FindProperty("visualBindings");
            for (int i = 0; i < entries.arraySize; i++)
            {
                var binding = entries.GetArrayElementAtIndex(i);
                if (binding.FindPropertyRelative("type").intValue == (int)burn)
                    fire = (GameObject)binding.FindPropertyRelative("effectObject").objectReferenceValue;
            }
        }

        Assert.That(fire, Is.Not.Null);
        var detail = new GameObject("Dynamic particles");
        detail.transform.SetParent(fire.transform, false);
        var particles = detail.AddComponent<ParticleSystem>();
        Call(controller, "ApplyBurn", 5, 2f, 0.5f);
        Assert.That(Call(controller, "HasStatus", burn), Is.True);
        Assert.That(fire.activeInHierarchy, Is.True);
        particles.Emit(3);
        Assert.That(particles.particleCount, Is.Positive);

        monster.SetActive(false);
        Assert.That(Spawn(normal), Is.SameAs(monster));
        Assert.That(Call(controller, "HasStatus", burn), Is.False);
        Assert.That(fire.activeSelf, Is.False);
        Assert.That(particles.particleCount, Is.Zero);
    }

    [UnityTest]
    public IEnumerator ReusedMonsterCrossesStationaryCameraTopEdge()
    {
        Time.timeScale = 1f;
        var monster = Spawn(normal);
        monster.SetActive(false);
        var camera = new GameObject("Stationary viewport").AddComponent<Camera>();
        camera.transform.SetParent(host.transform, false);
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.transform.position = new Vector3(0f, -12f, -10f);
        var health = monster.GetComponent(GameType("Monster_Health"));
        var gate = (Behaviour)monster.GetComponent(GameType("MonsterDamageVisibilityGate"));
        using (var settings = new SerializedObject(gate))
        {
            settings.FindProperty("targetCamera").objectReferenceValue = camera;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        Assert.That(Spawn(normal), Is.SameAs(monster));
        Assert.That(Read<bool>(health, "CanTakeDamage"), Is.False);
        Assert.That(gate.enabled, Is.True);
        monster.transform.position = Vector3.down * 10f;
        Physics2D.SyncTransforms();
        float deadline = Time.realtimeSinceStartup + 2f;
        while (gate.enabled && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.That(Read<bool>(health, "CanTakeDamage"), Is.True);
        Assert.That(gate.enabled, Is.False);
    }
}
#endif
