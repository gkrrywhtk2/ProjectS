using System;

[Serializable]
public sealed class RemoteLocalizedMailText : RemoteLocalizedText { }

[Serializable]
public sealed class RemoteMail
{
    public string mailId;
    public string scope;
    public string itemId;
    public int quantity;
    public RemoteLocalizedMailText title;
    public RemoteLocalizedMailText body;
    public long sentAt;
    public long expiresAt;
    public bool claimed;
}

[Serializable]
public sealed class RemoteMailListResponse
{
    public RemoteMail[] items;
    public long serverNow;
}

[Serializable]
public sealed class RemoteMailClaimRequest
{
    public string mailId;
    public string requestId;
    public int expectedSnapshotVersion;
}

[Serializable]
public sealed class RemoteMailClaimResponse
{
    public string mailId;
    public string requestId;
    public bool replayed;
    public RemoteEconomySnapshotResponse snapshot;
}

[Serializable]
public sealed class RemoteMailClaimFailure
{
    public string mailId;
    public string error;
}

[Serializable]
public sealed class RemoteMailDismissRequest
{
    public string[] mailIds;
}

[Serializable]
public sealed class RemoteMailDismissResponse
{
    public string[] dismissedMailIds;
}
