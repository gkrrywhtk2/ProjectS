#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

public sealed class SeasonBossHudInstallerTests
{
    GameObject root;
    InGameTopSlider hud;

    [SetUp]
    public void SetUp()
    {
        root = new GameObject("TOP_Slider", typeof(RectTransform));
        root.SetActive(false);
        hud = root.AddComponent<InGameTopSlider>();
        GameObject title = new("Stage Title", typeof(RectTransform), typeof(TextMeshProUGUI));
        title.transform.SetParent(root.transform, false);
        hud.stage_Name = title.GetComponent<TMP_Text>();
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(root);

    [Test]
    public void InstallCreatesAnEditableBoundRowBelowTheExistingTopBar()
    {
        TMP_Text row = ProjectSSeasonBossHudInstaller.InstallScoreRow(hud);
        Assert.That(row.transform.parent, Is.EqualTo(root.transform));
        Assert.That(row.name, Is.EqualTo("SeasonBossScoreRow"));
        Assert.That(row.gameObject.activeSelf, Is.True);
        Assert.That(row.text, Is.EqualTo("현재 점수  0"));
        Assert.That(row.raycastTarget, Is.False);
        Assert.That(row.rectTransform.anchorMin, Is.EqualTo(Vector2.zero));
        Assert.That(row.rectTransform.anchorMax, Is.EqualTo(new Vector2(1f, 0f)));
        Assert.That(row.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(0f, -12f)));
        Assert.That(new SerializedObject(hud).FindProperty("bossScoreText").objectReferenceValue, Is.EqualTo(row));
    }

    [Test]
    public void ReinstallRepairsTheBindingAndPreservesTheDesignersLayoutAndStyle()
    {
        TMP_Text row = ProjectSSeasonBossHudInstaller.InstallScoreRow(hud);
        row.rectTransform.anchoredPosition = new Vector2(7f, -39f);
        row.rectTransform.sizeDelta = new Vector2(-80f, 91f);
        row.color = Color.cyan;
        row.fontSize = 33f;
        SerializedObject serializedHud = new(hud);
        serializedHud.FindProperty("bossScoreText").objectReferenceValue = null;
        serializedHud.ApplyModifiedPropertiesWithoutUndo();

        Assert.That(ProjectSSeasonBossHudInstaller.InstallScoreRow(hud), Is.SameAs(row));
        Assert.That(root.GetComponentsInChildren<TMP_Text>(true).Length, Is.EqualTo(2));
        Assert.That(row.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(7f, -39f)));
        Assert.That(row.rectTransform.sizeDelta, Is.EqualTo(new Vector2(-80f, 91f)));
        Assert.That(row.color, Is.EqualTo(Color.cyan));
        Assert.That(row.fontSize, Is.EqualTo(33f));
    }
}
#endif
