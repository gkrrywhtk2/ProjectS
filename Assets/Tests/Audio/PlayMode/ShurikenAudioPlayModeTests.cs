using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ProjectS.Audio;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class ShurikenAudioPlayModeTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly FieldInfo Instance = typeof(GameAudioService).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
    readonly List<Object> owned = new();
    GameAudioService service, previous;
    static Type GameType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
    static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Private | BindingFlags.Public).Invoke(target, args);
    T Own<T>(T value) where T : Object { owned.Add(value); return value; }

    [SetUp]
    public void Setup()
    {
        previous = GameAudioService.Instance;
        var clip = Own(AudioClip.Create("Shuriken fixture silence", 44100, 1, 44100, false));
        var bank = Own(ScriptableObject.CreateInstance<SoundBankSO>()); bank.loadOnStartup = true;
        bank.cues = new[]
        {
            Cue(SoundId.ShurikenCast, SoundGroup.Combat, SoundFamily.Cast, 2),
            Cue(SoundId.ShurikenHit, SoundGroup.Combat, SoundFamily.Impact, 3),
            Cue(SoundId.BossWarning, SoundGroup.Important, SoundFamily.None, 1)
        };
        var expanded = new List<SoundCueDefinition>(bank.cues);
        for (int id = 70; id <= 89; id++) expanded.Add(Cue((SoundId)id, SoundGroup.Combat, SoundFamily.None, 2));
        var wind = Cue(SoundId.TornadoWind, SoundGroup.Combat, SoundFamily.None, 1); wind.loop = true;
        expanded.Add(wind);
        bank.cues = expanded.ToArray();
        var config = Own(ScriptableObject.CreateInstance<AudioRuntimeConfigSO>()); config.banks = new[] { bank };
        var root = Own(new GameObject("Shuriken audio fixture")); root.SetActive(false);
        if (Object.FindFirstObjectByType<AudioListener>() == null) root.AddComponent<AudioListener>();
        service = root.AddComponent<GameAudioService>();
        var sources = new AudioSource[16];
        for (int i = 0; i < sources.Length; i++)
        {
            var child = new GameObject("voice " + i); child.transform.SetParent(root.transform);
            sources[i] = child.AddComponent<AudioSource>();
        }
        service.Initialize(config, sources, false); root.SetActive(true);
        Instance.SetValue(null, service); service.SetContext(AudioContext.Playing);

        SoundCueDefinition Cue(SoundId id, SoundGroup group, SoundFamily family, int limit) =>
            new() { id = id, clips = new[] { clip }, group = group, family = family, maxConcurrent = limit,
                cooldownSeconds = 0, allowedContexts = AudioContext.Playing };
    }

    [TearDown]
    public void Cleanup()
    {
        for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
        owned.Clear(); Instance.SetValue(null, previous);
    }

    Component Manager(int count, out Component pool)
    {
        var template = Own(new GameObject("Shuriken fixture template")); template.SetActive(false);
        var bullet = template.AddComponent(GameType("Shuriken")); Set(bullet, "createTrailOnAwake", false);
        var poolRoot = Own(new GameObject("Shuriken fixture pool")); pool = poolRoot.AddComponent(GameType("BulletsPolling"));
        var root = Own(new GameObject("Shuriken fixture manager")); root.SetActive(false);
        var manager = root.AddComponent(GameType("ShurikenRuntimeManager"));
        Set(manager, "bulletPrefab", template); Set(manager, "bulletsPolling", pool);
        Set(manager, "baseFireCount", count); Set(manager, "initialPoolSize", 0); Set(manager, "penetration", 2);
        return manager;
    }

    Component Monster()
    {
        var root = Own(new GameObject("Shuriken target")); root.SetActive(false);
        root.AddComponent<BoxCollider2D>();
        var monster = root.AddComponent(GameType("Monster_Health"));
        Set(monster, "maxHealth", 10000f); root.SetActive(true);
        return monster;
    }

    static object Damage(int skill = 0, int amount = 5) => Activator.CreateInstance(GameType("DamageContext"),
        skill, null, 10f, 10f, amount, false, false, 0f, 100f, true);

    [Test]
    public void FiveProjectilesUseOneCastAndPoolReuseDoesNotEmitExtraSounds()
    {
        var manager = Manager(5, out var pool);
        Call(manager, "Fire");
        var bullets = pool.GetComponentsInChildren(GameType("Shuriken"), true);
        Assert.That(bullets.Length, Is.EqualTo(5));
        Assert.That(service.Statistics(SoundId.ShurikenCast).Requests, Is.EqualTo(1));
        foreach (var bullet in bullets) Call(bullet, "ReturnToPool");
        Assert.That(service.Statistics(SoundId.ShurikenCast).Requests, Is.EqualTo(1));
        Call(manager, "Fire");
        Assert.That(pool.GetComponentsInChildren(GameType("Shuriken"), true).Length, Is.EqualTo(5));
        Assert.That(service.Statistics(SoundId.ShurikenCast).Requests, Is.EqualTo(2));
        service.Tick(0);
        Assert.That(service.Statistics(SoundId.ShurikenCast).Plays, Is.EqualTo(1));
    }

    [Test]
    public void ActualPiercingProjectileReportsOnlyItsThreeCommittedHits()
    {
        var manager = Manager(1, out var pool); Call(manager, "Fire");
        var bullet = pool.GetComponentsInChildren(GameType("Shuriken"), true)[0];
        // This isolated manager has no player stats; supply a resolved, nonzero attack.
        Set(bullet, "damageContext", Damage());
        for (int i = 0; i < 3; i++)
        {
            var monster = Monster();
            Call(bullet, "TryImpact", monster.GetComponent<Collider2D>());
            Assert.That((float)monster.GetType().GetProperty("CurrentHealth").GetValue(monster), Is.LessThan(10000f));
        }
        Assert.That(bullet.gameObject.activeSelf, Is.False);
        Assert.That(service.Statistics(SoundId.ShurikenHit).Requests, Is.EqualTo(3));
        service.Tick(0);
        Assert.That(service.Statistics(SoundId.ShurikenHit).Plays, Is.EqualTo(1));
    }

    [Test]
    public void ThirtyCommittedHitsBecomeOneSoundAndLeaveWarningCapacity()
    {
        var monster = Monster(); var damage = Damage();
        for (int i = 0; i < 30; i++) Call(monster, "TakeDamage", damage);
        service.Tick(0);
        Assert.That(service.Statistics(SoundId.ShurikenHit).Requests, Is.EqualTo(30));
        Assert.That(service.Statistics(SoundId.ShurikenHit).Plays, Is.EqualTo(1));
        Assert.That(service.Statistics(SoundId.ShurikenHit).Coalesced, Is.EqualTo(29));
        Assert.That(service.TryPlay(SoundId.BossWarning), Is.True);
        Assert.That(service.GetComponentsInChildren<AudioSource>().Length, Is.EqualTo(16));
    }

    [Test]
    public void ZeroDamageInvulnerableDeadAndOtherSkillsDoNotEmitShurikenHits()
    {
        var monster = Monster();
        Call(monster, "TakeDamage", Damage(0, 0));
        Set(monster, "canTakeDamage", false); Call(monster, "TakeDamage", Damage());
        Set(monster, "canTakeDamage", true); Set(monster, "isDead", true); Call(monster, "TakeDamage", Damage());
        Set(monster, "isDead", false); Call(monster, "TakeDamage", Damage(3));
        service.Tick(0);
        Assert.That(service.Statistics(SoundId.ShurikenHit).Requests, Is.Zero);
    }

    [Test]
    public void ScoreBossReportsHitAlthoughHealthDoesNotDecrease()
    {
        var monster = Monster(); Set(monster, "isFixedBoss", true);
        float before = (float)monster.GetType().GetProperty("CurrentHealth").GetValue(monster);
        Call(monster, "TakeDamage", Damage()); service.Tick(0);
        Assert.That(monster.GetType().GetProperty("CurrentHealth").GetValue(monster), Is.EqualTo(before));
        Assert.That(service.Statistics(SoundId.ShurikenHit).Plays, Is.EqualTo(1));
    }

    [Test]
    public void LethalHitReportsBeforeDeactivationAndCannotReplayOnDeadTarget()
    {
        var monster = Monster(); Set(monster, "nowHealth", 1f);
        Call(monster, "TakeDamage", Damage()); Call(monster, "TakeDamage", Damage());
        service.Tick(0);
        Assert.That(monster.GetType().GetProperty("IsDead").GetValue(monster), Is.True);
        Assert.That(service.Statistics(SoundId.ShurikenHit).Requests, Is.EqualTo(1));
        Assert.That(service.Statistics(SoundId.ShurikenHit).Plays, Is.EqualTo(1));
    }

    [TestCase(AudioContext.Lobby)] [TestCase(AudioContext.Entry)]
    [TestCase(AudioContext.Paused)] [TestCase(AudioContext.Result)]
    public void RequestsOutsideCombatAreDiscardedInsteadOfReplayed(AudioContext context)
    {
        service.SetContext(context);
        var monster = Monster(); Call(monster, "TakeDamage", Damage());
        service.SetContext(AudioContext.Playing); service.Tick(0);
        Assert.That(service.Statistics(SoundId.ShurikenHit).Plays, Is.Zero);
        Call(monster, "TakeDamage", Damage()); service.Tick(0);
        Assert.That(service.Statistics(SoundId.ShurikenHit).Plays, Is.EqualTo(1));
    }

    [Test]
    public void MuteAndSessionResetDiscardUnplayedHits()
    {
        var monster = Monster();
        service.Settings.SetSfxEnabled(false); Call(monster, "TakeDamage", Damage());
        service.Settings.SetSfxEnabled(true); service.Tick(0);
        Assert.That(service.Statistics(SoundId.ShurikenHit).Plays, Is.Zero);
        Call(monster, "TakeDamage", Damage()); service.ResetSession(); service.Tick(0);
        Assert.That(service.Statistics(SoundId.ShurikenHit).Plays, Is.Zero);
        Call(monster, "TakeDamage", Damage()); service.Tick(0);
        Assert.That(service.Statistics(SoundId.ShurikenHit).Plays, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator CommittedHitReachesPlaybackThroughTheRealPlayerLoop()
    {
        var monster = Monster(); Call(monster, "TakeDamage", Damage());
        yield return null; yield return null;
        Assert.That(service.Statistics(SoundId.ShurikenHit).Plays, Is.EqualTo(1));
    }

#if UNITY_EDITOR
    [UnityTest]
    public IEnumerator ShippedBankLoadsGeneratedPcmAndAlternatesRealCastVariants()
    {
        var prefab = Resources.Load<GameObject>(GameAudioService.ResourcePath);
        var authored = prefab.GetComponent<GameAudioService>();
        var configuration = (AudioRuntimeConfigSO)typeof(GameAudioService).GetField("configuration", Private).GetValue(authored);
        SoundBankSO combat = null;
        foreach (var bank in configuration.banks)
            foreach (var cue in bank.cues) if (cue.id == SoundId.ShurikenCast) combat = bank;
        Assert.That(combat, Is.Not.Null);
        var root = Own(new GameObject("Actual Shuriken catalog playback")); root.SetActive(false);
        var actual = root.AddComponent<GameAudioService>();
        var sources = new AudioSource[16];
        for (int i = 0; i < sources.Length; i++)
        {
            var child = new GameObject("voice " + i); child.transform.SetParent(root.transform);
            sources[i] = child.AddComponent<AudioSource>();
        }
        actual.Initialize(configuration, sources, false); root.SetActive(true);
        Instance.SetValue(null, actual);
        using (var lease = actual.AcquireBank(combat))
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 10;
            while (!lease.IsReady && !lease.HasFailed && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(lease.IsReady, Is.True);
            actual.SetContext(AudioContext.Playing);
            AudioClip first = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Assert.That(actual.TryPlay(SoundId.ShurikenCast), Is.True);
                AudioClip played = null;
                for (int slot = 8; slot < 16; slot++)
                    if (actual.VoiceInfo(slot).Active) played = actual.VoiceInfo(slot).Clip;
                Assert.That(played, Is.Not.Null);
                StringAssert.StartsWith("Shuriken_Cast_", played.name);
                Assert.That(played.loadState, Is.EqualTo(AudioDataLoadState.Loaded));
                if (attempt == 0) first = played;
                else Assert.That(played, Is.Not.SameAs(first));
                actual.StopAll(); yield return new WaitForSecondsRealtime(.14f);
            }
            var monster = Monster(); Call(monster, "TakeDamage", Damage()); actual.Tick(0);
            Assert.That(actual.Statistics(SoundId.ShurikenHit).Plays, Is.EqualTo(1));
            AudioClip impact = null;
            for (int slot = 8; slot < 16; slot++)
                if (actual.VoiceInfo(slot).Active) impact = actual.VoiceInfo(slot).Clip;
            Assert.That(impact, Is.Not.Null); StringAssert.StartsWith("Shuriken_Hit_", impact.name);
        }
    }
#endif

    [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)] [TestCase(5)]
    [TestCase(6)] [TestCase(7)] [TestCase(8)] [TestCase(9)]
    public void OtherSkillsMapTheirCastAndCommittedDamageToDistinctIds(int skill)
    {
        GameType("SkillAudioFeedback").GetMethod("ReportCast").Invoke(null, new object[] { skill });
        var monster = Monster(); Call(monster, "TakeDamage", Damage(skill)); service.Tick(0);
        Assert.That(service.Statistics((SoundId)(70 + (skill - 1) * 2)).Plays, Is.EqualTo(1));
        Assert.That(service.Statistics((SoundId)(71 + (skill - 1) * 2)).Plays, Is.EqualTo(1));
        Assert.That(service.Statistics(SoundId.ShurikenHit).Requests, Is.Zero);
    }

#if UNITY_EDITOR
    [UnityTest]
    public IEnumerator ActualStageMusicPreloadsOnlySelectedTrackAndKeepsPausePosition()
    {
        var authored = Resources.Load<GameObject>(GameAudioService.ResourcePath).GetComponent<GameAudioService>();
        var configuration = (AudioRuntimeConfigSO)typeof(GameAudioService).GetField("configuration", Private).GetValue(authored);
        var root = Own(new GameObject("Actual stage music fixture")); root.SetActive(false);
        var actual = root.AddComponent<GameAudioService>(); var sources = new AudioSource[16];
        for (int i = 0; i < 16; i++) { var child = new GameObject("voice"); child.transform.SetParent(root.transform); sources[i] = child.AddComponent<AudioSource>(); }
        actual.Initialize(configuration, sources, false); root.SetActive(true); Instance.SetValue(null, actual);
        var routing = GameType("StageMusicRouting");
        Action<SoundId> select = id => routing.GetMethod("SelectMusic").Invoke(null, new object[] { id });
        Action refresh = () => routing.GetMethod("Refresh").Invoke(null, new object[] { actual });
        try
        {
            actual.SetContext(AudioContext.Entry); select(SoundId.CombatMusic); refresh();
            int ready = 0;
            for (int i = 0; i < actual.BankCount; i++) if (actual.GetBank(i).cues[0].group == SoundGroup.Music && actual.BankReferences(i) > 0) ready++;
            Assert.That(ready, Is.EqualTo(1));
            Assert.That(actual.Statistics(SoundId.CombatMusic).Plays, Is.Zero);
            actual.SetContext(AudioContext.Playing);
            foreach (var id in new[] { SoundId.CombatMusic, SoundId.BossMusic })
            {
                select(id); double deadline = Time.realtimeSinceStartupAsDouble + 10;
                while (actual.Statistics(id).Plays == 0 && Time.realtimeSinceStartupAsDouble < deadline) { refresh(); yield return null; }
                Assert.That(actual.Statistics(id).Plays, Is.EqualTo(1), id.ToString());
                refresh(); Assert.That(actual.Statistics(id).Plays, Is.EqualTo(1));
                yield return new WaitForSecondsRealtime(.65f); refresh();
                int leased = 0, playing = 0;
                for (int i = 0; i < actual.BankCount; i++) if (actual.GetBank(i).cues[0].group == SoundGroup.Music && actual.BankReferences(i) > 0) leased++;
                for (int i = 0; i < 2; i++) if (actual.VoiceInfo(i).Active) playing++;
                Assert.That(leased, Is.EqualTo(1)); Assert.That(playing, Is.EqualTo(1));
            }
            actual.SetContext(AudioContext.Paused); refresh(); actual.SetContext(AudioContext.Playing); refresh();
            Assert.That(actual.Statistics(SoundId.BossMusic).Plays, Is.EqualTo(1));
            actual.SetContext(AudioContext.Result); refresh();
            Assert.That(actual.VoiceInfo(0).Active || actual.VoiceInfo(1).Active, Is.False);
            for (int frame = 0; frame < 5; frame++) { refresh(); yield return null; }
            Assert.That(actual.Statistics(SoundId.BossMusic).Plays, Is.EqualTo(1), "Result must not restart the combat track.");
            actual.SetContext(AudioContext.Lobby); refresh();
            double lobbyDeadline = Time.realtimeSinceStartupAsDouble + 10;
            while (actual.Statistics(SoundId.LobbyMusic).Plays == 0 && Time.realtimeSinceStartupAsDouble < lobbyDeadline) { refresh(); yield return null; }
            Assert.That(actual.Statistics(SoundId.LobbyMusic).Plays, Is.EqualTo(1));
            yield return new WaitForSecondsRealtime(.65f); refresh();
            Assert.That(actual.ActiveVoiceCount, Is.EqualTo(1));
            for (int i = 0; i < actual.BankCount; i++) if (actual.GetBank(i).cues[0].group == SoundGroup.Music && actual.GetBank(i).cues[0].id != SoundId.LobbyMusic) Assert.That(actual.BankReferences(i), Is.Zero);
            for (int i = 0; i < 30; i++) refresh();
            Assert.That(actual.Statistics(SoundId.LobbyMusic).Plays, Is.EqualTo(1));
            actual.Settings.SetMusicVolume(0); refresh(); Assert.That(actual.ActiveVoiceCount, Is.Zero);
            actual.Settings.SetMusicVolume(1);
            double unmuteDeadline = Time.realtimeSinceStartupAsDouble + 10;
            while (actual.ActiveVoiceCount == 0 && Time.realtimeSinceStartupAsDouble < unmuteDeadline) { refresh(); yield return null; }
            Assert.That(actual.ActiveVoiceCount, Is.EqualTo(1));
            actual.ResetSession(); actual.SetContext(AudioContext.Entry); select(SoundId.CombatMusic); refresh();
            actual.SetContext(AudioContext.Playing);
            double reentryDeadline = Time.realtimeSinceStartupAsDouble + 10;
            while (actual.Statistics(SoundId.CombatMusic).Plays < 2 && Time.realtimeSinceStartupAsDouble < reentryDeadline) { refresh(); yield return null; }
            Assert.That(actual.Statistics(SoundId.CombatMusic).Plays, Is.EqualTo(2));
            refresh(); Assert.That(actual.Statistics(SoundId.CombatMusic).Plays, Is.EqualTo(2));
            actual.SetContext(AudioContext.Lobby); refresh();
            double secondLobbyDeadline = Time.realtimeSinceStartupAsDouble + 10;
            while (actual.Statistics(SoundId.LobbyMusic).Plays < 3 && Time.realtimeSinceStartupAsDouble < secondLobbyDeadline) { refresh(); yield return null; }
            Assert.That(actual.Statistics(SoundId.LobbyMusic).Plays, Is.EqualTo(3));
            actual.SetContext(AudioContext.Title); refresh();
            double titleDeadline = Time.realtimeSinceStartupAsDouble + 10;
            while (actual.Statistics(SoundId.TitleMusic).Plays == 0 && Time.realtimeSinceStartupAsDouble < titleDeadline) { refresh(); yield return null; }
            Assert.That(actual.Statistics(SoundId.TitleMusic).Plays, Is.EqualTo(1));
            Assert.That(actual.Statistics(SoundId.LobbyMusic).Plays, Is.EqualTo(3));
            actual.SetContext(AudioContext.None); refresh(); Assert.That(actual.ActiveVoiceCount, Is.Zero);
            var bridge = root.AddComponent(GameType("AudioStateBridge"));
            yield return null; yield return null;
            Assert.That(actual.ActiveVoiceCount, Is.Zero, "A scene without a GameState owner is not a music lobby.");
            var titleScene = UnityEngine.SceneManagement.SceneManager.CreateScene("BackendStartup");
            bridge.GetType().GetMethod("BindScene").Invoke(bridge, new object[] { titleScene });
            refresh();
            Assert.That(actual.Context, Is.EqualTo(AudioContext.None), "A startup scene without a revealed title stays silent.");
            Assert.That(actual.ActiveVoiceCount, Is.Zero);
            yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(titleScene);
        }
        finally { routing.GetMethod("Release").Invoke(null, new object[] { actual }); routing.GetMethod("SelectMusic").Invoke(null, new object[] { SoundId.None }); }
    }
#endif

    [UnityTest]
    public IEnumerator TornadoWindIsSharedAndStopsAfterTheLastOwner()
    {
        var wind = GameType("TornadoWindAudio");
        Action<string, Component> owner = (method, c) => wind.GetMethod(method).Invoke(null, new object[] { c });
        Action refresh = () => wind.GetMethod("Refresh").Invoke(null, new object[] { service });
        var one = Own(new GameObject("tornado one")).transform;
        var two = Own(new GameObject("tornado two")).transform;
        owner("Register", one); owner("Register", two); refresh();
        Assert.That(service.ActiveVoiceCount, Is.EqualTo(1));
        owner("Unregister", one); refresh(); Assert.That(service.ActiveVoiceCount, Is.EqualTo(1));
        service.SetContext(AudioContext.Paused); refresh(); Assert.That(service.ActiveVoiceCount, Is.EqualTo(1));
        service.SetContext(AudioContext.Playing); service.Settings.SetSfxVolume(0); refresh(); Assert.That(service.ActiveVoiceCount, Is.Zero);
        service.Settings.SetSfxVolume(1); yield return new WaitForSecondsRealtime(.3f); refresh();
        Assert.That(service.ActiveVoiceCount, Is.EqualTo(1));
        owner("Unregister", two); refresh(); Assert.That(service.ActiveVoiceCount, Is.Zero);
    }

#if UNITY_EDITOR
    [UnityTest]
    public IEnumerator BossMenuUsesSharedTrackAndReturnsToLobbyWithoutDuplicateVoices()
    {
        var authored = Resources.Load<GameObject>(GameAudioService.ResourcePath).GetComponent<GameAudioService>();
        var configuration = (AudioRuntimeConfigSO)typeof(GameAudioService).GetField("configuration", Private).GetValue(authored);
        var root = Own(new GameObject("Boss menu music fixture")); root.SetActive(false);
        var actual = root.AddComponent<GameAudioService>(); var sources = new AudioSource[16];
        for (int i = 0; i < 16; i++) { var child = new GameObject("voice"); child.transform.SetParent(root.transform); sources[i] = child.AddComponent<AudioSource>(); }
        actual.Initialize(configuration, sources, false); root.SetActive(true); Instance.SetValue(null, actual);
        var routing = GameType("StageMusicRouting");
        Action refresh = () => routing.GetMethod("Refresh").Invoke(null, new object[] { actual });
        var pageRoot = Own(new GameObject("Boss entry view fixture")); pageRoot.SetActive(false);
        var page = pageRoot.AddComponent(GameType("BossStageEntryView"));
        Action show = () => page.GetType().GetMethod("Show").Invoke(page, null);
        Action hide = () => page.GetType().GetMethod("Hide").Invoke(page, null);
        IEnumerator WaitMusic(SoundId id)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 10;
            bool found = false;
            do
            {
                refresh(); found = false;
                for (int i = 0; i < 2; i++) if (actual.VoiceInfo(i).Active && actual.VoiceInfo(i).Id == id) found = true;
                if (!found) yield return null;
            } while (!found && Time.realtimeSinceStartupAsDouble < deadline);
            Assert.That(found, Is.True, id.ToString());
            yield return new WaitForSecondsRealtime(.65f); refresh();
            Assert.That(actual.ActiveVoiceCount, Is.EqualTo(1));
        }
        try
        {
            actual.SetContext(AudioContext.Lobby); yield return WaitMusic(SoundId.LobbyMusic);
            // A muted preview can preload, but closing must dispose that pending bank.
            actual.Settings.SetMusicVolume(0); show(); refresh(); hide(); refresh();
            for (int i = 0; i < actual.BankCount; i++) if (actual.GetBank(i).name == "CombatMusic") Assert.That(actual.BankReferences(i), Is.Zero);
            actual.Settings.SetMusicVolume(1); yield return WaitMusic(SoundId.LobbyMusic);
            show(); yield return WaitMusic(SoundId.CombatMusic);
            long menuPlays = actual.Statistics(SoundId.CombatMusic).Plays;
            show(); for (int i = 0; i < 30; i++) refresh();
            Assert.That(actual.Statistics(SoundId.CombatMusic).Plays, Is.EqualTo(menuPlays)); Assert.That(actual.ActiveVoiceCount, Is.EqualTo(1));
            actual.Settings.SetMusicVolume(0); refresh(); Assert.That(actual.ActiveVoiceCount, Is.Zero);
            actual.Settings.SetMusicVolume(1); yield return WaitMusic(SoundId.CombatMusic);
            // Disabling the parent/page releases the override without relying on Hide().
            pageRoot.SetActive(false); yield return WaitMusic(SoundId.LobbyMusic);
            for (int i = 0; i < actual.BankCount; i++) if (actual.GetBank(i).name == "CombatMusic") Assert.That(actual.BankReferences(i), Is.Zero);
            show(); yield return WaitMusic(SoundId.CombatMusic);
            long plays = actual.Statistics(SoundId.CombatMusic).Plays;
            routing.GetMethod("SelectMusic").Invoke(null, new object[] { SoundId.CombatMusic });
            actual.SetContext(AudioContext.Playing); hide(); refresh();
            Assert.That(actual.Statistics(SoundId.CombatMusic).Plays, Is.EqualTo(plays));
        }
        finally { hide(); routing.GetMethod("Release").Invoke(null, new object[] { actual }); routing.GetMethod("SelectMusic").Invoke(null, new object[] { SoundId.None }); }
    }
#endif

    [Test]
    public void WarmedSkillReportingAddsNoManagedAllocations()
    {
        var type = GameType("SkillAudioFeedback");
        var cast = (Action<int>)Delegate.CreateDelegate(typeof(Action<int>), type.GetMethod("ReportCast"));
        var hit = (Action<int, float>)Delegate.CreateDelegate(typeof(Action<int, float>), type.GetMethod("ReportAppliedDamage"));
        for (int i = 0; i < 64; i++) { cast(0); hit(0, 5); service.Tick(0); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) { cast(0); hit(0, 5); service.Tick(0); }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Directory.CreateDirectory("Logs/Audio");
        File.WriteAllText("Logs/Audio/shuriken-reporting-allocation.txt", "1000 warmed cast + hit reports / Tick: " + allocated + " bytes. Excludes projectile, damage, visuals and full-frame costs.\n");
        Assert.That(allocated, Is.Zero);
    }
}
