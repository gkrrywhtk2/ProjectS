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

public sealed class SeasonBossResultTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    sealed class Tables : ITableProvider
    {
        public AsyncOperationHandle<T> ProvideTableAsync<T>(string tableName, Locale locale) where T : LocalizationTable =>
            Addressables.ResourceManager.CreateCompletedOperation(AssetDatabase.LoadAssetAtPath<T>(
                "Assets/_Locale/Tables/" + tableName + "_" + locale.Identifier.Code + ".asset"), null);
    }
    readonly List<Object> created = new();
    Locale previousLocale;
    ITableProvider previousProvider;
    [SetUp] public void SetUp()
    {
        previousLocale = LocalizationSettings.SelectedLocale;
        previousProvider = LocalizationSettings.StringDatabase.TableProvider;
        LocalizationSettings.StringDatabase.TableProvider = new Tables();
        Select("ko");
    }
    [TearDown] public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
        created.Clear();
        LocalizationSettings.StringDatabase.TableProvider = previousProvider;
        LocalizationSettings.SelectedLocale = previousLocale;
    }
    [Test]
    public void DownloadedArtworkAndSemanticRolesAreUsedWithoutRewardItems()
    {
        var prefab = Resources.Load<SeasonBossResultScoreView>(SeasonBossResultScoreView.ResourcePath);
        Assert.That(prefab, Is.Not.Null);
        foreach (var image in prefab.GetComponentsInChildren<Image>(true))
        {
            Assert.That(image.sprite, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(image.sprite), Does.StartWith("Assets/AssetDownloads/"));
            Assert.That(image.raycastTarget, Is.False);
        }
        Assert.That(prefab.currentScore.GetComponent<UiTextStyle>().Role, Is.EqualTo(UiTextRole.Numeric));
        Assert.That(prefab.bestScore.GetComponent<UiTextStyle>().Role, Is.EqualTo(UiTextRole.Numeric));
        Assert.That(prefab.GetComponentsInChildren<ItemFrameData>(true), Is.Empty);
    }
    [Test]
    public void ActualViewLocalizesRoundTripsReopensAndKeepsNumericValues()
    {
        var canvas = Track(new GameObject("Result canvas", typeof(RectTransform), typeof(Canvas)));
        var view = Object.Instantiate(Resources.Load<SeasonBossResultScoreView>(SeasonBossResultScoreView.ResourcePath), canvas.transform);
        view.gameObject.SetActive(true);
        Invoke(view, "OnEnable"); // Ordinary lifecycle isn't dispatched in Edit Mode fixtures.
        foreach (string locale in new[] { "ko", "en", "ja", "ko" })
        {
            Select(locale);
            view.Bind(34828, 15475, true);
            foreach (var style in view.GetComponentsInChildren<UiTextStyle>(true)) style.Apply(locale);
            Assert.That(view.currentScore.text, Is.EqualTo("34,828"));
            Assert.That(view.bestScore.text, Is.EqualTo("34,828"), "A delayed server best must not undercut this run.");
            Assert.That(view.currentCaption.text, Is.EqualTo(locale == "ko" ? "이번 점수" : locale == "en" ? "THIS RUN" : "今回のスコア"));
            Assert.That(view.newBestBadge.activeSelf, Is.True);
            foreach (var label in view.GetComponentsInChildren<TMP_Text>(true))
            {
                label.ForceMeshUpdate(true, true);
                var role = label.GetComponent<UiTextStyle>().Role;
                Assert.That(label.font, Is.SameAs(UiTypographyTheme.Current.GetFont(role, locale)));
                Assert.That(label.isTextOverflowing, Is.False, locale + " " + label.name);
                Assert.That(label.textInfo.lineCount, Is.EqualTo(1));
                foreach (char c in label.text) Assert.That(label.font.HasCharacter(c, true, true), Is.True, locale + " " + c);
            }
            view.Bind(999999999999, 999999999999, true);
            foreach (var label in new[] { view.currentScore, view.bestScore })
            {
                label.ForceMeshUpdate(true, true);
                Assert.That(label.isTextOverflowing, Is.False, locale + " maximum score");
            }
            Invoke(view, "OnDisable"); view.gameObject.SetActive(false);
            view.Bind(2234, 15475, false);
            view.gameObject.SetActive(true); Invoke(view, "OnEnable");
            Assert.That(view.newBestBadge.activeSelf, Is.False);
            Assert.That(view.currentScore.text, Is.EqualTo("2,234"));
            Assert.That(view.bestScore.text, Is.EqualTo("15,475"));
        }
        Invoke(view, "OnDisable");
    }
    [Test]
    public void BossReceiptsAndStageRewardDefinitionsCannotCreateRewardFrames()
    {
        var root = Track(new GameObject("Result", typeof(RectTransform)));
        root.SetActive(false);
        var result = root.AddComponent<ResultManager>();
        var profile = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(profile, "localOnlyResult", true);
        Invoke(result, "AddConfirmedRewards", new PlayerProgressionReceipt { earnedExp = 60 }, profile);
        Assert.That(result.PendingRewards, Is.Empty, "Even an old receipt must not display boss EXP rewards.");
        var rewards = (IReadOnlyList<RewardItemStack>)Invoke(result, "GetStageRewards", ResultFinishReason.Clear, profile, 100f, 100f);
        Assert.That(rewards, Is.Empty);
        var frames = Track(new GameObject("Frames", typeof(RectTransform)));
        frames.transform.SetParent(root.transform, false);
        Set(result, "itemFrameRoot", frames.transform);
        Set(result, "pendingStageProfile", profile);
        Invoke(result, "PrepareRewardFrames");
        Assert.That(frames.activeSelf, Is.False);
        Set(result, "pendingStageProfile", null);
        Invoke(result, "PrepareRewardFrames");
        Assert.That(frames.activeSelf, Is.True, "Ordinary result rewards must still be visible after a boss attempt.");
        Invoke(result, "AddConfirmedRewards", new PlayerProgressionReceipt { earnedExp = 60 }, null);
        Assert.That(result.PendingRewards.Count, Is.EqualTo(1), "Ordinary player EXP rewards are preserved.");
    }
    [Test]
    public void BossResultReusesItsViewAndNormalStagesHideIt()
    {
        var root = Track(new GameObject("Result", typeof(RectTransform)));
        root.SetActive(false);
        var result = root.AddComponent<ResultManager>();
        var frames = new GameObject("Frames", typeof(RectTransform)); frames.transform.SetParent(root.transform, false);
        Set(result, "itemFrameRoot", frames.transform);
        var profile = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(profile, "localOnlyResult", true);
        var content = Track(ScriptableObject.CreateInstance<BossContentConfig>()); Set(content, "combatProfile", profile);
        var sessionRoot = Track(new GameObject("Boss session")); sessionRoot.SetActive(false);
        var session = sessionRoot.AddComponent<BossRunSession>(); Set(session, "content", content);
        Set(session, "<Phase>k__BackingField", BossRunPhase.Finished);
        Set(session, "<CurrentScore>k__BackingField", 2234L);
        Set(result, "pendingStageProfile", profile);
        Invoke(result, "ShowBossScoreIfNeeded");
        var first = (SeasonBossResultScoreView)Get(result, "bossScoreView");
        Assert.That(first, Is.Not.Null);
        Assert.That(first.currentScore.text, Is.EqualTo("2,234"));
        Invoke(result, "ResetResultState");
        Assert.That(first.gameObject.activeSelf, Is.False);
        Set(result, "pendingStageProfile", profile);
        Invoke(result, "ShowBossScoreIfNeeded");
        Assert.That(Get(result, "bossScoreView"), Is.SameAs(first));
        Set(result, "pendingStageProfile", Track(ScriptableObject.CreateInstance<StageSpawnProfile>()));
        Invoke(result, "ShowBossScoreIfNeeded");
        Assert.That(first.gameObject.activeSelf, Is.False);
    }
    T Track<T>(T value) where T : Object { created.Add(value); return value; }
    static void Select(string code)
    {
        LocalizationSettings.SelectedLocale = AssetDatabase.LoadAssetAtPath<Locale>("Assets/_Locale/" +
            (code == "ko" ? "Korean (ko)" : code == "ja" ? "Japanese (ja)" : "English (en)") + ".asset");
        LocalizationSettings.InitializationOperation.WaitForCompletion();
        LocalizationSettings.StringDatabase.GetTableAsync("Stage").WaitForCompletion();
    }
    static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    static object Get(object target, string field) => target.GetType().GetField(field, Private).GetValue(target);
    static object Invoke(object target, string method, params object[] args) => target.GetType().GetMethod(method, Private).Invoke(target, args);
}
#endif
