#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

public sealed class SeasonBossHudTests
{
    sealed class Tables : ITableProvider
    {
        public AsyncOperationHandle<T> ProvideTableAsync<T>(string tableName, Locale locale) where T : LocalizationTable =>
            Addressables.ResourceManager.CreateCompletedOperation(AssetDatabase.LoadAssetAtPath<T>(
                "Assets/_Locale/Tables/" + tableName + "_" + locale.Identifier.Code + ".asset"), null);
    }

    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> created = new();
    Locale previousLocale;
    ITableProvider previousProvider;
    GameObject root;
    InGameTopSlider hud;
    GameTimeManager clock;
    BossRunSession session;
    StageSpawnProfile seasonProfile;
    GameObject pauseButton;
    TMP_Text authoredScore;

    [SetUp]
    public void SetUp()
    {
        previousLocale = LocalizationSettings.SelectedLocale;
        previousProvider = LocalizationSettings.StringDatabase.TableProvider;
        LocalizationSettings.StringDatabase.TableProvider = new Tables();
        SelectLocale("en");
        root = Track(new GameObject("TOP_Slider", typeof(RectTransform), typeof(Canvas)));
        root.SetActive(false);
        ((RectTransform)root.transform).sizeDelta = new Vector2(1000f, 120f);
        hud = root.AddComponent<InGameTopSlider>();
        hud.stage_Name = Label("Stage Title");
        hud.lv = Label("Hero Level");
        hud.lv.text = "4/20";
        hud.game_Timer = Label("Elapsed Time");
        hud.exp_Slider = Child("XP", typeof(Slider)).GetComponent<Slider>();
        hud.bossTime_Slider = Child("Ordinary Boss Timer", typeof(Slider)).GetComponent<Slider>();
        Set(hud, "bossTimeRemainingText", Label("Ordinary Boss Remaining"));
        authoredScore = Label("SeasonBossScoreRow");
        authoredScore.alignment = TextAlignmentOptions.Center;
        authoredScore.fontSize = 40f;
        authoredScore.enableAutoSizing = true;
        authoredScore.fontSizeMin = 22f;
        authoredScore.fontSizeMax = 40f;
        authoredScore.textWrappingMode = TextWrappingModes.NoWrap;
        authoredScore.overflowMode = TextOverflowModes.Overflow;
        authoredScore.raycastTarget = false;
        RectTransform scoreRect = authoredScore.rectTransform;
        scoreRect.anchorMin = Vector2.zero;
        scoreRect.anchorMax = new Vector2(1f, 0f);
        scoreRect.pivot = new Vector2(0.5f, 1f);
        scoreRect.anchoredPosition = new Vector2(0f, -12f);
        scoreRect.sizeDelta = new Vector2(-32f, 64f);
        Set(hud, "bossScoreText", authoredScore);
        pauseButton = Child("Pause", typeof(Button));
        clock = root.AddComponent<GameTimeManager>();
        Set(hud, "gameTimeManager", clock);

        seasonProfile = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(seasonProfile, "localOnlyResult", true);
        Set(seasonProfile, "playMode", StagePlayMode.TimedSurvival);
        Set(seasonProfile, "targetDurationSeconds", 180f);
        BossContentConfig content = Track(ScriptableObject.CreateInstance<BossContentConfig>());
        Set(content, "combatProfile", seasonProfile);
        Set(content, "seasonLabel", "SEASON 01");
        Set(content, "durationSeconds", 180f);
        GameObject sessionRoot = Track(new GameObject("Season Session"));
        sessionRoot.SetActive(false);
        session = sessionRoot.AddComponent<BossRunSession>();
        Set(session, "content", content);
        session.ConfigureSeason("season-01", "dev", "hud-tests");
        session.OpenPreview();
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null)
                Object.DestroyImmediate(created[i]);
        created.Clear();
        LocalizationSettings.StringDatabase.TableProvider = previousProvider;
        LocalizationSettings.SelectedLocale = previousLocale;
        Time.timeScale = 1f;
    }

    [Test]
    public void SeasonPreparationKeepsOriginalWidgetsAndUsesTheAuthoredScoreRowBelowTheTopBar()
    {
        int childCount = root.transform.childCount;
        SetAutoProperty(session, "CurrentScore", 1234567L);
        SetAutoProperty(session, "Phase", BossRunPhase.Preparing);
        hud.ApplyStage(null, seasonProfile);

        Assert.That(hud.stage_Name.text, Is.EqualTo("SEASON BOSS · SEASON 01"));
        Assert.That(hud.stage_Name.gameObject.activeSelf, Is.True);
        Assert.That(hud.lv.gameObject.activeSelf, Is.True);
        Assert.That(hud.exp_Slider.gameObject.activeSelf, Is.True);
        Assert.That(pauseButton.activeSelf, Is.True);
        Assert.That(hud.game_Timer.gameObject.activeSelf, Is.True);
        Assert.That(hud.game_Timer.text, Is.EqualTo("03:00"));
        Assert.That(hud.bossTime_Slider.gameObject.activeSelf, Is.False);
        Assert.That(ScoreRow.text, Is.EqualTo("CURRENT SCORE  0"));
        Assert.That(ScoreRow.raycastTarget, Is.False);
        Assert.That(ScoreRow, Is.SameAs(authoredScore));
        Assert.That(new SerializedObject(hud).FindProperty("bossScoreText").objectReferenceValue, Is.SameAs(authoredScore));
        Assert.That(root.transform.childCount, Is.EqualTo(childCount));
        Assert.That(root.transform.Find("BossCombatHUD"), Is.Null);

        Vector3[] topCorners = new Vector3[4];
        Vector3[] scoreCorners = new Vector3[4];
        ((RectTransform)root.transform).GetWorldCorners(topCorners);
        ScoreRow.rectTransform.GetWorldCorners(scoreCorners);
        Assert.That(scoreCorners[1].y, Is.LessThan(topCorners[0].y));
        Assert.That((scoreCorners[0].x + scoreCorners[3].x) / 2f,
            Is.EqualTo((topCorners[0].x + topCorners[3].x) / 2f).Within(0.01f));

        hud.ShowBossTimer(180f);
        Assert.That(hud.exp_Slider.gameObject.activeSelf, Is.True);
        Assert.That(hud.game_Timer.gameObject.activeSelf, Is.True);
        Assert.That(hud.bossTime_Slider.gameObject.activeSelf, Is.False);
        Set(clock, "elapsedSeconds", 180f);
        hud.Refresh();
        Assert.That(hud.game_Timer.text, Is.EqualTo("00:00"));
    }

    [Test]
    public void SeasonCountdownKeepsPositiveFractionsRoundsUpAndClampsAtZero()
    {
        hud.ApplyStage(null, seasonProfile);
        Assert.That(hud.game_Timer.text, Is.EqualTo("03:00"));
        Set(clock, "elapsedSeconds", 0.1f);
        Invoke(hud, "Update");
        Assert.That(hud.game_Timer.text, Is.EqualTo("03:00"));
        Set(clock, "elapsedSeconds", 1f);
        Invoke(hud, "Update");
        Assert.That(hud.game_Timer.text, Is.EqualTo("02:59"));
        Set(clock, "elapsedSeconds", 179.99f);
        Invoke(hud, "Update");
        Assert.That(hud.game_Timer.text, Is.EqualTo("00:01"));
        Time.timeScale = 0f;
        Invoke(hud, "Update");
        Invoke(hud, "Update");
        Assert.That(hud.game_Timer.text, Is.EqualTo("00:01"), "Paused game time leaves the countdown unchanged.");
        Set(clock, "elapsedSeconds", 180f);
        Invoke(hud, "Update");
        Assert.That(hud.game_Timer.text, Is.EqualTo("00:00"));
        Set(clock, "elapsedSeconds", 181.5f);
        Invoke(hud, "Update");
        Assert.That(hud.game_Timer.text, Is.EqualTo("00:00"));
    }

    [Test]
    public void SharedTimerLabelHasOneActiveHudWriterAndStandaloneClocksKeepElapsedText()
    {
        Set(clock, "timeText", hud.game_Timer);
        hud.ApplyStage(null, seasonProfile);
        root.SetActive(true);
        Set(clock, "elapsedSeconds", 61.25f);
        hud.Refresh();
        Assert.That(hud.game_Timer.text, Is.EqualTo("01:59"));
        Invoke(clock, "RefreshTimeText");
        Assert.That(hud.game_Timer.text, Is.EqualTo("01:59"), "The clock cannot overwrite its active HUD countdown.");

        Set(clock, "elapsedSeconds", 62.25f);
        Invoke(clock, "RefreshTimeText");
        Invoke(hud, "Update");
        Assert.That(hud.game_Timer.text, Is.EqualTo("01:58"), "Reversing the Update order keeps the countdown.");

        hud.enabled = false;
        Set(clock, "elapsedSeconds", 63.25f);
        Invoke(clock, "RefreshTimeText");
        Assert.That(hud.game_Timer.text, Is.EqualTo("01:03"), "A disabled HUD does not take ownership from the clock.");

        GameObject standaloneRoot = Track(new GameObject("Standalone Timer", typeof(RectTransform)));
        standaloneRoot.SetActive(false);
        TMP_Text standaloneText = standaloneRoot.AddComponent<TextMeshProUGUI>();
        Set(clock, "timeText", standaloneText);
        Set(clock, "elapsedSeconds", 64.25f);
        Invoke(clock, "RefreshTimeText");
        Assert.That(standaloneText.text, Is.EqualTo("01:04"));
    }

    [Test]
    public void HudRefreshPreservesDesignerLayoutTypographyAndColorAndCanBindAnExistingChild()
    {
        authoredScore.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/FontDownload/KR/Cafe24Ssurround-v2.asset");
        authoredScore.fontSize = 37f;
        authoredScore.enableAutoSizing = false;
        authoredScore.fontSizeMin = 17f;
        authoredScore.fontSizeMax = 43f;
        authoredScore.color = new Color(0.3f, 0.5f, 0.7f, 0.8f);
        authoredScore.alignment = TextAlignmentOptions.Left;
        authoredScore.rectTransform.anchoredPosition = new Vector2(18f, -31f);
        authoredScore.rectTransform.sizeDelta = new Vector2(-72f, 81f);
        TMP_FontAsset chosenFont = authoredScore.font;
        Set(hud, "bossScoreText", null);
        int childCount = root.transform.childCount;
        hud.ApplyStage(null, seasonProfile);
        hud.Refresh();
        SelectLocale("ja");
        Invoke(hud, "HandleLocaleChanged", LocalizationSettings.SelectedLocale);

        Assert.That(Get<TMP_Text>(hud, "bossScoreText"), Is.SameAs(authoredScore));
        Assert.That(root.transform.childCount, Is.EqualTo(childCount));
        Assert.That(authoredScore.font, Is.SameAs(chosenFont));
        Assert.That(authoredScore.fontSize, Is.EqualTo(37f));
        Assert.That(authoredScore.enableAutoSizing, Is.False);
        Assert.That(authoredScore.fontSizeMin, Is.EqualTo(17f));
        Assert.That(authoredScore.fontSizeMax, Is.EqualTo(43f));
        Assert.That(authoredScore.color, Is.EqualTo(new Color(0.3f, 0.5f, 0.7f, 0.8f)));
        Assert.That(authoredScore.alignment, Is.EqualTo(TextAlignmentOptions.Left));
        Assert.That(authoredScore.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(18f, -31f)));
        Assert.That(authoredScore.rectTransform.sizeDelta, Is.EqualTo(new Vector2(-72f, 81f)));
    }

    [Test]
    public void MissingAuthoredScoreRowDoesNotCreateRuntimeUi()
    {
        Object.DestroyImmediate(authoredScore.gameObject);
        Set(hud, "bossScoreText", null);
        int childCount = root.transform.childCount;
        hud.ApplyStage(null, seasonProfile);
        hud.Refresh();
        Assert.That(root.transform.Find("SeasonBossScoreRow"), Is.Null);
        Assert.That(root.transform.childCount, Is.EqualTo(childCount));
        Assert.That(hud.stage_Name.text, Is.EqualTo("SEASON BOSS · SEASON 01"));
        Assert.That(hud.game_Timer.text, Is.EqualTo("03:00"));
    }

    [Test]
    public void ScoreRowRequiresTheExactSeasonProfileAndAnActiveSessionPhase()
    {
        hud.ApplyStage(null, seasonProfile);
        Assert.That(ScoreRow.gameObject.activeSelf, Is.True);
        StageSpawnProfile unrelatedLocalStage = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(unrelatedLocalStage, "localOnlyResult", true);
        hud.ApplyStage(null, unrelatedLocalStage);
        Assert.That(ScoreRow.gameObject.activeSelf, Is.False);
        Assert.That(hud.game_Timer.gameObject.activeSelf, Is.True);

        hud.ApplyStage(null, seasonProfile);
        session.ClosePreview();
        Invoke(hud, "Update");
        Assert.That(ScoreRow.gameObject.activeSelf, Is.False);
        session.OpenPreview();
        Invoke(hud, "Update");
        Assert.That(ScoreRow.gameObject.activeSelf, Is.True);

        SetAutoProperty(session, "Phase", BossRunPhase.Running);
        SetAutoProperty(session, "CurrentScore", 1234567L);
        Invoke(hud, "Update");
        Assert.That(ScoreRow.text, Is.EqualTo("CURRENT SCORE  1,234,567"));
        SetAutoProperty(session, "Phase", BossRunPhase.Finished);
        Invoke(hud, "Update");
        Assert.That(ScoreRow.text, Is.EqualTo("CURRENT SCORE  1,234,567"));
    }

    [Test]
    public void DedicatedScorePanelDisplaysOnlyTheCurrentNumberAndHidesTheLegacyRow()
    {
        var panel = BindDedicatedScorePanel();
        panel.score.fontSize = 47f;
        panel.score.enableAutoSizing = false;
        panel.score.color = Color.cyan;
        panel.score.rectTransform.anchoredPosition = new Vector2(17f, -9f);
        SetAutoProperty(session, "Phase", BossRunPhase.Preparing);
        SetAutoProperty(session, "CurrentScore", 1234567L);

        hud.ApplyStage(null, seasonProfile);

        Assert.That(Get<GameObject>(hud, "bossScoreRoot"), Is.SameAs(panel.root));
        Assert.That(Get<TMP_Text>(hud, "bossScoreText"), Is.SameAs(panel.score));
        Assert.That(panel.root.activeInHierarchy, Is.True);
        Assert.That(panel.score.text, Is.EqualTo("0"));
        Assert.That(authoredScore.gameObject.activeSelf, Is.False,
            "Binding the dedicated panel must remove the old score row from view.");

        SetAutoProperty(session, "Phase", BossRunPhase.Running);
        foreach (string code in new[] { "ko", "ja", "en" })
        {
            SelectLocale(code);
            hud.Refresh();
            Assert.That(panel.score.text, Is.EqualTo("1,234,567"), "The icon panel contains the number without a localized prefix.");
            Assert.That(authoredScore.gameObject.activeSelf, Is.False);
        }
        SetAutoProperty(session, "CurrentScore", 9876543L);
        Invoke(hud, "Update");
        Assert.That(panel.score.text, Is.EqualTo("9,876,543"));
        Assert.That(panel.score.fontSize, Is.EqualTo(47f));
        Assert.That(panel.score.enableAutoSizing, Is.False);
        Assert.That(panel.score.color, Is.EqualTo(Color.cyan));
        Assert.That(panel.score.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(17f, -9f)));
    }

    [Test]
    public void DedicatedScorePanelHidesItsBackgroundAndIconOutsideTheMatchingBossRun()
    {
        var panel = BindDedicatedScorePanel();
        hud.ApplyStage(null, seasonProfile);
        Assert.That(panel.root.activeInHierarchy, Is.True);
        Assert.That(panel.root.GetComponent<Image>().isActiveAndEnabled, Is.True);
        Assert.That(panel.icon.activeInHierarchy, Is.True);

        StageSpawnProfile ordinary = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(ordinary, "localOnlyResult", true);
        hud.ApplyStage(null, ordinary);
        Assert.That(panel.root.activeSelf, Is.False);
        Assert.That(panel.root.GetComponent<Image>().isActiveAndEnabled, Is.False);
        Assert.That(panel.icon.activeInHierarchy, Is.False);
        Assert.That(panel.score.gameObject.activeInHierarchy, Is.False);
        Assert.That(authoredScore.gameObject.activeSelf, Is.False);

        hud.ApplyStage(null, seasonProfile);
        Assert.That(panel.root.activeInHierarchy, Is.True);
        session.ClosePreview();
        Invoke(hud, "Update");
        Assert.That(panel.root.activeSelf, Is.False);
        Assert.That(panel.icon.activeInHierarchy, Is.False);
        Assert.That(panel.root.GetComponent<Image>().isActiveAndEnabled, Is.False);
        session.OpenPreview();
        Invoke(hud, "Update");
        Assert.That(panel.root.activeInHierarchy, Is.True);
        Assert.That(panel.icon.activeInHierarchy, Is.True);
        Assert.That(panel.score.text, Is.EqualTo("0"));
    }

    [Test]
    public void DedicatedScorePanelKeepsTheFinishedScoreAndStartsANewAttemptAtZero()
    {
        var panel = BindDedicatedScorePanel();
        SetAutoProperty(session, "Phase", BossRunPhase.Running);
        SetAutoProperty(session, "CurrentScore", 1234567L);
        hud.ApplyStage(null, seasonProfile);
        SetAutoProperty(session, "Phase", BossRunPhase.Finished);
        Invoke(hud, "Update");
        Assert.That(panel.root.activeInHierarchy, Is.True);
        Assert.That(panel.score.text, Is.EqualTo("1,234,567"));

        session.ResetToIdle();
        Invoke(hud, "Update");
        Assert.That(panel.root.activeSelf, Is.False);
        session.OpenPreview();
        SetAutoProperty(session, "CurrentScore", 9876543L);
        Invoke(hud, "Update");
        Assert.That(panel.root.activeInHierarchy, Is.True);
        Assert.That(panel.score.text, Is.EqualTo("0"));
        SetAutoProperty(session, "Phase", BossRunPhase.Preparing);
        Invoke(hud, "Update");
        Assert.That(panel.score.text, Is.EqualTo("0"));
        Assert.That(authoredScore.gameObject.activeSelf, Is.False);
    }

    [Test]
    public void LocaleRefreshTranslatesBothTitleAndScoreWithoutChangingTheScore()
    {
        SetAutoProperty(session, "Phase", BossRunPhase.Running);
        SetAutoProperty(session, "CurrentScore", 1234567L);
        hud.ApplyStage(null, seasonProfile);
        string[] codes = { "ko", "ja", "en" };
        string[] titles = { "시즌 보스 · 시즌 01", "シーズンボス · シーズン 01", "SEASON BOSS · SEASON 01" };
        string[] scores = { "현재 점수  1,234,567", "現在スコア  1,234,567", "CURRENT SCORE  1,234,567" };
        for (int i = 0; i < codes.Length; i++)
        {
            SelectLocale(codes[i]);
            Invoke(hud, "HandleLocaleChanged", LocalizationSettings.SelectedLocale);
            Assert.That(hud.stage_Name.text, Is.EqualTo(titles[i]));
            Assert.That(ScoreRow.text, Is.EqualTo(scores[i]));
            StringTable table = AssetDatabase.LoadAssetAtPath<StringTable>("Assets/_Locale/Tables/Stage_" + codes[i] + ".asset");
            Assert.That(table.GetEntry("boss.hud.title")?.IsSmart, Is.True);
            Assert.That(table.GetEntry("boss.hud.score")?.IsSmart, Is.True);
        }

        SetAutoProperty(session, "CurrentScore", 9999999999999L);
        Invoke(hud, "Update");
        hud.enabled = false;
        clock.enabled = false;
        root.SetActive(true);
        ScoreRow.ForceMeshUpdate(true, true);
        Assert.That(ScoreRow.text, Is.EqualTo("CURRENT SCORE  9,999,999,999,999"));
        Assert.That(ScoreRow.textInfo.lineCount, Is.EqualTo(1));
        Assert.That(ScoreRow.renderedWidth, Is.LessThanOrEqualTo(ScoreRow.rectTransform.rect.width + 0.1f));
    }

    [Test]
    public void MatchedServerSequenceWinsAndFallbackSeasonNumbersRemainPadded()
    {
        BossRankingClient ranking = session.gameObject.AddComponent<BossRankingClient>();
        SetAutoProperty(ranking, "CurrentSeason", new BossSeasonResponse { seasonId = "season-01", sequence = 7 });
        hud.ApplyStage(null, seasonProfile);
        Assert.That(hud.stage_Name.text, Is.EqualTo("SEASON BOSS · SEASON 07"));

        SetAutoProperty(ranking, "CurrentSeason", new BossSeasonResponse { seasonId = "season-99", sequence = 99 });
        hud.Refresh();
        Assert.That(hud.stage_Name.text, Is.EqualTo("SEASON BOSS · SEASON 01"));
        session.ConfigureSeason("unknown-season", "dev", "hud-tests");
        hud.Refresh();
        Assert.That(hud.stage_Name.text, Is.EqualTo("SEASON BOSS · SEASON 01"));
    }

    [Test]
    public void LeavingSeasonRestoresNormalTitleAndOrdinaryBossTimerBehavior()
    {
        hud.ApplyStage(null, seasonProfile);
        StageSpawnProfile normal = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(normal, "stageLevel", 2);
        GameObject stageRoot = Track(new GameObject("Normal Stage"));
        stageRoot.SetActive(false);
        StageScript stage = stageRoot.AddComponent<StageScript>();
        Set(stage, "stageName", "Desert");
        hud.ApplyStage(stage, normal);
        Assert.That(ScoreRow.gameObject.activeSelf, Is.False);
        Assert.That(hud.stage_Name.text, Is.EqualTo("Desert Lv2"));
        Assert.That(hud.exp_Slider.gameObject.activeSelf, Is.True);
        Assert.That(hud.game_Timer.gameObject.activeSelf, Is.True);
        Set(clock, "elapsedSeconds", 73.9f);
        hud.Refresh();
        Assert.That(hud.game_Timer.text, Is.EqualTo("01:13"), "Normal stages keep their elapsed timer.");

        hud.ShowBossTimer(45f);
        hud.UpdateBossTimer(12.5f, 45f);
        Assert.That(hud.bossTime_Slider.gameObject.activeSelf, Is.True);
        Assert.That(hud.exp_Slider.gameObject.activeSelf, Is.False);
        Assert.That(hud.game_Timer.gameObject.activeSelf, Is.False);
        Assert.That(hud.stage_Name.gameObject.activeSelf, Is.True);
        Assert.That(Get<TMP_Text>(hud, "bossTimeRemainingText").text, Is.EqualTo("12:50"));
        hud.HideBossTimer();
        Assert.That(hud.bossTime_Slider.gameObject.activeSelf, Is.False);
        Assert.That(hud.exp_Slider.gameObject.activeSelf, Is.True);
        Assert.That(hud.game_Timer.gameObject.activeSelf, Is.True);
        Assert.That(hud.stage_Name.text, Is.EqualTo("Desert Lv2"));
        Assert.That(ScoreRow.gameObject.activeSelf, Is.False);
    }

    (GameObject root, TMP_Text score, GameObject icon) BindDedicatedScorePanel()
    {
        GameObject canvas = Track(new GameObject("InGameCanvas", typeof(RectTransform), typeof(Canvas)));
        root.transform.SetParent(canvas.transform, false);
        GameObject panel = new("BossScore", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvas.transform, false);
        GameObject icon = new("Score Icon", typeof(RectTransform), typeof(Image));
        icon.transform.SetParent(panel.transform, false);
        GameObject number = new("Text (TMP)", typeof(RectTransform), typeof(TextMeshProUGUI));
        number.transform.SetParent(panel.transform, false);
        TMP_Text score = number.GetComponent<TMP_Text>();
        score.font = authoredScore.font;
        score.raycastTarget = false;
        panel.SetActive(false);
        Set(hud, "bossScoreRoot", panel);
        Set(hud, "bossScoreText", score);
        return (panel, score, icon);
    }

    [Test]
    public void ScoreIncreasePopsOnlyTheNumberAndRestoresItsAuthoredScale()
    {
        var panel = BindDedicatedScorePanel();
        Vector3 baseline = new(0.8f, 0.9f, 1f);
        panel.score.transform.localScale = baseline;
        SetAutoProperty(session, "Phase", BossRunPhase.Running);
        hud.ApplyStage(null, seasonProfile);
        Assert.That(Get<float>(hud, "bossScorePopElapsed"), Is.LessThan(0f), "Initial binding is quiet.");
        SetAutoProperty(session, "CurrentScore", 14989L);
        Invoke(hud, "RefreshBossScoreIfNeeded");
        Invoke(hud, "AdvanceBossScorePop", 0.044f);
        Assert.That(panel.score.text, Is.EqualTo("14,989"));
        Assert.That(Vector3.Distance(panel.score.transform.localScale, baseline * 1.2f), Is.LessThan(0.001f));
        Assert.That(panel.root.transform.localScale, Is.EqualTo(Vector3.one));
        Invoke(hud, "AdvanceBossScorePop", 0.18f);
        Assert.That(panel.score.transform.localScale, Is.EqualTo(baseline));
    }

    [Test]
    public void RapidHitsUpdateTheNumberWithoutRestartingOrStackingThePulse()
    {
        var panel = BindDedicatedScorePanel();
        SetAutoProperty(session, "Phase", BossRunPhase.Running);
        hud.ApplyStage(null, seasonProfile);
        for (int hit = 1; hit <= 11; hit++)
        {
            SetAutoProperty(session, "CurrentScore", (long)hit);
            Invoke(hud, "RefreshBossScoreIfNeeded");
            Invoke(hud, "AdvanceBossScorePop", 0.021f);
            Assert.That(panel.score.transform.localScale.x, Is.InRange(1f, 1.2001f));
        }
        Assert.That(panel.score.text, Is.EqualTo("11"));
        Assert.That(panel.score.transform.localScale, Is.EqualTo(Vector3.one), "A rapid stream must still complete each pulse.");
        SetAutoProperty(session, "CurrentScore", 12L);
        Invoke(hud, "RefreshBossScoreIfNeeded");
        Time.timeScale = 0f;
        Invoke(hud, "AdvanceBossScorePop", 0.044f);
        Assert.That(panel.score.transform.localScale.x, Is.GreaterThan(1f));
        Invoke(hud, "AdvanceBossScorePop", 0.3f);
        Assert.That(panel.score.transform.localScale, Is.EqualTo(Vector3.one), "Level-up pauses can finish the UI pulse.");
    }

    [Test]
    public void RebindDisableAndLeavingBossRestoreTheScoreScale()
    {
        var panel = BindDedicatedScorePanel();
        panel.score.transform.localScale = Vector3.one * 0.75f;
        foreach (string exit in new[] { "disable", "rebind", "finish", "idle" })
        {
            SetAutoProperty(session, "Phase", BossRunPhase.Running);
            SetAutoProperty(session, "CurrentScore", 0L);
            hud.ApplyStage(null, seasonProfile);
            SetAutoProperty(session, "CurrentScore", 100L);
            Invoke(hud, "RefreshBossScoreIfNeeded");
            Invoke(hud, "AdvanceBossScorePop", 0.044f);
            Assert.That(panel.score.transform.localScale.x, Is.GreaterThan(0.75f));
            if (exit == "disable") Invoke(hud, "OnDisable");
            else if (exit == "rebind") hud.ApplyStage(null, seasonProfile);
            else
            {
                SetAutoProperty(session, "Phase", exit == "finish" ? BossRunPhase.Finished : BossRunPhase.Idle);
                Invoke(hud, "RefreshBossScoreIfNeeded");
            }
            Assert.That(panel.score.transform.localScale, Is.EqualTo(Vector3.one * 0.75f), exit);
        }
    }

    [Test]
    public void LocaleRefreshUnchangedAndResetScoresDoNotPop()
    {
        var panel = BindDedicatedScorePanel();
        SetAutoProperty(session, "Phase", BossRunPhase.Running);
        SetAutoProperty(session, "CurrentScore", 100L);
        hud.ApplyStage(null, seasonProfile);
        foreach (string locale in new[] { "en", "ja", "ko", "en" })
        {
            SelectLocale(locale);
            Invoke(hud, "HandleLocaleChanged", LocalizationSettings.SelectedLocale);
            Invoke(hud, "RefreshBossScoreIfNeeded");
            Assert.That(Get<float>(hud, "bossScorePopElapsed"), Is.LessThan(0f));
            Assert.That(panel.score.text, Is.EqualTo("100"));
        }
        SetAutoProperty(session, "CurrentScore", 101L);
        Invoke(hud, "RefreshBossScoreIfNeeded");
        Invoke(hud, "AdvanceBossScorePop", 0.044f);
        Invoke(hud, "HandleLocaleChanged", LocalizationSettings.SelectedLocale);
        Assert.That(panel.score.transform.localScale, Is.EqualTo(Vector3.one));
        SetAutoProperty(session, "CurrentScore", 0L);
        Invoke(hud, "RefreshBossScoreIfNeeded");
        Assert.That(Get<float>(hud, "bossScorePopElapsed"), Is.LessThan(0f));
    }

    TMP_Text ScoreRow => root.transform.Find("SeasonBossScoreRow").GetComponent<TMP_Text>();

    TMP_Text Label(string name)
    {
        TMP_Text label = Child(name, typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
            "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        return label;
    }

    GameObject Child(string name, System.Type component)
    {
        GameObject child = new(name, typeof(RectTransform), component);
        child.transform.SetParent(root.transform, false);
        return child;
    }

    T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    static void SelectLocale(string code)
    {
        string name = code == "ko" ? "Korean (ko)" : code == "ja" ? "Japanese (ja)" : "English (en)";
        LocalizationSettings.SelectedLocale = AssetDatabase.LoadAssetAtPath<Locale>("Assets/_Locale/" + name + ".asset");
        LocalizationSettings.InitializationOperation.WaitForCompletion();
    }

    static void Set(object target, string field, object value) => target.GetType().GetField(field, PrivateInstance).SetValue(target, value);
    static T Get<T>(object target, string field) => (T)target.GetType().GetField(field, PrivateInstance).GetValue(target);
    static void SetAutoProperty(object target, string property, object value) => Set(target, "<" + property + ">k__BackingField", value);
    static void Invoke(object target, string method, params object[] arguments) => target.GetType().GetMethod(method, PrivateInstance).Invoke(target, arguments);
}
#endif
