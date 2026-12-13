using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

internal static class GoogleLoginSession
{
    internal const string SessionHeader = "X-ProjectS-Google-Session";
    internal const string LinkRoute = "auth/google/link";
    static readonly GoogleSessionRefreshCoordinator RefreshGate = new();
    static readonly object SessionStateGate = new();
    static long sessionGeneration;
    static GoogleRefreshSession active;
    static AwsTemporaryCredentials credentials;
    static string activePool;

    [Serializable] internal sealed class Request
    {
        public string action, challenge, identityToken, signupTicket, refreshToken, nextToken;
        public long snapshotVersion;
    }

    [Serializable] internal sealed class Reply
    {
        public string challenge, nonce, signupTicket, playerId, identityId, refreshToken;
        public string accessKeyId, secretKey, sessionToken;
        public long expiresAt;
        public bool linked;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        lock (SessionStateGate)
        {
            sessionGeneration++;
            active = null; credentials = null; activePool = null;
        }
    }

    internal static bool IsActive { get { lock (SessionStateGate) return active != null; } }
    internal static string PlayerId { get { lock (SessionStateGate) return active?.playerId; } }
    internal static string Token { get { lock (SessionStateGate) return active?.token; } }

    internal static bool IsSupported(ProjectSBackendSettings settings)
    {
#if UNITY_EDITOR
        if (EditorFirstLaunchTest.Active) return false;
#endif
        if (settings == null || !settings.IsConfigured || !settings.RequiresSuccessfulHandshakeForCurrentBuild
            || !GoogleIdentityPlatform.IsConfigured) return false;
        if (settings.Environment == "dev") return true;
#if UNITY_IOS && !UNITY_EDITOR
        return settings.Environment == "live" && Application.platform == RuntimePlatform.IPhonePlayer
            && Application.identifier == GoogleLiveBillingTestPolicy.ProductionPackage;
#elif PROJECTS_ANDROID_GOOGLE_AUTH
        // The public production build ships the Android bridge and OAuth
        // config only when production-live is built with a web client ID.
        return settings.Environment == "live" && Application.platform == RuntimePlatform.Android
            && Application.identifier == GoogleLiveBillingTestPolicy.ProductionPackage;
#else
        return false;
#endif
    }

    static string Key(ProjectSBackendSettings settings) => "google." + settings.IdentityPoolId;
    internal static bool CanResume(ProjectSBackendSettings settings) =>
        IsSupported(settings) && PlayerPrefs.GetInt(Key(settings), 0) == 1;

    internal static async Task<Reply> AuthenticateAsync(ProjectSBackendSettings settings,
        RemotePlayerDataStore currentAccount, CancellationToken token)
    {
        if (!IsSupported(settings)) throw new GoogleLoginException("GOOGLE_MOBILE_REQUIRED");
        bool linking = currentAccount != null;
        if (linking && (AppleLoginSession.IsActive || IsActive))
            throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
        string player = linking ? BackendSession.HandshakeResult?.Bootstrap?.state?.playerId : null;
        var request = new Request { action = "challenge" };
        var challenge = linking ? await currentAccount.SendGoogleLinkAsync(request, token)
            : await PublicRequest(settings, request, token);
        if (string.IsNullOrEmpty(challenge.challenge) || string.IsNullOrEmpty(challenge.nonce))
            throw new GoogleLoginException("GOOGLE_RESPONSE_INVALID");

        request.challenge = challenge.challenge;
        try { request.identityToken = await GoogleIdentityPlatform.AuthorizeAsync(challenge.nonce, token); }
        catch (Exception error) { TraceDevLinkFailure(settings, linking, "native", error); throw; }
        TraceDevLink(settings, linking, "native_complete");
        request.action = linking ? "link" : "sign-in";
        if (!linking) return await PublicRequest(settings, request, token);

        try { request.snapshotVersion = await GuestLoginSession.PrepareProviderLinkAsync(token); }
        catch (Exception error) { TraceDevLinkFailure(settings, true, "prepare", error); throw; }
        TraceDevLink(settings, true, "prepare_complete");
        try
        {
            var bootstrap = BackendSession.HandshakeResult?.Bootstrap;
            if (BackendSession.State != BackendSessionState.Ready || bootstrap?.state?.playerId != player
                || AppleLoginSession.IsActive || IsActive)
                throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
            Reply linked;
            try { linked = await currentAccount.SendGoogleLinkAsync(request, token); }
            catch (Exception error) { TraceDevLinkFailure(settings, true, "server", error); throw; }
            if (!linked.linked || linked.playerId != player)
                throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
            try { Activate(settings, linked, player); }
            catch (Exception error) { TraceDevLinkFailure(settings, true, "activate", error); throw; }
            GuestLoginSession.ForgetLinkedGuest(settings.IdentityPoolId);
            bootstrap.capabilities.googleLinked = true;
            bootstrap.capabilities.accountReset = false;
            return linked;
        }
        finally { GuestLoginSession.EndAppleLink(); }
    }

    static void TraceDevLink(ProjectSBackendSettings settings, bool linking, string stage)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (linking && settings.Environment == "dev") Debug.Log("[GoogleAuthDev] " + stage);
#endif
    }

    static void TraceDevLinkFailure(ProjectSBackendSettings settings, bool linking, string stage, Exception error)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!linking || settings.Environment != "dev") return;
        // Only fixed categories go to logcat. Do not log tokens, subjects or arbitrary exception messages.
        string reason = error switch
        {
            GoogleLoginException google when google.Code == "GOOGLE_PROOF_INVALID" => "native_proof_invalid",
            RemotePlayerApiException api when api.ErrorCode == "GOOGLE_ALREADY_LINKED" => "already_linked",
            RemotePlayerApiException api when api.ErrorCode == "GOOGLE_PROOF_INVALID" => "server_proof_invalid",
            InvalidOperationException invalid when invalid.Message == "Finish the test purchase before changing accounts." => "pending_purchase",
            InvalidOperationException invalid when invalid.Message == "Finish live purchase recovery before changing accounts." => "pending_purchase",
            InvalidOperationException invalid when invalid.Message == "The current account cannot be linked." => "account_unavailable",
            OperationCanceledException => "cancelled",
            _ => "other"
        };
        Debug.LogWarning("[GoogleAuthDev] stage=" + stage + " reason=" + reason + " type=" + error.GetType().Name);
#endif
    }

    internal static Task<Reply> ConfirmSignupAsync(ProjectSBackendSettings settings, string ticket, CancellationToken token) =>
        PublicRequest(settings, new Request { action = "signup", signupTicket = ticket }, token);

    internal static void Activate(ProjectSBackendSettings settings, Reply reply, string expectedPlayer = null,
        string rotatedToken = null, string expectedIdentity = null, long? expectedGeneration = null)
    {
        if (reply == null) throw new GoogleLoginException("GOOGLE_RESPONSE_INVALID");
        string token = reply.refreshToken ?? rotatedToken;
        var next = new AwsTemporaryCredentials(reply.accessKeyId, reply.secretKey, reply.sessionToken,
            DateTimeOffset.FromUnixTimeSeconds(reply.expiresAt));
        if (!next.IsUsable(DateTimeOffset.UtcNow) || string.IsNullOrEmpty(reply.playerId)
            || string.IsNullOrEmpty(token) || expectedPlayer != null && reply.playerId != expectedPlayer)
            throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        if (settings.Environment == "live" && (!Guid.TryParse(reply.playerId, out _)
            || !GoogleLiveBillingTestPolicy.IsValidIdentity(reply.identityId, settings.Region)
            || expectedIdentity != null && !string.Equals(reply.identityId, expectedIdentity, StringComparison.Ordinal)))
            throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
#endif
        lock (SessionStateGate)
        {
            if (expectedGeneration.HasValue && expectedGeneration.Value != sessionGeneration)
                throw new GoogleLoginException("GOOGLE_SESSION_EXPIRED");
            // A fresh sign-in fences any late refresh response from the prior account.
            if (!expectedGeneration.HasValue) sessionGeneration++;
            var saved = new GoogleRefreshSession { playerId = reply.playerId, identityId = reply.identityId, token = token };
            Save(settings, saved, authenticatedSignIn: !expectedGeneration.HasValue);
            PlayerPrefs.SetInt(Key(settings), 1);
            PlayerPrefs.Save();
            activePool = settings.IdentityPoolId;
            active = saved;
            credentials = next;
        }
    }

    static void Save(ProjectSBackendSettings settings, GoogleRefreshSession saved, bool authenticatedSignIn = false)
    {
        string json = JsonUtility.ToJson(saved);
        bool written = authenticatedSignIn
            ? GoogleIdentityPlatform.WriteAuthenticatedSession(Key(settings), json)
            : GoogleIdentityPlatform.WriteSession(Key(settings), json);
        if (!written)
            throw new GoogleLoginException("GOOGLE_KEYCHAIN_FAILED");
    }

    internal static async Task RestoreAsync(ProjectSBackendSettings settings, CancellationToken token)
    {
        await RefreshGate.ExecuteAsync(async () =>
        {
            long expectedGeneration;
            lock (SessionStateGate)
            {
                if (active != null && activePool == settings.IdentityPoolId) return true;
                expectedGeneration = sessionGeneration;
            }
            string json = GoogleIdentityPlatform.ReadSession(Key(settings));
            var saved = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<GoogleRefreshSession>(json);
            if (saved == null || string.IsNullOrEmpty(saved.token) || string.IsNullOrEmpty(saved.playerId))
                throw new GoogleLoginException("GOOGLE_SESSION_EXPIRED");
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
            if (settings.Environment == "live" && !GoogleLiveBillingTestPolicy.IsValidIdentity(saved.identityId, settings.Region))
                throw new GoogleLoginException("GOOGLE_SESSION_EXPIRED");
#endif
            await RotateAsync(settings, saved, expectedGeneration, token);
            return true;
        }, token);
    }

    internal static async Task<AwsTemporaryCredentials> GetCredentialsAsync(ProjectSBackendSettings settings,
        CancellationToken token)
    {
        return await RefreshGate.ExecuteAsync(async () =>
        {
            long expectedGeneration;
            GoogleRefreshSession saved;
            lock (SessionStateGate)
            {
                if (active == null || activePool != settings.IdentityPoolId || credentials == null)
                    throw new GoogleLoginException("GOOGLE_SESSION_EXPIRED");
                if (credentials.IsUsable(DateTimeOffset.UtcNow)) return credentials;
                expectedGeneration = sessionGeneration;
                saved = active;
            }
            await RotateAsync(settings, saved, expectedGeneration, token);
            lock (SessionStateGate)
            {
                if (sessionGeneration != expectedGeneration || active == null || credentials == null)
                    throw new GoogleLoginException("GOOGLE_SESSION_EXPIRED");
                return credentials;
            }
        }, token);
    }

    static async Task RotateAsync(ProjectSBackendSettings settings, GoogleRefreshSession saved,
        long expectedGeneration, CancellationToken token)
    {
        var reply = await GoogleRefreshExchange.ExecuteAsync(saved, value =>
            {
                lock (SessionStateGate)
                {
                    if (sessionGeneration != expectedGeneration) throw new GoogleLoginException("GOOGLE_SESSION_EXPIRED");
                    Save(settings, value);
                }
            },
            (current, next, cancellation) => PublicRequest(settings, new Request
                { action = "refresh", refreshToken = current, nextToken = next }, cancellation), token);
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        if (settings.Environment == "live" && reply?.refreshToken != null && reply.refreshToken != saved.pendingToken)
            throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
#endif
        Activate(settings, reply, saved.playerId, saved.pendingToken, saved.identityId, expectedGeneration);
    }

    internal static async Task RevokeSessionAsync(ProjectSBackendSettings settings)
    {
        if (IsActive)
            await PublicRequest(settings, new Request { action = "logout", refreshToken = Token }, CancellationToken.None);
    }

    internal static void Clear(ProjectSBackendSettings settings)
    {
        lock (SessionStateGate)
        {
            Reset();
            GoogleIdentityPlatform.SignOut();
            GoogleIdentityPlatform.WriteSession(Key(settings), null);
            PlayerPrefs.SetInt(Key(settings), 0);
            PlayerPrefs.Save();
        }
    }

    static async Task<Reply> PublicRequest(ProjectSBackendSettings settings, Request request, CancellationToken token)
    {
        if (!IsSupported(settings) || !settings.TryGetApiEndpoint(out Uri endpoint) || endpoint.Scheme != "https")
            throw new GoogleLoginException("GOOGLE_MOBILE_REQUIRED");
        try
        {
            var headers = ProjectSClientPlatform.CreateRequestHeaders(settings.ClientVersion, settings.ClientBuild, settings.Environment);
            var response = await ProjectSHttpTransport.SendJsonAsync("POST",
                endpoint.AbsoluteUri.TrimEnd('/') + "/auth/google", JsonUtility.ToJson(request),
                headers, 29, 0, token, false);
            return JsonUtility.FromJson<Reply>(response.Body) ?? throw new GoogleLoginException("GOOGLE_RESPONSE_INVALID");
        }
        catch (ProjectSHttpRequestException error)
        {
            var response = string.IsNullOrEmpty(error.ResponseBody) ? null
                : JsonUtility.FromJson<RemotePlayerErrorResponse>(error.ResponseBody);
            throw new GoogleLoginException(response?.error ?? "GOOGLE_UNAVAILABLE");
        }
    }
}

internal sealed class GoogleLoginException : Exception
{
    internal string Code { get; }
    internal GoogleLoginException(string code) : base(code) => Code = code;

    internal static string MessageKey(Exception error)
    {
        string code = (error as GoogleLoginException)?.Code ?? (error as RemotePlayerApiException)?.ErrorCode;
        return code switch
        {
            "GOOGLE_ALREADY_LINKED" => "system.google.conflict",
            "GOOGLE_DUPLICATE_SESSION" => "system.account.duplicate_session",
            "GOOGLE_SIGN_IN_REQUIRED" or "GOOGLE_SESSION_EXPIRED" => "system.google.sign_in_required",
            _ => "system.google.failed"
        };
    }
}

internal static class GoogleIosBridge
{
#if UNITY_IOS && !UNITY_EDITOR
    delegate void Result(int status, IntPtr token);
    [DllImport("__Internal")] static extern void ProjectSGoogleAuthorize(string nonce, Result callback);
    [DllImport("__Internal")] static extern int ProjectSGoogleIsConfigured();
    [DllImport("__Internal")] static extern void ProjectSGoogleSignOut();
    static readonly Result Callback = OnResult;
    static TaskCompletionSource<string> authorization;

    [AOT.MonoPInvokeCallback(typeof(Result))]
    static void OnResult(int status, IntPtr token)
    {
        var pending = authorization;
        authorization = null;
        if (status == 1) pending?.TrySetCanceled();
        else if (status == 0 && token != IntPtr.Zero) pending?.TrySetResult(Marshal.PtrToStringUTF8(token));
        else pending?.TrySetException(new GoogleLoginException("GOOGLE_PROOF_INVALID"));
    }
#endif

    internal static bool IsConfigured
    {
        get
        {
#if UNITY_IOS && !UNITY_EDITOR
            return ProjectSGoogleIsConfigured() != 0;
#else
            return false;
#endif
        }
    }

    internal static Task<string> AuthorizeAsync(string nonce, CancellationToken token)
    {
#if UNITY_IOS && !UNITY_EDITOR
        if (authorization != null) throw new GoogleLoginException("GOOGLE_REQUEST_PENDING");
        token.ThrowIfCancellationRequested();
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        authorization = pending;
        ProjectSGoogleAuthorize(nonce, Callback);
        return WaitAsync(pending, token);
#else
        return Task.FromException<string>(new GoogleLoginException("GOOGLE_MOBILE_REQUIRED"));
#endif
    }

    internal static void SignOut()
    {
#if UNITY_IOS && !UNITY_EDITOR
        ProjectSGoogleSignOut();
#endif
    }

    static async Task<string> WaitAsync(TaskCompletionSource<string> pending, CancellationToken token)
    {
        using var registration = token.Register(() => pending.TrySetCanceled());
        return await pending.Task;
    }
}
