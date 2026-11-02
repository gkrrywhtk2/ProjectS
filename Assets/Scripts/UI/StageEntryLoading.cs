using Screen = UnityEngine.Device.Screen;
using System;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Stage-only tip screen. Backend requests elsewhere keep their existing overlay.</summary>
[DisallowMultipleComponent]
public sealed class StageEntryLoading : MonoBehaviour
{
    static StageEntryLoading current;
    static StageEntryLoading sceneView;
    static readonly StageEntryRotation tipRotation = new();
    static readonly StageEntryRotation heroRotation = new();
    public static bool IsVisible => current != null && !current.closed && current.gameObject.activeInHierarchy;
    [SerializeField] StageEntryLoadingStyle style;
    CancellationTokenSource lifetime;
    CancellationToken lifetimeToken;
    [SerializeField] RectTransform safeArea;
    [SerializeField] Image blackout;
    [SerializeField] Image silhouette;
    [SerializeField] Image indicator;
    [SerializeField] Image selectedHero;
    [SerializeField] CanvasGroup loadingGroup;
    [SerializeField] TMP_Text tipText;
    [SerializeField] TMP_Text statusText;
    [SerializeField] TMP_Text energySpend;
    [SerializeField] UiTextStyle[] textStyles;
    float coverScale;
    float tipElapsed;
    float loadingShownAt;
    int tipIndex;
    string locale;
    Rect lastSafeArea;
    Vector2Int lastScreenSize;
    bool closed;
    int generation;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        current = null;
        sceneView = null;
        tipRotation.Reset();
        heroRotation.Reset();
    }

    public static async Task<StageEntryLoading> BeginAsync(CancellationToken cancellationToken = default)
    {
        StageEntryLoading loading = Create(cancellationToken);
        if (loading != null) await loading.CoverAsync();
        return loading;
    }

    // Block menu input while admission is checked, keeping the energy amount visible.
    public static StageEntryLoading Create(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Edit Mode preparation tests have no frame loop or display to animate.
        if (!Application.isPlaying) return null;
        if (sceneView == null)
            sceneView = FindFirstObjectByType<StageEntryLoading>(FindObjectsInactive.Include);
        if (sceneView == null || !sceneView.HasAuthoredView)
        {
            Debug.LogWarning("[StageEntryLoading] Place the authored StageEntryLoading prefab in this scene before entering a stage.");
            return null;
        }

        if (current != null) current.Cancel();
        StageEntryLoading loading = sceneView;
        current = loading;
        try
        {
            loading.lifetime?.Dispose();
            loading.lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            loading.lifetimeToken = loading.lifetime.Token;
            loading.generation++;
            loading.closed = false;
            loading.PrepareView();
            loading.gameObject.SetActive(true);
            ((RectTransform)loading.transform).ForceUpdateRectTransforms();
            loading.UpdateCoverScale();
            return loading;
        }
        catch
        {
            loading.Cancel();
            throw;
        }
    }

    public async Task CoverAsync(TMP_Text energySource = null, int energyCost = 0)
    {
        int version = generation;
        CancellationToken token = lifetimeToken;
        try
        {
            ThrowIfClosed(token);
            if (energySource != null && energySource.isActiveAndEnabled && energyCost > 0)
                await AnimateEnergySpendAsync(energySource, energyCost, token, version);
            await AnimateAsync(style.coverSeconds, RenderCover, token);
            silhouette.gameObject.SetActive(false);
            blackout.color = Color.black;
            loadingGroup.alpha = 1f;
            loadingShownAt = Time.realtimeSinceStartup;
        }
        catch
        {
            Cancel(version);
            throw;
        }
    }

    async Task AnimateEnergySpendAsync(TMP_Text source, int amount, CancellationToken token, int version)
    {
        source.ForceMeshUpdate();
        RectTransform sourceRect = source.rectTransform;
        Canvas sourceCanvas = source.canvas;
        Camera sourceCamera = sourceCanvas != null && sourceCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? sourceCanvas.worldCamera : null;
        Vector3 center = source.textInfo.characterCount > 0 ? source.textBounds.center : (Vector3)sourceRect.rect.center;
        RectTransform overlayRect = (RectTransform)transform;
        Vector2 ToOverlayPoint(Vector3 localPoint)
        {
            Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(sourceCamera, sourceRect.TransformPoint(localPoint));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRect, screenPoint, null, out Vector2 point);
            return point;
        }
        Vector2 origin = ToOverlayPoint(center);
        float fontSize = Vector2.Distance(origin, ToOverlayPoint(center + Vector3.up * source.fontSize));
        TMP_Text label = energySpend;
        label.font = source.font;
        label.fontSharedMaterial = source.fontSharedMaterial;
        label.fontSize = fontSize * 1.15f;
        label.fontStyle = source.fontStyle;
        label.fontWeight = source.fontWeight;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.raycastTarget = false;
        label.text = "-" + amount;
        label.color = style.energySpendColor;
        Place(label.rectTransform, Vector2.one * 0.5f, new Vector2(fontSize * 4f, fontSize * 2f), origin);
        var typography = UiTextStyle.SetRole(label, UiTextRole.Numeric);
        typography.InheritTypeface(source);
        typography.Apply();
        label.gameObject.SetActive(true);
        try
        {
            await AnimateAsync(style.energySpendSeconds, t =>
            {
                float rise = 1f - (1f - t) * (1f - t);
                label.rectTransform.anchoredPosition = origin + Vector2.up * (style.energySpendRise * rise);
                label.alpha = style.energySpendColor.a * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 1f, t)));
            }, token);
        }
        finally
        {
            if (version == generation && label != null) label.gameObject.SetActive(false);
        }
    }

    public async Task CompleteAsync(CancellationToken cancellationToken = default)
    {
        int version = generation;
        using var completion = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken, cancellationToken);
        try
        {
            await PlayLoading.WaitUntilHiddenAsync(completion.Token);
            ThrowIfClosed(completion.Token);
            // Count only the fully visible tip screen, independently of combat time.
            while (Time.realtimeSinceStartup - loadingShownAt < Mathf.Max(0f, style.minimumDisplaySeconds))
            {
                await Task.Yield();
                ThrowIfClosed(completion.Token);
            }
            float seconds = Mathf.Max(0f, style.revealSeconds);
            // The tips fade into the same black used by the silhouette.
            await AnimateAsync(seconds * 0.2f, t => loadingGroup.alpha = 1f - t, completion.Token);
            silhouette.gameObject.SetActive(true);
            await AnimateAsync(seconds * 0.8f, RenderReveal, completion.Token);
        }
        finally { Cancel(version); }
    }

    public void Cancel()
    {
        if (closed) return;
        closed = true;
        lifetime?.Cancel();
        if (current == this) current = null;
        if (this != null)
        {
            if (energySpend != null) energySpend.gameObject.SetActive(false);
            gameObject.SetActive(false); // Release the raycast blocker immediately.
        }
    }

    void Cancel(int version) { if (version == generation) Cancel(); }

    void OnDisable()
    {
        closed = true;
        lifetime?.Cancel();
        if (current == this) current = null;
    }

    void OnDestroy()
    {
        closed = true;
        if (current == this) current = null;
        if (sceneView == this) sceneView = null;
        lifetime?.Cancel();
        lifetime?.Dispose();
    }

    void Update()
    {
        if (style == null || closed) return;
        if (lifetimeToken.IsCancellationRequested) { Cancel(); return; }
        ApplySafeArea();
        if (indicator != null)
            indicator.rectTransform.Rotate(0f, 0f, -170f * Time.unscaledDeltaTime);
        string selectedLocale = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "ko";
        if (selectedLocale != locale) RefreshText(selectedLocale);
        tipElapsed += Time.unscaledDeltaTime;
        if (tipElapsed >= Mathf.Max(1f, style.tipIntervalSeconds) && style.tips is { Length: > 1 })
        {
            tipElapsed = 0f;
            AdvanceTip();
        }
    }

    async Task AnimateAsync(float seconds, Action<float> render, CancellationToken token)
    {
        ThrowIfClosed(token);
        float startedAt = Time.realtimeSinceStartup;
        render(0f);
        while (Time.realtimeSinceStartup - startedAt < Mathf.Max(0f, seconds))
        {
            await Task.Yield();
            ThrowIfClosed(token);
            render(Mathf.Clamp01((Time.realtimeSinceStartup - startedAt) / seconds));
        }
        render(1f);
    }

    void ThrowIfClosed(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (closed || this == null) throw new OperationCanceledException();
    }

    void RenderCover(float t)
    {
        SetSilhouetteScale(t);
        blackout.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.76f, 1f, t)));
    }

    void RenderReveal(float t)
    {
        SetSilhouetteScale(1f - t);
        blackout.color = new Color(0f, 0f, 0f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.22f)));
    }

    void SetSilhouetteScale(float progress)
    {
        float scale = progress <= 0f ? 0f : Mathf.Exp(Mathf.Lerp(Mathf.Log(0.05f), Mathf.Log(coverScale), progress));
        silhouette.rectTransform.localScale = Vector3.one * scale;
    }

    bool HasAuthoredView => style != null && safeArea != null && blackout != null && silhouette != null
        && indicator != null && selectedHero != null && loadingGroup != null && tipText != null
        && statusText != null && energySpend != null && textStyles != null;

    void PrepareView()
    {
        tipElapsed = 0f;
        lastSafeArea = default;
        lastScreenSize = default;
        ApplySafeArea();
        blackout.color = Color.clear;
        loadingGroup.alpha = 0f;
        silhouette.gameObject.SetActive(true);
        indicator.rectTransform.localRotation = Quaternion.identity;
        energySpend.gameObject.SetActive(false);
        AdvanceTip();
        SetSilhouetteScale(0f);
    }

    void AdvanceTip()
    {
        tipIndex = Mathf.Max(0, tipRotation.Next(style.tips?.Length ?? 0));
        int heroIndex = heroRotation.Next(style.tipHeroes?.Length ?? 0);
        Sprite artwork = heroIndex >= 0 ? style.tipHeroes[heroIndex] : null;
        selectedHero.sprite = artwork != null ? artwork : style.fallbackHero;
        RefreshText(LocalizationSettings.SelectedLocale?.Identifier.Code ?? "ko");
    }

    void UpdateCoverScale()
    {
        Vector2 viewport = ((RectTransform)transform).rect.size;
        Vector2 fitted = silhouette.rectTransform.sizeDelta;
        coverScale = Mathf.Max(40f, Mathf.Max(viewport.x, viewport.y) / Mathf.Max(1f, Mathf.Min(fitted.x, fitted.y)) * 12f);
    }

#if UNITY_EDITOR
    // Editor installation only: players exclusively activate the saved scene hierarchy.
    public void BuildAuthoredView(StageEntryLoadingStyle settings)
    {
        style = settings;
        Canvas canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32760;
        CanvasScaler scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1170f, 2532f);
        scaler.matchWidthOrHeight = 0.5f;

        blackout = CreateImage("InputBlocker", transform, null, Color.clear);
        Stretch(blackout.rectTransform);
        blackout.raycastTarget = true;

        var body = new GameObject("TipLoadingScreen", typeof(RectTransform), typeof(CanvasGroup));
        body.transform.SetParent(transform, false);
        Stretch((RectTransform)body.transform);
        loadingGroup = body.GetComponent<CanvasGroup>();
        loadingGroup.alpha = 0f;
        loadingGroup.blocksRaycasts = false;
        loadingGroup.interactable = false;
        Image background = CreateImage("Background", body.transform, style.background, style.backgroundTint);
        Stretch(background.rectTransform);

        safeArea = (RectTransform)new GameObject("SafeArea", typeof(RectTransform)).transform;
        safeArea.SetParent(body.transform, false);
        ApplySafeArea();
        Image emblem = CreateImage("SelectedHero", safeArea, style.fallbackHero, Color.white);
        selectedHero = emblem;
        Place(emblem.rectTransform, new Vector2(0.5f, 0.6f), new Vector2(300f, 320f), Vector2.zero);
        emblem.preserveAspect = true;
        TMP_Text heading = CreateText("TipHeading", "TIP", 30f, style.accentColor, UiTextRole.SectionTitle);
        Place(heading.rectTransform, new Vector2(0.5f, 0.45f), new Vector2(800f, 48f), Vector2.zero);
        heading.characterSpacing = 8f;
        tipText = CreateText("Tip", "", 42f, style.textColor);
        tipText.enableAutoSizing = true;
        tipText.fontSizeMin = 30f;
        tipText.fontSizeMax = 42f;
        UiTextStyle.SetRole(tipText, UiTextRole.Body);
        Place(tipText.rectTransform, new Vector2(0.5f, 0.39f), new Vector2(850f, 180f), Vector2.zero);
        indicator = CreateImage("LoadingIndicator", safeArea, style.loadingIndicator, style.accentColor);
        indicator.preserveAspect = true;
        Place(indicator.rectTransform, new Vector2(0.5f, 0.2f), new Vector2(56f, 56f), Vector2.zero);
        statusText = CreateText("LoadingLabel", "", 30f, new Color(0.64f, 0.67f, 0.75f, 1f));
        UiTextStyle.SetKoreanRole(statusText, UiTextRole.Label);
        Place(statusText.rectTransform, new Vector2(0.5f, 0.2f), new Vector2(700f, 60f), new Vector2(0f, -76f));

        Sprite transitionHero = style.silhouetteHero != null ? style.silhouetteHero : style.fallbackHero;
        silhouette = CreateImage("HeroSilhouette", transform, transitionHero, Color.black);
        Vector2 heroSize = transitionHero != null ? transitionHero.rect.size : Vector2.one;
        Vector2 fitted = heroSize * (340f / Mathf.Max(heroSize.x, heroSize.y));
        Place(silhouette.rectTransform, Vector2.one * 0.5f, fitted, Vector2.zero);
        silhouette.preserveAspect = true;
        var energyRoot = new GameObject("EnergySpend", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        energyRoot.transform.SetParent(transform, false);
        energySpend = energyRoot.GetComponent<TMP_Text>();
        energySpend.font = style.font;
        energySpend.fontSize = 42;
        energySpend.raycastTarget = false;
        UiTextStyle.SetRole(energySpend, UiTextRole.Numeric);
        energyRoot.SetActive(false);
        textStyles = GetComponentsInChildren<UiTextStyle>(true);
        UpdateCoverScale();
        SetSilhouetteScale(0f);
    }
#endif

    void RefreshText(string selectedLocale)
    {
        locale = selectedLocale;
        tipText.text = style.tips is { Length: > 0 }
            ? style.tips[tipIndex]?.GetText(locale) ?? ""
            : (locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? "출전 전에 영웅과 룬을 확인해 보세요." : "Check your hero and runes before battle.");
        statusText.text = locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? "전투 준비 중…"
            : locale.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? "戦闘準備中…" : "Preparing battle…";
        foreach (UiTextStyle textStyle in textStyles) if (textStyle != null && textStyle.gameObject != energySpend.gameObject) textStyle.Apply(locale);
    }

    void ApplySafeArea()
    {
        if (safeArea == null || Screen.width <= 0 || Screen.height <= 0) return;
        Rect safe = Screen.safeArea;
        Vector2Int screen = new(Screen.width, Screen.height);
        if (safe == lastSafeArea && screen == lastScreenSize) return;
        lastSafeArea = safe;
        lastScreenSize = screen;
        safeArea.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
        safeArea.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
        safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
    }

#if UNITY_EDITOR
    TMP_Text CreateText(string objectName, string text, float size, Color color, UiTextRole role = UiTextRole.Body)
    {
        var root = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        root.transform.SetParent(safeArea, false);
        TMP_Text label = root.GetComponent<TMP_Text>();
        label.font = style.font != null ? style.font : TMP_Settings.defaultFontAsset;
        label.fontSize = size;
        label.color = color;
        label.text = text;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.raycastTarget = false;
        label.richText = false;
        UiTextStyle.SetRole(label, role).SetAlignment(TextAlignmentOptions.Center);
        return label;
    }

    static Image CreateImage(string objectName, Transform parent, Sprite sprite, Color color)
    {
        var root = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(parent, false);
        Image result = root.GetComponent<Image>();
        result.sprite = sprite;
        result.color = color;
        result.raycastTarget = false;
        return result;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
#endif

    static void Place(RectTransform rect, Vector2 anchor, Vector2 size, Vector2 offset)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        rect.sizeDelta = size;
        rect.anchoredPosition = offset;
    }
}
