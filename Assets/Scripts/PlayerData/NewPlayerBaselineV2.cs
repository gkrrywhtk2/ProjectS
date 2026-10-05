using System;

/// <summary>
/// Immutable starting-state contract for newly-created players after the
/// server-only guest boundary. V1 remains unchanged for existing players.
/// </summary>
public static class NewPlayerBaselineV2
{
    public const int Version = 2;
    public const string DefaultDisplayName = "Player";
    public const string DefaultEquippedProfileIconId = "";
    public const bool InitialTutorialComplete = false;
    public const int InitialGold = 0;
    public const int InitialGem = 0;
    public const int InitialNormalKey = 0;
    public const int InitialEpicKey = 0;
    public const int InitialDungeonKey = 1;
    public const int DefaultMaxEnergy = 30;
    public const int InitialEnergy = DefaultMaxEnergy;
    public const int EnergyRecoverySeconds = 300;
    public const string DefaultSelectedHeroId = "hero_shuri";
    public const int DefaultHeroLevel = 1;
    public const int MinimumSkillLevel = 1;
    public const bool InitialStageProgressIsEmpty = true;
    public const int InitialRuneInstanceCount = 0;
    public const int InitialBoxLevel = 1;
    public const string DefaultBoxSkinId = "4000";

    public static bool ApplyFreshHeroCollection(UserHeroCollectionData data)
    {
        if (data?.heroes == null)
        {
            return false;
        }

        HeroProgressData defaultHero = null;
        for (int index = 0; index < data.heroes.Count; index++)
        {
            HeroProgressData candidate = data.heroes[index];
            if (candidate != null && string.Equals(
                    candidate.heroId,
                    DefaultSelectedHeroId,
                    StringComparison.Ordinal))
            {
                defaultHero = candidate;
                break;
            }
        }

        if (defaultHero == null)
        {
            return false;
        }

        bool hasChanged = !defaultHero.isOwned
            || defaultHero.level < DefaultHeroLevel
            || !string.Equals(data.selectedHeroId, DefaultSelectedHeroId, StringComparison.Ordinal);
        defaultHero.isOwned = true;
        defaultHero.level = Math.Max(DefaultHeroLevel, defaultHero.level);
        defaultHero.exp = Math.Max(0, defaultHero.exp);
        data.selectedHeroId = DefaultSelectedHeroId;
        return hasChanged;
    }
}
