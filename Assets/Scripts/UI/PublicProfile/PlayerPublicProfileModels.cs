using System;
using System.Threading;
using System.Threading.Tasks;

public interface IRemotePublicProfileReader
{
    Task<PlayerPublicProfileResponse> LoadPublicProfileAsync(string playerId, CancellationToken cancellationToken = default);
}

[Serializable]
public sealed class PlayerPublicProfileResponse
{
    public int schemaVersion;
    public long serverNow;
    public PublicPlayerIdentity profile;
    public PublicPlayerLoadout loadout;
}

[Serializable]
public sealed class PublicPlayerIdentity
{
    public string playerId;
    public string displayName;
    public string countryCode;
    public string profileIconId;
    public int playerLevel;
    public int version;
}

[Serializable]
public sealed class PublicPlayerLoadout
{
    public string status;
    public long savedAt;
    public int snapshotVersion;
    public string contentVersion;
    public PublicSelectedHero selectedHero;
    public PublicRuneSlot[] slots;
    public bool HasHero => (status == "READY" || status == "PARTIAL")
        && !string.IsNullOrEmpty(selectedHero?.heroId) && selectedHero.heroLevel > 0;
}

[Serializable]
public sealed class PublicSelectedHero
{
    public string heroId;
    public int heroLevel;
}

[Serializable]
public sealed class PublicRuneSlot
{
    public int slotIndex;
    public string status;
    public int unlockHeroLevel;
    public string runeDefinitionId;
    public int grade;
    public PublicRuneEffect[] effects;
}

[Serializable]
public sealed class PublicRuneEffect
{
    public string effectType;
    public float value;
    public int skillId;
}
