#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using NUnit.Framework;

public sealed class ProviderSessionExpiryTests
{
    static RemoteGuestBootstrapResult Session(bool singleSession) => new(
        new RemotePlayerBootstrapResponse { capabilities = new RemotePlayerCapabilities { singleSession = singleSession } },
        new RemoteEconomySnapshotResponse(),
        new RemoteBootstrapServerStateValidation(RemoteBootstrapServerStateStatus.ServerStateReady, false, true));

    static bool ShouldEnd(RemoteGuestBootstrapResult request, RemoteGuestBootstrapResult current,
        bool providerActive, string error) => (bool)typeof(RemotePlayerDataStore)
        .GetMethod("ShouldEndExpiredProviderSession", BindingFlags.NonPublic | BindingFlags.Static)
        .Invoke(null, new object[] { request, current, providerActive, error });

    [TestCase("GOOGLE_SESSION_EXPIRED")]
    [TestCase("APPLE_SESSION_EXPIRED")]
    [TestCase("ACCOUNT_SESSION_EXPIRED")]
    public void ExistingProviderSessionEndsEvenWhenServerEnabledProtectionAfterBootstrap(string error)
    {
        var session = Session(false);
        Assert.That(ShouldEnd(session, session, true, error), Is.True);
    }

    [Test]
    public void LateErrorsCannotLogOutAnotherAccountOrAnUnrelatedGuest()
    {
        var oldSession = Session(true);
        var newSession = Session(true);
        Assert.That(ShouldEnd(oldSession, newSession, true, "GOOGLE_SESSION_EXPIRED"), Is.False);
        Assert.That(ShouldEnd(oldSession, oldSession, false, "GOOGLE_SESSION_EXPIRED"), Is.False);
        Assert.That(ShouldEnd(null, null, true, "GOOGLE_SESSION_EXPIRED"), Is.False);
        Assert.That(ShouldEnd(oldSession, oldSession, true, "NETWORK_ERROR"), Is.False);
    }

    [TestCase("GoogleLoginException", "GOOGLE_DUPLICATE_SESSION", "system.account.duplicate_session")]
    [TestCase("AppleLoginException", "APPLE_DUPLICATE_SESSION", "system.account.duplicate_session")]
    [TestCase("GoogleLoginException", "GOOGLE_SESSION_EXPIRED", "system.google.sign_in_required")]
    [TestCase("AppleLoginException", "APPLE_SESSION_EXPIRED", "system.apple.sign_in_required")]
    public void DuplicateAndOrdinaryExpiryHaveDifferentUserMessages(string typeName, string code, string expected)
    {
        Type type = typeof(GuestLoginSession).Assembly.GetType(typeName, true);
        var error = (Exception)Activator.CreateInstance(type,
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { code }, null);
        var messageKey = type.GetMethod("MessageKey", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That(messageKey.Invoke(null, new object[] { error }), Is.EqualTo(expected));
    }

    [Test]
    public void SessionEndNoticeIsConsumedOnlyOnce()
    {
        var type = typeof(GuestLoginSession);
        var pending = type.GetField("pendingSessionNotice", BindingFlags.Static | BindingFlags.NonPublic);
        var consume = type.GetMethod("ConsumePendingSessionNotice", BindingFlags.Static | BindingFlags.NonPublic);
        object previous = pending.GetValue(null);
        try
        {
            pending.SetValue(null, "system.account.session_ended");
            Assert.That(consume.Invoke(null, null), Is.EqualTo("system.account.session_ended"));
            Assert.That(consume.Invoke(null, null), Is.Null);
        }
        finally { pending.SetValue(null, previous); }
    }
}
#endif
