#if UNITY_INCLUDE_TESTS
using System.Collections;
using System.IO;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public static class ServerNoticeVisualFixture
{
    public static IEnumerator CaptureActualNoticePrefabWithLocalizedMessages()
    {
        var initialization = LocalizationSettings.InitializationOperation;
        yield return initialization;
        Assert.That(initialization.Status, Is.EqualTo(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded));
        var previous = LocalizationSettings.SelectedLocale;
        var canvasObject = new GameObject("NoticeVisualTest", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32766;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1170, 2532);
        scaler.matchWidthOrHeight = .5f;
        var background = new GameObject("PreviewBackground", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(canvasObject.transform, false);
        var backgroundRect = (RectTransform)background.transform;
        backgroundRect.anchorMin = Vector2.zero; backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = backgroundRect.offsetMax = Vector2.zero;
        background.GetComponent<Image>().color = new Color(.12f, .31f, .55f);
        var popup = ServerNoticePopup.Create(canvasObject.transform, "Notice", () => { }, out TMP_Text title, out TMP_Text body, out TMP_Text action);
        popup.SetActive(true);
        Directory.CreateDirectory("Docs/Reports/ServerNoticeScreens");
        try
        {
            foreach (string code in new[] { "ko", "en", "ja" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                yield return LocalizationSettings.SelectedLocaleAsync;
                Assert.That(LocalizationSettings.SelectedLocale.Identifier.Code, Is.EqualTo(code));
                var tableOperation = LocalizationSettings.StringDatabase.GetTableAsync(SystemUiCopy.Table, LocalizationSettings.SelectedLocale);
                yield return tableOperation;
                Assert.That(tableOperation.Status, Is.EqualTo(UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded));
                foreach (var entry in new[] {
                    ("offline", "system.notice.title", "system.notice.offline", "system.notice.ok"),
                    ("busy", "system.notice.title", "system.notice.busy", "system.notice.ok"),
                    ("pending", "system.notice.title", "system.notice.pending", "system.notice.ok"),
                    ("server", "system.notice.title", "system.notice.server", "system.notice.ok"),
                    ("auth", "system.notice.title", "system.notice.auth", "system.notice.ok"),
                    ("conflict", "system.notice.title", "system.notice.conflict", "system.notice.ok"),
                    ("maintenance", "system.service.maintenance.title", "system.service.maintenance.message", "system.action.reconnect"),
                    ("update", "system.service.update.title", "system.service.update.message", "system.action.update") })
                {
                    SystemUiLocalizedLabel.Bind(title, entry.Item2);
                    SystemUiLocalizedLabel.Bind(body, entry.Item3);
                    SystemUiLocalizedLabel.Bind(action, entry.Item4);
                    Canvas.ForceUpdateCanvases();
                    title.ForceMeshUpdate(); body.ForceMeshUpdate(); action.ForceMeshUpdate();
                    Assert.That(title.text, Is.EqualTo(tableOperation.Result.GetEntry(entry.Item2).LocalizedValue));
                    Assert.That(body.text, Is.EqualTo(tableOperation.Result.GetEntry(entry.Item3).LocalizedValue));
                    Assert.That(action.text, Is.EqualTo(tableOperation.Result.GetEntry(entry.Item4).LocalizedValue));
                    Assert.That(body.isTextOverflowing, Is.False, code + "/" + entry.Item1);
                    Assert.That(action.GetRenderedValues(false).x, Is.LessThanOrEqualTo(action.rectTransform.rect.width), code + "/" + entry.Item1 + " action width");
                    yield return new WaitForEndOfFrame();
                    var shot = ScreenCapture.CaptureScreenshotAsTexture();
                    Assert.That(shot, Is.Not.Null);
                    File.WriteAllBytes($"Docs/Reports/ServerNoticeScreens/{code}-{entry.Item1}.png", shot.EncodeToPNG());
                    Object.Destroy(shot);
                }
            }
        }
        finally { LocalizationSettings.SelectedLocale = previous; Object.Destroy(canvasObject); }
    }
}
#endif
