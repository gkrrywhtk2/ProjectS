using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

internal static class AppleLoginSession
{
    internal const string SessionHeader = "X-ProjectS-Apple-Session";
    internal const string LinkRoute = "auth/apple/link";
    static readonly SemaphoreSlim RefreshGate = new(1, 1);
    static SavedSession active;
    static AwsTemporaryCredentials credentials;
    static string activePool;

    [Serializable] internal sealed class Request
    {
        public string action, challenge, identityToken, authorizationCode, signupTicket, refreshToken, nextToken;
        public long snapshotVersion;
    }

    [Serializable] internal sealed class Reply
    {
        public string challenge, nonce, signupTicket, playerId, identityId;
        public string refreshToken, accessKeyId, secretKey, sessionToken;
        public long expiresAt;
    }

    [Serializable] sealed class SavedSession
    {
        public string playerId, token, appleUser, pendingToken;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { active = null; credentials = null; activePool = null; }

    internal static bool IsActive => active != null;
    internal static string PlayerId => active?.playerId;
    internal static string Token => active?.token;
    internal static bool IsSupported(ProjectSBackendSettings settings)
    {
#if UNITY_IOS && !UNITY_EDITOR
        return settings != null && settings.IsConfigured && settings.RequiresSuccessfulHandshakeForCurrentBuild
            && ((settings.Environment == "dev" && Application.identifier == "com.ninedragonsgames.shootshoothero.dev")
                || (settings.Environment == "live" && Application.identifier == "com.komopirates.shootshoothero"));
#else
        return false;
#endif
    }

    static string Key(ProjectSBackendSettings settings) => "apple." + settings.IdentityPoolId;

    internal static bool CanResume(ProjectSBackendSettings settings) =>
        IsSupported(settings) && PlayerPrefs.GetInt(Key(settings), 0) == 1;

    internal static async Task RestoreAsync(ProjectSBackendSettings settings, CancellationToken token)
    {
        if (IsActive && activePool == settings.IdentityPoolId) return;
        var json = AppleIosBridge.Read(Key(settings));
        var saved = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<SavedSession>(json);
        if (saved == null || string.IsNullOrEmpty(saved.token) || string.IsNullOrEmpty(saved.appleUser)
            || await AppleIosBridge.IsRevokedAsync(saved.appleUser, token))
        {
            Clear(settings);
            throw new AppleLoginException("APPLE_SESSION_EXPIRED");
        }
        await RotateAsync(settings, saved, token);
    }

    internal static async Task<(Reply reply, string user)> AuthenticateAsync(ProjectSBackendSettings settings,
        RemotePlayerDataStore guest, CancellationToken token)
    {
        if (!IsSupported(settings)) throw new AppleLoginException("APPLE_IOS_REQUIRED");
        var request = new Request { action = "challenge" };
        var challenge = guest == null ? await PublicRequest(settings, request, token)
            : await guest.SendAppleLinkAsync(request, token);
        if (string.IsNullOrEmpty(challenge.challenge) || string.IsNullOrEmpty(challenge.nonce))
            throw new AppleLoginException("APPLE_PROOF_INVALID");
        var proof = await AppleIosBridge.AuthorizeAsync(challenge.nonce, challenge.challenge, token);
        request.action = guest == null ? "sign-in" : "link";
        request.challenge = challenge.challenge;
        request.identityToken = proof.identityToken;
        request.authorizationCode = proof.code;
        if (guest == null)
            return (await PublicRequest(settings, request, token), proof.user);

        string player = BackendSession.HandshakeResult?.Bootstrap.state?.playerId;
        request.snapshotVersion = await GuestLoginSession.PrepareAppleLinkAsync(token);
        try
        {
            if (BackendSession.State != BackendSessionState.Ready
                || BackendSession.HandshakeResult?.Bootstrap.state?.playerId != player)
                throw new AppleLoginException("APPLE_ACCOUNT_CHANGED");
            var linked = await guest.SendAppleLinkAsync(request, token);
            Activate(settings, linked, proof.user, player);
            GuestLoginSession.ForgetLinkedGuest(settings.IdentityPoolId);
            var capabilities = BackendSession.HandshakeResult.Bootstrap.capabilities;
            capabilities.appleLinked = true;
            capabilities.accountReset = false;
            return (linked, proof.user);
        }
        finally { GuestLoginSession.EndAppleLink(); }
    }

    internal static Task<Reply> ConfirmSignupAsync(ProjectSBackendSettings settings, string ticket, CancellationToken token) =>
        PublicRequest(settings, new Request { action = "signup", signupTicket = ticket }, token);

    internal static void Activate(ProjectSBackendSettings settings, Reply reply, string appleUser,
        string expectedPlayer = null, string previousToken = null)
    {
        string token = reply.refreshToken ?? previousToken;
        var nextCredentials = ParseCredentials(reply);
        if (string.IsNullOrEmpty(appleUser) || string.IsNullOrEmpty(reply.playerId) || string.IsNullOrEmpty(token)
            || expectedPlayer != null && reply.playerId != expectedPlayer)
            throw new AppleLoginException("APPLE_ACCOUNT_CHANGED");
        var saved = new SavedSession { appleUser = appleUser, playerId = reply.playerId, token = token };
        if (!AppleIosBridge.Write(Key(settings), JsonUtility.ToJson(saved)))
            throw new AppleLoginException("APPLE_KEYCHAIN_FAILED");
        PlayerPrefs.SetInt(Key(settings), 1);
        PlayerPrefs.Save();
        activePool = settings.IdentityPoolId;
        active = saved;
        credentials = nextCredentials;
    }

    static AwsTemporaryCredentials ParseCredentials(Reply reply)
    {
        var value = new AwsTemporaryCredentials(reply.accessKeyId, reply.secretKey, reply.sessionToken,
            DateTimeOffset.FromUnixTimeSeconds(reply.expiresAt));
        if (!value.IsUsable(DateTimeOffset.UtcNow)) throw new AppleLoginException("APPLE_SESSION_EXPIRED");
        return value;
    }

    internal static async Task<AwsTemporaryCredentials> GetCredentialsAsync(ProjectSBackendSettings settings,
        CancellationToken token)
    {
        await RefreshGate.WaitAsync(token);
        try
        {
            var session = active;
            if (session == null || activePool != settings.IdentityPoolId)
                throw new AppleLoginException("APPLE_SESSION_EXPIRED");
            if (!credentials.IsUsable(DateTimeOffset.UtcNow))
            {
                if (await AppleIosBridge.IsRevokedAsync(session.appleUser, token))
                    throw new AppleLoginException("APPLE_SESSION_EXPIRED");
                await RotateAsync(settings, session, token);
            }
            return credentials;
        }
        finally { RefreshGate.Release(); }
    }

    static async Task RotateAsync(ProjectSBackendSettings settings, SavedSession saved, CancellationToken token)
    {
        if (string.IsNullOrEmpty(saved.pendingToken))
        {
            var random = new byte[32];
            using var generator = RandomNumberGenerator.Create();
            generator.GetBytes(random);
            saved.pendingToken = Convert.ToBase64String(random).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
        if (!AppleIosBridge.Write(Key(settings), JsonUtility.ToJson(saved)))
            throw new AppleLoginException("APPLE_KEYCHAIN_FAILED");
        var reply = await PublicRequest(settings,
            new Request { action = "refresh", refreshToken = saved.token, nextToken = saved.pendingToken }, token);
        token.ThrowIfCancellationRequested();
        Activate(settings, reply, saved.appleUser, saved.playerId, saved.pendingToken);
    }

    internal static async Task RevokeSessionAsync(ProjectSBackendSettings settings)
    {
        if (IsActive)
            await PublicRequest(settings, new Request { action = "logout", refreshToken = Token }, CancellationToken.None);
    }

    internal static void Clear(ProjectSBackendSettings settings)
    {
        Reset();
        AppleIosBridge.Write(Key(settings), null);
        PlayerPrefs.SetInt(Key(settings), 0);
        PlayerPrefs.Save();
    }

    static async Task<Reply> PublicRequest(ProjectSBackendSettings settings, Request request, CancellationToken token)
    {
        if (!IsSupported(settings) || !settings.TryGetApiEndpoint(out Uri endpoint) || endpoint.Scheme != "https")
            throw new AppleLoginException("APPLE_IOS_REQUIRED");
        try
        {
            var headers = ProjectSClientPlatform.CreateRequestHeaders(settings.ClientVersion, settings.ClientBuild, settings.Environment);
            var response = await ProjectSHttpTransport.SendJsonAsync("POST",
                endpoint.AbsoluteUri.TrimEnd('/') + "/auth/apple", JsonUtility.ToJson(request),
                headers, 29, 0, token, false);
            return JsonUtility.FromJson<Reply>(response.Body) ?? throw new AppleLoginException("APPLE_RESPONSE_INVALID");
        }
        catch (ProjectSHttpRequestException error)
        {
            var response = string.IsNullOrEmpty(error.ResponseBody) ? null
                : JsonUtility.FromJson<RemotePlayerErrorResponse>(error.ResponseBody);
            throw new AppleLoginException(response?.error ?? "APPLE_UNAVAILABLE");
        }
    }
}

internal sealed class AppleLoginException : Exception
{
    internal string Code { get; }
    internal AppleLoginException(string code) : base(code) => Code = code;

    internal static string MessageKey(Exception error)
    {
        string code = (error as AppleLoginException)?.Code ?? (error as RemotePlayerApiException)?.ErrorCode;
        return code switch
        {
            "APPLE_ALREADY_LINKED" => "system.apple.conflict",
            "APPLE_DUPLICATE_SESSION" => "system.account.duplicate_session",
            "APPLE_SIGN_IN_REQUIRED" or "APPLE_SESSION_EXPIRED" => "system.apple.sign_in_required",
            _ => "system.apple.failed"
        };
    }
}

internal static class AppleIosBridge
{
#if UNITY_IOS && !UNITY_EDITOR
    delegate void Result(int status, IntPtr token, IntPtr code, IntPtr user, IntPtr state);
    [DllImport("__Internal")] static extern void ProjectSAppleAuthorize(string nonce, string state, Result callback);
    [DllImport("__Internal")] static extern void ProjectSAppleCredentialState(string user, Result callback);
    [DllImport("__Internal")] static extern IntPtr ProjectSAppleReadKeychain(string key);
    [DllImport("__Internal")] static extern int ProjectSAppleWriteKeychain(string key, string value);
    [DllImport("__Internal")] static extern void ProjectSAppleFree(IntPtr value);
    static TaskCompletionSource<(string identityToken, string code, string user)> authorization;
    static TaskCompletionSource<bool> credentialState;
    static readonly Result AuthorizationCallback = OnAuthorization;
    static readonly Result StateCallback = OnCredentialState;

    [AOT.MonoPInvokeCallback(typeof(Result))]
    static void OnAuthorization(int status, IntPtr token, IntPtr code, IntPtr user, IntPtr state)
    {
        var pending = authorization;
        authorization = null;
        if (status == 1) pending?.TrySetCanceled();
        else if (status != 0 || token == IntPtr.Zero || code == IntPtr.Zero || user == IntPtr.Zero)
            pending?.TrySetException(new AppleLoginException("APPLE_PROOF_INVALID"));
        else pending?.TrySetResult((Marshal.PtrToStringUTF8(token), Marshal.PtrToStringUTF8(code), Marshal.PtrToStringUTF8(user)));
    }

    [AOT.MonoPInvokeCallback(typeof(Result))]
    static void OnCredentialState(int status, IntPtr token, IntPtr code, IntPtr user, IntPtr state)
    {
        var pending = credentialState;
        credentialState = null;
        pending?.TrySetResult(status == 1);
    }
#endif

    internal static async Task<(string identityToken, string code, string user)> AuthorizeAsync(
        string nonce, string state, CancellationToken cancellation)
    {
#if UNITY_IOS && !UNITY_EDITOR
        if (authorization != null) throw new AppleLoginException("APPLE_REQUEST_PENDING");
        var pending = new TaskCompletionSource<(string, string, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
        authorization = pending;
        using var registration = cancellation.Register(() => pending.TrySetCanceled());
        ProjectSAppleAuthorize(nonce, state, AuthorizationCallback);
        return await pending.Task;
#else
        await Task.Yield();
        throw new AppleLoginException("APPLE_IOS_REQUIRED");
#endif
    }

    internal static async Task<bool> IsRevokedAsync(string user, CancellationToken token)
    {
#if UNITY_IOS && !UNITY_EDITOR
        if (credentialState != null) return await credentialState.Task;
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        credentialState = pending;
        using var registration = token.Register(() => pending.TrySetCanceled());
        ProjectSAppleCredentialState(user, StateCallback);
        return await pending.Task;
#else
        await Task.Yield();
        return true;
#endif
    }

    internal static string Read(string key)
    {
#if UNITY_IOS && !UNITY_EDITOR
        IntPtr value = ProjectSAppleReadKeychain(key);
        try { return Marshal.PtrToStringUTF8(value); }
        finally { ProjectSAppleFree(value); }
#else
        return null;
#endif
    }

    internal static bool Write(string key, string value)
    {
#if UNITY_IOS && !UNITY_EDITOR
        return ProjectSAppleWriteKeychain(key, value) != 0;
#else
        return false;
#endif
    }
}
