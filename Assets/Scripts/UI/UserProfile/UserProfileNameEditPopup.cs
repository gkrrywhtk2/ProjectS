using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Controls the scene-authored User_Name popup rather than creating UI at runtime.
/// </summary>
public sealed class UserProfileNameEditPopup : MonoBehaviour
{
    const int DefaultNameChangeGemCost = 300;
    static int NameChangeGemCost =>
        ServerBalanceCache.GetSetting(ServerBalanceCache.ProfileRenameGemCostKey, DefaultNameChangeGemCost);
    const string NameInputPath = "Popup_OutTitle/Top/InputField01_Name";
    const string GemTextPath = "Dimmed/ResourceBar_Gem (2)/Text";

    [SerializeField] private TMP_InputField nameInput;
    [SerializeField] private TMP_Text gemAmountText;

    UserProfileManager userProfileManager;
    CurrencyManager currencyManager;
    IMECompositionMode previousImeCompositionMode;
    bool hasStoredImeCompositionMode;
    bool isSubmitting;

    void Awake()
    {
        CacheReferences();
        BindEvents();
    }

    void OnDestroy()
    {
        RestoreImeComposition();
        UnsubscribeCurrencyEvents();
        UnbindEvents();
    }

    void OnEnable()
    {
        SubscribeCurrencyEvents();
        RefreshGemAmount();
    }

    void OnDisable()
    {
        RestoreImeComposition();
        UnsubscribeCurrencyEvents();
    }

    public void Open(UserProfileManager manager)
    {
        userProfileManager = manager;
        CacheReferences();
        BindEvents();

        gameObject.SetActive(true);
        if (nameInput != null)
        {
            nameInput.text = FilterName(userProfileManager != null ? userProfileManager.UserName : string.Empty);
        }

        RefreshGemAmount();
        StartCoroutine(SelectInputOnNextFrame());
    }

    public void Close()
    {
        gameObject.SetActive(false);
    }

    /// <summary>
    /// Assign this method to Button_Ok's On Click event.
    /// </summary>
    public void ConfirmNameChange()
    {
        SaveName();
    }

    void SaveName()
    {
        string nextName = FilterName(nameInput != null ? nameInput.text : string.Empty);
        if (string.IsNullOrEmpty(nextName))
        {
            nameInput?.ActivateInputField();
            return;
        }

        if (userProfileManager == null)
        {
            return;
        }

        if (userProfileManager.UserName == nextName)
        {
            ToastMessage.Instance?.ShowSameName();
            return;
        }

        if (RemoteEconomyCoordinator.IsEnabledForCurrentBuild)
        {
            if (!isSubmitting)
            {
                _ = SaveRemoteNameAsync(nextName);
            }

            return;
        }

        CacheReferences();
        if (currencyManager == null || !currencyManager.TrySpendGem(NameChangeGemCost))
        {
            ToastMessage.Instance?.ShowNotEnoughCurrency();
            return;
        }

        userProfileManager.SetUserName(nextName);
        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Wallet | PlayerDataDomain.Profile);
        Close();
    }

    async System.Threading.Tasks.Task SaveRemoteNameAsync(string nextName)
    {
        isSubmitting = true;
        if (nameInput != null)
        {
            nameInput.interactable = false;
        }

        try
        {
            RemoteEconomyCommandResult result = await RemoteEconomyCoordinator.GetOrCreate()
                .RenameProfileAsync(nextName);
            if (result.IsSuccess)
            {
                Close();
                return;
            }

            if (string.Equals(result.ErrorCode, "INSUFFICIENT_CURRENCY", System.StringComparison.Ordinal))
            {
                currencyManager?.NotifyInsufficientCurrency(CurrencyKind.Gem);
                ToastMessage.Instance?.ShowNotEnoughCurrency();
            }
            else
            {
                Debug.LogWarning(
                    $"[RemoteEconomy] RenameProfile was not accepted: {result.ErrorCode ?? "unknown_error"}.",
                    this);
            }
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning("[RemoteEconomy] RenameProfile could not be confirmed.\n" + exception, this);
        }
        finally
        {
            isSubmitting = false;
            if (nameInput != null)
            {
                nameInput.interactable = true;
            }
        }
    }

    IEnumerator SelectInputOnNextFrame()
    {
        yield return null;
        if (nameInput == null || !gameObject.activeInHierarchy)
        {
            yield break;
        }

        DisableImeComposition();
        nameInput.Select();
        nameInput.ActivateInputField();
    }

    void BindEvents()
    {
        if (nameInput != null)
        {
            nameInput.onSelect.RemoveListener(HandleNameSelected);
            nameInput.onSelect.AddListener(HandleNameSelected);
            nameInput.onDeselect.RemoveListener(HandleNameDeselected);
            nameInput.onDeselect.AddListener(HandleNameDeselected);
            nameInput.onValueChanged.RemoveListener(HandleNameValueChanged);
            nameInput.onValueChanged.AddListener(HandleNameValueChanged);
        }
    }

    void UnbindEvents()
    {
        if (nameInput != null)
        {
            nameInput.onSelect.RemoveListener(HandleNameSelected);
            nameInput.onDeselect.RemoveListener(HandleNameDeselected);
            nameInput.onValueChanged.RemoveListener(HandleNameValueChanged);
        }
    }

    void HandleNameSelected(string _)
    {
        DisableImeComposition();
    }

    void HandleNameDeselected(string _)
    {
        RestoreImeComposition();
    }

    void HandleNameValueChanged(string value)
    {
        if (nameInput == null)
        {
            return;
        }

        string filteredName = FilterName(value);
        if (filteredName == value)
        {
            return;
        }

        nameInput.SetTextWithoutNotify(filteredName);
        nameInput.caretPosition = filteredName.Length;
        nameInput.ForceLabelUpdate();
    }

    void DisableImeComposition()
    {
        if (!hasStoredImeCompositionMode)
        {
            previousImeCompositionMode = Input.imeCompositionMode;
            hasStoredImeCompositionMode = true;
        }

        Input.imeCompositionMode = IMECompositionMode.Off;
    }

    void RestoreImeComposition()
    {
        if (!hasStoredImeCompositionMode)
        {
            return;
        }

        Input.imeCompositionMode = previousImeCompositionMode;
        hasStoredImeCompositionMode = false;
    }

    void SubscribeCurrencyEvents()
    {
        CacheReferences();
        if (currencyManager == null)
        {
            return;
        }

        currencyManager.GemChanged -= HandleGemChanged;
        currencyManager.GemChanged += HandleGemChanged;
    }

    void UnsubscribeCurrencyEvents()
    {
        if (currencyManager != null)
        {
            currencyManager.GemChanged -= HandleGemChanged;
        }
    }

    void HandleGemChanged(int _)
    {
        RefreshGemAmount();
    }

    void RefreshGemAmount()
    {
        if (gemAmountText != null)
        {
            gemAmountText.text = currencyManager != null ? currencyManager.Gem.ToString() : "0";
            CurrencyAmountFeedback.Bind(gemAmountText, currencyManager, CurrencyKind.Gem);
        }
    }

    void CacheReferences()
    {
        if (nameInput == null)
        {
            Transform inputTransform = transform.Find(NameInputPath);
            nameInput = inputTransform != null ? inputTransform.GetComponent<TMP_InputField>() : null;
        }

        if (nameInput != null)
        {
            nameInput.onValidateInput = ValidateNameCharacter;
        }

        if (gemAmountText == null)
        {
            Transform gemTextTransform = transform.Find(GemTextPath);
            gemAmountText = gemTextTransform != null ? gemTextTransform.GetComponent<TMP_Text>() : null;
        }

        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>(FindObjectsInactive.Include);
        }
    }

    static char ValidateNameCharacter(string _, int __, char addedChar)
    {
        return IsEnglishLetterOrDigit(addedChar) ? addedChar : '\0';
    }

    static string FilterName(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        char[] filteredCharacters = new char[value.Length];
        int filteredLength = 0;
        foreach (char character in value)
        {
            if (IsEnglishLetterOrDigit(character))
            {
                filteredCharacters[filteredLength++] = character;
            }
        }

        return new string(filteredCharacters, 0, filteredLength);
    }

    static bool IsEnglishLetterOrDigit(char character)
    {
        return character >= 'A' && character <= 'Z'
            || character >= 'a' && character <= 'z'
            || character >= '0' && character <= '9';
    }
}
