using System;
using UnityEngine;

/// <summary>
/// Temporary test identity, not a secret or device authentication. The
/// server must separately enforce the approved identity and network boundary.
/// Normal builds must never package this configuration or enable its symbol.
/// </summary>
[Serializable]
public sealed class ProjectSInternalBillingTestConfig
{
    public string environment;
    public string packageName;
    public string identityPoolId;
    public string identityId;

    public static string Validate(ProjectSInternalBillingTestConfig config, string environment,
        string packageName, string poolId, string region)
    {
        if (config == null || environment != "live" || config.environment != "live"
            || packageName != "com.ninedragonsgames.shootshoothero" || config.packageName != packageName
            || string.IsNullOrWhiteSpace(poolId) || config.identityPoolId != poolId
            || string.IsNullOrWhiteSpace(region) || !ValidRegionalId(poolId, region)
            || !ValidRegionalId(config.identityId, region))
            throw new InvalidOperationException("The internal billing test identity configuration is invalid.");
        return config.identityId;
    }

    public static void ValidateReturnedIdentity(string expected, string returned)
    {
        if (string.IsNullOrEmpty(expected) || !string.Equals(expected, returned, StringComparison.Ordinal))
            throw new InvalidOperationException("The internal billing test identity changed.");
    }

    static bool ValidRegionalId(string value, string region)
    {
        string prefix = region + ":";
        return value != null && value.StartsWith(prefix, StringComparison.Ordinal)
            && Guid.TryParse(value.Substring(prefix.Length), out Guid id)
            && string.Equals(value, prefix + id.ToString("D"), StringComparison.Ordinal);
    }

#if PROJECTS_INTERNAL_BILLING_TEST
    public static string LoadRequired(ProjectSBackendSettings settings)
    {
        TextAsset asset = Resources.Load<TextAsset>("ProjectSInternalBillingTest");
        if (asset == null) throw new InvalidOperationException("The internal billing test configuration is missing.");
        ProjectSInternalBillingTestConfig config;
        try { config = JsonUtility.FromJson<ProjectSInternalBillingTestConfig>(asset.text); }
        catch (Exception) { throw new InvalidOperationException("The internal billing test configuration is invalid."); }
        return Validate(config, settings.Environment, Application.identifier, settings.IdentityPoolId, settings.Region);
    }
#endif
}
