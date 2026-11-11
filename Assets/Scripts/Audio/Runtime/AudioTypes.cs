using System;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("ProjectS.Audio.EditorTests")]
[assembly: InternalsVisibleTo("ProjectS.Audio.PlayModeTests")]

namespace ProjectS.Audio
{
    // Serialized values are permanent. Append IDs; never renumber existing assets.
    public enum SoundId
    {
        None = 0, UiConfirm = 1, UiBack = 2, UiTab = 3, UiPopupOpen = 4,
        UiPopupClose = 5, UiToggle = 6, UiDenied = 7, RewardClaim = 8,
        ItemAcquired = 9, PlayerLevelUp = 10, StageClear = 11, StageDefeat = 12,
        UpgradeSuccess = 13, PurchaseSuccess = 14, InsufficientCurrency = 15,
        RewardCrateOpen = 16, BossWarning = 17, BoxDanger = 18,
        LobbyMusic = 20, CombatMusic = 21, BossMusic = 22, GoldDungeonMusic = 23, GemDungeonMusic = 24,
        TitleMusic = 25,
        HitSmall = 40, KillSmall = 41, SkillCast = 42, BoxDamage = 43, SkillLoop = 44,
        BattleStart = 46, BossAttackWarning = 47,
        ShurikenCast = 60, ShurikenHit = 61,
        DiscoBallCast = 70, DiscoBallHit = 71,
        ElectroShockCast = 72, ElectroShockHit = 73,
        FireBallCast = 74, FireBallHit = 75,
        CorruptionBallCast = 76, CorruptionBallHit = 77,
        BallLightningCast = 78, BallLightningHit = 79,
        WaterCannonCast = 80, WaterCannonHit = 81,
        FlameBurstCast = 82, FlameBurstHit = 83,
        BarrelRollCast = 84, BarrelRollHit = 85,
        TornadoCast = 86, TornadoHit = 87,
        EnhancementCircleCast = 88, EnhancementCircleEnd = 89, TornadoWind = 90,
        ForestMusic = 100, SeaMusic = 101, DesertMusic = 102, ShadowCityMusic = 103, FireFortressMusic = 104
    }

    public enum SoundGroup { Music, UI, Important, Combat }
    public enum SoundFamily { None, Impact, Kill, Cast, BoxDamage, Rejection, Warning }
    [Flags] public enum AudioContext
    {
        None = 0, Lobby = 1, Entry = 2, Playing = 4, Paused = 8, Result = 16, Title = 32,
        All = Lobby | Entry | Playing | Paused | Result | Title
    }
    public enum AudioDropReason { Missing, State, Muted, NotReady, Cooldown, Limit, PoolFull, Duplicate, Count }

    public static class AudioLimits
    {
        public const int IdCapacity = 128, FamilyCapacity = 16, VoiceCount = 16;
        public static bool Valid(SoundId id) => (int)id > 0 && (int)id < IdCapacity;
        public static int First(SoundGroup group) => group == SoundGroup.Music ? 0 : group == SoundGroup.UI ? 2 : group == SoundGroup.Important ? 6 : 8;
        public static int Count(SoundGroup group) => group == SoundGroup.Music || group == SoundGroup.Important ? 2 : group == SoundGroup.UI ? 4 : 8;
    }

    public readonly struct AudioHandle
    {
        internal readonly int Slot;
        internal readonly uint Generation;
        internal readonly int Service;
        internal AudioHandle(int slot, uint generation, int service) { Slot = slot; Generation = generation; Service = service; }
        public bool IsValid => Generation != 0;
    }

    public struct AudioCueStatistics
    {
        public long Requests, Plays, Drops, Coalesced;
    }

    public readonly struct AudioVoiceInfo
    {
        public readonly int Slot;
        public readonly SoundId Id;
        public readonly SoundGroup Group;
        public readonly AudioClip Clip;
        public readonly bool Active, Paused, Loop;
        public readonly float Volume;
        internal AudioVoiceInfo(int slot, SoundId id, SoundGroup group, AudioSource source, bool active, bool paused)
        { Slot = slot; Id = id; Group = group; Clip = source != null ? source.clip : null; Active = active; Paused = paused; Loop = source != null && source.loop; Volume = source != null ? source.volume : 0; }
    }
}
