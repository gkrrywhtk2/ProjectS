using System;

/// <summary>
/// Immutable starting-state contract for a player that is created after the
/// server-only guest boundary. A future starting experience must use a new
/// version instead of changing these values in place.
/// </summary>
public static class NewPlayerBaselineV1
{
    public const int Version = 1;
    public const string DefaultDisplayName = "Player";
    public const string DefaultEquippedProfileIconId = "";
    public const bool InitialTutorialComplete = false;
    public const int InitialGold = 0;
    public const int InitialGem = 0;
    public const int InitialNormalKey = 0;
    public const int InitialEpicKey = 0;
    public const int InitialDungeonKey = 0;
    public const int InitialEnergy = 0;
    public const int DefaultMaxEnergy = 30;
    public const int EnergyRecoverySeconds = 300;
    public const string DefaultSelectedHeroId = "hero_shuri";
    public const int DefaultHeroLevel = 1;
    public const int MinimumSkillLevel = 1;
    public const bool InitialStageProgressIsEmpty = true;
    public const int InitialRuneInstanceCount = 0;
    public const int InitialBoxLevel = 1;
    public const string DefaultBoxSkinId = "4000";

    /// <summary>
    /// Applies the hero portion only to a newly-created local cache after its
    /// entries have been populated from the current hero catalog.
    /// </summary>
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
