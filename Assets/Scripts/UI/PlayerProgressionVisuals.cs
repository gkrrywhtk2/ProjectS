using TMPro;
using UnityEngine;

/// <summary>References copied from the downloaded UI pack by the editor installer.</summary>
public sealed class PlayerProgressionVisuals : ScriptableObject
{
    public const string ResourcePath = "UI/PlayerProgressionVisuals";
    public GameObject levelUpPrefab;
    public Sprite rays, glow, star, goldDungeon, gemDungeon, boss;
    public Sprite[] confetti;
    public TMP_FontAsset font;
    public TMP_FontAsset koreanFont, japaneseFont;
}
