using System;

[Serializable]
public sealed class RemotePlayerBootstrapResponse
{
    public RemotePlayerState state;
    public bool created;
}

[Serializable]
public sealed class RemotePlayerProfileResponse
{
    public RemotePlayerState state;
}

[Serializable]
public sealed class RemotePlayerMutationResponse
{
    public RemotePlayerState state;
    public string requestId;
    public string command;
    public bool replayed;
    public string migrationStatus;
}

[Serializable]
public sealed class RemotePlayerState
{
    public string playerId;
    public int schemaVersion;
    public int version;
    public RemotePlayerProfile profile;
    public string profileMigrationVersion;
    public long createdAt;
    public long updatedAt;
}

[Serializable]
public sealed class RemotePlayerProfile
{
    public string displayName;
    public string equippedProfileIconId;
    public bool tutorialComplete;
}

[Serializable]
internal sealed class RemoteProfileMutationRequest
{
    public string requestId;
    public int expectedVersion;
    public RemotePlayerProfile profile;
}

[Serializable]
internal sealed class RemoteLegacyProfileMigrationRequest
{
    public string requestId;
    public int expectedVersion;
    public RemotePlayerProfile profile;
}

[Serializable]
internal sealed class RemotePlayerErrorResponse
{
    public string error;
}
