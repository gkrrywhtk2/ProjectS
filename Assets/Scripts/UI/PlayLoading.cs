using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class PlayLoading : MonoBehaviour
{
    public const string CommonLoadingObjectName = "Common_Loading";
    public const string LobbyObjectName = "Lobby";
    public const string HeroStatsAppliedFlag = "HeroStatsApplied";

    [Header("Flow")]
    [SerializeField] private GameRuntimeResetter runtimeResetter;
    [SerializeField] private bool deactivateLoadingOnComplete = true;

    [Header("Required Flags")]
    [SerializeField] private string[] requiredFlags = { HeroStatsAppliedFlag };

    private readonly HashSet<string> requiredFlagSet = new();
    private readonly Dictionary<string, bool> flagStates = new();
    private bool hasCompletedLoading;
    private bool loadingRequested;
    private int backendRequestCount;
    private bool backendRequestActivatedObject;
    private bool hideAfterBackendRequest;
    private static readonly AsyncLocal<int> backendOverlaySuppressionDepth = new();

    private void Awake()
    {
        CacheReferences();
        SyncRequiredFlags();
    }

    private void OnEnable()
    {
        CacheReferences();
        if (backendRequestCount > 0)
        {
            return;
        }

        SyncRequiredFlags();
        ResetAllFlags(false);

        if (Time.frameCount > 1)
        {
            BeginLoading();
        }
    }

    public void BeginLoading()
    {
        loadingRequested = true;
        TryCompleteLoading();
    }

    private void OnValidate()
    {
        SyncRequiredFlags();
    }

    public static bool ReportFlag(string flagId, bool isCompleted = true, bool registerIfMissing = true)
    {
        PlayLoading loading = FindExistingInstance();
        if (loading == null || string.IsNullOrWhiteSpace(flagId))
        {
            return false;
        }

        return loading.SetFlagState(flagId, isCompleted, registerIfMissing);
    }

    public static IDisposable BeginBackendRequest()
    {
        if (backendOverlaySuppressionDepth.Value > 0)
        {
            return null;
        }

        PlayLoading loading = FindExistingInstance();
        if (loading == null)
        {
            return null;
        }

        loading.AcquireBackendRequest();
        return new BackendRequestScope(loading);
    }

    // A flow with its own blocking UI can keep that UI visible during its requests.
    // AsyncLocal limits suppression to this async call chain, including retries.
    public static IDisposable SuppressBackendRequestOverlay()
    {
        backendOverlaySuppressionDepth.Value++;
        return new BackendOverlaySuppressionScope();
    }

    public static async Task WaitUntilHiddenAsync(CancellationToken cancellationToken = default)
    {
        PlayLoading loading = FindExistingInstance();
        while (loading != null && loading.gameObject.activeInHierarchy)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    public static bool RegisterRequiredFlag(string flagId)
    {
        PlayLoading loading = FindExistingInstance();
        if (loading == null || string.IsNullOrWhiteSpace(flagId))
        {
            return false;
        }

        loading.requiredFlagSet.Add(flagId);
        if (!loading.flagStates.ContainsKey(flagId))
        {
            loading.flagStates.Add(flagId, false);
        }

        return true;
    }

    public static bool ResetFlag(string flagId, bool registerIfMissing = true)
    {
        return ReportFlag(flagId, false, registerIfMissing);
    }

    public static void PrepareForNextLoading()
    {
        PlayLoading loading = FindExistingInstance();
        if (loading == null)
        {
            return;
        }

        loading.ResetAllFlags(false);
        if (loading.backendRequestCount > 0)
        {
            loading.hideAfterBackendRequest = true;
            if (!loading.gameObject.activeSelf)
            {
                loading.gameObject.SetActive(true);
            }

            return;
        }

        loading.gameObject.SetActive(false);
    }

    public void ResetAllFlags(bool defaultValue = false)
    {
        SyncRequiredFlags();
        hasCompletedLoading = false;
        loadingRequested = false;

        foreach (string flagId in requiredFlagSet)
        {
            if (string.IsNullOrWhiteSpace(flagId))
            {
                continue;
            }

            flagStates[flagId] = defaultValue;
        }
    }

    private bool SetFlagState(string flagId, bool isCompleted, bool registerIfMissing)
    {
        if (registerIfMissing && !requiredFlagSet.Contains(flagId))
        {
            requiredFlagSet.Add(flagId);
        }

        if (!flagStates.ContainsKey(flagId))
        {
            flagStates.Add(flagId, false);
        }

        flagStates[flagId] = isCompleted;

        if (isActiveAndEnabled)
        {
            TryCompleteLoading();
        }

        return true;
    }

    private void TryCompleteLoading()
    {
        if (!loadingRequested || hasCompletedLoading || !AreAllRequiredFlagsCompleted())
        {
            return;
        }

        hasCompletedLoading = true;
        runtimeResetter?.EnterPlayMode();

        if (deactivateLoadingOnComplete && backendRequestCount == 0)
        {
            gameObject.SetActive(false);
        }
    }

    private void AcquireBackendRequest()
    {
        if (backendRequestCount == 0)
        {
            backendRequestActivatedObject = !gameObject.activeSelf;
            hideAfterBackendRequest = false;
        }

        backendRequestCount++;
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }
    }

    private void ReleaseBackendRequest()
    {
        if (backendRequestCount <= 0)
        {
            return;
        }

        backendRequestCount--;
        if (backendRequestCount > 0)
        {
            return;
        }

        bool fullLoadingStillPending = loadingRequested && !hasCompletedLoading;
        bool shouldHide = !fullLoadingStillPending
            && (backendRequestActivatedObject
                || hideAfterBackendRequest
                || (loadingRequested && hasCompletedLoading && deactivateLoadingOnComplete));

        backendRequestActivatedObject = false;
        hideAfterBackendRequest = false;
        if (shouldHide && gameObject.activeSelf)
        {
            gameObject.SetActive(false);
        }
    }

    private sealed class BackendOverlaySuppressionScope : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            backendOverlaySuppressionDepth.Value--;
        }
    }

    private sealed class BackendRequestScope : IDisposable
    {
        private PlayLoading loading;

        public BackendRequestScope(PlayLoading loading)
        {
            this.loading = loading;
        }

        public void Dispose()
        {
            if (loading == null)
            {
                return;
            }

            loading.ReleaseBackendRequest();
            loading = null;
        }
    }

    private void CacheReferences()
    {
        if (runtimeResetter == null)
        {
            runtimeResetter = FindFirstObjectByType<GameRuntimeResetter>();
        }
    }

    private bool AreAllRequiredFlagsCompleted()
    {
        if (requiredFlagSet.Count == 0)
        {
            return true;
        }

        foreach (string flagId in requiredFlagSet)
        {
            if (string.IsNullOrWhiteSpace(flagId))
            {
                continue;
            }

            if (!flagStates.TryGetValue(flagId, out bool isCompleted) || !isCompleted)
            {
                return false;
            }
        }

        return true;
    }


    private void SyncRequiredFlags()
    {
        requiredFlagSet.Clear();

        if (requiredFlags == null)
        {
            return;
        }

        foreach (string flagId in requiredFlags)
        {
            if (string.IsNullOrWhiteSpace(flagId))
            {
                continue;
            }

            requiredFlagSet.Add(flagId);

            if (!flagStates.ContainsKey(flagId))
            {
                flagStates.Add(flagId, false);
            }
        }
    }

    private static PlayLoading FindExistingInstance()
    {
        PlayLoading[] loadings = Resources.FindObjectsOfTypeAll<PlayLoading>();
        foreach (PlayLoading loading in loadings)
        {
            if (loading == null || !loading.gameObject.scene.IsValid())
            {
                continue;
            }

            return loading;
        }

        return null;
    }

    private static GameObject FindSceneObjectByName(string objectName)
    {
        Transform[] transforms = Resources.FindObjectsOfTypeAll<Transform>();
        foreach (Transform targetTransform in transforms)
        {
            if (targetTransform == null)
            {
                continue;
            }

            GameObject targetObject = targetTransform.gameObject;
            if (!targetObject.scene.IsValid() || targetObject.name != objectName)
            {
                continue;
            }

            return targetObject;
        }

        return null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsurePlayLoadingComponent()
    {
        GameObject commonLoadingObject = FindSceneObjectByName(CommonLoadingObjectName);
        if (commonLoadingObject == null || commonLoadingObject.GetComponent<PlayLoading>() != null)
        {
            return;
        }

        commonLoadingObject.AddComponent<PlayLoading>();
    }
}
