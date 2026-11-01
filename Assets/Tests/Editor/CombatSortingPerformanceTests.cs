#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class CombatSortingPerformanceTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<GameObject> objects = new();
    [TearDown] public void Cleanup()
    {
        for (int i = objects.Count - 1; i >= 0; i--)
        {
            if (objects[i] == null) continue;
            var sorter = objects[i].GetComponent<MonsterSortingOrder>();
            if (sorter != null) typeof(MonsterSortingOrder).GetMethod("OnDisable", Hidden).Invoke(sorter, null);
            Object.DestroyImmediate(objects[i]);
        }
        var managers = Object.FindObjectsByType<MonsterSortingOrderManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var manager in managers) Object.DestroyImmediate(manager.gameObject);
    }
    GameObject Root(string name) { var go = new GameObject(name); objects.Add(go); return go; }
    static Action Tick(object owner) => (Action)Delegate.CreateDelegate(typeof(Action), owner, owner.GetType().GetMethod("LateUpdate", Hidden));

    [Test]
    public void RecordFixedCombatSortingWorkload()
    {
        const int monsters = 100, effects = 30, frames = 120;
        var targets = new Transform[monsters];
        var random = new System.Random(2101);
        for (int i = 0; i < monsters; i++)
        {
            GameObject go = Root("Benchmark monster");
            go.transform.position = new Vector3(0, (float)random.NextDouble() * 20, 0);
            go.AddComponent<SpriteRenderer>();
            var sorter = go.AddComponent<MonsterSortingOrder>();
            typeof(MonsterSortingOrder).GetMethod("Awake", Hidden).Invoke(sorter, null);
            typeof(MonsterSortingOrder).GetMethod("OnEnable", Hidden).Invoke(sorter, null);
            targets[i] = go.transform;
        }
        Action managerTick = Tick(Object.FindFirstObjectByType<MonsterSortingOrderManager>());
        var ticks = new Action[effects];
        for (int i = 0; i < effects; i++)
        {
            GameObject go = Root("Benchmark impact");
            var particle = go.AddComponent<ParticleSystem>();
            var main = particle.main; main.playOnAwake = false;
            var effect = go.AddComponent<PooledParticleEffect>();
            typeof(PooledParticleEffect).GetMethod("Awake", Hidden).Invoke(effect, null);
            effect.Play(Vector3.zero, Quaternion.identity, null);
            effect.FollowSortingTarget(targets[i]);
            ticks[i] = Tick(effect);
        }
        for (int i = 0; i < 10; i++) { managerTick(); foreach (Action tick in ticks) tick(); }
        double[] samples = new double[5];
        for (int sample = 0; sample < samples.Length; sample++)
        {
            var watch = Stopwatch.StartNew();
            for (int frame = 0; frame < frames; frame++)
            {
                // Move the targets so the test includes order changes, rather than only a stationary fast path.
                targets[frame % monsters].position = new Vector3(0, frame % 17, 0);
                managerTick(); foreach (Action tick in ticks) tick();
            }
            watch.Stop(); samples[sample] = watch.Elapsed.TotalMilliseconds / frames;
        }
        Array.Sort(samples);
        Directory.CreateDirectory("Library/CombatSorting");
        string phase = File.Exists("Library/CombatSorting/phase.txt") ? File.ReadAllText("Library/CombatSorting/phase.txt").Trim() : "baseline";
        File.WriteAllText($"Library/CombatSorting/{phase}.json", JsonUtility.ToJson(new Measurement {
            monsterCount = monsters, effectCount = effects, framesPerSample = frames,
            millisecondsPerFrame = samples, medianMillisecondsPerFrame = samples[2]
        }, true));
        Assert.That(samples[2], Is.GreaterThan(0));
    }
    [Serializable] sealed class Measurement
    {
        public int monsterCount, effectCount, framesPerSample;
        public double[] millisecondsPerFrame;
        public double medianMillisecondsPerFrame;
    }
}
#endif
