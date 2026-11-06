using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

internal static class GoogleLoginSession
{
    internal const string SessionHeader = "X-ProjectS-Google-Session";
    internal const string LinkRoute = "auth/google/link";
    static readonly SemaphoreSlim RefreshGate = new(1, 1);
    static SavedSession active;
    static AwsTemporaryCredentials credentials;
    static string activePool;

    [Serializable] internal sealed class Request
    {
        public string action, challenge, identityToken, signupTicket, refreshToken, nextToken;
        public long snapshotVersion;
    }

    [Serializable] internal sealed class Reply
    {
        public string challenge, nonce, signupTicket, playerId, refreshToken;
        public string accessKeyId, secretKey, sessionToken;
        public long expiresAt;
        public bool linked;
    }

    [Serializable] sealed class SavedSession
    {
        public string playerId, token, pendingToken;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { active = null; credentials = null; activePool = null; }

    internal static bool IsActive => active != null;
    internal static string PlayerId => active?.playerId;
    internal static string Token => active?.token;

    internal static bool IsSupported(ProjectSBackendSettings settings) =>
        settings != null && settings.IsConfigured && settings.Environment == "dev"
        && settings.RequiresSuccessfulHandshakeForCurrentBuild && GoogleIosBridge.IsConfigured;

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
        request.identityToken = await GoogleIosBridge.AuthorizeAsync(challenge.nonce, token);
        request.action = linking ? "link" : "sign-in";
        if (!linking) return await PublicRequest(settings, request, token);

        request.snapshotVersion = await GuestLoginSession.PrepareProviderLinkAsync(token);
        try
        {
            var bootstrap = BackendSession.HandshakeResult?.Bootstrap;
            if (BackendSession.State != BackendSessionState.Ready || bootstrap?.state?.playerId != player
                || AppleLoginSession.IsActive || IsActive)
                throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
            var linked = await currentAccount.SendGoogleLinkAsync(request, token);
            if (!linked.linked || linked.playerId != player)
                throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
            Activate(settings, linked, player);
            GuestLoginSession.ForgetLinkedGuest(settings.IdentityPoolId);
            bootstrap.capabilities.googleLinked = true;
            bootstrap.capabilities.accountReset = false;
            return linked;
        }
        finally { GuestLoginSession.EndAppleLink(); }
    }

    internal static Task<Reply> ConfirmSignupAsync(ProjectSBackendSettings settings, string ticket, CancellationToken token) =>
        PublicRequest(settings, new Request { action = "signup", signupTicket = ticket }, token);

    internal static void Activate(ProjectSBackendSettings settings, Reply reply, string expectedPlayer = null,
        string rotatedToken = null)
    {
        string token = reply.refreshToken ?? rotatedToken;
        var next = new AwsTemporaryCredentials(reply.accessKeyId, reply.secretKey, reply.sessionToken,
            DateTimeOffset.FromUnixTimeSeconds(reply.expiresAt));
        if (!next.IsUsable(DateTimeOffset.UtcNow) || string.IsNullOrEmpty(reply.playerId)
            || string.IsNullOrEmpty(token) || expectedPlayer != null && reply.playerId != expectedPlayer)
            throw new GoogleLoginException("GOOGLE_ACCOUNT_CHANGED");
        var saved = new SavedSession { playerId = reply.playerId, token = token };
        Save(settings, saved);
        PlayerPrefs.SetInt(Key(settings), 1);
        PlayerPrefs.Save();
        activePool = settings.IdentityPoolId;
        active = saved;
        credentials = next;
    }

    static void Save(ProjectSBackendSettings settings, SavedSession saved)
    {
        if (!AppleIosBridge.Write(Key(settings), JsonUtility.ToJson(saved)))
            throw new GoogleLoginException("GOOGLE_KEYCHAIN_FAILED");
    }

    internal static async Task RestoreAsync(ProjectSBackendSettings settings, CancellationToken token)
    {
        if (IsActive && activePool == settings.IdentityPoolId) return;
        string json = AppleIosBridge.Read(Key(settings));
        var saved = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<SavedSession>(json);
        if (saved == null || string.IsNullOrEmpty(saved.token) || string.IsNullOrEmpty(saved.playerId))
            throw new GoogleLoginException("GOOGLE_SESSION_EXPIRED");
        await RotateAsync(settings, saved, token);
    }

    internal static async Task<AwsTemporaryCredentials> GetCredentialsAsync(ProjectSBackendSettings settings,
        CancellationToken token)
    {
        await RefreshGate.WaitAsync(token);
        try
        {
            if (!IsActive || activePool != settings.IdentityPoolId)
                throw new GoogleLoginException("GOOGLE_SESSION_EXPIRED");
            if (!credentials.IsUsable(DateTimeOffset.UtcNow))
                await RotateAsync(settings, active, token);
            return credentials;
        }
        finally { RefreshGate.Release(); }
    }

    static async Task RotateAsync(ProjectSBackendSettings settings, SavedSession saved, CancellationToken token)
    {
        if (string.IsNullOrEmpty(saved.pendingToken))
        {
            var bytes = new byte[32];
            using var random = RandomNumberGenerator.Create();
            random.GetBytes(bytes);
            saved.pendingToken = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
        Save(settings, saved);
        var reply = await PublicRequest(settings, new Request
            { action = "refresh", refreshToken = saved.token, nextToken = saved.pendingToken }, token);
        token.ThrowIfCancellationRequested();
        Activate(settings, reply, saved.playerId, saved.pendingToken);
    }

    internal static async Task RevokeSessionAsync(ProjectSBackendSettings settings)
    {
        if (IsActive)
            await PublicRequest(settings, new Request { action = "logout", refreshToken = Token }, CancellationToken.None);
    }

    internal static void Clear(ProjectSBackendSettings settings)
    {
        Reset();
        GoogleIosBridge.SignOut();
        AppleIosBridge.Write(Key(settings), null);
        PlayerPrefs.SetInt(Key(settings), 0);
        PlayerPrefs.Save();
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
