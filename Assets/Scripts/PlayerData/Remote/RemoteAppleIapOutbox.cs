using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

[Serializable]
public sealed class PendingAppleIap
{
    public int schemaVersion = 1;
    public string environment = "dev";
    public string playerId;
    public string signedTransaction;
    public string productId;
    public int expectedGems;
    public bool prepared;
    public int expectedSnapshotVersion = -1;
    public int baselineWalletVersion;
    public int baselineGold;
    public int baselineGem;
    public bool granted;
}

/// <summary>Account-scoped durable Apple Sandbox consumable recovery journal.</summary>
public sealed class RemoteAppleIapOutbox
{
    const int MaximumBytes = 64 * 1024;
    readonly string rootDirectory;

    public RemoteAppleIapOutbox() : this(Path.Combine(Application.persistentDataPath, "ProjectS", "apple-iap-test-outbox")) { }
    public RemoteAppleIapOutbox(string rootDirectory)
    {
        this.rootDirectory = string.IsNullOrWhiteSpace(rootDirectory)
            ? throw new ArgumentException("An Apple IAP journal directory is required.") : rootDirectory;
    }

    public IReadOnlyList<PendingAppleIap> LoadAll(string playerId)
    {
        string directory = PlayerDirectory(playerId);
        if (!Directory.Exists(directory)) return Array.Empty<PendingAppleIap>();
        var entries = new List<PendingAppleIap>();
        foreach (string path in Directory.GetFiles(directory, "*.json"))
        {
            if (new FileInfo(path).Length > MaximumBytes) throw new InvalidDataException("An Apple purchase journal is too large.");
            PendingAppleIap entry;
            try { entry = JsonUtility.FromJson<PendingAppleIap>(File.ReadAllText(path)); }
            catch (Exception error) { throw new InvalidDataException("An Apple purchase journal cannot be read.", error); }
            if (!Valid(entry, playerId) || Path.GetFileNameWithoutExtension(path) != Hash(entry.signedTransaction))
                throw new InvalidDataException("An Apple purchase journal is invalid.");
            entries.Add(entry);
        }
        return entries;
    }

    public bool HasUnsettled(string playerId)
    {
        foreach (var entry in LoadAll(playerId)) if (!entry.granted) return true;
        return false;
    }

    public PendingAppleIap GetOrCreate(string playerId, string signedTransaction, string productId)
    {
        PlayerAccountReset.ThrowIfBlocked();
        if (!GooglePlayTestGemCatalog.TryGetGems(productId, GooglePlayTestGemCatalog.CurrentVersion, out int gems))
            throw new ArgumentException("The Apple Sandbox gem product is not supported.");
        foreach (var existing in LoadAll(playerId))
        {
            if (existing.signedTransaction != signedTransaction || existing.productId != productId)
                throw new InvalidOperationException("Finish the earlier Apple Sandbox purchase first.");
            return existing;
        }
        var entry = new PendingAppleIap { playerId = CanonicalPlayerId(playerId),
            signedTransaction = signedTransaction, productId = productId, expectedGems = gems };
        if (!Valid(entry, playerId)) throw new ArgumentException("A signed Apple transaction is required.");
        Write(entry);
        return entry;
    }

    public void Prepare(PendingAppleIap entry, RemoteEconomySnapshotResponse baseline)
    {
        if (entry == null || entry.prepared || baseline?.wallet == null || baseline.snapshotVersion < 0
            || baseline.wallet.version < 0 || baseline.wallet.gold < 0
            || baseline.wallet.gem < -CurrencyManager.MaxStoredEnergy || baseline.wallet.gem > CurrencyManager.MaxStoredEnergy)
            throw new InvalidOperationException("A saved wallet is required before the Apple purchase claim.");
        entry.expectedSnapshotVersion = baseline.snapshotVersion;
        entry.baselineWalletVersion = baseline.wallet.version;
        entry.baselineGold = baseline.wallet.gold;
        entry.baselineGem = baseline.wallet.gem;
        entry.prepared = true;
        Write(entry);
    }

    public PendingAppleIap ReprepareAfterNewerSnapshot(PendingAppleIap entry, RemoteEconomySnapshotResponse baseline)
    {
        if (entry == null || !entry.prepared || entry.granted || baseline?.wallet == null
            || baseline.profileState?.playerId != entry.playerId || baseline.snapshotVersion <= entry.expectedSnapshotVersion
            || baseline.wallet.version < entry.baselineWalletVersion || baseline.wallet.gold < 0
            || baseline.wallet.gem < -CurrencyManager.MaxStoredEnergy || baseline.wallet.gem > CurrencyManager.MaxStoredEnergy
            || (baseline.wallet.version == entry.baselineWalletVersion
                && (baseline.wallet.gold != entry.baselineGold || baseline.wallet.gem != entry.baselineGem)))
            throw new InvalidOperationException("A newer account-matched wallet is required to recover the Apple purchase.");
        var current = Find(entry.playerId, entry.signedTransaction);
        if (current == null || !current.prepared || current.granted
            || current.expectedSnapshotVersion != entry.expectedSnapshotVersion
            || current.baselineWalletVersion != entry.baselineWalletVersion
            || current.baselineGold != entry.baselineGold || current.baselineGem != entry.baselineGem)
            throw new InvalidOperationException("The Apple purchase journal changed before recovery.");
        current.expectedSnapshotVersion = baseline.snapshotVersion;
        current.baselineWalletVersion = baseline.wallet.version;
        current.baselineGold = baseline.wallet.gold;
        current.baselineGem = baseline.wallet.gem;
        Write(current);
        return current;
    }

    public void MarkGranted(PendingAppleIap entry)
    {
        if (entry == null || !entry.prepared) throw new InvalidOperationException("The Apple purchase is not prepared.");
        entry.granted = true;
        Write(entry);
    }

    public PendingAppleIap Find(string playerId, string signedTransaction)
    {
        foreach (var entry in LoadAll(playerId))
            if (string.Equals(entry.signedTransaction, signedTransaction, StringComparison.Ordinal)) return entry;
        return null;
    }

    public void RemoveConfirmed(string playerId, string signedTransaction)
    {
        var entry = Find(playerId, signedTransaction);
        if (entry == null || !entry.granted) throw new InvalidOperationException("The Apple purchase is not confirmed by the server.");
        File.Delete(EntryPath(playerId, signedTransaction));
    }

    void Write(PendingAppleIap entry)
    {
        if (!Valid(entry, entry?.playerId)) throw new InvalidDataException("The Apple purchase journal is invalid.");
        string target = EntryPath(entry.playerId, entry.signedTransaction);
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(entry));
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("The Apple purchase journal is too large.");
        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            if (File.Exists(target)) File.Replace(temporary, target, null); else File.Move(temporary, target);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    string EntryPath(string playerId, string signedTransaction) => Path.Combine(PlayerDirectory(playerId), Hash(signedTransaction) + ".json");
    string PlayerDirectory(string playerId) => Path.Combine(rootDirectory, "dev", Hash(CanonicalPlayerId(playerId)));
    static string CanonicalPlayerId(string id) => Guid.TryParse(id, out Guid player)
        ? player.ToString("D") : throw new ArgumentException("A player ID is required.");
    static bool Valid(PendingAppleIap entry, string playerId)
    {
        if (entry == null || entry.schemaVersion != 1 || entry.environment != "dev"
            || !Guid.TryParse(playerId, out Guid player) || entry.playerId != player.ToString("D")
            || string.IsNullOrEmpty(entry.signedTransaction) || entry.signedTransaction.Length > 32768
            || !GooglePlayTestGemCatalog.TryGetGems(entry.productId, GooglePlayTestGemCatalog.CurrentVersion, out int gems)
            || gems != entry.expectedGems) return false;
        foreach (char c in entry.signedTransaction) if (c < 33 || c > 126) return false;
        return entry.prepared
            ? entry.expectedSnapshotVersion >= 0 && entry.baselineWalletVersion >= 0 && entry.baselineGold >= 0
                && entry.baselineGem >= -CurrencyManager.MaxStoredEnergy && entry.baselineGem <= CurrencyManager.MaxStoredEnergy
            : entry.expectedSnapshotVersion == -1 && !entry.granted;
    }
    static string Hash(string value)
    {
        using SHA256 hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", string.Empty).ToLowerInvariant();
    }
}
