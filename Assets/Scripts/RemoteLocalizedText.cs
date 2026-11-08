using System;

/// <summary>Reads language entries and the three legacy wire fields without growing the DTO per language.</summary>
[Serializable]
public class RemoteLocalizedText
{
    [Serializable]
    public sealed class Entry { public string locale, text; }
    public Entry[] entries;
    public string ko, en, ja;

    public string Get(string language)
    {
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
