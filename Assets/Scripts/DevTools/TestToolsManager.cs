using UnityEngine;

/// <summary>
/// Switches the in-game test tools (the "=" buttons and cheat panels) off for store builds.
/// Tick <see cref="releaseBuild"/> in the inspector before building for release.
/// </summary>
[DefaultExecutionOrder(-1000)]
public class TestToolsManager : MonoBehaviour
{
    [Header("Release")]
    [Tooltip("Check this when building for release: hides the test buttons/panels and blocks test commands.")]
    [SerializeField] private bool releaseBuild;

    [Header("Hidden in release builds")]
    [SerializeField] private GameObject[] hiddenInRelease = System.Array.Empty<GameObject>();
    [SerializeField] private Behaviour[] disabledInRelease = System.Array.Empty<Behaviour>();

    /// <summary>True when this scene was built as a release build. Test commands should refuse to run.</summary>
    public static bool IsReleaseBuild { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        IsReleaseBuild = false;
    }

    void Awake()
    {
        IsReleaseBuild = releaseBuild;
        ApplyReleaseState();
    }

    void Start()
    {
        ApplyReleaseState();
    }

    void LateUpdate()
    {
        // Other scripts may re-open a test panel; keep them closed.
        ApplyReleaseState();
    }

    void ApplyReleaseState()
    {
        if (!releaseBuild)
        {
            return;
        }

        foreach (GameObject target in hiddenInRelease)
        {
            if (target != null && target.activeSelf)
            {
                target.SetActive(false);
            }
        }

        foreach (Behaviour target in disabledInRelease)
        {
            if (target != null && target.enabled)
            {
                target.enabled = false;
            }
        }
    }
}
