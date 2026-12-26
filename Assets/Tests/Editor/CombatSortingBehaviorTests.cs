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
    Camera SortingCamera()
    {
        var camera = Root("Sorting camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = 6f;
        camera.transform.position = new Vector3(0, 0, -10);
        return camera;
    }
    MonsterSortingOrder Monster(float y, int baseOrder = 0, int step = 10, Camera camera = null)
    {
        var root = Root("Sorting target"); root.transform.position = new Vector3(0, y, 0);
        root.AddComponent<SpriteRenderer>().sortingOrder = baseOrder;
        var sorter = root.AddComponent<MonsterSortingOrder>();
        Set(sorter, "sortPivot", root.transform); Set(sorter, "baseSortingOrder", baseOrder); Set(sorter, "orderStep", step);
        if (camera != null) Set(sorter, "sortingCamera", camera);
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
    [Test] public void MembershipChangesRefreshOrdersEvenWhenSurvivorsDoNotCross()
    {
        var camera = SortingCamera();
        var middle = Monster(0, camera: camera);
        Sort();
        var bottom = Monster(-1, camera: camera);
        Sort();
        Assert.That(Order(bottom), Is.EqualTo(10));

        var top = Monster(1, camera: camera);
        Sort();
        Assert.That(Order(top), Is.Zero);
        Assert.That(Order(middle), Is.EqualTo(10));
        Assert.That(Order(bottom), Is.EqualTo(20));

        Call(middle, "OnDisable"); middle.enabled = false;
        Sort();
        Assert.That(Order(bottom), Is.EqualTo(10));
        Call(top, "OnDisable"); top.enabled = false;
        Sort();
        Assert.That(Order(bottom), Is.Zero);
    }
    [Test] public void ReusingLastTargetRestoresItsOrderEvenWhenCountAndRankAreUnchanged()
    {
        var camera = SortingCamera();
        Monster(1, camera: camera);
        var last = Monster(0, camera: camera);
        Sort();
        Call(last, "OnDisable"); last.enabled = false;
        last.GetComponent<SpriteRenderer>().sortingOrder = 99;
        last.enabled = true; Call(last, "OnEnable");
        Sort();
        Assert.That(Order(last), Is.EqualTo(10));
    }
    [Test] public void ExplicitRefreshRepairsRendererOrdersAfterSteadyFrames()
    {
        var camera = SortingCamera();
        var first = Monster(1, camera: camera);
        var second = Monster(0, camera: camera);
        Sort();
        Sort();
        second.GetComponent<SpriteRenderer>().sortingOrder = 99;
        first.RefreshSortingOrder();
        Assert.That(Order(second), Is.EqualTo(10));
    }
    [Test] public void CloseCrossingAndReturnToEqualHeightRespectRegistrationOrder()
    {
        var camera = SortingCamera();
        var first = Monster(1.004f, camera: camera);
        var second = Monster(1.001f, camera: camera);
        Sort();
        Assert.That(Order(first), Is.LessThan(Order(second)));
        first.transform.position = Vector3.up;
        Sort();
        Assert.That(Order(first), Is.GreaterThan(Order(second)));
        second.transform.position = Vector3.up;
        Sort();
        Assert.That(Order(first), Is.LessThan(Order(second)));
    }
    [Test] public void ChangingSpriteBoundsCanReverseDepthWithoutMovingThePivot()
    {
        var camera = SortingCamera();
        var scaled = Monster(0.2f, camera: camera);
        var fixedPivot = Monster(0, camera: camera);
        Set(scaled, "sortPivot", null);
        var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1),
            new Vector2(0.5f, 0.5f), 1f, 0, SpriteMeshType.FullRect);
        try
        {
            scaled.GetComponent<SpriteRenderer>().sprite = sprite;
            scaled.transform.localScale = Vector3.one * 0.2f;
            Sort();
            Assert.That(Order(scaled), Is.LessThan(Order(fixedPivot)));
            scaled.transform.localScale = Vector3.one;
            Sort();
            Assert.That(Order(scaled), Is.GreaterThan(Order(fixedPivot)));
        }
        finally { Object.DestroyImmediate(sprite); }
    }
    [Test] public void CameraChangesReorderTargetsByScreenHeight()
    {
        var camera = SortingCamera();
        var first = Monster(2, camera: camera);
        var second = Monster(1.5f, camera: camera);
        Sort();
        Assert.That(Order(first), Is.LessThan(Order(second)));

        camera.transform.rotation = Quaternion.Euler(0, 0, 180);
        Sort();
        Assert.That(Order(first), Is.GreaterThan(Order(second)));

        camera.transform.rotation = Quaternion.identity;
        first.transform.position = new Vector3(0, 2, 10);
        Sort();
        Assert.That(Order(first), Is.LessThan(Order(second)));
        camera.orthographic = false;
        Sort();
        Assert.That(Order(first), Is.GreaterThan(Order(second)));
    }
    [Test] public void DifferentCamerasCompareTheirOwnProjectedHeights()
    {
        var firstCamera = SortingCamera();
        var secondCamera = SortingCamera();
        secondCamera.transform.position += Vector3.up * 4;
        var first = Monster(0, camera: firstCamera);
        var second = Monster(1, camera: secondCamera);
        Sort();
        Assert.That(Order(first), Is.LessThan(Order(second)));
        secondCamera.transform.position = firstCamera.transform.position;
        Sort();
        Assert.That(Order(second), Is.LessThan(Order(first)));
    }
    [Test] public void SpacingChangesWhileRanksAreStableUpdateLaterOrders()
    {
        var first = Monster(2);
        var second = Monster(1);
        var third = Monster(0);
        Sort();
        Set(first, "orderStep", 7);
        Sort();
        Assert.That(Order(second), Is.EqualTo(7));
        Assert.That(Order(third), Is.EqualTo(17));
        Set(third, "baseSortingOrder", 60);
        Sort();
        Assert.That(Order(third), Is.EqualTo(60));
    }
    [Test] public void LongCrossingRetainsEveryTargetOnFullSortFallback()
    {
        var targets = new MonsterSortingOrder[24];
        for (int i = 0; i < targets.Length; i++) targets[i] = Monster(3f - i * .2f);
        Sort();
        targets[23].transform.position = Vector3.up * 4;
        Sort();
        Assert.That(Order(targets[23]), Is.Zero);
        for (int i = 0; i < 23; i++) Assert.That(Order(targets[i]), Is.EqualTo((i + 1) * 10));
    }
    [Test] public void RejoinedTargetFitsBetweenMovingNeighboursInSameFrame()
    {
        var first = Monster(4);
        var second = Monster(3);
        var third = Monster(2);
        var last = Monster(1);
        Sort();
        Call(last, "OnDisable");
        second.transform.position = Vector3.up * 5;
        last.transform.position = Vector3.up * 4.5f;
        Call(last, "OnEnable");
        Sort();
        Assert.That(Order(second), Is.Zero);
        Assert.That(Order(last), Is.EqualTo(10));
        Assert.That(Order(first), Is.EqualTo(20));
        Assert.That(Order(third), Is.EqualTo(30));
    }
    [Test] public void NearEqualFeetMatchNativeViewportRounding()
    {
        var camera = SortingCamera();
        var a = Monster(3f, camera: camera);
        var b = Monster(3f, camera: camera);
        for (int i = -24; i <= 24; i++)
        {
            a.transform.position = Vector3.up * (3f + i * .00000025f);
            float aDepth = 1f - camera.WorldToViewportPoint(a.transform.position).y;
            float bDepth = 1f - camera.WorldToViewportPoint(b.transform.position).y;
            Sort();
            Assert.That(Order(a), Is.EqualTo(aDepth <= bDepth ? 0 : 10));
        }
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
