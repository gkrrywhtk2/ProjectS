using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    const string LocalePreferenceKey = "selected-locale";

    [SerializeField] private GameObject dailyBonus7Day;
    [SerializeField] private AdFreeShopPopup adFreeShopPopup;
    public SettingUI settingUI;
    public DailyQuest_Root dailyQuest_Root;
    private bool languageButtonsRegistered;
    private UserProfileManager userProfileManager;
    private readonly CancellationTokenSource lifetimeCancellation = new();
    private readonly SemaphoreSlim languageSwitchGate = new(1, 1);

    async void Start()
    {
        if (settingUI == null)
            return;

        CancellationToken cancellationToken = lifetimeCancellation.Token;
        try
        {
            // Covers direct Main-scene Play Mode too, where BackendStartupGate
            // has not prepared localization before this scene's first frame.
            using (PlayLoading.BeginBackendRequest())
            {
                await LocalizationSettings.InitializationOperation.Task;
                cancellationToken.ThrowIfCancellationRequested();

                userProfileManager = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
                string code = userProfileManager?.CurrentProfile?.languageCode;
                bool needsWarmup = !LocalizationWarmup.IsReadyFor(code);
                if (needsWarmup)
                    await Task.Yield();

                await LocalizationWarmup.PrepareAsync(code, cancellationToken);
                if (needsWarmup)
                    await Task.Yield();

                cancellationToken.ThrowIfCancellationRequested();
            }

            if (userProfileManager != null)
                userProfileManager.ProfileChanged += OnProfileChanged;

            settingUI.EnsureLanguageRows();
            RegisterLanguageButtons();

            LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
            languageButtonsRegistered = true;
            if (userProfileManager != null)
                OnProfileChanged(userProfileManager.CurrentProfile);
            else
                OnLocaleChanged(LocalizationSettings.SelectedLocale);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Debug.LogError("[Localization] Initial UI language preparation failed.\n" + exception, this);
        }
    }

    void RegisterLanguageButtons()
    {
        if (settingUI == null || settingUI.buttons == null) return;
        foreach (var languageButton in settingUI.buttons)
        {
            if (languageButton != null && languageButton.TryGetComponent(out Button button))
            {
                button.onClick.AddListener(languageButton.SelectLocale);
                languageButton.LocaleSelected += OnLanguageSelected;
            }
        }
    }

    private void Update()
    {
        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.PlayTimeSeconds, Time.unscaledDeltaTime);
    }

    void OnDestroy()
    {
        lifetimeCancellation.Cancel();
        lifetimeCancellation.Dispose();

        if (userProfileManager != null)
            userProfileManager.ProfileChanged -= OnProfileChanged;

        if (!languageButtonsRegistered)
            return;

        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;

        if (settingUI == null || settingUI.buttons == null)
            return;

        foreach (var languageButton in settingUI.buttons)
        {
            if (languageButton != null && languageButton.TryGetComponent(out Button button))
            {
                button.onClick.RemoveListener(languageButton.SelectLocale);
                languageButton.LocaleSelected -= OnLanguageSelected;
            }
        }
    }

    void OnLanguageSelected(string code)
    {
        _ = ApplyLanguageAsync(code, true);
    }

    void OnProfileChanged(UserProfileData profile)
    {
        ProjectSLanguageCatalog catalog = ProjectSLanguageCatalog.Load();
        string preference = profile?.languageCode;
        if (!string.IsNullOrWhiteSpace(preference))
        {
            if (!LocalizationWarmup.IsReadyFor(preference))
                _ = ApplyLanguageAsync(preference, false);
        }
        else if (string.IsNullOrWhiteSpace(preference))
        {
            // Only genuinely unset preferences are migrated. A value from a newer
            // client must survive this build's temporary display-language fallback.
            string selectedCode = catalog?.GetReleasedCode(LocalizationSettings.SelectedLocale?.Identifier.Code);
            if (selectedCode != null)
                userProfileManager?.SetLanguageCode(selectedCode);
        }

        OnLocaleChanged(LocalizationSettings.SelectedLocale);
    }

    async Task ApplyLanguageAsync(string code, bool saveSelection)
    {
        CancellationToken cancellationToken = lifetimeCancellation.Token;
        bool enteredGate = false;
        try
        {
            await languageSwitchGate.WaitAsync(cancellationToken);
            enteredGate = true;
            cancellationToken.ThrowIfCancellationRequested();

            // A profile event can be queued while the player is choosing a new
            // language. Ignore it if that profile value is no longer current.
            if (!saveSelection && userProfileManager?.CurrentProfile?.languageCode != code)
                return;

            await PrepareLanguageWithLoadingAsync(code, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            if (saveSelection)
            {
                string explicitChoice = ProjectSLanguageCatalog.Load()?.GetReleasedCode(code);
                if (explicitChoice != null)
                {
                    PlayerPrefs.SetString(ProjectSInitialLanguageResolver.ExplicitLocalePreferenceKey, explicitChoice);
                    PlayerPrefs.Save();
                }
                userProfileManager?.SetLanguageCode(code);
            }

            OnLocaleChanged(LocalizationSettings.SelectedLocale);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Debug.LogError($"[Localization] Failed to switch to '{code}'.\n" + exception, this);
        }
        finally
        {
            if (enteredGate)
                languageSwitchGate.Release();
        }
    }

    static async Task PrepareLanguageWithLoadingAsync(string code, CancellationToken cancellationToken)
    {
        if (LocalizationWarmup.IsReadyFor(code))
            return;

        using (PlayLoading.BeginBackendRequest())
        {
            // Let the loading overlay render before changing visible text.
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            await LocalizationWarmup.PrepareAsync(code, cancellationToken);
            // Active LocalizeStringEvent listeners update when their table load completes.
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    void OnLocaleChanged(Locale locale)
    {
        string code = ProjectSLanguageCatalog.Load()?.GetReleasedCode(locale?.Identifier.Code);
        if (code != null
            && PlayerPrefs.GetString(LocalePreferenceKey) != code)
        {
            PlayerPrefs.SetString(LocalePreferenceKey, code);
            PlayerPrefs.Save();
        }

        if (settingUI != null)
            settingUI.RefreshLanguage(locale);
    }

    public void OpenSettings()
    {
        if (settingUI != null)
            settingUI.gameObject.SetActive(true);
    }

    public Task OpenSettingsAboveAsync(Canvas referenceCanvas, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (settingUI == null)
        {
            Debug.LogError("Cannot open the title settings because GameManager has no SettingUI reference.", this);
            return Task.CompletedTask;
        }

        if (referenceCanvas == null)
        {
            Debug.LogError("Cannot open the title settings because the title Canvas reference is missing.", this);
            return Task.CompletedTask;
        }

        // Show the panel immediately. Locale initialization can finish afterward and
        // register the language row buttons without delaying the settings window.
        settingUI.ShowAbove(referenceCanvas);
        OpenSettings();
        return Task.CompletedTask;
    }

    public void OpenDailyBonus7Day()
    {
        if (dailyBonus7Day != null)
        {
            dailyBonus7Day.SetActive(true);
        }
    }

    public void OpenDailyQuest()
    {
        if (dailyQuest_Root == null)
        {
            Debug.LogWarning("[GameManager] DailyQuest_Root is not assigned.", this);
            return;
        }

        dailyQuest_Root.gameObject.SetActive(true);
    }

    public void OpenAdFreeShop()
    {
        if (adFreeShopPopup == null && gameObject.scene.IsValid() && gameObject.scene.isLoaded)
        {
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                adFreeShopPopup = root.GetComponentInChildren<AdFreeShopPopup>(true);
                if (adFreeShopPopup != null)
                    break;
            }
        }

        if (adFreeShopPopup == null)
        {
            Debug.LogWarning("[GameManager] AdFreeShopPopup is not assigned and was not found in the current scene.", this);
            return;
        }
        adFreeShopPopup.Open();
    }
}
