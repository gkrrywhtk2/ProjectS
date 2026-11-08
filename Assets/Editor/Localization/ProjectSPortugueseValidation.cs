using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Components;
using UnityEngine.Localization;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Offline evidence in the original Editor. Unrelated gameplay handlers stay disabled.</summary>
public static class ProjectSPortugueseValidation
{
    [Serializable] public sealed class StyleSource
    {
        public string path, file, id, prefabId, key, components, parentComponents, calibration;
        public Rect rect, parentRect;
    }
    [Serializable] public sealed class StyleSources { public List<StyleSource> entries = new(); }
    public static void Inspect()
    {
        var registry = (IEnumerable<UnityEngine.Rendering.Universal.Light2D>)typeof(UnityEngine.Rendering.Universal.Light2D).Assembly
            .GetType("UnityEngine.Rendering.Universal.Light2DManager").GetProperty("lights", BindingFlags.Public | BindingFlags.Static).GetValue(null);
        File.WriteAllLines(ProjectSPortugueseOnboarding.Output + "/light-registry.txt", registry.Select(l => l == null ? "destroyed" :
            l.name + " | " + l.GetInstanceID() + " | path=" + l.gameObject.scene.path + " | valid=" + l.gameObject.scene.IsValid()
            + " | persistent=" + EditorUtility.IsPersistent(l) + " | asset=" + AssetDatabase.GetAssetPath(l) + " | enabled=" + l.enabled));
        File.WriteAllLines(ProjectSPortugueseOnboarding.Output + "/preview-lights.txt", Resources.FindObjectsOfTypeAll<UnityEngine.Rendering.Universal.Light2D>()
            .Where(l => l.gameObject.scene.IsValid()).Select(l => l.gameObject.scene.path + " | handle=" + l.gameObject.scene.handle
                + " | preview=" + EditorSceneManager.IsPreviewScene(l.gameObject.scene) + " | enabled=" + l.enabled));
        File.WriteAllLines(ProjectSPortugueseOnboarding.Output + "/locale-state.txt", new[] {
            "settings=" + LocalizationSettings.Instance.name,
            "selected=" + LocalizationSettings.SelectedLocale?.Identifier.Code,
            "selectedCode=" + ProjectSLocalization.SelectedCode,
            "runtime=" + string.Join(",", LocalizationSettings.AvailableLocales.Locales.Select(l => l.Identifier.Code)),
            "editor=" + string.Join(",", UnityEditor.Localization.LocalizationEditorSettings.GetLocales().Select(l => l.Identifier.Code)),
            "PT=" + LocalizationSettings.AvailableLocales.GetLocale("pt-PT")?.Identifier.Code,
            "BR=" + LocalizationSettings.AvailableLocales.GetLocale("pt-BR")?.Identifier.Code });
        File.WriteAllLines(ProjectSPortugueseOnboarding.Output + "/open-scene-state.txt", Enumerable.Range(0, SceneManager.sceneCount)
            .Select(i => SceneManager.GetSceneAt(i)).Select(s => s.path + " | dirty=" + s.isDirty + " | loaded=" + s.isLoaded));
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            File.WriteAllLines(ProjectSPortugueseOnboarding.Output + "/after-open-lights.txt", registry.Select(l => l == null ? "destroyed" :
                l.name + " | " + l.GetInstanceID() + " | path=" + l.gameObject.scene.path + " | valid=" + l.gameObject.scene.IsValid()
                + " | preview=" + EditorSceneManager.IsPreviewScene(l.gameObject.scene) + " | persistent=" + EditorUtility.IsPersistent(l)
                + " | asset=" + AssetDatabase.GetAssetPath(l) + " | enabled=" + l.enabled));
            var data = new StyleSources();
            foreach (var style in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<UiTextStyle>(true)))
            {
                var identity = GlobalObjectId.GetGlobalObjectIdSlow(style);
                var text = style.GetComponent<TMP_Text>();
                data.entries.Add(new StyleSource { path = ProjectSKoreanTypographyValidation.PathOf(style.transform),
                    id = identity.targetObjectId.ToString(), prefabId = identity.targetPrefabId.ToString(), file = AssetDatabase.GUIDToAssetPath(identity.assetGUID.ToString()),
                    key = style.GetComponent<LocalizeStringEvent>()?.StringReference.TableEntryReference.Key,
                    calibration = identity.targetObjectId == 7023135536376307893 ? EditorJsonUtility.ToJson(style) : null,
                    rect = text.rectTransform.rect, parentRect = (text.transform.parent as RectTransform)?.rect ?? default,
                    components = string.Join(",", text.GetComponents<Component>().Select(c => c.GetType().Name)),
                    parentComponents = string.Join(",", text.transform.parent.GetComponents<Component>().Select(c => c.GetType().Name)) });
            }
            File.WriteAllText(ProjectSPortugueseOnboarding.Output + "/style-sources.json", JsonUtility.ToJson(data, true));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
#if UNITY_INCLUDE_TESTS
    public static IEnumerator VerifyRuntimeRoundTrips()
    {
        // Previewing Main alongside loaded scenes otherwise registers its unrelated 2D global light twice.
        // This UI fixture temporarily suspends only live light components, then restores them below.
        var lights = Resources.FindObjectsOfTypeAll<UnityEngine.Rendering.Universal.Light2D>()
            .Where(l => l.gameObject.scene.IsValid() && l.isActiveAndEnabled).ToArray();
        foreach (var light in lights) light.enabled = false;
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var root = new GameObject("Five locale runtime fixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.SetActive(false);
        bool hadPreference = PlayerPrefs.HasKey("selected-locale");
        string preference = PlayerPrefs.GetString("selected-locale");
        Action<Locale> callback = null;
        Scene moved = default;
        var transitions = new List<string>();
        try
        {
            var original = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SettingUI>(true))
                .First(s => s.selectedLanguageLabel != null);
            var copy = Object.Instantiate(original.gameObject, root.transform);
            foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)
                    && !(behaviour is LocalizeStringEvent)) behaviour.enabled = false;
            foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            foreach (var group in copy.GetComponents<CanvasGroup>()) group.alpha = 1;
            var settings = copy.GetComponent<SettingUI>(); settings.EnsureLanguageRows();
            var rect = (RectTransform)copy.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1170, 2532); scaler.matchWidthOrHeight = .5f;
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 1000;
            var manager = root.AddComponent<GameManager>(); manager.enabled = false; manager.settingUI = settings;
            var method = typeof(GameManager).GetMethod("OnLocaleChanged", BindingFlags.Instance | BindingFlags.NonPublic);
            callback = locale => method.Invoke(manager, new object[] { locale });
            LocalizationSettings.SelectedLocaleChanged += callback;
            var label = new GameObject("Bootstrap status", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
            label.transform.SetParent(root.transform, false); label.rectTransform.sizeDelta = new Vector2(900, 150);
            label.rectTransform.anchoredPosition = new Vector2(0, 1000);
            UiTextStyle.SetRole(label, UiTextRole.Body); SystemUiLocalizedLabel.Bind(label, "system.loading.server");
            root.SetActive(true); copy.SetActive(true); yield return null;
            var codes = ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released).Select(l => l.Code).ToArray();
            NUnit.Framework.Assert.That(codes.Length, IsEqual(5));
            NUnit.Framework.Assert.That(settings.buttons.Select(b => b.LocaleCode), NUnit.Framework.Is.EquivalentTo(codes));
            int count = settings.buttons.Length;
            settings.EnsureLanguageRows();
            NUnit.Framework.Assert.That(settings.buttons.Length, IsEqual(count), "Reopening must not duplicate generated rows.");
            foreach (string from in codes)
                foreach (string to in codes.Where(c => c != from))
                {
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(from); yield return null;
                    settings.buttons.Single(b => b.LocaleCode == to).SelectLocale(); yield return null;
                    NUnit.Framework.Assert.That(ProjectSLocalization.SelectedCode, IsEqual(to));
                    NUnit.Framework.Assert.That(label.text, IsEqual(ProjectSLocalization.GetForLocale("ButtomUI", "system.loading.server", to)));
                    NUnit.Framework.Assert.That(label.font, NUnit.Framework.Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Body, to)));
                    NUnit.Framework.Assert.That(settings.selectedLanguageLabel.text, IsEqual(ProjectSLanguageCatalog.Load().Find(to).PickerLabel));
                    NUnit.Framework.Assert.That(settings.flag.sprite, NUnit.Framework.Is.SameAs(settings.buttons.Single(b => b.LocaleCode == to).countryFlag.sprite));
                    NUnit.Framework.Assert.That(new PlayerPrefLocaleSelector().GetStartupLocale(LocalizationSettings.AvailableLocales).Identifier.Code, IsEqual(to));
                    copy.SetActive(false); copy.SetActive(true); yield return null;
                    var clone = Object.Instantiate(label.gameObject, root.transform);
                    try
                    {
                        yield return null;
                        NUnit.Framework.Assert.That(clone.GetComponent<TMP_Text>().text, IsEqual(label.text));
                        NUnit.Framework.Assert.That(clone.GetComponent<TMP_Text>().font, NUnit.Framework.Is.SameAs(label.font));
                    }
                    finally { Object.DestroyImmediate(clone); }
                    transitions.Add(from + " -> " + to);
                }
            // Move the actual subscribed text across a real scene boundary, then change its locale.
            moved = SceneManager.CreateScene("Portuguese runtime scene boundary");
            label.transform.SetParent(null, true); SceneManager.MoveGameObjectToScene(label.gameObject, moved);
            foreach (string code in new[] { "pt-PT", "pt-BR", "ko" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code); yield return null;
                NUnit.Framework.Assert.That(label.text, IsEqual(ProjectSLocalization.GetForLocale("ButtomUI", "system.loading.server", code)));
            }
            Object.DestroyImmediate(label.gameObject);
            foreach (string code in codes)
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code); yield return null;
                settings.buttons[0].transform.parent.parent.gameObject.SetActive(true);
                Canvas.ForceUpdateCanvases();
                yield return new WaitForEndOfFrame();
                var screenshot = ScreenCapture.CaptureScreenshotAsTexture();
                try { File.WriteAllBytes(ProjectSPortugueseOnboarding.Output + "/runtime-picker-" + code + ".png", screenshot.EncodeToPNG()); }
                finally { Object.DestroyImmediate(screenshot); }
            }
            File.WriteAllLines(ProjectSPortugueseOnboarding.Output + "/runtime-transitions.txt", transitions);
        }
        finally
        {
            if (callback != null) LocalizationSettings.SelectedLocaleChanged -= callback;
            Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene);
            foreach (var light in lights) if (light != null) light.enabled = true;
            if (moved.IsValid()) SceneManager.UnloadSceneAsync(moved);
            if (hadPreference) PlayerPrefs.SetString("selected-locale", preference); else PlayerPrefs.DeleteKey("selected-locale");
            PlayerPrefs.Save();
        }
    }
    static NUnit.Framework.Constraints.EqualConstraint IsEqual(object value) => NUnit.Framework.Is.EqualTo(value);
#endif
    public static void Capture()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        const string directory = ProjectSPortugueseOnboarding.Output + "/captures";
        Directory.CreateDirectory(directory);
        var report = new ProjectSKoreanTypographyValidation.CaptureReport { phase = "portuguese" };
        try
        {
            var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
            var settings = all.Select(t => t.GetComponent<SettingUI>()).First(s => s != null && s.selectedLanguageLabel != null);
            File.WriteAllLines(ProjectSPortugueseOnboarding.Output + "/settings-style-ids.txt", settings.GetComponentsInChildren<LocalizeStringEvent>(true)
                .Where(e => e.GetComponent<UiTextStyle>() != null).Select(e => e.StringReference.TableEntryReference.Key + "|"
                    + GlobalObjectId.GetGlobalObjectIdSlow(e.GetComponent<UiTextStyle>()).targetObjectId + "|"
                    + ProjectSKoreanTypographyValidation.PathOf(e.transform))
                .Concat(new[] { "selectedLanguage|" + GlobalObjectId.GetGlobalObjectIdSlow(settings.selectedLanguageLabel.GetComponent<UiTextStyle>()).targetObjectId + "|selectedLanguage" }));
            File.WriteAllLines(ProjectSPortugueseOnboarding.Output + "/picker-source.txt", settings.buttons.SelectMany(b =>
                b.GetComponentsInParent<RectTransform>(true).Select(t => ProjectSKoreanTypographyValidation.PathOf(t)
                    + "; rect=" + t.rect + "; pos=" + t.anchoredPosition + "; scale=" + t.localScale
                    + "; components=" + string.Join(",", t.GetComponents<Component>().Select(c => c.GetType().Name)))));
            foreach (string code in new[] { "pt-PT", "pt-BR", "ko", "en", "ja" })
            {
                report.frames.Add(ProjectSKoreanTypographyValidation.Render(settings.gameObject, "Settings", code,
                    "portuguese", 1170, 2532, bind: copy => {
                        if (ProjectSLocalization.SelectedCode != code)
                            throw new InvalidOperationException("Capture selected locale mismatch: " + code + " / " + ProjectSLocalization.SelectedCode);
                        // Ordinary MonoBehaviour.Awake is not dispatched by an Edit Mode preview.
                        var view = copy.GetComponent<SettingUI>(); view.EnsureLanguageRows();
                        view.RefreshLanguage(LocalizationSettings.SelectedLocale);
                    }, imageDirectory: directory));
                foreach (string name in new[] { "Home_Basic", "Shop", "PauseSafeArea", "Play_Result", "Daily_Bonus_7Day",
                    "Popup_EnergyPurchase", "Popup_ShopBoxDropInfo", "ContentsPage", "BossRanking", "DataResetConfirmUI", "DataResetCompleteUI" })
                {
                    var source = all.FirstOrDefault(t => ProjectSKoreanTypographyValidation.PathOf(t) == "UIRoot/Canvas/" + name)
                        ?? all.FirstOrDefault(t => t.name == name);
                    if (source != null) report.frames.Add(ProjectSKoreanTypographyValidation.Render(source.gameObject, name,
                        code, "portuguese", 1170, 2532, imageDirectory: directory));
                }
                var skills = all.First(t => ProjectSKoreanTypographyValidation.PathOf(t) == "UIRoot/Canvas/AbilityPage/SkillInfoUI");
                foreach (var skill in AssetDatabase.FindAssets("t:SkillDefinitionSO").Select(g => AssetDatabase.LoadAssetAtPath<SkillDefinitionSO>(AssetDatabase.GUIDToAssetPath(g))))
                    report.frames.Add(ProjectSKoreanTypographyValidation.Render(skills.gameObject, "skill-actual-" + skill.SkillId,
                        code, "portuguese", 1170, 2532, imageDirectory: directory));
                foreach (var pair in new[] { ("Reward_Open", "reward-page"), ("Popup_Mailbox_List", "mailbox-empty"),
                    ("Hero_HomeAndRune", "rune-inventory"), ("Inventory_Fusion_Result", "rune-fusion-result") })
                {
                    var source = all.FirstOrDefault(t => t.name == pair.Item1);
                    if (source != null) report.frames.Add(ProjectSKoreanTypographyValidation.Render(source.gameObject, pair.Item2,
                        code, "portuguese", 1170, 2532, imageDirectory: directory));
                }
                report.frames.Add(ProjectSKoreanTypographyValidation.Render(AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Resources/UI/PlayerPublicProfilePopup.prefab"), "profile", code, "portuguese", 1170, 2532, imageDirectory: directory));
                var dungeon = all.Select(t => t.GetComponent<SelectLevel_DailyDungeon>()).First(t => t != null);
                report.frames.Add(ProjectSKoreanTypographyValidation.Render(dungeon.gameObject, "dungeon-entry", code,
                    "portuguese", 1170, 2532, imageDirectory: directory));
            }
            File.WriteAllText(ProjectSPortugueseOnboarding.Output + "/captures.json", JsonUtility.ToJson(report, true));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
