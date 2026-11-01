#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;

public static class StageEntryFrameValidation
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Hidden).SetValue(owner, value);
    public static IEnumerator Run()
    {
        var locale = new KoreanTypographyLifecyclePlayModeTests(); locale.SetUp();
        var backend = typeof(BackendSession).GetField("state", BindingFlags.Static | BindingFlags.NonPublic);
        object previousBackend = backend.GetValue(null);
        float previousScale = Time.timeScale;
        GameObject host = null, viewRoot = null;
        try
        {
            backend.SetValue(null, BackendSessionState.Bypassed);
            host = new GameObject("Stage entry frame validation"); host.SetActive(false);
            var game = host.AddComponent<GameStateManager>();
            var service = host.AddComponent<RewardNotificationService>();
            Set(service, "gameState", game); Set(service, "installed", true); Set(service, "dirty", true);
            int refreshes = 0; service.Changed += () => refreshes++;
            host.SetActive(true);
            viewRoot = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/StageEntryLoading.prefab"));
            int viewId = viewRoot.GetInstanceID(); Transform[] authoredObjects = viewRoot.GetComponentsInChildren<Transform>(true);
            Directory.CreateDirectory("Docs/Performance/StageEntryStutterInvestigation/Captures");
            foreach (string code in new[] { "ko", "en", "ja" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                var view = StageEntryLoading.Create(); int before = refreshes;
                Assert.That(view.gameObject.GetInstanceID(), Is.EqualTo(viewId));
                var cover = view.CoverAsync();
                while (!cover.IsCompleted) { Assert.That(refreshes, Is.EqualTo(before)); yield return null; }
                cover.GetAwaiter().GetResult();
                TMP_Text tip = view.transform.Find("TipLoadingScreen/SafeArea/Tip").GetComponent<TMP_Text>();
                tip.ForceMeshUpdate();
                Assert.That(tip.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Body, code)));
                Assert.That(tip.isTextOverflowing, Is.False);
                Assert.That(tip.isTextTruncated, Is.False);
                yield return new WaitForEndOfFrame();
                string capture = "Docs/Performance/StageEntryStutterInvestigation/Captures/tip-" + code + ".png";
                ScreenCapture.CaptureScreenshot(capture);
                yield return null;
                Assert.That(refreshes, Is.EqualTo(before));
                var complete = view.CompleteAsync();
                while (!complete.IsCompleted) yield return null;
                complete.GetAwaiter().GetResult();
                yield return new WaitForEndOfFrame();
                Assert.That(StageEntryLoading.IsVisible, Is.False);
                Assert.That(refreshes, Is.GreaterThan(before));
                foreach (Transform authored in authoredObjects) Assert.That(authored != null, Is.True, "Authored view objects must survive reuse.");
                // TMP may create a submesh the first time an atlas/fallback material is rendered.
                // The screen owner must retain every authored object and create no additional UI hierarchy.
                foreach (Transform child in viewRoot.GetComponentsInChildren<Transform>(true))
                    if (!authoredObjects.Contains(child)) Assert.That(child.GetComponent<TMP_SubMeshUI>(), Is.Not.Null, child.name);
            }
            Set(game, "currentState", GameState.Playing); Set(service, "dirty", true);
            int duringCombat = refreshes;
            for (int frame = 0; frame < 120; frame++) yield return null;
            Assert.That(refreshes, Is.EqualTo(duringCombat), "Hidden lobby state must not be recalculated during combat frames.");
            Set(game, "currentState", GameState.Ready);
            yield return new WaitForEndOfFrame();
            Assert.That(refreshes, Is.EqualTo(duringCombat + 1));
            File.WriteAllText("Docs/Performance/StageEntryStutterInvestigation/frame-validation.txt", "PASS: ko/en/ja real-frame cover/reveal, stable authored hierarchy (TMP may initialize internal submeshes), zero lobby recalculations during 120 combat frames, one refresh on lobby return.");
        }
        finally
        {
            if (viewRoot != null) Object.DestroyImmediate(viewRoot);
            if (host != null) Object.DestroyImmediate(host);
            backend.SetValue(null, previousBackend); Time.timeScale = previousScale; locale.TearDown();
        }
    }
}
#endif
