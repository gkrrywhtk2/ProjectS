using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

[Serializable]
public sealed class RemoteAuthoritativeRenameRequest
{
    public string command = "RenameProfileAuthoritative";
    public string requestId;
    public string displayName;
    public int expectedSnapshotVersion;
    public int expectedProfileVersion;
    public int expectedWalletVersion;
}

[Serializable]
public sealed class RemoteAuthoritativeRenameResponse
{
    public string requestId;
    public string command;
    public bool replayed;
    public int gemCost;
    public int committedSnapshotVersion;
    public RemoteEconomySnapshotResponse snapshot;
}

public interface IRemoteAuthoritativeRenamePreviewStore
{
    Task<RemoteAuthoritativeRenameResponse> RenameAuthoritativePreviewAsync(
        RemoteAuthoritativeRenameRequest request, CancellationToken cancellationToken = default);
}

public sealed partial class RemotePlayerDataStore : IRemoteAuthoritativeRenamePreviewStore
{
    public Task<RemoteAuthoritativeRenameResponse> RenameAuthoritativePreviewAsync(
        RemoteAuthoritativeRenameRequest request, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(settings.Environment, "dev", StringComparison.Ordinal))
            throw new InvalidOperationException("Authoritative rename preview is restricted to development.");
        if (!RemoteAuthoritativeRenamePreview.ValidRequest(request))
            throw new ArgumentException("A complete authoritative rename request is required.", nameof(request));
        return SendAsync<RemoteAuthoritativeRenameResponse>("POST", "commands", request, cancellationToken);
    }
}

[Serializable]
public sealed class PendingAuthoritativeRenamePreview
{
    public int schemaVersion = 1;
    public string environment = "dev";
    public string playerId;
    public RemoteAuthoritativeRenameRequest request;
    public int baselineGem;
    public int baselineGold;
}

/// <summary>
/// Isolated development preview; no game flow creates or activates this mode.
/// The same request survives a lost reply and must be projected before removal.
/// </summary>
public sealed class RemoteAuthoritativeRenamePreview
{
    public const string StorageMode = "SERVER_AUTHORITATIVE_PREVIEW_V1";
    public const string Command = "RenameProfileAuthoritative";
    public const int DefaultGemCost = 300;
    public static int GemCost =>
        ServerBalanceCache.GetSetting(ServerBalanceCache.ProfileRenameGemCostKey, DefaultGemCost);
    const int MaxBytes = 16384;
    readonly string root;
    readonly IRemoteAuthoritativeRenamePreviewStore store;
    readonly SemaphoreSlim gate = new(1, 1);

    public RemoteAuthoritativeRenamePreview(IRemoteAuthoritativeRenamePreviewStore store, string rootDirectory)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        root = !string.IsNullOrWhiteSpace(rootDirectory) ? rootDirectory : throw new ArgumentException("An outbox directory is required.", nameof(rootDirectory));
    }

    public async Task<RemoteAuthoritativeRenameResponse> RenameAsync(string playerId,
        RemoteEconomySnapshotResponse baseline, string displayName, Func<bool> isCurrentSession, Func<int> currentSnapshotVersion,
        Action<RemoteEconomySnapshotResponse> apply, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            EnsureSession(isCurrentSession);
            if (currentSnapshotVersion == null) throw new ArgumentNullException(nameof(currentSnapshotVersion));
            if (apply == null) throw new ArgumentNullException(nameof(apply));
            if (Load(playerId) != null) throw new InvalidOperationException("Recover the pending rename first.");
            if (baseline?.profileState?.profile == null || baseline.wallet == null
                || baseline.profileState.playerId != CanonicalPlayer(playerId)
                || baseline.profileState.storageMode != StorageMode
                || baseline.snapshotVersion < 0 || baseline.profileState.version < 0 || baseline.wallet.version < 0)
                throw new ArgumentException("An authoritative preview snapshot is required.", nameof(baseline));
            var request = new RemoteAuthoritativeRenameRequest {
                requestId = Guid.NewGuid().ToString("N"), displayName = displayName?.Trim(),
                expectedSnapshotVersion = baseline.snapshotVersion,
                expectedProfileVersion = baseline.profileState.version,
                expectedWalletVersion = baseline.wallet.version };
            if (!ValidRequest(request)) throw new ArgumentException("A valid display name is required.", nameof(displayName));
            Save(new PendingAuthoritativeRenamePreview { playerId = CanonicalPlayer(playerId), request = request,
                baselineGem = baseline.wallet.gem, baselineGold = baseline.wallet.gold });
            return await ExecuteAsync(playerId, isCurrentSession, currentSnapshotVersion, apply, cancellationToken);
        }
        finally { gate.Release(); }
    }

    public async Task<RemoteAuthoritativeRenameResponse> RecoverAsync(string playerId,
        Func<bool> isCurrentSession, Func<int> currentSnapshotVersion, Action<RemoteEconomySnapshotResponse> apply,
        CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try { return await ExecuteAsync(playerId, isCurrentSession, currentSnapshotVersion, apply, cancellationToken); }
        finally { gate.Release(); }
    }

    async Task<RemoteAuthoritativeRenameResponse> ExecuteAsync(string playerId, Func<bool> isCurrentSession,
        Func<int> currentSnapshotVersion, Action<RemoteEconomySnapshotResponse> apply, CancellationToken cancellationToken)
    {
        EnsureSession(isCurrentSession);
        if (apply == null) throw new ArgumentNullException(nameof(apply));
        if (currentSnapshotVersion == null) throw new ArgumentNullException(nameof(currentSnapshotVersion));
        var pending = Load(playerId) ?? throw new InvalidOperationException("No authoritative rename is pending.");
        var response = await store.RenameAuthoritativePreviewAsync(pending.request, cancellationToken);
        EnsureSession(isCurrentSession);
        ValidateResponse(pending, response);
        int currentVersion = currentSnapshotVersion();
        if (currentVersion < 0 || currentVersion > response.snapshot.snapshotVersion)
            throw new InvalidOperationException("The rename response is older than the current session snapshot.");
        // The synchronous projection must be performed by the current session
        // before deleting the only durable request for lost-reply recovery.
        apply(response.snapshot);
        EnsureSession(isCurrentSession);
        var after = Load(playerId);
        if (after == null || after.request.requestId != pending.request.requestId)
            throw new InvalidDataException("The pending rename changed during projection.");
        File.Delete(PathFor(playerId));
        return response;
    }

    public PendingAuthoritativeRenamePreview Load(string playerId)
    {
        string path = PathFor(playerId);
        if (!File.Exists(path)) return null;
        if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException("The rename journal is too large.");
        PendingAuthoritativeRenamePreview pending;
        try { pending = JsonUtility.FromJson<PendingAuthoritativeRenamePreview>(File.ReadAllText(path)); }
        catch (Exception error) { throw new InvalidDataException("The rename journal is unreadable.", error); }
        if (pending == null || pending.schemaVersion != 1 || pending.environment != "dev"
            || pending.playerId != CanonicalPlayer(playerId) || !ValidRequest(pending.request))
            throw new InvalidDataException("The rename journal is invalid.");
        return pending;
    }

    void Save(PendingAuthoritativeRenamePreview pending)
    {
        if (PlayerAccountReset.IsBlocking) throw new InvalidOperationException("Account reset is in progress.");
        string path = PathFor(pending.playerId);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(pending));
            if (bytes.Length > MaxBytes) throw new InvalidDataException("The rename journal is too large.");
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    string PathFor(string playerId)
    {
        using SHA256 hash = SHA256.Create();
        string key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(CanonicalPlayer(playerId))))
            .Replace("-", "").ToLowerInvariant();
        return Path.Combine(root, "dev", key, "pending.json");
    }

    static string CanonicalPlayer(string playerId) => Guid.TryParse(playerId, out var player)
        ? player.ToString("D") : throw new ArgumentException("A player ID is required.", nameof(playerId));

    internal static bool ValidRequest(RemoteAuthoritativeRenameRequest request) => request != null
        && request.command == Command && Guid.TryParseExact(request.requestId, "N", out _)
        && !string.IsNullOrWhiteSpace(request.displayName) && request.displayName.Length <= 24
        && request.displayName == request.displayName.Trim() && request.expectedSnapshotVersion >= 0
        && request.expectedProfileVersion >= 0 && request.expectedWalletVersion >= 0;

    static void EnsureSession(Func<bool> isCurrentSession)
    {
        if (PlayerAccountReset.IsBlocking || isCurrentSession == null || !isCurrentSession())
            throw new InvalidOperationException("The authoritative preview session changed.");
    }

    static void ValidateResponse(PendingAuthoritativeRenamePreview pending, RemoteAuthoritativeRenameResponse response)
    {
        var request = pending.request;
        var snapshot = response?.snapshot;
        if (response == null || response.requestId != request.requestId || response.command != Command
            || response.gemCost < 0 || response.committedSnapshotVersion != (long)request.expectedSnapshotVersion + 1
            || snapshot?.profileState?.profile == null || snapshot.wallet == null
            || snapshot.profileState.playerId != pending.playerId || snapshot.profileState.storageMode != StorageMode
            || snapshot.snapshotVersion < response.committedSnapshotVersion
            || snapshot.profileState.version < (long)request.expectedProfileVersion + 1
            || snapshot.wallet.version < (long)request.expectedWalletVersion + 1)
            throw new InvalidDataException("The authoritative rename response is invalid.");
        if (snapshot.snapshotVersion == response.committedSnapshotVersion
            && (snapshot.profileState.profile.displayName != request.displayName
                || snapshot.wallet.gem != (long)pending.baselineGem - response.gemCost || snapshot.wallet.gold != pending.baselineGold))
            throw new InvalidDataException("The authoritative rename result does not match the original command.");
    }
}
