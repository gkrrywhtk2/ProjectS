using UnityEngine;
using UnityEngine.Serialization;

public class InGameBoxSkinApplier : MonoBehaviour
{
    [SerializeField] private BoxProgressManager boxProgressManager;
    [FormerlySerializedAs("inGameBox")]
    [SerializeField] private InGameBox[] inGameBoxes;
    [SerializeField] private bool refreshOnEnable = true;

    bool isRefreshing;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        SubscribeToProgressChanged();

        if (refreshOnEnable)
        {
            Refresh();
        }
    }

    void OnDisable()
    {
        UnsubscribeFromProgressChanged();
    }

    public void Refresh()
    {
        if (isRefreshing)
        {
            return;
        }

        isRefreshing = true;
        try
        {
            CacheReferences();

            if (boxProgressManager == null || inGameBoxes == null || inGameBoxes.Length == 0)
            {
                return;
            }

            if (!boxProgressManager.HasLoadedFromDataStore)
            {
                boxProgressManager.EnsureLoadedFromDataStore();
            }

            BoxSkinSO selectedSkin = boxProgressManager.GetSelectedSkin();
            Sprite selectedSprite = selectedSkin != null ? selectedSkin.SkinSprite : null;

            foreach (InGameBox inGameBox in inGameBoxes)
            {
                if (inGameBox == null || inGameBox.boxImage == null)
                {
                    continue;
                }

                inGameBox.boxImage.sprite = selectedSprite;
                inGameBox.boxImage.enabled = selectedSprite != null;
            }
        }
        finally
        {
            isRefreshing = false;
        }
    }

    void SubscribeToProgressChanged()
    {
        CacheReferences();

        if (boxProgressManager != null)
        {
            boxProgressManager.ProgressChanged -= HandleBoxProgressChanged;
            boxProgressManager.ProgressChanged += HandleBoxProgressChanged;
        }
    }

    void UnsubscribeFromProgressChanged()
    {
        if (boxProgressManager != null)
        {
            boxProgressManager.ProgressChanged -= HandleBoxProgressChanged;
        }
    }

    void HandleBoxProgressChanged(BoxProgressManager manager)
    {
        Refresh();
    }

    void CacheReferences()
    {
        if (boxProgressManager == null)
        {
            boxProgressManager = FindFirstObjectByType<BoxProgressManager>(FindObjectsInactive.Include);
        }

        if (inGameBoxes == null || inGameBoxes.Length == 0)
        {
            InGameBox localBox = GetComponent<InGameBox>();
            if (localBox != null)
            {
                inGameBoxes = new[] { localBox };
            }
        }

        if (inGameBoxes == null || inGameBoxes.Length == 0)
        {
            inGameBoxes = GetComponentsInChildren<InGameBox>(true);
        }

        if (inGameBoxes == null || inGameBoxes.Length == 0)
        {
            inGameBoxes = FindObjectsByType<InGameBox>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        }
    }
}
