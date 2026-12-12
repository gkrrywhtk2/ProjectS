using UnityEngine;

/// <summary>Install-local acknowledgement. Increment only the document requiring renewed consent.</summary>
public static class TermsAgreementStore
{
    const string PreferenceKey = "ProjectS.TermsAgreement";
    const int TermsVersion = 1;
    const int PrivacyVersion = 1;
    static string Current => $"{TermsVersion}:{PrivacyVersion}";

    public static bool IsCurrent => PlayerPrefs.GetString(PreferenceKey, "") == Current;

    public static void Accept()
    {
        // A single record prevents a partially saved pair of approvals.
        PlayerPrefs.SetString(PreferenceKey, Current);
        PlayerPrefs.Save();
    }
}
