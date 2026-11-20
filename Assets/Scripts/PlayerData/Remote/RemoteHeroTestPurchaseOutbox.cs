using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>The versioned development purchase contract, in gems.</summary>
public static class GooglePlayTestHeroCatalog
{
    public const int CurrentVersion = 1;
    public static bool TryGetCost(string heroId, int version, out int cost)
    {
        cost = 0;
        if (version != CurrentVersion) return false;
        switch (heroId)
        {
            case "hero_cozic": case "hero_dunk": case "hero_soni": cost = 1000; break;
            case "hero_hook": case "hero_opti": cost = 1500; break;
            case "hero_enerzen": cost = 2000; break;
            case "hero_firero": cost = 3000; break;
            default: return false;
        }
        return true;
    }
}

[Serializable]
public sealed class PendingRemoteHeroTestPurchase
{
    public int schemaVersion = 1;
    public string environment = "dev";
    public string playerId;
    public RemoteHeroTestPurchaseRequest request;
    public int baselineGem;
    public int baselineGold;
    public int catalogVersion;
    public int expectedCost;
}

/// <summary>
/// One account-scoped, durable test command. An uncertain command is retained
/// until a verified response is projected or bootstrap recovers the operation.
/// </summary>
public sealed class RemoteHeroTestPurchaseOutbox
{
    const int MaxBytes = 16384;
    readonly string root;
    public RemoteHeroTestPurchaseOutbox() : this(Path.Combine(Application.persistentDataPath, "ProjectS", "hero-test-outbox")) { }
    public RemoteHeroTestPurchaseOutbox(string directory)
    {
        root = !string.IsNullOrWhiteSpace(directory) ? directory : throw new ArgumentException("An outbox directory is required.", nameof(directory));
    }
    string FilePath(string playerId)
    {
        if (!Guid.TryParse(playerId, out var player)) throw new ArgumentException("A player ID is required.", nameof(playerId));
        using SHA256 hash = SHA256.Create();
        string key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(player.ToString("D")))).Replace("-", "").ToLowerInvariant();
        return Path.Combine(root, "dev", key, "pending.json");
    }
    public PendingRemoteHeroTestPurchase Load(string playerId)
    {
        string path = FilePath(playerId);
        if (!File.Exists(path)) return null;
        if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException("The test hero purchase journal is too large.");
        PendingRemoteHeroTestPurchase entry;
        try { entry = JsonUtility.FromJson<PendingRemoteHeroTestPurchase>(File.ReadAllText(path)); }
        catch (Exception error) { throw new InvalidDataException("The test hero purchase journal is unreadable.", error); }
        if (!Valid(entry, playerId)) throw new InvalidDataException("The test hero purchase journal is invalid.");
        return entry;
    }
    public PendingRemoteHeroTestPurchase Save(string playerId, RemoteHeroTestPurchaseRequest request, RemoteWalletState wallet)
    {
        PlayerAccountReset.ThrowIfBlocked();
        if (Load(playerId) != null) throw new InvalidOperationException("A test hero purchase must be recovered first.");
        if (!GooglePlayTestHeroCatalog.TryGetCost(request?.heroId, GooglePlayTestHeroCatalog.CurrentVersion, out int cost))
            throw new ArgumentException("The test hero is not in the purchase catalog.", nameof(request));
        var entry = new PendingRemoteHeroTestPurchase { schemaVersion = 2, playerId = Guid.Parse(playerId).ToString("D"), request = request,
            baselineGem = wallet?.gem ?? int.MinValue, baselineGold = wallet?.gold ?? -1,
            catalogVersion = GooglePlayTestHeroCatalog.CurrentVersion, expectedCost = cost };
        if (!Valid(entry, playerId)) throw new ArgumentException("The test hero purchase request is invalid.", nameof(request));
        string path = FilePath(playerId);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(entry));
            if (bytes.Length > MaxBytes) throw new InvalidDataException("The test hero purchase journal is too large.");
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return Load(playerId);
    }
    public void Remove(string playerId, string requestId)
    {
        var entry = Load(playerId);
        if (entry == null || entry.request.requestId != requestId) throw new InvalidOperationException("The test hero purchase journal does not match.");
        File.Delete(FilePath(playerId));
    }
    public void ClearForAccountReset(string playerId)
    {
        string path = FilePath(playerId);
        if (File.Exists(path)) File.Delete(path);
    }
    public static int ExpectedCost(PendingRemoteHeroTestPurchase entry) => entry?.schemaVersion == 1 ? 1000 : entry?.expectedCost ?? 0;

    static bool Valid(PendingRemoteHeroTestPurchase entry, string playerId)
    {
        if (entry == null || (entry.schemaVersion != 1 && entry.schemaVersion != 2) || entry.environment != "dev"
            || !Guid.TryParse(playerId, out var player) || entry.playerId != player.ToString("D")
            || entry.request == null || entry.request.command != "PurchaseHeroTest"
            || !Guid.TryParseExact(entry.request.requestId, "N", out _)
            || string.IsNullOrWhiteSpace(entry.request.contentVersion) || entry.request.contentVersion.Length > 128
            || entry.request.expectedSnapshotVersion < 0 || entry.request.expectedWalletVersion < 0
            || entry.request.expectedHeroVersion < 0 || entry.baselineGold < 0
            || entry.baselineGem < -CurrencyManager.MaxStoredEnergy || entry.baselineGem > CurrencyManager.MaxStoredEnergy) return false;
        if (entry.schemaVersion == 1)
            return entry.request.heroId == "hero_cozic" && entry.catalogVersion == 0 && entry.expectedCost == 0;
        return GooglePlayTestHeroCatalog.TryGetCost(entry.request.heroId, entry.catalogVersion, out int cost)
            && entry.expectedCost == cost;
    }
}
