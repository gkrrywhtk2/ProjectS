using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DeviceScreen = UnityEngine.Device.Screen;

/// <summary>Keeps the existing video skip icon and its localized label inside the device safe area.</summary>
[DisallowMultipleComponent]
internal sealed class ShopBoxSkipSafeArea : MonoBehaviour
{
    const float EdgePaddingPixels = 16f;
    readonly Vector3[] corners = new Vector3[4];
    RectTransform videoRect;
    RectTransform buttonRect;
    TMP_Text label;
    Canvas canvas;
    Vector2 originalPosition;
    Rect lastSafeArea;
    Rect lastVideoRect;
    Rect lastLabelRect;
    string lastText;
    TMP_FontAsset lastFont;
    float lastFontSize;
    int lastWidth = -1, lastHeight = -1;
    bool configured;

    internal static void Ensure(RawImage video)
    {
        if (video == null || video.GetComponent<ShopBoxSkipSafeArea>() != null) return;
        // Select the control by its actual serialized action, not by a translated label or name.
        foreach (Button button in video.GetComponentsInChildren<Button>(true))
        {
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (button.onClick.GetPersistentMethodName(i) != nameof(ShopBoxManager.SkipBoxAnim)
                    || !(button.onClick.GetPersistentTarget(i) is ShopBoxManager)) continue;
                var text = button.GetComponentInChildren<TMP_Text>(true);
                if (text == null) return;
                var owner = video.gameObject.AddComponent<ShopBoxSkipSafeArea>();
                owner.videoRect = video.rectTransform;
                owner.buttonRect = button.transform as RectTransform;
                owner.label = text;
                owner.canvas = video.GetComponentInParent<Canvas>();
                owner.originalPosition = owner.buttonRect.anchoredPosition;
                owner.configured = true;
                owner.ApplyIfNeeded(true);
                return;
            }
        }
    }

    void OnEnable() => ApplyIfNeeded(true);
    void LateUpdate() => ApplyIfNeeded(false);

    void ApplyIfNeeded(bool force)
    {
        if (!configured || videoRect == null || buttonRect == null || label == null
            || DeviceScreen.width <= 0 || DeviceScreen.height <= 0) return;
        Rect safe = DeviceScreen.safeArea;
        if (safe.width <= 0f || safe.height <= 0f) return;
        Rect video = videoRect.rect;
        Rect textRect = label.rectTransform.rect;
        if (!force && safe == lastSafeArea && video == lastVideoRect && textRect == lastLabelRect
            && DeviceScreen.width == lastWidth && DeviceScreen.height == lastHeight
            && label.text == lastText && label.font == lastFont && Mathf.Approximately(label.fontSize, lastFontSize)) return;

        lastSafeArea = safe;
        lastVideoRect = video;
        lastLabelRect = textRect;
        lastWidth = DeviceScreen.width;
        lastHeight = DeviceScreen.height;
        lastText = label.text;
        lastFont = label.font;
        lastFontSize = label.fontSize;

        // Always measure from the authored position so repeated activation and language changes
        // cannot accumulate offsets. Preserve the existing font, icon and localization binding.
        buttonRect.anchoredPosition = originalPosition;
        Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera : null;
        buttonRect.GetWorldCorners(corners);
        float right = float.NegativeInfinity, top = float.NegativeInfinity;
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 p = RectTransformUtility.WorldToScreenPoint(eventCamera, corners[i]);
            right = Mathf.Max(right, p.x);
            top = Mathf.Max(top, p.y);
        }
        label.rectTransform.GetWorldCorners(corners);
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 p = RectTransformUtility.WorldToScreenPoint(eventCamera, corners[i]);
            right = Mathf.Max(right, p.x);
            top = Mathf.Max(top, p.y);
        }
        // TMP can render past its rectangle. Include the preferred text width rather than
        // assuming that the Korean, English and Japanese translations are equally short.
        float preferredRight = Mathf.Max(textRect.xMax, textRect.xMin + label.preferredWidth + 8f);
        Vector3 overflowCorner = label.rectTransform.TransformPoint(new Vector3(preferredRight, textRect.yMax, 0));
        Vector2 overflowScreen = RectTransformUtility.WorldToScreenPoint(eventCamera, overflowCorner);
        right = Mathf.Max(right, overflowScreen.x);
        top = Mathf.Max(top, overflowScreen.y);

        float dx = Mathf.Min(0f, safe.xMax - EdgePaddingPixels - right);
        float dy = Mathf.Min(0f, safe.yMax - EdgePaddingPixels - top);
        var parent = buttonRect.parent as RectTransform;
        if (parent == null || (Mathf.Approximately(dx, 0f) && Mathf.Approximately(dy, 0f))) return;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, Vector2.zero, eventCamera, out Vector2 start)
            && RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, new Vector2(dx, dy), eventCamera, out Vector2 end))
            buttonRect.anchoredPosition = originalPosition + (end - start);
    }
}
