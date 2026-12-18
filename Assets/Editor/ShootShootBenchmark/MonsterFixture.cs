using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;
using Random = UnityEngine.Random;

namespace ShootShoot.Benchmark
{
    // Runs in a clean Play Mode scene. No Main scene setup, account data or progression writes.
    // Fixed-count tests keep the genuine Monster prefab alive and moving, without a defending wall.
    internal sealed class MonsterFixture : IDisposable
    {
        const int WaveIndex = 19;
        const string StageFolder = "Assets/Scripts/Stage/StageProfile/";
        readonly GameObject root;
        readonly MonsterSpawner spawner;
        readonly StageSpawnProfile profile;
        readonly MonsterSpawnRuntimeStats synthetic;
        readonly Monster_Health[] targets;
        readonly HashSet<Monster_Health> bound = new();
        readonly bool wave, skill, recycle;
        readonly int cycleFrames, segments, seed;
        readonly Func<int, int, int, int> segmentCount;
        readonly Random.State oldRandom;
        readonly DamageContext hit = new(0, null, 1f, 1f, 1, false, false, 0f, 1f, true);
        int cursor, lastSegment;

        internal Vector3 Center => new(0f, 2f, 0f);
        internal int Spawned { get; private set; }
        internal int Active { get; private set; }
        internal int Hits { get; private set; }
        internal long SpawnTicks { get; private set; }
        internal long SpawnBytes { get; private set; }

        internal MonsterFixture(int count, string scenario, int seed)
        {
            skill = scenario == "Skill";
            recycle = scenario == "Spawn";
            wave = scenario == "Wave2_6";
            this.seed = seed;
            var prefab = Load<GameObject>("Assets/Prefabs/Monster/Monster.prefab");
            var balance = Load<StageRuntimeBalanceSettings>(StageFolder + "StageRuntimeBalanceSettings.asset");
            profile = Load<StageSpawnProfile>(StageFolder + "Stage2/StageSpawnProfile_Stage2_Lv6.asset");
            var model = Load<MonsterData>("Assets/Scripts/Monster/SO/MonsterData_0.asset");
            synthetic = new MonsterSpawnRuntimeStats(model, 1000000f);
            if (wave)
            {
                count = 0;
                foreach (var group in profile.GetWaveSpawn(WaveIndex).MonsterGroups)
                    if (group != null && group.IsValid) count += group.SpawnCount;
                segments = balance.WaveSpawnSegmentCount;
                cycleFrames = Mathf.RoundToInt(profile.WaveDurationSeconds * 60f / 1.5f);
                // Bind once. Use the game's exact segment/remainder rule during the replay.
                var method = typeof(MonsterManager).GetMethod("GetWaveTableSegmentSpawnCount",
                    BindingFlags.NonPublic | BindingFlags.Static);
                if (method == null || cycleFrames < segments)
                    throw new InvalidOperationException("Check the stage segment settings and MonsterManager API.");
                segmentCount = (Func<int,int,int,int>)method.CreateDelegate(typeof(Func<int,int,int,int>));
            }
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
            targets = new Monster_Health[count];
            oldRandom = Random.state;
            Random.InitState(seed);
            root = new GameObject("Benchmark monster pool");
            try
            {
                spawner = root.AddComponent<MonsterSpawner>();
                using (var fields = new SerializedObject(spawner))
                {
                    fields.FindProperty("monsterPrefab").objectReferenceValue = prefab;
                    fields.FindProperty("runtimeBalanceSettings").objectReferenceValue = balance;
                    fields.FindProperty("spawnCamera").objectReferenceValue = Camera.main;
                    fields.ApplyModifiedPropertiesWithoutUndo();
                }
                BattleWaveProgress.Reset(profile);
                BattleWaveProgress.BeginWave(WaveIndex + 1);
                if (!wave)
                    for (int i = 0; i < count; i++) Place(i);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new InvalidOperationException("Missing benchmark asset " + path);
            return asset;
        }

        void Place(int slot)
        {
            // An evenly spaced grid guarantees consistent overlaps with the five skill areas.
            int rows = (targets.Length + 9) / 10;
            Vector3 position = skill
                ? new Vector3(-2f + (slot % 10) * (4f / 9f), rows == 1 ? Center.y : (slot / 10) * (4f / (rows - 1)), 0f)
                : new Vector3(Random.Range(-2.6f, 2.6f), Random.Range(-2.8f, 6.8f), 0f);
            Spawn(slot, synthetic, position);
            if (skill) targets[slot].GetComponent<MonsterMovement>().SetRuntimeMoveSpeed(0f);
        }

        void Spawn(int slot, MonsterSpawnRuntimeStats stats, Vector3 position)
        {
            // The two counters cover only the production spawn path, excluding fixture bookkeeping.
            long bytes = EditorBenchmark.Allocated;
            long begin = Stopwatch.GetTimestamp();
            GameObject instance = wave
                ? spawner.SpawnAtRandomTopOffscreenPosition(stats)
                : spawner.Spawn(stats, position, Quaternion.identity);
            SpawnTicks += Stopwatch.GetTimestamp() - begin;
            SpawnBytes += EditorBenchmark.Allocated - bytes;
            var health = instance.GetComponent<Monster_Health>();
            if (!instance.activeInHierarchy || health == null || health.IsDead)
                throw new InvalidOperationException("Monster spawn failed in the benchmark.");
            if (bound.Add(health)) health.DamageResolved += RecordHit;
            targets[slot] = health;
            Spawned++;
            Active++;
        }

        void RecordHit(Monster_Health source, int skillId, float amount)
        {
            if (amount > 0f) Hits++;
        }

        void StepWave(int frame)
        {
            int localFrame = frame % cycleFrames;
            if (localFrame == 0)
            {
                spawner.DespawnAllSpawnedMonsters();
                Active = 0;
                BattleWaveProgress.Reset(profile);
                BattleWaveProgress.BeginWave(WaveIndex + 1);
                lastSegment = -1;
                Random.InitState(seed);
            }
            int segment = localFrame * segments / cycleFrames;
            if (segment == lastSegment) return;
            lastSegment = segment;
            var groups = profile.GetWaveSpawn(WaveIndex).MonsterGroups;
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                if (group == null || !group.IsValid) continue;
                int amount = segmentCount(group.SpawnCount, segments, segment);
                for (int j = 0; j < amount; j++)
                {
                    var stats = MonsterHealthResolver.Resolve(group.MonsterData, profile, WaveIndex, group.AdditionalHealthPlus);
                    Spawn(Active, stats, default);
                }
            }
            if (segment == segments - 1 && Active != targets.Length)
                throw new InvalidOperationException("Spawned monster count differs from wave data.");
        }

        internal void Step(int frame)
        {
            if (wave) { StepWave(frame); return; }
            if (skill) return;
            if (recycle)
            {
                for (int i = 0; i < Mathf.Min(10, targets.Length); i++)
                {
                    targets[cursor].gameObject.SetActive(false);
                    Active--;
                    Place(cursor);
                    cursor = (cursor + 1) % targets.Length;
                }
                return;
            }

            // Keep a stable population on camera without suppressing the actual movement Update.
            // Check a staggered eighth each frame. A single hit every four frames is scripted
            // through the real damage pipeline, with no weapon/aim RNG or kill rewards.
            for (int i = frame % 8; i < targets.Length; i += 8)
            {
                Transform t = targets[i].transform;
                Vector3 p = t.position;
                if (p.y < -3.2f) t.position = new Vector3(p.x, 7.2f, 0f);
            }
            if (frame % 4 == 0) targets[(frame / 4) % targets.Length].TakeDamage(hit);
        }

        public void Dispose()
        {
            foreach (var h in bound)
                if (h != null) h.DamageResolved -= RecordHit;
            BattleWaveProgress.Reset(null);
            if (root != null)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
            Random.state = oldRandom;
        }
    }
}
