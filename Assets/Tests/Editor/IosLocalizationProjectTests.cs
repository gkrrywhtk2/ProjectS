#if UNITY_INCLUDE_TESTS && (UNITY_IOS || UNITY_IPHONE)
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor.Build;
using UnityEditor.iOS.Xcode;

public sealed class IosLocalizationProjectTests
{
    static string Fixture => File.ReadAllText("Assets/Tests/Editor/Fixtures/IosInfoPlistSharedVariant.pbxproj.txt");
    static string Record(string text, string id) => Regex.Match(text,
        @"(?m)^\t\t" + id + @" = (\{[^\r\n]*\};|\{[\s\S]*?^\t\t\};)").Value;
    static string FileRef(string record) => Regex.Match(record, @"fileRef = ([A-F0-9]{24})").Groups[1].Value;

    [Test]
    public void ExportSeparatesAppLocalesFromOriginalTestStringsAndKeepsBuildOwnership()
    {
        string source = Fixture;
        Assert.Throws<BuildFailedException>(() => ProjectSIosLocalizationProjectPostprocessor.ValidateGroupOwnership(source));
        string fixedProject = ProjectSIosLocalizationProjectPostprocessor.RepairProjectText(source);
        ProjectSIosLocalizationProjectPostprocessor.ValidateGroupOwnership(fixedProject);
        string appGroup = FileRef(Record(fixedProject, "000000000000000000000001"));
        Assert.That(appGroup, Is.Not.EqualTo("00000000000000000000000A"));
        Assert.That(Record(fixedProject, appGroup), Does.Contain("00000000000000000000000C").And.Contain("00000000000000000000000D").And.Contain("00000000000000000000000E"));
        Assert.That(Record(fixedProject, appGroup), Does.Not.Contain("00000000000000000000000B"));
        Assert.That(Record(fixedProject, "00000000000000000000000A"), Does.Contain("00000000000000000000000B").And.Not.Contain("00000000000000000000000C"));
        foreach (string id in new[] { "000000000000000000000002", "000000000000000000000015",
            "00000000000000000000001E", "00000000000000000000001F", "000000000000000000000029" })
            Assert.That(Record(fixedProject, id), Is.EqualTo(Record(source, id)), "Keep test resources/parents and both targets unchanged.");
        var parsed = new PBXProject(); parsed.ReadFromString(fixedProject);
        Assert.That(parsed.GetUnityMainTargetGuid(), Is.EqualTo("00000000000000000000001E"));
    }

    [Test]
    public void RepeatedProcessingDoesNotCreateMoreGroupsOrModifyCorrectProject()
    {
        string first = ProjectSIosLocalizationProjectPostprocessor.RepairProjectText(Fixture);
        Assert.That(ProjectSIosLocalizationProjectPostprocessor.RepairProjectText(first), Is.EqualTo(first));
        Assert.That(Regex.Matches(first, "isa = PBXVariantGroup;").Count, Is.EqualTo(2));
    }

    [Test]
    public void UnrelatedSharedGroupsAndDuplicateLocalesRemainErrors()
    {
        Assert.Throws<BuildFailedException>(() => ProjectSIosLocalizationProjectPostprocessor.RepairProjectText(Fixture.Replace("InfoPlist.strings", "Other.strings")));
        Assert.Throws<BuildFailedException>(() => ProjectSIosLocalizationProjectPostprocessor.RepairProjectText(Fixture.Replace("name = ja;", "name = en;")));
        Assert.Throws<BuildFailedException>(() => ProjectSIosLocalizationProjectPostprocessor.RepairProjectText(Fixture.Replace("SOURCE_ROOT", "\"<group>\"")));
    }
}
#endif
