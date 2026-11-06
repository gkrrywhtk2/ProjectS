#if UNITY_EDITOR && UNITY_IOS
using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.iOS.Xcode;
using UnityEngine;

public sealed class ProjectSGoogleIosConfiguration : IPostprocessBuildWithReport
{
    const string DevelopmentConfiguration = "ProjectSettings/ProjectSGoogleOAuth.json";

    [Serializable]
    sealed class OAuthClients
    {
        public string iosClientId;
        public string webClientId;
    }

    public int callbackOrder => 910;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.iOS) return;
        var settings = ProjectSBackendSettings.LoadFromResources();
        if (settings == null) return;
        string environment = ProjectSBuildIdentityProcessor.ResolveDeploymentEnvironment(
            Environment.GetEnvironmentVariable(ProjectSBuildIdentityProcessor.DeploymentEnvironmentVariable),
            settings.MobileBuildEnvironment == ProjectSBackendEnvironment.Live ? "live" : "dev");
        if (environment != "dev") return;

        string ios = Environment.GetEnvironmentVariable("PROJECT_S_DEV_GOOGLE_IOS_CLIENT_ID");
        string server = Environment.GetEnvironmentVariable("PROJECT_S_DEV_GOOGLE_WEB_CLIENT_ID");
        if (string.IsNullOrEmpty(ios) && string.IsNullOrEmpty(server))
        {
            if (!File.Exists(DevelopmentConfiguration)) return;
            var clients = JsonUtility.FromJson<OAuthClients>(File.ReadAllText(DevelopmentConfiguration));
            ios = clients?.iosClientId;
            server = clients?.webClientId;
        }
        const string clientIdPattern = @"^[A-Za-z0-9-]+\.apps\.googleusercontent\.com$";
        if (!Regex.IsMatch(ios ?? "", clientIdPattern) || !Regex.IsMatch(server ?? "", clientIdPattern) || ios == server)
            throw new BuildFailedException("Set distinct development iOS and Web Google OAuth client IDs.");

        string projectPath = PBXProject.GetPBXProjectPath(report.summary.outputPath);
        var project = new PBXProject();
        project.ReadFromFile(projectPath);
        string framework = project.GetUnityFrameworkTargetGuid();
        string dependency = project.AddRemotePackageReferenceAtVersion("https://github.com/google/GoogleSignIn-iOS.git", "9.2.0");
        project.AddRemotePackageFrameworkToProject(framework, "GoogleSignIn", dependency, false);
        project.AddBuildProperty(framework, "GCC_PREPROCESSOR_DEFINITIONS", "PROJECTS_GOOGLE_SIGN_IN=1");
        AddGoogleButtonResources(project);
        project.WriteToFile(projectPath);

        string plistPath = Path.Combine(report.summary.outputPath, "Info.plist");
        var plist = new PlistDocument();
        plist.ReadFromFile(plistPath);
        plist.root.SetString("GIDClientID", ios);
        plist.root.SetString("GIDServerClientID", server);
        var types = plist.root.values.TryGetValue("CFBundleURLTypes", out PlistElement existing)
            ? existing.AsArray() : plist.root.CreateArray("CFBundleURLTypes");
        string[] segments = ios.Split('.');
        Array.Reverse(segments);
        types.AddDict().CreateArray("CFBundleURLSchemes").AddString(string.Join(".", segments));
        plist.WriteToFile(plistPath);
    }

    static void AddGoogleButtonResources(PBXProject project)
    {
        // The package is linked by UnityFramework, but its button looks for this bundle in the app.
        const string bundle = "GoogleSignIn_GoogleSignIn.bundle";
        string app = project.GetUnityMainTargetGuid();
        string file = project.AddFile(bundle, bundle, PBXSourceTree.Build);
        project.AddFileToBuildSection(app, project.GetResourcesBuildPhaseByTarget(app), file);
    }
}
#endif
