using Screen = UnityEngine.Device.Screen;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Plays committed growth receipts only. No reward or unlock mutation occurs here.</summary>
public sealed class PlayerProgressionPresentation : MonoBehaviour
{
    public const string ResourcePath = "UI/PlayerProgressionPresentation";
    static PlayerProgressionPresentation instance;
    static Task activeTask = Task.CompletedTask;
    public static bool IsPlaying => instance != null && instance.completion != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; activeTask = Task.CompletedTask; }

    public PlayerProgressionVisuals visuals;
    [SerializeField, Range(0f, 1f)] float levelUpVolume = 0.15f;
    AudioSource levelUpAudio;
    AudioClip levelUpChime;
    RectTransform safeArea, body, effectBadge, cardRoot;
    GameObject levelArtwork;
    TMP_Text title, subtitle, level, expText;
    Image expFill;
    Button continueButton, shortcutButton, skipButton;
    StageClearEffects effects;
    TaskCompletionSource<bool> completion;
    Coroutine playback;
    string selectedContent;
    bool inputReady;
    bool requirementOnly;
    bool contentVisible;
    PlayerProgressionReceipt current;
    UserProfileManager ownerProfile;
    string ownerUid;

    public static Task PlayAsync(PlayerProgressionReceipt receipt)
    {
        if (receipt == null || (receipt.AppliedExp <= 0 && !receipt.HasLevelUp && (receipt.NewContentIds == null || receipt.NewContentIds.Length == 0)))
            return Task.CompletedTask;
        return QueueAsync(receipt);
    }

    static async Task QueueAsync(PlayerProgressionReceipt receipt)
    {
        Task previous = activeTask;
        var reserved = new TaskCompletionSource<bool>();
        activeTask = reserved.Task;
        try
        {
            try { await previous; } catch (Exception) { /* An older presentation cannot poison this account's next receipt. */ }
            await GetOrCreate().Begin(receipt);
            reserved.TrySetResult(true);
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException) reserved.TrySetCanceled();
            else { reserved.TrySetException(exception); Debug.LogException(exception); }
            throw;
        }
    }

    public static void ShowRequirement(string contentId)
    {
        if (IsPlaying) return;
        PlayerProgressionPresentation view = GetOrCreate();
        view.EnsureVisuals();
        view.requirementOnly = true;
        view.current = null;
        view.contentVisible = true;
        view.inputReady = true;
        view.body.gameObject.SetActive(true);
        view.levelArtwork?.SetActive(false);
        view.effectBadge.gameObject.SetActive(false);
        view.title.text = PlayerContentGate.Name(contentId);
        view.subtitle.text = PlayerContentGate.Requirement(contentId);
        view.expText.text = PlayerContentGate.L("전투에서 플레이어 경험치를 모아 새로운 콘텐츠를 만나세요.",
            "Earn Player EXP in battle to unlock new content.", "バトルでプレイヤー経験値を集めて新しいコンテンツを解放しましょう。");
        view.expFill.transform.parent.gameObject.SetActive(false);
        view.ShowCards(new[] { contentId }, false);
        view.SetContinueLabel(PlayerContentGate.L("확인", "OK", "確認"));
        view.continueButton.gameObject.SetActive(true);
        view.shortcutButton.gameObject.SetActive(false);
        view.skipButton.gameObject.SetActive(false);
        view.gameObject.SetActive(true);
        view.ApplySafeArea();
    }

    static PlayerProgressionPresentation GetOrCreate()
    {
        if (instance != null) return instance;
        instance = FindFirstObjectByType<PlayerProgressionPresentation>(FindObjectsInactive.Include);
        if (instance != null) return instance;
        GameObject prefab = Resources.Load<GameObject>(ResourcePath);
        GameObject obj = prefab != null ? Instantiate(prefab) : new GameObject("PlayerProgressionPresentation", typeof(RectTransform));
        instance = obj.GetComponent<PlayerProgressionPresentation>();
        if (instance == null) instance = obj.AddComponent<PlayerProgressionPresentation>();
        instance.EnsureVisuals();
        return instance;
    }

    void Awake() { instance = this; }
    void OnEnable() { BackendSession.StateChanged += BackendStateChanged; }
    void OnDisable()
    {
        BackendSession.StateChanged -= BackendStateChanged;
        if (ownerProfile != null) ownerProfile.ProfileChanged -= OwnerProfileChanged;
        effects?.Stop();
        TaskCompletionSource<bool> interrupted = completion;
        completion = null;
        interrupted?.TrySetCanceled();
    }
    void OnDestroy()
    {
        if (instance == this) instance = null;
        if (levelUpChime != null) Destroy(levelUpChime);
    }
    void BackendStateChanged(BackendSessionState state)
    {
        if (completion != null && state != BackendSessionState.Ready && state != BackendSessionState.Bypassed)
            gameObject.SetActive(false);
    }
    void OwnerProfileChanged(UserProfileData data)
    {
        if (completion != null && !string.Equals(ownerUid, data?.uid, StringComparison.Ordinal))
            gameObject.SetActive(false);
    }
    void Update() { if (body != null && body.gameObject.activeSelf) ApplySafeArea(); }

    Task Begin(PlayerProgressionReceipt receipt)
    {
        EnsureVisuals();
        current = receipt;
        requirementOnly = false;
        contentVisible = false;
        inputReady = false;
        selectedContent = null;
        completion = new TaskCompletionSource<bool>();
        gameObject.SetActive(true);
        if (ownerProfile != null) ownerProfile.ProfileChanged -= OwnerProfileChanged;
        ownerProfile = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        if (ownerProfile != null)
        {
            ownerUid = ownerProfile.CurrentProfile?.uid;
            ownerProfile.ProfileChanged += OwnerProfileChanged;
        }
        body.gameObject.SetActive(true);
        cardRoot.gameObject.SetActive(false);
        levelArtwork?.SetActive(false);
        effectBadge.gameObject.SetActive(false);
        expFill.transform.parent.gameObject.SetActive(true);
        shortcutButton.gameObject.SetActive(false);
        continueButton.gameObject.SetActive(false);
        skipButton.gameObject.SetActive(true);
        title.text = PlayerContentGate.L("플레이어 경험치", "PLAYER EXP", "プレイヤー経験値");
        subtitle.text = receipt.AfterLevel >= PlayerLevelRules.MaxLevel
            ? PlayerContentGate.L("최대 레벨 도달", "MAX LEVEL", "最大レベル到達")
            : $"Lv. {receipt.BeforeLevel} → Lv. {receipt.AfterLevel}";
        string expLabel = PlayerContentGate.L("경험치", "EXP", "経験値");
        expText.text = $"+{receipt.AppliedExp:N0} {expLabel}";
        level.text = receipt.BeforeLevel.ToString();
        if (playback != null) StopCoroutine(playback);
        playback = StartCoroutine(PlayRoutine(receipt));
        return completion.Task;
    }

    IEnumerator PlayRoutine(PlayerProgressionReceipt receipt)
    {
        float from = Progress(receipt.BeforeLevel, receipt.BeforeExp);
        float to = Progress(receipt.AfterLevel, receipt.AfterExp);
        // At most three fills, even when an imported or large receipt crosses many levels.
        int fills = Mathf.Clamp(receipt.AfterLevel - receipt.BeforeLevel, 0, 3);
        float elapsed = 0f;
        while (elapsed < 0.85f)
        {
            float t = Mathf.SmoothStep(0, 1, elapsed / 0.85f);
            float traversed = Mathf.Lerp(from, fills + to, t);
            expFill.fillAmount = receipt.AfterLevel >= PlayerLevelRules.MaxLevel && t >= 0.99f ? 1 : traversed % 1f;
            elapsed += Time.unscaledDeltaTime;
            inputReady = elapsed >= 0.6f;
            yield return null;
        }
        expFill.fillAmount = to;
        level.text = receipt.AfterLevel.ToString();
        string expLabel = PlayerContentGate.L("경험치", "EXP", "経験値");
        expText.text = receipt.AfterLevel >= PlayerLevelRules.MaxLevel
            ? $"+{receipt.AppliedExp:N0} {expLabel} · MAX"
            : $"+{receipt.AppliedExp:N0} {expLabel} · {receipt.AfterExp:N0}/{PlayerLevelRules.GetRequiredExp(receipt.AfterLevel):N0}";
        if (receipt.HasLevelUp)
        {
            title.text = PlayerContentGate.L("레벨 업!", "LEVEL UP!", "レベルアップ！");
            subtitle.text = $"{PlayerContentGate.L("플레이어", "PLAYER", "プレイヤー")} Lv. {receipt.BeforeLevel} → Lv. {receipt.AfterLevel}";
            levelArtwork?.SetActive(true);
            effectBadge.gameObject.SetActive(true);
            level.text = receipt.AfterLevel.ToString();
            effects?.Play(effectBadge);
            PlayLevelUpChime();
            Transform canvasEffects = safeArea.Find("StageClearEffects");
            if (canvasEffects != null) canvasEffects.SetSiblingIndex(Mathf.Max(0, effectBadge.GetSiblingIndex() - 1));
            elapsed = 0;
            while (elapsed < 1.2f)
            {
                float t = Mathf.Clamp01(elapsed / 0.45f);
                effectBadge.localScale = Vector3.one * Mathf.Lerp(0.65f, 1f, 1 - Mathf.Pow(1 - t, 3));
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }
        if (OrderedContentIds(receipt.NewContentIds).Length > 0)
        {
            ShowUnlocks();
            yield break;
        }
        Complete(false);
    }

    static float Progress(int playerLevel, int exp) => playerLevel >= PlayerLevelRules.MaxLevel ? 1f
        : Mathf.Clamp01((float)exp / Mathf.Max(1, PlayerLevelRules.GetRequiredExp(playerLevel)));

    public static string[] OrderedContentIds(IEnumerable<string> ids) => (ids ?? Array.Empty<string>())
        .Where(id => id == PlayerContentAccess.DailyGold || id == PlayerContentAccess.DailyGem || id == PlayerContentAccess.SeasonBoss)
        .Distinct().OrderBy(PlayerContentAccess.GetRequiredLevel)
        .ThenBy(id => id == PlayerContentAccess.DailyGold ? 0 : 1).ToArray();

    void ShowUnlocks()
    {
        contentVisible = true;
        inputReady = false;
        levelArtwork?.SetActive(false);
        effectBadge.gameObject.SetActive(false);
        effects?.Stop();
        title.text = PlayerContentGate.L("새 콘텐츠 잠금 해제", "NEW CONTENT UNLOCKED", "新コンテンツ解放");
        subtitle.text = PlayerContentGate.L("새로운 도전을 만나보세요", "Your next challenge awaits", "新しいチャレンジが待っています");
        ShowCards(OrderedContentIds(current.NewContentIds), true);
        continueButton.gameObject.SetActive(true);
        shortcutButton.gameObject.SetActive(true);
        SetContinueLabel(PlayerContentGate.L("나중에", "LATER", "あとで"));
        playback = StartCoroutine(RevealCards());
    }

    void ShowCards(string[] ids, bool selectable)
    {
        foreach (Transform child in cardRoot) Destroy(child.gameObject);
        cardRoot.gameObject.SetActive(true);
        selectedContent = ids.Length > 0 ? ids[0] : null;
        for (int index = 0; index < ids.Length; index++)
        {
            string id = ids[index];
            GameObject card = new("Content_" + id, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(CanvasGroup));
            card.transform.SetParent(cardRoot, false);
            RectTransform rect = (RectTransform)card.transform;
            rect.anchorMin = new Vector2(0, 1); rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1); rect.sizeDelta = new Vector2(0, 225);
            rect.anchoredPosition = new Vector2(0, -index * 245);
            Image background = card.GetComponent<Image>();
            background.color = new Color(0.09f, 0.2f, 0.4f, 0.98f);
            Image artwork = Image(card.transform, "Artwork", Artwork(id), Color.white);
            artwork.preserveAspect = true;
            SetRect(artwork.rectTransform, 0, 0.5f, 115, 0, 180, 190);
            TMP_Text cardTitle = PlayerContentGate.Text(card.transform, "Name", PlayerContentGate.Name(id), 35, TextAlignmentOptions.MidlineLeft, UiTextRole.SectionTitle);
            SetRect(cardTitle.rectTransform, 0, 1, 235, -18, 600, 52); cardTitle.rectTransform.pivot = new Vector2(0, 1);
            TMP_Text description = PlayerContentGate.Text(card.transform, "Description", Description(id), 28, TextAlignmentOptions.TopLeft);
            SetRect(description.rectTransform, 0, 1, 235, -78, 600, 78); description.rectTransform.pivot = new Vector2(0, 1);
            TMP_Text cost = PlayerContentGate.Text(card.transform, "Cost", selectable ? Cost(id) : PlayerContentGate.Requirement(id), 25, TextAlignmentOptions.MidlineLeft);
            cost.color = new Color(0.65f, 0.86f, 1f);
            SetRect(cost.rectTransform, 0, 1, 235, -170, 600, 42); cost.rectTransform.pivot = new Vector2(0, 1);
            card.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (!inputReady || !selectable) return;
                selectedContent = id;
                RefreshSelection();
            });
        }
        RefreshSelection();
    }

    IEnumerator RevealCards()
    {
        float elapsed = 0;
        while (elapsed < 0.6f + cardRoot.childCount * 0.12f)
        {
            for (int index = 0; index < cardRoot.childCount; index++)
            {
                CanvasGroup group = cardRoot.GetChild(index).GetComponent<CanvasGroup>();
                group.alpha = Mathf.Clamp01((elapsed - index * 0.12f) / 0.24f);
            }
            inputReady = elapsed >= 0.6f;
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        RevealAll();
    }

    void RevealAll()
    {
        foreach (Transform card in cardRoot) card.GetComponent<CanvasGroup>().alpha = 1;
        inputReady = true;
    }

    void RefreshSelection()
    {
        foreach (Transform card in cardRoot)
            card.GetComponent<Image>().color = card.name == "Content_" + selectedContent
                ? new Color(0.1f, 0.35f, 0.67f) : new Color(0.09f, 0.2f, 0.4f);
        TMP_Text label = shortcutButton.GetComponentInChildren<TMP_Text>();
        if (label != null) label.text = PlayerContentGate.L("바로가기", "OPEN", "開く") + " · " + PlayerContentGate.Name(selectedContent);
    }

    void Continue() { if (inputReady) Complete(false); }
    void Skip()
    {
        if (!inputReady) return;
        if (playback != null) StopCoroutine(playback);
        if (!contentVisible && current != null && OrderedContentIds(current.NewContentIds).Length > 0) ShowUnlocks();
        else if (contentVisible) { RevealAll(); Complete(false); }
        else Complete(false);
    }

    void Complete(bool openContent)
    {
        if (playback != null) { StopCoroutine(playback); playback = null; }
        TaskCompletionSource<bool> done = completion;
        completion = null;
        string target = selectedContent;
        body.gameObject.SetActive(false);
        effects?.Stop();
        gameObject.SetActive(false);
        done?.TrySetResult(true);
        if (openContent && !requirementOnly && target != null) PlayerContentGate.OpenContent(target);
    }

    void EnsureVisuals()
    {
        if (body != null) return;
        visuals ??= Resources.Load<PlayerProgressionVisuals>(PlayerProgressionVisuals.ResourcePath);
        Canvas canvas = GetComponent<Canvas>();
        if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        CanvasScaler scaler = GetComponent<CanvasScaler>();
        if (scaler == null) scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 2340); scaler.matchWidthOrHeight = 0.5f;
        if (GetComponent<GraphicRaycaster>() == null) gameObject.AddComponent<GraphicRaycaster>();
        body = Rect(transform, "GrowthModal"); PlayerContentGate.Stretch(body);
        Image shade = Image(body, "Backdrop", null, new Color(0.015f, 0.035f, 0.095f, 0.98f));
        PlayerContentGate.Stretch(shade.rectTransform); shade.raycastTarget = true;
        safeArea = Rect(body, "SafeArea"); PlayerContentGate.Stretch(safeArea);
        if (visuals != null && visuals.levelUpPrefab != null)
        {
            levelArtwork = Instantiate(visuals.levelUpPrefab, safeArea);
            levelArtwork.name = "DownloadedLevelUpArtwork";
            PlayerContentGate.Stretch((RectTransform)levelArtwork.transform);
            foreach (Graphic graphic in levelArtwork.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            // Retain the downloaded background, rays, stars and shield; data and controls belong to this presenter.
            foreach (TMP_Text text in levelArtwork.GetComponentsInChildren<TMP_Text>(true)) text.gameObject.SetActive(false);
            foreach (string name in new[] { "ItemFrame01_Divided", "Title_Line01", "Text_TapToContinue", "Title_Ribbon01", "Text_Info", "LevelMark" })
                levelArtwork.transform.Find(name)?.gameObject.SetActive(false);
        }
        title = PlayerContentGate.Text(safeArea, "Title", "", 60, TextAlignmentOptions.Center, UiTextRole.Title);
        SetRect(title.rectTransform, 0.5f, 0.83f, 0, 0, 940, 120);
        subtitle = PlayerContentGate.Text(safeArea, "Subtitle", "", 35, TextAlignmentOptions.Center);
        SetRect(subtitle.rectTransform, 0.5f, 0.76f, 0, 0, 920, 100);
        effectBadge = Rect(safeArea, "LevelBadge");
        SetRect(effectBadge, 0.5f, 0.56f, 0, 0, 360, 360);
        Sprite shield = null;
        if (visuals != null && visuals.levelUpPrefab != null) shield = visuals.levelUpPrefab.transform.Find("LevelMark")?.GetComponent<Image>()?.sprite;
        Image badge = Image(effectBadge, "Shield", shield, new Color(0.3f, 0.7f, 1f));
        badge.preserveAspect = true; PlayerContentGate.Stretch(badge.rectTransform);
        level = PlayerContentGate.Text(effectBadge, "PlayerLevel", "1", 150, TextAlignmentOptions.Center, UiTextRole.Numeric);
        UiTextStyle.SetKoreanRole(level, UiTextRole.Display);
        PlayerContentGate.Stretch(level.rectTransform, 25, 25, 25, 25);
        effects = gameObject.AddComponent<StageClearEffects>();
        ConfigureEffects();
        Image track = Image(safeArea, "ExpTrack", null, new Color(0.08f, 0.17f, 0.3f));
        SetRect(track.rectTransform, 0.5f, 0.3f, 0, 0, 860, 28);
        expFill = Image(track.transform, "Fill", null, new Color(0.28f, 0.85f, 1f));
        PlayerContentGate.Stretch(expFill.rectTransform, 3, 3, 3, 3);
        expFill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f);
        expFill.type = UnityEngine.UI.Image.Type.Filled; expFill.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
        expText = PlayerContentGate.Text(safeArea, "ExpValue", "", 31, TextAlignmentOptions.Center, UiTextRole.Label);
        SetRect(expText.rectTransform, 0.5f, 0.25f, 0, 0, 920, 120);
        cardRoot = Rect(safeArea, "ContentCards"); SetRect(cardRoot, 0.5f, 0.7f, 0, 0, 900, 735); cardRoot.pivot = new Vector2(0.5f, 1);
        continueButton = Button(safeArea, "Continue", 0.12f, new Color(0.12f, 0.3f, 0.55f), Continue);
        shortcutButton = Button(safeArea, "OpenContent", 0.19f, new Color(0.12f, 0.54f, 0.82f), () => { if (inputReady) Complete(true); });
        skipButton = Button(safeArea, "Skip", 0.045f, new Color(0, 0, 0, 0), Skip);
        skipButton.GetComponentInChildren<TMP_Text>().text = PlayerContentGate.L("연출 건너뛰기", "SKIP ANIMATION", "演出をスキップ");
        ApplySafeArea();
    }

    void ConfigureEffects()
    {
        if (visuals == null) return;
        effects.Configure(visuals.rays, visuals.glow, visuals.star, visuals.confetti, 1.6f);
    }

    void PlayLevelUpChime()
    {
        if (levelUpVolume <= 0 || AudioListener.pause || AudioListener.volume <= 0) return;
        if (levelUpAudio == null)
        {
            levelUpAudio = gameObject.AddComponent<AudioSource>();
            levelUpAudio.playOnAwake = false;
            levelUpAudio.spatialBlend = 0;
        }
        if (levelUpChime == null)
        {
            const int sampleRate = 22050;
            float[] samples = new float[sampleRate / 2];
            float[] notes = { 659.25f, 830.61f, 987.77f };
            for (int index = 0; index < samples.Length; index++)
            {
                float time = (float)index / sampleRate;
                int note = Mathf.Min(2, (int)(time / 0.13f));
                float age = time - note * 0.13f;
                float envelope = Mathf.Clamp01(age / 0.006f) * Mathf.Exp(-age * 18f);
                samples[index] = Mathf.Sin(2 * Mathf.PI * notes[note] * age) * envelope * 0.55f;
            }
            levelUpChime = AudioClip.Create("PlayerLevelUpChime", samples.Length, 1, sampleRate, false);
            levelUpChime.SetData(samples, 0);
        }
        levelUpAudio.PlayOneShot(levelUpChime, levelUpVolume);
    }

    void ApplySafeArea()
    {
        if (safeArea == null || Screen.width <= 0 || Screen.height <= 0) return;
        Rect safe = Screen.safeArea;
        safeArea.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
        safeArea.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
        safeArea.offsetMin = safeArea.offsetMax = Vector2.zero;
    }

    void SetContinueLabel(string value) => continueButton.GetComponentInChildren<TMP_Text>().text = value;
    Sprite Artwork(string id) => visuals == null ? null : id == PlayerContentAccess.DailyGold ? visuals.goldDungeon
        : id == PlayerContentAccess.DailyGem ? visuals.gemDungeon : visuals.boss;
    static string Description(string id) => id == PlayerContentAccess.DailyGold
        ? PlayerContentGate.L("골드를 모아 영웅과 스킬을 강화하세요", "Collect gold to upgrade heroes and skills", "ゴールドを集めてヒーローとスキルを強化")
        : id == PlayerContentAccess.DailyGem ? PlayerContentGate.L("젬을 모아 더 많은 성장 기회를 만드세요", "Collect gems for more ways to grow", "ジェムを集めて成長のチャンスを増やそう")
        : PlayerContentGate.L("180초 동안 도전하고 최고 점수를 기록하세요", "Challenge the boss for 180 seconds and set your best score", "180秒間挑戦してベストスコアを目指そう");
    static string Cost(string id) => id == PlayerContentAccess.SeasonBoss
        ? PlayerContentGate.L("입장 비용 없음 · 시즌 이용 상태 확인", "Free entry · Check season availability", "入場無料 · シーズン状況を確認")
        : PlayerContentGate.L("입장 비용 · 던전 키 1개", "Entry · 1 dungeon key", "入場 · ダンジョンキー 1個");

    static RectTransform Rect(Transform parent, string name)
    {
        GameObject obj = new(name, typeof(RectTransform)); obj.transform.SetParent(parent, false); return (RectTransform)obj.transform;
    }
    static Image Image(Transform parent, string name, Sprite sprite, Color color)
    {
        GameObject obj = new(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)); obj.transform.SetParent(parent, false);
        Image image = obj.GetComponent<Image>(); image.sprite = sprite; image.color = color; image.raycastTarget = false; return image;
    }
    static void SetRect(RectTransform rect, float ax, float ay, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(ax, ay); rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(width, height);
    }
    static Button Button(Transform parent, string name, float y, Color color, UnityEngine.Events.UnityAction action)
    {
        Image image = Image(parent, name, null, color); image.raycastTarget = true;
        SetRect(image.rectTransform, 0.5f, y, 0, 0, 860, 110);
        Button button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image; button.onClick.AddListener(action);
        TMP_Text label = PlayerContentGate.Text(image.transform, "Label", "", 33, TextAlignmentOptions.Center, UiTextRole.Action); PlayerContentGate.Stretch(label.rectTransform, 15, 15, 10, 10);
        return button;
    }
}
