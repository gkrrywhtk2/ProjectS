using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using ProjectS.Audio;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class AudioRuntimePlayModeTests
{
    readonly List<Object> owned = new();
    GameAudioService service;
    SoundBankSO common, extra;
    AudioClip clip;
    AudioRuntimeConfigSO config;
    float timeScale;
    T Own<T>(T item) where T : Object { owned.Add(item); return item; }
    [SetUp] public void Setup()
    {
        timeScale = Time.timeScale;
        clip = Own(AudioClip.Create("Audio test silence", 32000, 1, 8000, false));
        common = Own(ScriptableObject.CreateInstance<SoundBankSO>()); common.loadOnStartup = true;
        common.cues = new[] {
            Cue(SoundId.UiConfirm), Cue(SoundId.UiTab), Cue(SoundId.UiToggle), Cue(SoundId.UiPopupOpen), Cue(SoundId.UiPopupClose),
            Cue(SoundId.UiDenied), Cue(SoundId.RewardClaim), Cue(SoundId.ItemAcquired), Cue(SoundId.PurchaseSuccess), Cue(SoundId.UpgradeSuccess),
            Cue(SoundId.PlayerLevelUp, SoundGroup.Important),
            Cue(SoundId.BossWarning, SoundGroup.Important), Cue(SoundId.StageClear, SoundGroup.Important),
            Cue(SoundId.HitSmall, SoundGroup.Combat, SoundFamily.Impact), Cue(SoundId.KillSmall, SoundGroup.Combat, SoundFamily.Kill),
            Cue(SoundId.SkillCast, SoundGroup.Combat, SoundFamily.Cast), Cue(SoundId.BoxDamage, SoundGroup.Combat, SoundFamily.BoxDamage),
            Cue(SoundId.SkillLoop, SoundGroup.Combat), Cue(SoundId.LobbyMusic, SoundGroup.Music),
            Cue(SoundId.CombatMusic, SoundGroup.Music), Cue(SoundId.BossMusic, SoundGroup.Music)
        };
        common.cues[0].clips = new[] { clip, Own(AudioClip.Create("Alternate audio test silence", 32000, 1, 8000, false)) };
        extra = Own(ScriptableObject.CreateInstance<SoundBankSO>()); extra.cues = new[] { Cue(SoundId.UiBack) };
        config = Own(ScriptableObject.CreateInstance<AudioRuntimeConfigSO>()); config.banks = new[] { common, extra };
        var root = Own(new GameObject("Isolated audio validation")); root.SetActive(false);
        service = root.AddComponent<GameAudioService>(); var sources = new AudioSource[AudioLimits.VoiceCount];
        for (int i = 0; i < sources.Length; i++) { var child = new GameObject("voice " + i); child.transform.SetParent(root.transform); sources[i] = child.AddComponent<AudioSource>(); }
        if (Object.FindFirstObjectByType<AudioListener>() == null) root.AddComponent<AudioListener>();
        service.Initialize(config, sources, false); root.SetActive(true);
        service.SetContext(AudioContext.Playing);
    }
    SoundCueDefinition Cue(SoundId id, SoundGroup group = SoundGroup.UI, SoundFamily family = SoundFamily.None)
    { return new SoundCueDefinition { id = id, group = group, family = family, clips = new[] { clip }, cooldownSeconds = id == SoundId.UiTab ? .05f : 0,
        maxConcurrent = AudioLimits.Count(group), loop = group == SoundGroup.Music || id == SoundId.SkillLoop, priority = group == SoundGroup.Important ? 16 : 128 }; }
    [TearDown] public void Cleanup()
    {
        Time.timeScale = timeScale;
        for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
        owned.Clear();
    }
    [Test] public void FixedPoolKeepsWarningSlotsAvailableDuringUiAndCombatBursts()
    {
        for (int i = 0; i < 100; i++) { service.TryPlay(SoundId.UiConfirm); service.TryPlay(SoundId.HitSmall); }
        Assert.That(service.TryPlay(SoundId.BossWarning), Is.True);
        Assert.That(service.ActiveVoiceCount, Is.LessThanOrEqualTo(14));
        Assert.That(service.GetComponentsInChildren<AudioSource>().Length, Is.EqualTo(16));
        int ui = 0, combat = 0;
        for (int i = 0; i < 16; i++) { var voice = service.VoiceInfo(i); if (!voice.Active) continue; if (voice.Group == SoundGroup.UI) ui++; if (voice.Group == SoundGroup.Combat) combat++; }
        Assert.That(ui, Is.EqualTo(4)); Assert.That(combat, Is.EqualTo(3));
    }
    [Test] public void ThirtyImpactsInOneFrameBecomeOnePlayback()
    {
        for (int i = 0; i < 30; i++) service.ReportImpact(SoundId.HitSmall, .5f);
        service.Tick(0);
        Assert.That(service.Statistics(SoundId.HitSmall).Requests, Is.EqualTo(30));
        Assert.That(service.Statistics(SoundId.HitSmall).Plays, Is.EqualTo(1));
        Assert.That(service.Statistics(SoundId.HitSmall).Coalesced, Is.EqualTo(29));
    }
    [Test] public void TokenBucketLimitsDifferentCombatFamiliesTogether()
    {
        Assert.That(service.TryPlay(SoundId.HitSmall), Is.True); Assert.That(service.TryPlay(SoundId.KillSmall), Is.True);
        Assert.That(service.TryPlay(SoundId.SkillCast), Is.True); Assert.That(service.TryPlay(SoundId.BoxDamage), Is.False);
        Assert.That(service.DropCount(AudioDropReason.Limit), Is.GreaterThan(0));
    }
    [TestCase(AudioContext.Lobby)] [TestCase(AudioContext.Entry)] [TestCase(AudioContext.Paused)] [TestCase(AudioContext.Result)]
    public void CombatIsSilentOutsidePlayingWhileUiRemainsUsable(AudioContext context)
    {
        service.ReportImpact(SoundId.HitSmall); service.SetContext(context); service.Tick(0);
        Assert.That(service.TryPlay(SoundId.HitSmall), Is.False); Assert.That(service.TryPlay(SoundId.UiConfirm), Is.True);
        Assert.That(service.Statistics(SoundId.HitSmall).Plays, Is.Zero);
    }
    [Test] public void ReturnedSlotGenerationProtectsNewPlaybackFromOldHandle()
    {
        service.TryPlay(SoundId.UiConfirm, out var previous); service.Stop(previous);
        service.TryPlay(SoundId.UiConfirm, out var current); service.Stop(previous);
        Assert.That(service.IsAlive(previous), Is.False); Assert.That(service.IsAlive(current), Is.True);
    }
    [Test] public void PresentationTokenDeduplicationResetsWithSession()
    {
        Assert.That(service.PlayPresentation(SoundId.StageClear, 12), Is.True);
        Assert.That(service.PlayPresentation(SoundId.StageClear, 12), Is.False);
        service.ResetSession(); Assert.That(service.PlayPresentation(SoundId.StageClear, 12), Is.True);
    }
    [Test] public void SuccessfulOutcomeReplacesGenericClickRegardlessOfCallbackOrder()
    {
        service.QueueUiFeedback(SoundId.UiConfirm);
        service.QueueUiFeedback(SoundId.PurchaseSuccess, 100);
        service.QueueUiFeedback(SoundId.UiPopupClose);
        service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.UiConfirm).Plays, Is.Zero);
        Assert.That(service.Statistics(SoundId.UiPopupClose).Plays, Is.Zero);
        Assert.That(service.Statistics(SoundId.PurchaseSuccess).Plays, Is.EqualTo(1));
        service.QueueUiFeedback(SoundId.UpgradeSuccess, 101);
        service.QueueUiFeedback(SoundId.UiConfirm);
        service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.UpgradeSuccess).Plays, Is.EqualTo(1));
    }
    [Test] public void RepeatedPresentationAndManyCardsProduceOneSound()
    {
        for (int i = 0; i < 30; i++) service.QueueUiFeedback(SoundId.ItemAcquired, 123);
        service.FlushUiFeedback();
        service.QueueUiFeedback(SoundId.ItemAcquired, 123); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.ItemAcquired).Plays, Is.EqualTo(1));
        Assert.That(service.DropCount(AudioDropReason.Duplicate), Is.GreaterThan(0));
    }
    [Test] public void CoalescedAndMutedReceiptsNeverReplayWhenTheViewIsShownAgain()
    {
        service.QueueUiFeedback(SoundId.RewardClaim, 500);
        service.QueueUiFeedback(SoundId.PlayerLevelUp, 501); service.FlushUiFeedback();
        service.QueueUiFeedback(SoundId.RewardClaim, 500); service.FlushUiFeedback();
        service.Settings.SetSfxEnabled(false); service.QueueUiFeedback(SoundId.RewardClaim, 502);
        service.Settings.SetSfxEnabled(true); service.QueueUiFeedback(SoundId.RewardClaim, 502); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.RewardClaim).Plays, Is.Zero);
        Assert.That(service.Statistics(SoundId.PlayerLevelUp).Plays, Is.EqualTo(1));
    }
    [Test] public void MuteSuspensionAndSessionResetDiscardQueuedFeedback()
    {
        service.QueueUiFeedback(SoundId.RewardClaim, 1);
        service.Settings.SetSfxEnabled(false); service.Settings.SetSfxEnabled(true); service.FlushUiFeedback();
        service.QueueUiFeedback(SoundId.RewardClaim, 2);
        var suspension = service.AcquireSuspension(); suspension.Dispose(); service.FlushUiFeedback();
        uint before = service.SessionVersion;
        service.QueueUiFeedback(SoundId.RewardClaim, 3); service.ResetSession(); service.FlushUiFeedback();
        Assert.That(service.SessionVersion, Is.Not.EqualTo(before));
        Assert.That(service.Statistics(SoundId.RewardClaim).Plays, Is.Zero);
    }
    [Test] public void WarmedUiArbitrationAllocatesNoManagedMemory()
    {
        for (int i = 0; i < 64; i++) { service.QueueUiFeedback(SoundId.UiConfirm); service.FlushUiFeedback(); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) { service.QueueUiFeedback(SoundId.UiConfirm); service.QueueUiFeedback(SoundId.UpgradeSuccess, 900); service.FlushUiFeedback(); }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Directory.CreateDirectory("Logs/Audio"); File.WriteAllText("Logs/Audio/ui-path-allocation.txt", "Iterations 1000; managed allocated bytes " + allocated + "\n");
        Assert.That(allocated, Is.Zero);
    }
    [UnityTest] public IEnumerator UiFeedbackFlushesOnceInTheRealPlayerLoop()
    {
        service.QueueUiFeedback(SoundId.UiConfirm);
        service.QueueUiFeedback(SoundId.PlayerLevelUp, 42);
        yield return null; yield return null;
        Assert.That(service.Statistics(SoundId.UiConfirm).Plays, Is.Zero);
        Assert.That(service.Statistics(SoundId.PlayerLevelUp).Plays, Is.EqualTo(1));
        service.QueueUiFeedback(SoundId.PlayerLevelUp, 42);
        yield return null; yield return null;
        Assert.That(service.Statistics(SoundId.PlayerLevelUp).Plays, Is.EqualTo(1));
    }
    [Test] public void PausedLoopRetainsItsSlotAndStopsWhenOwnerIsDisabled()
    {
        var owner = Own(new GameObject("loop owner"));
        var handle = service.StartLoop(SoundId.SkillLoop, owner.transform);
        Assert.That(service.IsAlive(handle), Is.True);
        service.SetContext(AudioContext.Paused); service.Tick(0);
        Assert.That(service.IsAlive(handle), Is.True); Assert.That(service.VoiceInfo(handle.Slot).Paused, Is.True);
        service.SetContext(AudioContext.Playing); Assert.That(service.VoiceInfo(handle.Slot).Paused, Is.False);
        owner.SetActive(false); service.Tick(0); Assert.That(service.IsAlive(handle), Is.False);
    }
    [Test] public void SfxMuteStopsEffectsButKeepsMusicAndNeverReplaysOldEffects()
    {
        service.TryPlay(SoundId.UiConfirm, out var effect); service.TryPlay(SoundId.LobbyMusic, out var music);
        service.Settings.SetSfxEnabled(false);
        Assert.That(service.IsAlive(effect), Is.False); Assert.That(service.IsAlive(music), Is.True);
        Assert.That(service.TryPlay(SoundId.UiConfirm), Is.False);
        service.Settings.SetSfxEnabled(true); Assert.That(service.IsAlive(effect), Is.False);
    }
    [Test] public void NestedSuspensionsDoNotPrematurelyResumeOrReplayOneShots()
    {
        service.TryPlay(SoundId.LobbyMusic, out var music); service.TryPlay(SoundId.UiConfirm, out var effect);
        var first = service.AcquireSuspension(); var second = service.AcquireSuspension();
        first.Dispose(); first.Dispose(); Assert.That(service.IsSuspended, Is.True);
        Assert.That(service.IsAlive(effect), Is.False); Assert.That(service.VoiceInfo(music.Slot).Paused, Is.True);
        second.Dispose(); Assert.That(service.IsSuspended, Is.False); Assert.That(service.VoiceInfo(music.Slot).Paused, Is.False);
    }
    [Test] public void LobbyDuckFadesOnlyMusicAndReleasesToTheLatestUserVolume()
    {
        service.SetContext(AudioContext.Lobby);
        service.Settings.SetMusicVolume(.6f);
        Assert.That(service.TryPlay(SoundId.LobbyMusic, out var music), Is.True);
        Assert.That(service.TryPlay(SoundId.UiConfirm, out var click), Is.True);
        float Music() => service.VoiceInfo(music.Slot).Volume;
        float original = Music(), sfx = service.VoiceInfo(click.Slot).Volume;
        Time.timeScale = 0;
        using (service.AcquireLobbyMusicDuck())
        {
            service.Tick(.15f);
            Assert.That(Music(), Is.EqualTo(original * .85f).Within(.0001f));
            service.Tick(.15f);
            Assert.That(Music(), Is.EqualTo(original * .7f).Within(.0001f));
            Assert.That(service.VoiceInfo(click.Slot).Volume, Is.EqualTo(sfx));
            Assert.That(service.Settings.MusicGain, Is.EqualTo(.6f));
            service.Settings.SetMusicVolume(.3f);
            Assert.That(Music(), Is.EqualTo(original * .35f).Within(.0001f));
        }
        service.Tick(.15f);
        Assert.That(Music(), Is.EqualTo(original * .425f).Within(.0001f));
        service.Tick(.15f);
        Assert.That(Music(), Is.EqualTo(original * .5f).Within(.0001f));
        Assert.That(service.Statistics(SoundId.LobbyMusic).Plays, Is.EqualTo(1));
    }
    [Test] public void LobbyDucksDoNotStackOrLeakAcrossSessionsAndContexts()
    {
        service.SetContext(AudioContext.Lobby);
        var stale = service.AcquireLobbyMusicDuck();
        service.Tick(1f);
        service.ResetSession();
        Assert.That(service.TryPlay(SoundId.LobbyMusic, out var music), Is.True);
        float full = service.RuntimeGain(SoundId.LobbyMusic);
        Assert.That(service.VoiceInfo(music.Slot).Volume, Is.EqualTo(full));
        var first = service.AcquireLobbyMusicDuck();
        var second = service.AcquireLobbyMusicDuck();
        service.Tick(1f);
        Assert.That(service.VoiceInfo(music.Slot).Volume, Is.EqualTo(full * .7f).Within(.0001f));
        stale.Dispose();
        first.Dispose();
        first.Dispose();
        service.Tick(1f);
        Assert.That(service.VoiceInfo(music.Slot).Volume, Is.EqualTo(full * .7f).Within(.0001f));
        service.SetContext(AudioContext.Playing);
        service.Tick(1f);
        Assert.That(service.VoiceInfo(music.Slot).Volume, Is.EqualTo(full));
        second.Dispose();
        service.SetContext(AudioContext.Lobby);
        service.Tick(1f);
        Assert.That(service.VoiceInfo(music.Slot).Volume, Is.EqualTo(full));
    }
    [Test] public void LobbyMusicPauseSurvivesInterruptionsAndDoesNotOverrideMusicSettings()
    {
        service.SetContext(AudioContext.Lobby);
        service.TryPlay(SoundId.LobbyMusic, out var music);
        var pause = service.AcquireLobbyMusicPause();
        service.SetExternalSuspended(true);
        service.SetExternalSuspended(false);
        Assert.That(service.VoiceInfo(music.Slot).Paused, Is.True);
        Assert.That(service.TryPlay(SoundId.CombatMusic), Is.False);
        service.SetExternalSuspended(true);
        pause.Dispose();
        Assert.That(service.VoiceInfo(music.Slot).Paused, Is.True);
        service.SetExternalSuspended(false);
        Assert.That(service.VoiceInfo(music.Slot).Paused, Is.False);

        using (service.AcquireLobbyMusicPause())
            service.Settings.SetMusicEnabled(false);
        Assert.That(service.ActiveVoiceCount, Is.Zero);
        using (service.AcquireLobbyMusicPause())
        {
            service.Settings.SetMusicEnabled(true);
            Assert.That(service.ActiveVoiceCount, Is.Zero);
        }
        Assert.That(service.ActiveVoiceCount, Is.EqualTo(1));
        Assert.That(service.VoiceInfo(0).Id, Is.EqualTo(SoundId.LobbyMusic));
    }
    [Test] public void LobbyMusicPauseCannotLeakAcrossSessionsOrReleaseAnotherPresentation()
    {
        service.SetContext(AudioContext.Lobby);
        var stale = service.AcquireLobbyMusicPause();
        service.ResetSession();
        Assert.That(service.TryPlay(SoundId.LobbyMusic, out var music), Is.True);
        var first = service.AcquireLobbyMusicPause();
        var second = service.AcquireLobbyMusicPause();
        stale.Dispose();
        first.Dispose();
        first.Dispose();
        Assert.That(service.VoiceInfo(music.Slot).Paused, Is.True);
        second.Dispose();
        Assert.That(service.VoiceInfo(music.Slot).Paused, Is.False);
    }
    [Test] public void RapidMusicChangesUseOnlyTwoSlotsAndSameTrackKeepsHandle()
    {
        service.TryPlay(SoundId.LobbyMusic); service.TryPlay(SoundId.CombatMusic); service.TryPlay(SoundId.BossMusic, out var before);
        service.TryPlay(SoundId.BossMusic, out var after);
        Assert.That(before.Generation, Is.EqualTo(after.Generation)); Assert.That(before.Slot, Is.EqualTo(after.Slot));
        Assert.That(service.ActiveVoiceCount, Is.EqualTo(2));
        service.Tick(1); Assert.That(service.ActiveVoiceCount, Is.EqualTo(1));
    }
    [Test] public void ReleasingOneSharedBankLeaseDoesNotStopAnotherUsersSound()
    {
        Assert.That(service.TryPlay(SoundId.UiBack), Is.False);
        var first = service.AcquireBank(extra); var second = service.AcquireBank(extra);
        Assert.That(first.IsReady, Is.True); Assert.That(service.TryPlay(SoundId.UiBack, out var handle), Is.True);
        first.Dispose(); Assert.That(service.BankReferences(1), Is.EqualTo(1)); Assert.That(service.IsAlive(handle), Is.True);
        second.Dispose(); Assert.That(service.BankReferences(1), Is.Zero); Assert.That(service.IsAlive(handle), Is.False);
        Assert.That(service.TryPlay(SoundId.UiConfirm), Is.True, "Shared clip still belongs to the startup bank.");
    }
    [Test] public void CancelledPreparationDoesNotAcquireABank()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var task = service.PrepareBankAsync(extra, cancellation.Token);
        Assert.That(task.IsCanceled, Is.True); Assert.That(service.BankReferences(1), Is.Zero);
    }
    [Test] public void RuntimeGainAndCatalogSnapshotsDoNotWriteBackToAssets()
    {
        float original = common.cues[0].gain;
        service.SetRuntimeGain(SoundId.UiConfirm, .1f); Assert.That(common.cues[0].gain, Is.EqualTo(original));
        common.cues[0].gain = .9f; Assert.That(service.RuntimeGain(SoundId.UiConfirm), Is.EqualTo(.1f));
    }
    [Test] public void LoadedVariantsDoNotRepeatImmediately()
    {
        service.TryPlay(SoundId.UiConfirm, out var first); var firstClip = service.VoiceInfo(first.Slot).Clip;
        service.Stop(first); service.TryPlay(SoundId.UiConfirm, out var second);
        Assert.That(service.VoiceInfo(second.Slot).Clip, Is.Not.EqualTo(firstClip));
    }
    [Test] public void MusicEnabledDuringSuspensionResumesTheLatestRequestedTrack()
    {
        service.TryPlay(SoundId.LobbyMusic); var pause = service.AcquireSuspension();
        service.Settings.SetMusicEnabled(false); service.TryPlay(SoundId.BossMusic);
        service.Settings.SetMusicEnabled(true); pause.Dispose();
        bool found = false;
        for (int i = 0; i < 2; i++) if (service.VoiceInfo(i).Active && service.VoiceInfo(i).Id == SoundId.LobbyMusic) found = true;
        Assert.That(found, Is.True, "A blocked request must not replace the valid current context's music.");
    }
    [Test] public void OutputDeviceChangesKeepLoopsAndDiscardTransientEffects()
    {
        service.TryPlay(SoundId.UiConfirm, out var effect); service.TryPlay(SoundId.LobbyMusic, out var music);
        service.AudioConfigurationChanged(true);
        Assert.That(service.IsAlive(effect), Is.False); Assert.That(service.IsAlive(music), Is.True);
    }
    [UnityTest] public IEnumerator UnscaledPlaybackAndCooldownWorkAtTimeScaleZero()
    {
        Time.timeScale = 0;
        Assert.That(service.TryPlay(SoundId.UiTab, out var handle), Is.True);
        Assert.That(service.TryPlay(SoundId.UiTab), Is.False);
        yield return new WaitForSecondsRealtime(.07f);
        Assert.That(service.IsAlive(handle), Is.True);
        Assert.That(service.VoiceInfo(handle.Slot).Clip, Is.EqualTo(clip));
        Assert.That(service.TryPlay(SoundId.UiTab), Is.True);
    }
    [Test] public void WarmedRepeatedReportsAndTicksAllocateNoManagedMemory()
    {
        for (int i = 0; i < 64; i++) { service.ReportImpact(SoundId.HitSmall); service.Tick(0); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) { service.ReportImpact(SoundId.HitSmall); service.Tick(0); }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Directory.CreateDirectory("Logs/Audio"); File.WriteAllText("Logs/Audio/repeated-path-allocation.txt", "Iterations 1000; managed allocated bytes " + allocated + "\n");
        Assert.That(allocated, Is.Zero);
    }
    [UnityTest] public IEnumerator RealPlayerLoopSuppressesQueuedCombatAcrossPauseEntryAndResult()
    {
        for (int i = 0; i < 10; i++) { for (int hit = 0; hit < 30; hit++) service.ReportImpact(SoundId.HitSmall); yield return null; }
        Assert.That(service.Statistics(SoundId.HitSmall).Plays, Is.GreaterThan(0));
        foreach (var context in new[] { AudioContext.Entry, AudioContext.Paused, AudioContext.Result, AudioContext.Lobby })
        {
            service.SetContext(context); long before = service.Statistics(SoundId.HitSmall).Plays;
            for (int frame = 0; frame < 30; frame++) { service.ReportImpact(SoundId.HitSmall); yield return null; }
            Assert.That(service.Statistics(SoundId.HitSmall).Plays, Is.EqualTo(before), context.ToString());
            Assert.That(service.GetComponentsInChildren<AudioSource>().Length, Is.EqualTo(16));
        }
        service.ResetSession(); service.SetContext(AudioContext.Playing);
        service.ReportImpact(SoundId.HitSmall); yield return null;
        Assert.That(service.ActiveVoiceCount, Is.EqualTo(1));
        Directory.CreateDirectory("Logs/Audio");
        File.WriteAllText("Logs/Audio/playerloop-states.txt", "PASS: 130+ actual PlayerLoop frames; Entry/Paused/Result/Lobby suppressed combat; Playing resumed; 16 sources retained.\n");
    }
    [UnityTest] public IEnumerator SceneBridgeReconnectsOwnersCreatedAfterDestruction()
    {
        var process = GameAudioService.Instance;
        var bridgeType = Type.GetType("AudioStateBridge, Assembly-CSharp", true);
        var gameType = Type.GetType("GameStateManager, Assembly-CSharp", true);
        var stateType = Type.GetType("GameState, Assembly-CSharp", true);
        var profileType = Type.GetType("UserProfileManager, Assembly-CSharp", true);
        var dataType = Type.GetType("UserProfileData, Assembly-CSharp", true);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject AddOwners(string uid)
        {
            var root = Own(new GameObject("Audio owner " + uid)); root.SetActive(false);
            root.AddComponent(gameType);
            var profile = root.AddComponent(profileType); object data = Activator.CreateInstance(dataType);
            dataType.GetField("uid").SetValue(data, uid);
            profileType.GetField("cachedData", flags).SetValue(profile, data);
            profileType.GetField("isLoaded", flags).SetValue(profile, true);
            profileType.GetField("hasInitializedProfileIconState", flags).SetValue(profile, true);
            root.SetActive(true); return root;
        }
        var first = AddOwners("audio-first"); yield return null; yield return null;
        var bridge = process.GetComponent(bridgeType);
        Assert.That(bridgeType.GetField("profile", flags).GetValue(bridge), Is.EqualTo(first.GetComponent(profileType)));
        Object.DestroyImmediate(first); yield return null;
        var second = AddOwners("audio-second"); yield return null; yield return null;
        Assert.That(bridgeType.GetField("profile", flags).GetValue(bridge), Is.EqualTo(second.GetComponent(profileType)));
        gameType.GetMethod("SetState").Invoke(second.GetComponent(gameType), new[] { Enum.Parse(stateType, "Playing") });
        Assert.That(process.Context, Is.EqualTo(AudioContext.Playing));
        Directory.CreateDirectory("Logs/Audio");
        File.WriteAllText("Logs/Audio/scene-owner-lifecycle.txt", "PASS: destroyed game/profile owners replaced on a later frame; bridge rebound to the new owners.\n");
    }
}
