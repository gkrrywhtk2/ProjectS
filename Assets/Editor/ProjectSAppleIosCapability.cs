#if UNITY_EDITOR && UNITY_IOS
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
        if (settings == null || settings.MobileBuildEnvironment != ProjectSBackendEnvironment.Development) return;
        var capabilities = new ProjectCapabilityManager(projectPath, entitlements, null, app);
        capabilities.AddSignInWithApple();
        capabilities.WriteToFile();
    }
}
#endif
