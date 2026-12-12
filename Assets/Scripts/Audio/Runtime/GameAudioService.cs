using System;
using System.Threading;
using System.Threading.Tasks;
using Unity.Profiling;
using UnityEngine;

namespace ProjectS.Audio
{
    /// <summary>One clip per authored source. Requests never create objects, load clips, or search scenes.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-22000), RequireComponent(typeof(UiAudioFeedbackFlush))]
    public sealed class GameAudioService : MonoBehaviour
    {
        public const string ResourcePath = "Audio/GameAudioRoot";
        const float LobbyDuckGain = .7f, LobbyDuckSeconds = .3f;
        static readonly ProfilerMarker TickMarker = new("ProjectS.Audio.Tick");
        static readonly ProfilerMarker RequestMarker = new("ProjectS.Audio.Request");
        public static GameAudioService Instance { get; private set; }
        [SerializeField] AudioRuntimeConfigSO configuration;
        [SerializeField] AudioSource[] sources = Array.Empty<AudioSource>();

        sealed class Cue
        {
            public SoundCueDefinition Definition;
            public int Bank, LastClip = -1;
            public double Next;
            public float Gain;
        }
        sealed class Voice
        {
            public AudioSource Source;
            public UnityEngine.Audio.AudioMixerGroup Output;
            public SoundGroup Group;
            public SoundId Id;
            public Component Owner;
            public bool Active, Paused, OwnedLoop;
            public uint Generation;
            public int StartedFrame;
            public double StartedAt;
            public float Intensity, Weight = 1, TargetWeight = 1;
        }
        struct Presentation { public SoundId Id; public ulong Token; }
        readonly Cue[] cues = new Cue[AudioLimits.IdCapacity];
        readonly AudioCueStatistics[] statistics = new AudioCueStatistics[AudioLimits.IdCapacity];
        readonly long[] drops = new long[(int)AudioDropReason.Count];
        readonly double[] familyNext = new double[AudioLimits.FamilyCapacity];
        readonly Presentation[] presentations = new Presentation[32];
        readonly CombatAudioAccumulator accumulator = new();
        readonly Voice[] voices = new Voice[AudioLimits.VoiceCount];
        SoundBankSO[] banks;
        AudioBankRegistry registry;
        AudioSettingsModel settings;
        AudioContext context = AudioContext.Lobby;
        float combatRate, combatTokens, fadeSeconds, pausedGain, previousMusicGain;
        int combatBurst, combatFrame = -1, combatFrameStarts, presentationCursor, suspensionCount;
        int lobbyMusicPauseCount, lobbyMusicDuckCount;
        float lobbyMusicGain = 1f;
        double tokenTime;
        bool initialized, appPaused, focusLost, externalSuspended;
        SoundId requestedMusic;
        SoundId pendingUi;
        int pendingUiPriority;
        uint sessionVersion = 1;
        public uint SessionVersion => sessionVersion;

        public bool IsInitialized => initialized;
        public AudioContext Context => context;
        public AudioSettingsModel Settings => settings;
        public bool IsSuspended => appPaused || focusLost || externalSuspended || suspensionCount > 0;
        public bool IsLobbyMusicPaused => context == AudioContext.Lobby && lobbyMusicPauseCount > 0;
        public int ActiveVoiceCount { get { int count = 0; for (int i = 0; i < voices.Length; i++) if (voices[i] != null && voices[i].Active) count++; return count; } }
        public int BankCount => banks == null ? 0 : banks.Length;
        public AudioRuntimeConfigSO Configuration => configuration;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            if (Instance != null) Destroy(Instance.gameObject);
            Instance = null;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab != null) Instantiate(prefab);
        }
        void Awake()
        {
            if (initialized) return;
            if (configuration == null) return; // Explicitly initialized test/preview instances aren't the process service.
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Initialize(configuration, sources);
        }

        public void Initialize(AudioRuntimeConfigSO config, AudioSource[] authoredSources, bool persistPreferences = true)
        {
            if (initialized) throw new InvalidOperationException("Audio service is already initialized.");
            if (config == null || config.banks == null || authoredSources == null || authoredSources.Length != AudioLimits.VoiceCount)
                throw new ArgumentException("Audio configuration and exactly 16 authored sources are required.");
            for (int i = 0; i < authoredSources.Length; i++)
            {
                if (authoredSources[i] == null) throw new ArgumentException("Missing authored audio source.");
                for (int j = 0; j < i; j++) if (authoredSources[i] == authoredSources[j]) throw new ArgumentException("Duplicate audio source.");
            }
            // Validate all definitions before allocating native playback state or starting any loads.
            var seen = new bool[AudioLimits.IdCapacity];
            for (int bank = 0; bank < config.banks.Length; bank++)
            {
                if (config.banks[bank] == null || config.banks[bank].cues == null) throw new ArgumentException("Missing sound bank.");
                foreach (var definition in config.banks[bank].cues)
                {
                    if (definition == null || !AudioLimits.Valid(definition.id) || seen[(int)definition.id])
                        throw new ArgumentException("Invalid or duplicate sound ID.");
                    if ((int)definition.family < 0 || (int)definition.family >= AudioLimits.FamilyCapacity
                        || (int)definition.group < 0 || (int)definition.group > 3)
                        throw new ArgumentException("Invalid sound routing.");
                    seen[(int)definition.id] = true;
                }
            }
            configuration = config;
            banks = (SoundBankSO[])config.banks.Clone();
            combatRate = Mathf.Max(1, config.combatStartsPerSecond); combatBurst = Mathf.Clamp(config.combatBurst, 1, 3);
            combatTokens = combatBurst; tokenTime = Now;
            fadeSeconds = Mathf.Max(.02f, config.musicCrossfadeSeconds);
            pausedGain = Mathf.Clamp01(config.pausedMusicGain);
            for (int bank = 0; bank < banks.Length; bank++)
                foreach (var definition in banks[bank].cues)
                    cues[(int)definition.id] = new Cue { Definition = definition.Snapshot(), Bank = bank, Gain = Mathf.Clamp01(definition.gain) };
            for (int i = 0; i < voices.Length; i++)
            {
                SoundGroup group = i < 2 ? SoundGroup.Music : i < 6 ? SoundGroup.UI : i < 8 ? SoundGroup.Important : SoundGroup.Combat;
                voices[i] = new Voice { Source = authoredSources[i], Group = group, Output = config.Output(group) };
                ResetSource(voices[i]);
                authoredSources[i].outputAudioMixerGroup = config.Output(group);
            }
            registry = new AudioBankRegistry(banks);
            settings = new AudioSettingsModel(persistPreferences); previousMusicGain = settings.MusicGain;
            settings.Changed += SettingsChanged;
            UnityEngine.AudioSettings.OnAudioConfigurationChanged += AudioConfigurationChanged;
            initialized = true;
            for (int bank = 0; bank < banks.Length; bank++) if (banks[bank].loadOnStartup) registry.Acquire(bank);
        }

        static double Now => Time.unscaledTimeAsDouble;
        public bool TryPlay(SoundId id, float intensity = 1) => TryPlay(id, out _, intensity);
        public bool TryPlay(SoundId id, out AudioHandle handle, float intensity = 1)
        {
            using (RequestMarker.Auto())
            {
                handle = default;
                if (!ResolveRequest(id, intensity, out var cue)) return false;
                if (cue.Definition.loop && cue.Definition.group != SoundGroup.Music) return Drop(id, AudioDropReason.State);
                return Play(cue, id, intensity, null, out handle);
            }
        }
        public AudioHandle StartLoop(SoundId id, Component owner, float intensity = 1)
        {
            if (!ResolveRequest(id, intensity, out var cue)) return default;
            if (!cue.Definition.loop || cue.Definition.group == SoundGroup.Music || !OwnerAlive(owner))
            { Drop(id, AudioDropReason.State); return default; }
            Play(cue, id, intensity, owner, out var handle);
            return handle;
        }
        public bool PlayPresentation(SoundId id, ulong token)
        {
            if (token == 0) return Drop(id, AudioDropReason.Duplicate);
            for (int i = 0; i < presentations.Length; i++)
                if (presentations[i].Token == token && presentations[i].Id == id) return Drop(id, AudioDropReason.Duplicate);
            if (!TryPlay(id)) return false;
            RememberPresentation(id, token);
            return true;
        }
        /// <summary>One representative UI feedback per frame; successful outcomes outrank generic input.</summary>
        public bool QueueUiFeedback(SoundId id, ulong presentationToken = 0)
        {
            if (presentationToken != 0 && initialized)
            {
                for (int i = 0; i < presentations.Length; i++)
                    if (presentations[i].Token == presentationToken && presentations[i].Id == id) return Drop(id, AudioDropReason.Duplicate);
                // Consume the presentation attempt even if muted, coalesced or not ready. Never replay stale rewards later.
                RememberPresentation(id, presentationToken);
            }
            if (!ResolveRequest(id, 1, out var cue)) return false;
            if (cue.Definition.group != SoundGroup.UI && cue.Definition.group != SoundGroup.Important || cue.Definition.loop)
                return Drop(id, AudioDropReason.State);
            int priority = FeedbackPriority(id);
            if (pendingUi != SoundId.None)
            {
                if (priority <= pendingUiPriority) { statistics[(int)id].Coalesced++; return false; }
                statistics[(int)pendingUi].Coalesced++;
            }
            pendingUi = id; pendingUiPriority = priority;
            return true;
        }
        static int FeedbackPriority(SoundId id) => id == SoundId.StageClear || id == SoundId.StageDefeat ? 120
            : id == SoundId.BoxDanger ? 115 : id == SoundId.BossWarning ? 110 : id == SoundId.BossAttackWarning ? 100
            : id == SoundId.PlayerLevelUp ? 90 : id == SoundId.BattleStart ? 85 : id == SoundId.ItemAcquired ? 80
            : id == SoundId.RewardCrateOpen ? 70 : id == SoundId.PurchaseSuccess || id == SoundId.UpgradeSuccess ? 65
            : id == SoundId.RewardClaim ? 60 : id == SoundId.UiDenied ? 40
            : id == SoundId.UiPopupOpen || id == SoundId.UiPopupClose || id == SoundId.UiBack ? 30
            : id == SoundId.UiTab || id == SoundId.UiToggle ? 20 : 10;
        internal void FlushUiFeedback()
        {
            if (!initialized || pendingUi == SoundId.None) return;
            SoundId id = pendingUi; ClearUiFeedback();
            var cue = cues[(int)id];
            if (!Allowed(cue)) { Drop(id, AudioDropReason.State); return; }
            if (settings.SfxGain <= 0) { Drop(id, AudioDropReason.Muted); return; }
            Play(cue, id, 1, null, out _);
        }
        void RememberPresentation(SoundId id, ulong token)
        {
            presentations[presentationCursor] = new Presentation { Id = id, Token = token };
            presentationCursor = (presentationCursor + 1) % presentations.Length;
        }
        void ClearUiFeedback() { pendingUi = SoundId.None; pendingUiPriority = 0; }
        public void ReportImpact(SoundId id, float intensity = 1)
        {
            if (!ResolveRequest(id, intensity, out var cue)) return;
            if (cue.Definition.group != SoundGroup.Combat || cue.Definition.loop) { Drop(id, AudioDropReason.State); return; }
            if (accumulator.Report(id, cue.Definition.family, Mathf.Clamp01(intensity))) statistics[(int)id].Coalesced++;
        }
        internal void PlayAccumulated(SoundId id, float intensity)
        {
            var cue = cues[(int)id];
            if (!Allowed(cue)) { Drop(id, AudioDropReason.State); return; }
            Play(cue, id, intensity, null, out _);
        }

        bool ResolveRequest(SoundId id, float intensity, out Cue cue)
        {
            cue = null;
            if (!initialized || !AudioLimits.Valid(id) || (cue = cues[(int)id]) == null) return Drop(id, AudioDropReason.Missing);
            statistics[(int)id].Requests++;
            if (!cue.Definition.enabled || cue.Definition.intentionallySilent || !Allowed(cue)) return Drop(id, AudioDropReason.State);
            if (cue.Definition.group == SoundGroup.Music) requestedMusic = id;
            if (float.IsNaN(intensity) || float.IsInfinity(intensity) || intensity <= 0 || cue.Gain <= 0
                || (cue.Definition.group == SoundGroup.Music ? settings.MusicGain : settings.SfxGain) <= 0)
                return Drop(id, AudioDropReason.Muted);
            return true;
        }
        bool Allowed(Cue cue) => !IsSuspended && (cue.Definition.allowedContexts & context) != 0
            && (cue.Definition.group != SoundGroup.Combat || context == AudioContext.Playing)
            && (cue.Definition.group != SoundGroup.Music || (context != AudioContext.Result && !IsLobbyMusicPaused));

        bool Play(Cue cue, SoundId id, float intensity, Component owner, out AudioHandle handle)
        {
            handle = default;
            var definition = cue.Definition;
            bool music = definition.group == SoundGroup.Music;
            if (music) requestedMusic = id;
            if (registry.References(cue.Bank) == 0) return Drop(id, AudioDropReason.NotReady);
            if (music)
            {
                for (int i = 0; i < 2; i++)
                    if (voices[i].Active && voices[i].Id == id)
                    {
                        voices[i].TargetWeight = 1; voices[1 - i].TargetWeight = 0;
                        handle = Handle(i); return true;
                    }
            }
            double now = Now;
            int family = (int)definition.family;
            if (!music && (now < cue.Next || family != 0 && now < familyNext[family])) return Drop(id, AudioDropReason.Cooldown);
            RefillTokens(now);
            if (definition.group == SoundGroup.Combat
                && (combatTokens < 1 || combatFrame == Time.frameCount && combatFrameStarts >= 3)) return Drop(id, AudioDropReason.Limit);
            int active = 0;
            for (int i = 0; i < voices.Length; i++)
                if (voices[i].Active && (voices[i].Id == id || family != 0 && (int)cues[(int)voices[i].Id].Definition.family == family)) active++;
            if (!music && active >= Mathf.Clamp(definition.maxConcurrent, 1, AudioLimits.Count(definition.group))) return Drop(id, AudioDropReason.Limit);
            int clipIndex = SelectClip(cue);
            if (clipIndex < 0) return Drop(id, AudioDropReason.NotReady);
            int slot = FindSlot(definition);
            if (slot < 0) return Drop(id, AudioDropReason.PoolFull);
            bool existingMusic = music && (voices[0].Active || voices[1].Active);
            if (voices[slot].Active) StopSlot(slot);
            var voice = voices[slot];
            if (++voice.Generation == 0) ++voice.Generation;
            voice.Id = id; voice.Active = true; voice.Owner = owner; voice.OwnedLoop = owner != null;
            voice.Intensity = Mathf.Clamp01(intensity); voice.StartedFrame = Time.frameCount; voice.StartedAt = now;
            voice.Weight = music && existingMusic ? 0 : 1; voice.TargetWeight = 1;
            var source = voice.Source;
            source.clip = definition.clips[clipIndex]; source.loop = music || definition.loop;
            source.pitch = UnityEngine.Random.Range(Mathf.Clamp(definition.pitchMin, .25f, 2), Mathf.Clamp(definition.pitchMax, .25f, 2));
            source.priority = Mathf.Clamp(definition.priority, 0, 256);
            source.volume = Volume(voice); source.Play();
            cue.LastClip = clipIndex;
            if (music) voices[1 - slot].TargetWeight = 0;
            else
            {
                cue.Next = now + Mathf.Max(0, definition.cooldownSeconds);
                if (family != 0) familyNext[family] = cue.Next;
            }
            if (definition.group == SoundGroup.Combat)
            {
                combatTokens -= 1;
                if (combatFrame != Time.frameCount) { combatFrame = Time.frameCount; combatFrameStarts = 0; }
                combatFrameStarts++;
            }
            statistics[(int)id].Plays++;
            handle = Handle(slot);
            return true;
        }
        int SelectClip(Cue cue)
        {
            var clips = cue.Definition.clips;
            if (clips.Length == 0) return -1;
            // Prefer a loaded alternative to the previous clip; never trigger a load here.
            int start = UnityEngine.Random.Range(0, clips.Length);
            for (int offset = 0; offset < clips.Length; offset++)
            {
                int index = (start + offset) % clips.Length;
                if (index != cue.LastClip && clips[index] != null && clips[index].loadState == AudioDataLoadState.Loaded) return index;
            }
            return cue.LastClip >= 0 && clips[cue.LastClip] != null && clips[cue.LastClip].loadState == AudioDataLoadState.Loaded ? cue.LastClip : -1;
        }
        int FindSlot(SoundCueDefinition definition)
        {
            int start = AudioLimits.First(definition.group), end = start + AudioLimits.Count(definition.group), victim = -1;
            for (int i = start; i < end; i++)
            {
                var voice = voices[i];
                if (voice.Source == null) { if (voice.Active) StopSlot(i); continue; }
                if (!voice.Active) return i;
                if (definition.group == SoundGroup.Music)
                { if (victim < 0 || voice.Weight < voices[victim].Weight) victim = i; }
                else if (voice.Source.priority > definition.priority
                    && (victim < 0 || voice.Source.priority > voices[victim].Source.priority
                        || voice.Source.priority == voices[victim].Source.priority && voice.StartedAt < voices[victim].StartedAt)) victim = i;
            }
            return victim;
        }
        void RefillTokens(double now)
        { combatTokens = Mathf.Min(combatBurst, combatTokens + (float)Math.Max(0, now - tokenTime) * combatRate); tokenTime = now; }
        AudioHandle Handle(int slot) => new(slot, voices[slot].Generation, GetInstanceID());
        public bool IsAlive(AudioHandle handle) => initialized && handle.Service == GetInstanceID() && handle.IsValid
            && handle.Slot >= 0 && handle.Slot < voices.Length && voices[handle.Slot].Active && voices[handle.Slot].Generation == handle.Generation;
        public void Stop(AudioHandle handle)
        {
            if (!IsAlive(handle)) return;
            if (voices[handle.Slot].Group == SoundGroup.Music && voices[handle.Slot].Id == requestedMusic) requestedMusic = SoundId.None;
            StopSlot(handle.Slot);
        }
        public void StopAll()
        {
            ClearUiFeedback();
            accumulator.Clear();
            requestedMusic = SoundId.None;
            for (int i = 0; i < voices.Length; i++) if (voices[i] != null) StopSlot(i);
        }
        void StopSlot(int slot)
        {
            var voice = voices[slot]; ResetSource(voice);
            voice.Active = voice.Paused = voice.OwnedLoop = false; voice.Owner = null; voice.Id = SoundId.None;
            voice.Weight = voice.TargetWeight = 1;
        }
        static void ResetSource(Voice voice)
        {
            var source = voice.Source;
            if (source == null) return;
            source.Stop(); source.clip = null; source.playOnAwake = false; source.loop = false;
            source.pitch = 1; source.volume = 0; source.priority = 128; source.spatialBlend = 0; source.dopplerLevel = 0;
            source.ignoreListenerPause = false; source.ignoreListenerVolume = false;
            source.mute = false; source.panStereo = 0; source.outputAudioMixerGroup = voice.Output;
        }
        float Volume(Voice voice)
        {
            var cue = cues[(int)voice.Id];
            float gain = cue.Gain * voice.Intensity * voice.Weight;
            if (voice.Group != SoundGroup.Music) return gain * settings.SfxGain;
            float state = context == AudioContext.Lobby ? lobbyMusicGain : context == AudioContext.Paused ? pausedGain : 1f;
            return gain * settings.MusicGain * state;
        }

        void Update() { if (initialized) Tick(Time.unscaledDeltaTime); }
        internal void Tick(float unscaledDelta)
        {
            using (TickMarker.Auto())
            {
                registry.Tick();
                accumulator.Flush(this);
                // Both music voices share one fade. Resume from the pre-video level when playback continues.
                if (!IsLobbyMusicPaused && (lobbyMusicDuckCount > 0 || lobbyMusicGain < 1f))
                    lobbyMusicGain = Mathf.MoveTowards(lobbyMusicGain, lobbyMusicDuckCount > 0 ? LobbyDuckGain : 1f,
                        Mathf.Max(0f, unscaledDelta) * (1f - LobbyDuckGain) / LobbyDuckSeconds);
                for (int i = 0; i < voices.Length; i++)
                {
                    var voice = voices[i];
                    if (!voice.Active) continue;
                    if (!ReconcileVoice(i)) continue;
                    if (voice.Paused) continue;
                    if (voice.Group == SoundGroup.Music)
                    {
                        voice.Weight = Mathf.MoveTowards(voice.Weight, voice.TargetWeight, Mathf.Max(0, unscaledDelta) / fadeSeconds);
                        if (voice.TargetWeight == 0 && voice.Weight <= 0) { StopSlot(i); continue; }
                    }
                    if (!voice.Source.loop && Time.frameCount > voice.StartedFrame + 1 && !voice.Source.isPlaying) { StopSlot(i); continue; }
                    voice.Source.volume = Volume(voice);
                }
            }
        }
        static bool OwnerAlive(Component owner) => owner != null && owner.gameObject.activeInHierarchy
            && (!(owner is Behaviour behaviour) || behaviour.isActiveAndEnabled);
        bool ReconcileVoice(int slot)
        {
            var voice = voices[slot]; var cue = cues[(int)voice.Id];
            if (voice.Source == null) { StopSlot(slot); return false; }
            bool retainPausedLoop = voice.Group == SoundGroup.Combat && voice.OwnedLoop && context == AudioContext.Paused;
            if (voice.OwnedLoop && !OwnerAlive(voice.Owner)
                || !retainPausedLoop && ((cue.Definition.allowedContexts & context) == 0
                    || voice.Group == SoundGroup.Combat && context != AudioContext.Playing
                    || voice.Group == SoundGroup.Music && context == AudioContext.Result))
            { StopSlot(slot); return false; }
            bool pause = IsSuspended || retainPausedLoop || (voice.Group == SoundGroup.Music && IsLobbyMusicPaused);
            if (pause && !voice.Source.loop) { StopSlot(slot); return false; }
            if (pause && !voice.Paused) { voice.Source.Pause(); voice.Paused = true; }
            else if (!pause && voice.Paused) { voice.Source.UnPause(); voice.Paused = false; }
            return true;
        }
        public void SetContext(AudioContext value)
        {
            if (context == value) return;
            context = value; accumulator.Clear(); ClearUiFeedback();
            if (value == AudioContext.Result) requestedMusic = SoundId.None;
            if (!initialized) return;
            for (int i = 0; i < voices.Length; i++) if (voices[i].Active) ReconcileVoice(i);
        }
        public void ResetSession()
        {
            if (++sessionVersion == 0) ++sessionVersion;
            lobbyMusicPauseCount = lobbyMusicDuckCount = 0;
            lobbyMusicGain = 1f;
            StopAll(); requestedMusic = SoundId.None;
            Array.Clear(presentations, 0, presentations.Length); presentationCursor = 0;
            Array.Clear(familyNext, 0, familyNext.Length);
            for (int i = 0; i < cues.Length; i++) if (cues[i] != null) cues[i].Next = 0;
            combatTokens = combatBurst; tokenTime = Now; combatFrame = -1; combatFrameStarts = 0;
        }
        public void SetExternalSuspended(bool value) { externalSuspended = value; ReconcileAll(); }
        // Pause both sides of a lobby crossfade without suspending UI or video audio.
        public IDisposable AcquireLobbyMusicPause()
        {
            if (!initialized || context != AudioContext.Lobby) return null;
            if (++lobbyMusicPauseCount == 1) ReconcileAll();
            return new LobbyMusicScope(this, pause: true);
        }
        public IDisposable AcquireLobbyMusicDuck()
        {
            if (!initialized || context != AudioContext.Lobby) return null;
            lobbyMusicDuckCount++;
            return new LobbyMusicScope(this, pause: false);
        }
        sealed class LobbyMusicScope : IDisposable
        {
            GameAudioService owner;
            readonly uint session;
            readonly bool pause;
            internal LobbyMusicScope(GameAudioService owner, bool pause)
            { this.owner = owner; session = owner.SessionVersion; this.pause = pause; }
            public void Dispose()
            {
                var target = owner;
                owner = null;
                if (target == null || target.SessionVersion != session) return;
                if (!pause) target.lobbyMusicDuckCount--;
                else if (--target.lobbyMusicPauseCount == 0 && target.context == AudioContext.Lobby) target.ReconcileAll();
            }
        }
        public IDisposable AcquireSuspension()
        { suspensionCount++; ReconcileAll(); return new Suspension(this); }
        sealed class Suspension : IDisposable
        {
            GameAudioService owner;
            internal Suspension(GameAudioService owner) { this.owner = owner; }
            public void Dispose() { var target = owner; owner = null; if (target != null) { target.suspensionCount = Math.Max(0, target.suspensionCount - 1); target.ReconcileAll(); } }
        }
        void ReconcileAll()
        {
            if (!initialized) return;
            accumulator.Clear();
            if (IsSuspended) ClearUiFeedback();
            for (int i = 0; i < voices.Length; i++) if (voices[i].Active) ReconcileVoice(i);
            if (!IsSuspended && !IsLobbyMusicPaused && requestedMusic != SoundId.None && settings.MusicGain > 0 && !voices[0].Active && !voices[1].Active)
                TryPlay(requestedMusic);
        }
        internal void AudioConfigurationChanged(bool deviceChanged)
        {
            if (!initialized) return;
            accumulator.Clear();
            for (int i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (!voice.Active) continue;
                if (voice.Source == null || voice.Source.clip == null || !voice.Source.loop) { StopSlot(i); continue; }
                if (ReconcileVoice(i) && !voice.Paused && voice.Source.clip.loadState == AudioDataLoadState.Loaded)
                    voice.Source.Play();
            }
            ReconcileAll();
        }
        void SettingsChanged()
        {
            if (settings.SfxGain <= 0)
            { accumulator.Clear(); ClearUiFeedback(); for (int i = 2; i < voices.Length; i++) if (voices[i].Active) StopSlot(i); }
            if (settings.MusicGain <= 0) { for (int i = 0; i < 2; i++) if (voices[i].Active) StopSlot(i); }
            else if (previousMusicGain <= 0 && requestedMusic != SoundId.None) TryPlay(requestedMusic);
            previousMusicGain = settings.MusicGain;
            for (int i = 0; i < voices.Length; i++) if (voices[i].Active) voices[i].Source.volume = Volume(voices[i]);
        }
        void OnApplicationPause(bool value) { appPaused = value; ReconcileAll(); if (value) settings?.Save(); }
        void OnApplicationFocus(bool value) { if (!Application.isEditor) { focusLost = !value; ReconcileAll(); } }
        void OnApplicationQuit() => settings?.Save();
        void OnDisable() { if (initialized) StopAll(); }
        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (!initialized) return;
            settings.Changed -= SettingsChanged; settings.Save(); StopAll(); registry.Shutdown(); initialized = false;
            UnityEngine.AudioSettings.OnAudioConfigurationChanged -= AudioConfigurationChanged;
        }

        public AudioBankLease AcquireBank(SoundBankSO bank)
        {
            if (!initialized) throw new InvalidOperationException("Audio service is not initialized.");
            int index = Array.IndexOf(banks, bank);
            if (index < 0) throw new ArgumentException("Bank is not registered in the runtime configuration.");
            registry.Acquire(index); return new AudioBankLease(this, index);
        }
        public async Task<AudioBankLease> PrepareBankAsync(SoundBankSO bank, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lease = AcquireBank(bank); double deadline = Time.realtimeSinceStartupAsDouble + 10;
            try
            {
                while (!lease.IsReady)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (lease.HasFailed || Time.realtimeSinceStartupAsDouble >= deadline) throw new InvalidOperationException("Audio bank did not finish loading.");
                    await Task.Yield();
                }
                cancellationToken.ThrowIfCancellationRequested(); return lease;
            }
            catch { lease.Dispose(); throw; }
        }
        public bool IsBankReady(int index) => initialized && index >= 0 && index < registry.Count && registry.Ready(index);
        public bool HasBankFailed(int index) => !initialized || index < 0 || index >= registry.Count || registry.Failed(index);
        public int BankReferences(int index) => initialized && index >= 0 && index < registry.Count ? registry.References(index) : 0;
        public SoundBankSO GetBank(int index) => banks[index];
        internal void ReleaseBank(int index)
        {
            if (!initialized) return;
            // A startup bank owns a permanent reference independent of callers' leases.
            if (registry.References(index) == 1)
                for (int i = 0; i < voices.Length; i++) if (voices[i].Active && cues[(int)voices[i].Id].Bank == index) StopSlot(i);
            registry.Release(index);
        }
        public AudioCueStatistics Statistics(SoundId id) => AudioLimits.Valid(id) ? statistics[(int)id] : default;
        public long DropCount(AudioDropReason reason) => drops[(int)reason];
        bool Drop(SoundId id, AudioDropReason reason)
        { drops[(int)reason]++; if (AudioLimits.Valid(id)) statistics[(int)id].Drops++; return false; }
        public AudioVoiceInfo VoiceInfo(int index) => new(index, voices[index].Id, voices[index].Group, voices[index].Source, voices[index].Active, voices[index].Paused);
        public float RuntimeGain(SoundId id) => AudioLimits.Valid(id) && cues[(int)id] != null ? cues[(int)id].Gain : 0;
        public void SetRuntimeGain(SoundId id, float value)
        {
            if (!AudioLimits.Valid(id) || cues[(int)id] == null || float.IsNaN(value) || float.IsInfinity(value)) return;
            cues[(int)id].Gain = Mathf.Clamp01(value);
            for (int i = 0; i < voices.Length; i++) if (voices[i].Active && voices[i].Id == id) voices[i].Source.volume = Volume(voices[i]);
        }
    }
}
