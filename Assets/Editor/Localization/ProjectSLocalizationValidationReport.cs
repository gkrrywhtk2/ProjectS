using System;
using System.Collections.Generic;
using System.Linq;

public enum ProjectSLocalizationValidationSeverity
{
    Info,
    Warning,
    Error
}

[Serializable]
public sealed class ProjectSLocalizationValidationIssue
{
    public ProjectSLocalizationValidationSeverity severity;
    public string code;
    public string message;
    public string assetPath;
    public string objectPath;
    public int line;
}

[Serializable]
public sealed class ProjectSLocalizationValidationReport
{
    public int localeCount;
    public int collectionCount;
    public int tableCount;
    public int keyCount;
    public int translationCount;
    public int referenceCount;
    public List<ProjectSLocalizationValidationIssue> issues = new();

    public int ErrorCount => issues?.Count(issue => issue.severity == ProjectSLocalizationValidationSeverity.Error) ?? 0;
    public int WarningCount => issues?.Count(issue => issue.severity == ProjectSLocalizationValidationSeverity.Warning) ?? 0;
    public bool HasErrors => ErrorCount > 0;

    public void Add(ProjectSLocalizationValidationSeverity severity, string code, string message,
        string assetPath = "", string objectPath = "", int line = 0)
    {
        issues ??= new List<ProjectSLocalizationValidationIssue>();
        issues.Add(new ProjectSLocalizationValidationIssue
        {
            severity = severity,
            code = code ?? string.Empty,
            message = message ?? string.Empty,
            assetPath = assetPath ?? string.Empty,
            objectPath = objectPath ?? string.Empty,
            line = line
        });
    }
}
