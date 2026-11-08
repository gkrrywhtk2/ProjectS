#if UNITY_INCLUDE_TESTS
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

public sealed class ResultLocalizationTests
{
    sealed class Tables : ITableProvider
    {
        public AsyncOperationHandle<T> ProvideTableAsync<T>(string tableName, Locale locale) where T : LocalizationTable =>
            Addressables.ResourceManager.CreateCompletedOperation(AssetDatabase.LoadAssetAtPath<T>(
                "Assets/_Locale/Tables/" + tableName + "_" + locale.Identifier.Code + ".asset"), null);
    }

    GameObject root;
    ResultManager result;
    TMP_Text title;
    Locale previousLocale;
    ITableProvider previousProvider;

    [SetUp]
    public void SetUp()
    {
        previousLocale = LocalizationSettings.SelectedLocale;
        previousProvider = LocalizationSettings.StringDatabase.TableProvider;
        LocalizationSettings.StringDatabase.TableProvider = new Tables();
        Select("en");
        root = new GameObject("Result localization", typeof(RectTransform), typeof(Canvas));
        root.SetActive(false);
        result = root.AddComponent<ResultManager>();
        var titleRoot = new GameObject("Text_Title", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleRoot.transform.SetParent(root.transform, false);
        title = titleRoot.GetComponent<TMP_Text>();
        title.font = UiTypographyTheme.Current.GetFont(UiTextRole.Title, "en");
        title.color = Color.white;
        title.alignment = TextAlignmentOptions.Center;
        title.enableAutoSizing = true;
        title.fontSize = title.fontSizeMax = 67f;
        title.fontSizeMin = 54f;
        // Use the authored result ribbon's available text area.
        title.rectTransform.sizeDelta = new Vector2(428.13f, 93.35f);
        Set("resultTitleText", title);
    }

    [TearDown]
    public void TearDown()
    {
        if (root != null)
        {
            if (root.activeSelf) Lifecycle("OnDisable");
            Object.DestroyImmediate(root);
        }
        LocalizationSettings.StringDatabase.TableProvider = previousProvider;
        LocalizationSettings.SelectedLocale = previousLocale;
    }

    [TestCase("en", ResultFinishReason.Clear, "VICTORY")]
    [TestCase("ko", ResultFinishReason.Clear, "승리")]
    [TestCase("ja", ResultFinishReason.Clear, "勝利")]
    [TestCase("en", ResultFinishReason.Defeat, "DEFEAT")]
    [TestCase("ko", ResultFinishReason.Defeat, "패배")]
    [TestCase("ja", ResultFinishReason.Defeat, "敗北")]
    [TestCase("en", ResultFinishReason.GiveUp, "DEFEAT")]
    [TestCase("ko", ResultFinishReason.GiveUp, "패배")]
    [TestCase("ja", ResultFinishReason.GiveUp, "敗北")]
    [TestCase("pt-PT", ResultFinishReason.Clear, "VITÓRIA")]
    [TestCase("pt-BR", ResultFinishReason.Clear, "VITÓRIA")]
    [TestCase("pt-PT", ResultFinishReason.Defeat, "DERROTA")]
    [TestCase("pt-BR", ResultFinishReason.Defeat, "DERROTA")]
    [TestCase("pt-PT", ResultFinishReason.GiveUp, "DERROTA")]
    [TestCase("pt-BR", ResultFinishReason.GiveUp, "DERROTA")]
    public void ClearDefeatAndGiveUpUseTheSelectedLanguageAndFitTheExistingRibbon(
        string code, ResultFinishReason reason, string expected)
    {
        Select(code);
        Set("pendingFinishReason", reason);
        Refresh();
        Activate();

        CheckTitle(code, expected);
        string key = reason == ResultFinishReason.Clear ? "result.victory" : "result.defeat";
        Assert.That(title.text, Is.EqualTo(LocalizationSettings.StringDatabase.GetLocalizedString("Stage", key)));
    }

    [Test]
    public void VisibleAndReopenedResultsFollowLanguageChangesWithoutLocalizingClonedScoreValues()
    {
        Set("pendingFinishReason", ResultFinishReason.Clear);
        Refresh();
        Activate();
        TMP_Text score = Object.Instantiate(title, root.transform);
        score.text = "12,345";
        UiTextStyle.SetRole(score, UiTextRole.Label);
        foreach (string code in new[] { "ko", "ja", "en" })
        {
            Select(code);
            CheckTitle(code, code == "ko" ? "승리" : code == "ja" ? "勝利" : "VICTORY");
            Assert.That(score.text, Is.EqualTo("12,345"));
        }

        Lifecycle("OnDisable");
        root.SetActive(false);
        Select("ko");
        Set("pendingFinishReason", ResultFinishReason.GiveUp);
        Refresh();
        Activate();
        CheckTitle("ko", "패배");
        Select("ja");
        CheckTitle("ja", "敗北");
    }

    void CheckTitle(string code, string expected)
    {
        Canvas.ForceUpdateCanvases();
        title.ForceMeshUpdate();
        Assert.That(title.text, Is.EqualTo(expected));
        Assert.That(title.GetComponent<UiTextStyle>().Role, Is.EqualTo(UiTextRole.Display));
        TMP_FontAsset font = UiTypographyTheme.Current.GetFont(UiTextRole.Display, code);
        Assert.That(title.font, Is.SameAs(font));
        Assert.That(title.fontSharedMaterial, Is.SameAs(UiTypographyTheme.Current.GetMaterial(font, UiTextRole.Display, code)));
        Assert.That(title.color, Is.EqualTo(Color.white));
        Assert.That(title.isTextOverflowing, Is.False);
        Assert.That(title.textInfo.lineCount, Is.EqualTo(1));
        foreach (char character in expected)
            Assert.That(title.font.HasCharacter(character, true, true), Is.True, code + ": " + character);
    }

    static void Select(string code)
    {
        LocalizationSettings.SelectedLocale = ProjectSLanguageCatalog.Load().Find(code).Locale;
        LocalizationSettings.InitializationOperation.WaitForCompletion();
        LocalizationSettings.StringDatabase.GetTableAsync("Stage", LocalizationSettings.SelectedLocale).WaitForCompletion();
    }

    void Set(string name, object value) => typeof(ResultManager)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(result, value);

    void Activate()
    {
        root.SetActive(true);
        // Edit Mode does not dispatch ordinary MonoBehaviour lifecycle messages.
        Lifecycle("OnEnable");
    }

    void Lifecycle(string method) => typeof(ResultManager)
        .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(result, null);

    void Refresh() => typeof(ResultManager)
        .GetMethod("UpdateResultPresentation", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(result, null);
}
#endif
