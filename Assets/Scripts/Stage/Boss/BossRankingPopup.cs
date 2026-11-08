using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Binds the VerticalCasual Ranking_All panel to the current season.</summary>
public sealed class BossRankingPopup : MonoBehaviour
{
    [SerializeField] UserIcon profileIconPrefab;
    BossRankingClient client;
    PlayerPublicProfilePopup publicProfilePopup;
    BossContentConfig content;
    ProfileIcon iconCatalog;
    UserProfileData viewerProfile;
    Action close;
    Action showRewards;
    Transform listContent;
    RectTransform focusRow;
    TMP_Text statusLabel;
    TMP_Text seasonTimerLabel;
    Transform countryAttribution;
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
        if (publicProfilePopup != null) publicProfilePopup.Close();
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
                : ProjectSLocalization.RuntimeForLocale("ranking.checking_season", Locale));
    }

    string SeasonUnavailableMessage() => ProjectSLocalization.RuntimeForLocale("ranking.season_unavailable", Locale);

    void UpdateSeasonTimer()
    {
        nextSeasonTimerUpdateAt = Time.unscaledTime + 1f;
        if (seasonTimerLabel != null)
            seasonTimerLabel.text = BossSeasonCountdown.Format(
                client?.HasSeason == true ? client.CurrentSeason.endsAt : 0, client?.ServerNow ?? 0, Locale);
    }

    public bool Show(BossRankingClient rankingClient, BossContentConfig bossContent,
        ProfileIcon profileIcons,
        Action onClose, Action onRewards)
    {
        showRequested = true;
        gameObject.SetActive(true);
        if (Initialize(rankingClient, bossContent, profileIcons,
            onClose, onRewards))
            return true;
        gameObject.SetActive(false);
        return false;
    }

    public bool Initialize(BossRankingClient rankingClient, BossContentConfig bossContent,
        ProfileIcon profileIcons,
        Action onClose, Action onRewards)
    {
        if (client != null) client.SeasonChanged -= HandleSeasonChanged;
        client = rankingClient;
        if (client != null) client.SeasonChanged += HandleSeasonChanged;
        content = bossContent;
        iconCatalog = profileIcons;
        UserProfileManager profileManager = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        viewerProfile = profileManager != null ? profileManager.EnsureLoaded() : null;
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
                UiTextStyle.SetRole(statusLabel, UiTextRole.Body);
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
        EnsureCountryAttribution();

        SetText(transform.Find("Text_Title"), ProjectSLocalization.RuntimeForLocale("ranking.title", Locale));
        seasonTimerLabel = transform.Find("Group_Timer/Text (TMP)")?.GetComponent<TMP_Text>();
        UpdateSeasonTimer();
        SetText(transform.Find("Top_TapMenu/Tap_Focus_Left/Text"),
            ProjectSLocalization.RuntimeForLocale("ranking.this_season", Locale));
        SetText(transform.Find("Top_TapMenu/Tap_Right/Text"),
            ProjectSLocalization.RuntimeForLocale("ranking.rewards", Locale));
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
        ShowMessage(ProjectSLocalization.RuntimeForLocale("ranking.loading", Locale));
        if (client == null || !client.IsConnected)
        {
            isRefreshing = false;
            ShowMessage(ProjectSLocalization.RuntimeForLocale("ranking.connect", Locale));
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
                ShowMessage(ProjectSLocalization.RuntimeForLocale("ranking.empty", Locale));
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
            if (countryAttribution != null) countryAttribution.SetAsLastSibling();
            LayoutRebuilder.ForceRebuildLayoutImmediate(listContent as RectTransform);
        }
        catch (Exception exception)
        {
            if (this == null || !isActiveAndEnabled || version != refreshVersion)
                return;
            Debug.LogWarning($"[BossRanking] Could not load ranking: {exception.Message}", this);
            ShowMessage(client?.IsSeasonUnavailable == true ? SeasonUnavailableMessage()
                : ProjectSLocalization.RuntimeForLocale("ranking.failed", Locale));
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

    void EnsureCountryAttribution()
    {
        countryAttribution = listContent.Find("CountryAttribution");
        if (countryAttribution != null) return;
        TMP_Text source = rankRows[0].Find("Text_Name")?.GetComponent<TMP_Text>();
        if (source == null) return;
        TMP_Text label = Instantiate(source, listContent);
        label.name = "CountryAttribution";
        label.text = "IP Geolocation by DB-IP";
        label.fontSize = 20f;
        label.enableAutoSizing = false;
        label.fontStyle = FontStyles.Normal;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(1f, 1f, 1f, 0.65f);
        label.raycastTarget = true;
        UiTextStyle.SetRole(label, UiTextRole.Caption, 20f);
        LayoutElement layout = label.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = 44f;
        Button link = label.gameObject.AddComponent<Button>();
        link.targetGraphic = label;
        link.onClick.AddListener(() => Application.OpenURL("https://db-ip.com/"));
        countryAttribution = label.transform;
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
        SetText(row.Find("Text_Score"), entry.score.ToString("N0", ProjectSLocalization.CultureFor()));
        Image flag = row.Find("Icon_Flag")?.GetComponent<Image>();
        if (flag != null)
        {
            flag.sprite = BossCountryFlags.Get(entry.countryCode);
            flag.enabled = flag.sprite != null;
            flag.preserveAspect = true;
        }
        // The viewer's freshly selected profile can be ahead of the ranking cache/save response.
        string iconId = viewerProfile != null && !string.IsNullOrEmpty(viewerProfile.uid)
            && string.Equals(entry.playerId, viewerProfile.uid, StringComparison.Ordinal)
            ? viewerProfile.equippedProfileIconId : entry.profileIconId;
        BindProfile(row, iconId);
        TMP_Text nickname = row.Find("Text_Name")?.GetComponent<TMP_Text>();
        if (nickname != null) nickname.richText = false;
        var action = row.GetComponent<BossRankingRowProfileButton>()
            ?? row.gameObject.AddComponent<BossRankingRowProfileButton>();
        action.Bind(entry, OpenPublicProfile);
    }

    void OpenPublicProfile(BossRankingEntry entry)
    {
        if (publicProfilePopup == null)
        {
            var prefab = Resources.Load<PlayerPublicProfilePopup>(PlayerPublicProfilePopup.ResourcePath);
            if (prefab == null)
            {
                Debug.LogError("[PublicProfile] The public profile prefab is missing.", this);
                return;
            }
            publicProfilePopup = Instantiate(prefab, transform, false);
        }
        publicProfilePopup.Show(entry);
    }

    void BindProfile(Transform row, string iconId)
    {
        Transform placeholder = FindProfile(row);
        if (placeholder == null)
            return;
        placeholder.gameObject.SetActive(false);
        Transform existing = row.Find("UserProfileIcon");
        UserIcon profile = existing != null ? existing.GetComponent<UserIcon>() : null;
        ProfileIconDefinitionSO definition = iconCatalog != null ? iconCatalog.GetDefinitionById(iconId) : null;
        if (definition == null && iconCatalog != null)
            definition = iconCatalog.GetDefaultDefinition();
        if (definition == null || profileIconPrefab == null)
        {
            if (profile != null) profile.gameObject.SetActive(false);
            return;
        }
        if (profile == null)
        {
            profile = Instantiate(profileIconPrefab, row, false);
            profile.name = "UserProfileIcon";
            RectTransform source = (RectTransform)placeholder;
            RectTransform target = (RectTransform)profile.transform;
            target.anchorMin = source.anchorMin;
            target.anchorMax = source.anchorMax;
            target.pivot = source.pivot;
            target.anchoredPosition = source.anchoredPosition;
            // UserIcon contains fixed-size artwork. Scale the entire prefab so its
            // box and border keep the same proportions as the lobby profile.
            float fit = Mathf.Min(source.rect.width / Mathf.Max(1f, target.rect.width),
                source.rect.height / Mathf.Max(1f, target.rect.height));
            target.localScale = Vector3.Scale(source.localScale, new Vector3(fit, fit, 1f));
            target.SetSiblingIndex(placeholder.GetSiblingIndex());
            foreach (Transform child in profile.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = placeholder.gameObject.layer;
            foreach (Graphic graphic in profile.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;
        }
        profile.gameObject.SetActive(true);
        profile.SetDefinition(definition);
        profile.SetState(true, false, false);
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

}
