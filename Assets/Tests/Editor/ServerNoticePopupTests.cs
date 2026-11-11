using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed class ServerNoticePopupTests
{
    [Test]
    public void NoticeUsesGamePopupAndOnlyInvokesItsOwnAction()
    {
        var canvas = new GameObject("NoticeTest", typeof(RectTransform), typeof(Canvas));
        try
        {
            int calls = 0;
            var popup = ServerNoticePopup.Create(canvas.transform, "Notice", () => calls++,
                out var title, out var body, out var label);
            Assert.That(title, Is.Not.Null);
            Assert.That(body, Is.Not.Null);
            Assert.That(label, Is.Not.Null);
            Assert.That(popup.transform.Find("Popup04_TopBar/HorizatialLayout/Cancel").gameObject.activeSelf, Is.False);
            var button = popup.transform.Find("Popup04_TopBar/HorizatialLayout/Confirm").GetComponent<Button>();
            Assert.That(button.onClick.GetPersistentEventCount(), Is.Zero);
            popup.SetActive(true);
            button.onClick.Invoke();
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(popup.activeSelf, Is.True);
        }
        finally { Object.DestroyImmediate(canvas); }
    }

    [Test]
    public void RetryJitterStaysWithinTheConfiguredBackoffWindow()
    {
        for (int attempt = 1; attempt <= 4; attempt++)
        {
            double max = 250 * (1 << (attempt - 1));
            for (int sample = 0; sample < 50; sample++)
                Assert.That(ProjectSNetworkRetryPolicy.DelayAfterFailure(attempt).TotalMilliseconds, Is.InRange(0, max));
        }
    }
    [TestCase(0, false, "system.notice.offline")]
    [TestCase(429, false, "system.notice.busy")]
    [TestCase(503, false, "system.notice.server")]
    [TestCase(503, true, "system.notice.pending")]
    [TestCase(401, false, "system.notice.auth")]
    [TestCase(409, true, "system.notice.conflict")]
    [TestCase(400, false, null)]
    public void ClassifiesOnlyActionableErrors(long status, bool write, string expected)
    {
        var error = new RemotePlayerApiException(status, status == 409 ? "STATE_REVISION_CONFLICT" : null, null);
        Assert.That(ServerNoticePolicy.BodyKey(error, write), Is.EqualTo(expected));
    }
}
