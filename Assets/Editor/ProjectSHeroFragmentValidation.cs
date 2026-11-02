#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
#if UNITY_INCLUDE_TESTS
using UnityEditor.TestTools.TestRunner.Api;
#endif

/// <summary>Repeatable local validation; does not change stage rewards or shop drop pools.</summary>
[InitializeOnLoad]
public static class ProjectSHeroFragmentValidation
{
    const string Request = "Library/HeroFragmentValidation.request";
    const string Active = "ProjectS.HeroFragmentValidation.Active";
    static ProjectSHeroFragmentValidation()
    {
        EditorApplication.update += Poll;
#if UNITY_INCLUDE_TESTS
        var api = ScriptableObject.CreateInstance<TestRunnerApi>();
        api.RegisterCallbacks(new Results());
#endif
    }
    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
            || !File.Exists(Request)) return;
        string mode = File.ReadAllText(Request).Trim();
        File.Delete(Request);
        try
        {
            if (mode == "prepare") Prepare();
            else if (mode == "tests") Run();
            else if (mode == "capture") Capture();
            else if (mode == "mail-tests") RunMail();
            else if (mode == "mail-batch-tests") RunMailBatch();
            else if (mode == "boss-level-tests") RunBossLevel();
            else if (mode == "levelup-sync-tests") RunLevelUpSync();
            else if (mode == "stage-tip-tests") RunStageTips(false);
            else if (mode == "stage-tip-play-tests") RunStageTips(true);
            else if (mode == "stage-tip-capture") CaptureStageTips();
            else if (mode == "stage-tip-fonts") ProjectSTypographyFontBuilder.Build();
            else if (mode == "boss-result-install") ProjectSSeasonBossResultInstaller.Install();
            else if (mode == "boss-result-tests") RunBossResult();
            else if (mode == "boss-result-capture") CaptureBossResult();
            else if (mode == "boss-score-tests") RunBossScore();
            else if (mode == "boss-score-capture") CaptureBossScore();
            else throw new ArgumentException("Unknown hero fragment validation mode: " + mode);
        }
        catch (Exception exception)
        {
            Directory.CreateDirectory("Logs/HeroFragments");
            File.WriteAllText("Logs/HeroFragments/error.txt", exception.ToString());
            Debug.LogException(exception);
        }
    }
    [MenuItem("ProjectS/Hero Fragments/Capture Localized Reward Popups")]
    public static void Capture()
    {
        const string output = "Logs/HeroFragments/Captures";
        Directory.CreateDirectory(output);
        var report = new ProjectSKoreanTypographyValidation.CaptureReport { phase = "hero-fragments" };
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var popup = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ItemReward_Popup>(true)).First();
            var rewards = AssetDatabase.FindAssets("t:RewardItemData", new[] { "Assets/Scripts/Stage/Result/RewardsItem" })
                .Select(g => AssetDatabase.LoadAssetAtPath<RewardItemData>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(r => r.ItemType == RewardItemType.HeroExp).OrderBy(r => r.ItemId).ToArray();
            foreach (string locale in new[] { "ko", "en", "ja" })
            foreach (int height in new[] { 2532, 2080 })
            foreach (var reward in rewards)
                report.frames.Add(ProjectSKoreanTypographyValidation.Render(popup.gameObject,
                    reward.ItemId + "-" + height, locale, height == 2080 ? "hero-fragments-compact" : "hero-fragments",
                    1170, height, bind: root => root.GetComponent<ItemReward_Popup>().Open(reward), imageDirectory: output));
        }
        catch (Exception exception) { report.error = exception.ToString(); throw; }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText("Logs/HeroFragments/captures.json", JsonUtility.ToJson(report, true));
        }
    }
    [MenuItem("ProjectS/Hero Fragments/Rebuild Catalog and Export")]
    public static void Prepare()
    {
        var settings = AssetDatabase.LoadAssetAtPath<BackendContentExportSettings>("Assets/BackendContent/BackendContentExportSettings.asset");
        var errors = BackendContentExporter.Validate(BackendContentExporter.BuildDocument(settings));
        if (errors.Count > 0) throw new InvalidOperationException(string.Join("\n", errors));
        MailRewardCatalogBuilder.Rebuild();
        BackendContentExporter.ExportContent();
        Directory.CreateDirectory("Logs/HeroFragments");
        File.WriteAllText("Logs/HeroFragments/prepared.txt", DateTime.UtcNow.ToString("O"));
    }
    [MenuItem("ProjectS/Hero Fragments/Run Reward Tests")]
    public static void Run() => Execute(false);
    [MenuItem("ProjectS/Mail/Run Full Catalog Tests")]
    public static void RunMail() => Execute(true);
    public static void RunMailBatch()
    {
#if UNITY_INCLUDE_TESTS
        SessionState.SetBool(Active, true);
        SessionState.SetString(Active + ".Output", "Logs/MailBatch/EditModeTests.xml");
        ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
            testMode = TestMode.EditMode,
            testNames = new[] { "RemoteSnapshotSaveServiceTests", "MailUnreadBadgeTests", "RewardNotificationTests",
                "MailRewardCatalogTests", "ServerOnlySnapshotProjectionTests", "PlayerAccountResetSceneTests" }
        }));
#else
        throw new InvalidOperationException("Unity Test Runner must enable tests for the project assemblies.");
#endif
    }
    public static void RunBossLevel()
    {
#if UNITY_INCLUDE_TESTS
        SessionState.SetBool(Active, true);
        SessionState.SetString(Active + ".Output", "Logs/BossContentLevel/EditModeTests.xml");
        ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
            testMode = TestMode.EditMode,
            testNames = new[] { "PlayerProgressionClientTests", "PlayerLevelProgressionTests", "BossPreparedRunTicketTests",
                "BossRunSessionTests", "ServerOnlySnapshotProjectionTests", "RemoteSnapshotSaveServiceTests" }
        }));
#else
        throw new InvalidOperationException("Unity Test Runner must enable tests for the project assemblies.");
#endif
    }
    public static void RunLevelUpSync()
    {
#if UNITY_INCLUDE_TESTS
        SessionState.SetBool(Active, true);
        SessionState.SetString(Active + ".Output", "Logs/LevelUpSync/EditModeTests.xml");
        ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
            testMode = TestMode.EditMode,
            testNames = new[] { "PlayerProgressionClientTests", "PlayerLevelProgressionTests", "BossPreparedRunTicketTests",
                "BossRunSessionTests", "ServerOnlySnapshotProjectionTests", "RemoteSnapshotSaveServiceTests",
                "MailUnreadBadgeTests", "MailRewardCatalogTests", "RewardNotificationCombatPerformanceTests" }
        }));
#else
        throw new InvalidOperationException("Unity Test Runner must enable tests for the project assemblies.");
#endif
    }
    public static void RunStageTips(bool playMode)
    {
#if UNITY_INCLUDE_TESTS
        SessionState.SetBool(Active, true);
        SessionState.SetString(Active + ".Output", "Logs/StageEntryTips/" + (playMode ? "PlayModeTests.xml" : "EditModeTests.xml"));
        ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
            testMode = playMode ? TestMode.PlayMode : TestMode.EditMode,
            testNames = playMode ? new[] { "StageEntryLoadingPlayModeTests" }
                : new[] { "StageEntryTipRotationTests", "StageEntryAuthoredViewTests", "StageEntryResourceTests", "RewardNotificationCombatPerformanceTests" }
        }));
#endif
    }

    public static void CaptureStageTips()
    {
        const string output = "Logs/StageEntryTips";
        Directory.CreateDirectory(output);
        var report = new ProjectSKoreanTypographyValidation.CaptureReport { phase = "stage-tips" };
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSStageEntryLoadingInstaller.PrefabPath);
        var settings = Resources.Load<StageEntryLoadingStyle>(StageEntryLoadingStyle.ResourcePath);
        var heroes = new System.Collections.Generic.List<string>();
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (string locale in new[] { "ko", "en", "ja" })
        foreach (int height in new[] { 2532, 2080 })
        for (int tip = 0; tip < settings.tips.Length; tip++)
        {
            int currentTip = tip;
            report.frames.Add(ProjectSKoreanTypographyValidation.Render(source, "tip-" + (tip + 1) + "-" + height,
                locale, "stage-tips-compact", 1170, height, bind: copy => {
                    // A screen-space overlay expands to the viewport at runtime. The saved
                    // prefab's 100x100 root needs those bounds in a world-space render fixture.
                    ((RectTransform)copy.transform).sizeDelta = new Vector2(1170, height);
                    var view = copy.GetComponent<StageEntryLoading>();
                    typeof(StageEntryLoading).GetMethod("PrepareView", flags).Invoke(view, null);
                    var hero = (UnityEngine.UI.Image)typeof(StageEntryLoading).GetField("selectedHero", flags).GetValue(view);
                    heroes.Add(AssetDatabase.GetAssetPath(hero.sprite));
                    typeof(StageEntryLoading).GetField("tipIndex", flags).SetValue(view, currentTip);
                    typeof(StageEntryLoading).GetMethod("RefreshText", flags).Invoke(view, new object[] { locale });
                    ((CanvasGroup)typeof(StageEntryLoading).GetField("loadingGroup", flags).GetValue(view)).alpha = 1f;
                    ((UnityEngine.UI.Image)typeof(StageEntryLoading).GetField("silhouette", flags).GetValue(view)).gameObject.SetActive(false);
                    ((UnityEngine.UI.Image)typeof(StageEntryLoading).GetField("blackout", flags).GetValue(view)).color = Color.black;
                }, imageDirectory: output));
        }
        File.WriteAllText(output + "/captures.json", JsonUtility.ToJson(report, true));
        File.WriteAllLines(output + "/captured-heroes.txt", heroes.Distinct());
        var errors = ProjectSGlobalTypographyAudit.VerifyPreparedFonts();
        File.WriteAllText(output + "/font-preflight.json", JsonUtility.ToJson(new TipFontReport { errors = errors.ToArray() }, true));
    }
    [Serializable] sealed class TipFontReport { public string[] errors; }

    public static void RunBossResult()
    {
#if UNITY_INCLUDE_TESTS
        SessionState.SetBool(Active, true);
        SessionState.SetString(Active + ".Output", "Logs/SeasonBossResult/EditModeTests.xml");
        ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
            testMode = TestMode.EditMode,
            testNames = new[] { "SeasonBossResultTests", "ResultLocalizationTests", "BossRunSessionTests", "BossDurationCompletionTests" }
        }));
#endif
    }
    public static void CaptureBossResult()
    {
        const string output = "Logs/SeasonBossResult";
        Directory.CreateDirectory(output);
        var report = new ProjectSKoreanTypographyValidation.CaptureReport { phase = "season-boss-result" };
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/UI/SeasonBossResultScore.prefab");
        foreach (string locale in new[] { "ko", "en", "ja" })
        foreach (bool best in new[] { false, true })
            report.frames.Add(ProjectSKoreanTypographyValidation.Render(source, best ? "new-best" : "defeat", locale,
                "season-boss-result", 1000, 400, bind: copy => copy.GetComponent<SeasonBossResultScoreView>().Bind(
                    best ? 34828 : 2234, best ? 34828 : 15475, best), imageDirectory: output));
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        try
        {
            var original = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ResultManager>(true)).First();
            foreach (string locale in new[] { "ko", "en", "ja" })
            foreach (bool clear in new[] { false, true })
            foreach (int height in new[] { 2532, 2080 })
                report.frames.Add(ProjectSKoreanTypographyValidation.Render(original.gameObject,
                    (clear ? "full-clear-" : "full-defeat-") + height, locale, "season-boss-result-compact", 1170, height,
                    bind: copy => {
                        var result = copy.GetComponent<ResultManager>();
                        typeof(ResultManager).GetField("pendingFinishReason", flags).SetValue(result,
                            clear ? ResultFinishReason.Clear : ResultFinishReason.Defeat);
                        typeof(ResultManager).GetMethod("UpdateResultPresentation", flags).Invoke(result, null);
                        var area = (Transform)typeof(ResultManager).GetField("itemFrameRoot", flags).GetValue(result);
                        area.gameObject.SetActive(false);
                        if (result.rewardTextOjbect != null) result.rewardTextOjbect.SetActive(false);
                        var score = UnityEngine.Object.Instantiate(source, area.parent, false).GetComponent<SeasonBossResultScoreView>();
                        score.PositionAt((RectTransform)area);
                        score.Bind(clear ? 34828 : 2234, clear ? 34828 : 15475, clear);
                        score.gameObject.SetActive(true);
                        if (result.resultIconAnim != null)
                            result.resultIconAnim.transform.localScale = Vector3.one;
                    }, imageDirectory: output));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
        File.WriteAllText(output + "/captures.json", JsonUtility.ToJson(report, true));
    }

    public static void RunBossScore()
    {
#if UNITY_INCLUDE_TESTS
        SessionState.SetBool(Active, true);
        SessionState.SetString(Active + ".Output", "Logs/BossScorePop/EditModeTests.xml");
        ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(new Filter {
            testMode = TestMode.EditMode,
            testNames = new[] { "SeasonBossHudTests", "BossRunSessionTests" }
        }));
#else
        throw new InvalidOperationException("Unity Test Runner must enable tests for the project assemblies.");
#endif
    }

    public static void CaptureBossScore()
    {
        const string output = "Logs/BossScorePop";
        Directory.CreateDirectory(output);
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var report = new ProjectSKoreanTypographyValidation.CaptureReport { phase = "boss-score-pop" };
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var fixture = new GameObject("Score pop capture fixture");
        fixture.SetActive(false);
        var hud = fixture.AddComponent<InGameTopSlider>();
        try
        {
            var original = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<InGameTopSlider>(true)).First();
            var source = (GameObject)typeof(InGameTopSlider).GetField("bossScoreRoot", flags).GetValue(original);
            if (source == null) throw new InvalidOperationException("Main must have its authored BossScore panel.");
            foreach (string locale in new[] { "ko", "en", "ja" })
            foreach (string phase in new[] { "rest", "peak", "settled" })
                report.frames.Add(ProjectSKoreanTypographyValidation.Render(source, phase, locale, "boss-score-pop", 640, 180,
                    bind: copy => {
                        typeof(InGameTopSlider).GetMethod("ResetBossScorePop", flags).Invoke(hud, null);
                        var score = copy.GetComponentInChildren<TMPro.TMP_Text>(true);
                        score.text = "14,989";
                        typeof(InGameTopSlider).GetField("bossScoreText", flags).SetValue(hud, score);
                        typeof(InGameTopSlider).GetField("seasonBossHudActive", flags).SetValue(hud, true);
                        typeof(InGameTopSlider).GetMethod("PlayBossScorePop", flags).Invoke(hud, null);
                        float delta = phase == "peak" ? 0.044f : phase == "settled" ? 0.23f : 0f;
                        typeof(InGameTopSlider).GetMethod("AdvanceBossScorePop", flags).Invoke(hud, new object[] { delta });
                    }, imageDirectory: output));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(fixture);
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(output + "/captures.json", JsonUtility.ToJson(report, true));
        }
    }

    static void Execute(bool mail)
    {
#if UNITY_INCLUDE_TESTS
        SessionState.SetBool(Active, true);
        SessionState.SetString(Active + ".Output", mail ? "Logs/MailCatalog/EditModeTests.xml" : "Logs/HeroFragments/EditModeTests.xml");
        var api = ScriptableObject.CreateInstance<TestRunnerApi>();
        api.Execute(new ExecutionSettings(new Filter {
            testMode = TestMode.EditMode,
            testNames = mail ? new[] { "MailRewardCatalogTests", "HeroFragmentRewardTests", "ShopBoxTierTests", "ShopBoxDropInfoTests", "RewardNotificationTests", "RewardNotificationCombatPerformanceTests" } : new[] { "HeroFragmentRewardTests", "ShopBoxTierTests", "ShopBoxDropInfoTests", "NewPlayerBaselineV1Tests", "ServerOnlySnapshotProjectionTests" }
        }));
#else
        throw new InvalidOperationException("Unity Test Runner must enable tests for the project assemblies.");
#endif
    }
#if UNITY_INCLUDE_TESTS
    sealed class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor tests) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor test) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            if (!SessionState.GetBool(Active, false)) return;
            SessionState.SetBool(Active, false);
            string output = SessionState.GetString(Active + ".Output", "Logs/HeroFragments/EditModeTests.xml");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            TestRunnerApi.SaveResultToFile(result, output);
            Debug.Log($"[HeroFragments] Passed {result.PassCount}; failed {result.FailCount}; skipped {result.SkipCount}.");
        }
    }
#endif
}
#endif
