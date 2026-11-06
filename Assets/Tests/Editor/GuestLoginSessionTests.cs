#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class GuestLoginSessionTests
{
    [Test]
    public void LogoutStopsAutomaticEntryWithoutLosingTheExistingGuest()
    {
        string pool = "guest-login-test-" + Guid.NewGuid();
        string key = CognitoGuestCredentialProvider.CreateIdentityStorageKey(pool);
        var remember = typeof(GuestLoginSession).GetMethod("Remember", BindingFlags.Static | BindingFlags.NonPublic);
        try
        {
            Assert.That(GuestLoginSession.ShouldResume(pool), Is.False, "A clean install needs a login choice.");
            CognitoGuestIdentityStorage.Save(key, "existing-guest");
            Assert.That(GuestLoginSession.ShouldResume(pool), Is.True, "An existing install migrates its guest identity.");
            remember.Invoke(null, new object[] { pool, false });
            Assert.That(GuestLoginSession.ShouldResume(pool), Is.False, "Explicit logout overrides automatic guest recovery.");
            Assert.That(CognitoGuestIdentityStorage.Load(key), Is.EqualTo("existing-guest"));
            remember.Invoke(null, new object[] { pool, true });
            Assert.That(GuestLoginSession.ShouldResume(pool), Is.True, "Successful guest re-entry restores automatic login.");
            Assert.That(CognitoGuestIdentityStorage.Load(key), Is.EqualTo("existing-guest"));
            CognitoGuestIdentityStorage.Delete(key);
            Assert.That(GuestLoginSession.ShouldResume(pool), Is.False, "A preference without a guest identity cannot resume.");
        }
        finally
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.DeleteKey("ProjectS.GuestSession." + pool);
            PlayerPrefs.Save();
        }
    }

    [Test]
    public void CompletedProviderLinkDiscardsOnlyThePromotedGuestIdentity()
    {
        string pool = "linked-guest-test-" + Guid.NewGuid();
        string otherPool = pool + "-other";
        string key = CognitoGuestCredentialProvider.CreateIdentityStorageKey(pool);
        string otherKey = CognitoGuestCredentialProvider.CreateIdentityStorageKey(otherPool);
        var forget = typeof(GuestLoginSession).GetMethod("ForgetLinkedGuest", BindingFlags.Static | BindingFlags.NonPublic);
        try
        {
            CognitoGuestIdentityStorage.Save(key, "promoted-guest");
            CognitoGuestIdentityStorage.Save(otherKey, "unlinked-guest");

            forget.Invoke(null, new object[] { pool });

            Assert.That(GuestLoginSession.ShouldResume(pool), Is.False);
            Assert.That(CognitoGuestIdentityStorage.Load(key), Is.Empty);
            Assert.That(GuestLoginSession.ShouldResume(otherPool), Is.True);
            Assert.That(CognitoGuestIdentityStorage.Load(otherKey), Is.EqualTo("unlinked-guest"));
        }
        finally
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.DeleteKey(otherKey);
            PlayerPrefs.DeleteKey("ProjectS.GuestSession." + pool);
            PlayerPrefs.Save();
        }
    }
}
#endif
