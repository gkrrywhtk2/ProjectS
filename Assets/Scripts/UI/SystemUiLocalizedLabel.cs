using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

/// <summary>Owns bootstrap labels, including locale changes before tables have finished loading.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(TMP_Text))]
public sealed class SystemUiLocalizedLabel : MonoBehaviour
{
    [SerializeField] string key;
    public string Key => key;
    void OnEnable() { LocalizationSettings.SelectedLocaleChanged += Changed; Refresh(); }
    void OnDisable() => LocalizationSettings.SelectedLocaleChanged -= Changed;
    void Changed(Locale _) => Refresh();
    public void Refresh()
    {
        if (string.IsNullOrEmpty(key)) return;
        var text = GetComponent<TMP_Text>();
        text.text = SystemUiCopy.Get(key);
        text.GetComponent<UiTextStyle>()?.Apply(ProjectSLocalization.SelectedCode);
    }
    public static void Bind(TMP_Text text, string key)
    {
        var label = text.GetComponent<SystemUiLocalizedLabel>();
        if (label == null) label = text.gameObject.AddComponent<SystemUiLocalizedLabel>();
        label.key = key; label.enabled = true; label.Refresh();
    }
    public static void SetRaw(TMP_Text text, string value)
    {
        var label = text.GetComponent<SystemUiLocalizedLabel>();
        if (label != null) label.enabled = false;
        text.text = value;
    }
}

public static class SystemUiCopy
{
    public const string Table = "ButtomUI";
    internal static string GetEnglish(string key) => ProjectSLocalization.GetForLocale(Table, key, "en");
    public static string Get(string key) => ProjectSLocalization.Get(Table, key);
}
