using System;
using UnityEngine;
using UnityEngine.Serialization;

public enum ProjectSBackendEnvironment
{
    Development,
    Live
}

/// <summary>
/// Environment-specific connection details for the guest bootstrap backend.
/// The endpoint and identity-pool ID are not secrets; long-lived AWS credentials
/// must never be stored in this asset or in the client.
/// </summary>
[CreateAssetMenu(
    fileName = "ProjectSBackendSettings",
    menuName = "ProjectS/Backend/Guest Bootstrap Settings")]
public sealed class ProjectSBackendSettings : ScriptableObject
{
    public const string ResourcesPath = "ProjectSBackendSettings";

    [Header("Internal tester feature flag")]
    [SerializeField] private bool enableForInternalTesters;
    [SerializeField] private bool blockGameplayEntryUntilHandshakeForInternalTesters = true;
    [SerializeField] private bool enableUserProfileRemoteOwnershipForInternalTesters = true;
    [SerializeField] private bool enableWalletAndRuneRemoteOwnershipForInternalTesters;
    [SerializeField] private bool enableHeroProgressRemoteOwnershipForInternalTesters;
    [SerializeField] private bool enableSkillProgressRemoteOwnershipForInternalTesters;
    [SerializeField] private bool enableStageProgressRemoteOwnershipForInternalTesters;
    [SerializeField] private bool enableBoxProgressRemoteOwnershipForInternalTesters;

    [Header("Mobile build environment")]
    [SerializeField] private ProjectSBackendEnvironment mobileBuildEnvironment;
    [SerializeField] private string environment = "dev";
    [Header("Development backend")]
    [FormerlySerializedAs("region")]
    [SerializeField] private string developmentRegion = "ap-northeast-2";
    [FormerlySerializedAs("identityPoolId")]
    [SerializeField] private string developmentIdentityPoolId;
    [FormerlySerializedAs("apiEndpoint")]
    [SerializeField] private string developmentApiEndpoint;
    [Header("Live backend")]
    [SerializeField] private string liveRegion = "ap-northeast-2";
    [SerializeField] private string liveIdentityPoolId;
    [SerializeField] private string liveApiEndpoint;
    [SerializeField, Min(0)] private int clientBuild = 1;
    [SerializeField, Min(3)] private int requestTimeoutSeconds = 10;
    [SerializeField, Range(0, 4)] private int requestRetryCount = 2;

    public bool EnableForInternalTesters => enableForInternalTesters;
    public bool BlockGameplayEntryUntilHandshakeForInternalTesters =>
        blockGameplayEntryUntilHandshakeForInternalTesters;
    public bool EnableUserProfileRemoteOwnershipForInternalTesters =>
        enableUserProfileRemoteOwnershipForInternalTesters;
    public bool EnableWalletAndRuneRemoteOwnershipForInternalTesters =>
        enableWalletAndRuneRemoteOwnershipForInternalTesters;
    public bool EnableHeroProgressRemoteOwnershipForInternalTesters =>
        enableHeroProgressRemoteOwnershipForInternalTesters;
    public bool EnableSkillProgressRemoteOwnershipForInternalTesters =>
        enableSkillProgressRemoteOwnershipForInternalTesters;
    public bool EnableStageProgressRemoteOwnershipForInternalTesters =>
        enableStageProgressRemoteOwnershipForInternalTesters;
    public bool EnableBoxProgressRemoteOwnershipForInternalTesters =>
        enableBoxProgressRemoteOwnershipForInternalTesters;
    public ProjectSBackendEnvironment MobileBuildEnvironment => mobileBuildEnvironment;
    public string Environment => ActiveEnvironment;
    public string Region => GetRegionForEnvironment(ActiveEnvironment);
    public string IdentityPoolId => GetIdentityPoolIdForEnvironment(ActiveEnvironment);
    public string ClientVersion => Application.version?.Trim();
    public int ClientBuild => Mathf.Max(0, clientBuild);
    public int RequestTimeoutSeconds => Mathf.Clamp(requestTimeoutSeconds, 3, 30);
    public int RequestRetryCount => Mathf.Clamp(requestRetryCount, 0, 4);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Region)
        && !string.IsNullOrWhiteSpace(IdentityPoolId)
        && TryGetApiEndpoint(out _);

    string ActiveEnvironment
    {
        get
        {
#if UNITY_EDITOR
            return "dev";
#else
            return NormalizeEnvironment(environment);
#endif
        }
    }

    /// <summary>
    /// Controls internal-tester backend networking. The entry gate uses
    /// <see cref="RequiresSuccessfulHandshakeForCurrentBuild"/> independently.
    /// </summary>
    public bool IsEnabledForCurrentBuild
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTS_CLOSED_TEST_BUILD || PROJECTS_BACKEND_BUILD
            return enableForInternalTesters && IsConfigured;
#else
            return false;
#endif
        }
    }

    /// <summary>
    /// Production builds always fail closed: Main cannot load until a guest
    /// handshake succeeds. Editor, development, and explicitly tagged closed-
    /// test builds and the isolated Google-account live trial opt in through
    /// the internal-tester flag so ordinary production releases retain their
    /// configured behavior.
    /// </summary>
    public bool RequiresSuccessfulHandshakeForCurrentBuild
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTS_CLOSED_TEST_BUILD || PROJECTS_BACKEND_BUILD || PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
            return BackendEntryGatePolicy.RequiresSuccessfulHandshake(
                true,
                enableForInternalTesters,
                blockGameplayEntryUntilHandshakeForInternalTesters);
#else
            return BackendEntryGatePolicy.RequiresSuccessfulHandshake(false, false, false);
#endif
        }
    }

    /// <summary>
    /// Profile migration and write-through cache validation stays behind a
    /// separate development flag until paid profile changes can be combined
    /// atomically with the authoritative wallet command.
    /// </summary>
    public bool IsRemoteUserProfileOwnershipEnabledForCurrentBuild
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTS_CLOSED_TEST_BUILD || PROJECTS_BACKEND_BUILD
            return enableForInternalTesters
                && enableUserProfileRemoteOwnershipForInternalTesters
                // Once RenameProfile is enabled, profile writes must be
                // coupled to the authoritative wallet command rather than
                // using the older standalone PUT /profile route.
                && !enableWalletAndRuneRemoteOwnershipForInternalTesters
                && IsConfigured;
#else
            return false;
#endif
        }
    }

    /// <summary>
    /// Enables only the wallet/rune migration and the first atomic commands
    /// for explicitly opted-in internal testers.  It remains false by default
    /// until the dev API deployment and isolated-account tests pass.
    /// </summary>
    public bool IsRemoteWalletAndRuneOwnershipEnabledForCurrentBuild
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTS_CLOSED_TEST_BUILD || PROJECTS_BACKEND_BUILD
            return enableForInternalTesters
                && enableWalletAndRuneRemoteOwnershipForInternalTesters
                && IsConfigured;
#else
            return false;
#endif
        }
    }

    /// <summary>
    /// Hero progress depends on the same authenticated economy boundary as
    /// Wallet/Rune.  It is a separate rollout switch so local reward sources
    /// cannot be accidentally treated as server-authoritative before the
    /// stage/reward command work is enabled.
    /// </summary>
    public bool IsRemoteHeroProgressOwnershipEnabledForCurrentBuild
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTS_CLOSED_TEST_BUILD || PROJECTS_BACKEND_BUILD
            return enableHeroProgressRemoteOwnershipForInternalTesters
                && IsRemoteWalletAndRuneOwnershipEnabledForCurrentBuild;
#else
            return false;
#endif
        }
    }

    /// <summary>
    /// Skill ownership is rolled out before Stage because a stage reward box
    /// can grant skill pieces. It stays opt-in for internal testers.
    /// </summary>
    public bool IsRemoteSkillProgressOwnershipEnabledForCurrentBuild
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTS_CLOSED_TEST_BUILD || PROJECTS_BACKEND_BUILD
            return enableSkillProgressRemoteOwnershipForInternalTesters
                && IsRemoteWalletAndRuneOwnershipEnabledForCurrentBuild;
#else
            return false;
#endif
        }
    }

    /// <summary>
    /// Stage completion and reward claims require the server-owned Skill
    /// aggregate as well as the existing wallet/rune boundary.
    /// </summary>
    public bool IsRemoteStageProgressOwnershipEnabledForCurrentBuild
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTS_CLOSED_TEST_BUILD || PROJECTS_BACKEND_BUILD
            return enableStageProgressRemoteOwnershipForInternalTesters
                && IsRemoteSkillProgressOwnershipEnabledForCurrentBuild;
#else
            return false;
#endif
        }
    }

    /// <summary>
    /// Box level and selected skin share the authenticated economy command
    /// boundary. This remains independently opt-in for legacy internal-test
    /// accounts, while SERVER_ONLY_V1 always uses its server aggregate.
    /// </summary>
    public bool IsRemoteBoxProgressOwnershipEnabledForCurrentBuild
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || PROJECTS_CLOSED_TEST_BUILD || PROJECTS_BACKEND_BUILD
            return enableBoxProgressRemoteOwnershipForInternalTesters
                && IsRemoteStageProgressOwnershipEnabledForCurrentBuild;
#else
            return false;
#endif
        }
    }

    public bool TryGetApiEndpoint(out Uri endpoint)
    {
        return TryGetApiEndpointForEnvironment(ActiveEnvironment, out endpoint);
    }

    public bool TryGetApiEndpointForEnvironment(string requestedEnvironment, out Uri endpoint)
    {
        endpoint = null;
        string configuredEndpoint = GetApiEndpointForEnvironment(requestedEnvironment);
        if (string.IsNullOrWhiteSpace(configuredEndpoint)
            || !Uri.TryCreate(configuredEndpoint.Trim(), UriKind.Absolute, out Uri parsed)
            || !string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        endpoint = parsed;
        return true;
    }

    public string GetRegionForEnvironment(string requestedEnvironment)
    {
        return IsLiveEnvironment(requestedEnvironment)
            ? liveRegion?.Trim()
            : developmentRegion?.Trim();
    }

    public string GetIdentityPoolIdForEnvironment(string requestedEnvironment)
    {
        return IsLiveEnvironment(requestedEnvironment)
            ? liveIdentityPoolId?.Trim()
            : developmentIdentityPoolId?.Trim();
    }

    public string GetApiEndpointForEnvironment(string requestedEnvironment)
    {
        return IsLiveEnvironment(requestedEnvironment)
            ? liveApiEndpoint?.Trim()
            : developmentApiEndpoint?.Trim();
    }

    public bool IsEnvironmentConfigured(string requestedEnvironment)
    {
        string normalizedEnvironment = ProjectSClientPlatform.NormalizeEnvironment(requestedEnvironment);
        if (!string.Equals(normalizedEnvironment, "dev", StringComparison.Ordinal)
            && !string.Equals(normalizedEnvironment, "live", StringComparison.Ordinal))
        {
            return false;
        }

        string region = GetRegionForEnvironment(normalizedEnvironment);
        string identityPoolId = GetIdentityPoolIdForEnvironment(normalizedEnvironment);
        if (string.IsNullOrWhiteSpace(region)
            || !IdentityPoolMatchesRegion(identityPoolId, region)
            || !TryGetApiEndpointForEnvironment(normalizedEnvironment, out Uri endpoint))
        {
            return false;
        }

        string[] pathSegments = endpoint.AbsolutePath.Trim('/').Split('/');
        return pathSegments.Length > 0
            && string.Equals(pathSegments[pathSegments.Length - 1], normalizedEnvironment, StringComparison.Ordinal);
    }

    static bool IdentityPoolMatchesRegion(string identityPoolId, string region)
    {
        if (string.IsNullOrWhiteSpace(identityPoolId))
        {
            return false;
        }

        int separator = identityPoolId.IndexOf(':');
        return separator > 0
            && string.Equals(identityPoolId.Substring(0, separator), region, StringComparison.Ordinal)
            && Guid.TryParse(identityPoolId.Substring(separator + 1), out _);
    }

    public static ProjectSBackendSettings LoadFromResources()
    {
        return Resources.Load<ProjectSBackendSettings>(ResourcesPath);
    }

    void OnValidate()
    {
        developmentRegion = developmentRegion?.Trim();
        developmentIdentityPoolId = developmentIdentityPoolId?.Trim();
        developmentApiEndpoint = developmentApiEndpoint?.Trim().TrimEnd('/');
        liveRegion = liveRegion?.Trim();
        liveIdentityPoolId = liveIdentityPoolId?.Trim();
        liveApiEndpoint = liveApiEndpoint?.Trim().TrimEnd('/');
        clientBuild = Mathf.Max(0, clientBuild);
        requestTimeoutSeconds = Mathf.Clamp(requestTimeoutSeconds, 3, 30);
        requestRetryCount = Mathf.Clamp(requestRetryCount, 0, 4);
    }

    static bool IsLiveEnvironment(string value)
    {
        return string.Equals(NormalizeEnvironment(value), "live", StringComparison.Ordinal);
    }

    static string NormalizeEnvironment(string value)
    {
        string normalized = ProjectSClientPlatform.NormalizeEnvironment(value);
        return string.Equals(normalized, ProjectSClientPlatform.Unknown, StringComparison.Ordinal)
            ? "dev"
            : normalized;
    }

#if UNITY_EDITOR
    public void SetGeneratedBuildIdentity(string generatedEnvironment, int generatedBuild)
    {
        environment = NormalizeEnvironment(generatedEnvironment);
        clientBuild = Mathf.Max(1, generatedBuild);
    }
#endif
}

/// <summary>
/// Keeps the release policy independent from a mutable inspector flag. A
/// release build must never silently fall back to offline game entry.
/// </summary>
public static class BackendEntryGatePolicy
{
    public static bool RequiresSuccessfulHandshake(
        bool isEditorOrDevelopmentBuild,
        bool internalTesterEnabled,
        bool blockGameplayEntryForInternalTesters)
    {
        return !isEditorOrDevelopmentBuild
            || (internalTesterEnabled && blockGameplayEntryForInternalTesters);
    }
}
