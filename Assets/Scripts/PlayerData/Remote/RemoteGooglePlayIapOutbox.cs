using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>
/// Versioned client expectations for the development Play test catalog.
/// Never change a published version: pending journals may outlive an update.
/// Google and the server still decide whether and how much to grant.
/// </summary>
public static class GooglePlayTestGemCatalog
{
    public const int CurrentVersion = 1;
    public const string Handful = "projects.gems.handful";
    public static readonly string[] ProductIds = {
        Handful, "projects.gems.pouch", "projects.gems.basket", "projects.gems.chest", "projects.gems.vault"
    };

    public static bool TryGetGems(string productId, int version, out int gems)
    {
        gems = 0;
        if (version != 1) return false;
        switch (productId)
        {
            case Handful: gems = 120; return true;
            case "projects.gems.pouch": gems = 330; return true;
            case "projects.gems.basket": gems = 720; return true;
            case "projects.gems.chest": gems = 1560; return true;
            case "projects.gems.vault": gems = 4200; return true;
            default: return false;
        }
    }

    public static bool IsKnownGrantAmount(int gems) => gems == 120 || gems == 330 || gems == 720
        || gems == 1560 || gems == 4200;
}

[Serializable]
public sealed class PendingGooglePlayIap
{
    public int schemaVersion = 1;
    public string environment = "dev";
    public string playerId;
    public string purchaseToken;
    public string productId;
    public int catalogVersion;
    public int expectedGems;
    public bool prepared;
    public int expectedSnapshotVersion = -1;
    public int baselineWalletVersion;
    public int baselineGold;
    public int baselineGem;
    public bool granted;
}

/// <summary>
/// Durable, account-scoped development purchase journal. Tokens are stored
/// only in the app's private data directory, never in filenames or logs.
/// A recorded purchase remains until its Google completion is confirmed.
/// </summary>
public sealed class RemoteGooglePlayIapOutbox
{
    const int MaximumBytes = 32 * 1024;
    readonly string rootDirectory;

    public RemoteGooglePlayIapOutbox()
        : this(Path.Combine(Application.persistentDataPath, "ProjectS", "google-iap-test-outbox")) { }

    public RemoteGooglePlayIapOutbox(string rootDirectory)
    {
        this.rootDirectory = string.IsNullOrWhiteSpace(rootDirectory)
            ? throw new ArgumentException("An outbox directory is required.", nameof(rootDirectory))
            : rootDirectory;
    }

    public static string AccountIdForPlayer(string playerId)
    {
        if (!Guid.TryParse(playerId, out Guid player)) throw new ArgumentException("A player ID is required.", nameof(playerId));
        return Hash("project-s-dev-google-iap-v1:" + player.ToString("D"));
    }

    public IReadOnlyList<PendingGooglePlayIap> LoadAll(string playerId)
    {
        string directory = PlayerDirectory(playerId);
        if (!Directory.Exists(directory)) return Array.Empty<PendingGooglePlayIap>();
        var result = new List<PendingGooglePlayIap>();
        foreach (string path in Directory.GetFiles(directory, "*.json"))
        {
            if (new FileInfo(path).Length > MaximumBytes) throw new InvalidDataException("A purchase journal is too large.");
            PendingGooglePlayIap entry;
            try { entry = JsonUtility.FromJson<PendingGooglePlayIap>(File.ReadAllText(path)); }
            catch (Exception error) { throw new InvalidDataException("A purchase journal cannot be read.", error); }
            if (!Valid(entry, playerId) || Path.GetFileNameWithoutExtension(path) != Hash(entry.purchaseToken))
                throw new InvalidDataException("A purchase journal is invalid.");
            result.Add(entry);
        }
        return result;
    }

    public PendingGooglePlayIap Find(string playerId, string purchaseToken)
    {
        foreach (var entry in LoadAll(playerId))
            if (string.Equals(entry.purchaseToken, purchaseToken, StringComparison.Ordinal)) return entry;
        return null;
    }

    public bool HasUnsettled(string playerId)
    {
        foreach (var entry in LoadAll(playerId)) if (!entry.granted) return true;
        return false;
    }

    public PendingGooglePlayIap GetOrCreate(string playerId, string purchaseToken,
        string productId = GooglePlayTestGemCatalog.Handful)
    {
        PlayerAccountReset.ThrowIfBlocked();
        if (!GooglePlayTestGemCatalog.TryGetGems(productId, GooglePlayTestGemCatalog.CurrentVersion, out int gems))
            throw new ArgumentException("The test product is not supported.", nameof(productId));
        var entry = Find(playerId, purchaseToken);
        if (entry != null)
        {
            if (!string.Equals(ProductId(entry), productId, StringComparison.Ordinal))
                throw new InvalidDataException("The purchase token is already bound to a different product.");
            return entry;
        }
        if (LoadAll(playerId).Count != 0)
            throw new InvalidOperationException("Finish the earlier test purchase first.");
        entry = new PendingGooglePlayIap { schemaVersion = 2, playerId = CanonicalPlayerId(playerId),
            purchaseToken = purchaseToken, productId = productId,
            catalogVersion = GooglePlayTestGemCatalog.CurrentVersion, expectedGems = gems };
        if (!Valid(entry, playerId)) throw new ArgumentException("A valid purchase token is required.", nameof(purchaseToken));
        Write(entry);
        return entry;
    }

    public void Prepare(PendingGooglePlayIap entry, RemoteEconomySnapshotResponse baseline)
    {
        if (entry == null || entry.prepared || baseline?.wallet == null || baseline.snapshotVersion < 0
            || baseline.wallet.version < 0 || baseline.wallet.gold < 0
            || baseline.wallet.gem < -CurrencyManager.MaxStoredEnergy || baseline.wallet.gem > CurrencyManager.MaxStoredEnergy)
            throw new InvalidOperationException("A saved wallet is required before the purchase claim.");
        entry.expectedSnapshotVersion = baseline.snapshotVersion;
        entry.baselineWalletVersion = baseline.wallet.version;
        entry.baselineGold = baseline.wallet.gold;
        entry.baselineGem = baseline.wallet.gem;
        entry.prepared = true;
        Write(entry);
    }

    /// <summary>
    /// Rebase only during startup, before runtime gameplay is projected. A
    /// strictly newer server snapshot fences any prior request at the old
    /// snapshot version, and the token ledger still prevents duplicate grants.
    /// </summary>
    public PendingGooglePlayIap ReprepareAfterNewerSnapshot(PendingGooglePlayIap entry,
        RemoteEconomySnapshotResponse baseline)
    {
        if (entry == null || !entry.prepared || entry.granted || baseline?.wallet == null
            || !string.Equals(baseline.profileState?.playerId, entry.playerId, StringComparison.Ordinal)
            || baseline.snapshotVersion <= entry.expectedSnapshotVersion
            || baseline.wallet.version < entry.baselineWalletVersion
            || baseline.wallet.gold < 0 || baseline.wallet.gem < -CurrencyManager.MaxStoredEnergy
            || baseline.wallet.gem > CurrencyManager.MaxStoredEnergy
            || (baseline.wallet.version == entry.baselineWalletVersion
                && (baseline.wallet.gold != entry.baselineGold || baseline.wallet.gem != entry.baselineGem)))
            throw new InvalidOperationException("A newer, account-matched server wallet is required to recover the purchase.");
        var current = Find(entry.playerId, entry.purchaseToken);
        if (current == null || !current.prepared || current.granted
            || current.expectedSnapshotVersion != entry.expectedSnapshotVersion
            || current.baselineWalletVersion != entry.baselineWalletVersion
            || current.baselineGold != entry.baselineGold || current.baselineGem != entry.baselineGem)
            throw new InvalidOperationException("The purchase journal changed before recovery.");
        var replacement = new PendingGooglePlayIap
        {
            schemaVersion = current.schemaVersion, environment = current.environment, playerId = current.playerId,
            purchaseToken = current.purchaseToken, productId = current.productId,
            catalogVersion = current.catalogVersion, expectedGems = current.expectedGems,
            prepared = true, granted = false,
            expectedSnapshotVersion = baseline.snapshotVersion, baselineWalletVersion = baseline.wallet.version,
            baselineGold = baseline.wallet.gold, baselineGem = baseline.wallet.gem
        };
        Write(replacement);
        return replacement;
    }

    /// <summary>Remove only after the server atomically fenced a final cancellation.</summary>
    public void RemoveFinalCancelled(string playerId, string purchaseToken)
    {
        var current = Find(playerId, purchaseToken);
        if (current == null || current.granted)
            throw new InvalidOperationException("The cancelled purchase journal is unavailable.");
        File.Delete(EntryPath(playerId, purchaseToken));
    }

    public void MarkGranted(PendingGooglePlayIap entry)
    {
        if (entry == null || !entry.prepared) throw new InvalidOperationException("The purchase has not been prepared.");
        entry.granted = true;
        Write(entry);
    }

    public void RemoveConfirmed(string playerId, string purchaseToken)
    {
        PendingGooglePlayIap entry = Find(playerId, purchaseToken);
        if (entry == null || !entry.granted) throw new InvalidOperationException("The purchase is not ready for confirmation.");
        File.Delete(EntryPath(playerId, purchaseToken));
    }

    void Write(PendingGooglePlayIap entry)
    {
        if (!Valid(entry, entry?.playerId)) throw new InvalidDataException("A purchase journal is invalid.");
        string target = EntryPath(entry.playerId, entry.purchaseToken);
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(entry));
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("A purchase journal is too large.");
        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(target)) File.Replace(temporary, target, null);
            else File.Move(temporary, target);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    string EntryPath(string playerId, string token) => Path.Combine(PlayerDirectory(playerId), Hash(token) + ".json");
    string PlayerDirectory(string playerId) => Path.Combine(rootDirectory, "dev", Hash(CanonicalPlayerId(playerId)));

    static string CanonicalPlayerId(string playerId) => Guid.TryParse(playerId, out Guid player)
        ? player.ToString("D") : throw new ArgumentException("A player ID is required.", nameof(playerId));

    public static string ProductId(PendingGooglePlayIap entry) => entry?.schemaVersion == 1
        ? GooglePlayTestGemCatalog.Handful : entry?.productId;

    public static int ExpectedGems(PendingGooglePlayIap entry) => entry?.schemaVersion == 1 ? 120 : entry?.expectedGems ?? 0;

    public static bool MatchesReceipt(PendingGooglePlayIap entry, string productId, int gems)
    {
        if (entry == null) return false;
        // Older development servers returned neither field and could grant
        // only the 120-gem product. Do not extend this fallback to other SKUs.
        if (string.IsNullOrEmpty(productId) && gems == 0)
            return ProductId(entry) == GooglePlayTestGemCatalog.Handful && ExpectedGems(entry) == 120;
        return string.Equals(ProductId(entry), productId, StringComparison.Ordinal) && ExpectedGems(entry) == gems;
    }

    static bool Valid(PendingGooglePlayIap entry, string playerId)
    {
        if (entry == null || (entry.schemaVersion != 1 && entry.schemaVersion != 2) || entry.environment != "dev"
            || !Guid.TryParse(playerId, out Guid expected) || entry.playerId != expected.ToString("D")
            || string.IsNullOrEmpty(entry.purchaseToken) || entry.purchaseToken.Length > 4096) return false;
        if (entry.schemaVersion == 1)
        {
            if (!string.IsNullOrEmpty(entry.productId) || entry.catalogVersion != 0 || entry.expectedGems != 0) return false;
        }
        else if (!GooglePlayTestGemCatalog.TryGetGems(entry.productId, entry.catalogVersion, out int gems)
                 || entry.expectedGems != gems) return false;
        foreach (char character in entry.purchaseToken) if (character < 33 || character > 126) return false;
        return entry.prepared
            ? entry.expectedSnapshotVersion >= 0 && entry.baselineWalletVersion >= 0 && entry.baselineGold >= 0
                && entry.baselineGem >= -CurrencyManager.MaxStoredEnergy && entry.baselineGem <= CurrencyManager.MaxStoredEnergy
            : entry.expectedSnapshotVersion == -1 && !entry.granted;
    }

    static string Hash(string value)
    {
        using SHA256 hash = SHA256.Create();
        byte[] digest = hash.ComputeHash(Encoding.UTF8.GetBytes(value));
        return BitConverter.ToString(digest).Replace("-", string.Empty).ToLowerInvariant();
    }
}
