#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CombatSortingPlayModeValidation
{
    public static IEnumerator Run()
    {
        Assert.That(Application.isPlaying, Is.True);
        var scene = SceneManager.CreateScene("Combat sorting lifecycle fixture");
        var host = new GameObject("Combat sorting test host"); SceneManager.MoveGameObjectToScene(host, scene);
        try
        {
            var upper = Monster(host.transform, 2); var lower = Monster(host.transform, -2);
            var effectRoot = new GameObject("Pooled impact", typeof(ParticleSystem)); effectRoot.transform.SetParent(host.transform);
            effectRoot.GetComponent<ParticleSystem>().Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = effectRoot.GetComponent<ParticleSystem>().main; main.startLifetime = 60; main.duration = 60;
            var effect = effectRoot.AddComponent<PooledParticleEffect>();
            effect.Play(Vector3.zero, Quaternion.identity, host.transform); effect.FollowSortingTarget(upper.transform);
            // Resume after LateUpdate; this catches a one-frame lag if execution order is wrong.
            yield return new WaitForEndOfFrame();
            Assert.That(upper.GetComponent<Renderer>().sortingOrder, Is.LessThan(lower.GetComponent<Renderer>().sortingOrder));
            AssertAbove(effect, upper);
            upper.transform.position = Vector3.down * 4;
            yield return new WaitForEndOfFrame();
            Assert.That(upper.GetComponent<Renderer>().sortingOrder, Is.GreaterThan(lower.GetComponent<Renderer>().sortingOrder));
            AssertAbove(effect, upper);

            effectRoot.SetActive(false); upper.gameObject.SetActive(false);
            yield return null;
            upper.gameObject.SetActive(true); effectRoot.SetActive(true);
            effect.Play(Vector3.zero, Quaternion.identity, host.transform); effect.FollowSortingTarget(lower.transform);
            yield return new WaitForEndOfFrame(); AssertAbove(effect, lower);
            Object.Destroy(lower.gameObject); yield return null;
            yield return new WaitForEndOfFrame();

            // Exercise the real particle owner queue with a reused instance.
            var poolHost = new GameObject("Impact pool"); poolHost.transform.SetParent(host.transform);
            var pool = poolHost.AddComponent<BulletEffectPooling>();
            effectRoot.SetActive(false);
            var first = pool.Spawn(effectRoot, Vector3.zero, Quaternion.identity); first.FollowSortingTarget(upper.transform);
            yield return new WaitForEndOfFrame(); AssertAbove(first, upper);
            pool.Release(first);
            var reused = pool.Spawn(effectRoot, Vector3.zero, Quaternion.identity);
            Assert.That(reused, Is.SameAs(first)); reused.FollowSortingTarget(upper.transform, 4);
            yield return new WaitForEndOfFrame();
            Assert.That(reused.GetComponent<Renderer>().sortingOrder, Is.EqualTo(upper.GetComponent<Renderer>().sortingOrder + 4));
        }
        finally { if (host != null) Object.Destroy(host); }
        yield return SceneManager.UnloadSceneAsync(scene);
    }

    // The same fixture can run on the pre-optimization revision, which has no counters.
    static System.Func<int> Counter(string name)
    {
        var property = typeof(MonsterSortingOrderManager).GetProperty(name, BindingFlags.Static | BindingFlags.NonPublic);
        return property == null ? null : (System.Func<int>)property.GetGetMethod(true).CreateDelegate(typeof(System.Func<int>));
    }

    public static IEnumerator RunMixedMonsters(Camera camera)
    {
        const int count = 100, frames = 120;
        int[] ids = { 0, 2, 3, 7 };
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Monster/Monster.prefab");
        Assert.That(prefab, Is.Not.Null);
        var types = new MonsterData[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            types[i] = AssetDatabase.LoadAssetAtPath<MonsterData>($"Assets/Scripts/Monster/SO/MonsterData_{ids[i]}.asset");
            Assert.That(types[i], Is.Not.Null);
            Assert.That(types[i].AnimatorController, Is.Not.Null);
        }

        Assert.That(Camera.main, Is.SameAs(camera), "Run in an isolated test scene with one main camera.");
        Assert.That(Object.FindFirstObjectByType<MonsterSortingOrder>(), Is.Null);
        var existingManager = Object.FindFirstObjectByType<MonsterSortingOrderManager>();
        var previousRandom = Random.state;
        float previousScale = Time.timeScale, previousDelta = Time.captureDeltaTime;
        var host = new GameObject("Mixed monster sorting fixture");
        try
        {
            Time.timeScale = 1f;
            Time.captureDeltaTime = 1f / 60f;
            Random.InitState(31415);
            var staging = new GameObject("Inactive setup");
            staging.transform.SetParent(host.transform, false);
            staging.SetActive(false);
            var bodies = new SpriteRenderer[count];
            var initialY = new float[count];
            var initialSprite = new Sprite[count];
            var animated = new bool[count];
            var depths = new float[count];
            var indices = new int[count];
            var previousOrder = new int[count];
            for (int i = 0; i < count; i++)
            {
                int kind = i % types.Length;
                var data = types[kind];
                var go = Object.Instantiate(prefab, staging.transform, false);
                // Disable combat and physics before registration. Use the prefab's real animator, movement and sorter.
                foreach (var script in go.GetComponentsInChildren<MonoBehaviour>(true))
                    if (!(script is MonsterMovement || script is MonsterVisual || script is MonsterSortingOrder))
                        script.enabled = false;
                go.GetComponent<Rigidbody2D>().simulated = false;
                go.GetComponent<Collider2D>().enabled = false;
                go.GetComponent<MonsterMovement>().SetMonsterData(data);
                go.GetComponent<Animator>().runtimeAnimatorController = data.AnimatorController;
                go.transform.localScale = data.MonsterScale;
                // Faster monsters start slightly higher so natural movement produces crossings.
                initialY[i] = 4f - (i / types.Length) * 0.3f + kind * 0.022f;
                go.transform.localPosition = new Vector3((kind - 1.5f) * 0.5f, initialY[i], 0f);
                bodies[i] = go.GetComponent<SpriteRenderer>();
                indices[i] = i;
                go.transform.SetParent(host.transform, false); // OnEnable runs in index order.
            }

            System.Comparison<int> legacy = (a, b) =>
            {
                int compare = depths[a].CompareTo(depths[b]);
                return compare != 0 ? compare : a.CompareTo(b);
            };
            var passes = Counter("PassCount");
            var shared = Counter("SharedProjectionCount");
            var fullSorts = Counter("FullSortCount");
            var orderPasses = Counter("OrderPassCount");
            var end = new WaitForEndOfFrame();
            yield return end; // Exclude the initial registration pass.
            for (int i = 0; i < count; i++)
            {
                initialSprite[i] = bodies[i].sprite;
                previousOrder[i] = bodies[i].sortingOrder;
            }
            int beginFrame = Time.frameCount, changes = 0;
            int passStart = passes?.Invoke() ?? 0, sharedStart = shared?.Invoke() ?? 0;
            int fullStart = fullSorts?.Invoke() ?? 0, orderStart = orderPasses?.Invoke() ?? 0;
            for (int frame = 1; frame <= frames; frame++)
            {
                yield return end;
                Assert.That(Time.frameCount - beginFrame, Is.EqualTo(frame));
                if (passes != null) Assert.That(passes() - passStart, Is.EqualTo(frame));
                if (shared != null) Assert.That(shared() - sharedStart, Is.EqualTo(frame));
                for (int i = 0; i < count; i++)
                {
                    var body = bodies[i];
                    var bounds = body.bounds;
                    var point = new Vector3(bounds.center.x, bounds.min.y, body.transform.position.z);
                    depths[i] = 1f - camera.WorldToViewportPoint(point).y;
                    animated[i] |= body.sprite != null && body.sprite != initialSprite[i];
                }
                System.Array.Sort(indices, legacy);
                for (int rank = 0; rank < count; rank++)
                {
                    int i = indices[rank], actual = bodies[i].sortingOrder;
                    if (actual != rank * 10)
                        Assert.Fail($"Frame {frame}, monster {i}, expected {rank * 10}, found {actual}");
                    if (actual != previousOrder[i]) changes++;
                    previousOrder[i] = actual;
                }
            }
            for (int i = 0; i < count; i++)
            {
                Assert.That(bodies[i].transform.position.y, Is.LessThan(initialY[i]), $"Monster {i} did not descend");
                Assert.That(animated[i], Is.True, $"Monster {i} did not animate");
            }
            Assert.That(changes, Is.GreaterThan(0));
            Debug.Log($"CombatSorting mixed IDs=0,2,3,7 count=25x4 frames={frames} orders={count * frames} " +
                $"rankChanges={changes} passes={passes?.Invoke() - passStart} shared={shared?.Invoke() - sharedStart} " +
                $"fullSorts={fullSorts?.Invoke() - fullStart} orderPasses={orderPasses?.Invoke() - orderStart}");
        }
        finally
        {
            host.SetActive(false);
            Object.Destroy(host);
            if (existingManager == null)
            {
                var created = Object.FindFirstObjectByType<MonsterSortingOrderManager>();
                if (created != null) Object.Destroy(created.gameObject);
            }
            Random.state = previousRandom;
            Time.captureDeltaTime = previousDelta;
            Time.timeScale = previousScale;
        }
        yield return null;
    }

    static MonsterSortingOrder Monster(Transform parent, float y)
    {
        var go = new GameObject("Test monster", typeof(SpriteRenderer)); go.transform.SetParent(parent); go.transform.position = Vector3.up * y;
        var sorter = go.AddComponent<MonsterSortingOrder>();
        typeof(MonsterSortingOrder).GetField("sortPivot", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(sorter, go.transform);
        return sorter;
    }
    static void AssertAbove(PooledParticleEffect effect, MonsterSortingOrder target) =>
        Assert.That(effect.GetComponent<Renderer>().sortingOrder, Is.EqualTo(target.GetComponent<Renderer>().sortingOrder + 1));
}
#endif
