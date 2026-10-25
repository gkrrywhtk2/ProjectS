using UnityEngine.Localization.Settings;

public static class SkillUnlockText
{
    static string Language => LocalizationSettings.SelectedLocale?.Identifier.Code ?? "ko";
    public static string Locked(int level) => Language.StartsWith("ja") ? $"プレイヤーLv.{level}で解放"
        : Language.StartsWith("en") ? $"Unlock at player Lv.{level}" : $"플레이어 Lv.{level}에 해금";
    public static string ShortLocked(int level) => Language.StartsWith("ja") ? $"Lv.{level} 解放"
        : Language.StartsWith("en") ? $"Unlock Lv.{level}" : $"Lv.{level} 해금";
    public static string StoredPieces(int amount) => Language.StartsWith("ja") ? $"欠片保管 {amount}"
        : Language.StartsWith("en") ? $"Pieces stored: {amount}" : $"조각 보관 {amount}";
    public static string Signature => Language.StartsWith("ja") ? "対象ヒーローの初期スキルとして使用可能"
        : Language.StartsWith("en") ? "Available as its hero's starting skill"
        : "해당 영웅의 기본 스킬로는 사용 가능";
}
