using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Clock = System.Diagnostics.Stopwatch;
using Object = UnityEngine.Object;

namespace ShootShoot.Benchmark
{
    [InitializeOnLoad]
    public static class EditorBenchmark
    {
        const string Key = "ShootShoot.Benchmark.";
        const string Template = "Assets/Settings/Scenes/URP2DSceneTemplate.unity";
        const int Seed = 12345;
        const double Ms = 1000.0;
        static readonly string[] Cases = { "Idle", "Normal", "Heavy", "Stress", "Spawn", "Skill", "Wave2_6" };
        static readonly int[] Populations = { 0, 30, 100, 200, 100, 30, 115 };
        static string folder, error;
        static int warmup, trial, repeats, sceneIndex, step, warm, remaining, frameCount, renders;
        static long started, allocated, lastTicks, lastBytes;
        static int liveAreas, spawned, hits, areas, gc, priorRenders, firstFrame;
        static int sample = -1;
        static bool running, finished, active, installed;
        static MonsterFixture monsters;
        static SkillFixture skill;
        static Camera camera;
        static RenderTexture target;
        internal static long Allocated => gcFrame.CurrentValue;
        static ProfilerRecorder gcFrame, memory, draws, batches, setPass;
        static PlayerLoopSystem previous;
        static BenchFrame[] data;
        static float oldScale, oldCapture;
        static int oldVsync, oldTarget;
        static string Scenario => Cases[sceneIndex];

        [Serializable]
        sealed class Config
        {
            public string utc, editor, platform, os, processor, gpu, api, source, startScene;
            public int memoryMiB, seed, repeats, measuredFrames, warmupFrames, waveFrames, waveWarmupFrames;
            public long allocationProbeBytes;
            public float fixedDeltaTime, timeScale, captureDeltaTime;
            public bool batch;
            public string[] scenarios;
            public int[] targetPopulations;
        }

        static EditorBenchmark() { EditorApplication.playModeStateChanged += OnMode; }

        [MenuItem("Tools/Shoot Shoot Hero/Benchmark/Run suite (5 repeats)")]
        public static void Run() => Launch(false);
        [MenuItem("Tools/Shoot Shoot Hero/Benchmark/Smoke test")]
        public static void Smoke() => Launch(true);
        [MenuItem("Tools/Shoot Shoot Hero/Benchmark/Open results")]
        public static void Results()
        {
            var path = Path.GetFullPath("Logs/ShootShootBenchmark");
            Directory.CreateDirectory(path);
            EditorUtility.RevealInFinder(path);
        }

        static void Launch(bool smoke)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(Key+"armed", false))
                throw new InvalidOperationException("Stop Play Mode before starting the benchmark.");
            var template = AssetDatabase.LoadAssetAtPath<SceneAsset>(Template);
            if (!template) throw new InvalidOperationException("Missing URP2DSceneTemplate.");
            var backend = ProjectSBackendSettings.LoadFromResources();
            if (backend && backend.IsEnabledForCurrentBuild && !backend.RequiresSuccessfulHandshakeForCurrentBuild)
                throw new InvalidOperationException("Background tester bootstrap is enabled. Refusing to issue a remote request.");
            var previousScene = EditorSceneManager.playModeStartScene;
            SessionState.SetString(Key+"previous", previousScene ? AssetDatabase.GetAssetPath(previousScene) : "");
            SessionState.SetBool(Key+"smoke", smoke);
            SessionState.SetBool(Key+"passed", false);
            SessionState.SetBool(Key+"armed", true);
            EditorSceneManager.playModeStartScene = template;
            // Let the startup asset search and delayed imports finish before reloading the domain.
            if (!Application.isBatchMode) EditorApplication.isPlaying = true;
            else
            {
                double ready = EditorApplication.timeSinceStartup + 2;
                void WaitForEditor()
                {
                    if (EditorApplication.timeSinceStartup < ready || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                    EditorApplication.update -= WaitForEditor;
                    EditorApplication.isPlaying = true;
                }
                EditorApplication.update += WaitForEditor;
            }
        }

        static void OnMode(PlayModeStateChange mode)
        {
            if (!SessionState.GetBool(Key+"armed", false)) return;
            if (mode == PlayModeStateChange.EnteredPlayMode)
            {
                try { Begin(SessionState.GetBool(Key+"smoke", false)); }
                catch (Exception e) { Finish(e.ToString()); }
            }
            else if (mode == PlayModeStateChange.ExitingPlayMode) Cleanup();
            else if (mode == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseBool(Key+"armed");
                var path = SessionState.GetString(Key+"previous", "");
                EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
                if (Application.isBatchMode) EditorApplication.Exit(SessionState.GetBool(Key+"passed", false) ? 0 : 2);
            }
        }

        static void Begin(bool smoke)
        {
            finished = false;
            error = null;
            if (SceneManager.GetActiveScene().path != Template || BackendSession.State != BackendSessionState.NotStarted)
                throw new InvalidOperationException("Expected an isolated scene without gameplay or login.");
            var now = DateTime.UtcNow;
            folder = Path.GetFullPath("Logs/ShootShootBenchmark/" + now.ToString("yyyyMMdd-HHmmss-fff") + (smoke ? "-smoke" : "-suite"));
            Directory.CreateDirectory(folder);
            oldCapture = Time.captureDeltaTime;
            oldScale = Time.timeScale;
            oldVsync = QualitySettings.vSyncCount;
            oldTarget = Application.targetFrameRate;
            running = true;
            Application.logMessageReceived += CheckLog;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Time.captureDeltaTime = 1f / 60;
            Time.timeScale = 1.5f;
            camera = Camera.main;
            if (camera == null) throw new InvalidOperationException("Missing MainCamera.");
            camera.transform.position = new Vector3(0, 2, -10);
            camera.orthographic = true;
            camera.orthographicSize = 6;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                target = new RenderTexture(540, 960, 24);
                if (!target.Create()) throw new InvalidOperationException("RenderTexture creation failed.");
                camera.targetTexture = target;
                RenderPipelineManager.endCameraRendering += CountRender;
            }
            camera.aspect = 9f/16;
            memory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            gcFrame = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            // Mono can report 0 for GC.GetAllocatedBytesForCurrentThread in this Editor.
            // Check Unity's allocation counter against a known managed allocation BEFORE sampling.
            if (!gcFrame.Valid) throw new InvalidOperationException("GC allocation counter unavailable.");
            long initial = Allocated;
            var probe = new byte[16384];
            long probeDelta = Allocated - initial;
            GC.KeepAlive(probe);
            if (probeDelta < 16384) throw new InvalidOperationException("Allocation counter did not detect the test array.");
            frameCount = smoke ? 120 : 3600;
            warmup = smoke ? 120 : 600;
            repeats = smoke ? 1 : 5;
            var config = new Config {
                utc = now.ToString("o"), editor = Application.unityVersion, platform = EditorUserBuildSettings.activeBuildTarget.ToString(),
                os = SystemInfo.operatingSystem, processor = SystemInfo.processorType, gpu = SystemInfo.graphicsDeviceName,
                api = SystemInfo.graphicsDeviceType.ToString(), memoryMiB = SystemInfo.systemMemorySize, batch = Application.isBatchMode,
                seed = Seed, repeats = repeats, measuredFrames = frameCount, warmupFrames = warmup, allocationProbeBytes = probeDelta,
                waveFrames = 800, waveWarmupFrames = 800, fixedDeltaTime = Time.fixedDeltaTime,
                timeScale = Time.timeScale, captureDeltaTime = Time.captureDeltaTime, scenarios = Cases, targetPopulations = Populations,
                source = Environment.GetEnvironmentVariable("SHOOTSHOOT_BASE") ?? "working copy", startScene = Template
            };
            File.WriteAllText(Path.Combine(folder,"environment.json"), JsonUtility.ToJson(config, true));
            Debug.Log("[SSBench] Started " + folder);
            previous = PlayerLoop.GetCurrentPlayerLoop();
            var current = previous;
            var phases = new List<PlayerLoopSystem>(current.subSystemList);
            int first = phases.FindIndex(p => p.type == typeof(UnityEngine.PlayerLoop.FixedUpdate));
            int last = phases.FindIndex(p => p.type == typeof(UnityEngine.PlayerLoop.PreLateUpdate));
            if (first < 0 || last < first) throw new InvalidOperationException("Incompatible PlayerLoop.");
            phases.Insert(last + 1, new PlayerLoopSystem { type=typeof(EndSample), updateDelegate=After });
            phases.Insert(first, new PlayerLoopSystem { type=typeof(StartSample), updateDelegate=Before });
            current.subSystemList = phases.ToArray();
            sceneIndex = -1; trial = 1; remaining = 30; sample = -1; active = false;
            PlayerLoop.SetPlayerLoop(current);
            installed = true;
        }
        struct StartSample { }
        struct EndSample { }
        static void CountRender(ScriptableRenderContext ctx, Camera cam) { if (cam == camera) renders++; }
        static void CheckLog(string text, string trace, LogType type)
        {
            if (error == null && (type == LogType.Exception || type == LogType.Assert || type == LogType.Error))
                error = text + "\n" + trace;
        }
        static long Counter(ProfilerRecorder recorder) => recorder.Valid && recorder.Count > 0 ? recorder.LastValue : -1;
        static void Before()
        {
            if (!running || finished) return;
            try
            {
                long now = Clock.GetTimestamp();
                if (error != null) { Finish(error); return; }
                if (sample >= 0)
                {
                    ref var row = ref data[sample];
                    row.intervalMs = (now-started)*Ms/Clock.Frequency;
                    row.collections = GC.CollectionCount(0)-gc;
                    row.renders = renders-priorRenders;
                    row.totalMemory = Counter(memory);
                    row.draws = Counter(draws); row.batches = Counter(batches); row.setPass = Counter(setPass);
                    sample = -1;
                }
                if (remaining > 0) { remaining--; return; }
                if (active && step == warm + data.Length)
                {
                    Complete();
                    remaining = 5;
                    return;
                }
                if (!active)
                {
                    if (++sceneIndex == Cases.Length) { sceneIndex = 0; trial++; }
                    if (trial > repeats) { PerfReport.Medians(folder, Cases, repeats); Finish(null); return; }
                    active = true;
                    bool wave = Scenario == "Wave2_6";
                    warm = wave ? 800 : warmup;
                    data = new BenchFrame[wave ? 800 : frameCount];
                    if (sceneIndex != 0) monsters = new MonsterFixture(Populations[sceneIndex], Scenario, Seed);
                    if (Scenario == "Skill") skill = new SkillFixture(monsters.Center, 5);
                    firstFrame = Time.frameCount;
                    step = 0;
                }
                if (Time.frameCount != firstFrame + step || Mathf.Abs(Time.deltaTime - .025f) > .0001f)
                    throw new InvalidOperationException($"Simulation drift at {Scenario} step={step}, frame={Time.frameCount-firstFrame}, dt={Time.deltaTime}.");
                if (step >= warm)
                {
                    sample = step-warm;
                    spawned = monsters?.Spawned ?? 0; hits = monsters?.Hits ?? 0; areas = skill?.Created ?? 0;
                    lastTicks = monsters?.SpawnTicks ?? 0; lastBytes = monsters?.SpawnBytes ?? 0;
                    priorRenders = renders; gc = GC.CollectionCount(0);
                    allocated = Allocated;
                    started = Clock.GetTimestamp();
                }
                monsters?.Step(step);
                skill?.Step(step);
                liveAreas = skill?.Active ?? 0;
                step++;
            }
            catch (Exception e) { Finish(e.ToString()); }
        }

        // This interval includes the workload driver, FixedUpdate, Update and PreLateUpdate.
        // The separately recorded start-to-start interval also includes rendering and editor overhead.
        static void After()
        {
            if (!running || finished || sample < 0) return;
            long stop = Clock.GetTimestamp();
            long bytes = Allocated - allocated;
            data[sample] = new BenchFrame {
                index=sample, loopMs=(stop-started)*Ms/Clock.Frequency, alloc=bytes,
                spawned=(monsters?.Spawned ?? 0)-spawned, hits=(monsters?.Hits ?? 0)-hits,
                active=monsters?.Active ?? 0, areas=liveAreas, casts=(skill?.Created ?? 0)-areas,
                spawnBytes=(monsters?.SpawnBytes ?? 0)-lastBytes,
                spawnMs=((monsters?.SpawnTicks ?? 0)-lastTicks)*Ms/Clock.Frequency
            };
        }

        static void Complete()
        {
            int received = data.Sum(r => r.hits);
            int created = data.Sum(r => r.spawned);
            if (BackendSession.State != BackendSessionState.NotStarted ||
                data.Any(r => r.loopMs <= 0 || r.intervalMs <= 0 || r.alloc < 0 || r.spawnBytes < 0) ||
                data.Max(r => r.active) != Populations[sceneIndex] ||
                (Scenario == "Wave2_6" && created != 115) ||
                (Scenario == "Skill" && (received == 0 || data.Any(r => r.areas != 5))) ||
                (Scenario == "Spawn" && created != 10 * data.Length) ||
                (sceneIndex >= 1 && sceneIndex <= 3 && received != data.Length/4))
                throw new InvalidOperationException($"Invalid workload: {Scenario}, hits={received}, spawned={created}, peak={data.Max(r=>r.active)}, session={BackendSession.State}");
            PerfReport.Write(folder, Scenario, trial, data);
            Debug.Log($"[SSBench] {trial}/{repeats} {Scenario} frames={data.Length} hits={received} spawned={created} renders={data.Sum(r=>r.renders)}");
            Release();
        }

        static void Release()
        {
            active = false;
            skill?.Dispose(); skill = null;
            monsters?.Dispose(); monsters = null;
        }
        static void Finish(string failure)
        {
            if (finished) return;
            finished = true;
            EditorApplication.delayCall += () =>
            {
                bool ok = failure == null;
                SessionState.SetBool(Key+"passed", ok);
                if (ok)
                {
                    File.WriteAllText(Path.Combine(folder,"complete.txt"), DateTime.UtcNow.ToString("o") + " | " + repeats + " x " + Cases.Length);
                    Debug.Log("[SSBench] Completed " + folder);
                }
                else Debug.LogError("[SSBench] " + failure);
                EditorApplication.isPlaying = false;
            };
        }
        static void Cleanup()
        {
            if (!running) return;
            running = false;
            if (installed) PlayerLoop.SetPlayerLoop(previous);
            installed = false;
            Application.logMessageReceived -= CheckLog;
            RenderPipelineManager.endCameraRendering -= CountRender;
            Time.timeScale = oldScale;
            Time.captureDeltaTime = oldCapture;
            QualitySettings.vSyncCount = oldVsync;
            Application.targetFrameRate = oldTarget;
            gcFrame.Dispose();
            memory.Dispose(); draws.Dispose(); batches.Dispose(); setPass.Dispose();
            Release();
            if (camera) camera.targetTexture = null;
            if (target) { target.Release(); Object.DestroyImmediate(target); }
        }
    }
}
