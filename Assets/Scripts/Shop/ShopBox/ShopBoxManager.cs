using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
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
    private bool videoFinishedWhileSaving;
    private Action pendingCoverPurchase;
    private GameObject pendingPurchaseCover;
    private bool pendingGrantedCover;
    private bool pendingPurchaseSave;
    private ShopBoxGrade pendingGrantedGrade;
    private RemoteGuestBootstrapResult pendingGrantedAccount;
    private BackendSessionState pendingGrantedAccountState;
    private bool revealingRewards;
    private bool videoFailed;
    private int presentationVersion;
    private float firstFrameDeadline;
    private CanvasGroup currentVideoGroup;
    UiAudioTicket rewardAudioTicket;
    IDisposable coverMusicDuck;
    IDisposable boxMusicPause;
    bool rewardAudioPlayed;
    float appliedVideoAudioGain = -1f;
    bool appliedVideoAudioMuted;

    public bool CanPresentRewardedBox => isActiveAndEnabled && !purchaseInProgress && !pendingPurchaseSave && !presentationInProgress && !pendingGrantedCover && pendingCoverPurchase == null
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
        if (pendingGrantedCover)
        {
            if (GrantedCoverAccountIsCurrent()) ShowGrantedCover();
            else ClearPendingGrantedCover();
        }
        else if (pendingPurchaseSave)
        {
            if (GrantedCoverAccountIsCurrent()) _ = SavePurchasedBoxAsync();
            else { pendingPurchaseSave = false; pendingRewards.Clear(); ClearPendingGrantedCover(); }
        }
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

        ResetPresentationCore(preserveGrantedCover: true);
    }

    private void LateUpdate()
    {
        if (!presentationInProgress)
        {
            return;
        }

        SyncVideoAudioSettings();
        UpdateVideoCrop(currentBoxAnim);
        if (waitingForFirstFrame && Time.unscaledTime >= firstFrameDeadline)
        {
            Debug.LogWarning("[ShopBoxManager] Box video timed out. Showing the granted rewards.", this);
            FinishBoxAnimation(currentBoxVideoPlayer);
        }
    }

    public void NormalBoxPlayAnim()
    {
        ConfirmCoverPurchase(tapitnow);
    }

    public void EpicBoxPlayAnim()
    {
        ConfirmCoverPurchase(epicTapitnow);
    }

    public void OpenNormalBox()
    {
        RequestBoxPurchase(normalBoxData, boxAnim, boxVideoPlayer, tapitnow);
    }

    public void OpenEpicBox()
    {
        RequestBoxPurchase(epicBoxData, epicBoxAnim, epicBoxVideoPlayer, epicTapitnow);
    }

    public void OpenBox(ShopBoxData boxData)
    {
        if (boxData != null && boxData.Grade == ShopBoxGrade.Epic)
        {
            RequestBoxPurchase(boxData, epicBoxAnim, epicBoxVideoPlayer, epicTapitnow);
        }
        else
        {
            RequestBoxPurchase(boxData, boxAnim, boxVideoPlayer, tapitnow);
        }
    }

    public void SkipBoxAnim()
    {
        if (!presentationInProgress || revealingRewards)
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
        bool epic = boxData.Grade == ShopBoxGrade.Epic;
        GameObject cover = epic ? epicTapitnow : tapitnow;
        if (cover == null || !cover.TryGetComponent(out Button _)) return false;
        pendingRewards.Clear();
        for (int index = 0; index < rewards.Count; index++)
            pendingRewards.Add(rewards[index]);
        ClearSpawnedRewardFrames();
        pendingGrantedGrade = boxData.Grade;
        pendingGrantedAccount = BackendSession.HandshakeResult;
        pendingGrantedAccountState = BackendSession.State;
        pendingGrantedCover = true;
        ShowGrantedCover();
        return true;
    }

    private bool GrantedCoverAccountIsCurrent() =>
        ReferenceEquals(pendingGrantedAccount, BackendSession.HandshakeResult)
        && pendingGrantedAccountState == BackendSession.State
        && (pendingGrantedAccount == null || BackendSession.State == BackendSessionState.Ready);

    private void ShowGrantedCover()
    {
        bool epic = pendingGrantedGrade == ShopBoxGrade.Epic;
        GameObject cover = epic ? epicTapitnow : tapitnow;
        RawImage animation = epic ? epicBoxAnim : boxAnim;
        VideoPlayer video = epic ? epicBoxVideoPlayer : boxVideoPlayer;
        pendingPurchaseCover = cover;
        pendingCoverPurchase = () =>
        {
            if (!GrantedCoverAccountIsCurrent()) { ClearPendingGrantedCover(); return; }
            ShopBoxGrade grade = pendingGrantedGrade;
            ClearPendingGrantedCover();
            try
            {
                PlayBoxAnimation(grade, animation, video, cover);
                StartPreparedVideo();
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[ShopBoxManager] Box video could not start: {error.Message}", this);
                FinishBoxAnimation(currentBoxVideoPlayer);
            }
        };
        ShowTapCover(cover, interactable: true);
        try { PrepareVideo(video, animation); }
        catch (Exception error) { Debug.LogWarning($"[ShopBoxManager] Box video could not prepare: {error.Message}", this); }
        RefreshAdButtons();
    }

    private void ClearPendingGrantedCover()
    {
        pendingGrantedCover = false;
        pendingGrantedAccount = null;
    }

    private void RequestBoxPurchase(
        ShopBoxData boxData,
        RawImage targetBoxAnim,
        VideoPlayer targetVideoPlayer,
        GameObject targetTapitnow)
    {
        if (pendingPurchaseSave)
        {
            if (!purchaseInProgress && isActiveAndEnabled) _ = SavePurchasedBoxAsync();
            return;
        }
        if (purchaseInProgress || presentationInProgress || pendingCoverPurchase != null || AdClaimInProgress || !isActiveAndEnabled)
            return;
        if (boxData == null)
        {
            Debug.LogWarning("[ShopBoxManager] ShopBoxData reference is missing.", this);
            return;
        }
        if (targetTapitnow == null || !targetTapitnow.TryGetComponent(out Button _))
        {
            Debug.LogWarning("[ShopBoxManager] Purchase cover button is missing.", this);
            return;
        }
        if (!TryBuildPaymentPlan(boxData, true, out ShopBoxPaymentPlan paymentPlan))
            return;

        ShopManager shopManager = GetComponent<ShopManager>();
        if (shopManager == null)
        {
            Debug.LogWarning("[ShopBoxManager] Purchase confirmation is missing.", this);
            return;
        }

        var purchaseSession = BackendSession.HandshakeResult;
        string purchasePlayerId = purchaseSession?.Bootstrap?.state?.playerId;
        var purchaseSessionState = BackendSession.State;
        bool IsCurrentSession() => this != null && isActiveAndEnabled
            && ReferenceEquals(purchaseSession, BackendSession.HandshakeResult)
            && string.Equals(purchasePlayerId, BackendSession.HandshakeResult?.Bootstrap?.state?.playerId, StringComparison.Ordinal)
            && purchaseSessionState == BackendSession.State
            && (purchaseSession == null || BackendSession.State == BackendSessionState.Ready);

        shopManager.OpenBoxPurchaseConfirmation(() =>
        {
            if (!IsCurrentSession() || purchaseInProgress || presentationInProgress || pendingCoverPurchase != null || AdClaimInProgress)
                return;
            if (!TryBuildPaymentPlan(boxData, true, out ShopBoxPaymentPlan currentPlan) || !SamePaymentPlan(paymentPlan, currentPlan))
            {
                RefreshShopBoxButtons();
                return;
            }

            OpenBox(boxData, paymentPlan);
        });
    }

    private void ConfirmCoverPurchase(GameObject cover)
    {
        if (!isActiveAndEnabled || purchaseInProgress || presentationInProgress || pendingCoverPurchase == null
            || cover == null || cover != pendingPurchaseCover)
            return;

        Action purchase = pendingCoverPurchase;
        pendingCoverPurchase = null;
        pendingPurchaseCover = null;
        // Keep the cover's raycast target active until the video has a frame;
        // disabling and re-enabling it here creates a window for click-through.
        purchase();
        if (!presentationInProgress) HideTapCovers();
        RefreshAdButtons();
    }

    private static bool SamePaymentPlan(ShopBoxPaymentPlan first, ShopBoxPaymentPlan second)
        => first.Grade == second.Grade && first.PaymentType == second.PaymentType
            && first.OpenCount == second.OpenCount && first.GemCost == second.GemCost;

    private async void OpenBox(
        ShopBoxData boxData,
        ShopBoxPaymentPlan paymentPlan)
    {
        if (purchaseInProgress || pendingPurchaseSave || presentationInProgress || AdClaimInProgress || !isActiveAndEnabled)
        {
            return;
        }

        if (boxData == null)
        {
            Debug.LogWarning("[ShopBoxManager] ShopBoxData reference is missing.", this);
            return;
        }

        if (!TryBuildPaymentPlan(boxData, true, out ShopBoxPaymentPlan currentPlan)
            || !SamePaymentPlan(paymentPlan, currentPlan))
        {
            RefreshShopBoxButtons();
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

        if (!rewardGrantService.TryGrant(rewards, requestSave: false))
        {
            RefundPayment(paymentPlan);
            Debug.LogError($"[ShopBoxManager] Reward grant failed after payment. Payment was refunded. Box: {boxData.BoxId}", this);
            return;
        }

        pendingRewards.Clear();
        pendingRewards.AddRange(rewards);
        ClearSpawnedRewardFrames();
        RefreshShopBoxButtons();

        pendingGrantedGrade = boxData.Grade;
        pendingGrantedAccount = BackendSession.HandshakeResult;
        pendingGrantedAccountState = BackendSession.State;
        pendingPurchaseSave = true;
        await SavePurchasedBoxAsync();
    }

    private async Task SavePurchasedBoxAsync()
    {
        if (!pendingPurchaseSave || purchaseInProgress) return;
        if (!GrantedCoverAccountIsCurrent()) { pendingPurchaseSave = false; return; }
        purchaseInProgress = true;
        RefreshAdButtons();
        try
        {
            if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
            {
                await PlayerDataCoordinator.RequestServerSnapshotSaveAsync(RemotePlayerSnapshotSaveTrigger.ItemPurchased);
            }
            else
            {
                PlayerDataOperationResult result = await PlayerDataCoordinator.GetOrCreate().SaveAsync(PlayerDataDomain.All);
                if (!result.IsSuccess) throw result.Exception ?? new InvalidOperationException("The box purchase could not be saved.");
            }
            if (this == null) return;
            pendingPurchaseSave = false;
            if (!GrantedCoverAccountIsCurrent()) return;
            pendingGrantedCover = true;
            if (isActiveAndEnabled) ShowGrantedCover();
        }
        catch (RemoteSnapshotProgressionConflictException exception)
        {
            pendingPurchaseSave = false;
            pendingRewards.Clear();
            Debug.LogWarning($"[ShopBoxManager] Box purchase conflicted with newer progress: {exception.Message}", this);
            if (this != null && isActiveAndEnabled)
                ToastMessage.Instance?.Show(ToastMessageMenu.EnergyPurchaseSaveFailed, ToastMessageColorType.Red);
        }
        catch (Exception exception)
        {
            // Retry the same committed reward; never roll or charge a second time.
            Debug.LogWarning($"[ShopBoxManager] Box purchase save failed: {exception.Message}", this);
            if (this != null && isActiveAndEnabled)
                ToastMessage.Instance?.Show(ToastMessageMenu.EnergyPurchaseSaveFailed, ToastMessageColorType.Red);
        }
        finally
        {
            if (this != null)
            {
                purchaseInProgress = false;
                RefreshShopBoxButtons();
            }
        }
    }

    private void CompletePurchaseSave(int version)
    {
        purchaseInProgress = false;
        if (isActiveAndEnabled && version == presentationVersion
            && (videoFinishedWhileSaving || videoFailed))
        {
            FinishBoxAnimation(currentBoxVideoPlayer);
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
        videoFinishedWhileSaving = false;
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
        ShowTapCover(targetTapitnow, interactable: false);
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
        RequestBoxPurchase(normalBoxData, boxAnim, boxVideoPlayer, tapitnow);
    }

    public void EpicBoxShowTapItnow()
    {
        RequestBoxPurchase(epicBoxData, epicBoxAnim, epicBoxVideoPlayer, epicTapitnow);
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
        if (!waitingForFirstFrame || source != currentBoxVideoPlayer)
        {
            return;
        }

        source.sendFrameReadyEvents = true;
        SyncVideoAudioSettings(true);
        if (rewardAudioTicket.IsCurrent)
            boxMusicPause ??= rewardAudioTicket.Service.AcquireLobbyMusicPause();
        try
        {
            source.Play();
        }
        catch (Exception exception)
        {
            OnBoxVideoError(source, exception.Message);
        }
    }

    private void OnBoxVideoFrameReady(VideoPlayer source, long frameIdx)
    {
        if (!waitingForFirstFrame || source != currentBoxVideoPlayer)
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
        if (source != null)
        {
            source.sendFrameReadyEvents = false;
            // Keep the final frame for the save and reward transition, but end the soundtrack now.
            source.Pause();
        }
        // A skip or failure before the first frame can leave the cover visible during the save.
        ReleaseCoverMusicDuck();
        ReleaseBoxMusicPause();
        if (purchaseInProgress)
        {
            // The video may finish (or fail) before the server save returns.
            // Keep the final frame/cover up until the purchase save is complete.
            videoFinishedWhileSaving = true;
            return;
        }

        videoFinishedWhileSaving = false;
        revealingRewards = true;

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
        FinishBoxAnimation(source);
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
        ShopBoxSkipSafeArea.Ensure(target);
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

    private void ShowTapCover(GameObject cover, bool interactable)
    {
        SetTapitnowActive(tapitnow, cover == tapitnow);
        SetTapitnowActive(epicTapitnow, cover == epicTapitnow);
        if (cover != null)
        {
            // The transparent full-screen Image is the Button's raycast target.
            // It must remain a hit target even when its alpha is zero, and sit
            // above the shop controls for the whole cover-to-video transition.
            if (cover.TryGetComponent(out Button button) && button.targetGraphic != null)
            {
                button.targetGraphic.raycastTarget = true;
                button.targetGraphic.canvasRenderer.cullTransparentMesh = false;
            }
            cover.transform.SetAsLastSibling();
        }
        SetTapInteractable(interactable);
        if (cover != null && cover.activeInHierarchy)
            coverMusicDuck ??= ProjectS.Audio.GameAudioService.Instance?.AcquireLobbyMusicDuck();
    }

    private void HideTapCovers()
    {
        SetTapitnowActive(tapitnow, false);
        SetTapitnowActive(epicTapitnow, false);
        SetTapInteractable(true);
        ReleaseCoverMusicDuck();
    }

    private void ReleaseCoverMusicDuck()
    {
        coverMusicDuck?.Dispose();
        coverMusicDuck = null;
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

    private void ReleaseBoxMusicPause()
    {
        boxMusicPause?.Dispose();
        boxMusicPause = null;
    }

    private void ResetPresentation() => ResetPresentationCore(preserveGrantedCover: false);

    private void ResetPresentationCore(bool preserveGrantedCover)
    {
        if (!preserveGrantedCover) ClearPendingGrantedCover();
        pendingCoverPurchase = null;
        pendingPurchaseCover = null;
        rewardAudioTicket = default; rewardAudioPlayed = false;
        presentationVersion++;
        waitingForFirstFrame = false;
        presentationInProgress = false;
        videoFinishedWhileSaving = false;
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
        ReleaseBoxMusicPause();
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
