#if UNITY_INCLUDE_TESTS
using System.IO;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.TestTools;

public sealed class DailyQuestLocalizationTests
{
    static DailyQuestCatalogSO Catalog => AssetDatabase.LoadAssetAtPath<DailyQuestCatalogSO>(
        "Assets/Scripts/DailyQuest/DailyQuestCatalog_Default.asset");
    static readonly string[] English = { "Defeat normal monsters", "Clear stages", "Time in game", "Defeat bosses", "Defeat elite monsters" };
    static readonly string[] Korean = { "일반 몬스터 처치", "스테이지 클리어", "앱 실행 시간", "보스 처치", "엘리트 몬스터 처치" };
    static readonly string[] Japanese = { "通常モンスターを倒す", "ステージをクリア", "プレイ時間", "ボスを倒す", "エリートモンスターを倒す" };

    [UnityTest]
    public IEnumerator RealQuestRowsUseTranslationsOnBindLanguageSwitchReopenAndClone()
    {
        foreach (string locale in new[] { "en", "ja", "ko" })
            foreach (int height in new[] { 2532, 2080 })
                yield return Capture(locale, height);
    }

    IEnumerator Capture(string locale, int height)
    {
        var previousLocale = LocalizationSettings.SelectedLocale;
        var sourceScene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var preview = EditorSceneManager.NewPreviewScene();
        RenderTexture target = null;
        Camera camera = null;
        DailyQuest_ListFrame[] lifecycleRows = null;
        var previousTarget = RenderTexture.active;
        try
        {
            var source = sourceScene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DailyQuest_Root>(true)).Single();
            var cameraObject = new GameObject("Daily quest localization camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, preview);
            camera = cameraObject.GetComponent<Camera>(); camera.scene = preview;
            camera.orthographic = true; camera.orthographicSize = height / 2f;
            camera.transform.position = new Vector3(0, 0, -100);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.06f, .07f, .12f);
            target = new RenderTexture(1170, height, 24); camera.targetTexture = target;
            var root = new GameObject("Quest localization canvas", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(root, preview);
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            ((RectTransform)root.transform).sizeDelta = new Vector2(1170, height);
            root.SetActive(false);
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
            var copy = Object.Instantiate(source.gameObject, root.transform, false);
            // Exercise real row owners without loading/saving the player's quest state or granting rewards.
            foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)
                    && !(behaviour is DailyQuest_ListFrame)) behaviour.enabled = false;
            var rect = (RectTransform)copy.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(1170, height); rect.anchoredPosition = Vector2.zero;
            var selected = new[] { "normal_kill_100", "boss_kill_1", "stage_clear_1", "normal_kill_300", "play_time_15_minutes" }
                .Select(Catalog.FindById).ToArray();
            var owner = copy.GetComponent<DailyQuest_Root>();
            var state = new DailyQuestStateData {
                selectedQuestIds = selected.Select(q => q.QuestId).ToArray(),
                questProgress = selected.Select((q, i) => new DailyQuestProgressData {
                    questId = q.QuestId, progress = i == 4 ? 900 : i == 0 || i == 3 ? 93 : 0, claimed = i == 4
                }).ToArray()
            };
            typeof(DailyQuest_Root).GetField("currentState", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, state);
            copy.SetActive(true); root.SetActive(true);
            typeof(DailyQuest_Root).GetMethod("RenderCurrentState", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, null);
            var rows = copy.GetComponentsInChildren<DailyQuest_ListFrame>(true);
            lifecycleRows = rows;
            Assert.That(rows.Length, Is.GreaterThanOrEqualTo(5));
            // Ordinary MonoBehaviour lifecycle callbacks do not run in Edit Mode.
            foreach (var row in rows) Lifecycle(row, "OnEnable");
            foreach (var row in rows.Take(5)) row.gameObject.SetActive(true);
            foreach (var quest in Catalog.Quests)
            {
                Assert.That(quest.LocalizedTitle.TableKey, Is.EqualTo("dailyquest"));
                Assert.That(quest.LocalizedTitle.Key, Is.Not.Empty);
                rows[0].Bind(quest, 0, false);
                CheckTitle(rows[0], quest, locale);
            }
            for (int i = 0; i < 5; i++) rows[i].Bind(selected[i], i == 4 ? 900 : i == 0 || i == 3 ? 93 : 0, i == 4);
            foreach (string code in new[] { locale, "ko", "ja", "en", locale })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                yield return LocalizationSettings.InitializationOperation;
                yield return null; // Locale change notifications arrive after table preload completes.
                ProjectSKoreanTypographyValidation.Localize(copy, code);
                for (int i = 0; i < 5; i++) CheckTitle(rows[i], selected[i], code);
            }
            Lifecycle(rows[0], "OnDisable");
            rows[0].gameObject.SetActive(false);
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale == "ko" ? "en" : "ko");
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
            yield return LocalizationSettings.InitializationOperation;
            yield return null;
            rows[0].gameObject.SetActive(true);
            Lifecycle(rows[0], "OnEnable");
            CheckTitle(rows[0], selected[0], locale);
            Assert.That(rows[0].slider_Text.text, Is.EqualTo("93 / 100"));
            Assert.That(rows[4].slider_Text.text, Is.EqualTo("15:00 / 15:00"));
            Assert.That(rows[4].dim.gameObject.activeSelf, Is.True);
            var clone = Object.Instantiate(rows[0], rows[0].transform.parent);
            Lifecycle(clone, "OnEnable");
            clone.Bind(selected[1], 0, false);
            CheckTitle(clone, selected[1], locale);
            Lifecycle(clone, "OnDisable");
            Object.DestroyImmediate(clone.gameObject);
            Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
            var image = new Texture2D(1170, height, TextureFormat.RGB24, false);
            try
            {
                image.ReadPixels(new Rect(0, 0, 1170, height), 0, 0); image.Apply();
                Directory.CreateDirectory("Logs/DailyQuestLocalization");
                File.WriteAllBytes($"Logs/DailyQuestLocalization/{locale}-{height}.png", image.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(image); }
        }
        finally
        {
            if (lifecycleRows != null)
                foreach (var row in lifecycleRows) if (row != null) Lifecycle(row, "OnDisable");
            if (camera != null) camera.targetTexture = null;
            RenderTexture.active = previousTarget;
            EditorSceneManager.ClosePreviewScene(preview); EditorSceneManager.ClosePreviewScene(sourceScene);
            LocalizationSettings.SelectedLocale = previousLocale;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
        }
    }

    static void Lifecycle(DailyQuest_ListFrame row, string method)
        => typeof(DailyQuest_ListFrame).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(row, null);

    static void CheckTitle(DailyQuest_ListFrame row, DailyQuestDefinition quest, string locale)
    {
        string expected = (locale == "ko" ? Korean : locale == "ja" ? Japanese : English)[(int)quest.ObjectiveType];
        Assert.That(quest.Title, Is.EqualTo(expected));
        Assert.That(row.item_Title.text, Is.EqualTo(expected));
        Assert.That(row.claim_Go_Text.text, Is.EqualTo(RewardNotificationText.Get("go")));
        Canvas.ForceUpdateCanvases();
        var text = row.item_Title;
        text.ForceMeshUpdate(true, true);
        Assert.That(text.GetComponent<UiTextStyle>(), Is.Not.Null);
        Assert.That(text.isTextOverflowing || text.isTextTruncated, Is.False, expected);
        Assert.That(ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out var ink), Is.True, expected);
        Assert.That(ProjectSKoreanTypographyValidation.Outside(ink, text.rectTransform.rect), Is.False, locale + ": " + expected);
        foreach (var ch in text.textInfo.characterInfo.Take(text.textInfo.characterCount))
            if (!char.IsWhiteSpace(ch.character)) Assert.That(ch.textElement?.unicode, Is.EqualTo((uint)ch.character), expected);
    }

    [Test]
    public void UnlocalizedCustomQuestsKeepTheirAuthoredTitleAndValidity()
    {
        var quest = new DailyQuestDefinition();
        typeof(DailyQuestDefinition).GetField("title", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(quest, "Custom quest");
        Assert.That(quest.Title, Is.EqualTo("Custom quest"));
    }
}
#endif
