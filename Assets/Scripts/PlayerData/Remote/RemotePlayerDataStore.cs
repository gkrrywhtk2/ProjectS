using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public interface IRemotePlayerDataStore
{
    Task<RemotePlayerBootstrapResponse> LoadBootstrapAsync(CancellationToken cancellationToken = default);
    Task<RemotePlayerProfileResponse> LoadProfileAsync(CancellationToken cancellationToken = default);
    Task<RemotePlayerMutationResponse> SaveProfileAsync(
        RemotePlayerProfile profile,
        int expectedVersion,
        string requestId = null,
        CancellationToken cancellationToken = default);
    Task<RemotePlayerMutationResponse> MigrateLegacyUserProfileAsync(
        RemotePlayerProfile profile,
        int expectedVersion,
        string requestId = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Explicit guest sign-in can recover a guest during the deletion grace period.</summary>
public interface IRemoteGuestSignInDataStore
{
    Task<string> SignInGuestAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Separate remote boundary for the server-owned economy aggregates.  Keeping
/// it apart from the profile interface prevents older profile tests and local
/// cache code from accidentally treating wallet/rune data as a generic player
/// snapshot.
/// </summary>
public interface IRemoteEconomyDataStore
{
    Task<RemoteEconomySnapshotResponse> LoadEconomyAsync(
        CancellationToken cancellationToken = default);
    Task<RemoteEconomyCommandResponse> ExecuteEconomyCommandAsync(
        PendingRemoteEconomyCommand command,
        int clientAttempt,
        CancellationToken cancellationToken = default);
}

public interface IRemotePlayerSnapshotDataStore
{
    Task<RemotePlayerSnapshotSaveResponse> SaveAllAsync(
        RemotePlayerSnapshotSaveRequest request,
        CancellationToken cancellationToken = default);
}

public interface IRemoteGooglePlayIapDataStore
{
    Task<RemoteGooglePlayIapStatusResponse> GetGooglePlayIapStatusAsync(
        RemoteGooglePlayIapStatusRequest request, CancellationToken cancellationToken = default);
    Task<RemoteGooglePlayIapClaimResponse> ClaimGooglePlayIapAsync(
        RemoteGooglePlayIapClaimRequest request, CancellationToken cancellationToken = default);
}

public interface IRemoteAppleIapDataStore
{
    Task<RemoteAppleIapStatusResponse> GetAppleIapStatusAsync(RemoteAppleIapStatusRequest request, CancellationToken token = default);
    Task<RemoteAppleIapClaimResponse> ClaimAppleIapAsync(RemoteAppleIapClaimRequest request, CancellationToken token = default);
}

public interface IRemoteHeroTestPurchaseDataStore
{
    Task<RemoteHeroTestPurchaseResponse> PurchaseTestHeroAsync(
        RemoteHeroTestPurchaseRequest request, CancellationToken cancellationToken = default);
}

public interface IRemoteEnergyTestPurchaseDataStore
{
    Task<RemoteEnergyTestPurchaseResponse> PurchaseTestEnergyAsync(
        RemoteEnergyTestPurchaseRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// A typed API failure returned by the command boundary. Callers use
/// <see cref="ErrorCode"/> to distinguish a retryable transport failure from a
/// revision conflict that needs a fresh bootstrap.
/// </summary>
public sealed class RemotePlayerApiException : Exception
{
    public long StatusCode { get; }
    public string ErrorCode { get; }
    public string ResponseBody { get; }
    public RemoteServiceControl ServiceControl { get; }

    public RemotePlayerApiException(
        long statusCode,
        string errorCode,
        string responseBody,
        RemoteServiceControl serviceControl = null,
        Exception innerException = null)
        : base(
            string.IsNullOrWhiteSpace(errorCode)
                ? $"Player API request failed with HTTP {statusCode}."
                : $"Player API request failed: {errorCode}.",
            innerException)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        ResponseBody = responseBody;
        ServiceControl = serviceControl;
    }
}

/// <summary>
/// Remote boundary for guest bootstrap, legacy profile commands, and the
/// configured full-snapshot save path for connected player sessions. Local
/// sessions continue to use their existing domain stores.
/// </summary>
public sealed partial class RemotePlayerDataStore : IRemotePlayerDataStore,
    IRemoteGuestSignInDataStore,
    IRemoteEconomyDataStore,
    IRemoteAccountResetDataStore,
    IRemotePlayerSnapshotDataStore,
    IRemoteGooglePlayIapDataStore,
    IRemoteAppleIapDataStore,
    IRemoteLiveGooglePlayIapStore,
    IRemoteHeroTestPurchaseDataStore,
    IRemoteEnergyTestPurchaseDataStore,
    IRemoteBossRankingReader,
    IRemotePublicProfileReader,
    IDisposable
{
    readonly ProjectSBackendSettings settings;
    readonly Uri apiEndpoint;
    readonly IAwsCredentialProvider credentialProvider;
    readonly IDisposable ownedCredentialProvider;
    readonly IReadOnlyDictionary<string, string> clientHeaders;
    readonly bool useActiveProviderSession;

    public RemotePlayerDataStore(ProjectSBackendSettings settings)
        : this(settings, new CognitoGuestCredentialProvider(settings), true)
    {
    }

    public RemotePlayerDataStore(
        ProjectSBackendSettings settings,
        IAwsCredentialProvider credentialProvider)
        : this(settings, credentialProvider, false)
    {
    }

    RemotePlayerDataStore(
        ProjectSBackendSettings settings,
        IAwsCredentialProvider credentialProvider,
        bool ownsCredentialProvider)
    {
        if (settings == null || !settings.IsConfigured || !settings.TryGetApiEndpoint(out Uri endpoint))
        {
            throw new ArgumentException("Configured ProjectS backend settings are required.", nameof(settings));
        }

        this.settings = settings;
        useActiveProviderSession = ownsCredentialProvider;
        apiEndpoint = endpoint;
        this.credentialProvider = credentialProvider
            ?? throw new ArgumentNullException(nameof(credentialProvider));
        clientHeaders = ProjectSClientPlatform.CreateRequestHeaders(
            settings.ClientVersion,
            settings.ClientBuild,
            settings.Environment);
        ownedCredentialProvider = ownsCredentialProvider
            ? credentialProvider as IDisposable
            : null;
    }

    internal const string WithdrawalRoute = "account-withdrawal";

    public Task<RemoteEnergyTestPurchaseResponse> PurchaseTestEnergyAsync(
        RemoteEnergyTestPurchaseRequest request, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(settings.Environment, "dev", StringComparison.Ordinal))
            throw new InvalidOperationException("The test energy purchase is restricted to development.");
        if (request == null || request.command != "PurchaseEnergyTest" || string.IsNullOrWhiteSpace(request.requestId)
            || request.expectedSnapshotVersion < 0 || request.expectedWalletVersion < 0 || request.expectedResourceVersion < 0)
            throw new ArgumentException("A complete test energy purchase request is required.", nameof(request));
        return SendAsync<RemoteEnergyTestPurchaseResponse>("POST", "commands", request, cancellationToken);
    }

    public Task<RemoteHeroTestPurchaseResponse> PurchaseTestHeroAsync(
        RemoteHeroTestPurchaseRequest request, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(settings.Environment, "dev", StringComparison.Ordinal))
            throw new InvalidOperationException("The test hero purchase is restricted to development.");
        if (request == null || request.command != "PurchaseHeroTest"
            || !GooglePlayTestHeroCatalog.TryGetCost(request.heroId, GooglePlayTestHeroCatalog.CurrentVersion, out _)
            || string.IsNullOrWhiteSpace(request.requestId) || string.IsNullOrWhiteSpace(request.contentVersion)
            || request.expectedSnapshotVersion < 0 || request.expectedWalletVersion < 0 || request.expectedHeroVersion < 0)
            throw new ArgumentException("A complete test hero purchase request is required.", nameof(request));
        return SendAsync<RemoteHeroTestPurchaseResponse>("POST", "commands", request, cancellationToken);
    }

    public Task<RemoteAppleIapClaimResponse> ClaimAppleIapAsync(
        RemoteAppleIapClaimRequest request, CancellationToken token = default)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.signedTransaction)
            || request.signedTransaction.Length > 32768 || request.expectedSnapshotVersion < 0)
            throw new ArgumentException("A signed Apple transaction and snapshot version are required.", nameof(request));
        RequireAppleSandboxAccess();
        return SendAsync<RemoteAppleIapClaimResponse>("POST", "apple-iap/claim", request, token);
    }

    public Task<RemoteAppleIapStatusResponse> GetAppleIapStatusAsync(RemoteAppleIapStatusRequest request,
        CancellationToken token = default)
    {
        if (request == null || !request.statusOnly || string.IsNullOrWhiteSpace(request.signedTransaction)
            || request.signedTransaction.Length > 32768)
            throw new ArgumentException("A signed Apple transaction is required.", nameof(request));
        RequireAppleSandboxAccess();
        return SendAsync<RemoteAppleIapStatusResponse>("POST", "apple-iap/claim", request, token);
    }

    public Task<RemoteAppleLedgerClaimResponse> ClaimAppleLedgerAsync(string signedTransaction,
        CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(signedTransaction) || signedTransaction.Length > 32768)
            throw new ArgumentException("A signed Apple transaction is required.", nameof(signedTransaction));
        RequireAppleSandboxAccess();
        return SendAsync<RemoteAppleLedgerClaimResponse>("POST", "apple-iap/claim",
            new RemoteAppleLedgerClaimRequest { signedTransaction = signedTransaction }, token);
    }

    public Task<RemoteAppleNoAdsResponse> GetAppleNoAdsAsync(CancellationToken token = default)
    {
        RequireAppleSandboxAccess();
        return SendAsync<RemoteAppleNoAdsResponse>("POST", "apple-iap/claim", new RemoteAppleNoAdsStatusRequest(), token);
    }

    public Task<RemoteAppleNoAdsResponse> ClaimAppleNoAdsAsync(string signedTransaction, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(signedTransaction) || signedTransaction.Length > 32768)
            throw new ArgumentException("A signed Apple transaction is required.", nameof(signedTransaction));
        RequireAppleSandboxAccess();
        return SendAsync<RemoteAppleNoAdsResponse>("POST", "apple-iap/claim",
            new RemoteAppleNoAdsClaimRequest { signedTransaction = signedTransaction }, token);
    }

    internal static bool CanUseAppleSandbox(string environment, string applicationId, RuntimePlatform platform,
        bool liveSandboxCapability) => CanUseApplePurchase(environment, applicationId, platform, liveSandboxCapability, false);

    internal static bool CanUseApplePurchase(string environment, string applicationId, RuntimePlatform platform,
        bool liveSandboxCapability, bool liveProductionCapability)
    {
        // DEV snapshot recovery can run before BackendSession is ready. The
        // LIVE path requires the official iOS app and a server-issued scope;
        // the server still independently verifies the signed Sandbox receipt.
        if (string.Equals(environment, "dev", StringComparison.Ordinal)) return true;
        return string.Equals(environment, "live", StringComparison.Ordinal)
            && platform == RuntimePlatform.IPhonePlayer
            && string.Equals(applicationId, "com.komopirates.shootshoothero", StringComparison.Ordinal)
            && (liveSandboxCapability || liveProductionCapability);
    }

    void RequireAppleSandboxAccess()
    {
        bool liveSandbox = BackendSession.State == BackendSessionState.Ready
            && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLiveSandbox == true;
        bool liveProduction = BackendSession.State == BackendSessionState.Ready
            && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLive == true;
        if (!CanUseApplePurchase(settings.Environment, Application.identifier, Application.platform, liveSandbox, liveProduction))
            throw new InvalidOperationException("Apple purchase recovery is unavailable for this session.");
    }

    public Task<RemoteGooglePlayIapClaimResponse> ClaimGooglePlayIapAsync(
        RemoteGooglePlayIapClaimRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.purchaseToken)
            || request.purchaseToken.Length > 4096 || request.expectedSnapshotVersion < 0)
            throw new ArgumentException("A Play purchase token and snapshot version are required.", nameof(request));
        if (!string.Equals(settings.Environment, "dev", StringComparison.Ordinal))
            throw new InvalidOperationException("Google Play test purchasing is restricted to development.");
        return SendAsync<RemoteGooglePlayIapClaimResponse>(
            "POST", "google-play-iap/claim", request, cancellationToken);
    }

    public Task<RemoteLiveGooglePlayClaimResponse> ClaimLiveGooglePlayIapAsync(
        RemoteLiveGooglePlayClaimRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.purchaseToken) || request.purchaseToken.Length > 4096)
            throw new ArgumentException("A Play purchase token is required.", nameof(request));
        bool live = string.Equals(settings.Environment, "live", StringComparison.Ordinal)
            && request.packageName == GoogleLiveBillingTestPolicy.ProductionPackage
            && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveIap == true;
        bool dev = string.Equals(settings.Environment, "dev", StringComparison.Ordinal)
            && request.packageName == "com.ninedragonsgames.shootshoothero.dev"
            && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevParityIap == true;
        if (!live && !dev)
            throw new InvalidOperationException("Live Play purchase recovery is unavailable for this session.");
        return SendAsync<RemoteLiveGooglePlayClaimResponse>("POST", "google-play-iap/claim", request, cancellationToken);
    }

    public Task<RemoteLiveGoogleNoAdsEntitlementResponse> GetLiveGoogleNoAdsEntitlementAsync(
        RemoteLiveGoogleNoAdsStatusRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null || request.productType != "noAds" || request.entitlementOnly != true
            || request.packageName != GoogleLiveBillingTestPolicy.ProductionPackage)
            throw new ArgumentException("A valid no-ads entitlement request is required.", nameof(request));
        if (!string.Equals(settings.Environment, "live", StringComparison.Ordinal)
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveNoAds != true)
            throw new InvalidOperationException("Live ad-removal recovery is unavailable for this session.");
        return SendAsync<RemoteLiveGoogleNoAdsEntitlementResponse>(
            "POST", "google-play-iap/status", request, cancellationToken);
    }

    public Task<RemoteLiveGoogleNoAdsEntitlementResponse> GetDevGoogleNoAdsEntitlementAsync(
        RemoteLiveGoogleNoAdsStatusRequest request, CancellationToken cancellationToken = default)
    {
        const string developmentPackage = "com.ninedragonsgames.shootshoothero.dev";
        if (request == null || request.productType != "noAds" || request.entitlementOnly != true
            || request.packageName != developmentPackage)
            throw new ArgumentException("A valid development no-ads entitlement request is required.", nameof(request));
        if (!string.Equals(settings.Environment, "dev", StringComparison.Ordinal)
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevNoAds != true)
            throw new InvalidOperationException("Development ad-removal recovery is unavailable for this session.");
        return SendAsync<RemoteLiveGoogleNoAdsEntitlementResponse>(
            "POST", "google-play-iap/status", request, cancellationToken);
    }

    public Task<RemoteLiveGoogleNoAdsClaimResponse> ClaimLiveGoogleNoAdsAsync(
        RemoteLiveGoogleNoAdsClaimRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.purchaseToken) || request.purchaseToken.Length > 4096
            || request.productType != "noAds" || request.packageName != GoogleLiveBillingTestPolicy.ProductionPackage)
            throw new ArgumentException("A valid no-ads purchase is required.", nameof(request));
        if (!string.Equals(settings.Environment, "live", StringComparison.Ordinal)
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveNoAds != true)
            throw new InvalidOperationException("Live ad-removal recovery is unavailable for this session.");
        // This is a receipt claim, not a request to start a checkout. A player
        // may return after Play accepted payment and the checkout switch was
        // turned off. The server verifies the token and applies its own rules
        // for existing receipts and in-flight UID purchases.
        return SendAsync<RemoteLiveGoogleNoAdsClaimResponse>(
            "POST", "google-play-iap/claim", request, cancellationToken);
    }

    public Task<RemoteLiveGoogleNoAdsClaimResponse> ClaimDevGoogleNoAdsAsync(
        RemoteLiveGoogleNoAdsClaimRequest request, CancellationToken cancellationToken = default)
    {
        const string developmentPackage = "com.ninedragonsgames.shootshoothero.dev";
        if (request == null || string.IsNullOrWhiteSpace(request.purchaseToken) || request.purchaseToken.Length > 4096
            || request.productType != "noAds" || request.packageName != developmentPackage)
            throw new ArgumentException("A valid development no-ads purchase is required.", nameof(request));
        if (!string.Equals(settings.Environment, "dev", StringComparison.Ordinal)
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevNoAds != true)
            throw new InvalidOperationException("Development ad-removal recovery is unavailable for this session.");
        // Do not strand a completed test purchase when new checkout is off.
        // Product and account authorization remain enforced by the server.
        return SendAsync<RemoteLiveGoogleNoAdsClaimResponse>(
            "POST", "google-play-iap/claim", request, cancellationToken);
    }

    public Task<RemoteGooglePlayIapStatusResponse> GetGooglePlayIapStatusAsync(
        RemoteGooglePlayIapStatusRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.purchaseToken) || request.purchaseToken.Length > 4096)
            throw new ArgumentException("A Play purchase token is required.", nameof(request));
        if (!string.Equals(settings.Environment, "dev", StringComparison.Ordinal))
            throw new InvalidOperationException("Google Play test purchasing is restricted to development.");
        return SendAsync<RemoteGooglePlayIapStatusResponse>(
            "POST", "google-play-iap/status", request, cancellationToken);
    }

    internal Task<AccountWithdrawalReply> SendWithdrawalAsync(AccountWithdrawalRequest request, CancellationToken token)
        => SendAsync<AccountWithdrawalReply>("POST", WithdrawalRoute, request, token, showLoading: false);

    public async Task<string> SignInGuestAsync(CancellationToken cancellationToken = default)
    {
        AccountWithdrawalReply reply = await SendWithdrawalAsync(
            new AccountWithdrawalRequest { action = "guest-sign-in" }, cancellationToken);
        return reply?.guestSession;
    }

    public Task<AccountResetResponse> ResetAccountAsync(AccountResetRequest request, CancellationToken cancellationToken = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        return SendAsync<AccountResetResponse>("POST", "account-reset", request, cancellationToken);
    }

    public Task<RemotePlayerBootstrapResponse> LoadBootstrapAsync(
        CancellationToken cancellationToken = default)
    {
        return SendAsync<RemotePlayerBootstrapResponse>(
            "GET",
            "bootstrap",
            null,
            cancellationToken);
    }

    public Task<RemotePlayerProfileResponse> LoadProfileAsync(
        CancellationToken cancellationToken = default)
    {
        return SendAsync<RemotePlayerProfileResponse>("GET", "profile", null, cancellationToken);
    }

    internal Task<RemotePlayerProfileResponse> CheckProviderSessionAsync(CancellationToken cancellationToken = default)
        => SendAsync<RemotePlayerProfileResponse>("GET", "profile", null, cancellationToken, showLoading: false);

    public Task<PlayerPublicProfileResponse> LoadPublicProfileAsync(
        string playerId, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParseExact(playerId, "D", out _))
            throw new ArgumentException("A valid player ID is required.", nameof(playerId));
        return SendAsync<PlayerPublicProfileResponse>("GET",
            "players/" + Uri.EscapeDataString(playerId) + "/public-profile", null, cancellationToken);
    }

    public Task<RemotePlayerMutationResponse> SaveProfileAsync(
        RemotePlayerProfile profile,
        int expectedVersion,
        string requestId = null,
        CancellationToken cancellationToken = default)
    {
        if (profile == null)
        {
            throw new ArgumentNullException(nameof(profile));
        }

        if (expectedVersion < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedVersion));
        }

        RemoteProfileMutationRequest request = new()
        {
            requestId = NormalizeRequestId(requestId),
            expectedVersion = expectedVersion,
            profile = profile
        };
        return SendAsync<RemotePlayerMutationResponse>("PUT", "profile", request, cancellationToken);
    }

    public Task<RemotePlayerMutationResponse> MigrateLegacyUserProfileAsync(
        RemotePlayerProfile profile,
        int expectedVersion,
        string requestId = null,
        CancellationToken cancellationToken = default)
    {
        if (profile == null)
        {
            throw new ArgumentNullException(nameof(profile));
        }

        if (expectedVersion < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedVersion));
        }

        RemoteLegacyProfileMigrationRequest request = new()
        {
            requestId = NormalizeRequestId(requestId),
            expectedVersion = expectedVersion,
            profile = profile
        };
        return SendAsync<RemotePlayerMutationResponse>(
            "POST",
            "profile/migrations/legacy-v1",
            request,
            cancellationToken);
    }

    public Task<RemoteEconomySnapshotResponse> LoadEconomyAsync(
        CancellationToken cancellationToken = default)
    {
        return SendAsync<RemoteEconomySnapshotResponse>("GET", "economy", null, cancellationToken);
    }

    public Task<RemoteDailyLoginClaimResponse> ClaimDailyLoginAsync(
        int expectedSnapshotVersion,
        string requestId,
        CancellationToken cancellationToken = default)
    {
        if (expectedSnapshotVersion < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedSnapshotVersion));
        }

        return SendAsync<RemoteDailyLoginClaimResponse>(
            "POST",
            "daily-login/claim",
            new RemoteDailyLoginClaimRequest
            {
                requestId = NormalizeRequestId(requestId),
                expectedSnapshotVersion = expectedSnapshotVersion
            },
            cancellationToken);
    }

    public Task<RemoteDailyQuestClaimCountResponse> RecordDailyQuestClaimCountAsync(
        string requestId,
        CancellationToken cancellationToken = default)
    {
        return SendAsync<RemoteDailyQuestClaimCountResponse>(
            "POST",
            "daily-quest/claim-count",
            new RemoteDailyQuestClaimCountRequest
            {
                requestId = NormalizeRequestId(requestId)
            },
            cancellationToken);
    }

    public Task<RemoteMailListResponse> LoadMailAsync(
        CancellationToken cancellationToken = default, bool showLoading = true)
    {
        return SendAsync<RemoteMailListResponse>("GET", "mail", null, cancellationToken, showLoading: showLoading);
    }

    public Task<BossRankingResponse> LoadBossRankingAsync(
        CancellationToken cancellationToken = default)
    {
        return SendAsync<BossRankingResponse>("GET", "boss-ranking", null, cancellationToken);
    }

    public Task<BossScoreSubmitResponse> SubmitBossScoreAsync(
        string seasonId, string runId, long score, string requestId,
        CancellationToken cancellationToken = default)
        => SubmitBossScoreAsync(seasonId, runId, score, requestId, null, cancellationToken);

    public Task<BossScoreSubmitResponse> SubmitBossScoreAsync(
        string seasonId, string runId, long score, string requestId,
        BossRecordLoadout recordLoadout, CancellationToken cancellationToken = default)
    {
        object body = CreateBossScoreSubmitRequest(seasonId, runId, score, requestId, recordLoadout);
        return SendAsync<BossScoreSubmitResponse>("POST", "boss-ranking", body, cancellationToken);
    }

    static object CreateBossScoreSubmitRequest(
        string seasonId, string runId, long score, string requestId, BossRecordLoadout recordLoadout)
    {
        if (string.IsNullOrWhiteSpace(seasonId) || string.IsNullOrWhiteSpace(runId) || score < 0)
            throw new ArgumentException("A season, authorized run and nonnegative score are required.");
        return recordLoadout == null
            ? new BossScoreSubmitRequest { seasonId = seasonId, runId = runId,
                requestId = NormalizeRequestId(requestId), score = score }
            : new BossScoreWithLoadoutSubmitRequest { seasonId = seasonId, runId = runId,
                requestId = NormalizeRequestId(requestId), score = score,
                recordLoadout = BossRecordLoadout.CopyOf(recordLoadout) };
    }

    public Task<BossSeasonResponse> LoadBossSeasonAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<BossSeasonResponse>("GET", "boss-season", null, cancellationToken);
    }

    public Task<BossRunStartResponse> StartBossRunAsync(string seasonId, string contentId,
        string requestId, CancellationToken cancellationToken = default)
    {
        return SendAsync<BossRunStartResponse>("POST", "boss-runs", new BossRunStartRequest
        {
            seasonId = seasonId, contentId = contentId, requestId = NormalizeRequestId(requestId)
        }, cancellationToken);
    }

    public Task<RemoteMailClaimResponse> ClaimMailAsync(
        string mailId,
        int expectedSnapshotVersion,
        string requestId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mailId))
        {
            throw new ArgumentException("Mail ID is required.", nameof(mailId));
        }
        if (expectedSnapshotVersion < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedSnapshotVersion));
        }
        return SendAsync<RemoteMailClaimResponse>(
            "POST", "mail/claim",
            new RemoteMailClaimRequest
            {
                mailId = mailId,
                requestId = NormalizeRequestId(requestId),
                expectedSnapshotVersion = expectedSnapshotVersion
            }, cancellationToken);
    }

    public Task<RemoteMailDismissResponse> DismissClaimedMailAsync(
        string[] mailIds, CancellationToken cancellationToken = default)
    {
        if (mailIds == null || mailIds.Length == 0 || mailIds.Length > 100)
        {
            throw new ArgumentException("Between 1 and 100 mail IDs are required.", nameof(mailIds));
        }
        return SendAsync<RemoteMailDismissResponse>(
            "POST", "mail/dismiss-claimed",
            new RemoteMailDismissRequest { mailIds = mailIds }, cancellationToken);
    }

    public Task<RemotePlayerSnapshotSaveResponse> SaveAllAsync(
        RemotePlayerSnapshotSaveRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request == null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        return SendAsync<RemotePlayerSnapshotSaveResponse>(
            "POST",
            request.mailIds != null && request.mailIds.Length > 0 ? "mail/claim-all" : "save-all",
            request,
            cancellationToken);
    }

    public Task<RemoteEconomyCommandResponse> ExecuteEconomyCommandAsync(
        PendingRemoteEconomyCommand command,
        int clientAttempt,
        CancellationToken cancellationToken = default)
    {
        if (command == null)
        {
            throw new ArgumentNullException(nameof(command));
        }

        if (!RemoteEconomyCommandNames.IsKnown(command.command)
            || string.IsNullOrWhiteSpace(command.requestId)
            || command.payload == null)
        {
            throw new ArgumentException("A complete remote economy command is required.", nameof(command));
        }

        RemoteEconomyCommandRequest request = new()
        {
            requestId = command.requestId.Trim(),
            command = command.command,
            clientAttempt = Math.Max(1, clientAttempt),
            contentVersion = command.contentVersion,
            expectedProfileVersion = command.expectedProfileVersion,
            expectedWalletVersion = command.expectedWalletVersion,
            expectedHeroVersion = command.expectedHeroVersion,
            expectedSkillVersion = command.expectedSkillVersion,
            expectedStageVersion = command.expectedStageVersion,
            expectedBoxVersion = command.expectedBoxVersion,
            expectedResourceVersion = command.expectedResourceVersion,
            expectedRuneVersion = command.expectedRuneVersion,
            payload = command.payload
        };
        return SendAsync<RemoteEconomyCommandResponse>("POST", "commands", request, cancellationToken);
    }

    internal Task<AppleLoginSession.Reply> SendAppleLinkAsync(AppleLoginSession.Request request, CancellationToken token)
    {
        if (!AppleLoginSession.IsSupported(settings) || AppleLoginSession.IsActive)
            throw new AppleLoginException("APPLE_IOS_REQUIRED");
        return SendAsync<AppleLoginSession.Reply>("POST", AppleLoginSession.LinkRoute, request, token, showLoading: false);
    }

    internal Task<GoogleLoginSession.Reply> SendGoogleLinkAsync(GoogleLoginSession.Request request, CancellationToken token)
    {
        if (!GoogleLoginSession.IsSupported(settings) || GoogleLoginSession.IsActive)
            throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
        return SendAsync<GoogleLoginSession.Reply>("POST", GoogleLoginSession.LinkRoute, request, token, showLoading: false);
    }

    async Task<TResponse> SendAsync<TResponse>(
        string method,
        string relativePath,
        object body,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string> additionalSignedHeaders = null,
        bool showLoading = true)
        where TResponse : class
    {
        var requestSession = BackendSession.HandshakeResult;
        using IDisposable requestScope = PlayerAccountReset.BeginRequest(relativePath, cancellationToken, out CancellationToken requestToken);
        cancellationToken = requestToken;
        additionalSignedHeaders ??= clientHeaders;
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        if (useActiveProviderSession && settings.Environment == "live"
            && (!GoogleLoginSession.IsActive || AppleLoginSession.IsActive))
            throw new InvalidOperationException("A Google session is required for the live billing trial.");
#endif
        AwsTemporaryCredentials credentials;
        try
        {
            if (useActiveProviderSession && AppleLoginSession.IsActive)
            {
                credentials = await AppleLoginSession.GetCredentialsAsync(settings, cancellationToken);
                additionalSignedHeaders = new Dictionary<string, string>(additionalSignedHeaders)
                    { [AppleLoginSession.SessionHeader] = AppleLoginSession.Token };
            }
            else if (useActiveProviderSession && GoogleLoginSession.IsActive)
            {
                credentials = await GoogleLoginSession.GetCredentialsAsync(settings, cancellationToken);
                additionalSignedHeaders = new Dictionary<string, string>(additionalSignedHeaders)
                    { [GoogleLoginSession.SessionHeader] = GoogleLoginSession.Token };
            }
            else
            {
                credentials = await credentialProvider.GetCredentialsAsync(cancellationToken);
                if (useActiveProviderSession)
                {
                    string guestSession = GuestLoginSession.GuestToken(settings.IdentityPoolId);
                    if (!string.IsNullOrEmpty(guestSession))
                        additionalSignedHeaders = new Dictionary<string, string>(additionalSignedHeaders)
                            { ["x-projects-guest-session"] = guestSession };
                }
            }
        }
        catch (GoogleLoginException error) when (ShouldEndExpiredProviderSession(requestSession,
                   BackendSession.HandshakeResult, useActiveProviderSession && GoogleLoginSession.IsActive, error.Code))
        {
            _ = GuestLoginSession.EndExpiredProviderSessionAsync(requestSession);
            throw;
        }
        catch (AppleLoginException error) when (ShouldEndExpiredProviderSession(requestSession,
                   BackendSession.HandshakeResult, useActiveProviderSession && AppleLoginSession.IsActive, error.Code))
        {
            _ = GuestLoginSession.EndExpiredProviderSessionAsync(requestSession);
            throw;
        }
        Uri requestUri = new($"{apiEndpoint.AbsoluteUri.TrimEnd('/')}/{relativePath.TrimStart('/')}");
        string jsonBody = body == null ? string.Empty : JsonUtility.ToJson(body);
        byte[] payload = Encoding.UTF8.GetBytes(jsonBody);
        AwsSignedRequestHeaders signature = AwsSigV4Signer.Sign(
            method,
            requestUri,
            settings.Region,
            "execute-api",
            credentials,
            payload,
            DateTime.UtcNow,
            additionalSignedHeaders);
        Dictionary<string, string> headers = new()
        {
            ["Content-Type"] = "application/json",
            ["X-Amz-Date"] = signature.AmzDate,
            ["X-Amz-Content-Sha256"] = signature.PayloadHash,
            ["X-Amz-Security-Token"] = signature.SessionToken,
            ["Authorization"] = signature.Authorization
        };
        if (additionalSignedHeaders != null)
        {
            foreach (KeyValuePair<string, string> header in additionalSignedHeaders)
            {
                if (headers.ContainsKey(header.Key))
                {
                    throw new ArgumentException(
                        $"The request header '{header.Key}' is already reserved.",
                        nameof(additionalSignedHeaders));
                }

                headers.Add(header.Key, header.Value);
            }
        }
        ProjectSHttpResponse response;
        try
        {
            bool accountLink = relativePath is AppleLoginSession.LinkRoute or GoogleLoginSession.LinkRoute;
            response = await ProjectSHttpTransport.SendJsonAsync(
                method,
                requestUri.AbsoluteUri,
                jsonBody,
                headers,
                relativePath == "mail/claim-all" ? 30
                    : accountLink ? 29 : settings.RequestTimeoutSeconds,
                accountLink ? 0 : settings.RequestRetryCount,
                cancellationToken,
                showLoading);
        }
        catch (ProjectSHttpRequestException exception)
        {
            RemotePlayerErrorResponse error = null;
            if (!string.IsNullOrWhiteSpace(exception.ResponseBody))
            {
                try { error = JsonUtility.FromJson<RemotePlayerErrorResponse>(exception.ResponseBody); }
                catch (ArgumentException) { /* Gateway errors are not always JSON. */ }
            }
            RemotePlayerApiException apiException = new(
                exception.StatusCode,
                error?.error,
                exception.ResponseBody,
                error?.serviceControl,
                exception);
            ApplyServiceControlRejection(apiException);
            bool expiredProvider = ShouldEndExpiredProviderSession(requestSession, BackendSession.HandshakeResult,
                useActiveProviderSession && (GoogleLoginSession.IsActive || AppleLoginSession.IsActive), apiException.ErrorCode);
            if (expiredProvider)
                _ = GuestLoginSession.EndExpiredProviderSessionAsync(requestSession);
            if (showLoading && !expiredProvider && apiException.StatusCode != 409 && !cancellationToken.IsCancellationRequested)
                BackendServiceControlOverlay.ShowRequestFailure(apiException, method != "GET");
            throw apiException;
        }
        TResponse result = JsonUtility.FromJson<TResponse>(response.Body);
        if (result == null)
        {
            throw new InvalidOperationException($"The guest API returned an invalid {relativePath} response.");
        }

        return result;
    }

    internal static bool ShouldEndExpiredProviderSession(RemoteGuestBootstrapResult requestSession,
        RemoteGuestBootstrapResult currentSession, bool providerActive, string errorCode)
        => providerActive && requestSession != null && ReferenceEquals(requestSession, currentSession)
           && (errorCode is "GOOGLE_SESSION_EXPIRED" or "APPLE_SESSION_EXPIRED" or "ACCOUNT_SESSION_EXPIRED");

    static string NormalizeRequestId(string requestId)
    {
        return string.IsNullOrWhiteSpace(requestId)
            ? Guid.NewGuid().ToString("N")
            : requestId.Trim();
    }

    static void ApplyServiceControlRejection(RemotePlayerApiException exception)
    {
        if (exception == null)
        {
            return;
        }

        if (string.Equals(
            exception.ErrorCode,
            "SERVICE_CONTROL_UNAVAILABLE",
            StringComparison.Ordinal))
        {
            BackendSession.MarkServiceUnavailable(exception);
            return;
        }

        if (string.Equals(exception.ErrorCode, "CLIENT_UPDATE_REQUIRED", StringComparison.Ordinal)
            || string.Equals(exception.ErrorCode, "SERVICE_MAINTENANCE", StringComparison.Ordinal)
            || string.Equals(exception.ErrorCode, "SERVICE_READ_ONLY", StringComparison.Ordinal))
        {
            BackendSession.MarkServiceBlocked(exception.ServiceControl);
        }
    }

    public void Dispose()
    {
        ownedCredentialProvider?.Dispose();
    }
}
