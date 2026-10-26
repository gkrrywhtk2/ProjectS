using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Read-only project validation results, with explicit report export.</summary>
public sealed class ProjectSLocalizationValidationWindow : EditorWindow
{
    const string MenuRoot = "Tools/ProjectS/Localization/";
    [SerializeField] ProjectSLanguageCatalog catalog;
    [SerializeField] bool showErrors = true, showWarnings = true, showInfo = true;
    ProjectSLocalizationValidationReport report;
    Vector2 scroll;

    [MenuItem(MenuRoot + "Open Validation Window")]
    public static void Open() => GetWindow<ProjectSLocalizationValidationWindow>("Localization Validation").Show();

    [MenuItem(MenuRoot + "Validate All")]
    public static void ValidateAll()
    {
        var window = GetWindow<ProjectSLocalizationValidationWindow>("Localization Validation");
        window.catalog = ProjectSLanguageCatalog.Load();
        window.RunValidation();
        window.Show();
    }

    [MenuItem(MenuRoot + "Select Language Catalog")]
    public static void SelectLanguageCatalog()
    {
        ProjectSLanguageCatalog asset = ProjectSLanguageCatalog.Load();
        if (asset == null)
        {
            EditorUtility.DisplayDialog("Language Catalog", "The ProjectS language catalog is missing from Resources/Localization.", "OK");
            return;
        }
        Selection.activeObject = asset;
        EditorGUIUtility.PingObject(asset);
    }

    void OnEnable()
    {
        minSize = new Vector2(620f, 380f);
        if (catalog == null) catalog = ProjectSLanguageCatalog.Load();
    }

    void OnGUI()
    {
        EditorGUILayout.LabelField("ProjectS Localization", EditorStyles.boldLabel);
        catalog = (ProjectSLanguageCatalog)EditorGUILayout.ObjectField("Language Catalog", catalog, typeof(ProjectSLanguageCatalog), false);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Validate All")) RunValidation();
        if (GUILayout.Button("Select Catalog")) SelectLanguageCatalog();
        using (new EditorGUI.DisabledScope(report == null))
            if (GUILayout.Button("Export Report JSON")) ExportReport();
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.HelpBox("Validation reads the current project assets. Run it again after editing translations or references.", MessageType.Info);
        if (report == null) return;

        EditorGUILayout.LabelField(ProjectSLocalizationBuildProcessor.Summary(report), EditorStyles.wordWrappedLabel);
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        showErrors = GUILayout.Toggle(showErrors, "Errors (" + report.ErrorCount + ")", EditorStyles.toolbarButton);
        showWarnings = GUILayout.Toggle(showWarnings, "Warnings (" + report.WarningCount + ")", EditorStyles.toolbarButton);
        showInfo = GUILayout.Toggle(showInfo, "Info", EditorStyles.toolbarButton);
        EditorGUILayout.EndHorizontal();
        scroll = EditorGUILayout.BeginScrollView(scroll);
        int visible = 0;
        foreach (ProjectSLocalizationValidationIssue issue in report.issues)
        {
            if (!Visible(issue.severity)) continue;
            visible++;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(issue.severity + " · " + issue.code, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(issue.message, EditorStyles.wordWrappedLabel);
            if (!string.IsNullOrWhiteSpace(issue.objectPath))
                EditorGUILayout.LabelField(issue.objectPath, EditorStyles.miniLabel);
            if (!string.IsNullOrWhiteSpace(issue.assetPath))
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button(issue.assetPath, EditorStyles.linkLabel)) SelectAsset(issue.assetPath);
                if (issue.line > 0 && GUILayout.Button("Line " + issue.line, GUILayout.Width(76f)))
                    OpenSource(issue.assetPath, issue.line);
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndVertical();
        }
        if (visible == 0)
            EditorGUILayout.HelpBox(report.issues.Count == 0 ? "No validation issues were found." : "No issues match the selected severity filters.", MessageType.Info);
        EditorGUILayout.EndScrollView();
    }

    bool Visible(ProjectSLocalizationValidationSeverity severity) => severity switch
    {
        ProjectSLocalizationValidationSeverity.Error => showErrors,
        ProjectSLocalizationValidationSeverity.Warning => showWarnings,
        _ => showInfo
    };

    void RunValidation()
    {
        report = ProjectSLocalizationValidator.Validate(catalog);
        scroll = Vector2.zero;
        Repaint();
        Debug.Log("[Localization] " + ProjectSLocalizationBuildProcessor.Summary(report));
    }

    void ExportReport()
    {
        string folder = Path.GetDirectoryName(Application.dataPath);
        string path = EditorUtility.SaveFilePanel("Export Localization Validation Report", folder, "LocalizationValidationReport", "json");
        if (string.IsNullOrWhiteSpace(path)) return;
        ProjectSLocalizationBuildProcessor.WriteReport(report, path);
        Debug.Log("[Localization] Validation report exported: " + path);
    }

    static void SelectAsset(string path)
    {
        UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
        if (asset == null) return;
        Selection.activeObject = asset;
        EditorGUIUtility.PingObject(asset);
    }

    static void OpenSource(string path, int line)
    {
        string project = Path.GetDirectoryName(Application.dataPath);
        string fullPath = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(project, path));
        if (File.Exists(fullPath)) UnityEditorInternal.InternalEditorUtility.OpenFileAtLineExternal(fullPath, Math.Max(1, line));
        else SelectAsset(path);
    }
}
