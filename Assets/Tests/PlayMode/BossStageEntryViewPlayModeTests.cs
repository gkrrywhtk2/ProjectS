#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class BossStageEntryViewPlayModeTests
{
    readonly List<GameObject> created = new();

    [SetUp]
    public void RequirePlayMode()
    {
        if (!Application.isPlaying)
            Assert.Ignore("Run the boss screen lifecycle regression in Play Mode.");
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        created.Clear();
    }

    [Test]
    public void FirstOpenOfInactiveSceneViewStaysVisible()
    {
        GameObject page = CreateObject("BossStageEntry", false);
        BossStageEntryView view = page.AddComponent<BossStageEntryView>();

        view.Show();

        Assert.That(page.activeInHierarchy, Is.True,
            "The first Show must survive the Awake triggered by activation.");
        view.Hide();
        Assert.That(page.activeSelf, Is.False);
        view.Show();
        Assert.That(page.activeInHierarchy, Is.True);
    }

    [Test]
    public void VisibleEditorPreviewStartsHiddenUntilRequested()
    {
        GameObject page = CreateObject("BossStageEntry", true);
        BossStageEntryView view = page.AddComponent<BossStageEntryView>();

        Assert.That(page.activeSelf, Is.False);
        view.Show();
        Assert.That(page.activeInHierarchy, Is.True);
    }

    [Test]
    public void FirstOpenSurvivesDelayedParentActivation()
    {
        GameObject parent = CreateObject("BossMenuParent", false);
        GameObject page = CreateObject("BossStageEntry", false);
        page.transform.SetParent(parent.transform);
        BossStageEntryView view = page.AddComponent<BossStageEntryView>();

        view.Show();
        Assert.That(page.activeSelf, Is.True);
        Assert.That(page.activeInHierarchy, Is.False);
        parent.SetActive(true);

        Assert.That(page.activeInHierarchy, Is.True,
            "Awake must preserve the open request when the menu parent appears later.");
    }

    GameObject CreateObject(string name, bool active)
    {
        GameObject target = new(name);
        target.SetActive(active);
        created.Add(target);
        return target;
    }
}
#endif
