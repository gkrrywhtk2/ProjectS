using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Retains the non-blocking comparison harness for internal diagnostics. When
/// the entry gate is enabled, BackendStartupGate owns the one required handshake
/// and this component deliberately does not create a second request.
/// </summary>
public sealed class InternalTesterRemoteBootstrapper : MonoBehaviour
{
    [SerializeField] private ProjectSBackendSettings settings;

    CancellationTokenSource cancellationTokenSource;
    RemoteGuestBootstrapService bootstrapService;
    bool isRunning;

    public RemoteBootstrapCacheComparison LastComparison { get; private set; }
    public string LastFailureMessage { get; private set; }
    public event Action<RemoteBootstrapCacheComparison> BootstrapCompared;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateForInternalTesters()
    {
        ProjectSBackendSettings settings = ProjectSBackendSettings.LoadFromResources();
        if (settings == null || !settings.IsEnabledForCurrentBuild)
        {
            return;
        }

        if (settings.RequiresSuccessfulHandshakeForCurrentBuild)
        {
            return;
        }

        if (FindFirstObjectByType<InternalTesterRemoteBootstrapper>(FindObjectsInactive.Include) != null)
        {
            return;
        }

        GameObject bootstrapperObject = new(nameof(InternalTesterRemoteBootstrapper));
        bootstrapperObject.AddComponent<InternalTesterRemoteBootstrapper>();
    }

    void Awake()
    {
        DontDestroyOnLoad(gameObject);
        settings ??= ProjectSBackendSettings.LoadFromResources();
        cancellationTokenSource = new CancellationTokenSource();
    }

    async void Start()
    {
        await RunAsync();
    }

    [ContextMenu("Run internal guest bootstrap")]
    void RunFromContextMenu()
    {
        _ = RunAsync();
    }

    public async Task RunAsync()
    {
        if (isRunning || settings == null || !settings.IsEnabledForCurrentBuild)
        {
            return;
        }

        isRunning = true;
        LastFailureMessage = null;
        try
        {
            bootstrapService ??= new RemoteGuestBootstrapService(settings);
            RemoteGuestBootstrapResult result = await bootstrapService.HandshakeAsync(cancellationTokenSource.Token);
            LastComparison = result.CacheComparison;
            Debug.Log(LastComparison.ToLogMessage(), this);
            BootstrapCompared?.Invoke(LastComparison);
        }
        catch (OperationCanceledException)
        {
            // Scene teardown is expected to cancel the best-effort validation call.
        }
        catch (Exception exception)
        {
            LastFailureMessage = exception.Message;
            Debug.LogWarning(
                "[RemoteBootstrap] Guest bootstrap failed. Local JSON cache remains active. " +
                exception.Message,
                this);
        }
        finally
        {
            isRunning = false;
        }
    }

    void OnDestroy()
    {
        cancellationTokenSource?.Cancel();
        cancellationTokenSource?.Dispose();
        bootstrapService?.Dispose();
    }
}
