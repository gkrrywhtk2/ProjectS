using System;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>Positions the native Apple control over a slot in the existing Unity UI.</summary>
internal sealed class AppleLoginButton : IDisposable
{
#if UNITY_IOS && !UNITY_EDITOR
    delegate void NativeTap(int owner);
    [DllImport("__Internal")] static extern void ProjectSApplePlaceButton(int owner, float x, float y,
        float width, float height, NativeTap callback);
    [DllImport("__Internal")] static extern void ProjectSAppleHideButton(int owner);
    static readonly NativeTap TapCallback = OnTap;
    static AppleLoginButton visible;
    static int nextId;
    readonly int id = ++nextId;
    readonly RectTransform slot;
    readonly Camera camera;
    readonly Rect region;
    readonly Action action;
    readonly Vector3[] corners = new Vector3[4];

    [AOT.MonoPInvokeCallback(typeof(NativeTap))]
    static void OnTap(int owner)
    {
        if (visible?.id == owner) visible.action();
    }
#endif

    internal AppleLoginButton(RectTransform slot, Rect region, Action action)
    {
#if UNITY_IOS && !UNITY_EDITOR
        this.slot = slot;
        this.region = region;
        this.action = action;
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
            ProjectSAppleHideButton(id);
            if (visible == this) visible = null;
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
        visible = this;
        ProjectSApplePlaceButton(id, x, y, width, height, TapCallback);
    }
#endif

    public void Dispose()
    {
#if UNITY_IOS && !UNITY_EDITOR
        Canvas.willRenderCanvases -= Place;
        ProjectSAppleHideButton(id);
        if (visible == this) visible = null;
#endif
    }
}
