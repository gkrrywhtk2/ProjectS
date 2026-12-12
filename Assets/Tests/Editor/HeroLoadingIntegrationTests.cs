#if UNITY_INCLUDE_TESTS
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public sealed class HeroLoadingIntegrationTests
{
    [Test]
    public void StageSilhouetteReusesTheOriginalArtworkAndMotion()
    {
        var overlay = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.OverlayPath));
        var legacy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSStageEntryLoadingInstaller.PrefabPath));
        try
        {
            var transition = overlay.GetComponent<HeroLoadingTransition>();
            var shadow = (StageEntrySilhouetteView)Reference(transition, "stageEntrySilhouette");
            Assert.That(shadow, Is.Not.Null);
            Assert.That(shadow.gameObject.activeSelf, Is.False);
            Assert.That(shadow.transform.GetSiblingIndex(), Is.LessThan(transition.View.transform.GetSiblingIndex()));
            var old = legacy.GetComponent<StageEntryLoading>();
            var original = (UnityEngine.UI.Image)Reference(old, "silhouette");
            var current = (UnityEngine.UI.Image)Reference(shadow, "silhouette");
            var style = (StageEntryLoadingStyle)Reference(old, "style");
            Assert.That(current.sprite, Is.SameAs(original.sprite));
            Assert.That(current.rectTransform.sizeDelta, Is.EqualTo(original.rectTransform.sizeDelta));
            Assert.That(shadow.CoverSeconds, Is.EqualTo(style.coverSeconds));
            Assert.That(shadow.RevealSeconds, Is.EqualTo(style.revealSeconds * .8f).Within(.001f));
            shadow.Prepare();
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(StageEntryLoading).GetField("coverScale", hidden).SetValue(old,
                typeof(StageEntrySilhouetteView).GetField("coverScale", hidden).GetValue(shadow));
            foreach (float phase in new[] { 0f, .2f, .5f, .82f, 1f })
            foreach (bool cover in new[] { true, false })
            {
                typeof(StageEntryLoading).GetMethod(cover ? "RenderCover" : "RenderReveal", hidden).Invoke(old, new object[] { phase });
                if (cover) shadow.RenderCover(phase); else shadow.RenderReveal(phase);
                Assert.That(current.rectTransform.localScale, Is.EqualTo(original.rectTransform.localScale));
                Assert.That(((UnityEngine.UI.Image)Reference(shadow, "blackout")).color,
                    Is.EqualTo(((UnityEngine.UI.Image)Reference(old, "blackout")).color));
            }
        }
        finally { Object.DestroyImmediate(overlay); Object.DestroyImmediate(legacy); }
    }

    [Test]
    public void SharedPrefabAuthorsFadeDurationsAndInputBlocking()
    {
        var overlay = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.OverlayPath)
            .GetComponent<HeroLoadingTransition>();
        var data = new SerializedObject(overlay);
        Assert.That(data.FindProperty("fadeInSeconds").floatValue, Is.EqualTo(.2f));
        Assert.That(data.FindProperty("fadeOutSeconds").floatValue, Is.EqualTo(.25f));
        Assert.That(overlay.GetComponent<CanvasGroup>().ignoreParentGroups, Is.True,
            "The nested Canvas must render independently when its title parent is concealed.");
        var group = overlay.View.GetComponent<CanvasGroup>();
        Assert.That(group, Is.Not.Null);
        Assert.That(group.blocksRaycasts, Is.True);
        Assert.That(overlay.View.GetComponent<UnityEngine.UI.Image>().raycastTarget, Is.True);
        Assert.That(overlay.View.GetComponent<CanvasRenderer>().cullTransparentMesh, Is.False);
    }

    [Test]
    public void MainEntryAndEveryResultExitShareTheAuthoredTransition()
    {
        var scene = EditorSceneManager.OpenPreviewScene(ProjectSHeroLoadingIntegration.MainPath);
        try
        {
            var roots = scene.GetRootGameObjects();
            var transition = roots.SelectMany(r => r.GetComponentsInChildren<HeroLoadingTransition>(true)).Single();
            var start = roots.SelectMany(r => r.GetComponentsInChildren<GameStartSetupManager>(true)).Single();
            var exit = roots.SelectMany(r => r.GetComponentsInChildren<GameOverUIController>(true)).Single();
            Assert.That(Reference(start, "loadingTransition"), Is.SameAs(transition));
            Assert.That(Reference(exit, "loadingTransition"), Is.SameAs(transition));
            foreach (var pause in roots.SelectMany(r => r.GetComponentsInChildren<PauseController>(true)))
                Assert.That(Reference(pause, "lobbyReturn"), Is.SameAs(exit));
            Assert.That(Reference(transition.View, "heroSource"), Is.Not.Null);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void StartupCoverTravelsWithThePersistentTitleAndDrawsAboveIt()
    {
        var scene = EditorSceneManager.OpenPreviewScene(ProjectSHeroLoadingIntegration.StartupPath);
        try
        {
            var title = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BackendStartupLoadingView>(true)).Single();
            var transition = (HeroLoadingTransition)Reference(title, "heroLoading");
            Assert.That(transition, Is.Not.Null);
            var root = title.GetComponentInParent<Canvas>().rootCanvas;
            Assert.That(transition.transform.IsChildOf(root.transform), Is.True);
            Assert.That(transition.GetComponent<Canvas>().overrideSorting, Is.True);
            Assert.That(transition.GetComponent<Canvas>().sortingOrder, Is.GreaterThan(32765));
            Assert.That(transition.View.gameObject.activeSelf, Is.False, "Awake opens the cover before the first frame.");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void StartupSceneBindsTitleControlsBeforeAwake()
    {
        var scene = EditorSceneManager.OpenPreviewScene(ProjectSHeroLoadingIntegration.StartupPath);
        try
        {
            var gate = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BackendStartupGate>(true)).Single();
            var title = (BackendStartupLoadingView)Reference(gate, "loadingView");
            Assert.That(title.GetComponentInParent<Canvas>().rootCanvas.GetComponent<CanvasGroup>(), Is.Not.Null);
            var safe = (RectTransform)Reference(title, "safeArea");
            Assert.That(safe.parent, Is.SameAs(title.transform));
            foreach (string field in new[] { "loadingIcon", "progressSlider", "percentageText", "versionText", "statusText", "tapPrompt" })
                Assert.That(((Component)Reference(title, field)).transform.IsChildOf(safe), Is.True, field);
            foreach (string field in new[] { "statusText", "errorTitle", "errorBody", "actionText" })
                Assert.That(((Component)Reference(title, field)).GetComponent<SystemUiLocalizedLabel>(), Is.Not.Null, field);
            var prompt = (TMPro.TMP_Text)Reference(title, "tapPrompt");
            Assert.That(prompt.GetComponent<UiTextStyle>().Role, Is.EqualTo(UiTextRole.Action));
            Assert.That(prompt.gameObject.activeSelf, Is.False);

            var popup = (GameObject)Reference(title, "errorPanel");
            Assert.That(popup.transform.parent, Is.SameAs(safe));
            Assert.That(popup.activeSelf, Is.False);
            var action = (Button)Reference(title, "actionButton");
            Assert.That(action.transform.IsChildOf(popup.transform), Is.True);
            Assert.That(action.onClick.GetPersistentEventCount(), Is.Zero, "The shared popup's quit actions must be removed.");
            Assert.That(action.transform.parent.Find("Cancel").gameObject.activeSelf, Is.False);
            var tap = (Button)Reference(title, "tapButton");
            var settings = (Button)Reference(title, "settingsButton");
            Assert.That(tap.gameObject.activeSelf, Is.False);
            Assert.That(settings.transform.parent, Is.SameAs(tap.transform));
            Assert.That(settings.transform.Find("Icon").GetComponent<Image>().sprite, Is.Not.Null);
            foreach (var button in new[] { tap, settings, action })
                Assert.That(button.GetComponent<UiSoundEmitter>(), Is.Not.Null);
            var guard = (StartupInputGuard)Reference(title, "inputGuard");
            Assert.That(guard.gameObject.activeSelf, Is.False);
            Assert.That(Reference(guard, "inputSurface"), Is.SameAs(guard.GetComponentInChildren<Image>(true)));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void StartupSceneBindsAnInactiveLocalizedTermsDialog()
    {
        var scene = EditorSceneManager.OpenPreviewScene(ProjectSHeroLoadingIntegration.StartupPath);
        try
        {
            var gate = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BackendStartupGate>()).Single();
            var popup = (TermsAgreementPopup)Reference(gate, "termsAgreement");
            var title = (BackendStartupLoadingView)Reference(gate, "loadingView");
            Assert.That(popup.transform.parent, Is.SameAs(title.transform.parent));
            Assert.That(popup.gameObject.activeSelf, Is.False);
            Assert.That(popup.GetComponentsInChildren<Toggle>(true), Has.Length.EqualTo(3));
            foreach (var label in popup.GetComponentsInChildren<TMPro.TMP_Text>(true))
            {
                Assert.That(label.GetComponent<UiTextStyle>().Role, Is.Not.EqualTo(UiTextRole.Unassigned));
                Assert.That(label.GetComponent<SystemUiLocalizedLabel>().Key, Does.StartWith("system.agreement."));
                Assert.That(label.fontSharedMaterial, Is.Not.Null);
            }
            foreach (var language in ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released))
            foreach (string route in new[] { "terms", "privacy" })
            {
                const string site = "https://d2wx9yigc6yy84.cloudfront.net/";
                Assert.That(LegalDocumentLinks.LocalizedUrl(site + "ko/" + route + "/", route, language.Code),
                    Is.EqualTo(site + language.Code + "/" + route + "/"));
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void MissingOrUnknownRememberedHeroUsesTheNewPlayerHero()
    {
        bool had = PlayerPrefs.HasKey(LoadingHeroMemory.PreferenceKey);
        string previous = LoadingHeroMemory.LastHeroId;
        try
        {
            var view = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.ViewPath).GetComponent<HeroLoadingView>();
            PlayerPrefs.DeleteKey(LoadingHeroMemory.PreferenceKey);
            Assert.That(view.RememberedHero().HeroId, Is.EqualTo(NewPlayerBaselineV2.DefaultSelectedHeroId));
            PlayerPrefs.SetString(LoadingHeroMemory.PreferenceKey, "removed-hero");
            Assert.That(view.RememberedHero().HeroId, Is.EqualTo(NewPlayerBaselineV2.DefaultSelectedHeroId));
            PlayerPrefs.SetString(LoadingHeroMemory.PreferenceKey, "hero_soni");
            Assert.That(view.RememberedHero().HeroId, Is.EqualTo("hero_soni"));
        }
        finally
        {
            if (had) PlayerPrefs.SetString(LoadingHeroMemory.PreferenceKey, previous);
            else PlayerPrefs.DeleteKey(LoadingHeroMemory.PreferenceKey);
        }
    }

    static Object Reference(Object target, string field) => new SerializedObject(target).FindProperty(field).objectReferenceValue;
}
#endif
