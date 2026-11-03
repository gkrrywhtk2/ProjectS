using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A non-interactive badge with one base size and a shared elastic animation.</summary>
[DisallowMultipleComponent]
public sealed class RewardRedDot : MonoBehaviour
{
    static readonly HashSet<RewardRedDot> views = new();
    static RewardNotificationSettings settings;
    static float bounceStarted;
    RectTransform rect;
    RectTransform visual;
    Canvas rootCanvas;
    Canvas sortingCanvas;
    Graphic[] graphics;
    ScrollRect[] scrollParents;
    readonly Vector3[] viewportCorners = new Vector3[4];
    CanvasGroup opacity;
    Func<bool> condition;
    Vector2 inset;
    Vector3 artworkScale;
    bool initialized, visible;

    public const float BounceDuration = 1.05f;
    public const float BounceInterval = 3.6f;

    public bool IsVisible => visible;
    public int Priority { get; private set; }
    public static bool ReduceMotion
    {
        get => Settings == null || Settings.reduceMotion;
        set { if (Settings != null) Settings.reduceMotion = value; }
    }
    static RewardNotificationSettings Settings => settings != null ? settings
        : settings = Resources.Load<RewardNotificationSettings>("RewardNotificationSettings");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { views.Clear(); settings = null; bounceStarted = -BounceDuration; }

    public static RewardRedDot Bind(Transform target, Func<bool> condition,
        int priority = 100, Vector2? inset = null)
    {
        if (target == null || !Application.isPlaying) return null;
        Transform existing = target.Find("RewardDot");
        RewardRedDot view = existing != null ? existing.GetComponent<RewardRedDot>() : null;
        if (view == null)
        {
            if (Settings == null || Settings.dotPrefab == null) return null;
            var go = new GameObject("RewardDot", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(target, false);
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            view = go.AddComponent<RewardRedDot>();
            view.Build(Settings.dotPrefab);
        }
        view.condition = condition;
        view.Priority = priority;
        view.inset = inset ?? RewardNotificationSettings.DotInset;
        view.UpdateGeometry();
        view.Refresh(false);
        return view;
    }

    void Build(GameObject prefab)
    {
        rect = (RectTransform)transform;
        rect.anchorMin = rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = RewardNotificationSettings.DotSize;
        rootCanvas = GetComponentInParent<Canvas>(true)?.rootCanvas;
        if (rootCanvas != null)
        {
            sortingCanvas = gameObject.AddComponent<Canvas>();
            sortingCanvas.overrideSorting = true;
            sortingCanvas.sortingLayerID = rootCanvas.sortingLayerID;
            sortingCanvas.sortingOrder = short.MaxValue;
        }
        scrollParents = GetComponentsInParent<ScrollRect>(true);
        GameObject artwork = Instantiate(prefab, transform, false);
        artwork.name = "Artwork";
        visual = artwork.GetComponent<RectTransform>();
        visual.anchorMin = visual.anchorMax = new Vector2(.5f, .5f);
        visual.anchoredPosition3D = Vector3.zero;
        // Scale the entire supplied prefab, including the border's authored offsets.
        artworkScale = Vector3.one * (RewardNotificationSettings.DotWidth / visual.rect.width);
        visual.localScale = artworkScale;
        visual.localRotation = Quaternion.identity;
        Transform icon = visual.Find("Icon");
        if (icon != null) icon.gameObject.SetActive(false);
        graphics = artwork.GetComponentsInChildren<Graphic>(true);
        foreach (Graphic graphic in graphics) graphic.raycastTarget = false;
        foreach (Animator animator in artwork.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
        opacity = artwork.GetComponent<CanvasGroup>();
        if (opacity == null) opacity = artwork.AddComponent<CanvasGroup>();
        opacity.blocksRaycasts = opacity.interactable = false;
        artwork.SetActive(false);
        UpdateGeometry();
    }

    public static Vector3 CompensateScale(Transform parent, Canvas canvas)
    {
        if (parent == null || canvas == null) return Vector3.one;
        float x = parent.TransformVector(Vector3.right).magnitude;
        float y = parent.TransformVector(Vector3.up).magnitude;
        float cx = canvas.transform.TransformVector(Vector3.right).magnitude;
        float cy = canvas.transform.TransformVector(Vector3.up).magnitude;
        return new Vector3(x > .00001f ? cx / x : 1f, y > .00001f ? cy / y : 1f, 1f);
    }

    public void UpdateGeometry()
    {
        if (rect == null) return;
        Vector3 scale = CompensateScale(transform.parent, rootCanvas);
        rect.localScale = scale;
        Vector2 offset = Settings != null ? Settings.positionOffset : Vector2.zero;
        // Recompute from the base inset so live edits never accumulate or scale with the button.
        Vector2 position = offset - inset;
        rect.anchoredPosition = new Vector2(position.x * scale.x, position.y * scale.y);
        UpdateRendering();
    }

    void UpdateRendering()
    {
        if (visual == null) return;
        // Background-page dots must not shine through a foreground popup.
        bool foreground = RewardNotificationService.Instance == null
            || RewardNotificationService.Instance.CanEmphasizeView(transform);
        bool show = visible && foreground;
        if (visual.gameObject.activeSelf != show) visual.gameObject.SetActive(show);
        if (sortingCanvas == null || rootCanvas == null) return;
        // Reassert the badge sorting contract after runtime Canvas state changes.
        // Keep it above sibling tab artwork without dirtying an unchanged Canvas.
        if (!sortingCanvas.overrideSorting) sortingCanvas.overrideSorting = true;
        if (sortingCanvas.sortingLayerID != rootCanvas.sortingLayerID)
            sortingCanvas.sortingLayerID = rootCanvas.sortingLayerID;
        if (sortingCanvas.sortingOrder != short.MaxValue)
            sortingCanvas.sortingOrder = short.MaxValue;

        // An override-sorting Canvas bypasses ancestor stencil masks. Retain the
        // intersection of scroll viewports so offscreen cards cannot float over UI.
        bool clipped = false;
        Rect clip = default;
        foreach (ScrollRect scroll in scrollParents)
        {
            if (scroll == null || !scroll.gameObject.activeInHierarchy) continue;
            RectTransform viewport = scroll.viewport != null ? scroll.viewport : scroll.transform as RectTransform;
            if (viewport == null) continue;
            viewport.GetWorldCorners(viewportCorners);
            Vector2 min = new(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new(float.NegativeInfinity, float.NegativeInfinity);
            foreach (Vector3 corner in viewportCorners)
            {
                Vector2 point = rootCanvas.transform.InverseTransformPoint(corner);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            if (clipped) { min = Vector2.Max(min, clip.min); max = Vector2.Min(max, clip.max); }
            clip = max.x > min.x && max.y > min.y
                ? Rect.MinMaxRect(min.x, min.y, max.x, max.y) : Rect.zero;
            clipped = true;
        }
        foreach (Graphic graphic in graphics)
        {
            if (clipped) graphic.canvasRenderer.EnableRectClipping(clip);
            else graphic.canvasRenderer.DisableRectClipping();
        }
    }

    public bool Refresh(bool allowEmphasis)
    {
        bool next = BackendSession.CanEnterGameplay && !PlayerAccountReset.IsBlocking
            && condition != null && condition();
        bool appeared = initialized && next && !visible;
        initialized = true;
        visible = next;
        UpdateRendering();
        if (!next || !allowEmphasis) StopEmphasis();
        return appeared && isActiveAndEnabled;
    }

    public void Emphasize()
    {
        // All visible badges use the same clock and scale, even under different
        // parent scales. New rewards cannot continually restart an active bounce.
        if (!ReduceMotion && CanEmphasize(this) && Time.unscaledTime - bounceStarted >= BounceDuration)
            bounceStarted = Time.unscaledTime;
    }

    public void StopEmphasis()
    {
        if (visual != null) visual.localScale = artworkScale;
        if (opacity != null) opacity.alpha = 1f;
    }

    public static void RefreshAll(bool allowEmphasis)
    {
        RewardRedDot candidate = null;
        foreach (RewardRedDot view in views)
        {
            if (view == null) continue;
            if (view.Refresh(allowEmphasis) && CanEmphasize(view) && (candidate == null || view.Priority < candidate.Priority))
                candidate = view;
        }
        // Restart the common beat when a reward appears, preserving synchronization.
        if (allowEmphasis && candidate != null)
            candidate.Emphasize();
    }

    static bool CanEmphasize(RewardRedDot view) => view.isActiveAndEnabled && view.visible
        && (RewardNotificationService.Instance == null || RewardNotificationService.Instance.CanEmphasizeView(view.transform));

    public static Vector3 EvaluateEmphasisScale(float elapsed)
    {
        if (elapsed < 0 || elapsed >= BounceDuration) return Vector3.one;
        const float inflateDuration = .22f;
        if (elapsed < inflateDuration)
        {
            float inflation = Mathf.SmoothStep(0, .32f, elapsed / inflateDuration);
            return new Vector3(1 + inflation, 1 + inflation, 1);
        }
        float t = (elapsed - inflateDuration) / (BounceDuration - inflateDuration);
        float envelope = Mathf.Exp(-2f * t) * .5f * (1f + Mathf.Cos(Mathf.PI * t));
        float wave = t * Mathf.PI * 4f;
        float rebound = .32f * envelope * Mathf.Cos(wave);
        float squash = .10f * envelope * Mathf.Sin(wave);
        return new Vector3(1 + rebound - squash, 1 + rebound + squash, 1);
    }

    void ApplyEmphasis(float elapsed)
    {
        if (visual == null) return;
        if (ReduceMotion || !CanEmphasize(this)) { StopEmphasis(); return; }
        visual.localScale = Vector3.Scale(artworkScale, EvaluateEmphasisScale(elapsed % BounceInterval));
    }

    void OnEnable() { views.Add(this); StopEmphasis(); if (condition != null) Refresh(false); }
    void OnDisable() { views.Remove(this); StopEmphasis(); }
    void OnDestroy() => views.Remove(this);
    void LateUpdate()
    {
        UpdateGeometry();
        ApplyEmphasis(Time.unscaledTime - bounceStarted);
    }
}
