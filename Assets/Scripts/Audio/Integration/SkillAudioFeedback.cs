using ProjectS.Audio;

/// <summary>Reports authored skill events; the shared service coalesces and limits playback.</summary>
public static class SkillAudioFeedback
{

    public static void ReportCast(int skillId)
    {
        SoundId id = CastId(skillId);
        if (id != SoundId.None) GameAudioService.Instance?.ReportImpact(id);
    }

    public static void ReportAppliedDamage(int skillId, float appliedDamage)
    {
        // Only committed positive damage. A score boss has no decreasing HP pool.
        if (!(appliedDamage > 0f) || float.IsInfinity(appliedDamage))
            return;
        SoundId id = HitId(skillId);
        if (id != SoundId.None) GameAudioService.Instance?.ReportImpact(id);
    }
    public static void ReportEnd(int skillId)
    {
        if (skillId == 10) GameAudioService.Instance?.ReportImpact(SoundId.EnhancementCircleEnd);
    }

    static SoundId CastId(int skillId) => skillId switch
    {
        0 => SoundId.ShurikenCast,
        1 => SoundId.DiscoBallCast,
        2 => SoundId.ElectroShockCast,
        3 => SoundId.FireBallCast,
        4 => SoundId.CorruptionBallCast,
        5 => SoundId.BallLightningCast,
        6 => SoundId.WaterCannonCast,
        7 => SoundId.FlameBurstCast,
        8 => SoundId.BarrelRollCast,
        9 => SoundId.TornadoCast,
        10 => SoundId.EnhancementCircleCast,
        _ => SoundId.None
    };
    static SoundId HitId(int skillId) => skillId switch
    {
        0 => SoundId.ShurikenHit,
        1 => SoundId.DiscoBallHit,
        2 => SoundId.ElectroShockHit,
        3 => SoundId.FireBallHit,
        4 => SoundId.CorruptionBallHit,
        5 => SoundId.BallLightningHit,
        6 => SoundId.WaterCannonHit,
        7 => SoundId.FlameBurstHit,
        8 => SoundId.BarrelRollHit,
        9 => SoundId.TornadoHit,
        _ => SoundId.None
    };
}
