using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Runs the same read-only localization checks from player builds and CI.</summary>
public sealed class ProjectSLocalizationBuildProcessor : IPreprocessBuildWithReport
{
    // Unity clears its Temp directory on batch shutdown; CI reports must survive that shutdown.
    public const string DefaultReportPath = "Logs/LocalizationValidationReport.json";
    public int callbackOrder => -1500;

    public void OnPreprocessBuild(BuildReport report) =>
        ThrowIfErrors(ProjectSLocalizationValidator.Validate());

    public static void ValidateForCI()
    {
        try
        {
            string path = ResolveReportPath(Environment.GetCommandLineArgs());
            ProjectSLocalizationValidationReport report = ProjectSLocalizationValidator.Validate();
            WriteReport(report, path);
            Debug.Log("[Localization] " + Summary(report) + " Report: " + path);
            ThrowIfErrors(report);
        }
        catch (Exception exception)
        {
            if (!Application.isBatchMode) throw;
            Debug.LogException(exception);
            EditorApplication.Exit(1);
        }
    }

    public static void ThrowIfErrors(ProjectSLocalizationValidationReport report)
    {
        if (report == null) throw new ArgumentNullException(nameof(report));
        if (!report.HasErrors) return;
        string details = string.Join("\n", report.issues
            .Where(issue => issue.severity == ProjectSLocalizationValidationSeverity.Error)
            .Take(12).Select(issue => $"[{issue.code}] {issue.message} ({issue.assetPath}:{issue.line})"));
        throw new BuildFailedException("Localization validation failed: " + Summary(report) + "\n" + details);
    }

    public static string Summary(ProjectSLocalizationValidationReport report) =>
        $"{report.localeCount} locales, {report.collectionCount} collections, {report.tableCount} tables, " +
        $"{report.keyCount} keys, {report.translationCount} translations, {report.referenceCount} references; " +
        $"{report.ErrorCount} errors, {report.WarningCount} warnings.";

    public static string ResolveReportPath(string[] arguments)
    {
        if (arguments == null) throw new ArgumentNullException(nameof(arguments));
        string requested = DefaultReportPath;
        bool specified = false;
        for (int index = 0; index < arguments.Length; index++)
        {
            if (!string.Equals(arguments[index], "-localizationReport", StringComparison.Ordinal)) continue;
            if (specified || index + 1 >= arguments.Length || string.IsNullOrWhiteSpace(arguments[index + 1])
                || arguments[index + 1].StartsWith("-", StringComparison.Ordinal))
                throw new ArgumentException("Use -localizationReport once, followed by a JSON report path.");
            requested = arguments[++index];
            specified = true;
        }
        if (!string.Equals(Path.GetExtension(requested), ".json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The localization report path must end in .json.");
        return Path.GetFullPath(Path.IsPathRooted(requested) ? requested
            : Path.Combine(Path.GetDirectoryName(Application.dataPath), requested));
    }

    public static void WriteReport(ProjectSLocalizationValidationReport report, string path) =>
        WriteJson(path, CreateReportJson(report));

    public static string CreateReportJson(ProjectSLocalizationValidationReport report)
    {
        if (report == null) throw new ArgumentNullException(nameof(report));
        var snapshot = new ReportSnapshot
        {
            localeCount = report.localeCount, collectionCount = report.collectionCount,
            tableCount = report.tableCount, keyCount = report.keyCount,
            translationCount = report.translationCount, referenceCount = report.referenceCount,
            errorCount = report.ErrorCount, warningCount = report.WarningCount,
            issues = report.issues.OrderByDescending(issue => issue.severity)
                .ThenBy(issue => issue.assetPath, StringComparer.Ordinal).ThenBy(issue => issue.line)
                .ThenBy(issue => issue.code, StringComparer.Ordinal).ThenBy(issue => issue.message, StringComparer.Ordinal)
                .Select(issue => new IssueSnapshot
                {
                    severity = issue.severity.ToString(), code = issue.code, message = issue.message,
                    assetPath = issue.assetPath, objectPath = issue.objectPath, line = issue.line
                }).ToArray()
        };
        return JsonUtility.ToJson(snapshot, true).Replace("\r\n", "\n") + "\n";
    }

    internal static void WriteJson(string path, string json)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("An output path is required.", nameof(path));
        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
        File.WriteAllText(fullPath, json, new UTF8Encoding(false));
    }

    [Serializable]
    sealed class ReportSnapshot
    {
        public int schemaVersion = 1;
        public int localeCount, collectionCount, tableCount, keyCount, translationCount, referenceCount;
        public int errorCount, warningCount;
        public IssueSnapshot[] issues;
    }

    [Serializable]
    sealed class IssueSnapshot
    {
        public string severity, code, message, assetPath, objectPath;
        public int line;
    }
}
