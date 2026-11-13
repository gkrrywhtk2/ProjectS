using System;
using UnityEngine.Localization.Pseudo;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

/// <summary>Resolves server message codes from the client's Unity String Tables.
/// Legacy translated fields are retained only for older servers and old custom messages.</summary>
[Serializable]
public class RemoteLocalizedText
{
    [Serializable]
    public sealed class Entry { public string locale, text; }
    public Entry[] entries;
    public string ko, en, ja;
    public string code;
    public int seasonNumber, rank, tier;
    [NonSerialized] string cachedLanguage, cachedCode, cachedValue;
    [NonSerialized] int cachedSeasonNumber, cachedRank, cachedTier;
    [NonSerialized] bool cachedInitializationReady, hasCachedValue;
    [NonSerialized] uint cachedSnapshotRevision;

    public string Get(string language)
    {
        if (!string.IsNullOrEmpty(code))
        {
            bool initialized = LocalizationSettings.InitializationOperation.IsDone;
            var selected = LocalizationSettings.SelectedLocaleAsync;
            bool cacheable = selected.IsDone && selected.Status == AsyncOperationStatus.Succeeded
                && !(selected.Result is PseudoLocale);
            if (cacheable && hasCachedValue && cachedInitializationReady == initialized
                && cachedSnapshotRevision == ProjectSLocalization.SnapshotRevision
                && string.Equals(cachedLanguage, language, StringComparison.Ordinal)
                && string.Equals(cachedCode, code, StringComparison.Ordinal)
                && cachedSeasonNumber == seasonNumber && cachedRank == rank && cachedTier == tier)
                return cachedValue;
            string table = ProjectSLocalization.RuntimeTable;
            string key = code switch
            {
                "MAIL_DEFAULT_TITLE" => "mail.default_title",
                "MAIL_DEFAULT_BODY" => "mail.default_body",
                "BOSS_SEASON_REWARD_TITLE" when seasonNumber > 0 => "mail.boss_reward_title",
                "BOSS_SEASON_REWARD_BODY" when rank > 0 && tier > 0 => "mail.boss_reward_body",
                "SERVICE_MAINTENANCE" => "system.service.maintenance.message",
                "SERVICE_READ_ONLY" => "system.service.read_only.message",
                "SERVICE_UPDATE_REQUIRED" => "system.service.update.message",
                // New mail templates need a client String Table entry, not a
                // server release-language or message inventory update.
                _ when code.StartsWith("MAIL_", StringComparison.Ordinal)
                    => "mail.message_" + code.Substring("MAIL_".Length).ToLowerInvariant(),
                _ => null
            };
            if (code.StartsWith("SERVICE_", StringComparison.Ordinal)) table = SystemUiCopy.Table;
            object[] arguments = code switch
            {
                "BOSS_SEASON_REWARD_TITLE" => new object[] { seasonNumber },
                "BOSS_SEASON_REWARD_BODY" => new object[] { rank, tier },
                _ => Array.Empty<object>()
            };
            string result = key != null && ProjectSLocalization.TryGet(table, key, language, out string localized, arguments)
                ? localized : string.Empty;
            if (cacheable)
            {
                cachedLanguage = language; cachedCode = code; cachedValue = result;
                cachedSeasonNumber = seasonNumber; cachedRank = rank; cachedTier = tier;
                cachedInitializationReady = initialized; cachedSnapshotRevision = ProjectSLocalization.SnapshotRevision;
                hasCachedValue = true;
            }
            return result;
        }
        foreach (string code in ProjectSLocalization.FallbackCodes(language))
        {
            foreach (var entry in entries ?? Array.Empty<Entry>())
                if (entry != null && string.Equals(entry.locale, code, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(entry.text)) return entry.text;
            // Compatibility with already published responses; new languages never add fields here.
            string legacy = code switch { "ko" => ko, "en" => en, "ja" => ja, _ => null };
            if (!string.IsNullOrWhiteSpace(legacy)) return legacy;
        }
        return !string.IsNullOrWhiteSpace(ko) ? ko : !string.IsNullOrWhiteSpace(en) ? en : ja ?? string.Empty;
    }
}
