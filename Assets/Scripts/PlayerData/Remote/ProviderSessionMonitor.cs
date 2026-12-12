using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>Checks an enabled server session lease without scanning scenes or showing loading UI.</summary>
internal sealed class ProviderSessionMonitor : MonoBehaviour
{
    const float IntervalSeconds = 20f;
    static ProviderSessionMonitor instance;
    CancellationTokenSource stopped;
    bool checking;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (instance != null) return;
        var owner = new GameObject(nameof(ProviderSessionMonitor));
        DontDestroyOnLoad(owner);
        instance = owner.AddComponent<ProviderSessionMonitor>();
    }

    void Awake()
    {
        stopped = new CancellationTokenSource();
        StartCoroutine(CheckPeriodically());
    }

    void OnDestroy()
    {
        stopped?.Cancel();
        stopped?.Dispose();
        if (ReferenceEquals(instance, this)) instance = null;
    }

    IEnumerator CheckPeriodically()
    {
        var interval = new WaitForSecondsRealtime(IntervalSeconds);
        while (true)
        {
            yield return interval;
            _ = CheckAsync();
        }
    }

    void OnApplicationPause(bool paused)
    {
        if (!paused) _ = CheckAsync();
    }

    async Task CheckAsync()
    {
        var session = BackendSession.HandshakeResult;
        if (checking || BackendSession.State != BackendSessionState.Ready
            || session?.Bootstrap?.capabilities?.singleSession != true
            || (!GoogleLoginSession.IsActive && !AppleLoginSession.IsActive)) return;
        var settings = ProjectSBackendSettings.LoadFromResources();
        if (settings == null || stopped == null) return;
        checking = true;
        try
        {
            using var store = new RemotePlayerDataStore(settings);
            await store.CheckProviderSessionAsync(stopped.Token);
        }
        catch (OperationCanceledException) { }
        catch (GoogleLoginException error) when (error.Code == "GOOGLE_SESSION_EXPIRED")
        { await GuestLoginSession.EndExpiredProviderSessionAsync(session); }
        catch (AppleLoginException error) when (error.Code == "APPLE_SESSION_EXPIRED")
        { await GuestLoginSession.EndExpiredProviderSessionAsync(session); }
        catch (RemotePlayerApiException error) when (error.ErrorCode is "GOOGLE_SESSION_EXPIRED" or "APPLE_SESSION_EXPIRED" or "ACCOUNT_SESSION_EXPIRED")
        { await GuestLoginSession.EndExpiredProviderSessionAsync(session); }
        catch (Exception) { /* Transient network failure is not an account conflict. */ }
        finally { checking = false; }
    }
}
