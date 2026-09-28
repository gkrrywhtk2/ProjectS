using System.Collections.Generic;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class BoxSkinUIController : MonoBehaviour
{
    public BoxSkinManager boxSkinManager;
    public BoxProgressManager boxProgressManager;
    public BoxSkinUnlockService boxSkinUnlockService;
    public SkinBoxButton skinBoxButton_Prefabs;
    public GameObject skinBoxButton_Root;
    public TMP_Text skindesc;
    public Button selectButton;
    public Image FocusedSkinBox;

    readonly List<SkinBoxButton> skinButtons = new();
    SkinBoxButton focusedButton;
    bool isRefreshing;
    bool isRemoteCommandInFlight;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        SubscribeToProgressChanged();
        BindSelectButton();
        Refresh();
    }

    void OnDisable()
    {
        UnsubscribeFromProgressChanged();
        UnbindSelectButton();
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
            boxSkinUnlockService?.TryUnlockAvailableSkins();
            RebuildSkinButtons();
            ClearFocus();
        }
        finally
        {
            isRefreshing = false;
        }
    }

    void RebuildSkinButtons()
    {
        ClearSkinButtons();

        if (boxSkinManager == null || skinBoxButton_Prefabs == null || skinBoxButton_Root == null)
        {
            return;
        }

        foreach (BoxSkinSO skin in boxSkinManager.GetSortedSkins())
        {
            if (skin == null)
            {
                continue;
            }

            SkinBoxButton button = Instantiate(skinBoxButton_Prefabs, skinBoxButton_Root.transform);
            button.gameObject.SetActive(true);
            button.Initialize(skin, boxProgressManager, false, HandleSkinButtonClicked);
            skinButtons.Add(button);
        }
    }

    void ClearSkinButtons()
    {
        skinButtons.Clear();
        focusedButton = null;

        if (skinBoxButton_Root == null)
        {
            return;
        }

        SkinBoxButton[] existingButtons = skinBoxButton_Root.GetComponentsInChildren<SkinBoxButton>(true);
        foreach (SkinBoxButton existingButton in existingButtons)
        {
            if (existingButton != null)
            {
                Destroy(existingButton.gameObject);
            }
        }
    }

    void HandleSkinButtonClicked(SkinBoxButton button)
    {
        focusedButton = button;
        RefreshFocusState();
    }

    public void OnClickSelectSkin()
    {
        SelectFocusedSkin();
    }

    public async void SelectFocusedSkin()
    {
        if (boxProgressManager == null || focusedButton == null)
        {
            return;
        }

        if (RemoteEconomyCoordinator.IsBoxProgressEnabledForCurrentBuild)
        {
            if (isRemoteCommandInFlight || focusedButton.Skin == null)
            {
                return;
            }

            isRemoteCommandInFlight = true;
            try
            {
                RemoteEconomyCommandResult result = await RemoteEconomyCoordinator.GetOrCreate()
                    .SelectBoxSkinAsync(focusedButton.Skin.SkinId);
                if (!result.IsSuccess)
                {
                    Debug.LogWarning(
                        $"[BoxSkinUI] SelectBoxSkin was rejected: {result.ErrorCode}",
                        this);
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
            finally
            {
                isRemoteCommandInFlight = false;
                RefreshFocusState();
            }

            return;
        }

        if (boxProgressManager.TrySelectSkin(focusedButton.Skin))
        {
            PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Box);
            RefreshFocusState();
        }
    }

    void RefreshFocusState()
    {
        foreach (SkinBoxButton button in skinButtons)
        {
            if (button == null)
            {
                continue;
            }

            button.SetFocused(button == focusedButton);
            button.RefreshOwnershipState();
        }

        BoxSkinSO focusedSkin = focusedButton != null ? focusedButton.Skin : null;
        BoxSkinSO displaySkin = focusedSkin != null ? focusedSkin : GetCurrentSelectedSkin();
        bool hasFocusedSkin = focusedSkin != null;
        bool canSelectFocusedSkin = hasFocusedSkin
            && IsSkinUnlocked(focusedSkin)
            && !IsSkinSelected(focusedSkin);

        SetSelectButtonActive(canSelectFocusedSkin);
        RefreshSkinDescription(displaySkin);
        RefreshFocusedSkinBox(displaySkin);
    }

    void ClearFocus()
    {
        focusedButton = null;
        RefreshFocusState();
    }

    bool IsSkinUnlocked(BoxSkinSO skin)
    {
        return boxProgressManager != null && boxProgressManager.IsSkinUnlocked(skin);
    }

    bool IsSkinSelected(BoxSkinSO skin)
    {
        return boxProgressManager != null && boxProgressManager.IsSkinSelected(skin);
    }

    BoxSkinSO GetCurrentSelectedSkin()
    {
        if (boxProgressManager != null)
        {
            return boxProgressManager.GetSelectedSkin();
        }

        return boxSkinManager != null ? boxSkinManager.GetDefaultSkin() : null;
    }

    void RefreshSkinDescription(BoxSkinSO skin)
    {
        if (skindesc == null)
        {
            return;
        }

        if (skin == null
            || string.IsNullOrWhiteSpace(skin.UnlockTextTable)
            || string.IsNullOrWhiteSpace(skin.UnlockTextKey))
        {
            skindesc.text = string.Empty;
            return;
        }

        skindesc.text = LocalizationSettings.StringDatabase.GetLocalizedString(
            skin.UnlockTextTable,
            skin.UnlockTextKey);
    }

    void SetSelectButtonActive(bool isActive)
    {
        if (selectButton != null)
        {
            selectButton.gameObject.SetActive(isActive);
        }
    }

    void RefreshFocusedSkinBox(BoxSkinSO skin)
    {
        if (FocusedSkinBox == null)
        {
            return;
        }

        Sprite focusedSprite = skin != null ? skin.SkinSprite : null;
        FocusedSkinBox.sprite = focusedSprite;
        FocusedSkinBox.enabled = true;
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

        if (boxSkinUnlockService == null)
        {
            boxSkinUnlockService = FindFirstObjectByType<BoxSkinUnlockService>(FindObjectsInactive.Include);
        }

        if (boxSkinUnlockService == null)
        {
            GameObject serviceObject = new GameObject(nameof(BoxSkinUnlockService));
            boxSkinUnlockService = serviceObject.AddComponent<BoxSkinUnlockService>();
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

    void BindSelectButton()
    {
        if (selectButton == null)
        {
            return;
        }

        selectButton.onClick.RemoveListener(OnClickSelectSkin);
        selectButton.onClick.AddListener(OnClickSelectSkin);
    }

    void UnbindSelectButton()
    {
        if (selectButton != null)
        {
            selectButton.onClick.RemoveListener(OnClickSelectSkin);
        }
    }
}
