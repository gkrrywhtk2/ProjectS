#if UNITY_INCLUDE_TESTS
using NUnit.Framework;

public sealed class GoogleAndroidAuthConfigurationTests
{
    [Test]
    public void DisabledAndMissingConfigurationsCannotEnableAndroidGoogleAuth()
    {
        Assert.That(new GoogleAndroidAuthConfiguration().IsValid(), Is.False);
        Assert.That(new GoogleAndroidAuthConfiguration {
            enabled = false, serverClientId = "12345-abc123.apps.googleusercontent.com" }.IsValid(), Is.False);
        Assert.That(new GoogleAndroidAuthConfiguration { enabled = true }.IsValid(), Is.False);
        Assert.That(new GoogleAndroidAuthConfiguration { enabled = true,
            serverClientId = "123-" + new string('a', 256) + ".apps.googleusercontent.com" }.IsValid(), Is.False);
    }

    [TestCase("12345-abc123.apps.googleusercontent.com", true)]
    [TestCase("not-an-oauth-client", false)]
    [TestCase("abc-abc123.apps.googleusercontent.com", false)]
    [TestCase("12345-.apps.googleusercontent.com", false)]
    [TestCase("12345-abc123.apps.googleusercontent.com.example.org", false)]
    [TestCase(" 12345-abc123.apps.googleusercontent.com", false)]
    public void RequiresAnExplicitWebClientId(string clientId, bool expected)
    {
        Assert.That(new GoogleAndroidAuthConfiguration { enabled = true, serverClientId = clientId }.IsValid(), Is.EqualTo(expected));
    }

    [TestCase("dev", "dev", "dev", true)]
    [TestCase("dev", "closed-test", "production", true)]
    [TestCase("live", "production-live", "production", true)]
    [TestCase("live", "dev", "dev", false)]
    [TestCase("live", "closed-test", "production", false)]
    [TestCase("dev", "production-live", "production", false)]
    [TestCase("dev", "dev", "production", false)]
    [TestCase("dev", null, "dev", false)]
    public void AndroidAuthBridgeRequiresAnApprovedEnvironmentFlavorAndIdentity(
        string environment, string flavor, string identity, bool expected)
    {
        Assert.That(ProjectSBuildIdentityProcessor.IsGoogleAuthFlavorAllowed(environment, flavor, identity),
            Is.EqualTo(expected));
    }
}
#endif
