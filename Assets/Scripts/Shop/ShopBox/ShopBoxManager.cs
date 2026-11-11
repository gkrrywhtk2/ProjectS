using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

public class ShopBoxManager : MonoBehaviour
{
    private const int MaxKeyOpenCount = 10;

    [Header("Box Data")]
    public ShopBoxData normalBoxData;
    public ShopBoxData epicBoxData;
    public Image normalBox_ButtonIcon;
    public TMP_Text normalBox_ButtonText;
    public Image epicBox_ButtonIcon;
    public TMP_Text epicBox_ButtonText;
    public Sprite icon_normalKey;
    public Sprite icon_epicKey;
    public Sprite icon_Dia;

    [Header("Animation")]
    public RawImage boxAnim;
    public VideoPlayer boxVideoPlayer;
    public RawImage epicBoxAnim;
    public VideoPlayer epicBoxVideoPlayer;
    public GameObject tapitnow;
    public GameObject epicTapitnow;
    public RewardPageColorSet rewardPage;
    [SerializeField, Min(0f)] private float rewardTransitionDuration = 0.22f;
    [SerializeField, Min(1f)] private float videoPrepareTimeout = 8f;

    [Header("Reward UI")]
    public Transform itemFrameRoot;
    public ItemFrameData itemFramePrefab;
    public ItemReward_Popup itemRewardPopup;
    public string itemFrameShowTrigger = "Play";
    public ItemReward_Popup popup;

    [Header("Services")]
    public CurrencyManager currencyManager;
    [SerializeField] private ResultRewardGrantService rewardGrantService;

    [Header("Rewarded ads")]
    [SerializeField] private RewardedAdButton normalBoxAdButton;
    [SerializeField] private RewardedAdButton epicBoxAdButton;

    private bool waitingForFirstFrame;
    private Coroutine rewardTransitionCoroutine;
    private RawImage currentBoxAnim;
    private VideoPlayer currentBoxVideoPlayer;
    private readonly List<RewardItemStack> pendingRewards = new();
    private readonly List<ItemFrameData> spawnedRewardFrames = new();
    private bool purchaseInProgress;
    private bool presentationInProgress;
    private bool revealingRewards;
    private bool videoFailed;
    private int presentationVersion;
    private float firstFrameDeadline;
    private CanvasGroup currentVideoGroup;
    UiAudioTicket rewardAudioTicket;
    bool rewardAudioPlayed;
    float appliedVideoAudioGain = -1f;
    bool appliedVideoAudioMuted;

    public bool CanPresentRewardedBox => isActiveAndEnabled && !purchaseInProgress && !presentationInProgress
        && rewardPage != null && !rewardPage.gameObject.activeSelf && itemFramePrefab != null && GetItemFrameRoot() != null;
    bool AdClaimInProgress => IsAdPending(normalBoxAdButton) || IsAdPending(epicBoxAdButton);
    static bool IsAdPending(RewardedAdButton ad) => ad != null && (ad.IsBusy || ad.HasPendingSave || ad.HasPendingReward);

    private void Awake()
    {
        CacheReferences();
        HideBoxAnim(boxAnim);
        HideBoxAnim(epicBoxAnim);
        ConfigureVideoPlayer(boxVideoPlayer);
        ConfigureVideoPlayer(epicBoxVideoPlayer);
        ConfigureVideoImage(boxAnim);
        ConfigureVideoImage(epicBoxAnim);
    }

    private void OnEnable()
    {
        CacheReferences();
        SubscribeCurrencyEvents();
        SubscribeVideoPlayer(boxVideoPlayer);
        SubscribeVideoPlayer(epicBoxVideoPlayer);
        if (rewardPage != null) rewardPage.VisibilityChanged += OnRewardVisibilityChanged;
        SyncVideoAudioSettings(true);
        RefreshShopBoxButtons();
    }

    private void Start()
    {
        RefreshShopBoxButtons();
    }

    private void OnDisable()
    {
        UnsubscribeCurrencyEvents();
        UnsubscribeVideoPlayer(boxVideoPlayer);
        UnsubscribeVideoPlayer(epicBoxVideoPlayer);
        if (rewardPage != null) rewardPage.VisibilityChanged -= OnRewardVisibilityChanged;

        ResetPresentation();
    }

    private void LateUpdate()
    {
        if (!presentationInProgress)
        {
            return;
        }

        SyncVideoAudioSettings();
        UpdateVideoCrop(currentBoxAnim);
        if (waitingForFirstFrame && !purchaseInProgress && Time.unscaledTime >= firstFrameDeadline)
        {
            Debug.LogWarning("[ShopBoxManager] Box video timed out. Showing the granted rewards.", this);
            FinishBoxAnimation(currentBoxVideoPlayer);
        }
    }

    public void NormalBoxPlayAnim()
    {
        OpenBox(normalBoxData, boxAnim, boxVideoPlayer, tapitnow);
    }

    public void EpicBoxPlayAnim()
    {
        OpenBox(epicBoxData, epicBoxAnim, epicBoxVideoPlayer, epicTapitnow);
    }

    public void OpenNormalBox()
    {
        NormalBoxPlayAnim();
    }

    public void OpenEpicBox()
    {
        EpicBoxPlayAnim();
    }

    public void OpenBox(ShopBoxData boxData)
    {
        if (boxData != null && boxData.Grade == ShopBoxGrade.Epic)
        {
            OpenBox(boxData, epicBoxAnim, epicBoxVideoPlayer, epicTapitnow);
        }
        else
        {
            OpenBox(boxData, boxAnim, boxVideoPlayer, tapitnow);
        }
    }

    public void SkipBoxAnim()
    {
        if (!presentationInProgress || purchaseInProgress || revealingRewards)
        {
            return;
        }

        FinishBoxAnimation(currentBoxVideoPlayer);
    }

    public void ShowStageRewardBoxRewards(IReadOnlyList<RewardItemStack> rewards, UiAudioTicket audioTicket = default)
    {
        ResetPresentation();
        rewardAudioTicket = audioTicket.IsAssigned ? audioTicket : UiAudioFeedback.Begin();
        pendingRewards.Clear();
        if (rewards != null)
        {
            for (int index = 0; index < rewards.Count; index++)
            {
                RewardItemStack reward = rewards[index];
                if (reward.IsValid)
                {
                    pendingRewards.Add(reward);
                }
            }
        }

        if (pendingRewards.Count <= 0)
        {
            Debug.LogWarning("[ShopBoxManager] Stage reward box has no valid rewards.", this);
            return;
        }

        ClearSpawnedRewardFrames();
        HideBoxAnim(boxAnim);
        HideBoxAnim(epicBoxAnim);

        if (rewardPage != null)
        {
            rewardPage.ApplyStageReward();
            rewardPage.gameObject.SetActive(true);
        }

        ShowPendingRewards();
    }

    // Rewards were already granted and saved by RewardedAdButton. This method only presents them.
    public bool ShowRewardedBoxRewards(ShopBoxData boxData, IReadOnlyList<RewardItemStack> rewards)
    {
        if (!CanPresentRewardedBox || boxData == null || rewards == null || rewards.Count == 0) return false;
        for (int index = 0; index < rewards.Count; index++)
            if (!rewards[index].IsValid) return false;
        pendingRewards.Clear();
        for (int index = 0; index < rewards.Count; index++)
            pendingRewards.Add(rewards[index]);
        ClearSpawnedRewardFrames();
        bool epic = boxData.Grade == ShopBoxGrade.Epic;
        PlayBoxAnimation(boxData.Grade, epic ? epicBoxAnim : boxAnim,
            epic ? epicBoxVideoPlayer : boxVideoPlayer, epic ? epicTapitnow : tapitnow);
        StartPreparedVideo();
        return true;
    }

    private async void OpenBox(
        ShopBoxData boxData,
        RawImage targetBoxAnim,
        VideoPlayer targetVideoPlayer,
        GameObject targetTapitnow)
    {
        if (purchaseInProgress || presentationInProgress || AdClaimInProgress || !isActiveAndEnabled)
        {
            return;
        }

        if (boxData == null)
        {
            Debug.LogWarning("[ShopBoxManager] ShopBoxData reference is missing.", this);
            return;
        }

        if (!TryBuildPaymentPlan(boxData, false, out ShopBoxPaymentPlan paymentPlan))
        {
            return;
        }

        if (!boxData.TryRollRewards(paymentPlan.OpenCount, false, out List<RewardItemStack> rewards))
        {
            Debug.LogWarning($"[ShopBoxManager] Failed to roll rewards for box: {boxData.BoxId}", this);
            return;
        }

        if (rewardGrantService == null)
        {
            Debug.LogWarning("[ShopBoxManager] ResultRewardGrantService reference is missing.", this);
            return;
        }

        if (!rewardGrantService.CanGrant(rewards))
        {
            Debug.LogWarning($"[ShopBoxManager] Rewards cannot be granted for box: {boxData.BoxId}", this);
            return;
        }

        if (!TryCommitPayment(paymentPlan))
        {
            return;
        }

        if (!rewardGrantService.TryGrant(rewards))
        {
            RefundPayment(paymentPlan);
            Debug.LogError($"[ShopBoxManager] Reward grant failed after payment. Payment was refunded. Box: {boxData.BoxId}", this);
            return;
        }

        pendingRewards.Clear();
        pendingRewards.AddRange(rewards);
        ClearSpawnedRewardFrames();
        RefreshShopBoxButtons();

        purchaseInProgress = true;
        // Keep the box cover visible while saving and preparing the video in parallel.
        PlayBoxAnimation(boxData.Grade, targetBoxAnim, targetVideoPlayer, targetTapitnow);
        int version = presentationVersion;
        try
        {
            using (PlayLoading.SuppressBackendRequestOverlay())
            {
                await PlayerDataCoordinator.RequestServerSnapshotSaveAsync(RemotePlayerSnapshotSaveTrigger.ItemPurchased);
            }
        }
        catch (Exception exception)
        {
            // Payment and rewards have already been committed locally. Never strand their UI.
            Debug.LogWarning($"[ShopBoxManager] Snapshot save failed: {exception.Message}", this);
        }
        finally
        {
            if (this != null)
            {
                purchaseInProgress = false;
                if (isActiveAndEnabled && version == presentationVersion)
                {
                    StartPreparedVideo();
                }
            }
        }
    }

    public void RefreshShopBoxButtons()
    {
        CacheReferences();
        RefreshBoxButton(
            normalBoxData,
            normalBox_ButtonIcon,
            normalBox_ButtonText,
            icon_normalKey);

        RefreshBoxButton(
            epicBoxData,
            epicBox_ButtonIcon,
            epicBox_ButtonText,
            icon_epicKey);
        RefreshAdButtons();
    }

    private void RefreshBoxButton(
        ShopBoxData boxData,
        Image buttonIcon,
        TMP_Text buttonText,
        Sprite keyIcon)
    {
        if (boxData == null)
        {
            return;
        }

        int keyCount = GetKeyCount(boxData.Grade);
        bool useKey = keyCount > 0;

        if (buttonIcon != null)
        {
            buttonIcon.sprite = useKey ? keyIcon : icon_Dia;
        }

        if (buttonText != null)
        {
            int displayValue = useKey
                ? Mathf.Min(keyCount, MaxKeyOpenCount)
                : boxData.GemPrice;
            buttonText.text = "x" + displayValue.ToString();
        }
    }

    private void PlayBoxAnimation(
        ShopBoxGrade grade,
        RawImage targetBoxAnim,
        VideoPlayer targetVideoPlayer,
        GameObject targetTapitnow)
    {
        presentationVersion++;
        rewardAudioTicket = UiAudioFeedback.Begin(); rewardAudioPlayed = false;
        presentationInProgress = true;
        revealingRewards = false;
        videoFailed = false;
        if (rewardPage != null)
        {
            rewardPage.Apply(grade);
            rewardPage.gameObject.SetActive(false);
        }

        currentBoxAnim = targetBoxAnim;
        currentBoxVideoPlayer = targetVideoPlayer;

        HideBoxAnim(boxAnim);
        HideBoxAnim(epicBoxAnim);
        SetTapitnowActive(tapitnow, targetTapitnow == tapitnow);
        SetTapitnowActive(epicTapitnow, targetTapitnow == epicTapitnow);
        SetTapInteractable(false);
        ConfigureVideoImage(targetBoxAnim);
        currentVideoGroup = targetBoxAnim != null ? targetBoxAnim.GetComponent<CanvasGroup>() : null;
        if (currentVideoGroup != null)
        {
            currentVideoGroup.alpha = 1f;
            currentVideoGroup.interactable = true;
            currentVideoGroup.blocksRaycasts = true;
        }

        waitingForFirstFrame = true;
        PrepareVideo(targetVideoPlayer, targetBoxAnim);
        RefreshAdButtons();
    }

    public void ShowTapItnow()
    {
        NormalBoxShowTapItnow();
    }

    public void NormalBoxShowTapItnow()
    {
        //구매 버튼을 눌러 구매 가능하다면
        if (purchaseInProgress || presentationInProgress || AdClaimInProgress || !CanShowTapItnow(normalBoxData))
        {
            return;
        }

        SetTapitnowActive(tapitnow, true);
        SetTapitnowActive(epicTapitnow, false);
        PrepareVideo(boxVideoPlayer, boxAnim);
    }

    public void EpicBoxShowTapItnow()
    {
        //구매 버튼을 눌러 구매 가능하다면
        if (purchaseInProgress || presentationInProgress || AdClaimInProgress || !CanShowTapItnow(epicBoxData))
        {
            return;
        }

        SetTapitnowActive(tapitnow, false);
        SetTapitnowActive(epicTapitnow, true);
        PrepareVideo(epicBoxVideoPlayer, epicBoxAnim);
    }

    private static void PrepareVideo(VideoPlayer player, RawImage target)
    {
        if (player == null || target == null || player.isPrepared)
        {
            return;
        }

        ConfigureVideoPlayer(player);
        if (player.targetTexture == null)
        {
            player.targetTexture = target.texture as RenderTexture;
        }

        player.Prepare();
    }

    private void StartPreparedVideo()
    {
        firstFrameDeadline = Time.unscaledTime + videoPrepareTimeout;
        if (videoFailed || currentBoxVideoPlayer == null || currentBoxAnim == null)
        {
            FinishBoxAnimation(currentBoxVideoPlayer);
            return;
        }

        currentBoxVideoPlayer.sendFrameReadyEvents = true;
        if (currentBoxVideoPlayer.isPrepared)
        {
            OnBoxVideoPrepared(currentBoxVideoPlayer);
        }
    }

    private void OnBoxVideoPrepared(VideoPlayer source)
    {
        if (!waitingForFirstFrame || purchaseInProgress || source != currentBoxVideoPlayer)
        {
            return;
        }

        source.sendFrameReadyEvents = true;
        SyncVideoAudioSettings(true);
        source.Play();
    }

    private void OnBoxVideoFrameReady(VideoPlayer source, long frameIdx)
    {
        if (!waitingForFirstFrame || purchaseInProgress || source != currentBoxVideoPlayer)
        {
            return;
        }

        waitingForFirstFrame = false;
        source.sendFrameReadyEvents = false;

        if (currentBoxAnim != null)
        {
            UpdateVideoCrop(currentBoxAnim);
            currentBoxAnim.gameObject.SetActive(true);
        }

        // Swap on the first decoded frame, never on an arbitrary number of UI frames.
        HideTapCovers();
    }

    private void OnBoxVideoFinished(VideoPlayer source)
    {
        if (source != currentBoxVideoPlayer)
        {
            return;
        }

        FinishBoxAnimation(source);
    }

    private void FinishBoxAnimation(VideoPlayer source)
    {
        if (!presentationInProgress || revealingRewards)
        {
            return;
        }

        waitingForFirstFrame = false;
        revealingRewards = true;

        if (source != null)
        {
            source.sendFrameReadyEvents = false;
            // Preserve the final texture while it fades into the reward page.
            source.Pause();
        }

        if (rewardPage != null)
        {
            rewardPage.gameObject.SetActive(true);
        }
        HideTapCovers();
        ShowPendingRewards();

        if (currentBoxAnim != null && currentBoxAnim.gameObject.activeInHierarchy &&
            currentVideoGroup != null && rewardTransitionDuration > 0f)
        {
            currentVideoGroup.interactable = false;
            rewardTransitionCoroutine = StartCoroutine(RevealRewards());
        }
        else
        {
            ResetPresentation();
        }
    }

    private IEnumerator RevealRewards()
    {
        float elapsed = 0f;
        while (elapsed < rewardTransitionDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            currentVideoGroup.alpha = 1f - Mathf.SmoothStep(0f, 1f, elapsed / rewardTransitionDuration);
            yield return null;
        }

        rewardTransitionCoroutine = null;
        ResetPresentation();
    }

    private void OnBoxVideoError(VideoPlayer source, string message)
    {
        if (!presentationInProgress || source != currentBoxVideoPlayer)
        {
            return;
        }

        videoFailed = true;
        Debug.LogWarning($"[ShopBoxManager] Box video failed: {message}", this);
        if (!purchaseInProgress)
        {
            FinishBoxAnimation(source);
        }
    }

    private static void HideBoxAnim(RawImage target)
    {
        if (target != null)
        {
            target.gameObject.SetActive(false);
        }
    }

    private static void ConfigureVideoPlayer(VideoPlayer target)
    {
        if (target == null)
        {
            return;
        }

        target.playOnAwake = false;
        target.audioOutputMode = VideoAudioOutputMode.Direct; // Normal/Epic retain their original synchronized video soundtrack.
        target.isLooping = false;
        target.waitForFirstFrame = true;
        target.sendFrameReadyEvents = false;
        target.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
        target.aspectRatio = VideoAspectRatio.FitOutside;
    }

    private void SyncVideoAudioSettings(bool force = false)
    {
        var audio = ProjectS.Audio.GameAudioService.Instance;
        float gain = audio != null && audio.Settings != null ? audio.Settings.SfxGain : 1f;
        bool muted = gain <= 0f || audio != null && (audio.IsSuspended || audio.Context == ProjectS.Audio.AudioContext.None
            || presentationInProgress && !rewardAudioTicket.IsCurrent);
        if (!force && gain == appliedVideoAudioGain && muted == appliedVideoAudioMuted) return;
        appliedVideoAudioGain = gain;
        appliedVideoAudioMuted = muted;
        ApplyVideoAudioSettings(boxVideoPlayer, gain, muted);
        ApplyVideoAudioSettings(epicBoxVideoPlayer, gain, muted);
    }

    private static void ApplyVideoAudioSettings(VideoPlayer player, float gain, bool muted)
    {
        if (player == null) return;
        for (ushort track = 0; track < player.controlledAudioTrackCount; track++)
        {
            player.SetDirectAudioVolume(track, gain);
            player.SetDirectAudioMute(track, muted);
        }
    }

    private static void ConfigureVideoImage(RawImage target)
    {
        if (target == null)
        {
            return;
        }

        // Crop the texture instead of enlarging the UI, keeping Skip inside the screen.
        AspectRatioFitter fitter = target.GetComponent<AspectRatioFitter>();
        if (fitter != null)
        {
            fitter.enabled = false;
        }

        RectTransform rect = target.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
        target.raycastTarget = true;
        if (target.GetComponent<CanvasGroup>() == null)
        {
            target.gameObject.AddComponent<CanvasGroup>();
        }

        UpdateVideoCrop(target);
    }

    private static void UpdateVideoCrop(RawImage target)
    {
        if (target == null || target.texture == null)
        {
            return;
        }

        Rect rect = target.rectTransform.rect;
        if (rect.width <= 0f || rect.height <= 0f)
        {
            return;
        }

        float textureAspect = (float)target.texture.width / target.texture.height;
        float screenAspect = rect.width / rect.height;
        float width = Mathf.Min(1f, screenAspect / textureAspect);
        float height = Mathf.Min(1f, textureAspect / screenAspect);
        target.uvRect = new Rect((1f - width) * 0.5f, (1f - height) * 0.5f, width, height);
    }

    private void SubscribeVideoPlayer(VideoPlayer target)
    {
        if (target == null)
        {
            return;
        }

        target.prepareCompleted += OnBoxVideoPrepared;
        target.frameReady += OnBoxVideoFrameReady;
        target.loopPointReached += OnBoxVideoFinished;
        target.errorReceived += OnBoxVideoError;
    }

    private void UnsubscribeVideoPlayer(VideoPlayer target)
    {
        if (target == null)
        {
            return;
        }

        target.prepareCompleted -= OnBoxVideoPrepared;
        target.frameReady -= OnBoxVideoFrameReady;
        target.loopPointReached -= OnBoxVideoFinished;
        target.errorReceived -= OnBoxVideoError;
        target.sendFrameReadyEvents = false;
    }

    private void ShowPendingRewards()
    {
        if (pendingRewards.Count <= 0 || itemFramePrefab == null)
        {
            return;
        }

        Transform parent = GetItemFrameRoot();
        if (parent == null)
        {
            Debug.LogWarning("[ShopBoxManager] Item frame root reference is missing.", this);
            return;
        }

        ClearSpawnedRewardFrames();

        for (int i = 0; i < pendingRewards.Count; i++)
        {
            RewardItemStack reward = pendingRewards[i];
            if (!reward.IsValid)
            {
                continue;
            }

            ItemFrameData frame = Instantiate(itemFramePrefab, parent);
            frame.SetItemRewardPopup(GetRewardPopup());
            frame.Bind(reward);
            frame.gameObject.SetActive(true);
            frame.PlayShowAnimation(itemFrameShowTrigger, true);
            spawnedRewardFrames.Add(frame);
        }
        if (!rewardAudioPlayed && spawnedRewardFrames.Count > 0 && parent.gameObject.activeInHierarchy)
        { rewardAudioPlayed = true; UiAudioFeedback.Present(UiAudioFeedback.RewardCue(pendingRewards), rewardAudioTicket); }
    }

    private ItemReward_Popup GetRewardPopup()
    {
        return popup != null ? popup : itemRewardPopup;
    }

    private bool CanShowTapItnow(ShopBoxData boxData)
    {
        if (boxData == null)
        {
            Debug.LogWarning("[ShopBoxManager] ShopBoxData reference is missing.", this);
            return false;
        }

        return TryBuildPaymentPlan(boxData, true, out _);
    }

    private bool TryBuildPaymentPlan(
        ShopBoxData boxData,
        bool showNotEnoughGemMessage,
        out ShopBoxPaymentPlan paymentPlan)
    {
        paymentPlan = default;
        CacheReferences();

        if (currencyManager == null)
        {
            Debug.LogWarning("[ShopBoxManager] CurrencyManager reference is missing.", this);
            return false;
        }

        int keyCount = GetKeyCount(boxData.Grade);
        if (keyCount > 0)
        {
            paymentPlan = new ShopBoxPaymentPlan(
                boxData.Grade,
                ShopBoxPaymentType.Key,
                Mathf.Min(keyCount, MaxKeyOpenCount));
            return true;
        }

        int gemPrice = boxData.GemPrice;
        if (currencyManager.Gem < gemPrice)
        {
            if (showNotEnoughGemMessage)
            {
                ShowNotEnoughGemMessage();
            }

            return false;
        }

        paymentPlan = new ShopBoxPaymentPlan(
            boxData.Grade,
            ShopBoxPaymentType.Gem,
            1,
            gemPrice);
        return true;
    }

    private bool TryCommitPayment(ShopBoxPaymentPlan paymentPlan)
    {
        if (currencyManager == null)
        {
            Debug.LogWarning("[ShopBoxManager] CurrencyManager reference is missing.", this);
            return false;
        }

        bool paid;
        switch (paymentPlan.PaymentType)
        {
            case ShopBoxPaymentType.Key:
                paid = TrySpendKey(paymentPlan.Grade, paymentPlan.OpenCount);
                break;
            case ShopBoxPaymentType.Gem:
                paid = currencyManager.TrySpendGem(paymentPlan.GemCost);
                break;
            default:
                paid = false;
                break;
        }

        if (!paid)
        {
            Debug.LogWarning("[ShopBoxManager] Failed to spend shop box payment.", this);
            RefreshShopBoxButtons();
            return false;
        }

        SaveCurrency();
        return true;
    }

    private bool TrySpendKey(ShopBoxGrade grade, int count)
    {
        return grade == ShopBoxGrade.Epic
            ? currencyManager.TrySpendEpicKey(count)
            : currencyManager.TrySpendNormalKey(count);
    }

    private void RefundPayment(ShopBoxPaymentPlan paymentPlan)
    {
        if (currencyManager == null)
        {
            return;
        }

        switch (paymentPlan.PaymentType)
        {
            case ShopBoxPaymentType.Key:
                if (paymentPlan.Grade == ShopBoxGrade.Epic)
                {
                    currencyManager.AddEpicKey(paymentPlan.OpenCount);
                }
                else
                {
                    currencyManager.AddNormalKey(paymentPlan.OpenCount);
                }

                break;
            case ShopBoxPaymentType.Gem:
                currencyManager.AddGem(paymentPlan.GemCost);
                break;
        }

        SaveCurrency();
        RefreshShopBoxButtons();
    }

    private int GetKeyCount(ShopBoxGrade grade)
    {
        if (currencyManager == null)
        {
            return 0;
        }

        return grade == ShopBoxGrade.Epic
            ? currencyManager.EpicKey
            : currencyManager.NormalKey;
    }

    private void SaveCurrency()
    {
        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Wallet);
    }

    private void ShowNotEnoughGemMessage()
    {
        currencyManager?.NotifyInsufficientCurrency(CurrencyKind.Gem);
        ToastMessage.Instance?.ShowNotEnoughGem();
    }

    private Transform GetItemFrameRoot()
    {
        if (itemFrameRoot != null)
        {
            return itemFrameRoot;
        }

        return rewardPage != null ? rewardPage.transform : null;
    }

    private void ClearSpawnedRewardFrames()
    {
        ItemFrameData.ClearDisplayedFrames(GetItemFrameRoot(), spawnedRewardFrames);
    }

    private void HideTapCovers()
    {
        SetTapitnowActive(tapitnow, false);
        SetTapitnowActive(epicTapitnow, false);
        SetTapInteractable(true);
    }

    private void SetTapInteractable(bool interactable)
    {
        SetTapInteractable(tapitnow, interactable);
        SetTapInteractable(epicTapitnow, interactable);
    }

    private static void SetTapInteractable(GameObject target, bool interactable)
    {
        if (target != null && target.TryGetComponent(out Button button))
        {
            button.interactable = interactable;
        }
    }

    private static void SetTapitnowActive(GameObject target, bool isActive)
    {
        if (target != null)
        {
            target.SetActive(isActive);
        }
    }

    private void ResetPresentation()
    {
        rewardAudioTicket = default; rewardAudioPlayed = false;
        presentationVersion++;
        waitingForFirstFrame = false;
        presentationInProgress = false;
        revealingRewards = false;
        if (rewardTransitionCoroutine != null)
        {
            StopCoroutine(rewardTransitionCoroutine);
            rewardTransitionCoroutine = null;
        }

        // Hide before Stop: stopping a player can clear or recycle its render texture.
        HideBoxAnim(boxAnim);
        HideBoxAnim(epicBoxAnim);
        HideTapCovers();
        StopVideo(boxVideoPlayer);
        StopVideo(epicBoxVideoPlayer);
        if (currentVideoGroup != null)
        {
            currentVideoGroup.alpha = 1f;
        }
        currentBoxVideoPlayer = null;
        currentBoxAnim = null;
        currentVideoGroup = null;
        RefreshAdButtons();
    }

    void RefreshAdButtons()
    {
        if (normalBoxAdButton != null) normalBoxAdButton.Refresh();
        if (epicBoxAdButton != null) epicBoxAdButton.Refresh();
    }

    void OnRewardVisibilityChanged()
    {
        RefreshAdButtons();
        if (!CanPresentRewardedBox) return;
        if (normalBoxAdButton != null)
        {
            normalBoxAdButton.TryPresentPendingReward();
            normalBoxAdButton.PrepareAd();
        }
        if (epicBoxAdButton != null)
        {
            epicBoxAdButton.TryPresentPendingReward();
            epicBoxAdButton.PrepareAd();
        }
    }

    private static void StopVideo(VideoPlayer player)
    {
        if (player != null)
        {
            player.sendFrameReadyEvents = false;
            player.Stop();
        }
    }

    private void SubscribeCurrencyEvents()
    {
        if (currencyManager == null)
        {
            return;
        }

        UnsubscribeCurrencyEvents();
        currencyManager.GemChanged += HandleCurrencyChanged;
        currencyManager.NormalKeyChanged += HandleCurrencyChanged;
        currencyManager.EpicKeyChanged += HandleCurrencyChanged;
    }

    private void UnsubscribeCurrencyEvents()
    {
        if (currencyManager == null)
        {
            return;
        }

        currencyManager.GemChanged -= HandleCurrencyChanged;
        currencyManager.NormalKeyChanged -= HandleCurrencyChanged;
        currencyManager.EpicKeyChanged -= HandleCurrencyChanged;
    }

    private void HandleCurrencyChanged(int _)
    {
        RefreshShopBoxButtons();
    }

    private void CacheReferences()
    {
        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        if (rewardGrantService == null)
        {
            rewardGrantService = FindFirstObjectByType<ResultRewardGrantService>(FindObjectsInactive.Include);
        }
    }

    private readonly struct ShopBoxPaymentPlan
    {
        public ShopBoxPaymentPlan(
            ShopBoxGrade grade,
            ShopBoxPaymentType paymentType,
            int openCount,
            int gemCost = 0)
        {
            Grade = grade;
            PaymentType = paymentType;
            OpenCount = Mathf.Max(1, openCount);
            GemCost = Mathf.Max(0, gemCost);
        }

        public ShopBoxGrade Grade { get; }
        public ShopBoxPaymentType PaymentType { get; }
        public int OpenCount { get; }
        public int GemCost { get; }
    }

    private enum ShopBoxPaymentType
    {
        Key,
        Gem
    }
}
