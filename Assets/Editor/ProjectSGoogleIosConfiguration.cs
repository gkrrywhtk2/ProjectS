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
    const string LiveConfiguration = "ProjectSettings/ProjectSLiveGoogleOAuth.json";

    [Serializable]
    sealed class OAuthClients
    {
        public string iosClientId;
        public string webClientId;
        public string iosServerClientId;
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
        if (environment != "dev" && environment != "live")
            throw new BuildFailedException("iOS Google sign-in requires a recognized environment.");
        bool live = environment == "live";
        string configurationPath = live ? LiveConfiguration : DevelopmentConfiguration;
        string variablePrefix = live ? "PROJECT_S_LIVE_GOOGLE_" : "PROJECT_S_DEV_GOOGLE_";
        string ios = Environment.GetEnvironmentVariable(variablePrefix + "IOS_CLIENT_ID");
        string server = Environment.GetEnvironmentVariable(variablePrefix + "WEB_CLIENT_ID");
        if (string.IsNullOrEmpty(ios) && string.IsNullOrEmpty(server))
        {
            if (!File.Exists(configurationPath))
                throw new BuildFailedException($"{environment} iOS builds require Google OAuth configuration in {configurationPath} or the {variablePrefix}* environment variables.");
            var clients = JsonUtility.FromJson<OAuthClients>(File.ReadAllText(configurationPath));
            ios = clients?.iosClientId;
            // Android LIVE keeps its existing web audience during migration.
            // iOS uses the web client in the same project as its iOS client.
            server = live ? clients?.iosServerClientId : clients?.webClientId;
        }
        const string clientIdPattern = @"^[0-9]+-[A-Za-z0-9_-]+\.apps\.googleusercontent\.com$";
        if (!Regex.IsMatch(ios ?? "", clientIdPattern) || !Regex.IsMatch(server ?? "", clientIdPattern) || ios == server
            || ios.Split('-')[0] != server.Split('-')[0])
            throw new BuildFailedException($"Set distinct {environment} iOS and Web Google OAuth client IDs from the same project.");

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
