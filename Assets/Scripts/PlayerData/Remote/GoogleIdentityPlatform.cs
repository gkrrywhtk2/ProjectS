using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST && (PROJECTS_INTERNAL_BILLING_TEST || !PROJECTS_ANDROID_GOOGLE_AUTH)
#error The Google billing trial requires its Android auth feature and cannot use the fixed-identity trial mode.
#endif

/// <summary>Independent checks for the restricted Google-account billing trial.</summary>
public static class GoogleLiveBillingTestPolicy
{
    public const string ProductionPackage = "com.komopirates.shootshoothero";
    public static bool AllowsEntry(bool trialBuild, bool android, string environment, string packageName,
        bool configured, bool signedIn, bool approved, string sessionPlayer, string bootstrapPlayer) =>
        trialBuild && android && environment == "live" && packageName == ProductionPackage && configured
        && signedIn && approved && Guid.TryParse(sessionPlayer, out _)
        && string.Equals(sessionPlayer, bootstrapPlayer, StringComparison.Ordinal);

    public static bool IsValidIdentity(string identityId, string region)
    {
        if (string.IsNullOrWhiteSpace(region) || identityId == null) return false;
        string prefix = region + ":";
        return identityId.StartsWith(prefix, StringComparison.Ordinal)
            && Guid.TryParse(identityId.Substring(prefix.Length), out Guid identity)
            && identityId == prefix + identity.ToString("D");
    }
}

/// <summary>Platform dispatch for the existing server-verified Google flow.</summary>
internal static class GoogleIdentityPlatform
{
    internal static bool IsConfigured
    {
        get
        {
#if UNITY_ANDROID && !UNITY_EDITOR && PROJECTS_ANDROID_GOOGLE_AUTH
            return GoogleAndroidBridge.IsConfigured;
#else
            return GoogleIosBridge.IsConfigured;
#endif
        }
    }

    internal static Task<string> AuthorizeAsync(string nonce, CancellationToken cancellation)
    {
#if UNITY_ANDROID && !UNITY_EDITOR && PROJECTS_ANDROID_GOOGLE_AUTH
        return GoogleAndroidBridge.AuthorizeAsync(nonce, cancellation);
#else
        return GoogleIosBridge.AuthorizeAsync(nonce, cancellation);
#endif
    }

    internal static string ReadSession(string key)
    {
#if UNITY_ANDROID && !UNITY_EDITOR && PROJECTS_ANDROID_GOOGLE_AUTH
        return GoogleAndroidBridge.ReadSession(key);
#else
        return AppleIosBridge.Read(key);
#endif
    }

    internal static bool WriteSession(string key, string value)
    {
#if UNITY_ANDROID && !UNITY_EDITOR && PROJECTS_ANDROID_GOOGLE_AUTH
        return GoogleAndroidBridge.WriteSession(key, value);
#else
        return AppleIosBridge.Write(key, value);
#endif
    }

    internal static bool WriteAuthenticatedSession(string key, string value)
    {
#if UNITY_ANDROID && !UNITY_EDITOR && PROJECTS_ANDROID_GOOGLE_AUTH
        return GoogleAndroidBridge.WriteAuthenticatedSession(key, value);
#else
        return AppleIosBridge.Write(key, value);
#endif
    }

    internal static void SignOut()
    {
#if UNITY_ANDROID && !UNITY_EDITOR && PROJECTS_ANDROID_GOOGLE_AUTH
        GoogleAndroidBridge.SignOut();
#else
        GoogleIosBridge.SignOut();
#endif
    }
}

/// <summary>Android OAuth settings are absent by default and are not credentials.</summary>
[Serializable]
public sealed class GoogleAndroidAuthConfiguration
{
    public bool enabled;
    public string serverClientId;

    public bool IsValid()
    {
        const string suffix = ".apps.googleusercontent.com";
        if (!enabled || string.IsNullOrEmpty(serverClientId) || serverClientId.Length > 255
            || !serverClientId.EndsWith(suffix, StringComparison.Ordinal)) return false;
        string prefix = serverClientId.Substring(0, serverClientId.Length - suffix.Length);
        int separator = prefix.IndexOf('-');
        if (separator < 1 || separator == prefix.Length - 1) return false;
        for (int i = 0; i < prefix.Length; i++)
        {
            char c = prefix[i];
            if (i < separator && (c < '0' || c > '9')) return false;
            if (i > separator && !((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))) return false;
        }
        return true;
    }
}

#if UNITY_ANDROID && !UNITY_EDITOR && PROJECTS_ANDROID_GOOGLE_AUTH
/// <summary>
/// Optional JNI adapter. The native plugin is intentionally not included in
/// ordinary builds; a configured Web OAuth client and explicit build symbol
/// are both required. The backend remains responsible for all verification.
/// </summary>
internal static class GoogleAndroidBridge
{
    const string BridgeClass = "com.projects.auth.GoogleAuthBridge";
    const string StoreClass = "com.projects.auth.SecureSessionStore";
    const string SettingsResource = "ProjectSAndroidGoogleAuth";
    static readonly object Gate = new();
    static Pending pending;

    sealed class Pending
    {
        internal string Id;
        internal TaskCompletionSource<string> Completion;
        // Keep the JNI proxy alive until the Java callback is received.
        internal Callback Proxy;
    }

    [UnityEngine.Scripting.Preserve]
    sealed class Callback : AndroidJavaProxy
    {
        readonly string id;
        internal Callback(string requestId) : base(BridgeClass + "$Callback") { id = requestId; }
        [UnityEngine.Scripting.Preserve] public void success(string identityToken) => Complete(id, 0, identityToken);
        [UnityEngine.Scripting.Preserve] public void cancelled() => Complete(id, 1, null);
        [UnityEngine.Scripting.Preserve] public void failure() => Complete(id, 2, null);
    }

    static GoogleAndroidAuthConfiguration LoadConfiguration()
    {
        TextAsset asset = Resources.Load<TextAsset>(SettingsResource);
        if (asset == null) return null;
        try { return JsonUtility.FromJson<GoogleAndroidAuthConfiguration>(asset.text); }
        catch (Exception) { return null; }
    }

    internal static bool IsConfigured
    {
        get
        {
            var config = LoadConfiguration();
            if (config?.IsValid() != true) return false;
            try { using var bridge = new AndroidJavaClass(BridgeClass); return bridge.CallStatic<bool>("isAvailable"); }
            catch (Exception) { return false; }
        }
    }

    static AndroidJavaObject CurrentActivity()
    {
        using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        return unity.GetStatic<AndroidJavaObject>("currentActivity")
            ?? throw new GoogleLoginException("GOOGLE_MOBILE_REQUIRED");
    }

    internal static async Task<string> AuthorizeAsync(string nonce, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var config = LoadConfiguration();
        if (config?.IsValid() != true || string.IsNullOrWhiteSpace(nonce) || nonce.Length > 512)
            throw new GoogleLoginException("GOOGLE_MOBILE_REQUIRED");
        SynchronizationContext main = SynchronizationContext.Current
            ?? throw new GoogleLoginException("GOOGLE_MOBILE_REQUIRED");
        var request = new Pending { Id = Guid.NewGuid().ToString("N"),
            Completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously) };
        request.Proxy = new Callback(request.Id);
        lock (Gate)
        {
            if (pending != null) throw new GoogleLoginException("GOOGLE_REQUEST_PENDING");
            pending = request;
        }
        try
        {
            using var activity = CurrentActivity();
            using var bridge = new AndroidJavaClass(BridgeClass);
            bridge.CallStatic("begin", activity, config.serverClientId, nonce, request.Id, request.Proxy);
            using var registration = cancellation.Register(() =>
            {
                request.Completion.TrySetCanceled();
                main.Post(_ =>
                {
                    try { using var native = new AndroidJavaClass(BridgeClass); native.CallStatic("cancel", request.Id); }
                    catch (Exception) { /* A failed cancel cannot authorize a session. */ }
                    finally { Complete(request.Id, 1, null); }
                }, null);
            });
            return await request.Completion.Task;
        }
        catch
        {
            lock (Gate) if (ReferenceEquals(pending, request) && !request.Completion.Task.IsCanceled) pending = null;
            throw;
        }
    }

    static void Complete(string id, int status, string identityToken)
    {
        Pending request;
        lock (Gate)
        {
            if (pending == null || pending.Id != id) return;
            request = pending;
            pending = null;
        }
        if (status == 1) request.Completion.TrySetCanceled();
        else if (status == 0 && !string.IsNullOrWhiteSpace(identityToken)) request.Completion.TrySetResult(identityToken);
        else request.Completion.TrySetException(new GoogleLoginException("GOOGLE_PROOF_INVALID"));
    }

    internal static string ReadSession(string key)
    {
        try
        {
            using var activity = CurrentActivity();
            using var store = new AndroidJavaClass(StoreClass);
            return store.CallStatic<string>("read", activity, key);
        }
        // A restored ciphertext without its device key cannot be resumed;
        // require the user to sign in again rather than inventing an account.
        catch (Exception) { throw new GoogleLoginException("GOOGLE_SESSION_EXPIRED"); }
    }

    internal static bool WriteSession(string key, string value)
    {
        try
        {
            using var activity = CurrentActivity();
            using var store = new AndroidJavaClass(StoreClass);
            return store.CallStatic<bool>("write", activity, key, value);
        }
        catch (Exception) { return false; }
    }

    internal static bool WriteAuthenticatedSession(string key, string value)
    {
        try
        {
            using var activity = CurrentActivity();
            using var store = new AndroidJavaClass(StoreClass);
            return store.CallStatic<bool>("writeAuthenticated", activity, key, value);
        }
        catch (Exception) { return false; }
    }

    internal static void SignOut()
    {
        try { using var activity = CurrentActivity(); using var bridge = new AndroidJavaClass(BridgeClass); bridge.CallStatic("signOut", activity); }
        catch (Exception) { /* Local session deletion still proceeds. */ }
    }
}
#endif
