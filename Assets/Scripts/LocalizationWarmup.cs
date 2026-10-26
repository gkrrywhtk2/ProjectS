using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

/// <summary>
/// Loads the selected locale's string tables before gameplay UI is shown.
/// A locale change clears the string database's table cache, so loading must
/// happen after selecting the new locale.
/// </summary>
public static class LocalizationWarmup
{
    static Locale preparedLocale;
    static bool isListening;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        preparedLocale = null;
        isListening = false;
    }

    public static bool IsReadyFor(string languageCode)
    {
        if (preparedLocale == null) return false;
        Locale locale = ResolveLocale(languageCode);
        return locale != null
            && locale == LocalizationSettings.SelectedLocale
            && locale == preparedLocale;
    }

    public static async Task PrepareAsync(string languageCode, CancellationToken cancellationToken = default)
    {
        await LocalizationSettings.InitializationOperation.Task;
        cancellationToken.ThrowIfCancellationRequested();
        EnsureLocaleListener();

        Locale locale = ResolveLocale(languageCode);
        if (locale == null)
            throw new InvalidOperationException("No locale is available for localization.");

        if (LocalizationSettings.SelectedLocale != locale)
        {
            preparedLocale = null;
            LocalizationSettings.SelectedLocale = locale;
        }

        if (preparedLocale == locale)
            return;

        // GetAllTables loads and caches every String Table labeled for this
        // locale, including tables used by UI objects that are still inactive.
        var operation = LocalizationSettings.StringDatabase.GetAllTables(locale);
        Addressables.ResourceManager.Acquire(operation);
        try
        {
            while (!operation.IsDone)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (operation.Status != AsyncOperationStatus.Succeeded
                || operation.Result == null
                || operation.Result.Count == 0)
            {
                throw new InvalidOperationException(
                    $"String Tables could not be loaded for '{locale.Identifier.Code}'.");
            }

            if (LocalizationSettings.SelectedLocale != locale)
                throw new InvalidOperationException("Selected locale changed while its String Tables were loading.");

            preparedLocale = locale;
        }
        finally
        {
            Addressables.Release(operation);
        }
    }

    static Locale ResolveLocale(string languageCode)
    {
        ProjectSLanguageCatalog catalog = ProjectSLanguageCatalog.Load();
        if (catalog == null)
            throw new InvalidOperationException("The language catalog is missing from Resources.");
        string requested = string.IsNullOrWhiteSpace(languageCode)
            ? LocalizationSettings.SelectedLocale?.Identifier.Code : languageCode;
        ProjectSLanguageDefinition language = catalog.ResolveDisplayLanguage(requested);
        return language == null ? null : LocalizationSettings.AvailableLocales.GetLocale(language.Code);
    }

    static void EnsureLocaleListener()
    {
        if (isListening)
            return;

        // Removing first also handles repeated Play sessions with domain reload disabled.
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        isListening = true;
    }

    static void OnLocaleChanged(Locale locale)
    {
        // Unity may deliver the notification a frame after the tables finish.
        // That notification should not invalidate the cache we just prepared.
        if (preparedLocale != locale)
            preparedLocale = null;
    }
}
