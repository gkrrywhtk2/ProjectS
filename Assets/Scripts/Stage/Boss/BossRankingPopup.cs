using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Binds the VerticalCasual Ranking_All panel to the current season.</summary>
public sealed class BossRankingPopup : MonoBehaviour
{
    BossRankingClient client;
    BossContentConfig content;
    ProfileIcon iconCatalog;
    Sprite koreanFlag;
    Sprite englishFlag;
    Sprite japaneseFlag;
    Action close;
    Action showRewards;
    Transform listContent;
    RectTransform focusRow;
    TMP_Text statusLabel;
    TMP_Text seasonTimerLabel;
    readonly System.Collections.Generic.List<RectTransform> rankRows = new();
    bool showRequested;
    int refreshVersion;
    float nextSeasonTimerUpdateAt;
    string displayedSeasonId;
    bool isRefreshing;
    double nextRankingRefreshAt;

    string Locale => LocalizationSettings.SelectedLocale?.Identifier.Code;

    void Awake()
    {
        // The scene instance can stay visible while its layout is edited.
        if (!showRequested)
            gameObject.SetActive(false);
    }

    void OnDisable()
    {
        refreshVersion++;
        isRefreshing = false;
        if (client != null) client.SeasonChanged -= HandleSeasonChanged;
    }

    void Update()
    {
        if (seasonTimerLabel != null && Time.unscaledTime >= nextSeasonTimerUpdateAt)
            UpdateSeasonTimer();
        if (!isRefreshing && Time.realtimeSinceStartupAsDouble >= nextRankingRefreshAt
            && client?.HasSeason == true && displayedSeasonId != client.CurrentSeason.seasonId)
            Refresh();
    }

    void HandleSeasonChanged()
    {
        displayedSeasonId = null;
        if (client?.HasSeason != true)
            ShowMessage(client?.IsSeasonUnavailable == true ? SeasonUnavailableMessage()
                : Localized("시즌 정보 확인 중…", "Checking season…", "シーズン確認中…"));
    }

    string SeasonUnavailableMessage() => Localized(
        "현재 시즌을 준비하고 있습니다. 잠시 후 다시 확인해 주세요.",
        "The season is being prepared. Please check again shortly.",
        "シーズンを準備しています。しばらくしてからご確認ください。");

    void UpdateSeasonTimer()
    {
        nextSeasonTimerUpdateAt = Time.unscaledTime + 1f;
        if (seasonTimerLabel != null)
            seasonTimerLabel.text = BossSeasonCountdown.Format(
                client?.HasSeason == true ? client.CurrentSeason.endsAt : 0, client?.ServerNow ?? 0, Locale);
    }

    public bool Show(BossRankingClient rankingClient, BossContentConfig bossContent,
        ProfileIcon profileIcons, Sprite ko, Sprite en, Sprite ja,
        Action onClose, Action onRewards)
    {
        showRequested = true;
        gameObject.SetActive(true);
        if (Initialize(rankingClient, bossContent, profileIcons, ko, en, ja,
            onClose, onRewards))
            return true;
        gameObject.SetActive(false);
        return false;
    }

    public bool Initialize(BossRankingClient rankingClient, BossContentConfig bossContent,
        ProfileIcon profileIcons, Sprite ko, Sprite en, Sprite ja,
        Action onClose, Action onRewards)
    {
        if (client != null) client.SeasonChanged -= HandleSeasonChanged;
        client = rankingClient;
        if (client != null) client.SeasonChanged += HandleSeasonChanged;
        content = bossContent;
        iconCatalog = profileIcons;
        koreanFlag = ko;
        englishFlag = en;
        japaneseFlag = ja;
        close = onClose;
        showRewards = onRewards;
        listContent = transform.Find("ScrollRect/Viewport/Content");
        if (listContent == null)
            return false;

        rankRows.Clear();
        focusRow = listContent.Find("List_Focus") as RectTransform;
        for (int index = 1; index <= 9; index++)
        {
            RectTransform row = listContent.Find($"List ({index})") as RectTransform;
            if (row == null)
                return false;
            rankRows.Add(row);
            row.gameObject.SetActive(false);
        }
        foreach (Transform child in listContent)
            if (child.name.StartsWith("BossRankRow_", StringComparison.Ordinal)
                && child is RectTransform row)
                rankRows.Add(row);
        if (focusRow != null)
            focusRow.gameObject.SetActive(false);

        statusLabel = listContent.Find("BossRankingStatus")?.GetComponent<TMP_Text>();
        if (statusLabel == null)
        {
            TMP_Text messageStyle = rankRows[0].Find("Text_Name")?.GetComponent<TMP_Text>();
            if (messageStyle != null)
            {
                statusLabel = Instantiate(messageStyle, listContent);
                statusLabel.name = "BossRankingStatus";
                RectTransform rect = statusLabel.rectTransform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = new Vector2(-40f, 140f);
                statusLabel.alignment = TextAlignmentOptions.Center;
                statusLabel.textWrappingMode = TextWrappingModes.Normal;
                LayoutElement element = statusLabel.gameObject.AddComponent<LayoutElement>();
                element.preferredHeight = 140f;
            }
        }
        if (statusLabel != null)
            statusLabel.gameObject.SetActive(false);

        SetText(transform.Find("Text_Title"), Localized("보스 랭킹", "BOSS RANKING", "ボス順位"));
        seasonTimerLabel = transform.Find("Group_Timer/Text (TMP)")?.GetComponent<TMP_Text>();
        UpdateSeasonTimer();
        SetText(transform.Find("Top_TapMenu/Tap_Focus_Left/Text"),
            Localized("이번 시즌", "THIS SEASON", "今シーズン"));
        SetText(transform.Find("Top_TapMenu/Tap_Right/Text"),
            Localized("보상", "REWARDS", "報酬"));
        Transform infoBubble = transform.Find("Button_Info/Bubble");
        if (infoBubble != null)
            infoBubble.gameObject.SetActive(false);
        BindButton(transform.Find("Button_Info"), showRewards);
        BindButton(transform.Find("Button_Back"), close);
        BindButton(transform.Find("Top_TapMenu/Tap_Right"), showRewards);
        BindButton(transform.Find("Top_TapMenu/Tap_Focus_Left"), () => Refresh(forceRefresh: true));
        Refresh();
        return true;
    }

    async void Refresh(bool forceRefresh = false)
    {
        int version = ++refreshVersion;
        isRefreshing = true;
        nextRankingRefreshAt = Time.realtimeSinceStartupAsDouble + 10;
        ShowMessage(Localized("랭킹 불러오는 중…", "Loading ranking…", "順位を読み込み中…"));
        if (client == null || !client.IsConnected)
        {
            isRefreshing = false;
            ShowMessage(Localized("서버 연결 후 랭킹을 볼 수 있습니다.",
                "Connect to view the ranking.", "接続すると順位を確認できます。"));
            return;
        }
        try
        {
            BossRankingResponse response = await client.LoadCurrentRankingAsync(forceRefresh);
            if (this == null || !isActiveAndEnabled || version != refreshVersion || response == null)
                return;
            displayedSeasonId = response.seasonId;
            if (response.entries == null || response.entries.Length == 0)
            {
                ShowMessage(Localized("아직 기록이 없습니다. 첫 도전을 시작하세요!",
                    "No scores yet. Be the first to challenge!",
                    "まだ記録がありません。最初に挑戦しましょう！"));
                return;
            }
            if (statusLabel != null) statusLabel.gameObject.SetActive(false);
            if (focusRow != null)
            {
                focusRow.gameObject.SetActive(response.myEntry != null);
                if (response.myEntry != null)
                    BindRow(focusRow, response.myEntry);
            }
            for (int index = 0; index < response.entries.Length; index++)
            {
                RectTransform row = GetRankRow(index);
                row.gameObject.SetActive(true);
                BindRow(row, response.entries[index]);
            }
            for (int index = response.entries.Length; index < rankRows.Count; index++)
                rankRows[index].gameObject.SetActive(false);
            LayoutRebuilder.ForceRebuildLayoutImmediate(listContent as RectTransform);
        }
        catch (Exception exception)
        {
            if (this == null || !isActiveAndEnabled || version != refreshVersion)
                return;
            Debug.LogWarning($"[BossRanking] Could not load ranking: {exception.Message}", this);
            ShowMessage(client?.IsSeasonUnavailable == true ? SeasonUnavailableMessage()
                : Localized("랭킹을 불러오지 못했습니다. 탭을 눌러 다시 시도하세요.",
                "Could not load ranking. Tap the tab to retry.",
                "読み込みに失敗しました。タブを押して再試行してください。"));
        }
        finally
        {
            if (version == refreshVersion) isRefreshing = false;
        }
    }

    RectTransform GetRankRow(int index)
    {
        while (index >= rankRows.Count)
        {
            RectTransform source = rankRows[3];
            RectTransform clone = Instantiate(source, listContent);
            clone.name = $"BossRankRow_{rankRows.Count + 1}";
            rankRows.Add(clone);
        }
        return rankRows[index];
    }

    void ShowMessage(string message)
    {
        if (focusRow != null)
            focusRow.gameObject.SetActive(false);
        for (int index = 0; index < rankRows.Count; index++)
            rankRows[index].gameObject.SetActive(false);
        if (statusLabel != null)
        {
            statusLabel.gameObject.SetActive(true);
            statusLabel.text = message;
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate(listContent as RectTransform);
    }

    void BindRow(Transform row, BossRankingEntry entry)
    {
        if (entry == null)
            return;
        SetText(row.Find("Text_Rank"), entry.rank.ToString());
        Image medal = row.Find("Icon_Medal")?.GetComponent<Image>();
        if (medal != null)
            medal.enabled = entry.rank >= 1 && entry.rank <= 3;
        SetText(row.Find("Text_Name"), string.IsNullOrWhiteSpace(entry.displayName)
            ? "Player" : entry.displayName);
        SetText(row.Find("Text_Score"), entry.score.ToString("N0"));
        Image flag = row.Find("Icon_Flag")?.GetComponent<Image>();
        if (flag != null)
        {
            flag.sprite = entry.languageCode switch
            {
                "ko" => koreanFlag,
                "ja" => japaneseFlag,
                _ => englishFlag
            };
            flag.enabled = flag.sprite != null;
            flag.preserveAspect = true;
        }
        BindProfile(row, entry.profileIconId);
    }

    void BindProfile(Transform row, string iconId)
    {
        Transform profile = FindProfile(row);
        if (profile == null)
            return;
        ProfileIconDefinitionSO definition = iconCatalog?.GetDefinitionById(iconId)
            ?? iconCatalog?.GetDefaultDefinition();
        if (definition == null)
        {
            profile.gameObject.SetActive(false);
            return;
        }
        profile.gameObject.SetActive(true);
        ApplyImage(profile.GetComponent<Image>(), definition.MainColor, definition.MainColorTint);
        ApplyImage(profile.Find("BgMask")?.GetComponent<Image>(),
            definition.MainIcon, definition.MainIconTint);
        ApplyImage(profile.Find("Border")?.GetComponent<Image>(),
            definition.Border, definition.BorderTint);
    }

    static void ApplyImage(Image image, Sprite sprite, Color tint)
    {
        if (image == null) return;
        image.sprite = sprite;
        image.color = tint;
        image.preserveAspect = true;
        image.raycastTarget = false;
    }

    static Transform FindProfile(Transform row)
    {
        foreach (Transform child in row)
            if (child.name.StartsWith("Profile_", StringComparison.Ordinal))
                return child;
        return null;
    }

    static void SetText(Transform target, string value)
    {
        TMP_Text label = target?.GetComponent<TMP_Text>();
        if (label == null) return;
        label.text = value;
    }

    static void BindButton(Transform target, Action action)
    {
        Button button = target?.GetComponent<Button>();
        if (button == null || action == null) return;
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(() => action());
    }

    string Localized(string ko, string en, string ja) => Locale switch
    {
        "ko" => ko,
        "ja" => ja,
        _ => en
    };
}
