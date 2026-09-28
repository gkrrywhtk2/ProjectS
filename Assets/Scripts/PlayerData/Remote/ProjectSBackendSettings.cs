using System;
using UnityEngine;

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

    [Header("AWS development environment")]
    [SerializeField] private string environment = "dev";
    [SerializeField] private string region = "ap-northeast-2";
    [SerializeField] private string identityPoolId;
    [SerializeField] private string apiEndpoint;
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
    public string Region => region?.Trim();
    public string Environment => ProjectSClientPlatform.NormalizeEnvironment(environment);
    public string IdentityPoolId => identityPoolId?.Trim();
    public string ClientVersion => Application.version?.Trim();
    public int ClientBuild => Mathf.Max(0, clientBuild);
    public int RequestTimeoutSeconds => Mathf.Clamp(requestTimeoutSeconds, 3, 30);
    public int RequestRetryCount => Mathf.Clamp(requestRetryCount, 0, 4);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Region)
        && !string.IsNullOrWhiteSpace(IdentityPoolId)
        && TryGetApiEndpoint(out _);

    /// <summary>
    /// Controls internal-tester backend networking. The entry gate uses
    /// <see cref="RequiresSuccessfulHandshakeForCurrentBuild"/> independently.
    /// </summary>
    public bool IsEnabledForCurrentBuild
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return enableForInternalTesters && IsConfigured;
#else
            return false;
#endif
        }
    }

    /// <summary>
    /// Production builds always fail closed: Main cannot load until a guest
    /// handshake succeeds. Editor and development builds opt in through the
    /// internal-tester flag so ordinary local iteration can remain offline.
    /// </summary>
    public bool RequiresSuccessfulHandshakeForCurrentBuild
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return enableBoxProgressRemoteOwnershipForInternalTesters
                && IsRemoteStageProgressOwnershipEnabledForCurrentBuild;
#else
            return false;
#endif
        }
    }

    public bool TryGetApiEndpoint(out Uri endpoint)
    {
        endpoint = null;
        if (string.IsNullOrWhiteSpace(apiEndpoint)
            || !Uri.TryCreate(apiEndpoint.Trim(), UriKind.Absolute, out Uri parsed)
            || !string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        endpoint = parsed;
        return true;
    }

    public static ProjectSBackendSettings LoadFromResources()
    {
        return Resources.Load<ProjectSBackendSettings>(ResourcesPath);
    }

    void OnValidate()
    {
        environment = ProjectSClientPlatform.NormalizeEnvironment(environment);
        region = region?.Trim();
        identityPoolId = identityPoolId?.Trim();
        apiEndpoint = apiEndpoint?.Trim().TrimEnd('/');
        clientBuild = Mathf.Max(0, clientBuild);
        requestTimeoutSeconds = Mathf.Clamp(requestTimeoutSeconds, 3, 30);
        requestRetryCount = Mathf.Clamp(requestRetryCount, 0, 4);
    }

#if UNITY_EDITOR
    public void SetGeneratedBuildIdentity(string generatedEnvironment, int generatedBuild)
    {
        environment = ProjectSClientPlatform.NormalizeEnvironment(generatedEnvironment);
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
