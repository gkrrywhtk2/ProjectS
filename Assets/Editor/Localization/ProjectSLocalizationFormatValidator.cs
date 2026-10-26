using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine.Localization.SmartFormat;
using UnityEngine.Localization.SmartFormat.Core.Parsing;
using UnityEngine.Localization.Tables;

/// <summary>Checks composite/Smart Format syntax, required argument contracts and supported TMP tag balance.</summary>
public static class ProjectSLocalizationFormatValidator
{
    sealed class IgnoreValueFormatter : IFormatProvider, ICustomFormatter
    {
        public object GetFormat(Type type) => type == typeof(ICustomFormatter) ? this : null;
        public string Format(string format, object arg, IFormatProvider provider) => string.Empty;
    }

    static readonly Regex RichTextTag = new(@"<\s*(/?)\s*([a-zA-Z][a-zA-Z0-9-]*)(?:\s*=[^<>]*|\s+[^<>]*)?\s*(/?)>", RegexOptions.Compiled);
    static readonly HashSet<string> PairedTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "b", "i", "u", "s", "strikethrough", "color", "size", "mark", "sub", "sup", "link", "noparse",
        "font", "material", "style", "gradient", "lowercase", "uppercase", "smallcaps", "nobr"
    };

    public static void Validate(ProjectSLocalizationValidationReport report, IReadOnlyList<StringTableCollection> collections,
        ProjectSLanguageCatalog catalog = null)
    {
        if (report == null) throw new ArgumentNullException(nameof(report));
        catalog ??= ProjectSLanguageCatalog.Load();
        var smart = Smart.CreateDefaultSmartFormat(); // Isolated parser: no SelectedLocale, Addressables, or global formatter mutation.
        int parsedCount = 0, withArguments = 0;
        if (collections != null)
        foreach (var collection in collections)
        {
            if (collection == null || collection.SharedData == null || collection.SharedData.Entries == null) continue;
            var tables = ProjectSLocalizationValidator.GetTablesWithoutRepair(collection)
                .Where(table => table != null)
                .OrderBy(table => table.LocaleIdentifier.Code == catalog?.DefaultLanguageCode ? 0 :
                    catalog?.Find(table.LocaleIdentifier.Code)?.State == ProjectSLanguageState.Development ? 2 : 1)
                .ThenBy(table => table.LocaleIdentifier.Code, StringComparer.Ordinal).ToArray();
            foreach (var key in collection.SharedData.Entries)
            {
                if (key == null) continue;
                HashSet<string> expected = null;
                string sourceLocale = null;
                bool? sourceSmart = null;
                foreach (var table in tables)
                {
                    var severity = catalog?.Find(table.LocaleIdentifier.Code)?.State == ProjectSLanguageState.Development
                        ? ProjectSLocalizationValidationSeverity.Warning : ProjectSLocalizationValidationSeverity.Error;
                    StringTableEntry entry;
                    try { entry = table.GetEntry(key.Id); }
                    catch (Exception exception)
                    {
                        report.Add(severity, "FORMAT_ENTRY_UNREADABLE", exception.Message, AssetDatabase.GetAssetPath(table),
                            collection.SharedData.TableCollectionName + "/" + key.Key + " [" + table.LocaleIdentifier.Code + "]");
                        continue;
                    }
                    if (entry == null || string.IsNullOrWhiteSpace(entry.LocalizedValue)) continue; // Core reports missing translations.
                    string path = AssetDatabase.GetAssetPath(table);
                    string objectPath = collection.SharedData.TableCollectionName + "/" + key.Key + " [" + table.LocaleIdentifier.Code + "]";
                    parsedCount++;
                    if (!TryGetArgumentContract(entry.LocalizedValue, entry.IsSmart, smart, out var arguments, out string error))
                    {
                        report.Add(severity, "FORMAT_MALFORMED", error, path, objectPath);
                        continue;
                    }
                    if (arguments.Count > 0) withArguments++;
                    if (expected == null)
                    {
                        expected = arguments; sourceLocale = table.LocaleIdentifier.Code; sourceSmart = entry.IsSmart;
                    }
                    else
                    {
                        if (sourceSmart != entry.IsSmart)
                            report.Add(severity, "FORMAT_MODE_MISMATCH",
                                $"Smart Format flag differs from '{sourceLocale}'. All translations of a key must use the same formatting contract.", path, objectPath);
                        if (!expected.SetEquals(arguments))
                            report.Add(severity, "FORMAT_ARGUMENT_MISMATCH",
                                $"Required arguments differ from '{sourceLocale}': expected [{Describe(expected)}], found [{Describe(arguments)}]. Reordering/repeating an argument is allowed.", path, objectPath);
                    }
                    foreach (string richTextError in GetRichTextErrors(entry.LocalizedValue))
                        report.Add(severity, "FORMAT_RICH_TEXT_UNBALANCED", richTextError, path, objectPath);
                }
            }
        }
        report.Add(ProjectSLocalizationValidationSeverity.Info, "FORMAT_SCAN_SCOPE",
            $"Parsed {parsedCount} nonempty translations; {withArguments} translations require arguments. Composite strings use the .NET parser; Smart strings use Unity Localization's actual Smart Format parser. " +
            "Argument contracts compare explicit positional arguments and top-level named selector roots; nested contextual member access and runtime variable types require runtime tests. " +
            "Rich text checks paired TMP styling tags; custom tags and self-contained TMP commands are outside balance validation.");
    }

    static string Describe(IEnumerable<string> arguments) => string.Join(", ", arguments.OrderBy(value => value, StringComparer.Ordinal));

    /// <summary>Parses without evaluating values, custom formatters, persistent variables, or localization operations.</summary>
    public static bool TryGetArgumentContract(string value, bool isSmart, out HashSet<string> arguments, out string error) =>
        TryGetArgumentContract(value, isSmart, Smart.CreateDefaultSmartFormat(), out arguments, out error);

    static bool TryGetArgumentContract(string value, bool isSmart, SmartFormatter smart,
        out HashSet<string> arguments, out string error)
    {
        arguments = new HashSet<string>(StringComparer.Ordinal);
        error = string.Empty;
        if (!isSmart) return TryGetCompositeArguments(value ?? string.Empty, arguments, out error);
        Format parsed = null;
        try
        {
            parsed = smart.Parser.ParseFormat(value ?? string.Empty, smart.GetNotEmptyFormatterExtensionNames());
            CollectSmartArguments(parsed, arguments, true);
            return true;
        }
        catch (ParsingErrors exception) { error = exception.MessageShort; return false; }
        finally { parsed?.ReleaseToPool(); }
    }

    static void CollectSmartArguments(Format format, HashSet<string> arguments, bool topLevel)
    {
        if (format == null) return;
        foreach (var item in format.Items)
        {
            if (!(item is Placeholder placeholder)) continue;
            string selector = placeholder.Selectors.Count > 0 ? placeholder.Selectors[0].RawText : string.Empty;
            if (long.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out long index))
                arguments.Add(index.ToString(CultureInfo.InvariantCulture));
            else if (topLevel) arguments.Add(string.IsNullOrEmpty(selector) ? "0" : selector);
            CollectSmartArguments(placeholder.Format, arguments, false);
        }
    }

    static bool TryGetCompositeArguments(string value, HashSet<string> arguments, out string error)
    {
        error = string.Empty;
        int maxIndex = -1;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c != '{' && c != '}') continue;
            if (i + 1 < value.Length && value[i + 1] == c) { i++; continue; }
            int start = i;
            if (c == '}') { error = "Unexpected closing brace at character " + i + ". Escape literal braces with '{{' and '}}'."; return false; }
            int cursor = i + 1, digits = cursor;
            while (cursor < value.Length && value[cursor] >= '0' && value[cursor] <= '9') cursor++;
            if (digits == cursor || !int.TryParse(value.Substring(digits, cursor - digits), NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            { error = "Expected a positional argument index after '{' at character " + start + "."; return false; }
            arguments.Add(index.ToString(CultureInfo.InvariantCulture)); maxIndex = Math.Max(maxIndex, index);
            while (cursor < value.Length && value[cursor] == ' ') cursor++;
            if (cursor < value.Length && value[cursor] == ',')
            {
                cursor++; while (cursor < value.Length && value[cursor] == ' ') cursor++;
                if (cursor < value.Length && value[cursor] == '-') cursor++;
                int alignmentStart = cursor;
                while (cursor < value.Length && value[cursor] >= '0' && value[cursor] <= '9') cursor++;
                if (cursor == alignmentStart) { error = "Missing alignment width at character " + cursor + "."; return false; }
                while (cursor < value.Length && value[cursor] == ' ') cursor++;
            }
            if (cursor < value.Length && value[cursor] == ':')
            {
                cursor++;
                while (cursor < value.Length)
                {
                    if (value[cursor] == '}') break;
                    if (value[cursor] == '{')
                    {
                        if (cursor + 1 < value.Length && value[cursor + 1] == '{') { cursor += 2; continue; }
                        error = "Unescaped opening brace in format specifier at character " + cursor + "."; return false;
                    }
                    cursor++;
                }
            }
            if (cursor >= value.Length || value[cursor] != '}') { error = "Unclosed or malformed format item at character " + start + "."; return false; }
            i = cursor;
        }
        // Verify the exact composite grammar with this runtime's string.Format without requiring values of any type.
        // Avoid large allocations for unusually high indexes; their syntax and required index were still parsed above.
        if (maxIndex < 256)
        {
            try { string.Format(new IgnoreValueFormatter(), value, new object[maxIndex + 1]); }
            catch (FormatException exception) { error = exception.Message; return false; }
        }
        return true;
    }

    public static IReadOnlyList<string> GetRichTextErrors(string value)
    {
        var errors = new List<string>();
        var opened = new Stack<string>();
        bool noParse = false;
        foreach (Match match in RichTextTag.Matches(value ?? string.Empty))
        {
            string name = match.Groups[2].Value.ToLowerInvariant();
            bool closing = match.Groups[1].Length > 0;
            if (noParse && !(closing && name == "noparse")) continue;
            if (!PairedTags.Contains(name) || match.Groups[3].Length > 0) continue;
            if (!closing) { opened.Push(name); if (name == "noparse") noParse = true; continue; }
            if (opened.Count == 0 || opened.Peek() != name)
                errors.Add($"Unexpected </{name}> at character {match.Index}; expected {(opened.Count == 0 ? "an opening tag" : "</" + opened.Peek() + ">")}.");
            else opened.Pop();
            if (name == "noparse") noParse = false;
        }
        foreach (string name in opened) errors.Add("Unclosed <" + name + "> tag.");
        return errors;
    }
}
