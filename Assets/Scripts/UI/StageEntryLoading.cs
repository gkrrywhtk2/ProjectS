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
    static int lastTipIndex = -1;
    StageEntryLoadingStyle style;
    CancellationTokenSource lifetime;
    CancellationToken lifetimeToken;
    RectTransform safeArea;
    Image blackout;
    Image silhouette;
    Image indicator;
    CanvasGroup loadingGroup;
    TMP_Text tipText;
    TMP_Text statusText;
    float coverScale;
    float tipElapsed;
    float loadingShownAt;
    int tipIndex;
    string locale;
    Rect lastSafeArea;
    Vector2Int lastScreenSize;
    bool closed;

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
        StageEntryLoadingStyle settings = Resources.Load<StageEntryLoadingStyle>(StageEntryLoadingStyle.ResourcePath);
        if (settings == null)
        {
            Debug.LogWarning("[StageEntryLoading] Missing loading style at Resources/" + StageEntryLoadingStyle.ResourcePath);
            return null;
        }

        if (current != null) current.Cancel();
        var root = new GameObject("StageEntryLoading", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        StageEntryLoading loading = root.AddComponent<StageEntryLoading>();
        current = loading;
        try
        {
            loading.style = settings;
            loading.lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            loading.lifetimeToken = loading.lifetime.Token;
            loading.BuildView();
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
        try
        {
            ThrowIfClosed(lifetimeToken);
            if (energySource != null && energySource.isActiveAndEnabled && energyCost > 0)
                await AnimateEnergySpendAsync(energySource, energyCost);
            await AnimateAsync(style.coverSeconds, RenderCover, lifetimeToken);
            silhouette.gameObject.SetActive(false);
            blackout.color = Color.black;
            loadingGroup.alpha = 1f;
            loadingShownAt = Time.realtimeSinceStartup;
        }
        catch
        {
            Cancel();
            throw;
        }
    }

    async Task AnimateEnergySpendAsync(TMP_Text source, int amount)
    {
        Canvas.ForceUpdateCanvases();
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
        var root = new GameObject("EnergySpend", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        root.transform.SetParent(transform, false);
        TMP_Text label = root.GetComponent<TMP_Text>();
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
        try
        {
            await AnimateAsync(style.energySpendSeconds, t =>
            {
                float rise = 1f - (1f - t) * (1f - t);
                label.rectTransform.anchoredPosition = origin + Vector2.up * (style.energySpendRise * rise);
                label.alpha = style.energySpendColor.a * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 1f, t)));
            }, lifetimeToken);
        }
        finally
        {
            if (root != null)
            {
                root.SetActive(false);
                Destroy(root);
            }
        }
    }

    public async Task CompleteAsync(CancellationToken cancellationToken = default)
    {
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
        finally { Cancel(); }
    }

    public void Cancel()
    {
        if (closed) return;
        closed = true;
        lifetime?.Cancel();
        if (current == this) current = null;
        if (this != null)
        {
            gameObject.SetActive(false); // Release the raycast blocker immediately.
            Destroy(gameObject);
        }
    }

    void OnDestroy()
    {
        closed = true;
        if (current == this) current = null;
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
            tipIndex = (tipIndex + 1) % style.tips.Length;
            lastTipIndex = tipIndex;
            RefreshText(locale);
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

    void BuildView()
    {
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
        HeroManager heroManager = FindFirstObjectByType<HeroManager>();
        Sprite hero = heroManager != null ? heroManager.GetSelectedHeroData()?.CardImage : null;
        if (hero == null) hero = style.fallbackHero;

        Image emblem = CreateImage("SelectedHero", safeArea, hero, Color.white);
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
        Canvas.ForceUpdateCanvases();
        Vector2 viewport = ((RectTransform)transform).rect.size;
        coverScale = Mathf.Max(40f, Mathf.Max(viewport.x, viewport.y) / Mathf.Max(1f, Mathf.Min(fitted.x, fitted.y)) * 12f);
        tipIndex = style.tips is { Length: > 0 } ? (lastTipIndex + 1) % style.tips.Length : 0;
        lastTipIndex = tipIndex;
        RefreshText(LocalizationSettings.SelectedLocale?.Identifier.Code ?? "ko");
        SetSilhouetteScale(0f);
    }

    void RefreshText(string selectedLocale)
    {
        locale = selectedLocale;
        tipText.text = style.tips is { Length: > 0 }
            ? style.tips[tipIndex]?.GetText(locale) ?? ""
            : (locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? "출전 전에 영웅과 룬을 확인해 보세요." : "Check your hero and runes before battle.");
        statusText.text = locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? "전투 준비 중…"
            : locale.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? "戦闘準備中…" : "Preparing battle…";
        foreach (UiTextStyle textStyle in GetComponentsInChildren<UiTextStyle>(true)) textStyle.Apply(locale);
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

    static void Place(RectTransform rect, Vector2 anchor, Vector2 size, Vector2 offset)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        rect.sizeDelta = size;
        rect.anchoredPosition = offset;
    }
}
