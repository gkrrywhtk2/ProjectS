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

    [Header("Reward UI")]
    public Transform itemFrameRoot;
    public ItemFrameData itemFramePrefab;
    public ItemReward_Popup itemRewardPopup;
    public string itemFrameShowTrigger = "Play";
    public ItemReward_Popup popup;

    [Header("Services")]
    public CurrencyManager currencyManager;
    [SerializeField] private ResultRewardGrantService rewardGrantService;

    private bool waitingForFirstFrame;
    private Coroutine hideTapItNowCoroutine;
    private RawImage currentBoxAnim;
    private VideoPlayer currentBoxVideoPlayer;
    private GameObject currentTapitnow;
    private readonly List<RewardItemStack> pendingRewards = new();
    private readonly List<ItemFrameData> spawnedRewardFrames = new();
    private bool purchaseInProgress;

    private void Awake()
    {
        CacheReferences();
        HideBoxAnim(boxAnim);
        HideBoxAnim(epicBoxAnim);
        ConfigureVideoPlayer(boxVideoPlayer);
        ConfigureVideoPlayer(epicBoxVideoPlayer);
    }

    private void OnEnable()
    {
        CacheReferences();
        SubscribeCurrencyEvents();
        SubscribeVideoPlayer(boxVideoPlayer);
        SubscribeVideoPlayer(epicBoxVideoPlayer);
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

        waitingForFirstFrame = false;
        StopHideTapItNowDelay();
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
        OpenBox(boxData, boxAnim, boxVideoPlayer, tapitnow);
    }

    public void SkipBoxAnim()
    {
        if (currentBoxVideoPlayer == null)
        {
            ShowPendingRewards();
            return;
        }

        FinishBoxAnimation(currentBoxVideoPlayer);
    }

    public void ShowStageRewardBoxRewards(IReadOnlyList<RewardItemStack> rewards)
    {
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
        StopHideTapItNowDelay();

        if (rewardPage != null)
        {
            rewardPage.ApplyStageReward();
            rewardPage.gameObject.SetActive(true);
        }

        ShowPendingRewards();
    }

    private async void OpenBox(
        ShopBoxData boxData,
        RawImage targetBoxAnim,
        VideoPlayer targetVideoPlayer,
        GameObject targetTapitnow)
    {
        if (purchaseInProgress)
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
        try
        {
            await PlayerDataCoordinator.RequestServerSnapshotSaveAsync(RemotePlayerSnapshotSaveTrigger.ItemPurchased);
            if (this != null)
            {
                PlayBoxAnimation(boxData.Grade, targetBoxAnim, targetVideoPlayer, targetTapitnow);
            }
        }
        finally
        {
            if (this != null)
            {
                purchaseInProgress = false;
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
        if (rewardPage != null)
        {
            rewardPage.Apply(grade);
            rewardPage.gameObject.SetActive(true);
        }

        currentBoxAnim = targetBoxAnim;
        currentBoxVideoPlayer = targetVideoPlayer;
        currentTapitnow = targetTapitnow;

        HideBoxAnim(boxAnim);
        HideBoxAnim(epicBoxAnim);

        StopHideTapItNowDelay();

        if (targetVideoPlayer == null)
        {
            ShowPendingRewards();
            return;
        }

        if (targetVideoPlayer.targetTexture == null && targetBoxAnim != null)
        {
            targetVideoPlayer.targetTexture = targetBoxAnim.texture as RenderTexture;
        }

        waitingForFirstFrame = true;
        targetVideoPlayer.sendFrameReadyEvents = true;
        targetVideoPlayer.Stop();
        targetVideoPlayer.time = 0;
        targetVideoPlayer.frame = 0;
        targetVideoPlayer.Prepare();
    }

    public void ShowTapItnow()
    {
        NormalBoxShowTapItnow();
    }

    public void NormalBoxShowTapItnow()
    {
        //구매 버튼을 눌러 구매 가능하다면
        if (!CanShowTapItnow(normalBoxData))
        {
            return;
        }

        SetTapitnowActive(tapitnow, true);
        SetTapitnowActive(epicTapitnow, false);
    }

    public void EpicBoxShowTapItnow()
    {
        //구매 버튼을 눌러 구매 가능하다면
        if (!CanShowTapItnow(epicBoxData))
        {
            return;
        }

        SetTapitnowActive(tapitnow, false);
        SetTapitnowActive(epicTapitnow, true);
    }

    private void OnBoxVideoPrepared(VideoPlayer source)
    {
        if (!waitingForFirstFrame || source != currentBoxVideoPlayer)
        {
            return;
        }

        source.time = 0;
        source.frame = 0;
        source.Play();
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
            currentBoxAnim.gameObject.SetActive(true);
        }

        hideTapItNowCoroutine = StartCoroutine(HideTapItNowAfterFrames(10));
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
        waitingForFirstFrame = false;
        StopHideTapItNowDelay();

        if (source != null)
        {
            source.sendFrameReadyEvents = false;
            source.Stop();
        }

        HideBoxAnim(currentBoxAnim);

        ShowPendingRewards();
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
        target.isLooping = false;
        target.waitForFirstFrame = true;
        target.sendFrameReadyEvents = false;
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
        Debug.Log("보석이 부족합니다.", this);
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

    private IEnumerator HideTapItNowAfterFrames(int frameCount)
    {
        for (int i = 0; i < frameCount; i++)
        {
            yield return new WaitForEndOfFrame();
        }

        if (currentTapitnow != null)
        {
            currentTapitnow.gameObject.SetActive(false);
        }

        hideTapItNowCoroutine = null;
    }

    private static void SetTapitnowActive(GameObject target, bool isActive)
    {
        if (target != null)
        {
            target.SetActive(isActive);
        }
    }

    private void StopHideTapItNowDelay()
    {
        if (hideTapItNowCoroutine == null)
        {
            return;
        }

        StopCoroutine(hideTapItNowCoroutine);
        hideTapItNowCoroutine = null;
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
