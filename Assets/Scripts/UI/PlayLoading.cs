using System.Collections.Generic;
using UnityEngine;

public class PlayLoading : MonoBehaviour
{
    public const string CommonLoadingObjectName = "Common_Loading";
    public const string LobbyObjectName = "Lobby";
    public const string HeroStatsAppliedFlag = "HeroStatsApplied";

    [Header("Targets")]
    [SerializeField] private GameObject[] lobbyObjects;
    [SerializeField] private bool deactivateLoadingOnComplete = true;

    [Header("Required Flags")]
    [SerializeField] private string[] requiredFlags = { HeroStatsAppliedFlag };

    private readonly HashSet<string> requiredFlagSet = new();
    private readonly Dictionary<string, bool> flagStates = new();
    private bool hasCompletedLoading;
    private bool loadingRequested;

    private void Awake()
    {
        SyncRequiredFlags();
    }

    private void OnEnable()
    {
        SyncRequiredFlags();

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

    public void ResetAllFlags(bool defaultValue = false)
    {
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

        for (int index = 0; index < lobbyObjects.Length; index++)
        {
            GameObject targetLobbyObject = lobbyObjects[index];
            if (targetLobbyObject == null)
            {
                continue;
            }

            targetLobbyObject.SetActive(false);
        }
        

        if (deactivateLoadingOnComplete)
        {
            gameObject.SetActive(false);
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
