using NUnit.Framework;
using UnityEngine;

public sealed class EditorFirstLaunchTestTests
{
    const string Pool = "editor-isolation-test-pool";
    const string RawKey = "ProjectS.EditorFirstLaunch.Tests.legacy-ui";
    string identityKey;
    bool hadIdentity, hadRaw;
    string previousIdentity, previousRaw;

    [SetUp]
    public void SetUp()
    {
        Assert.That(EditorFirstLaunchTest.Active, Is.False);
        identityKey = CognitoGuestCredentialProvider.CreateIdentityStorageKey(Pool);
        hadIdentity = PlayerPrefs.HasKey(identityKey); previousIdentity = PlayerPrefs.GetString(identityKey, "");
        hadRaw = PlayerPrefs.HasKey(RawKey); previousRaw = PlayerPrefs.GetString(RawKey, "");
        PlayerPrefs.SetString(identityKey, "original-account");
        PlayerPrefs.SetString(RawKey, "original-state");
        EditorFirstLaunchTest.Begin();
    }

    [TearDown]
    public void TearDown()
    {
        EditorFirstLaunchTest.End();
        if (hadIdentity) PlayerPrefs.SetString(identityKey, previousIdentity); else PlayerPrefs.DeleteKey(identityKey);
        if (hadRaw) PlayerPrefs.SetString(RawKey, previousRaw); else PlayerPrefs.DeleteKey(RawKey);
    }

    [Test]
    public void NewTestSessionDoesNotReadOrOverwriteNormalGuestOrTerms()
    {
        Assert.That(GuestLoginSession.IsFirstLaunch(Pool), Is.True);
        Assert.That(GuestLoginSession.ShouldResume(Pool), Is.False);
        Assert.That(CognitoGuestIdentityStorage.Load(identityKey), Is.Empty);
        Assert.That(TermsAgreementStore.IsCurrent, Is.False);
        CognitoGuestIdentityStorage.Save(identityKey, "test-account");
        TermsAgreementStore.Accept();
        Assert.That(TermsAgreementStore.IsCurrent, Is.True);
        Assert.That(GuestLoginSession.ShouldResume(Pool), Is.True);
        Assert.That(PlayerPrefs.GetString(identityKey), Is.EqualTo("original-account"));
        EditorFirstLaunchTest.End();
        Assert.That(CognitoGuestIdentityStorage.Load(identityKey), Is.EqualTo("original-account"));
        EditorFirstLaunchTest.Begin();
        Assert.That(GuestLoginSession.IsFirstLaunch(Pool), Is.True);
        Assert.That(CognitoGuestIdentityStorage.Load(identityKey), Is.Empty);
        Assert.That(TermsAgreementStore.IsCurrent, Is.False);
    }

    [Test]
    public void LegacyUiPreferencesAreIsolatedAndCleanedUp()
    {
        string isolated = EditorFirstLaunchTest.IsolatePreference(RawKey);
        Assert.That(isolated, Is.Not.EqualTo(RawKey));
        PlayerPrefs.SetString(isolated, "test-state");
        EditorFirstLaunchTest.End();
        Assert.That(PlayerPrefs.HasKey(isolated), Is.False);
        Assert.That(PlayerPrefs.GetString(RawKey), Is.EqualTo("original-state"));
    }
}
