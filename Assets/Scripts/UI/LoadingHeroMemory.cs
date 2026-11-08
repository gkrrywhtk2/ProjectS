using UnityEngine;

/// <summary>Device-local presentation hint only; never grants ownership or changes the account's loadout.</summary>
public static class LoadingHeroMemory
{
    public const string PreferenceKey = "ProjectS.Loading.LastHeroId.v1";
    public static string LastHeroId => PlayerPrefs.GetString(PreferenceKey, NewPlayerBaselineV2.DefaultSelectedHeroId);
    static bool dirty;

    public static void Remember(HeroData hero)
    {
        if (!Application.isPlaying || CombatSessionContext.IsTutorial || hero == null
            || string.IsNullOrEmpty(hero.HeroId) || LastHeroId == hero.HeroId) return;
        PlayerPrefs.SetString(PreferenceKey, hero.HeroId);
        dirty = true;
    }

    public static void Flush()
    {
        if (!dirty) return;
        PlayerPrefs.Save();
        dirty = false;
    }
}
