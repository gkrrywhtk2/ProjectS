using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
#endif

/// <summary>Stages the StoreKit refund tool only in the explicitly selected internal QA build.</summary>
public sealed class ProjectSRefundQABuildProcessor : IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    const string Profile = "ios-live-refund-qa";
    const string Symbol = "PROJECTS_IOS_REFUND_QA";
    const string Scheme = "shootshoothero-refund-qa";
    const string Marker = "ProjectSRefundQAEnabled";
    const string History = "SKIncludeConsumableInAppPurchaseHistory";
    public int callbackOrder => 1000;

    public void OnPreprocessBuild(BuildReport report)
    {
        // QA is an extra player define in the isolated build, never a setting
        // persisted in the developer's project or inherited by normal builds.
        foreach (var target in new[] { NamedBuildTarget.iOS, NamedBuildTarget.Android })
            if ((PlayerSettings.GetScriptingDefineSymbols(target) ?? "").Split(';')
                .Any(value => string.Equals(value.Trim(), Symbol, StringComparison.Ordinal)))
                throw new BuildFailedException("The refund QA symbol must not be stored in PlayerSettings.");
        string profile = Environment.GetEnvironmentVariable("PROJECTS_BUILD_PROFILE");
        if (profile != Profile) return;
        if (report.summary.platform != BuildTarget.iOS
            || Environment.GetEnvironmentVariable("PROJECTS_ENVIRONMENT") != "live"
            || Environment.GetEnvironmentVariable("PROJECTS_APPLICATION_IDENTITY") != "production"
            || Environment.GetEnvironmentVariable("PROJECTS_IOS_APPLICATION_ID") != "com.komopirates.shootshoothero"
            || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PROJECTS_TESTFLIGHT_XCODE_PATH")))
            throw new BuildFailedException("Refund QA requires the isolated internal iOS LIVE profile.");
        if (!File.Exists("Tools/TestFlight/RefundQA/ProjectSRefundQA.swift"))
            throw new BuildFailedException("Refund QA native source is missing from the isolated project.");
    }

    public void OnPostprocessBuild(BuildReport report)
    {
#if UNITY_IOS
        if (report.summary.platform != BuildTarget.iOS) return;
        string output = report.summary.outputPath;
        string plistPath = Path.Combine(output, "Info.plist");
        var plist = new PlistDocument();
        plist.ReadFromFile(plistPath);
        bool qa = Environment.GetEnvironmentVariable("PROJECTS_BUILD_PROFILE") == Profile;
        var types = plist.root.values.TryGetValue("CFBundleURLTypes", out var existing)
            ? existing.AsArray() : null;
        bool hasScheme = types != null && types.values.Any(element =>
        {
            var dict = element.AsDict();
            return dict.values.TryGetValue("CFBundleURLSchemes", out var schemes)
                   && schemes.AsArray().values.Any(value => value.AsString() == Scheme);
        });
        if (!qa)
        {
            if (hasScheme || plist.root.values.ContainsKey(Marker) || plist.root.values.ContainsKey(History))
                throw new BuildFailedException("Refund QA configuration leaked into a non-QA iOS build.");
            return;
        }
        if (hasScheme || plist.root.values.ContainsKey(Marker) || plist.root.values.ContainsKey(History))
            throw new BuildFailedException("Unexpected existing refund QA plist settings.");
        types ??= plist.root.CreateArray("CFBundleURLTypes");
        var url = types.AddDict();
        url.SetString("CFBundleURLName", "ProjectS Refund QA");
        url.CreateArray("CFBundleURLSchemes").AddString(Scheme);
        plist.root.SetBoolean(Marker, true);
        plist.root.SetBoolean(History, true);
        plist.WriteToFile(plistPath);

        string source = Path.GetFullPath("Tools/TestFlight/RefundQA/ProjectSRefundQA.swift");
        string relative = "Libraries/RefundQA/ProjectSRefundQA.swift";
        string destination = Path.Combine(output, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        File.Copy(source, destination, false);
        string projectPath = PBXProject.GetPBXProjectPath(output);
        var project = new PBXProject();
        project.ReadFromFile(projectPath);
        string framework = project.GetUnityFrameworkTargetGuid();
        string app = project.GetUnityMainTargetGuid();
        string file = project.AddFile(relative, relative);
        project.AddFileToBuild(framework, file);
        project.AddFrameworkToProject(framework, "StoreKit.framework", false);
        project.SetBuildProperty(framework, "SWIFT_VERSION", "5.0");
        project.SetBuildProperty(framework, "CLANG_ENABLE_MODULES", "YES");
        project.AddBuildProperty(framework, "SWIFT_ACTIVE_COMPILATION_CONDITIONS", Symbol);
        project.AddBuildProperty(framework, "GCC_PREPROCESSOR_DEFINITIONS", Symbol + "=1");
        project.SetBuildProperty(app, "ALWAYS_EMBED_SWIFT_STANDARD_LIBRARIES", "YES");
        project.WriteToFile(projectPath);
        UnityEngine.Debug.Log("[ProjectSRefundQA] staged internal-only Sandbox refund bridge and URL scheme");
#else
        if (Environment.GetEnvironmentVariable("PROJECTS_BUILD_PROFILE") == Profile)
            throw new BuildFailedException("Refund QA requires the Unity iOS build target.");
#endif
    }
}
