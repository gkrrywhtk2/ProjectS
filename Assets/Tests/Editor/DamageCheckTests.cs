#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class DamageCheckTests
{
    readonly List<Object> created = new();
    readonly List<SkillManager.RuntimeSkillSlot> slots = new();
    SkillManager skills;
    SkillDamageRuntimeCache cache;
    object previousCache;

    [SetUp]
    public void SetUp()
    {
        previousCache = CacheInstance.GetValue(null);
        cache = Create<SkillDamageRuntimeCache>();
        CacheInstance.SetValue(null, cache);
        skills = Create<SkillManager>();
        Set(skills, "runtimeSkillSlots", slots);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        created.Clear();
        slots.Clear();
        CacheInstance.SetValue(null, previousCache);
    }

    [Test]
    public void ResultRetainsPauseDamageRowsAfterServerOwnershipProjection()
    {
        AddSkill(1, "Starting skill");
        AddSkill(2, "Acquired skill");
        AddSkill(3, "Selected before last hit");
        AddSkill(4, "Unused skill", active: false);
        RecordDamage(1, 100);
        RecordDamage(2, 300);
        SkillDamageRuntimeCache.RecordSkillChoice(2);
        SkillDamageRuntimeCache.RecordSkillChoice(2);
        SkillDamageRuntimeCache.RecordSkillChoice(3);
        DamageCheck pause = CreateGraph();
        pause.Refresh();

        // Settlement applies account ownership and clears the battle's active slots.
        // The hero's starting skill can be usable in battle without account ownership.
        skills.ApplyUserProgressOwnership(new UserSkillCollectionData
        {
            skills = new List<SkillProgressData>
            {
                new() { skillId = 2, isOwned = true },
                new() { skillId = 3, isOwned = true },
                new() { skillId = 4, isOwned = true }
            }
        });
        Assert.That(skills.GetActiveSkillCount(), Is.Zero);
        Assert.That(skills.IsSkillUnlocked(1), Is.False);

        DamageCheck result = CreateGraph();
        result.Refresh();

        AssertRow(result, 0, "Acquired skill", "300", "75%", 0.75f, "2");
        AssertRow(result, 1, "Starting skill", "100", "25%", 0.25f, "0");
        AssertRow(result, 2, "Selected before last hit", "0", "0%", 0f, "1");
        Assert.That(result.skillDamageBlocks[3].gameObject.activeSelf, Is.False);
        for (int i = 0; i < 3; i++)
        {
            Assert.That(result.skillDamageBlocks[i].skillName.text, Is.EqualTo(pause.skillDamageBlocks[i].skillName.text));
            Assert.That(result.skillDamageBlocks[i].damageValue.text, Is.EqualTo(pause.skillDamageBlocks[i].damageValue.text));
            Assert.That(result.skillDamageBlocks[i].damageSlider.value, Is.EqualTo(pause.skillDamageBlocks[i].damageSlider.value));
        }
    }

    [Test]
    public void PauseIncludesActiveSkillsBeforeTheirFirstHit()
    {
        AddSkill(1, "Starting skill");
        AddSkill(2, "Unused skill", active: false);
        DamageCheck graph = CreateGraph();
        graph.Refresh();

        AssertRow(graph, 0, "Starting skill", "0", "0%", 0f, "0");
        Assert.That(graph.skillDamageBlocks[1].gameObject.activeSelf, Is.False);
    }

    [Test]
    public void NextBattleClearsPreviousRowsAndDamagePercentages()
    {
        AddSkill(1, "Previous battle");
        AddSkill(2, "Next battle", active: false);
        RecordDamage(1, 100);
        SkillDamageRuntimeCache.RecordSkillChoice(1);
        DamageCheck graph = CreateGraph();
        graph.Refresh();

        SkillDamageRuntimeCache.ResetRuntimeData();
        skills.ResetToBaseUnlockedInactiveState();
        skills.SetSkillActive(2, true);
        RecordDamage(2, 20);
        graph.Refresh();

        AssertRow(graph, 0, "Next battle", "20", "100%", 1f, "0");
        Assert.That(graph.skillDamageBlocks[1].gameObject.activeSelf, Is.False);
        Assert.That(cache.TotalDamage, Is.EqualTo(20));
    }

    void AddSkill(int id, string name, bool active = true)
    {
        SkillDefinitionSO definition = ScriptableObject.CreateInstance<SkillDefinitionSO>();
        created.Add(definition);
        Set(definition, "skillId", id);
        object displayName = new TraitLocalizationEntry();
        Set(displayName, "key", name);
        Set(definition, "displayName", displayName);
        SkillManager.RuntimeSkillSlot slot = new();
        Set(slot, "skillDefinition", definition);
        slot.SetState(true, active);
        slots.Add(slot);
    }

    DamageCheck CreateGraph()
    {
        DamageCheck graph = Create<DamageCheck>();
        Set(graph, "skillManager", skills);
        Set(graph, "damageRuntimeCache", cache);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Scripts/Skill/DamageSliderUI/SkillDamageBlock.prefab");
        Assert.That(prefab, Is.Not.Null);
        graph.skillDamageBlocks = new SkillDamageBlock[5];
        for (int i = 0; i < graph.skillDamageBlocks.Length; i++)
            graph.skillDamageBlocks[i] = Object.Instantiate(prefab, graph.transform).GetComponent<SkillDamageBlock>();
        return graph;
    }

    static void AssertRow(DamageCheck graph, int index, string name, string damage, string percent,
        float slider, string choices)
    {
        SkillDamageBlock row = graph.skillDamageBlocks[index];
        Assert.That(row.gameObject.activeSelf, Is.True);
        Assert.That(row.skillName.text, Is.EqualTo(name));
        Assert.That(row.damageValue.text, Is.EqualTo(damage));
        Assert.That(row.damagepercent.text, Is.EqualTo(percent));
        Assert.That(row.damageSlider.value, Is.EqualTo(slider).Within(0.001f));
        Assert.That(row.skillFame_s_lv.text, Is.EqualTo(choices));
        Assert.That(row.skillFrame_S.occupied.activeSelf, Is.True);
    }

    static void RecordDamage(int id, int damage) => SkillDamageRuntimeCache.RecordDamage(
        new DamageContext(id, null, damage, damage, damage, false, false, 0f, 1f), damage);

    T Create<T>() where T : Component
    {
        GameObject go = new(typeof(T).Name);
        go.SetActive(false);
        created.Add(go);
        return go.AddComponent<T>();
    }

    static FieldInfo CacheInstance => typeof(SkillDamageRuntimeCache).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
    static void Set(object target, string field, object value) => target.GetType()
        .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
}
#endif
