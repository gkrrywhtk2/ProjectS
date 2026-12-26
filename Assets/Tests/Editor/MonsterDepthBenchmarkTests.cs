#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Edit Mode fixture. Run in an isolated scene. Time only the real manager's LateUpdate.
// The movement, reference sort, correctness checks and JSON output are outside the timer.
public sealed class MonsterDepthBenchmarkTests
{
    const int Warmup = 60, Frames = 360, Rounds = 7;
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly int[] Ids = { 0, 2, 3, 7 };
    enum Motion { Descent, Dense, RecycleTop, Shuffle }

    [Serializable] sealed class Row
    {
        public string motion;
        public int count, round, rankChangeFrames, fullSorts, orderPasses, sharedProjections;
        public double meanUs, p95Us;
        public string orderChecksum;
    }

    [Serializable] sealed class Report
    {
        public string unity = Application.unityVersion, cpu = SystemInfo.processorType;
        public int frames = Frames, warmup = Warmup, repeats = Rounds;
        public int[] monsterIds = Ids;
        public float[] speeds;
        public List<Row> rows = new();
    }

    static Action Bind(object target, string method) =>
        (Action)Delegate.CreateDelegate(typeof(Action), target, target.GetType().GetMethod(method, Hidden));

    // Optional test-only counters. The baseline revision predates them.
    static int ReadCounter(string name) =>
        (int?)typeof(MonsterSortingOrderManager).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Static)
            ?.GetValue(null) ?? -1;

    [Test] public void CompareDepthWorkloads()
    {
        Assert.That(Object.FindFirstObjectByType<MonsterSortingOrderManager>(), Is.Null);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Monster/Monster.prefab");
        var models = Array.ConvertAll(Ids, id =>
            AssetDatabase.LoadAssetAtPath<MonsterData>($"Assets/Scripts/Monster/SO/MonsterData_{id}.asset"));
        var report = new Report { speeds = Array.ConvertAll(models, m => m.MoveSpeedValue) };
        Assert.That(new HashSet<float>(report.speeds).Count, Is.GreaterThanOrEqualTo(3));
        var cameraRoot = new GameObject("Depth fixture camera", typeof(Camera));
        try
        {
            var camera = cameraRoot.GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 6f;
            camera.transform.position = Vector3.back * 10;
            Measure(report, camera, prefab, models, 30, Motion.Descent);
            Measure(report, camera, prefab, models, 100, Motion.Descent);
            Measure(report, camera, prefab, models, 200, Motion.Descent);
            Measure(report, camera, prefab, models, 100, Motion.Dense);
            Measure(report, camera, prefab, models, 100, Motion.RecycleTop);
            Measure(report, camera, prefab, models, 100, Motion.Shuffle);
        }
        finally { Object.DestroyImmediate(cameraRoot); }
        Directory.CreateDirectory("Library/CombatSorting");
        File.WriteAllText("Library/CombatSorting/depth-latest.json", JsonUtility.ToJson(report, true));
    }

    static void Measure(Report report, Camera camera, GameObject prefab, MonsterData[] models, int count, Motion motion)
    {
        var root = new GameObject("Depth fixture");
        var renderers = new SpriteRenderer[count];
        var transforms = new Transform[count];
        var movers = new MonsterMovement[count];
        var step = new Action<float>[count];
        var register = new Action[count];
        var unregister = new Action[count];
        var registered = new int[count];
        var expected = new int[count];
        var previous = new int[count];
        var depth = new float[count];
        var times = new long[Frames];
        var cameraField = typeof(MonsterSortingOrder).GetField("sortingCamera", Hidden);
        var movementCamera = typeof(MonsterMovement).GetField("movementCamera", Hidden);
        var move = typeof(MonsterMovement).GetMethod("Move", Hidden);
        Comparison<int> compare = (a, b) =>
        {
            int result = depth[a].CompareTo(depth[b]);
            return result != 0 ? result : registered[a].CompareTo(registered[b]);
        };
        MonsterSortingOrderManager manager = null;
        try
        {
            for (int i = 0; i < count; ++i)
            {
                var data = models[i % models.Length];
                var go = Object.Instantiate(prefab, root.transform);
                transforms[i] = go.transform;
                transforms[i].localScale = data.MonsterScale;
                renderers[i] = go.GetComponent<SpriteRenderer>();
                // Keep one sprite per type for repeatability. Play Mode covers the animated bounds.
                renderers[i].sprite = data.ProfileImage;
                Assert.That(renderers[i].sprite, Is.Not.Null);
                movers[i] = go.GetComponent<MonsterMovement>();
                movers[i].SetMonsterData(data);
                movementCamera.SetValue(movers[i], camera);
                step[i] = (Action<float>)move.CreateDelegate(typeof(Action<float>), movers[i]);
                var sorter = go.GetComponent<MonsterSortingOrder>();
                cameraField.SetValue(sorter, camera);
                Bind(sorter, "Awake")();
                register[i] = Bind(sorter, "OnEnable");
                unregister[i] = Bind(sorter, "OnDisable");
                register[i]();
                registered[i] = expected[i] = i;
            }

            manager = Object.FindFirstObjectByType<MonsterSortingOrderManager>();
            var tick = Bind(manager, "LateUpdate");
            int nextRegistration = count;
            for (int round = 0; round < Rounds; ++round)
            {
                var rng = new System.Random(2101 + round);
                float height = motion == Motion.Dense ? 1f : 7f;
                for (int i = 0; i < count; ++i)
                {
                    movers[i].ResetMovement();
                    transforms[i].position = new Vector3(i % 5 - 2, 4.5f - height * (float)rng.NextDouble(), 0);
                }
                long total = 0;
                int changed = 0, sorts = -1, applies = -1, projections = -1;
                uint checksum = 0;
                for (int frame = 0; frame < Warmup + Frames; ++frame)
                {
                    if (frame == Warmup)
                    {
                        sorts = ReadCounter("FullSortCount");
                        applies = ReadCounter("OrderPassCount");
                        projections = ReadCounter("SharedProjectionCount");
                    }
                    if (motion == Motion.RecycleTop && frame > 0)
                    {
                        int last = expected[count - 1];
                        unregister[last]();
                        transforms[last].position = Vector3.up * (5f + frame * .001f);
                        register[last]();
                        registered[last] = nextRegistration++;
                    }
                    for (int i = 0; i < count; ++i)
                    {
                        if (motion == Motion.Shuffle)
                            transforms[i].position = new Vector3(i % 5 - 2, 4.5f - 7f * (float)rng.NextDouble(), 0);
                        step[i](1f / 60f);
                    }

                    long start = Stopwatch.GetTimestamp();
                    tick();
                    long elapsed = Stopwatch.GetTimestamp() - start;
                    if (frame >= Warmup)
                    {
                        times[frame - Warmup] = elapsed;
                        total += elapsed;
                    }

                    // Independent reference: use the original viewport depth and registration tie-breaker.
                    for (int i = 0; i < count; ++i)
                    {
                        Bounds bounds = renderers[i].bounds;
                        depth[i] = 1f - camera.WorldToViewportPoint(
                            new Vector3(bounds.center.x, bounds.min.y, transforms[i].position.z)).y;
                    }
                    Array.Sort(expected, compare);
                    bool different = false;
                    for (int rank = 0; rank < count; ++rank)
                    {
                        int i = expected[rank];
                        if (renderers[i].sortingOrder != rank * 10)
                            Assert.Fail($"Wrong order: {motion}, count {count}, round {round}, frame {frame}, index {i}, rank {rank}, got {renderers[i].sortingOrder}");
                        different |= previous[rank] != i;
                        previous[rank] = i;
                        checksum = unchecked(checksum * 31 + (uint)i);
                    }
                    if (different && frame >= Warmup) changed++;
                }
                Array.Sort(times);
                double us = 1000000.0 / Stopwatch.Frequency;
                var row = new Row { motion = motion.ToString(), count = count, round = round + 1,
                    rankChangeFrames = changed, orderChecksum = checksum.ToString("x8"),
                    fullSorts = sorts < 0 ? -1 : ReadCounter("FullSortCount") - sorts,
                    orderPasses = applies < 0 ? -1 : ReadCounter("OrderPassCount") - applies,
                    sharedProjections = projections < 0 ? -1 : ReadCounter("SharedProjectionCount") - projections,
                    meanUs = total * us / Frames, p95Us = times[(int)Math.Ceiling(Frames * .95) - 1] * us };
                report.rows.Add(row);
            }
        }
        finally
        {
            foreach (var release in unregister) release?.Invoke();
            Object.DestroyImmediate(root);
            if (manager != null) Object.DestroyImmediate(manager.gameObject);
        }
    }
}
#endif
