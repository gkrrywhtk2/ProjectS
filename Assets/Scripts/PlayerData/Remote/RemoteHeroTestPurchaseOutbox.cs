using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

[Serializable]
public sealed class PendingRemoteHeroTestPurchase
{
    public int schemaVersion = 1;
    public string environment = "dev";
    public string playerId;
    public RemoteHeroTestPurchaseRequest request;
    public int baselineGem;
    public int baselineGold;
    public int catalogVersion; // Only schema 2 used a separate price catalog.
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
        if (request == null || request.expectedGemCost <= 0)
            throw new ArgumentException("A positive hero price is required.", nameof(request));
        var entry = new PendingRemoteHeroTestPurchase { schemaVersion = 3, playerId = Guid.Parse(playerId).ToString("D"), request = request,
            baselineGem = wallet?.gem ?? int.MinValue, baselineGold = wallet?.gold ?? -1,
            expectedCost = request.expectedGemCost };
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
    public static int ExpectedCost(PendingRemoteHeroTestPurchase entry) =>
        entry?.schemaVersion == 1 ? LegacyCost(entry.request?.heroId) : entry?.expectedCost ?? 0;

    // Historical receipts only. Never reprice an in-flight purchase after an asset update.
    static int LegacyCost(string heroId) => heroId switch
    {
        "hero_cozic" or "hero_dunk" or "hero_soni" => 1000,
        "hero_hook" or "hero_opti" => 1500,
        "hero_enerzen" => 2000,
        "hero_firero" => 3000,
        _ => 0
    };

    static bool Valid(PendingRemoteHeroTestPurchase entry, string playerId)
    {
        if (entry == null || entry.environment != "dev"
            || !Guid.TryParse(playerId, out var player) || entry.playerId != player.ToString("D")
            || entry.request == null || entry.request.command != "PurchaseHeroTest"
            || string.IsNullOrWhiteSpace(entry.request.heroId)
            || !Guid.TryParseExact(entry.request.requestId, "N", out _)
            || string.IsNullOrWhiteSpace(entry.request.contentVersion) || entry.request.contentVersion.Length > 128
            || entry.request.expectedSnapshotVersion < 0 || entry.request.expectedWalletVersion < 0
            || entry.request.expectedHeroVersion < 0 || entry.baselineGold < 0
            || entry.baselineGem < -CurrencyManager.MaxStoredEnergy || entry.baselineGem > CurrencyManager.MaxStoredEnergy) return false;
        if (entry.schemaVersion == 3)
            return entry.catalogVersion == 0 && entry.expectedCost > 0 && entry.expectedCost == entry.request.expectedGemCost;
        if (entry.request.expectedGemCost != 0) return false;
        if (entry.schemaVersion == 1)
            return entry.request.heroId == "hero_cozic" && entry.catalogVersion == 0 && entry.expectedCost == 0;
        return entry.schemaVersion == 2 && entry.catalogVersion == 1
            && entry.expectedCost > 0 && entry.expectedCost == LegacyCost(entry.request.heroId);
    }
}
