using UnityEngine;

public class BoxSkinUnlockService : MonoBehaviour
{
    [SerializeField] private BoxSkinManager boxSkinManager;
    [SerializeField] private BoxProgressManager boxProgressManager;
    [SerializeField] private StageProgressManager stageProgressManager;

    void Awake()
    {
        CacheReferences();
    }

    public bool IsUnlockConditionMet(BoxSkinSO skin)
    {
        if (skin == null)
        {
            return false;
        }

        if (stageProgressManager == null || boxProgressManager == null)
        {
            CacheReferences();
        }

        switch (skin.UnlockConditionType)
        {
            case BoxSkinUnlockConditionType.None:
                return true;
            case BoxSkinUnlockConditionType.StageClear:
                return stageProgressManager != null
                    && stageProgressManager.IsStageCleared(skin.RequiredStageNumber, skin.RequiredStageLevel);
            case BoxSkinUnlockConditionType.BoxLevel:
                if (boxProgressManager == null)
                {
                    return false;
                }

                boxProgressManager.EnsureLoadedFromDataStore();
                return boxProgressManager.Level >= skin.RequiredBoxLevel;
            default:
                return false;
        }
    }

    public bool TryUnlockAvailableSkins()
    {
        CacheReferences();

        // Skin unlocks are derived inside UpgradeBox and CompleteStage on the
        // server. Re-running that derivation locally would create a display
        // state that has not actually been committed for this player.
        if (RemoteEconomyCoordinator.IsBoxProgressEnabledForCurrentBuild
            || BackendSession.UsesServerOnlyStorage)
        {
            return false;
        }

        if (boxSkinManager == null || boxProgressManager == null)
        {
            return false;
        }

        boxProgressManager.EnsureLoadedFromDataStore();

        bool unlockedAnySkin = false;
        foreach (BoxSkinSO skin in boxSkinManager.GetSortedSkins())
        {
            if (skin == null || boxProgressManager.IsSkinUnlocked(skin))
            {
                continue;
            }

            if (IsUnlockConditionMet(skin) && boxProgressManager.UnlockSkin(skin))
            {
                unlockedAnySkin = true;
            }
        }

        return unlockedAnySkin;
    }

    void CacheReferences()
    {
        if (boxSkinManager == null)
        {
            boxSkinManager = FindFirstObjectByType<BoxSkinManager>(FindObjectsInactive.Include);
        }

        if (boxProgressManager == null)
        {
            boxProgressManager = FindFirstObjectByType<BoxProgressManager>(FindObjectsInactive.Include);
        }

        if (boxProgressManager == null)
        {
            GameObject managerObject = new GameObject(nameof(BoxProgressManager));
            boxProgressManager = managerObject.AddComponent<BoxProgressManager>();
        }

        if (stageProgressManager == null)
        {
            stageProgressManager = FindFirstObjectByType<StageProgressManager>(FindObjectsInactive.Include);
        }

        if (stageProgressManager == null)
        {
            GameObject managerObject = new GameObject(nameof(StageProgressManager));
            stageProgressManager = managerObject.AddComponent<StageProgressManager>();
        }
    }
}
