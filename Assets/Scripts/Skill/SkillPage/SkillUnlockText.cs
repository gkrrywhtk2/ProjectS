public static class SkillUnlockText
{
    public static string Locked(int level) => ProjectSLocalization.Runtime("skill.unlock.player_level", level);
    public static string ShortLocked(int level) => ProjectSLocalization.Runtime("skill.unlock.short", level);
    public static string StoredPieces(int amount) => ProjectSLocalization.Runtime("skill.pieces.stored", amount);
    public static string Signature => ProjectSLocalization.Runtime("skill.signature");
}
