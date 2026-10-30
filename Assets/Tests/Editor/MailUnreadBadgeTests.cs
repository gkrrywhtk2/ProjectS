#if UNITY_INCLUDE_TESTS
using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class MailUnreadBadgeTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    GameObject root, badgeRoot;
    MailUnreadBadge badge;
    TMP_Text text;

    [SetUp] public void SetUp()
    {
        root = new GameObject("MailboxTest");
        root.SetActive(false);
        badge = root.AddComponent<MailUnreadBadge>();
        badgeRoot = new GameObject("Alert_Num", typeof(RectTransform));
        badgeRoot.transform.SetParent(root.transform);
        var label = new GameObject("Text", typeof(RectTransform));
        label.transform.SetParent(badgeRoot.transform);
        text = label.AddComponent<TextMeshProUGUI>();
        text.text = "3";
        Field("badgeRoot").SetValue(badge, badgeRoot);
        Field("countText").SetValue(badge, text);
    }

    [TearDown] public void TearDown() => UnityEngine.Object.DestroyImmediate(root);

    [Test] public void CountsOnlyUnclaimedAndUnexpiredMail()
    {
        Assert.That(MailUnreadBadge.CountUnread(new[]
        {
            Mail("new", 200), Mail("claimed", 200, true), Mail("expired", 99),
            Mail("expires-now", 100), null, Mail("another", 101)
        }, 100), Is.EqualTo(2));
        Assert.That(MailUnreadBadge.CountUnread(null, 100), Is.Zero);
    }

    [Test] public void InitialAndDisconnectedBadgeHidesTheAuthoredSampleNumber()
    {
        Invoke("OnSessionChanged", BackendSessionState.NotStarted);
        Assert.That(text.text, Is.EqualTo("0"));
        Assert.That(badgeRoot.activeSelf, Is.False);
        Snapshot(Mail("new", 200));
        Assert.That(badgeRoot.activeSelf, Is.True);
        Invoke("OnSessionChanged", BackendSessionState.Failed);
        Assert.That(badgeRoot.activeSelf, Is.False);
    }

    [Test] public void SuccessfulClaimsDecreaseCountAndHideAtZero()
    {
        var first = Mail("first", 200);
        var second = Mail("second", 200);
        Snapshot(first, second);
        Assert.That(text.text, Is.EqualTo("2"));
        first.claimed = true;
        Snapshot(first, second);
        Assert.That(text.text, Is.EqualTo("1"));
        second.claimed = true;
        Snapshot(first, second);
        Assert.That(text.text, Is.EqualTo("0"));
        Assert.That(badgeRoot.activeSelf, Is.False);
    }

    [Test] public void ExpirationUsesElapsedServerTimeEvenWithoutAnotherRequest()
    {
        Snapshot(Mail("soon", 101));
        Assert.That(badgeRoot.activeSelf, Is.True);
        Field("loadedAt").SetValue(badge, Time.realtimeSinceStartupAsDouble - 2);
        Invoke("RefreshCount");
        Assert.That(text.text, Is.EqualTo("0"));
        Assert.That(badgeRoot.activeSelf, Is.False);
    }

    [Test] public void NewMailShowsExactThreeDigitCount()
    {
        Snapshot(Array.Empty<RemoteMail>());
        Assert.That(badgeRoot.activeSelf, Is.False);
        Snapshot(Enumerable.Range(0, 100).Select(i => Mail(i.ToString(), 200)).ToArray());
        Assert.That(text.text, Is.EqualTo("100"));
        Assert.That(badgeRoot.activeSelf, Is.True);
    }

    [Test] public void MailboxNotificationsInvalidateAnOlderBackgroundFetch()
    {
        Snapshot(Mail("new", 200));
        int version = (int)Field("snapshotVersion").GetValue(badge);
        Invoke("HandleMailsChanged", new RemoteMailListResponse
        { items = new[] { Mail("new", 200, true) }, serverNow = 100 });
        Assert.That((int)Field("snapshotVersion").GetValue(badge), Is.GreaterThan(version));
        Assert.That(badgeRoot.activeSelf, Is.False);
    }

    [Test] public void MailboxPublishesActualClaimStateToTheBadge()
    {
        var mailboxRoot = new GameObject("Mailbox");
        mailboxRoot.SetActive(false);
        mailboxRoot.transform.SetParent(root.transform);
        var mailbox = mailboxRoot.AddComponent<MailUI>();
        var item = Mail("reward", 200);
        typeof(MailUI).GetField("mails", Private).SetValue(mailbox, new[] { item });
        typeof(MailUI).GetField("loadedServerNow", Private).SetValue(mailbox, 100L);
        typeof(MailUI).GetField("loadedAt", Private).SetValue(mailbox, Time.realtimeSinceStartup);
        mailbox.MailsChanged += response => Invoke("HandleMailsChanged", response);
        typeof(MailUI).GetMethod("NotifyMailsChanged", Private).Invoke(mailbox, null);
        Assert.That(text.text, Is.EqualTo("1"));
        item.claimed = true;
        typeof(MailUI).GetMethod("NotifyMailsChanged", Private).Invoke(mailbox, null);
        Assert.That(badgeRoot.activeSelf, Is.False);
    }

    [Test] public void MainMailboxButtonHasAuthoredBadgeReferencesAndNoSampleCount()
    {
        Scene scene = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Additive);
        try
        {
            var buttons = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<Button>(true));
            Button button = buttons.Single(x => Enumerable.Range(0, x.onClick.GetPersistentEventCount())
                .Any(i => x.onClick.GetPersistentMethodName(i) == nameof(MailUI.OpenMailbox)));
            MailUnreadBadge view = button.GetComponent<MailUnreadBadge>();
            Assert.That(view, Is.Not.Null);
            Assert.That(Field("mailbox").GetValue(view), Is.InstanceOf<MailUI>());
            var alert = (GameObject)Field("badgeRoot").GetValue(view);
            var label = (TMP_Text)Field("countText").GetValue(view);
            Assert.That(alert.transform.parent, Is.EqualTo(button.transform));
            Assert.That(alert.activeSelf, Is.False);
            Assert.That(label.text, Is.EqualTo("0"));
            Assert.That(label.enableAutoSizing, Is.True);
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    static RemoteMail Mail(string id, long expiry, bool claimed = false) => new()
    { mailId = id, expiresAt = expiry, claimed = claimed };
    static FieldInfo Field(string name) => typeof(MailUnreadBadge).GetField(name, Private);
    void Invoke(string method, params object[] args) => typeof(MailUnreadBadge).GetMethod(method, Private).Invoke(badge, args);
    void Snapshot(params RemoteMail[] mails) => Invoke("SetSnapshot", new RemoteMailListResponse { items = mails, serverNow = 100 });
}
#endif
