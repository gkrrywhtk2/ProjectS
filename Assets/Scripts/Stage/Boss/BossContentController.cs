using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Opens the editable seasonal boss entry screen placed in Main.unity.</summary>
public sealed class BossContentController : MonoBehaviour
{
    [SerializeField] private BossRunSession session;
    [SerializeField] private BossStageEntryView bossStageEntry;
    // Kept as the initial artwork for the editor scene installer. The placed
    // Image is intentionally not replaced at runtime so scene edits persist.
    [SerializeField] private Sprite bossBackgroundSprite;
    [SerializeField] private GameObject rankRewardsPopupPrefab;
    [SerializeField] private Sprite rankRewardsButtonIcon;
    // Kept for existing scene serialization; rankingPage is the runtime UI.
    [SerializeField, HideInInspector] private GameObject rankingPopupPrefab;
    [SerializeField] private BossRankingPopup rankingPage;
    [SerializeField] private ProfileIcon profileIconCatalog;

    GameObject page;
    GameObject rewardPopup;
    GameObject rankingPopup;
    BossRankingClient rankingClient;
    BossRankRewardTable serverRewardView;
    bool startingRun;
    int openVersion;
    float nextSeasonTimerUpdateAt;

    public void Open()
    {
        if (!PlayerContentGate.CanAccess(PlayerContentAccess.SeasonBoss))
        {
            PlayerContentGate.ShowLocked(PlayerContentAccess.SeasonBoss);
            return;
        }
        if (session == null || session.Content == null || bossStageEntry == null ||
            !bossStageEntry.HasRequiredReferences)
        {
            Debug.LogWarning("[BossContentController] Boss session, config, or scene entry references are missing.", this);
            return;
        }

        Close();
        rankingClient = session.GetComponent<BossRankingClient>();
        if (rankingClient == null)
            rankingClient = session.gameObject.AddComponent<BossRankingClient>();
        rankingClient.Initialize(session);
        rankingClient.SeasonChanged += HandleSeasonChanged;
        session.OpenPreview();

        page = bossStageEntry.gameObject;
        BindButtons();
        UpdateLabels();
        bossStageEntry.Show();
        FindFirstObjectByType<LocalizedFontManager>()?.ApplyFonts(page.transform);
        _ = RefreshServerBestScoreAsync(++openVersion);
    }

    public void Close()
    {
        if (rankingClient != null)
            rankingClient.SeasonChanged -= HandleSeasonChanged;
        openVersion++;
        CloseRanking();
        CloseRewards();
        if (page != null)
        {
            bossStageEntry.Hide();
            page = null;
        }

        session?.ClosePreview();
    }

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        BackendSession.StateChanged += HandleBackendStateChanged;
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
        BackendSession.StateChanged -= HandleBackendStateChanged;
        Close();
    }

    void OnDestroy()
    {
        Close();
    }

    void Update()
    {
        if (page != null && page.activeInHierarchy && Time.unscaledTime >= nextSeasonTimerUpdateAt)
            UpdateSeasonTimer();
    }

    void UpdateSeasonTimer()
    {
        nextSeasonTimerUpdateAt = Time.unscaledTime + 1f;
        SetText(bossStageEntry.RemainingDays, BossSeasonCountdown.Format(
            rankingClient?.HasSeason == true ? rankingClient.CurrentSeason.endsAt : 0,
            rankingClient?.ServerNow ?? 0,
            LocalizationSettings.SelectedLocale?.Identifier.Code));
        if (bossStageEntry.StartButton != null)
            bossStageEntry.StartButton.interactable = !startingRun && rankingClient?.CanStart == true
                && PlayerContentGate.CanAccess(PlayerContentAccess.SeasonBoss);
        if (bossStageEntry.RewardsButton != null)
            bossStageEntry.RewardsButton.interactable = rankingClient?.HasSeason == true;
        string locale = LocalizationSettings.SelectedLocale?.Identifier.Code;
        string caption = rankingClient?.HasSeason != true
            ? rankingClient?.IsSeasonUnavailable == true
                ? Localized(locale, "시즌 준비 중", "PREPARING SEASON", "シーズン準備中")
                : Localized(locale, "시즌 확인 중", "CONNECTING", "シーズン確認中")
            : !rankingClient.IsCompatible
                ? Localized(locale, "업데이트 필요", "UPDATE REQUIRED", "更新が必要です")
                : rankingClient.CanStart ? Localized(locale, "도전", "START", "挑戦")
                    : Localized(locale, "도전 마감", "CLOSED", "受付終了");
        SetText(bossStageEntry.PlayButtonVisual?.start, caption);
    }

    void HandleSeasonChanged()
    {
        if (page == null) return;
        CloseRewards();
        UpdateLabels();
    }

    void HandleLocaleChanged(UnityEngine.Localization.Locale _)
    {
        if (page == null)
            return;
        UpdateLabels();
        FindFirstObjectByType<LocalizedFontManager>()?.ApplyFonts(page.transform);
    }

    void HandleBackendStateChanged(BackendSessionState state)
    {
        if (state == BackendSessionState.Ready && page != null)
            _ = RefreshServerBestScoreAsync(openVersion);
    }

    void UpdateLabels()
    {
        string locale = LocalizationSettings.SelectedLocale?.Identifier.Code;
        SetText(bossStageEntry.Title,
            Localized(locale, "시즌 보스", "SEASON BOSS", "シーズンボス"));
        int duration = Mathf.CeilToInt(session.Content.DurationSeconds);
        SetText(bossStageEntry.Season,
            $"{LocalizedSeasonLabel(rankingClient?.CurrentSeason?.displayName ?? "--", locale)}  ·  {duration / 60:00}:{duration % 60:00}");
        string score = rankingClient?.HasSeason == true && session.BestScore > 0 ? session.BestScore.ToString("N0") : "--";
        SetText(bossStageEntry.ScoreCaption,
            Localized(locale, "내 점수", "my Score", "自分のスコア"));
        SetText(bossStageEntry.BestScore, score);
        SetText(bossStageEntry.DamageHint, Localized(locale,
                "보스에게 입힌 피해가 점수입니다",
                "Boss damage is your score",
                "ボスへのダメージがスコアです"));
        SetText(bossStageEntry.RankingLabel,
            Localized(locale, "랭킹", "Ranking", "順位"));
        SetText(bossStageEntry.RewardsLabel,
            Localized(locale, "보상", "REWARDS", "報酬"));
        SetText(bossStageEntry.PlayButtonVisual?.start,
            rankingClient?.HasSeason != true ? Localized(locale, "시즌 확인 중", "CONNECTING", "シーズン確認中")
            : rankingClient.CanStart ? Localized(locale, "도전", "START", "挑戦")
            : Localized(locale, "도전 마감", "CLOSED", "受付終了"));
        if (rankingClient?.SubmissionError != null)
            SetText(bossStageEntry.DamageHint, Localized(locale,
                "시즌 마감 또는 제외로 이전 기록이 등록되지 않았습니다",
                "The previous score was rejected after closure or moderation",
                "シーズン終了または除外により前回の記録は登録されませんでした"));
        if (rankingClient?.IsSeasonUnavailable == true)
            SetText(bossStageEntry.DamageHint, Localized(locale,
                "현재 시즌을 준비하고 있습니다. 잠시 후 다시 확인해 주세요",
                "The season is being prepared. Please check again shortly.",
                "シーズンを準備しています。しばらくしてからご確認ください"));
        UpdateSeasonTimer();
    }

    async Task RefreshServerBestScoreAsync(int version)
    {
        if (rankingClient == null || !rankingClient.IsConnected)
            return;

        try
        {
            await rankingClient.LoadCurrentRankingAsync();
            if (this != null && page != null && openVersion == version)
                UpdateLabels();
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            Debug.LogWarning($"[BossContentController] Could not refresh boss score: {exception.Message}", this);
        }
    }

    void BindButtons()
    {
        // Availability is controlled by Button.interactable. Keep the status
        // caption visible while the season loads and after it becomes playable.
        bossStageEntry.PlayButtonVisual?.Refresh(true);
        BindButton(bossStageEntry.BackButton, Close);
        BindButton(bossStageEntry.StartButton, StartBossRun);
        BindButton(bossStageEntry.RankingButton, OpenRanking);
        BindButton(bossStageEntry.RewardsButton, OpenRewards);
    }

    void OpenRewards()
    {
        BossRankRewardTable catalog = session?.Content?.RankRewards;
        if (page == null || catalog == null || rankRewardsPopupPrefab == null || rankingClient?.HasSeason != true)
            return;

        CloseRewards();
        serverRewardView = catalog.CreateServerView(rankingClient.CurrentSeason);
        if (serverRewardView == null)
        {
            Debug.LogWarning("[BossContentController] This build cannot display the season reward catalog.", this);
            return;
        }
        rewardPopup = Instantiate(rankRewardsPopupPrefab, page.transform.parent);
        rewardPopup.name = "BossRankRewards";
        rewardPopup.transform.SetAsLastSibling();
        BossRankRewardPopup binding = rewardPopup.AddComponent<BossRankRewardPopup>();
        if (!binding.Initialize(serverRewardView, CloseRewards))
            CloseRewards();
        else
        {
            rewardPopup.SetActive(true);
            FindFirstObjectByType<LocalizedFontManager>()?.ApplyFonts(rewardPopup.transform);
        }
    }

    void CloseRewards()
    {
        if (serverRewardView != null)
        {
            Destroy(serverRewardView);
            serverRewardView = null;
        }
        if (rewardPopup == null)
            return;
        Destroy(rewardPopup);
        rewardPopup = null;
    }

    static void BindButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null)
            return;
        // The copied stage back button has a persistent lobby callback.
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(action);
    }

    static void SetText(TMP_Text label, string value)
    {
        if (label != null)
            label.text = value;
    }

    void OpenRanking()
    {
        if (page == null || rankingPage == null || rankingClient == null)
            return;
        CloseRanking();
        rankingPopup = rankingPage.gameObject;
        rankingPopup.transform.SetAsLastSibling();
        if (!rankingPage.Show(rankingClient, session.Content, profileIconCatalog,
            CloseRanking, OpenRewards))
            CloseRanking();
        else
            FindFirstObjectByType<LocalizedFontManager>()?.ApplyFonts(rankingPopup.transform);
    }

    void CloseRanking()
    {
        if (rankingPopup == null)
            return;
        rankingPopup.SetActive(false);
        rankingPopup = null;
        if (page != null)
            UpdateLabels();
    }

    async void StartBossRun()
    {
        if (!PlayerContentGate.CanAccess(PlayerContentAccess.SeasonBoss))
        {
            PlayerContentGate.ShowLocked(PlayerContentAccess.SeasonBoss);
            return;
        }
        if (startingRun || rankingClient == null || !rankingClient.CanStart || session?.Phase != BossRunPhase.Preview) return;
        startingRun = true;
        int version = openVersion;
        string ownerIdentity = rankingClient.ConnectedIdentity;
        UpdateSeasonTimer();
        try
        {
            using var loadoutTransition = RemoteEconomyCoordinator.BeginLoadoutTransition();
            if (this == null || page == null || !page.activeInHierarchy || version != openVersion) return;
            GameStartSetupManager setup = FindStartSetup();
            if (setup == null)
                return;
            CloseRewards();
            CloseRanking();
            bool started = await setup.PrepareAndStartBossRunAsync(session, async token =>
            {
                if (rankingClient == null || ownerIdentity != rankingClient.ConnectedIdentity) return false;
                if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
                    await RemoteEconomyCoordinator.GetOrCreate().FlushLoadoutSaveAsync();
                token.ThrowIfCancellationRequested();
                return rankingClient != null && ownerIdentity == rankingClient.ConnectedIdentity
                    && await rankingClient.PrepareRunAsync(token);
            }, canBeginRun: () => rankingClient != null && ownerIdentity == rankingClient.ConnectedIdentity
                && rankingClient.CanBeginPreparedRun);
            if (!started && this != null && isActiveAndEnabled)
            {
                Open();
                ShowStartFailure();
            }
        }
        catch (OperationCanceledException)
        {
            if (this != null && page != null && page.activeInHierarchy)
            {
                session?.OpenPreview();
                UpdateLabels();
            }
        }
        catch (Exception exception)
        {
            if (this != null)
            {
                if (isActiveAndEnabled && page == null)
                    Open();
                ShowStartFailure();
                Debug.LogWarning($"[BossContentController] Start failed: {exception.Message}", this);
            }
        }
        finally
        {
            startingRun = false;
            if (this != null && page != null) UpdateSeasonTimer();
        }
    }

    void ShowStartFailure()
    {
        if (page == null) return;
        SetText(bossStageEntry.DamageHint, Localized(LocalizationSettings.SelectedLocale?.Identifier.Code,
            "도전을 시작하지 못했습니다. 시즌과 연결 상태를 확인한 후 다시 시도해 주세요",
            "Could not start. Check the season and your connection, then retry",
            "開始できませんでした。シーズンと接続を確認して再試行してください"));
    }

    GameStartSetupManager FindStartSetup()
    {
        GameStartSetupManager setup = FindFirstObjectByType<GameStartSetupManager>();
        if (setup == null)
        {
            StageManager stageManager = FindFirstObjectByType<StageManager>();
            if (stageManager == null)
            {
                Debug.LogWarning("[BossContentController] Stage manager is missing.", this);
                return null;
            }

            setup = stageManager.gameObject.AddComponent<GameStartSetupManager>();
        }

        return setup;
    }

    static string Localized(string locale, string korean, string english, string japanese)
    {
        if (locale != null && locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
            return korean;
        if (locale != null && locale.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
            return japanese;
        return english;
    }

    static string LocalizedSeasonLabel(string label, string locale)
    {
        const string englishPrefix = "SEASON ";
        if (string.IsNullOrEmpty(label) ||
            !label.StartsWith(englishPrefix, StringComparison.OrdinalIgnoreCase))
            return label;

        return Localized(locale, "시즌 ", englishPrefix, "シーズン ") +
            label.Substring(englishPrefix.Length);
    }
}
