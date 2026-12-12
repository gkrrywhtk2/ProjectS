#if UNITY_EDITOR && UNITY_IOS
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.iOS.Xcode;

public sealed class ProjectSAppleIosCapability : IPostprocessBuildWithReport
{
    public int callbackOrder => 900;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.iOS) return;
        SetOfficialDisplayName(report.summary.outputPath,
            PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS));
        var settings = ProjectSBackendSettings.LoadFromResources();
        string projectPath = PBXProject.GetPBXProjectPath(report.summary.outputPath);
        var project = new PBXProject();
        project.ReadFromFile(projectPath);
        string app = project.GetUnityMainTargetGuid();
        string framework = project.GetUnityFrameworkTargetGuid();
        project.AddFrameworkToProject(framework, "AuthenticationServices.framework", false);
        project.AddFrameworkToProject(framework, "Security.framework", false);
        string entitlements = project.GetBuildPropertyForAnyConfig(app, "CODE_SIGN_ENTITLEMENTS");
        if (string.IsNullOrEmpty(entitlements)) entitlements = "ProjectS.entitlements";
        project.WriteToFile(projectPath);
        if (settings == null) return;
        if (!ShouldAddAppleCapability(
                Environment.GetEnvironmentVariable(ProjectSBuildIdentityProcessor.DeploymentEnvironmentVariable),
                settings.MobileBuildEnvironment,
                PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS))) return;
        var capabilities = new ProjectCapabilityManager(projectPath, entitlements, null, app);
        capabilities.AddSignInWithApple();
        capabilities.WriteToFile();
    }

    public static void SetOfficialDisplayName(string outputPath, string bundleId)
    {
        if (!string.Equals(bundleId, "com.komopirates.shootshoothero", StringComparison.Ordinal)) return;
        string path = Path.Combine(outputPath, "Info.plist");
        if (!File.Exists(path)) throw new BuildFailedException("The official iOS app Info.plist is missing.");
        var plist = new PlistDocument();
        plist.ReadFromFile(path);
        plist.root.SetString("CFBundleDisplayName", "ShootShootHero");
        plist.WriteToFile(path);
    }

    public static bool ShouldAddAppleCapability(string selectedEnvironment, ProjectSBackendEnvironment fallback,
        string bundleId)
    {
        string environment = ProjectSBuildIdentityProcessor.ResolveDeploymentEnvironment(selectedEnvironment,
            fallback == ProjectSBackendEnvironment.Live ? "live" : "dev");
        return (environment == "dev" && bundleId == "com.ninedragonsgames.shootshoothero.dev")
            || (environment == "live" && bundleId == "com.komopirates.shootshoothero");
    }
}
#endif
