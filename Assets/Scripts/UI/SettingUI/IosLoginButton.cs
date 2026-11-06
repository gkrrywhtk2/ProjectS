using System;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>Positions the native provider control over a slot in the existing Unity UI.</summary>
internal sealed class IosLoginButton : IDisposable
{
#if UNITY_IOS && !UNITY_EDITOR
    delegate void NativeTap(int owner);
    [DllImport("__Internal")] static extern void ProjectSApplePlaceButton(int owner, float x, float y,
        float width, float height, NativeTap callback);
    [DllImport("__Internal")] static extern void ProjectSAppleHideButton(int owner);
    [DllImport("__Internal")] static extern void ProjectSGooglePlaceButton(int owner, float x, float y,
        float width, float height, NativeTap callback);
    [DllImport("__Internal")] static extern void ProjectSGoogleHideButton(int owner);
    static readonly NativeTap TapCallback = OnTap;
    static IosLoginButton visibleApple, visibleGoogle;
    static int nextId;
    readonly int id = ++nextId;
    readonly RectTransform slot;
    readonly Camera camera;
    readonly Rect region;
    readonly Action action;
    readonly bool google;
    readonly Vector3[] corners = new Vector3[4];

    [AOT.MonoPInvokeCallback(typeof(NativeTap))]
    static void OnTap(int owner)
    {
        if (visibleApple?.id == owner) visibleApple.action();
        if (visibleGoogle?.id == owner) visibleGoogle.action();
    }
#endif

    internal IosLoginButton(RectTransform slot, Rect region, Action action, bool google = false)
    {
#if UNITY_IOS && !UNITY_EDITOR
        this.slot = slot;
        this.region = region;
        this.action = action;
        this.google = google;
        var canvas = slot.GetComponentInParent<Canvas>().rootCanvas;
        camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Canvas.willRenderCanvases += Place;
        Place();
#endif
    }

#if UNITY_IOS && !UNITY_EDITOR
    void Place()
    {
        if (slot == null || !slot.gameObject.activeInHierarchy)
        {
            Hide();
            return;
        }
        slot.GetWorldCorners(corners);
        Vector2 low = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
        Vector2 high = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
        Vector2 size = high - low;
        float x = (low.x + size.x * region.xMin) / Screen.width;
        float y = 1f - (low.y + size.y * region.yMax) / Screen.height;
        float width = size.x * region.width / Screen.width;
        float height = size.y * region.height / Screen.height;
        if (width <= 0 || height <= 0) return;
        if (google)
        {
            visibleGoogle = this;
            ProjectSGooglePlaceButton(id, x, y, width, height, TapCallback);
        }
        else
        {
            visibleApple = this;
            ProjectSApplePlaceButton(id, x, y, width, height, TapCallback);
        }
    }

    void Hide()
    {
        if (google)
        {
            if (visibleGoogle != this) return;
            ProjectSGoogleHideButton(id);
            visibleGoogle = null;
        }
        else
        {
            if (visibleApple != this) return;
            ProjectSAppleHideButton(id);
            visibleApple = null;
        }
    }
#endif

    public void Dispose()
    {
#if UNITY_IOS && !UNITY_EDITOR
        Canvas.willRenderCanvases -= Place;
        Hide();
#endif
    }
}
