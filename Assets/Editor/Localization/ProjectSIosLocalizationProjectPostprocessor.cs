#if UNITY_EDITOR && (UNITY_IOS || UNITY_IPHONE)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.iOS.Xcode;

/// <summary>Separates Apple's app strings from Unity's test-bundle variant group.</summary>
public sealed class ProjectSIosLocalizationProjectPostprocessor : IPostprocessBuildWithReport
{
    // Localization's exporter runs at order 1.
    public int callbackOrder => 1000;
    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform == UnityEditor.BuildTarget.iOS)
            RepairProject(PBXProject.GetPBXProjectPath(report.summary.outputPath));
    }

    public static bool RepairProject(string path)
    {
        string original = File.ReadAllText(path), repaired = RepairProjectText(original);
        if (original == repaired) return false;
        // Confirm that Unity's project parser also accepts the completed document.
        new PBXProject().ReadFromString(repaired);
        File.WriteAllText(path, repaired, new UTF8Encoding(false));
        return true;
    }

    // Unity's PBX writer emits one object per indented record (including inline
    // file references). Only children/fileRef fields of the identified groups and
    // main app resource entries are changed; test target settings remain intact.
    static readonly Regex Object = new(@"^\t\t(?<id>[A-Fa-f0-9]{24})(?: /\*[^\r\n]*?\*/)? = (?<body>\{[^\r\n]*\};|\{[\s\S]*?^\t\t\};)", RegexOptions.Multiline);
    static readonly Regex GuidPattern = new(@"\b[A-Fa-f0-9]{24}\b");
    static Dictionary<string, string> Records(string text) => Object.Matches(text).Cast<Match>()
        .ToDictionary(m => m.Groups["id"].Value, m => m.Value, StringComparer.OrdinalIgnoreCase);
    static string Scalar(string record, string field)
    {
        string value = Regex.Match(record, @"\b" + Regex.Escape(field) + @"\s*=\s*([^;\r\n]+);").Groups[1].Value;
        value = Regex.Replace(value, @"/\*.*?\*/", "").Trim();
        return value.Trim('"');
    }
    static string[] List(string record, string field)
    {
        string value = Regex.Match(record, @"\b" + Regex.Escape(field) + @"\s*=\s*\(([\s\S]*?)\);").Groups[1].Value;
        return GuidPattern.Matches(Regex.Replace(value, @"/\*[\s\S]*?\*/", "")).Cast<Match>().Select(m => m.Value).ToArray();
    }
    static string Children(string record, IEnumerable<string> ids) => Regex.Replace(record,
        @"\bchildren\s*=\s*\([\s\S]*?\);", "children = (\n" + string.Concat(ids.Select(id => "\t\t\t\t" + id + ",\n")) + "\t\t\t);");

    public static string RepairProjectText(string text)
    {
        var records = Records(text);
        var projects = records.Values.Where(r => Scalar(r, "isa") == "PBXProject").ToArray();
        if (projects.Length != 1) throw new BuildFailedException("Expected one PBXProject record in Unity's Xcode export.");
        string root = Scalar(projects[0], "mainGroup");
        if (!records.ContainsKey(root)) throw new BuildFailedException("Missing Xcode main group.");
        var changes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var additions = new List<string>();
        foreach (var variant in records.Where(r => Scalar(r.Value, "isa") == "PBXVariantGroup" && Scalar(r.Value, "name") == "InfoPlist.strings"))
        {
            string id = variant.Key;
            var parents = records.Where(r => Scalar(r.Value, "isa") == "PBXGroup" && List(r.Value, "children").Contains(id)).ToArray();
            if (parents.Length <= 1) continue;
            if (parents.Length != 2 || !parents.Any(p => p.Key == root))
                throw new BuildFailedException("Ambiguous InfoPlist.strings ownership; expected the app root and one test group.");
            var children = List(variant.Value, "children");
            var app = children.Where(c => Scalar(records[c], "sourceTree") == "SOURCE_ROOT").ToArray();
            var tests = children.Except(app).ToArray();
            if (app.Length == 0 || tests.Length == 0 || tests.Any(c => Scalar(records[c], "sourceTree") != "<group>"))
                throw new BuildFailedException("Cannot distinguish localized app strings from Unity's relative test strings.");
            if (app.Select(c => Scalar(records[c], "name")).Distinct().Count() != app.Length)
                throw new BuildFailedException("Duplicate app locales in InfoPlist.strings.");

            string appId;
            do { appId = Guid.NewGuid().ToString("N").Substring(8).ToUpperInvariant(); } while (records.ContainsKey(appId));
            changes[id] = Children(variant.Value, tests);
            changes[root] = Children(changes.TryGetValue(root, out var changedRoot) ? changedRoot : records[root],
                List(records[root], "children").Select(c => c == id ? appId : c));
            string appRecord = variant.Value.Replace(id, appId);
            additions.Add(Children(appRecord, app));

            var targets = records.Values.Where(r => Scalar(r, "isa") == "PBXNativeTarget" &&
                Scalar(r, "productType") == "com.apple.product-type.application").ToArray();
            if (targets.Length != 1) throw new BuildFailedException("Expected one Unity application target.");
            var phases = List(targets[0], "buildPhases").Where(p => Scalar(records[p], "isa") == "PBXResourcesBuildPhase").ToArray();
            if (phases.Length != 1) throw new BuildFailedException("Expected one app resources build phase.");
            var resources = List(records[phases[0]], "files").Where(f => Scalar(records[f], "fileRef") == id).ToArray();
            if (resources.Length != 1) throw new BuildFailedException("Expected one app InfoPlist.strings build entry.");
            string file = resources[0];
            changes[file] = Regex.Replace(records[file], @"(\bfileRef\s*=\s*)" + id + @"\b", m => m.Groups[1].Value + appId);
        }
        if (changes.Count > 0)
        {
            text = Object.Replace(text, m => changes.TryGetValue(m.Groups["id"].Value, out var replacement) ? replacement : m.Value);
            const string end = "/* End PBXVariantGroup section */";
            if (!text.Contains(end)) throw new BuildFailedException("Missing Xcode variant-group section.");
            text = text.Replace(end, string.Join("\n", additions) + "\n" + end);
        }
        ValidateGroupOwnership(text);
        return text;
    }

    public static void ValidateGroupOwnership(string text)
    {
        var records = Records(text);
        var parents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in records.Where(r => Scalar(r.Value, "isa") is "PBXGroup" or "PBXVariantGroup"))
        {
            foreach (string child in List(group.Value, "children"))
            {
                if (parents.TryGetValue(child, out string previous))
                    throw new BuildFailedException($"Xcode child {child} is listed in both {previous} and {group.Key}.");
                parents.Add(child, group.Key);
            }
            if (Scalar(group.Value, "isa") == "PBXVariantGroup" && Scalar(group.Value, "name") == "InfoPlist.strings")
            {
                var locales = List(group.Value, "children").Select(c => Scalar(records[c], "name")).ToArray();
                if (locales.Distinct().Count() != locales.Length)
                    throw new BuildFailedException("Duplicate locales in InfoPlist.strings variant group.");
            }
        }
    }
}
#endif
