using Gum.DataTypes;
using Gum.DataTypes.Serialization.Json;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Tests for <see cref="CodeGenerator.GenerateStandardElementsFallbackCode"/>: the per-project
/// codegen that embeds a project's Standard Element definitions (JSON from syntax version 5, XML before) and registers them with
/// <see cref="Gum.Managers.ObjectFinder.RegisterFallbackStandardElements"/> via a
/// <c>[ModuleInitializer]</c>, so Standard-Element-owned category/state assignments (e.g. a
/// NineSlice's ColorCategoryState) still work in code-only games (issue #3505).
/// </summary>
public class CodeGeneratorStandardElementsFallbackTests : BaseTestClass
{
    private static CodeGenerator CreateCodeGenerator()
    {
        Mock<INameVerifier> mockNameVerifier = new Mock<INameVerifier>();
        string whyNotValid;
        CommonValidationError error;
        mockNameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);
        CodeGenerationNameVerifier codeGenNameVerifier = new CodeGenerationNameVerifier(mockNameVerifier.Object);
        FixedProjectDirectoryProvider directoryProvider = new FixedProjectDirectoryProvider(projectDirectory: null);
        CodeOutputElementSettingsManager elementSettingsManager = new CodeOutputElementSettingsManager(directoryProvider);
        LocalizationService localizationService = new LocalizationService();

        return new CodeGenerator(
            codeGenNameVerifier,
            localizationService,
            elementSettingsManager,
            directoryProvider);
    }

    private static void AddNineSliceWithColorCategory(GumProjectSave project)
    {
        StandardElementSave nineSlice = project.StandardElements.Find(item => item.Name == "NineSlice")!;

        StateSaveCategory colorCategory = new StateSaveCategory { Name = "ColorCategory" };
        nineSlice.Categories.Add(colorCategory);

        StateSave darkGrayState = new StateSave { Name = "DarkGray", ParentContainer = nineSlice };
        foreach (string channel in new[] { "Red", "Green", "Blue" })
        {
            darkGrayState.Variables.Add(new VariableSave
            {
                Name = channel,
                Type = "int",
                Value = 64,
                SetsValue = true
            });
        }
        colorCategory.States.Add(darkGrayState);
    }

    [Theory]
    [InlineData(OutputLibrary.XamarinForms)]
    [InlineData(OutputLibrary.WPF)]
    [InlineData(OutputLibrary.Maui)]
    public void GenerateStandardElementsFallbackCode_ForNonGumOutputLibrary_ReturnsNull(OutputLibrary outputLibrary)
    {
        GumProjectSave project = Project;
        AddNineSliceWithColorCategory(project);

        string? code = CreateCodeGenerator().GenerateStandardElementsFallbackCode(
            project,
            new CodeOutputProjectSettings { OutputLibrary = outputLibrary, RootNamespace = "MyGame" });

        code.ShouldBeNull();
    }

    [Fact]
    public void GenerateStandardElementsFallbackCode_ForMonoGame_ContainsModuleInitializerAndEmbeddedStandardElement()
    {
        GumProjectSave project = Project;
        AddNineSliceWithColorCategory(project);

        string? code = CreateCodeGenerator().GenerateStandardElementsFallbackCode(
            project,
            new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.MonoGame, RootNamespace = "MyGame" });

        code.ShouldNotBeNull();
        code.ShouldContain("[ModuleInitializer]");
        code.ShouldContain("ObjectFinder.Self.RegisterFallbackStandardElements(");
        code.ShouldContain("NineSlice");
        code.ShouldContain("Color");
        code.ShouldContain("DarkGray");
    }

    [Fact]
    public void GenerateStandardElementsFallbackCode_Deserialization_ReadsThroughXmlReader()
    {
        // CA5369: XmlSerializer.Deserialize(TextReader) is flagged even in generated files.
        GumProjectSave project = Project;
        AddNineSliceWithColorCategory(project);

        string? code = CreateCodeGenerator().GenerateStandardElementsFallbackCode(
            project,
            new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.MonoGame, RootNamespace = "MyGame" });

        code.ShouldNotBeNull();
        code.ShouldContain("serializer.Deserialize(xmlReader)");
        code.ShouldNotContain("serializer.Deserialize(reader)");
    }

    [Fact]
    public void GenerateStandardElementsFallbackCode_EmbeddedXml_DeserializesBackToEquivalentStandardElement()
    {
        GumProjectSave project = Project;
        AddNineSliceWithColorCategory(project);

        string? code = CreateCodeGenerator().GenerateStandardElementsFallbackCode(
            project,
            new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.MonoGame, RootNamespace = "MyGame" });

        code.ShouldNotBeNull();

        // Extract the embedded verbatim string literal the same way the generated
        // [ModuleInitializer] method reads it, then deserialize it exactly as that method would -
        // proving the escaping in GenerateStandardElementsFallbackCode round-trips correctly
        // without needing to actually compile/run the generated C#.
        const string marker = "string xml = @\"";
        int startIndex = code!.IndexOf(marker) + marker.Length;
        int endIndex = code.IndexOf("\";" + System.Environment.NewLine, startIndex);
        string escapedXml = code.Substring(startIndex, endIndex - startIndex);
        string xml = escapedXml.Replace("\"\"", "\"");

        XmlSerializer serializer = GumFileSerializer.GetCompactSerializer(typeof(List<StandardElementSave>));
        using StringReader reader = new StringReader(xml);
        List<StandardElementSave> standards = (List<StandardElementSave>)serializer.Deserialize(reader)!;

        StandardElementSave? nineSlice = standards.Find(item => item.Name == "NineSlice");
        nineSlice.ShouldNotBeNull();

        StateSaveCategory? colorCategory = nineSlice.Categories.Find(item => item.Name == "ColorCategory");
        colorCategory.ShouldNotBeNull();

        StateSave? darkGrayState = colorCategory.States.Find(item => item.Name == "DarkGray");
        darkGrayState.ShouldNotBeNull();
        darkGrayState.Variables.Single(item => item.Name == "Red").Value.ShouldBe(64);
        darkGrayState.Variables.Single(item => item.Name == "Green").Value.ShouldBe(64);
        darkGrayState.Variables.Single(item => item.Name == "Blue").Value.ShouldBe(64);
    }

    [Fact]
    public void GenerateStandardElementsFallbackCode_JsonProject_EmbedsJsonReadByJsonSerializer()
    {
        GumProjectSave project = Project;
        project.FullFileName = "C:/MyGame/Content/GumProject.gumj";
        AddNineSliceWithColorCategory(project);

        string? code = CreateCodeGenerator().GenerateStandardElementsFallbackCode(
            project,
            new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms, RootNamespace = "MyGame", SyntaxVersion = "5" });

        code.ShouldNotBeNull();
        code.ShouldContain("GumJsonFileSerializer.DeserializeElement<StandardElementSave>(");
        code.ShouldContain("ObjectFinder.Self.RegisterFallbackStandardElements(");
        code.ShouldNotContain("XmlSerializer");
        code.ShouldNotContain("System.Xml");
    }

    [Fact]
    public void GenerateStandardElementsFallbackCode_JsonProject_EmbeddedJsonDeserializesBackToEquivalentStandardElement()
    {
        GumProjectSave project = Project;
        project.FullFileName = "C:/MyGame/Content/GumProject.gumj";
        AddNineSliceWithColorCategory(project);

        string? code = CreateCodeGenerator().GenerateStandardElementsFallbackCode(
            project,
            new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms, RootNamespace = "MyGame", SyntaxVersion = "5" });

        code.ShouldNotBeNull();

        // Each standard is embedded as one verbatim string literal; read every literal back the
        // way the generated method does.
        List<StandardElementSave> standards = new List<StandardElementSave>();
        int searchFrom = 0;
        while (true)
        {
            int start = code!.IndexOf("@\"", searchFrom);
            if (start < 0)
            {
                break;
            }
            start += 2;
            int end = start;
            while (true)
            {
                end = code.IndexOf('"', end);
                if (end + 1 < code.Length && code[end + 1] == '"')
                {
                    end += 2;
                    continue;
                }
                break;
            }
            string json = code.Substring(start, end - start).Replace("\"\"", "\"");
            standards.Add(GumJsonFileSerializer.DeserializeElement<StandardElementSave>(json));
            searchFrom = end + 1;
        }

        standards.Count.ShouldBe(project.StandardElements.Count);
        StandardElementSave? nineSlice = standards.Find(item => item.Name == "NineSlice");
        nineSlice.ShouldNotBeNull();
        StateSave? darkGrayState = nineSlice.Categories.Single(item => item.Name == "ColorCategory")
            .States.Find(item => item.Name == "DarkGray");
        darkGrayState.ShouldNotBeNull();
        darkGrayState.Variables.Single(item => item.Name == "Red").Value.ShouldBe(64);
    }

    [Fact]
    public void GenerateStandardElementsFallbackCode_JsonProjectBelowSyntaxVersion5_KeepsXml()
    {
        // GumJsonFileSerializer is guaranteed only in runtimes stamped syntax version 5 or later.
        GumProjectSave project = Project;
        project.FullFileName = "C:/MyGame/Content/GumProject.gumj";

        string? code = CreateCodeGenerator().GenerateStandardElementsFallbackCode(
            project,
            new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms, RootNamespace = "MyGame", SyntaxVersion = "4" });

        code.ShouldNotBeNull();
        code.ShouldContain("GumFileSerializer.GetCompactSerializer(typeof(List<StandardElementSave>))");
        code.ShouldNotContain("GumJsonFileSerializer");
    }

    [Fact]
    public void GenerateStandardElementsFallbackCode_XmlProject_EmbedsJsonReadByJsonSerializer()
    {
        // The embedded data need not match the project's file format; XmlSerializer crashes NativeAOT games before Main (#9357).
        GumProjectSave project = Project;
        project.FullFileName = "C:/MyGame/Content/GumProject.gumx";
        AddNineSliceWithColorCategory(project);

        string? code = CreateCodeGenerator().GenerateStandardElementsFallbackCode(
            project,
            new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms, RootNamespace = "MyGame", SyntaxVersion = "8" });

        code.ShouldNotBeNull();
        code.ShouldContain("GumJsonFileSerializer.DeserializeElement<StandardElementSave>(");
        code.ShouldNotContain("XmlSerializer");
        code.ShouldNotContain("System.Xml");
    }

    [Fact]
    public void GenerateStandardElementsFallbackCode_XmlProjectBelowSyntaxVersion5_KeepsXmlSerializer()
    {
        GumProjectSave project = Project;
        project.FullFileName = "C:/MyGame/Content/GumProject.gumx";

        string? code = CreateCodeGenerator().GenerateStandardElementsFallbackCode(
            project,
            new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms, RootNamespace = "MyGame", SyntaxVersion = "4" });

        code.ShouldNotBeNull();
        code.ShouldContain("GumFileSerializer.GetCompactSerializer(typeof(List<StandardElementSave>))");
        code.ShouldNotContain("GumJsonFileSerializer");
    }
}
