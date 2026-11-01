#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class CombatSortingBehaviorTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<GameObject> roots = new();
    static void Call(object owner, string method) => owner.GetType().GetMethod(method, Hidden).Invoke(owner, null);
    static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Hidden).SetValue(owner, value);
    GameObject Root(string name) { var root = new GameObject(name); roots.Add(root); return root; }
    MonsterSortingOrder Monster(float y, int baseOrder = 0, int step = 10)
    {
        var root = Root("Sorting target"); root.transform.position = new Vector3(0, y, 0);
        root.AddComponent<SpriteRenderer>().sortingOrder = baseOrder;
        var sorter = root.AddComponent<MonsterSortingOrder>();
        Set(sorter, "sortPivot", root.transform); Set(sorter, "baseSortingOrder", baseOrder); Set(sorter, "orderStep", step);
        Call(sorter, "Awake"); Call(sorter, "OnEnable"); return sorter;
    }
    PooledParticleEffect Effect(Transform target)
    {
        var root = Root("Impact"); root.AddComponent<ParticleSystem>();
        var child = new GameObject("Secondary renderer"); child.transform.SetParent(root.transform);
        child.AddComponent<SpriteRenderer>().sortingOrder = 3;
        var effect = root.AddComponent<PooledParticleEffect>(); Call(effect, "Awake");
        effect.Play(Vector3.zero, Quaternion.identity, null); effect.FollowSortingTarget(target); return effect;
    }
    static int Order(MonsterSortingOrder sorter) => sorter.GetComponent<SpriteRenderer>().sortingOrder;
    static void Sort() => Call(Object.FindFirstObjectByType<MonsterSortingOrderManager>(), "LateUpdate");
    [TearDown] public void Cleanup()
    {
        foreach (var root in roots)
        {
            if (root == null) continue;
            var sorter = root.GetComponent<MonsterSortingOrder>(); if (sorter != null) Call(sorter, "OnDisable");
            Object.DestroyImmediate(root);
        }
        foreach (var manager in Object.FindObjectsByType<MonsterSortingOrderManager>(FindObjectsSortMode.None)) Object.DestroyImmediate(manager.gameObject);
    }
    [Test] public void CrossingMonstersReordersOnceAndEffectsReadTheNewOrder()
    {
        var upper = Monster(2); var lower = Monster(-2); Sort();
        Assert.That(Order(upper), Is.LessThan(Order(lower)));
        var effect = Effect(upper.transform);
        upper.transform.position = Vector3.down * 3; Sort(); Call(effect, "LateUpdate");
        Assert.That(Order(upper), Is.GreaterThan(Order(lower)));
        Assert.That(effect.GetComponent<Renderer>().sortingOrder, Is.EqualTo(Order(upper) + 1));
        Assert.That(effect.GetComponentInChildren<SpriteRenderer>().sortingOrder, Is.EqualTo(Order(upper) + 4));
    }
    [Test] public void EffectUpdatesCannotRefreshTheGlobalMonsterSort()
    {
        var upper = Monster(2); var lower = Monster(-2); Sort(); var effect = Effect(upper.transform);
        int original = Order(upper); upper.transform.position = Vector3.down * 3;
        for (int i = 0; i < 100; i++) Call(effect, "LateUpdate");
        Assert.That(Order(upper), Is.EqualTo(original), "Only the central manager should advance global sorting.");
        Sort(); Assert.That(Order(upper), Is.GreaterThan(Order(lower)));
    }
    [Test] public void StableTiesBaseGroupsAndStepsRemainIntact()
    {
        var first = Monster(0, 10, 7); var second = Monster(0, 10, 3); var separate = Monster(100, 100);
        Sort(); Assert.That(Order(first), Is.EqualTo(10)); Assert.That(Order(second), Is.EqualTo(17)); Assert.That(Order(separate), Is.EqualTo(100));
        Sort(); Assert.That(Order(first), Is.EqualTo(10)); Assert.That(Order(second), Is.EqualTo(17));
        Call(first, "OnDisable"); first.enabled = false; Sort(); Assert.That(Order(second), Is.EqualTo(10));
        first.enabled = true; Call(first, "OnEnable"); Sort(); Assert.That(Order(second), Is.LessThan(Order(first)), "Re-enabled targets receive a new stable registration index.");
    }
    [Test] public void ReusedEffectKeepsOffsetsAndCanFollowAnotherTarget()
    {
        var first = Monster(1, 10); var second = Monster(-1, 100); Sort(); var effect = Effect(first.transform);
        Call(effect, "OnDisable"); effect.Play(Vector3.zero, Quaternion.identity, null); effect.FollowSortingTarget(second.transform, 5);
        Assert.That(effect.GetComponent<Renderer>().sortingOrder, Is.EqualTo(Order(second) + 5));
        Assert.That(effect.GetComponentInChildren<SpriteRenderer>().sortingOrder, Is.EqualTo(Order(second) + 8));
        int previousOrder = effect.GetComponent<Renderer>().sortingOrder;
        effect.ClearSortingTarget(); second.GetComponent<SpriteRenderer>().sortingOrder = 1000; Call(effect, "LateUpdate");
        Assert.That(effect.GetComponent<Renderer>().sortingOrder, Is.EqualTo(previousOrder));
    }
    [Test] public void MissingAndDestroyedTargetsAreSafe()
    {
        var target = Root("No renderers"); var effect = Effect(target.transform); Call(effect, "LateUpdate");
        Object.DestroyImmediate(target); Assert.DoesNotThrow(() => Call(effect, "LateUpdate"));
        Assert.DoesNotThrow(() => ImpactEffectUtility.ApplySortingAboveTarget(null, (Transform)null));
    }
    [Test] public void SteadySortingAndFollowingDoNotAllocateManagedMemory()
    {
        var first = Monster(1); Monster(-1); Sort(); var effect = Effect(first.transform);
        var manager = Object.FindFirstObjectByType<MonsterSortingOrderManager>();
        var sort = (Action)Delegate.CreateDelegate(typeof(Action), manager, typeof(MonsterSortingOrderManager).GetMethod("LateUpdate", Hidden));
        var follow = (Action)Delegate.CreateDelegate(typeof(Action), effect, typeof(PooledParticleEffect).GetMethod("LateUpdate", Hidden));
        for (int i = 0; i < 50; i++) { sort(); follow(); }
        Assert.That((TestDelegate)(() => GC.KeepAlive(new byte[32])), new UnityEngine.TestTools.Constraints.AllocatingGCMemoryConstraint());
        Assert.That((TestDelegate)(() => { for (int i = 0; i < 100; i++) { sort(); follow(); } }),
            new NUnit.Framework.Constraints.NotConstraint(new UnityEngine.TestTools.Constraints.AllocatingGCMemoryConstraint()));
    }
}
#endif
