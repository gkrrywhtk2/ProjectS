using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

[Serializable]
public sealed class PendingRemoteEnergyTestPurchase
{
    public int schemaVersion = 1;
    public string environment = "dev";
    public string playerId;
    public RemoteEnergyTestPurchaseRequest request;
    public int baselineGem;
    public int baselineGold;
    public int baselineEnergy;
    public string baselinePurchaseDayKey;
    public int baselinePurchasesToday;
}

/// <summary>
/// One account-scoped, durable test command. An uncertain command is retained
/// until a verified response is projected or bootstrap recovers the operation.
/// </summary>
public sealed class RemoteEnergyTestPurchaseOutbox
{
    const int MaxBytes = 16384;
    readonly string root;
    public RemoteEnergyTestPurchaseOutbox() : this(Path.Combine(Application.persistentDataPath, "ProjectS", "energy-test-outbox")) { }
    public RemoteEnergyTestPurchaseOutbox(string directory)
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
    public PendingRemoteEnergyTestPurchase Load(string playerId)
    {
        string path = FilePath(playerId);
        if (!File.Exists(path)) return null;
        if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException("The test energy purchase journal is too large.");
        PendingRemoteEnergyTestPurchase entry;
        try { entry = JsonUtility.FromJson<PendingRemoteEnergyTestPurchase>(File.ReadAllText(path)); }
        catch (Exception error) { throw new InvalidDataException("The test energy purchase journal is unreadable.", error); }
        if (!Valid(entry, playerId)) throw new InvalidDataException("The test energy purchase journal is invalid.");
        return entry;
    }
    public PendingRemoteEnergyTestPurchase Save(string playerId, RemoteEnergyTestPurchaseRequest request, RemoteWalletState wallet, RemoteResourceState resources)
    {
        PlayerAccountReset.ThrowIfBlocked();
        if (Load(playerId) != null) throw new InvalidOperationException("A test energy purchase must be recovered first.");
        var entry = new PendingRemoteEnergyTestPurchase { playerId = Guid.Parse(playerId).ToString("D"), request = request,
            baselineGem = wallet?.gem ?? int.MinValue, baselineGold = wallet?.gold ?? -1, baselineEnergy = resources?.energy ?? -1,
            baselinePurchaseDayKey = resources?.energyPurchaseDayKey ?? "", baselinePurchasesToday = resources?.energyPurchasesToday ?? -1 };
        if (!Valid(entry, playerId)) throw new ArgumentException("The test energy purchase request is invalid.", nameof(request));
        string path = FilePath(playerId);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(entry));
            if (bytes.Length > MaxBytes) throw new InvalidDataException("The test energy purchase journal is too large.");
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
        if (entry == null || entry.request.requestId != requestId) throw new InvalidOperationException("The test energy purchase journal does not match.");
        File.Delete(FilePath(playerId));
    }
    public void ClearForAccountReset(string playerId)
    {
        string path = FilePath(playerId);
        if (File.Exists(path)) File.Delete(path);
    }
    static bool Valid(PendingRemoteEnergyTestPurchase entry, string playerId)
    {
        if (entry == null || entry.schemaVersion != 1 || entry.environment != "dev"
            || !Guid.TryParse(playerId, out var player) || entry.playerId != player.ToString("D")
            || entry.request == null || entry.request.command != "PurchaseEnergyTest"
            || !Guid.TryParseExact(entry.request.requestId, "N", out _)
            || entry.request.expectedSnapshotVersion < 0 || entry.request.expectedWalletVersion < 0
            || entry.request.expectedResourceVersion < 0 || entry.baselineGold < 0 || entry.baselineEnergy < 0 || entry.baselineEnergy > CurrencyManager.MaxStoredEnergy
            || entry.baselinePurchasesToday < 0 || entry.baselinePurchasesToday > 5 || entry.baselinePurchaseDayKey == null
            || entry.baselineGem < -CurrencyManager.MaxStoredEnergy || entry.baselineGem > CurrencyManager.MaxStoredEnergy) return false;
        return true;
    }
}
