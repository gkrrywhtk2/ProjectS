using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectS.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.Video;
using Object = UnityEngine.Object;

public sealed class AudioUiIntegrationPlayModeTests
{
    readonly List<Object> owned = new();
    GameAudioService service, previousService;
    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly FieldInfo InstanceField = typeof(GameAudioService).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
    static Type GameType(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    T Own<T>(T value) where T : Object { owned.Add(value); return value; }
    [SetUp] public void Setup()
    {
        previousService = GameAudioService.Instance;
        var clip = Own(AudioClip.Create("UI validation silence", 16000, 1, 8000, false));
        var bank = Own(ScriptableObject.CreateInstance<SoundBankSO>()); bank.loadOnStartup = true;
        bank.cues = new[] { SoundId.UiConfirm, SoundId.UiToggle, SoundId.UiDenied, SoundId.RewardClaim, SoundId.ItemAcquired, SoundId.RewardCrateOpen, SoundId.PlayerLevelUp,
            SoundId.StageClear, SoundId.StageDefeat, SoundId.BoxDanger, SoundId.BossWarning, SoundId.BossAttackWarning, SoundId.BattleStart }
            .ConvertAll(id => new SoundCueDefinition { id = id, clips = new[] { clip }, cooldownSeconds = 0, maxConcurrent = 4 });
        var cues = new List<SoundCueDefinition>(bank.cues);
        foreach (var cue in cues)
            if (cue.id == SoundId.StageClear || cue.id == SoundId.StageDefeat)
            { cue.allowedContexts = AudioContext.Result; cue.group = SoundGroup.Important; }
        cues.Add(new SoundCueDefinition { id = SoundId.CombatMusic, clips = new[] { clip }, group = SoundGroup.Music,
            allowedContexts = AudioContext.All, loop = true, maxConcurrent = 2 });
        cues.Add(new SoundCueDefinition { id = SoundId.LobbyMusic, clips = new[] { clip }, group = SoundGroup.Music,
            allowedContexts = AudioContext.Lobby, loop = true });
        bank.cues = cues.ToArray();
        var config = Own(ScriptableObject.CreateInstance<AudioRuntimeConfigSO>()); config.banks = new[] { bank };
        var root = Own(new GameObject("UI integration audio")); root.SetActive(false);
        if (Object.FindFirstObjectByType<AudioListener>() == null) root.AddComponent<AudioListener>();
        service = root.AddComponent<GameAudioService>(); var sources = new AudioSource[16];
        for (int i = 0; i < 16; i++) { var go = new GameObject("source"); go.transform.SetParent(root.transform); sources[i] = go.AddComponent<AudioSource>(); }
        service.Initialize(config, sources, false); root.SetActive(true);
        InstanceField.SetValue(null, service);
    }
    [TearDown] public void Cleanup()
    {
        for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
        owned.Clear(); InstanceField.SetValue(null, previousService);
    }
    Button ButtonWithEmitter(out Component emitter)
    {
        var go = Own(new GameObject("UI test button", typeof(RectTransform), typeof(Button)));
        var button = go.GetComponent<Button>(); emitter = go.AddComponent(GameType("UiSoundEmitter")); return button;
    }
    PointerEventData Pointer() => new(null) { button = PointerEventData.InputButton.Left };
    [Test] public void ProgrammaticClickRefreshAndReenableAreSilent()
    {
        var button = ButtonWithEmitter(out _);
        button.onClick.Invoke(); button.interactable = false; button.interactable = true;
        button.gameObject.SetActive(false); button.gameObject.SetActive(true);
        service.FlushUiFeedback(); Assert.That(service.Statistics(SoundId.UiConfirm).Requests, Is.Zero);
    }
#if UNITY_EDITOR
    [UnityTest] public IEnumerator AuthoredCloseCuesStaySilentWhileOtherUiStillPlays()
    {
        var authored = Resources.Load<GameObject>(GameAudioService.ResourcePath).GetComponent<GameAudioService>();
        var configuration = (AudioRuntimeConfigSO)typeof(GameAudioService).GetField("configuration", Private).GetValue(authored);
        var root = Own(new GameObject("Authored UI audio fixture")); root.SetActive(false);
        var actual = root.AddComponent<GameAudioService>(); var sources = new AudioSource[16];
        for (int i = 0; i < sources.Length; i++)
        {
            var child = new GameObject("voice"); child.transform.SetParent(root.transform);
            sources[i] = child.AddComponent<AudioSource>();
        }
        actual.Initialize(configuration, sources, false); root.SetActive(true);
        actual.SetContext(AudioContext.Lobby);
        var common = Array.Find(configuration.banks, bank => bank.name == "Common");
        foreach (var id in new[] { SoundId.UiBack, SoundId.UiPopupClose })
        {
            var cue = Array.Find(common.cues, candidate => candidate.id == id);
            if (Array.Exists(cue.clips, clip => clip != null && clip.name == "menu_close_01"))
                Assert.That(actual.TryPlay(id), Is.False, id.ToString());
        }
        double deadline = Time.realtimeSinceStartupAsDouble + 10;
        while (actual.Statistics(SoundId.UiConfirm).Plays == 0 && Time.realtimeSinceStartupAsDouble < deadline)
        { actual.TryPlay(SoundId.UiConfirm); yield return null; }
        Assert.That(actual.Statistics(SoundId.UiConfirm).Plays, Is.EqualTo(1));
        Assert.That(actual.Statistics(SoundId.UiBack).Plays, Is.Zero);
        Assert.That(actual.Statistics(SoundId.UiPopupClose).Plays, Is.Zero);
    }
#endif
    [Test] public void PointerInputStillPlaysWhenActionImmediatelyDisablesTheButton()
    {
        var button = ButtonWithEmitter(out var emitter); var pointer = Pointer();
        ((IPointerDownHandler)emitter).OnPointerDown(pointer);
        button.onClick.AddListener(() => button.interactable = false); button.onClick.Invoke();
        ((IPointerClickHandler)emitter).OnPointerClick(pointer); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.UiConfirm).Plays, Is.EqualTo(1));
    }
    [Test] public void DisabledFeedbackAndEmitterCoalesceToOneDenial()
    {
        var button = ButtonWithEmitter(out var emitter); button.interactable = false; var pointer = Pointer();
        ((IPointerDownHandler)emitter).OnPointerDown(pointer);
        GameType("UiAudioFeedback").GetMethod("Denied").Invoke(null, null);
        ((IPointerClickHandler)emitter).OnPointerClick(pointer); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.UiDenied).Plays, Is.EqualTo(1));
        Assert.That(service.Statistics(SoundId.UiConfirm).Plays, Is.Zero);
    }
    [Test] public void SettingsBindingAndExternalChangesStaySilentAndRespectSfxMute()
    {
        var root = Own(new GameObject("Settings audio fixture")); root.SetActive(false);
        var go = Own(new GameObject("SFX", typeof(RectTransform), typeof(Slider))); go.transform.SetParent(root.transform);
        var slider = go.GetComponent<Slider>(); slider.minValue = 0; slider.maxValue = 1;
        var binder = root.AddComponent(GameType("AudioSettingsBinder"));
        binder.GetType().GetField("sfxVolume", Private).SetValue(binder, slider);
        var emitter = go.AddComponent(GameType("UiSliderSoundEmitter")); root.SetActive(true);
        Assert.That(slider.value, Is.EqualTo(1));
        service.Settings.SetSfxVolume(.25f); Assert.That(slider.value, Is.EqualTo(.25f));
        service.FlushUiFeedback(); Assert.That(service.Statistics(SoundId.UiToggle).Requests, Is.Zero);
        slider.value = 0; ((IPointerUpHandler)emitter).OnPointerUp(Pointer()); service.FlushUiFeedback();
        Assert.That(service.Settings.SfxGain, Is.Zero);
        Assert.That(service.Statistics(SoundId.UiToggle).Plays, Is.Zero);
        slider.value = .5f; ((IPointerUpHandler)emitter).OnPointerUp(Pointer()); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.UiToggle).Plays, Is.EqualTo(1));
    }
    [Test] public void AsyncTicketIsInvalidAfterSessionResetAndReceiptTokensAreStable()
    {
        var api = GameType("UiAudioFeedback");
        object ticket = api.GetMethod("Begin").Invoke(null, new object[] { "integration-receipt" });
        Assert.That(ticket.GetType().GetProperty("IsCurrent").GetValue(ticket), Is.True);
        service.ResetSession();
        Assert.That(ticket.GetType().GetProperty("IsCurrent").GetValue(ticket), Is.False);
        var method = api.GetMethod("Present", new[] { typeof(SoundId), ticket.GetType() });
        method.Invoke(null, new[] { (object)SoundId.RewardClaim, ticket }); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.RewardClaim).Plays, Is.Zero);
        object first = api.GetMethod("ReceiptToken").Invoke(null, new object[] { "same-receipt" });
        Assert.That(api.GetMethod("ReceiptToken").Invoke(null, new object[] { "same-receipt" }), Is.EqualTo(first));
    }
    [Test] public void ActualRewardViewPlaysOnceForThirtyCardsAndStaysSilentOnRefresh()
    {
        var root = Own(new GameObject("Reward_Open", typeof(RectTransform))); root.SetActive(false);
        var middle = new GameObject("MiddlePanel", typeof(RectTransform)); middle.transform.SetParent(root.transform, false);
        var group = new GameObject("Group_List", typeof(RectTransform), typeof(GridLayoutGroup)); group.transform.SetParent(middle.transform, false);
        var view = root.AddComponent(GameType("MailRewardOpenView"));
        var frameRoot = Own(new GameObject("Reward card template", typeof(RectTransform))); frameRoot.SetActive(false);
        var frame = frameRoot.AddComponent(GameType("ItemFrameData"));
        var item = Own(ScriptableObject.CreateInstance(GameType("RewardItemData")));
        var stackType = GameType("RewardItemStack"); var rewards = Array.CreateInstance(stackType, 30);
        for (int i = 0; i < rewards.Length; i++) rewards.SetValue(Activator.CreateInstance(stackType, item, i + 1), i);
        object ticket = GameType("UiAudioFeedback").GetMethod("Begin").Invoke(null, new object[] { "reward-view-receipt" });
        var show = view.GetType().GetMethod("Show");
        object[] arguments = { rewards, frame, SoundId.None, ticket };
        Assert.That(show.Invoke(view, arguments), Is.True); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.RewardClaim).Plays, Is.EqualTo(1));
        Assert.That(show.Invoke(view, arguments), Is.True); service.FlushUiFeedback();
        view.GetType().GetMethod("RefreshText", Private).Invoke(view, null);
        frame.GetType().GetMethod("Bind", new[] { stackType }).Invoke(frame, new[] { rewards.GetValue(0) });
        root.SetActive(false); root.SetActive(true); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.RewardClaim).Plays, Is.EqualTo(1));
        arguments[0] = Array.CreateInstance(stackType, 0);
        Assert.That(show.Invoke(view, arguments), Is.False); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.RewardClaim).Plays, Is.EqualTo(1));
    }
    [Test] public void ItemRewardsChooseOneItemCueForTheWholeBundle()
    {
        var item = Own(ScriptableObject.CreateInstance(GameType("RewardItemData")));
        var field = item.GetType().GetField("itemType", Private);
        field.SetValue(item, Enum.Parse(field.FieldType, "Rune"));
        var stackType = GameType("RewardItemStack"); var rewards = Array.CreateInstance(stackType, 2);
        for (int i = 0; i < 2; i++) rewards.SetValue(Activator.CreateInstance(stackType, item, 2), i);
        Assert.That(GameType("UiAudioFeedback").GetMethod("RewardCue").Invoke(null, new object[] { rewards }), Is.EqualTo(SoundId.ItemAcquired));
    }
    Component BoxVideoFixture(out VideoPlayer normal, out VideoPlayer epic)
    {
        var root = Own(new GameObject("Original box soundtrack fixture")); root.SetActive(false);
        var manager = root.AddComponent(GameType("ShopBoxManager"));
        VideoPlayer Player(string name, string clipPath)
        {
            var child = new GameObject(name); child.transform.SetParent(root.transform, false);
            var player = child.AddComponent<VideoPlayer>(); player.playOnAwake = false;
#if UNITY_EDITOR
            player.clip = UnityEditor.AssetDatabase.LoadAssetAtPath<VideoClip>(clipPath);
            Assert.That(player.clip, Is.Not.Null);
#endif
            player.controlledAudioTrackCount = 1;
            player.audioOutputMode = VideoAudioOutputMode.None;
            manager.GetType().GetMethod("ConfigureVideoPlayer", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { player });
            return player;
        }
        normal = Player("Normal", "Assets/OriginMp4/normalfull.mp4");
        epic = Player("Epic", "Assets/OriginMp4/epicfull.mp4");
        manager.GetType().GetField("boxVideoPlayer").SetValue(manager, normal);
        manager.GetType().GetField("epicBoxVideoPlayer").SetValue(manager, epic);
        void Cover(string field, string name)
        {
            var cover = new GameObject(name, typeof(RectTransform), typeof(Button));
            cover.transform.SetParent(root.transform, false);
            cover.SetActive(false);
            manager.GetType().GetField(field).SetValue(manager, cover);
        }
        Cover("tapitnow", "Reward_NormalBox");
        Cover("epicTapitnow", "Reward_Chest_Special");
        return manager;
    }
    [TestCase("tapitnow")] [TestCase("epicTapitnow")]
    public void ClosingShopWhileWaitingForBoxTapRestoresMusic(string field)
    {
        var manager = BoxVideoFixture(out _, out _);
        var cover = (GameObject)manager.GetType().GetField(field).GetValue(manager);
        manager.gameObject.SetActive(true);
        Assert.That(service.TryPlay(SoundId.LobbyMusic, out var music), Is.True);
        float original = service.VoiceInfo(music.Slot).Volume;
        manager.GetType().GetMethod("ShowTapCover", Private).Invoke(manager, new object[] { cover, true });
        service.Tick(.3f);
        Assert.That(cover.activeInHierarchy, Is.True);
        Assert.That(service.VoiceInfo(music.Slot).Volume, Is.EqualTo(original * .7f).Within(.0001f));
        manager.gameObject.SetActive(false);
        service.Tick(.3f);
        Assert.That(service.VoiceInfo(music.Slot).Volume, Is.EqualTo(original).Within(.0001f));
        Assert.That(service.Statistics(SoundId.LobbyMusic).Plays, Is.EqualTo(1));
    }
    [Test] public void OriginalNormalAndEpicSoundtracksFollowSfxMuteAndSessionLifetime()
    {
        var manager = BoxVideoFixture(out var normal, out var epic);
        var sync = manager.GetType().GetMethod("SyncVideoAudioSettings", Private);
        void Sync() => sync.Invoke(manager, new object[] { true });
        Assert.That(normal.audioOutputMode, Is.EqualTo(VideoAudioOutputMode.Direct));
        Assert.That(epic.audioOutputMode, Is.EqualTo(VideoAudioOutputMode.Direct));
        service.Settings.SetSfxVolume(.35f); Sync();
        Assert.That(normal.GetDirectAudioVolume(0), Is.EqualTo(.35f));
        Assert.That(epic.GetDirectAudioVolume(0), Is.EqualTo(.35f));
        service.Settings.SetMusicVolume(0); Sync();
        Assert.That(normal.GetDirectAudioVolume(0), Is.EqualTo(.35f));
        service.Settings.SetSfxEnabled(false); Sync();
        Assert.That(normal.GetDirectAudioMute(0), Is.True); Assert.That(epic.GetDirectAudioMute(0), Is.True);
        service.Settings.SetSfxEnabled(true); Sync(); Assert.That(normal.GetDirectAudioMute(0), Is.False);
        using (service.AcquireSuspension()) { Sync(); Assert.That(epic.GetDirectAudioMute(0), Is.True); }
        Sync(); Assert.That(epic.GetDirectAudioMute(0), Is.False);
        object ticket = GameType("UiAudioFeedback").GetMethod("Begin").Invoke(null, new object[] { null });
        manager.GetType().GetField("rewardAudioTicket", Private).SetValue(manager, ticket);
        manager.GetType().GetField("presentationInProgress", Private).SetValue(manager, true);
        service.ResetSession(); Sync();
        Assert.That(normal.GetDirectAudioMute(0), Is.True); Assert.That(epic.GetDirectAudioMute(0), Is.True);
        Assert.That(manager.GetComponentsInChildren<AudioSource>(true), Is.Empty);
    }
#if UNITY_EDITOR
    static readonly (string grade, string ending)[] BoxVideoEndings = {
        ("Normal", "finished"), ("Epic", "finished"), ("Normal", "skipDuringSave"),
        ("Epic", "error"), ("Normal", "timeout"), ("Epic", "disable")
    };
    [UnityTest]
    public IEnumerator ShopBoxPausesOnlyMusicUntilVideoStops(
        [ValueSource(nameof(BoxVideoEndings))] (string grade, string ending) scenario)
    {
        var (grade, ending) = scenario;
        var manager = BoxVideoFixture(out var normal, out var epic);
        var player = grade == "Epic" ? epic : normal;
        player.renderMode = VideoRenderMode.APIOnly;
        var image = new GameObject("Video", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        image.transform.SetParent(manager.transform, false);
        manager.GetType().GetField(grade == "Epic" ? "epicBoxAnim" : "boxAnim").SetValue(manager, image);
        manager.gameObject.SetActive(true);
        var type = manager.GetType();
        void Call(string name, params object[] args) => type.GetMethod(name, Private).Invoke(manager, args);
        service.Settings.SetMusicVolume(.6f);
        service.Settings.SetSfxVolume(.35f);
        Assert.That(service.TryPlay(SoundId.LobbyMusic, out var music), Is.True);
        float original = service.VoiceInfo(music.Slot).Volume;
        var cover = (GameObject)type.GetField(grade == "Epic" ? "epicTapitnow" : "tapitnow").GetValue(manager);
        Call("ShowTapCover", cover, true);
        player.Prepare();
        double deadline = Time.realtimeSinceStartupAsDouble + 8;
        while (!player.isPrepared && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
        Assert.That(player.isPrepared, Is.True, grade);
        Assert.That(service.VoiceInfo(music.Slot).Paused, Is.False, "Preparation must not interrupt music.");
        service.Tick(.3f);
        Assert.That(service.VoiceInfo(music.Slot).Volume, Is.EqualTo(original * .7f).Within(.0001f));
        Call("HideTapCovers");
        Call("PlayBoxAnimation", Enum.Parse(GameType("ShopBoxGrade"), grade), image, player, cover);
        Call("StartPreparedVideo");
        service.Tick(.1f);
        Assert.That(service.VoiceInfo(music.Slot).Paused, Is.True);
        Assert.That(service.IsSuspended, Is.False);
        Assert.That(service.Settings.MusicGain, Is.EqualTo(.6f));
        Assert.That(player.GetDirectAudioMute(0), Is.False);
        Assert.That(player.GetDirectAudioVolume(0), Is.EqualTo(.35f));
        Assert.That(service.TryPlay(SoundId.RewardClaim), Is.True);
        switch (ending)
        {
            case "finished":
                bool finished = false;
                player.loopPointReached += _ => finished = true;
                deadline = Time.realtimeSinceStartupAsDouble + player.clip.length + 5;
                while (!finished && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    Assert.That(service.VoiceInfo(music.Slot).Paused, Is.True);
                    yield return null;
                }
                Assert.That(finished, Is.True, grade);
                break;
            case "skipDuringSave":
                type.GetField("purchaseInProgress", Private).SetValue(manager, true);
                type.GetMethod("SkipBoxAnim").Invoke(manager, null);
                Assert.That(type.GetField("videoFinishedWhileSaving", Private).GetValue(manager), Is.True);
                break;
            case "error": Call("OnBoxVideoError", player, "Test decode failure"); break;
            case "timeout":
                type.GetField("firstFrameDeadline", Private).SetValue(manager, -1f);
                Call("LateUpdate");
                break;
            case "disable": manager.gameObject.SetActive(false); break;
            default: Assert.Fail(ending); break;
        }
        Assert.That(service.IsAlive(music), Is.True);
        Assert.That(service.VoiceInfo(music.Slot).Paused, Is.False);
        service.Tick(.3f);
        Assert.That(service.VoiceInfo(music.Slot).Volume, Is.EqualTo(original).Within(.0001f));
        Assert.That(service.Statistics(SoundId.LobbyMusic).Plays, Is.EqualTo(1));
    }
#endif
    [Test] public void OriginalBoxVideoDoesNotAlsoRequestTheGenericCrateSound()
    {
        var manager = BoxVideoFixture(out var normal, out var epic);
        foreach (var player in new[] { normal, epic })
        {
            manager.GetType().GetField("currentBoxVideoPlayer", Private).SetValue(manager, player);
            manager.GetType().GetField("waitingForFirstFrame", Private).SetValue(manager, true);
            object ticket = GameType("UiAudioFeedback").GetMethod("Begin").Invoke(null, new object[] { null });
            manager.GetType().GetField("rewardAudioTicket", Private).SetValue(manager, ticket);
            manager.GetType().GetMethod("OnBoxVideoFrameReady", Private).Invoke(manager, new object[] { player, 0L });
        }
        service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.RewardCrateOpen).Requests, Is.Zero);
        Assert.That(service.Statistics(SoundId.RewardCrateOpen).Plays, Is.Zero);
    }
    [Test] public void CriticalSignalsTakePrecedenceOverClicksAndRewardCards()
    {
        service.SetContext(AudioContext.Playing);
        service.QueueUiFeedback(SoundId.RewardClaim, 100);
        service.QueueUiFeedback(SoundId.UiConfirm);
        service.QueueUiFeedback(SoundId.BossAttackWarning, 101);
        service.QueueUiFeedback(SoundId.BoxDanger, 102); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BoxDanger).Plays, Is.EqualTo(1));
        Assert.That(service.Statistics(SoundId.BossAttackWarning).Plays, Is.Zero);
        Assert.That(service.Statistics(SoundId.RewardClaim).Plays, Is.Zero);
        service.SetContext(AudioContext.Result);
        service.QueueUiFeedback(SoundId.ItemAcquired, 103);
        service.QueueUiFeedback(SoundId.StageClear, 104); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.StageClear).Plays, Is.EqualTo(1));
        Assert.That(service.Statistics(SoundId.ItemAcquired).Plays, Is.Zero);
    }
    [Test] public void BoxDangerWarnsOnceOnDamageAndRearmsOnlyAfterRecovery()
    {
        service.SetContext(AudioContext.Playing);
        var root = Own(new GameObject("Box health audio fixture")); root.SetActive(false);
        var health = root.AddComponent(GameType("Box_Health")); var type = health.GetType();
        type.GetMethod("SetMaxHealth").Invoke(health, new object[] { 100f, true });
        service.FlushUiFeedback(); Assert.That(service.Statistics(SoundId.BoxDanger).Requests, Is.Zero);
        type.GetMethod("TakeDamage").Invoke(health, new object[] { 80f }); service.FlushUiFeedback();
        type.GetMethod("TakeDamage").Invoke(health, new object[] { 1f }); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BoxDanger).Plays, Is.EqualTo(1));
        type.GetMethod("Heal").Invoke(health, new object[] { 10f });
        type.GetMethod("TakeDamage").Invoke(health, new object[] { 5f }); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BoxDanger).Plays, Is.EqualTo(1));
        type.GetMethod("Heal").Invoke(health, new object[] { 30f });
        type.GetMethod("TakeDamage").Invoke(health, new object[] { 30f }); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BoxDanger).Plays, Is.EqualTo(2));
        type.GetMethod("ResetHealth").Invoke(health, null); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BoxDanger).Plays, Is.EqualTo(2));
    }
    [Test] public void BattleStartWaitsForEntryToFinishAndDoesNotRepeatAfterPause()
    {
        var root = Own(new GameObject("Audio bridge fixture")); root.SetActive(false);
        var bridge = root.AddComponent(GameType("AudioStateBridge"));
        var state = root.AddComponent(GameType("GameStateManager"));
        var bridgeType = bridge.GetType();
        bridgeType.GetField("audioService", Private).SetValue(bridge, service);
        bridgeType.GetField("gameState", Private).SetValue(bridge, state);
        bridgeType.GetField("contextBanks", Private).SetValue(bridge, new AudioBankLease[service.BankCount]);
        var refresh = bridgeType.GetMethod("RefreshContext", Private);
        void State(string value, bool entry)
        {
            var field = state.GetType().GetField("currentState", Private);
            field.SetValue(state, Enum.Parse(field.FieldType, value));
            bridgeType.GetField("entryVisible", Private).SetValue(bridge, entry);
            refresh.Invoke(bridge, null); service.FlushUiFeedback();
        }
        State("Playing", true); Assert.That(service.Statistics(SoundId.BattleStart).Plays, Is.Zero);
        State("Playing", false); State("Playing", false);
        State("Paused", false); State("Playing", false);
        Assert.That(service.Statistics(SoundId.BattleStart).Plays, Is.EqualTo(1));
        State("Ready", false); State("Playing", false);
        Assert.That(service.Statistics(SoundId.BattleStart).Plays, Is.EqualTo(2));
    }
    [Test] public void BossAttackWarningIsLimitedToBossesAndOneAttemptPerAttack()
    {
        service.SetContext(AudioContext.Playing);
        var root = Own(new GameObject("Boss attack audio fixture")); root.SetActive(false);
        var health = root.AddComponent(GameType("Monster_Health"));
        var attack = root.AddComponent(GameType("MonsterAttack"));
        var box = root.AddComponent(GameType("Box_Health"));
        var type = attack.GetType();
        type.GetField("healthOwner", Private).SetValue(attack, health);
        type.GetField("attackTarget", Private).SetValue(attack, box);
        type.GetField("attackTimer", Private).SetValue(attack, .2f);
        var warn = type.GetMethod("WarnBeforeBossAttack", Private);
        warn.Invoke(attack, null); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BossAttackWarning).Requests, Is.Zero);
        health.GetType().GetMethod("SetFixedBoss").Invoke(health, new object[] { true });
        warn.Invoke(attack, null); service.FlushUiFeedback(); warn.Invoke(attack, null); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BossAttackWarning).Plays, Is.EqualTo(1));
        type.GetField("attackWarningIssued", Private).SetValue(attack, false);
        type.GetField("attackTimer", Private).SetValue(attack, 2f);
        warn.Invoke(attack, null); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BossAttackWarning).Plays, Is.EqualTo(1));
        type.GetField("attackTimer", Private).SetValue(attack, .2f);
        health.GetType().GetField("isDead", Private).SetValue(health, true);
        warn.Invoke(attack, null); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BossAttackWarning).Plays, Is.EqualTo(1));
    }
    [TestCase("Clear", SoundId.StageClear)]
    [TestCase("Defeat", SoundId.StageDefeat)]
    [TestCase("GiveUp", SoundId.StageDefeat)]
    public void ActualResultPresentationStopsMusicAndPlaysItsSignalBeforeStateNotification(string finishReason, SoundId expected)
    {
        service.SetContext(AudioContext.Playing);
        Assert.That(service.TryPlay(SoundId.CombatMusic), Is.True);
        var bridge = service.gameObject.AddComponent(GameType("AudioStateBridge"));
        var bridgeType = bridge.GetType();
        var stateRoot = Own(new GameObject("Result state fixture")); stateRoot.SetActive(false);
        var state = stateRoot.AddComponent(GameType("GameStateManager"));
        var stateField = state.GetType().GetField("currentState", Private);
        string current = finishReason == "Clear" ? "Clear" : finishReason == "GiveUp" ? "Paused" : "GameOver";
        stateField.SetValue(state, Enum.Parse(stateField.FieldType, current));
        bridgeType.GetField("sceneBound", Private).SetValue(bridge, true);
        bridgeType.GetField("backendBlocked", Private).SetValue(bridge, false);
        bridgeType.GetField("gameState", Private).SetValue(bridge, state);

        var root = Own(new GameObject("Result audio fixture")); root.SetActive(false);
        var manager = root.AddComponent(GameType("ResultManager")); var type = manager.GetType();
        type.GetField("gameStateManager", Private).SetValue(manager, state);
        var items = new GameObject("Reward list", typeof(RectTransform)); items.transform.SetParent(root.transform, false);
        type.GetField("itemFrameRoot", Private).SetValue(manager, items.transform);
        var reason = type.GetField("pendingFinishReason", Private);
        reason.SetValue(manager, Enum.Parse(reason.FieldType, finishReason));
        var present = type.GetMethod("PresentPreparedResult", Private);
        present.Invoke(manager, null);
        Assert.That(service.Context, Is.EqualTo(AudioContext.Result));
        Assert.That(service.VoiceInfo(0).Active || service.VoiceInfo(1).Active, Is.False);
        bridgeType.GetMethod("StateChanged", Private).Invoke(bridge, new[] { Enum.Parse(stateField.FieldType, current) });
        service.FlushUiFeedback();
        present.Invoke(manager, null); service.FlushUiFeedback();
        Assert.That(service.Statistics(expected).Plays, Is.EqualTo(1));
        Assert.That(service.Statistics(expected == SoundId.StageClear ? SoundId.StageDefeat : SoundId.StageClear).Plays, Is.Zero);
        Assert.That(service.TryPlay(SoundId.CombatMusic), Is.False);
        root.SetActive(false);
        Assert.That(service.Context, Is.EqualTo(finishReason == "GiveUp" ? AudioContext.Paused : AudioContext.Result));
        stateField.SetValue(state, Enum.Parse(stateField.FieldType, "Playing"));
        bridgeType.GetMethod("StateChanged", Private).Invoke(bridge, new[] { Enum.Parse(stateField.FieldType, "Playing") });
        Assert.That(service.Context, Is.EqualTo(AudioContext.Playing));
        Assert.That(service.TryPlay(SoundId.CombatMusic), Is.True);
    }
    [TestCase("Clear", SoundId.StageClear)]
    [TestCase("Defeat", SoundId.StageDefeat)]
    [TestCase("GiveUp", SoundId.StageDefeat)]
    public void ResultPresentationDoesNotReplayOnReenableOrRepeatedShow(string finishReason, SoundId expected)
    {
        service.SetContext(AudioContext.Result);
        var root = Own(new GameObject("Result audio fixture")); root.SetActive(false);
        var stateRoot = Own(new GameObject("Result state fixture")); stateRoot.SetActive(false);
        var state = stateRoot.AddComponent(GameType("GameStateManager"));
        var stateField = state.GetType().GetField("currentState", Private);
        stateField.SetValue(state, Enum.Parse(stateField.FieldType, expected == SoundId.StageClear ? "Clear" : "GameOver"));
        var manager = root.AddComponent(GameType("ResultManager")); var type = manager.GetType();
        type.GetField("gameStateManager", Private).SetValue(manager, state);
        var items = new GameObject("Reward list", typeof(RectTransform)); items.transform.SetParent(root.transform, false);
        type.GetField("itemFrameRoot", Private).SetValue(manager, items.transform);
        var reason = type.GetField("pendingFinishReason", Private);
        reason.SetValue(manager, Enum.Parse(reason.FieldType, finishReason));
        var present = type.GetMethod("PresentPreparedResult", Private);
        present.Invoke(manager, null); service.FlushUiFeedback();
        present.Invoke(manager, null); root.SetActive(false); root.SetActive(true); service.FlushUiFeedback();
        Assert.That(service.Statistics(expected).Plays, Is.EqualTo(1));
        Assert.That(service.Statistics(expected == SoundId.StageClear ? SoundId.StageDefeat : SoundId.StageClear).Plays, Is.Zero);
    }
    [UnityTest] public IEnumerator BossArrivalWarningDoesNotRepeatWhileItsPanelIsVisible()
    {
        service.SetContext(AudioContext.Playing);
        var root = Own(new GameObject("Boss warning audio fixture", typeof(CanvasGroup))); root.SetActive(false);
        var warning = root.AddComponent(GameType("BossWarningRoot"));
        var eventType = GameType("StageSpawnEventType");
        var show = warning.GetType().GetMethod("Show", new[] { eventType });
        object boss = Enum.Parse(eventType, "BossMonster");
        show.Invoke(warning, new[] { boss }); service.FlushUiFeedback();
        show.Invoke(warning, new[] { boss }); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BossWarning).Plays, Is.EqualTo(1));
        warning.GetType().GetMethod("Hide").Invoke(warning, null);
        show.Invoke(warning, new[] { boss }); service.FlushUiFeedback();
        Assert.That(service.Statistics(SoundId.BossWarning).Plays, Is.EqualTo(2));
        yield return null;
    }
    [UnityTest] public IEnumerator LevelUpUsesTheSharedPoolOnceForOneReceipt()
    {
        var api = GameType("UiAudioFeedback");
        object ticket = api.GetMethod("Begin").Invoke(null, new object[] { "multi-level-receipt" });
        var method = api.GetMethod("Present", new[] { typeof(SoundId), ticket.GetType() });
        for (int i = 0; i < 5; i++) method.Invoke(null, new[] { (object)SoundId.PlayerLevelUp, ticket });
        yield return null; yield return null;
        method.Invoke(null, new[] { (object)SoundId.PlayerLevelUp, ticket });
        yield return null; yield return null;
        Assert.That(service.Statistics(SoundId.PlayerLevelUp).Plays, Is.EqualTo(1));
        Assert.That(service.GetComponentsInChildren<AudioSource>().Length, Is.EqualTo(16));
        Assert.That(Array.Exists(GameType("PlayerProgressionPresentation").GetFields(Private), field => field.FieldType == typeof(AudioSource)), Is.False);
    }
}

static class AudioUiTestArray
{
    public static TOutput[] ConvertAll<TInput, TOutput>(this TInput[] source, Converter<TInput, TOutput> converter) => Array.ConvertAll(source, converter);
}
