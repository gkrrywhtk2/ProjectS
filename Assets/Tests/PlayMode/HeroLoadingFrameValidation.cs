#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class HeroLoadingFrameValidation
{
    static void Set(object owner, string field, object value) => owner.GetType()
        .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, value);

    static IEnumerator SelectLocale(string code)
    {
        var locale = LocalizationSettings.AvailableLocales.GetLocale(code);
        if (LocalizationSettings.SelectedLocale == locale) yield break;
        bool notified = false;
        void Changed(Locale selected) { if (selected == locale) notified = true; }
        LocalizationSettings.SelectedLocaleChanged += Changed;
        try
        {
            LocalizationSettings.SelectedLocale = locale;
            float deadline = Time.realtimeSinceStartup + 10f;
            // Unity dispatches locale events only after that locale's asynchronous preload completes.
            while (!notified && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(notified, Is.True, "Locale callback: " + code);
        }
        finally { LocalizationSettings.SelectedLocaleChanged -= Changed; }
    }

    public static IEnumerator Run()
    {
        Assert.That(Application.isPlaying, Is.True);
        var previousLocale = LocalizationSettings.SelectedLocale;
        float previousScale = Time.timeScale;
        bool hadMemory = PlayerPrefs.HasKey(LoadingHeroMemory.PreferenceKey);
        string previousMemory = LoadingHeroMemory.LastHeroId;
        GameObject overlay = null, owner = null, clone = null;
        Scene extraScene = default;
        try
        {
            yield return LocalizationSettings.InitializationOperation;
            var heroes = AssetDatabase.FindAssets("t:HeroData", new[] { "Assets/Scripts/Hero/SO" })
                .Select(g => AssetDatabase.LoadAssetAtPath<HeroData>(AssetDatabase.GUIDToAssetPath(g)))
                .OrderBy(h => h.HeroId).ToArray();
            Assert.That(heroes.Length, Is.EqualTo(8));
            owner = new GameObject("Loading fixture hero owner");
            owner.SetActive(false);
            var manager = owner.AddComponent<HeroManager>();
            Set(manager, "heroDataSO", heroes);
            Set(manager, "applyOnAwake", false);
            owner.SetActive(true);

            overlay = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/HeroLoadingOverlay.prefab"));
            var view = overlay.GetComponentInChildren<HeroLoadingView>(true);
            view.BindHeroSource(manager);
            view.Show();
            Time.timeScale = 0f;
            yield return null;
            var graphic = view.HeroGraphic;
            var pattern = view.GetComponentInChildren<RawImage>();
            var label = view.GetComponentInChildren<TMP_Text>();
            Assert.That(view.DisplayedHero, Is.SameAs(manager.GetSelectedHeroData()));
            float beforeRun = graphic.AnimationState.GetCurrent(0).TrackTime;
            Vector2 beforePattern = pattern.uvRect.position;
            float until = Time.realtimeSinceStartup + .2f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Assert.That(graphic.AnimationState.GetCurrent(0).TrackTime, Is.GreaterThan(beforeRun), "Run must advance while paused.");
            Vector2 afterPattern = pattern.uvRect.position;
            float dx = Mathf.Repeat(beforePattern.x - afterPattern.x, 1f);
            float dy = Mathf.Repeat(beforePattern.y - afterPattern.y, 1f);
            Assert.That(dx, Is.GreaterThan(0));
            Assert.That(dy, Is.EqualTo(dx).Within(.0001f), "Visible pattern must move up/right at 45 degrees.");

            foreach (int i in Enumerable.Range(0, heroes.Length))
            {
                manager.SetSelectedHeroIndex(i, false);
                yield return null;
                yield return new WaitForEndOfFrame(); // Spine builds the newly selected mesh in LateUpdate.
                Assert.That(view.DisplayedHero, Is.SameAs(heroes[i]));
                Assert.That(graphic.AnimationState.GetCurrent(0).Animation.Name, Is.EqualTo("Run"));
                Assert.That(graphic.GetLastMesh().vertexCount, Is.GreaterThan(0), heroes[i].HeroId);
            }

            Directory.CreateDirectory("Logs/HeroLoading/Runtime");
            foreach (string code in new[] { "ko", "en", "ja", "pt-BR", "pt-PT", "ko", "en", "ko" })
            {
                yield return SelectLocale(code);
                yield return null;
                yield return new WaitForEndOfFrame();
                Assert.That(label.text, Is.EqualTo(ProjectSLocalization.GetForLocale(SystemUiCopy.Table, HeroLoadingView.LoadingKey, code)));
                Assert.That(label.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Label, code)));
                Assert.That(label.fontSharedMaterial, Is.SameAs(UiTypographyTheme.Current.GetMaterial(label.font, UiTextRole.Label, code)));
                label.ForceMeshUpdate();
                Assert.That(label.isTextOverflowing || label.isTextTruncated, Is.False);
                Assert.That(label.text.All(c => label.font.HasCharacter(c)), Is.True, code);
                Assert.That(label.textBounds.size.x, Is.LessThan(label.rectTransform.rect.width));
                ScreenCapture.CaptureScreenshot("Logs/HeroLoading/Runtime/loading-" + code + ".png");
                yield return null;
            }

            var skeleton = graphic.Skeleton;
            Transform[] authored = view.GetComponentsInChildren<Transform>(true);
            for (int repeat = 0; repeat < 12; ++repeat)
            {
                uint oldTicket = view.ShowFor();
                uint newTicket = view.ShowFor();
                Assert.That(view.HideIfCurrent(oldTicket), Is.False);
                Assert.That(view.IsVisible, Is.True);
                Assert.That(view.HideIfCurrent(newTicket), Is.True);
                float hiddenTrack = graphic.AnimationState.GetCurrent(0).TrackTime;
                Rect hiddenUv = pattern.uvRect;
                yield return null;
                Assert.That(graphic.AnimationState.GetCurrent(0).TrackTime, Is.EqualTo(hiddenTrack));
                Assert.That(pattern.uvRect, Is.EqualTo(hiddenUv));
                view.Show();
                yield return null;
                Assert.That(view.HideIfCurrent(newTicket), Is.False, "A recycled view invalidates its prior ticket.");
                Assert.That(graphic.Skeleton, Is.SameAs(skeleton), "Same-hero reopen reuses the initialized skeleton.");
            }
            CollectionAssert.AreEquivalent(authored, view.GetComponentsInChildren<Transform>(true));

            clone = Object.Instantiate(view.gameObject, overlay.transform, false);
            var clonedView = clone.GetComponent<HeroLoadingView>();
            clonedView.ShowHero(heroes[0]);
            yield return SelectLocale("ja");
            yield return null;
            yield return SelectLocale("ko");
            yield return null;
            Assert.That(clone.GetComponentInChildren<TMP_Text>().fontSharedMaterial, Is.SameAs(label.fontSharedMaterial));
            Assert.That(clonedView.DisplayedHero, Is.SameAs(heroes[0]));
            Object.Destroy(clone);
            clone = null;

            // Scene ownership and source lifetime are independent of the reusable view.
            Scene originalScene = overlay.scene;
            extraScene = SceneManager.CreateScene("HeroLoadingLifetimeFixture");
            SceneManager.MoveGameObjectToScene(overlay, extraScene);
            Object.Destroy(owner);
            owner = null;
            yield return null;
            yield return null;
            Assert.That(view.IsVisible, Is.True);
            var fallback = (HeroData)new SerializedObject(view).FindProperty("defaultHero").objectReferenceValue;
            Assert.That(view.DisplayedHero, Is.SameAs(fallback), "Destroyed owner must not retain an old selection.");

            owner = new GameObject("Replacement loading hero owner");
            owner.SetActive(false);
            manager = owner.AddComponent<HeroManager>();
            Set(manager, "heroDataSO", heroes);
            Set(manager, "applyOnAwake", false);
            manager.SetSelectedHeroIndex(1, false);
            owner.SetActive(true);
            view.Hide();
            view.Show(); // Auto-discovery runs once at the new show boundary.
            yield return null;
            Assert.That(view.DisplayedHero, Is.SameAs(heroes[1]));
            SceneManager.MoveGameObjectToScene(overlay, originalScene);
            yield return SceneManager.UnloadSceneAsync(extraScene);
            extraScene = default;

            var blocker = view.GetComponent<Image>();
            var group = view.GetComponent<CanvasGroup>();
            Assert.That(blocker.raycastTarget && group.blocksRaycasts, Is.True);
            view.Hide();
            Assert.That(blocker.isActiveAndEnabled, Is.False);
            File.WriteAllText("Logs/HeroLoading/runtime-validation.txt",
                "PASS: real PlayerLoop, timeScale 0 run/45-degree scroll, all 8 selected heroes, " +
                "5 actual locales and round trips, shared materials, 12 reuse cycles, stale completion tickets, " +
                "hidden updates stopped, clone, scene move, destroyed/replaced source, input blocker lifetime.\n");
        }
        finally
        {
            Time.timeScale = previousScale;
            LocalizationSettings.SelectedLocale = previousLocale;
            if (clone != null) Object.DestroyImmediate(clone);
            if (overlay != null) Object.DestroyImmediate(overlay);
            if (owner != null) Object.DestroyImmediate(owner);
            if (extraScene.IsValid() && extraScene.isLoaded) SceneManager.UnloadSceneAsync(extraScene);
            if (hadMemory) PlayerPrefs.SetString(LoadingHeroMemory.PreferenceKey, previousMemory);
            else PlayerPrefs.DeleteKey(LoadingHeroMemory.PreferenceKey);
        }
    }
}
#endif
