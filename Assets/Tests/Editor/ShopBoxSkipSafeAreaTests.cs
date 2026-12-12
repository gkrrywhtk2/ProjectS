#if UNITY_INCLUDE_TESTS
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.UI;

public sealed class ShopBoxSkipSafeAreaTests
{
    GameObject root;
    GameObject managerObject;
    RawImage video;
    Button skip;
    TMP_Text label;
    ShopBoxManager manager;
    System.Type layoutType;

    [SetUp]
    public void SetUp()
    {
        root = new GameObject("SkipSafeAreaTests", typeof(RectTransform), typeof(Canvas));
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        managerObject = new GameObject("ShopBoxManager", typeof(ShopBoxManager));
        manager = managerObject.GetComponent<ShopBoxManager>();
        var videoObject = new GameObject("Video", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        videoObject.transform.SetParent(root.transform, false);
        video = videoObject.GetComponent<RawImage>();
        video.rectTransform.anchorMin = Vector2.zero;
        video.rectTransform.anchorMax = Vector2.one;
        video.rectTransform.offsetMin = video.rectTransform.offsetMax = Vector2.zero;
        var buttonObject = new GameObject("Skip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(videoObject.transform, false);
        skip = buttonObject.GetComponent<Button>();
        var buttonRect = (RectTransform)skip.transform;
        buttonRect.anchorMin = buttonRect.anchorMax = Vector2.one;
        buttonRect.pivot = Vector2.one;
        buttonRect.sizeDelta = new Vector2(70, 70);
        buttonRect.anchoredPosition = new Vector2(-200, -100);
        UnityEventTools.AddPersistentListener(skip.onClick, manager.SkipBoxAnim);
        var textObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(buttonObject.transform, false);
        label = textObject.GetComponent<TMP_Text>();
        label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath("4f2e61aa058994b56ac549e269b63037"));
        label.fontSize = 55;
        label.text = "Skip";
        var textRect = label.rectTransform;
        textRect.anchorMin = textRect.anchorMax = new Vector2(1, .5f);
        textRect.pivot = new Vector2(1, .5f);
        textRect.anchoredPosition = new Vector2(284, 0);
        textRect.sizeDelta = new Vector2(271, 70);
        Canvas.ForceUpdateCanvases();
        layoutType = typeof(ShopBoxManager).Assembly.GetType("ShopBoxSkipSafeArea", true);
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(root);
        Object.DestroyImmediate(managerObject);
    }

    [TestCase("Skip")]
    [TestCase("건너뛰기")]
    [TestCase("スキップ")]
    public void SkipLabelMovesInsideSafeRightEdgeWithoutChangingItsActionOrAccumulating(string translatedLabel)
    {
        Assert.That(label.font, Is.Not.Null);
        label.text = translatedLabel;
        var safe = UnityEngine.Device.Screen.safeArea;
        Assert.That(safe.width, Is.GreaterThan(0));
        Vector2 authored = ((RectTransform)skip.transform).anchoredPosition;
        layoutType.GetMethod("Ensure", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { video });
        var component = video.GetComponent(layoutType);
        Assert.That(component, Is.Not.Null);
        var moved = ((RectTransform)skip.transform).anchoredPosition;
        Assert.That(moved.x, Is.LessThan(authored.x));
        var corners = new Vector3[4];
        label.rectTransform.GetWorldCorners(corners);
        Assert.That(RectTransformUtility.WorldToScreenPoint(null, corners[2]).x, Is.LessThanOrEqualTo(safe.xMax - 15f));
        float right = Mathf.Max(label.rectTransform.rect.xMax,
            label.rectTransform.rect.xMin + label.preferredWidth + 8f);
        Vector3 textRight = label.rectTransform.TransformPoint(new Vector3(right, label.rectTransform.rect.yMax));
        Assert.That(RectTransformUtility.WorldToScreenPoint(null, textRight).x, Is.LessThanOrEqualTo(safe.xMax - 15f));
        Assert.That(skip.GetComponent<Image>().raycastTarget, Is.True);
        Assert.That(label.raycastTarget, Is.True);
        Assert.That(skip.onClick.GetPersistentEventCount(), Is.EqualTo(1));
        Assert.That(skip.onClick.GetPersistentTarget(0), Is.SameAs(manager));
        Assert.That(skip.onClick.GetPersistentMethodName(0), Is.EqualTo(nameof(ShopBoxManager.SkipBoxAnim)));
        layoutType.GetMethod("ApplyIfNeeded", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(component, new object[] { true });
        Assert.That(((RectTransform)skip.transform).anchoredPosition.x, Is.EqualTo(moved.x).Within(.01f));
        layoutType.GetMethod("Ensure", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { video });
        Assert.That(video.GetComponents(layoutType).Length, Is.EqualTo(1));
    }
}
#endif
