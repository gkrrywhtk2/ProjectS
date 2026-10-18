#if UNITY_INCLUDE_TESTS
using System.Reflection;
using DG.Tweening;
using NUnit.Framework;
using UnityEngine;

public sealed class StageLoadoutEntrancePlayModeTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly Vector2 originalPosition = new(12f, 50f);
    GameObject page;
    RectTransform panel;
    StageLoadoutEntrance motion;
    float originalTimeScale;

    [SetUp]
    public void SetUp()
    {
        originalTimeScale = Time.timeScale;
        if (!Application.isPlaying) Assert.Ignore("Run the stage loadout lifecycle checks in Play Mode.");
        page = new GameObject("Stages", typeof(RectTransform));
        page.SetActive(false);
        panel = (RectTransform)new GameObject("HeroStatusFrame_Root", typeof(RectTransform)).transform;
        panel.SetParent(page.transform, false);
        panel.anchoredPosition = originalPosition;
        motion = page.AddComponent<StageLoadoutEntrance>();
        typeof(StageLoadoutEntrance).GetField("loadoutPanel", Private).SetValue(motion, panel);
    }

    [TearDown]
    public void TearDown()
    {
        Time.timeScale = originalTimeScale;
        if (page != null) Object.DestroyImmediate(page);
    }

    [Test]
    public void FirstOpenWithoutCanvasGroupCreatesItAndAnimatesWhilePaused()
    {
        Assert.That(panel.TryGetComponent<CanvasGroup>(out _), Is.False);
        Time.timeScale = 0f;

        page.SetActive(true);

        Assert.That(panel.TryGetComponent<CanvasGroup>(out var group), Is.True);
        Assert.That(group.alpha, Is.Zero);
        Assert.That(panel.anchoredPosition.y, Is.LessThan(originalPosition.y));
        Tween tween = EntranceTween;
        Assert.That(tween, Is.Not.Null);
        Assert.That(tween.IsTimeScaleIndependent(), Is.True);
        tween.ManualUpdate(0f, 0.35f);
        Assert.That(group.alpha, Is.GreaterThan(0f).And.LessThan(1f));
        tween.ManualUpdate(0f, 0.4f);
        Assert.That(group.alpha, Is.EqualTo(1f).Within(0.0001f));
        Assert.That(Vector2.Distance(panel.anchoredPosition, originalPosition), Is.LessThan(0.001f));
    }

    [Test]
    public void ClosingDuringEntranceRestoresAndReusesAnExistingCanvasGroup()
    {
        CanvasGroup group = panel.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0.65f;
        group.interactable = false;
        group.blocksRaycasts = false;
        page.SetActive(true);
        Tween tween = EntranceTween;
        tween.ManualUpdate(0f, 0.35f);

        page.SetActive(false);

        Assert.That(tween.IsActive(), Is.False);
        Assert.That(group.alpha, Is.EqualTo(0.65f));
        Assert.That(panel.anchoredPosition, Is.EqualTo(originalPosition));
        Assert.That(group.interactable, Is.False);
        Assert.That(group.blocksRaycasts, Is.False);
        for (int i = 0; i < 3; i++)
        {
            page.SetActive(true);
            Assert.That(panel.GetComponent<CanvasGroup>(), Is.SameAs(group));
            Assert.That(panel.GetComponents<CanvasGroup>(), Has.Length.EqualTo(1));
            Assert.That(group.alpha, Is.Zero);
            EntranceTween.ManualUpdate(0f, 0.35f);
            page.SetActive(false);
            Assert.That(group.alpha, Is.EqualTo(0.65f));
            Assert.That(panel.anchoredPosition, Is.EqualTo(originalPosition));
        }
    }

    [Test]
    public void ReopeningRecreatesACanvasGroupRemovedWhileClosed()
    {
        CanvasGroup previousGroup = panel.gameObject.AddComponent<CanvasGroup>();
        page.SetActive(true);
        page.SetActive(false);
        Object.DestroyImmediate(previousGroup);

        page.SetActive(true);

        Assert.That(panel.TryGetComponent<CanvasGroup>(out var group), Is.True);
        Assert.That(group, Is.Not.SameAs(previousGroup));
        Assert.That(panel.GetComponents<CanvasGroup>(), Has.Length.EqualTo(1));
        Assert.That(group.alpha, Is.Zero);
        Assert.That(EntranceTween.IsActive(), Is.True);
    }

    Tween EntranceTween => (Tween)typeof(StageLoadoutEntrance).GetField("entranceTween", Private).GetValue(motion);
}
#endif
