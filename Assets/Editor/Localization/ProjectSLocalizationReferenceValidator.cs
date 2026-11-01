using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine.Localization.Tables;

/// <summary>
/// Reads serialized references without loading scenes, instantiating prefabs, or repairing collection assets.
/// Unity text serialization is parsed by document, indentation and sequence item, rather than a cross-file regex.
/// </summary>
public static class ProjectSLocalizationReferenceValidator
{
    public sealed class SerializedReference
    {
        public string componentFileId, propertyPath, objectPath, table, key, keyId, structureError;
        public int line;
        public bool isOptionalTrait, isOptionalAppleAppInfo;
    }

    sealed class Node
    {
        public string name, value;
        public int indent, line;
        public Node parent;
        public readonly List<Node> children = new();
        public Node Child(string name) => children.FirstOrDefault(child => child.name == name);
        public string Scalar(string name) => Child(name)?.value ?? string.Empty;
    }

    sealed class Document
    {
        public string id, type;
        public readonly Node root = new() { name = "", indent = -1 };
        public Node Body => root.children.FirstOrDefault();
    }

    static readonly Regex Header = new(@"^--- !u!(\d+) &(-?\d+)(?: stripped)?\s*$", RegexOptions.Compiled);
    static readonly Regex Field = new(@"^( *)(- )?([A-Za-z_][A-Za-z0-9_]*):(?:\s+(.*))?$", RegexOptions.Compiled);
    static readonly Regex FileId = new(@"\bfileID:\s*(-?\d+)", RegexOptions.Compiled);

    public static void Validate(ProjectSLocalizationValidationReport report, ProjectSLanguageCatalog catalog,
        IReadOnlyList<StringTableCollection> collections)
    {
        if (report == null) throw new ArgumentNullException(nameof(report));
        var policy = AssetDatabase.LoadAssetAtPath<ProjectSLocalizationValidationPolicy>(ProjectSLocalizationValidationPolicy.DefaultAssetPath);
        if (policy == null)
            report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_POLICY_MISSING",
                "The reviewed ownership/exemption policy is missing. All Assets files will be scanned without exemptions.",
                ProjectSLocalizationValidationPolicy.DefaultAssetPath);

        ValidatePolicy(report, policy);
        var used = new HashSet<ProjectSLocalizationValidationPolicy.DynamicReferenceExemption>();
        var index = BuildIndex(collections);
        int scanned = 0, excluded = 0;
        foreach (string path in AssetDatabase.GetAllAssetPaths().OrderBy(path => path, StringComparer.Ordinal))
        {
            if (!IsCandidate(path)) continue;
            if (policy != null && policy.IsExcluded(path)) { excluded++; continue; }
            scanned++;
            try
            {
                string text = File.ReadAllText(path);
                if (!text.StartsWith("%YAML", StringComparison.Ordinal))
                {
                    report.Add(ProjectSLocalizationValidationSeverity.Warning, "REFERENCE_NON_TEXT_ASSET",
                        "This project-owned asset is not Unity text YAML; serialized reference coverage cannot be proven. Use Force Text serialization.", path);
                    continue;
                }
                // Large SDF/font and animation assets are in scope, but cannot contain string references without these field tokens.
                if (text.IndexOf("m_TableReference:", StringComparison.Ordinal) < 0 &&
                    text.IndexOf("m_TableEntryReference:", StringComparison.Ordinal) < 0 &&
                    text.IndexOf("tableKey:", StringComparison.Ordinal) < 0) continue;
                ValidateText(report, path, AssetDatabase.AssetPathToGUID(path), text, index, policy, used);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_ASSET_READ_FAILED", exception.Message, path);
            }
            catch (Exception exception)
            {
                report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_PARSE_FAILED",
                    "Could not inspect serialized localization references: " + exception.Message, path);
            }
        }
        ReportStaleExemptions(report, policy, used);
        report.Add(ProjectSLocalizationValidationSeverity.Info, "REFERENCE_SCAN_SCOPE",
            $"Read-only scan: {scanned} project-owned .unity/.prefab/.asset files under Assets; {excluded} vendor/archive files excluded by policy. " +
            $"Found {report.referenceCount} serialized string references (including optional legacy fallback fields). " +
            "Covers LocalizedString table/entry structures and serialized tableKey/key pairs. C# dynamic keys, runtime assignments and inherited prefab override combinations require separate contracts.",
            ProjectSLocalizationValidationPolicy.DefaultAssetPath);
    }

    public static bool IsCandidate(string path)
    {
        if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal)) return false;
        string extension = Path.GetExtension(path);
        return extension == ".unity" || extension == ".prefab" || extension == ".asset";
    }

    /// <summary>Also used by isolated text fixtures; does not import or change the asset represented by the text.</summary>
    public static void ValidateText(ProjectSLocalizationValidationReport report, string assetPath, string assetGuid,
        string text, IReadOnlyList<StringTableCollection> collections, ProjectSLocalizationValidationPolicy policy = null)
    {
        if (report == null) throw new ArgumentNullException(nameof(report));
        try
        {
            ValidateText(report, assetPath, assetGuid, text, BuildIndex(collections), policy,
                new HashSet<ProjectSLocalizationValidationPolicy.DynamicReferenceExemption>());
        }
        catch (Exception exception)
        {
            report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_PARSE_FAILED",
                "Could not inspect serialized localization references: " + exception.Message, assetPath);
        }
    }

    static Dictionary<string, SharedTableData> BuildIndex(IReadOnlyList<StringTableCollection> collections)
    {
        var index = new Dictionary<string, SharedTableData>(StringComparer.Ordinal);
        if (collections == null) return index;
        foreach (var collection in collections)
        {
            var shared = collection == null ? null : collection.SharedData;
            if (shared == null) continue;
            index[shared.TableCollectionName] = shared;
            index["GUID:" + shared.TableCollectionNameGuid.ToString("N")] = shared;
        }
        return index;
    }

    static void ValidateText(ProjectSLocalizationValidationReport report, string path, string guid, string text,
        Dictionary<string, SharedTableData> index, ProjectSLocalizationValidationPolicy policy,
        HashSet<ProjectSLocalizationValidationPolicy.DynamicReferenceExemption> used)
    {
        foreach (var reference in ReadReferences(text))
        {
            report.referenceCount++;
            if (!string.IsNullOrEmpty(reference.structureError))
            {
                report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_STRUCTURE_INVALID", reference.structureError,
                    path, reference.objectPath, reference.line);
                continue;
            }
            bool emptyTable = string.IsNullOrWhiteSpace(reference.table);
            bool emptyKey = string.IsNullOrWhiteSpace(reference.key) &&
                (string.IsNullOrWhiteSpace(reference.keyId) || reference.keyId == "0");
            if (emptyTable && emptyKey && reference.isOptionalAppleAppInfo)
            {
                report.Add(ProjectSLocalizationValidationSeverity.Info, "REFERENCE_OPTIONAL_APP_INFO",
                    "Apple App Info permits an empty localized value: retain the existing PlayerSettings value or leave the unused permission description unset.",
                    path, reference.objectPath, reference.line);
                continue;
            }
            if (emptyTable && emptyKey && !reference.isOptionalTrait)
            {
                var exemption = FindExemption(policy, guid, reference);
                if (exemption != null && !string.IsNullOrWhiteSpace(exemption.reason))
                {
                    used.Add(exemption);
                    report.Add(ProjectSLocalizationValidationSeverity.Info, "REFERENCE_DYNAMIC_EXEMPTION", exemption.reason,
                        path, reference.objectPath, reference.line);
                    continue;
                }
            }
            if (emptyTable && emptyKey && reference.isOptionalTrait)
            {
                report.Add(ProjectSLocalizationValidationSeverity.Warning, "REFERENCE_LEGACY_FALLBACK",
                    "Both tableKey and key are empty. This optional localization field uses the existing legacy text fallback; it has no translation contract.",
                    path, reference.objectPath, reference.line);
                continue;
            }
            if (emptyTable || emptyKey)
            {
                report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_EMPTY",
                    $"Serialized string reference has {(emptyTable ? "an empty table" : "a table") } and {(emptyKey ? "an empty entry" : "an entry")}. Bind both table and key or review an exact dynamic exemption.",
                    path, reference.objectPath, reference.line);
                continue;
            }
            string tableLookup = reference.table;
            if (tableLookup.StartsWith("GUID:", StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParse(tableLookup.Substring(5), out Guid tableGuid))
                tableLookup = "GUID:" + tableGuid.ToString("N");
            if (!index.TryGetValue(tableLookup, out var shared))
            {
                report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_TABLE_MISSING",
                    "String table collection does not exist: " + reference.table, path, reference.objectPath, reference.line);
                continue;
            }
            // Unity prioritizes a nonzero numeric key ID over m_Key. Do not truncate IDs or treat negative IDs as absent.
            SharedTableData.SharedTableEntry entry;
            if (!string.IsNullOrWhiteSpace(reference.keyId) && reference.keyId != "0")
            {
                if (!long.TryParse(reference.keyId, NumberStyles.Integer, CultureInfo.InvariantCulture, out long id))
                {
                    report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_KEY_ID_INVALID",
                        "Entry ID is not a signed 64-bit integer: " + reference.keyId, path, reference.objectPath, reference.line);
                    continue;
                }
                entry = shared.GetEntry(id);
            }
            else entry = shared.GetEntry(reference.key);
            if (entry == null)
                report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_KEY_MISSING",
                    $"Entry '{(string.IsNullOrWhiteSpace(reference.keyId) || reference.keyId == "0" ? reference.key : reference.keyId)}' does not exist in '{shared.TableCollectionName}'.",
                    path, reference.objectPath, reference.line);
        }
        // A variant may override only the key and inherit the table from another asset. Do not silently claim full validation.
        using var reader = new StringReader(text ?? string.Empty);
        string line; int lineNumber = 0;
        while ((line = reader.ReadLine()) != null)
        {
            lineNumber++;
            if (line.TrimStart().StartsWith("propertyPath:", StringComparison.Ordinal) &&
                (line.Contains("m_TableReference.") || line.Contains("m_TableEntryReference.") || line.Contains(".tableKey") || line.EndsWith(".key", StringComparison.Ordinal)))
                report.Add(ProjectSLocalizationValidationSeverity.Warning, "REFERENCE_PREFAB_OVERRIDE_REVIEW",
                    "Localization prefab override inherits part of its reference. Review the effective table/key against the source prefab; the direct serialized reference scan cannot combine overrides.",
                    path, line.Trim(), lineNumber);
        }
    }

    static ProjectSLocalizationValidationPolicy.DynamicReferenceExemption FindExemption(
        ProjectSLocalizationValidationPolicy policy, string guid, SerializedReference reference)
    {
        return policy?.dynamicReferenceExemptions?.FirstOrDefault(exemption => exemption != null &&
            string.Equals(exemption.assetGuid, guid, StringComparison.OrdinalIgnoreCase) &&
            exemption.componentFileId == reference.componentFileId && exemption.propertyPath == reference.propertyPath);
    }

    static void ValidatePolicy(ProjectSLocalizationValidationReport report, ProjectSLocalizationValidationPolicy policy)
    {
        if (policy == null) return;
        if (policy.excludedPathPrefixes == null || policy.dynamicReferenceExemptions == null)
            report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_POLICY_INVALID",
                "Ownership exclusions and dynamic exemptions must be serialized lists; a null list is invalid.",
                ProjectSLocalizationValidationPolicy.DefaultAssetPath);
        var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var exemption in policy.dynamicReferenceExemptions ?? new List<ProjectSLocalizationValidationPolicy.DynamicReferenceExemption>())
        {
            if (exemption == null || !Guid.TryParseExact(exemption.assetGuid, "N", out _) ||
                !long.TryParse(exemption.componentFileId, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ||
                string.IsNullOrWhiteSpace(exemption.propertyPath) || string.IsNullOrWhiteSpace(exemption.reason))
            {
                report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_EXEMPTION_INVALID",
                    "Every dynamic exemption requires an asset GUID, signed component file ID, property path, and runtime ownership reason.",
                    ProjectSLocalizationValidationPolicy.DefaultAssetPath);
                continue;
            }
            if (!identities.Add(exemption.assetGuid + "/" + exemption.componentFileId + "/" + exemption.propertyPath))
                report.Add(ProjectSLocalizationValidationSeverity.Error, "REFERENCE_EXEMPTION_DUPLICATE",
                    "Duplicate dynamic exemption: " + exemption.componentFileId, ProjectSLocalizationValidationPolicy.DefaultAssetPath);
        }
    }

    public static void ReportStaleExemptions(ProjectSLocalizationValidationReport report,
        ProjectSLocalizationValidationPolicy policy,
        ISet<ProjectSLocalizationValidationPolicy.DynamicReferenceExemption> used)
    {
        if (policy?.dynamicReferenceExemptions == null) return;
        foreach (var exemption in policy.dynamicReferenceExemptions)
            if (exemption != null && !used.Contains(exemption))
                report.Add(ProjectSLocalizationValidationSeverity.Warning, "REFERENCE_EXEMPTION_STALE",
                    "Dynamic exemption did not match an empty reference. Remove or review it after moving, deleting or binding its component. Reason: " + exemption.reason,
                    AssetDatabase.GUIDToAssetPath(exemption.assetGuid), "fileID:" + exemption.componentFileId + "/" + exemption.propertyPath);
    }

    public static IReadOnlyList<SerializedReference> ReadReferences(string text)
    {
        var documents = ParseDocuments(text);
        var byId = documents.ToDictionary(document => document.id, StringComparer.Ordinal);
        var transforms = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var document in documents)
            if (document.type == "4" || document.type == "224")
                transforms[ReferenceId(document.Body?.Scalar("m_GameObject"))] = ReferenceId(document.Body?.Scalar("m_Father"));
        var result = new List<SerializedReference>();
        foreach (var document in documents)
        {
            if (document.Body == null) continue;
            string owner = ObjectPath(document, byId, transforms, new HashSet<string>());
            Visit(document.Body, node =>
            {
                if (node.name == "m_TableReference")
                {
                    var entry = node.parent?.Child("m_TableEntryReference");
                    string path = PropertyPath(node.parent);
                    result.Add(new SerializedReference
                    {
                        componentFileId = document.id, propertyPath = path, objectPath = owner + "/" + path,
                        table = node.Scalar("m_TableCollectionName"), key = entry?.Scalar("m_Key") ?? "",
                        keyId = entry?.Scalar("m_KeyId") ?? "", line = node.line,
                        isOptionalAppleAppInfo = IsOptionalAppleAppInfo(document, node.parent),
                        structureError = entry == null ? "m_TableReference has no sibling m_TableEntryReference." : null
                    });
                }
                else if (node.name == "tableKey")
                {
                    // Exact sibling pairing prevents unrelated fields from different entries from being combined.
                    var entry = node.parent?.Child("key");
                    string path = PropertyPath(node.parent);
                    result.Add(new SerializedReference
                    {
                        componentFileId = document.id, propertyPath = path, objectPath = owner + "/" + path,
                        table = node.value, key = entry?.value ?? "", keyId = "0", line = node.line, isOptionalTrait = true,
                        structureError = entry == null ? "tableKey has no sibling key; this serialized localization entry is incomplete." : null
                    });
                }
                else if (node.name == "m_TableEntryReference" && node.parent?.Child("m_TableReference") == null)
                {
                    string path = PropertyPath(node.parent);
                    result.Add(new SerializedReference
                    {
                        componentFileId = document.id, propertyPath = path, objectPath = owner + "/" + path,
                        key = node.Scalar("m_Key"), keyId = node.Scalar("m_KeyId"), line = node.line,
                        structureError = "m_TableEntryReference has no sibling m_TableReference."
                    });
                }
            });
        }
        return result;
    }

    static bool IsOptionalAppleAppInfo(Document document, Node field)
    {
        // These six optional LocalizedStrings belong to the registered Apple metadata,
        // not to a UI binding. Localization's iOS exporter explicitly skips IsEmpty.
        if (document.Body?.Scalar("m_EditorClassIdentifier") !=
            "Unity.Localization::UnityEngine.Localization.Settings.LocalizationSettings") return false;
        if (field == null || !new[] { "m_ShortName", "m_DisplayName", "m_CameraUsageDescription",
            "m_MicrophoneUsageDescription", "m_LocationUsageDescription", "m_UserTrackingUsageDescription" }.Contains(field.name)) return false;
        var data = field.parent;
        var item = data?.parent;
        if (data?.name != "data" || item?.parent?.name != "RefIds" || item.parent.parent?.name != "references") return false;
        if (item.Scalar("type") != "{class: AppInfo, ns: UnityEngine.Localization.Platform.iOS, asm: Unity.Localization}") return false;
        string rid = item.Scalar("rid");
        return !string.IsNullOrEmpty(rid) && document.Body.Child("m_Metadata")?.Child("m_Items")?.children
            .Any(metadata => metadata.Scalar("rid") == rid) == true;
    }

    static List<Document> ParseDocuments(string text)
    {
        var documents = new List<Document>();
        var stack = new List<Node>();
        Document document = null;
        Node continuedScalar = null;
        StringBuilder continuedValue = null;
        using var reader = new StringReader(text ?? string.Empty);
        string line; int number = 0;
        while ((line = reader.ReadLine()) != null)
        {
            number++;
            if (continuedScalar != null)
            {
                if (line.StartsWith("--- !u!", StringComparison.Ordinal))
                    throw new FormatException("Unclosed quoted scalar at line " + continuedScalar.line + ".");
                if (continuedValue.Length > 0 && continuedValue[^1] == '\\') continuedValue.Length--;
                else continuedValue.Append(' ');
                continuedValue.Append(line.Trim());
                if (HasClosingQuote(continuedValue.ToString()))
                {
                    continuedScalar.value = DecodeScalar(continuedValue.ToString());
                    continuedScalar = null; continuedValue = null;
                }
                continue;
            }
            var header = Header.Match(line);
            if (header.Success)
            {
                document = new Document { id = header.Groups[2].Value, type = header.Groups[1].Value };
                documents.Add(document); stack.Clear(); stack.Add(document.root); continue;
            }
            if (document == null) continue;
            var match = Field.Match(line);
            if (!match.Success) continue;
            int indent = match.Groups[1].Length;
            if (match.Groups[2].Success)
            {
                while (stack.Count > 1 && (stack[^1].indent > indent ||
                    (stack[^1].indent == indent && !string.IsNullOrEmpty(stack[^1].value)))) stack.RemoveAt(stack.Count - 1);
                Node list = stack[^1];
                var item = new Node { name = "[" + list.children.Count(child => child.name.StartsWith("[", StringComparison.Ordinal)) + "]",
                    indent = indent + 1, line = number, parent = list, value = "" };
                list.children.Add(item); stack.Add(item); indent += 2;
            }
            else while (stack.Count > 1 && stack[^1].indent >= indent) stack.RemoveAt(stack.Count - 1);
            var node = new Node { name = match.Groups[3].Value, value = DecodeScalar(match.Groups[4].Value),
                indent = indent, line = number, parent = stack[^1] };
            node.parent.children.Add(node); stack.Add(node);
            string rawValue = match.Groups[4].Value.Trim();
            if (rawValue.StartsWith("\"", StringComparison.Ordinal) && !HasClosingQuote(rawValue))
            {
                continuedScalar = node; continuedValue = new StringBuilder(rawValue);
            }
        }
        if (continuedScalar != null) throw new FormatException("Unclosed quoted scalar at line " + continuedScalar.line + ".");
        return documents;
    }

    static bool HasClosingQuote(string value)
    {
        if (value.Length < 2 || value[^1] != '"') return false;
        int escaped = 0;
        for (int i = value.Length - 2; i >= 0 && value[i] == '\\'; i--) escaped++;
        return escaped % 2 == 0;
    }

    static void Visit(Node node, Action<Node> visitor)
    {
        visitor(node);
        foreach (var child in node.children) Visit(child, visitor);
    }

    static string PropertyPath(Node node)
    {
        var segments = new Stack<string>();
        while (node?.parent?.parent != null) { segments.Push(node.name); node = node.parent; }
        return string.Join(".", segments).Replace(".[", "[");
    }

    static string ReferenceId(string value) => FileId.Match(value ?? "").Groups[1].Value;

    static string ObjectPath(Document document, Dictionary<string, Document> byId, Dictionary<string, string> transforms, HashSet<string> visited)
    {
        var body = document.Body;
        if (body == null || !visited.Add(document.id)) return "fileID:" + document.id;
        string gameObjectId = ReferenceId(body.Scalar("m_GameObject"));
        if (!string.IsNullOrEmpty(gameObjectId) && byId.TryGetValue(gameObjectId, out var gameObject))
            return ObjectPath(gameObject, byId, transforms, visited) + "/" +
                (string.IsNullOrEmpty(body.Scalar("m_EditorClassIdentifier")) ? body.name : body.Scalar("m_EditorClassIdentifier")) + "[fileID:" + document.id + "]";
        string name = body.Scalar("m_Name");
        if (string.IsNullOrEmpty(name)) name = body.name;
        if (document.type == "1" && transforms.TryGetValue(document.id, out var parentTransform) &&
            byId.TryGetValue(parentTransform, out var parentDocument))
        {
            string parentId = ReferenceId(parentDocument.Body?.Scalar("m_GameObject"));
            if (byId.TryGetValue(parentId, out var parentObject)) name = ObjectPath(parentObject, byId, transforms, visited) + "/" + name;
        }
        return name + "[fileID:" + document.id + "]";
    }

    static string DecodeScalar(string value)
    {
        value = (value ?? "").Trim();
        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'') return value.Substring(1, value.Length - 2).Replace("''", "'");
        if (value.Length < 2 || value[0] != '"' || value[^1] != '"') return value;
        var result = new StringBuilder();
        for (int i = 1; i < value.Length - 1; i++)
        {
            char c = value[i];
            if (c != '\\' || i + 1 >= value.Length - 1) { result.Append(c); continue; }
            c = value[++i];
            if ((c == 'u' || c == 'U' || c == 'x') && i + (c == 'U' ? 8 : c == 'u' ? 4 : 2) < value.Length)
            {
                int length = c == 'U' ? 8 : c == 'u' ? 4 : 2;
                if (int.TryParse(value.Substring(i + 1, length), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code) &&
                    code >= 0 && code <= 0x10ffff)
                {
                    if (code <= 0xffff) result.Append((char)code); else result.Append(char.ConvertFromUtf32(code));
                    i += length; continue;
                }
            }
            result.Append(c == 'n' ? '\n' : c == 'r' ? '\r' : c == 't' ? '\t' : c);
        }
        return result.ToString();
    }
}
