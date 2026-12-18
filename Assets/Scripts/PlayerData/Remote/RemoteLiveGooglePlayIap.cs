using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public static class GooglePlayNoAdsCatalog
{
    public const string ProductId = "projects.noads.permanent";
    public const string UidProductId = "projects.noads.uid";
    public static bool IsNoAdsProduct(string id) => id == ProductId || id == UidProductId;
    public static string CheckoutProductId(string id, bool uidCheckoutEnabled) =>
        id == ProductId && uidCheckoutEnabled ? UidProductId : id;
}

/// <summary>A server response to an authenticated live purchase claim.</summary>
[Serializable]
public sealed class RemoteLiveGooglePlayClaimResponse
{
    public bool replayed;
    public string productId;
    public int gems;
    public bool revoked;
    public int gem;
    public int gemVersion;
    public bool consumePending;
    public string consumeState;
}

[Serializable]
public sealed class RemoteLiveGooglePlayClaimRequest { public string purchaseToken; public string packageName; }

[Serializable]
public sealed class RemoteLiveGoogleNoAdsEntitlementResponse
{
    public bool owned;
    public string productId;
}

[Serializable]
public sealed class RemoteLiveGoogleNoAdsClaimRequest
{
    public string purchaseToken;
    public string packageName;
    public string productType = "noAds";
    public bool restore;
}

[Serializable]
public sealed class RemoteLiveGoogleNoAdsStatusRequest
{
    public string packageName;
    public string productType = "noAds";
    public bool entitlementOnly = true;
}

[Serializable]
public sealed class RemoteLiveGoogleNoAdsClaimResponse
{
    public bool granted;
    public bool owned;
    public bool replayed;
    public bool transferred;
    public string productId;
}

public interface IRemoteLiveGooglePlayIapStore
{
    Task<RemoteLiveGooglePlayClaimResponse> ClaimLiveGooglePlayIapAsync(
        RemoteLiveGooglePlayClaimRequest request, CancellationToken cancellationToken = default);
    Task<RemoteLiveGoogleNoAdsEntitlementResponse> GetLiveGoogleNoAdsEntitlementAsync(
        RemoteLiveGoogleNoAdsStatusRequest request, CancellationToken cancellationToken = default);
    Task<RemoteLiveGoogleNoAdsClaimResponse> ClaimLiveGoogleNoAdsAsync(
        RemoteLiveGoogleNoAdsClaimRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Monotonic live wallet projection, distinct from serialized snapshot models.
/// Applying absolute balances is idempotent after a crash or lost response.
/// </summary>
public sealed class RemoteLiveGemWalletProjection
{
    public const int BalanceLimit = 1_000_000_000;
    public string PlayerId { get; }
    public int Gem { get; private set; }
    public int Version { get; private set; }

    public RemoteLiveGemWalletProjection(string playerId, int gem, int version)
    {
        PlayerId = RemoteLiveGooglePlayIapOutbox.CanonicalPlayerId(playerId);
        Validate(gem, version);
        Gem = gem;
        Version = version;
    }

    public void Apply(string playerId, int gem, int version, Action<int> project)
    {
        if (project == null) throw new ArgumentNullException(nameof(project));
        if (RemoteLiveGooglePlayIapOutbox.CanonicalPlayerId(playerId) != PlayerId)
            throw new InvalidOperationException("The live wallet account changed.");
        Validate(gem, version);
        if (version < Version) return;
        if (version == Version && gem != Gem)
            throw new InvalidOperationException("A live wallet revision has conflicting balances.");
        if (version == Version) return;
        // If projection throws, retry sets the same absolute balance again.
        project(gem);
        Gem = gem;
        Version = version;
    }

    static void Validate(int gem, int version)
    {
        if (version < 1 || gem < -BalanceLimit || gem > BalanceLimit)
            throw new InvalidOperationException("The live wallet response is invalid.");
    }
}

[Serializable]
public sealed class PendingLiveGooglePlayPurchase
{
    public int schemaVersion = 1;
    public string environment = "live";
    public string playerId;
    public string purchaseToken;
    public string productId = "projects.gems.handful";
}

/// <summary>Account-scoped durable recovery. Never put raw tokens in paths or logs.</summary>
public sealed class RemoteLiveGooglePlayIapOutbox
{
    // The first live pack. Journals written before the other packs existed
    // carry this product ID and remain readable.
    public const string ProductId = "projects.gems.handful";
    const int MaximumBytes = 32 * 1024;
    readonly string root;
    readonly string environment;
    static string SessionEnvironment => BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevParityIap == true
        ? "dev" : "live";
    public string PackageName => environment == "dev"
        ? "com.ninedragonsgames.shootshoothero.dev" : GoogleLiveBillingTestPolicy.ProductionPackage;

    public RemoteLiveGooglePlayIapOutbox()
        : this(Path.Combine(Application.persistentDataPath, "ProjectS",
            SessionEnvironment == "dev" ? "google-iap-dev-parity-outbox" : "google-iap-live-outbox"), SessionEnvironment) { }
    public RemoteLiveGooglePlayIapOutbox(string directory)
        : this(directory, "live") { }
    public RemoteLiveGooglePlayIapOutbox(string directory, string selectedEnvironment)
    {
        root = string.IsNullOrWhiteSpace(directory) ? throw new ArgumentException("Outbox directory is required.") : directory;
        environment = selectedEnvironment == "live" || selectedEnvironment == "dev"
            ? selectedEnvironment : throw new ArgumentException("A supported outbox environment is required.");
    }

    public static bool IsSupportedProduct(string productId) => !string.IsNullOrEmpty(productId)
        && GooglePlayTestGemCatalog.TryGetGems(productId, GooglePlayTestGemCatalog.CurrentVersion, out _);

    public static string CanonicalPlayerId(string value) => Guid.TryParse(value, out Guid player)
        ? player.ToString("D") : throw new ArgumentException("A valid player ID is required.");
    public static string AccountIdForPlayer(string playerId) => Hash("project-s-live-google-iap-v1:" + CanonicalPlayerId(playerId));

    public IReadOnlyList<PendingLiveGooglePlayPurchase> LoadAll(string playerId)
    {
        string owner = CanonicalPlayerId(playerId), directory = PlayerDirectory(owner);
        if (!Directory.Exists(directory)) return Array.Empty<PendingLiveGooglePlayPurchase>();
        var result = new List<PendingLiveGooglePlayPurchase>();
        foreach (string file in Directory.GetFiles(directory, "*.json"))
        {
            if (new FileInfo(file).Length > MaximumBytes) throw new InvalidDataException("A live purchase journal is too large.");
            PendingLiveGooglePlayPurchase entry;
            try { entry = JsonUtility.FromJson<PendingLiveGooglePlayPurchase>(File.ReadAllText(file)); }
            catch (Exception error) { throw new InvalidDataException("A live purchase journal cannot be read.", error); }
            if (!Valid(entry, owner) || Path.GetFileNameWithoutExtension(file) != Hash(entry.purchaseToken))
                throw new InvalidDataException("A live purchase journal is invalid.");
            result.Add(entry);
        }
        return result;
    }

    public PendingLiveGooglePlayPurchase GetOrCreate(string playerId, string token, string productId = ProductId)
    {
        PlayerAccountReset.ThrowIfBlocked();
        return GetOrCreateCore(playerId, token, productId);
    }

    PendingLiveGooglePlayPurchase GetOrCreateCore(string playerId, string token, string productId)
    {
        string owner = CanonicalPlayerId(playerId);
        var candidate = new PendingLiveGooglePlayPurchase { environment = environment, playerId = owner, purchaseToken = token, productId = productId };
        if (!Valid(candidate, owner)) throw new ArgumentException("A valid purchase token is required.");
        IReadOnlyList<PendingLiveGooglePlayPurchase> pending = LoadAll(owner);
        if (pending.Count > 1) throw new InvalidDataException("Multiple live purchase journals require recovery.");
        foreach (var existing in pending)
        {
            if (existing.purchaseToken != token) throw new InvalidOperationException("A live purchase is awaiting recovery.");
            // A token belongs to exactly one product; a different claim never rewrites it.
            if (existing.productId != productId) throw new InvalidOperationException("The live purchase journal belongs to another product.");
            return existing;
        }
        Write(candidate);
        return candidate;
    }

    public void RemoveAfterSettlement(string playerId, string token)
    {
        string owner = CanonicalPlayerId(playerId);
        bool found = false;
        foreach (var entry in LoadAll(owner)) if (entry.purchaseToken == token) found = true;
        if (!found) throw new InvalidOperationException("The live purchase journal is unavailable.");
        File.Delete(EntryPath(owner, token));
    }

    void Write(PendingLiveGooglePlayPurchase entry)
    {
        string path = EntryPath(entry.playerId, entry.purchaseToken);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(entry));
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("A live purchase journal is too large.");
        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    string PlayerDirectory(string owner) => Path.Combine(root, environment, Hash(owner));
    string EntryPath(string owner, string token) => Path.Combine(PlayerDirectory(owner), Hash(token) + ".json");
    bool Valid(PendingLiveGooglePlayPurchase entry, string owner)
    {
        if (entry == null || entry.schemaVersion != 1 || entry.environment != environment || entry.playerId != owner
            || !IsSupportedProduct(entry.productId) || string.IsNullOrEmpty(entry.purchaseToken) || entry.purchaseToken.Length > 4096)
            return false;
        foreach (char c in entry.purchaseToken) if (c < 33 || c > 126) return false;
        return true;
    }
    static string Hash(string value)
    {
        using SHA256 hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", string.Empty).ToLowerInvariant();
    }
}

/// <summary>
/// Durable server-first settlement. The server consumes the item; the client
/// must refresh Play's inventory instead of trying to consume it a second time.
/// </summary>
public sealed class RemoteLiveGooglePlayIapRecovery
{
    readonly RemoteLiveGooglePlayIapOutbox journal;
    readonly SemaphoreSlim gate = new(1, 1);
    public RemoteLiveGooglePlayIapRecovery(RemoteLiveGooglePlayIapOutbox journal) =>
        this.journal = journal ?? throw new ArgumentNullException(nameof(journal));

    public async Task<RemoteLiveGooglePlayClaimResponse> ClaimAsync(string playerId, string token,
        IRemoteLiveGooglePlayIapStore store, RemoteLiveGemWalletProjection wallet,
        Func<bool> sessionStillMatches, Action<int> project, CancellationToken cancellationToken = default,
        string productId = RemoteLiveGooglePlayIapOutbox.ProductId)
    {
        if (store == null || wallet == null || sessionStillMatches == null || project == null)
            throw new ArgumentNullException("Live purchase dependencies are required.");
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account changed.");
            if (wallet.PlayerId != RemoteLiveGooglePlayIapOutbox.CanonicalPlayerId(playerId))
                throw new InvalidOperationException("The purchase wallet belongs to a different account.");
            if (!GooglePlayTestGemCatalog.TryGetGems(productId, GooglePlayTestGemCatalog.CurrentVersion, out int expectedGems))
                throw new InvalidOperationException("The live purchase product is not supported.");
            journal.GetOrCreate(playerId, token, productId);
            RemoteLiveGooglePlayClaimResponse receipt = await store.ClaimLiveGooglePlayIapAsync(
                new RemoteLiveGooglePlayClaimRequest { purchaseToken = token, packageName = journal.PackageName }, cancellationToken);
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account changed.");
            if (receipt == null || receipt.productId != productId || receipt.gems != expectedGems
                || (receipt.consumeState != "PENDING" && receipt.consumeState != "SETTLED")
                || receipt.consumePending != (receipt.consumeState == "PENDING"))
                throw new InvalidOperationException("The live purchase receipt is invalid.");
            wallet.Apply(playerId, receipt.gem, receipt.gemVersion, project);
            if (!receipt.consumePending) journal.RemoveAfterSettlement(playerId, token);
            return receipt;
        }
        finally { gate.Release(); }
    }
}
