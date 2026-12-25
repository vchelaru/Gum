using GumRuntime;
using Gum.ProjectServices;
using Newtonsoft.Json.Linq;
using Shouldly;
using System;
using System.IO;

namespace Gum.Cli.Tests;

public class CodegenCommandTests : BaseTestClass
{
    [Fact]
    public void Codegen_WhenNoCodsjAndCsprojFound_AutoCreatesCodsj()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        CliTestHelper.Run("codegen", gumxPath);

        string codsjPath = Path.Combine(TempDirectory, "ProjectCodeSettings.codsj");
        File.Exists(codsjPath).ShouldBeTrue();
    }

    [Theory]
    [InlineData("{ \"CodeProjectRoot\": \"../Code/\", not json", "line 1, position")]
    [InlineData("", null)]
    [InlineData("null", null)]
    [InlineData("[]", null)]
    [InlineData("{ \"OutputLibrary\": \"NotALibrary\" }", null)]
    public void Codegen_WhenCodsjCannotBeParsed_ReportsItLeavesItUntouchedAndReturnsExitCode2(
        string codsjContents, string? parserMessageFragment)
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        // A csproj is present, so a missing settings file would be auto-configured and written.
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        string codsjPath = Path.Combine(TempDirectory, "ProjectCodeSettings.codsj");
        File.WriteAllText(codsjPath, codsjContents);
        byte[] originalBytes = File.ReadAllBytes(codsjPath);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(2);
        File.ReadAllBytes(codsjPath).ShouldBe(originalBytes);
        result.StandardError.ShouldContain(codsjPath);
        if (parserMessageFragment != null)
        {
            result.StandardError.ShouldContain(parserMessageFragment);
        }
        result.StandardOutput.ShouldNotContain("Auto-configured");
    }

    [Theory]
    [InlineData("{ \"RootNamespace\": \"KeepMe\", \"CodeProjectRoot\": \"\", \"Foo\": 1 }")]
    [InlineData("{ \"RootNamespace\": \"KeepMe\", \"Foo\": 1 }")]
    public void Codegen_WhenCodsjHasNoCodeProjectRoot_FillsOnlyCodeProjectRootAndKeepsTheRest(string codsjContents)
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        string codsjPath = Path.Combine(TempDirectory, "ProjectCodeSettings.codsj");
        File.WriteAllText(codsjPath, codsjContents);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0);
        JObject written = JObject.Parse(File.ReadAllText(codsjPath));
        ((string?)written["RootNamespace"]).ShouldBe("KeepMe");
        ((int?)written["Foo"]).ShouldBe(1);
        ((string?)written["CodeProjectRoot"]).ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void Codegen_WhenCodsjHasNoCodeProjectRootAndNoCsprojFound_LeavesItUntouchedAndReturnsExitCode2()
    {
        string isolatedDir = Path.Combine(Path.GetTempPath(), "GumCliCodegenNoCsproj_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(isolatedDir);

        try
        {
            string gumxPath = Path.Combine(isolatedDir, "MyProject.gumx");
            new ProjectCreator().Create(gumxPath);
            string codsjPath = Path.Combine(isolatedDir, "ProjectCodeSettings.codsj");
            File.WriteAllText(codsjPath, "{ \"RootNamespace\": \"KeepMe\", \"CodeProjectRoot\": \"\" }");
            byte[] originalBytes = File.ReadAllBytes(codsjPath);

            CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

            // A .csproj somewhere above the temp folder would make auto-detection succeed.
            if (result.ExitCode != 0)
            {
                result.ExitCode.ShouldBe(2);
                File.ReadAllBytes(codsjPath).ShouldBe(originalBytes);
            }
        }
        finally
        {
            if (Directory.Exists(isolatedDir))
            {
                Directory.Delete(isolatedDir, recursive: true);
            }
        }
    }

    [Fact]
    public void Codegen_WhenCsprojReferencesNoGumRuntime_EmitsCurrentNamespacesNotLegacyOnes()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new FormsTemplateCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0);
        string generated = File.ReadAllText(Path.Combine(TempDirectory, "Components", "Controls", "ButtonStandard.Generated.cs"));
        generated.ShouldNotContain("MonoGameGum");
    }

    [Fact]
    public void Codegen_WhenSyntaxVersionFallsBack_PrintsTheFallbackOncePerRun()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new FormsTemplateCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0);
        result.StandardOutput.Split('\n').Count(line => line.Contains("Falling back")).ShouldBe(1);
    }

    [Fact]
    public void Codegen_WhenNoCodsjAndCsprojFound_PrintsAutoConfigMessage()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.StandardOutput.ShouldContain("Auto-configured");
    }

    [Fact]
    public void Codegen_WhenNoCodsjAndCsprojFound_ReturnsExitCode0()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Codegen_WhenNoCodsjAndNoCsprojFound_ReturnsExitCode2()
    {
        string isolatedDir = Path.Combine(Path.GetTempPath(), "GumCliCodegenNoCsproj_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(isolatedDir);

        try
        {
            string gumxPath = Path.Combine(isolatedDir, "MyProject.gumx");
            new ProjectCreator().Create(gumxPath);

            CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

            // Only assert the error case when no .csproj exists in the FS ancestry.
            if (result.ExitCode != 0)
            {
                result.ExitCode.ShouldBe(2);
                result.StandardError.ShouldContain("error");
            }
        }
        finally
        {
            if (Directory.Exists(isolatedDir))
            {
                Directory.Delete(isolatedDir, recursive: true);
            }
        }
    }

    [Fact]
    public void Codegen_WhenNoCodsjAndCsprojFound_WritesNonEmptyCodeProjectRoot()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        CliTestHelper.Run("codegen", gumxPath);

        string codsjPath = Path.Combine(TempDirectory, "ProjectCodeSettings.codsj");
        string contents = File.ReadAllText(codsjPath);
        contents.ShouldContain("CodeProjectRoot");
        contents.ShouldNotContain("\"CodeProjectRoot\": \"\"");
    }

    [Theory]
    [InlineData("99999.1.1.1", true)]  // runtime newer than any CLI
    [InlineData("2000.1.1.1", false)]  // runtime older than the CLI
    public void Codegen_WarnsOnStderrOnlyWhenPackageReferenceIsNewerThanCli(string runtimeVersion, bool expectWarning)
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"),
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Gum.MonoGame" Version="{runtimeVersion}" />
              </ItemGroup>
            </Project>
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0);
        if (expectWarning)
        {
            result.StandardError.ShouldContain($"is older than the Gum runtime in this project (v{runtimeVersion})");
            result.StandardOutput.ShouldNotContain("older than the Gum runtime");
        }
        else
        {
            result.StandardError.ShouldNotContain("older than the Gum runtime");
        }
    }

    [Fact]
    public void Codegen_PrintsResolvedCodeProjectRoot()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "./",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        // The resolved (absolute) output root must be visible so misconfigured
        // CodeProjectRoot values (e.g. machine-specific absolute paths) are obvious.
        result.StandardOutput.ShouldContain(TempDirectory);
    }

    [Fact]
    public void Codegen_BackslashCodeProjectRoot_PrintsNativePath()
    {
        // Settings saved on Windows use backslashes; on macOS/Linux those are file-name
        // characters, so the printed root must be converted rather than shown as "Output\".
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "Output\\",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        string expectedRoot = Path.Combine(TempDirectory, "Output") + Path.DirectorySeparatorChar;
        result.StandardOutput.ShouldContain("Generating code into \"" + expectedRoot + "\"");
    }

    [Fact]
    public void Codegen_GeneratedCodeFolder_WritesAndPrintsTheFolderUnderCodeProjectRoot()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "Output/",
              "GeneratedCodeFolder": "Gum/Generated",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        string expectedFolder = Path.Combine(TempDirectory, "Output", "Gum", "Generated") + Path.DirectorySeparatorChar;
        result.StandardOutput.ShouldContain("Generating code into \"" + expectedFolder + "\"");
        File.Exists(Path.Combine(expectedFolder, "StandardElements.Generated.cs")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("GumCodeGen/", "GumCodeGen/Screens")]
    [InlineData("Gum", "GumScreens")]
    public void Codegen_GeneratedCodeFolderPrefix_WritesTheScreenUnderThePrefixedFolder_AndKeepsTheNamespace(
        string prefix, string expectedScreensFolder)
    {
        string gumxPath = CreateProjectWithScreen("TestScreen", prefix);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        string expectedFolder = Path.Combine(TempDirectory, Path.Combine(expectedScreensFolder.Split('/')));
        string generatedPath = Path.Combine(expectedFolder, "TestScreen.Generated.cs");
        File.Exists(generatedPath).ShouldBeTrue();
        File.Exists(Path.Combine(expectedFolder, "TestScreen.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "Screens", "TestScreen.Generated.cs")).ShouldBeFalse();
        File.ReadAllText(generatedPath).ShouldContain("namespace TestNamespace.Screens");
    }

    [Fact]
    public void Codegen_CustomCodeFolder_WritesTheStubToItAndTheGeneratedFileToTheGeneratedFolder()
    {
        string gumxPath = CreateProjectWithScreen("TestScreen", "", customCodeFolder: "Mine", generatedCodeFolder: "Gen");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(Path.Combine(TempDirectory, "Gen", "Screens", "TestScreen.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "Mine", "Screens", "TestScreen.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "Gen", "Screens", "TestScreen.cs")).ShouldBeFalse();
        File.ReadAllText(Path.Combine(TempDirectory, "Mine", "Screens", "TestScreen.cs")).ShouldContain("namespace TestNamespace.Screens");
        result.StandardOutput.ShouldContain("Custom code files into " + Path.Combine(TempDirectory, "Mine"));
    }

    [Fact]
    public void Codegen_WritesNoEditorConfig_WhenMarkGeneratedCodeFolderIsOff()
    {
        string gumxPath = CreateProjectWithScreen("TestScreen", "", customCodeFolder: "Mine", generatedCodeFolder: "Gen");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        Directory.GetFiles(TempDirectory, ".editorconfig", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact]
    public void Codegen_WritesAnEditorConfigIntoTheGeneratedFolder_WhenMarkGeneratedCodeFolderIsOn()
    {
        string gumxPath = CreateProjectWithScreen("TestScreen", "", customCodeFolder: "Mine", generatedCodeFolder: "Gen", markGeneratedCodeFolder: true);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.ReadAllText(Path.Combine(TempDirectory, "Gen", ".editorconfig")).ShouldContain("generated_code = true");
        File.Exists(Path.Combine(TempDirectory, "Mine", ".editorconfig")).ShouldBeFalse();
    }

    [Fact]
    public void Codegen_LeavesAForeignEditorConfigAlone_AndSaysSo()
    {
        string gumxPath = CreateProjectWithScreen("TestScreen", "", customCodeFolder: "Mine", generatedCodeFolder: "Gen", markGeneratedCodeFolder: true);
        string existing = Path.Combine(TempDirectory, "Gen", ".editorconfig");
        Directory.CreateDirectory(Path.GetDirectoryName(existing)!);
        File.WriteAllText(existing, "root = true\n");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.ReadAllText(existing).ShouldBe("root = true\n");
        result.StandardOutput.ShouldContain("not written by Gum");
    }

    [Fact]
    public void Codegen_WithPrune_KeepsTheEditorConfigGumWrote_AndAnyOtherEditorConfig()
    {
        string gumxPath = CreateProjectWithScreen("TestScreen", "", customCodeFolder: "Mine", generatedCodeFolder: "Gen", markGeneratedCodeFolder: true);
        string other = Path.Combine(TempDirectory, "Mine", ".editorconfig");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.WriteAllText(other, "root = true\n");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--prune");

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(Path.Combine(TempDirectory, "Gen", ".editorconfig")).ShouldBeTrue();
        File.ReadAllText(other).ShouldBe("root = true\n");
    }

    [Fact]
    public void Codegen_CustomCodeFolder_KeepsAFileTheUserAlreadyMovedThere_AndWritesNoDuplicate()
    {
        string gumxPath = CreateProjectWithScreen("TestScreen", "", customCodeFolder: "Mine", generatedCodeFolder: "Gen");
        string moved = Path.Combine(TempDirectory, "Mine", "Screens", "TestScreen.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        File.WriteAllText(moved, "// my code");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.ReadAllText(moved).ShouldBe("// my code");
        File.Exists(Path.Combine(TempDirectory, "Gen", "Screens", "TestScreen.cs")).ShouldBeFalse();
    }

    [Fact]
    public void Codegen_WithPrune_AndACustomCodeFolder_KeepsBothFilesOfALiveElement()
    {
        string gumxPath = CreateProjectWithScreen("TestScreen", "", customCodeFolder: "Mine", generatedCodeFolder: "Gen");
        CliTestHelper.Run("codegen", gumxPath);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--prune");

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(Path.Combine(TempDirectory, "Gen", "Screens", "TestScreen.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "Mine", "Screens", "TestScreen.cs")).ShouldBeTrue();
    }

    [Fact]
    public void Codegen_WithPrune_AndACustomCodeFolder_RemovesOnlyTheGeneratedFileOfADeletedElement()
    {
        string gumxPath = CreateProjectWithScreen("TestScreen", "", customCodeFolder: "Mine", generatedCodeFolder: "Gen");
        string staleGenerated = Path.Combine(TempDirectory, "Gen", "Screens", "Gone.Generated.cs");
        string staleCustom = Path.Combine(TempDirectory, "Mine", "Screens", "Gone.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(staleGenerated)!);
        Directory.CreateDirectory(Path.GetDirectoryName(staleCustom)!);
        File.WriteAllText(staleGenerated, "//Code for Gone\r\npublic partial class Gone { }");
        File.WriteAllText(staleCustom, "partial class Gone { void Mine() { } }");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--prune");

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(staleGenerated).ShouldBeFalse();
        File.Exists(staleCustom).ShouldBeTrue("a custom file is never pruned");
        result.StandardOutput.ShouldContain("Orphaned custom code file (not removed): " + staleCustom);
    }

    [Fact]
    public void Codegen_WithPrune_AndAPrefix_KeepsPrefixedFilesAndPrunesOnesLeftInTheOldFolder()
    {
        string gumxPath = CreateProjectWithScreen("TestScreen", "GumCodeGen/");
        string leftBehind = WriteGeneratedFile("TestScreen");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--prune");

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(Path.Combine(TempDirectory, "GumCodeGen", "Screens", "TestScreen.Generated.cs")).ShouldBeTrue();
        File.Exists(leftBehind).ShouldBeFalse(
            customMessage: "the copy in the unprefixed folder no longer matches where the element generates");
        result.StandardOutput.ShouldContain("Pruned 1");
    }

    [Fact]
    public void Codegen_WhenProjectHasLocalizationCsv_GeneratedCodeContainsApplyLocalization()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);

        string screenXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ScreenSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>TestScreen</Name>
              <State>
                <Name>Default</Name>
                <Variable>
                  <Type>string</Type>
                  <Name>TextInstance.Text</Name>
                  <Value xsi:type="xsd:string">T_OK</Value>
                  <SetsValue>true</SetsValue>
                </Variable>
              </State>
              <Instance>
                <Name>TextInstance</Name>
                <BaseType>Text</BaseType>
                <DefinedByBase>false</DefinedByBase>
              </Instance>
            </ScreenSave>
            """;
        File.WriteAllText(Path.Combine(TempDirectory, "Screens", "TestScreen.gusx"), screenXml);

        File.WriteAllText(Path.Combine(TempDirectory, "LocalizationDB.csv"),
            "String ID,English,Spanish\nT_OK,OK,De acuerdo\n");

        string gumxContent = File.ReadAllText(gumxPath);
        gumxContent = gumxContent.Replace("</GumProjectSave>",
            "  <ScreenReference Name=\"TestScreen\" />\n" +
            "  <LocalizationFile>LocalizationDB.csv</LocalizationFile>\n" +
            "</GumProjectSave>");
        File.WriteAllText(gumxPath, gumxContent);

        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "./",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        string generatedPath = Path.Combine(TempDirectory, "Screens", "TestScreen.Generated.cs");
        File.Exists(generatedPath).ShouldBeTrue(
            customMessage: "codegen should have written the generated screen file");
        string generatedContents = File.ReadAllText(generatedPath);
        generatedContents.ShouldContain("public void ApplyLocalization()",
            customMessage: "the project declares a localization CSV, so codegen must load it and emit ApplyLocalization");
        generatedContents.ShouldContain("Translate(\"T_OK\")");
    }

    [Fact]
    public void Codegen_WhenExplicitValueDisagreesWithCrossElementReference_WarnsWithGum0002()
    {
        // Start from an unwired evaluator: the reference reads another element, and `codegen`
        // must not depend on another command having initialized it.
        ElementSaveExtensions.CustomEvaluateExpression = null;
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        AddComponent(gumxPath, "Styles",
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ComponentSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>Styles</Name>
              <BaseType>Container</BaseType>
              <State>
                <Name>Default</Name>
                <Variable Type="float" Name="Width" SetsValue="true">
                  <Value xsi:type="xsd:float">100</Value>
                </Variable>
              </State>
            </ComponentSave>
            """);
        AddComponent(gumxPath, "Button",
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ComponentSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>Button</Name>
              <BaseType>Container</BaseType>
              <State>
                <Name>Default</Name>
                <Variable Type="float" Name="Width" SetsValue="true">
                  <Value xsi:type="xsd:float">255</Value>
                </Variable>
                <VariableList xsi:type="VariableListSaveOfString">
                  <Type>string</Type>
                  <Name>VariableReferences</Name>
                  <IsFile>false</IsFile>
                  <IsHiddenInPropertyGrid>false</IsHiddenInPropertyGrid>
                  <Value>
                    <string>Width = Components/Styles.Width</string>
                  </Value>
                </VariableList>
              </State>
            </ComponentSave>
            """);
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "./",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        result.StandardError.ShouldContain("warning: Button:");
        result.StandardError.ShouldContain("would set it to 100");
    }

    [Fact]
    public void Codegen_WhenOneGeneratedFileIsReadOnly_ReportsItOnce_GeneratesTheRest_AndReturnsExitCode1()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        foreach (string name in new[] { "Badge", "Card", "Panel" })
        {
            AddComponent(gumxPath, name, $"<ComponentSave><Name>{name}</Name><BaseType>Container</BaseType><State><Name>Default</Name></State></ComponentSave>");
        }
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """{ "CodeProjectRoot": "Code/", "RootNamespace": "TestNamespace", "OutputLibrary": 5 }""");
        string components = Path.Combine(TempDirectory, "Code", "Components");
        string cardPath = Path.Combine(components, "Card.Generated.cs");
        Directory.CreateDirectory(components);
        File.WriteAllText(cardPath, "// old");

        CliTestHelper result;
        File.SetAttributes(cardPath, FileAttributes.ReadOnly);
        try
        {
            result = CliTestHelper.Run("codegen", gumxPath);
        }
        finally
        {
            File.SetAttributes(cardPath, FileAttributes.Normal);
        }

        result.ExitCode.ShouldBe(1);
        result.StandardError.Split("Error writing").Length.ShouldBe(2, customMessage: result.StandardError);
        result.StandardError.ShouldContain("Card.Generated.cs\": ");
        result.StandardOutput.ShouldContain("Generated code for 2 element(s).");
        File.ReadAllText(cardPath).ShouldBe("// old");
        File.Exists(Path.Combine(components, "Badge.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(components, "Panel.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(components, "Card.cs")).ShouldBeFalse();
    }

    private static void AddComponent(string gumxPath, string name, string componentXml)
    {
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(gumxPath)!, "Components", name + ".gucx"), componentXml);
        string gumxContent = File.ReadAllText(gumxPath);
        File.WriteAllText(gumxPath, gumxContent.Replace("</GumProjectSave>",
            $"  <ComponentReference Name=\"{name}\" />\n</GumProjectSave>"));
    }

    [Fact]
    public void Codegen_WhenFormsComponentInheritsSpriteWithoutBehaviors_SkipsItWithAnErrorAndExitsNonZero()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "Components", "FromSprite.gucx"),
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ComponentSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>FromSprite</Name>
              <BaseType>Sprite</BaseType>
              <State>
                <Name>Default</Name>
              </State>
            </ComponentSave>
            """);
        string gumxContent = File.ReadAllText(gumxPath);
        File.WriteAllText(gumxPath, gumxContent.Replace("</GumProjectSave>",
            "  <ComponentReference Name=\"FromSprite\" />\n</GumProjectSave>"));
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "./",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(1, customMessage: result.StandardOutput);
        result.StandardError.ShouldContain("error: FromSprite:");
        result.StandardError.ShouldContain("must either inherit from Container");
        File.Exists(Path.Combine(TempDirectory, "Components", "FromSprite.Generated.cs")).ShouldBeFalse();
    }

    [Fact]
    public void Codegen_WhenAMissingReferenceHasAnError_SkipsItWithTheErrorAndExitsNonZero()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        AddComponent(gumxPath, "FromSprite",
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ComponentSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>FromSprite</Name>
              <BaseType>Sprite</BaseType>
              <State>
                <Name>Default</Name>
              </State>
            </ComponentSave>
            """);
        AddComponent(gumxPath, "Main",
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ComponentSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>Main</Name>
              <BaseType>Container</BaseType>
              <State>
                <Name>Default</Name>
              </State>
              <Instance>
                <Name>Picture</Name>
                <BaseType>FromSprite</BaseType>
              </Instance>
            </ComponentSave>
            """);
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "./",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--element", "Main");

        result.ExitCode.ShouldBe(1, customMessage: result.StandardOutput);
        result.StandardError.ShouldContain("error: FromSprite:");
        result.StandardError.ShouldContain("1 element(s) skipped due to errors.");
        File.Exists(Path.Combine(TempDirectory, "Components", "FromSprite.Generated.cs")).ShouldBeFalse();
        File.Exists(Path.Combine(TempDirectory, "Components", "Main.Generated.cs")).ShouldBeTrue();
    }

    [Fact]
    public void Codegen_WhenRaylibOutputLibrary_GeneratesFindByNameWiring()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);

        string screenXml =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ScreenSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>TestScreen</Name>
              <Instance>
                <Name>TextInstance</Name>
                <BaseType>Text</BaseType>
                <DefinedByBase>false</DefinedByBase>
              </Instance>
            </ScreenSave>
            """;
        File.WriteAllText(Path.Combine(TempDirectory, "Screens", "TestScreen.gusx"), screenXml);

        string gumxContent = File.ReadAllText(gumxPath);
        gumxContent = gumxContent.Replace("</GumProjectSave>",
            "  <ScreenReference Name=\"TestScreen\" />\n</GumProjectSave>");
        File.WriteAllText(gumxPath, gumxContent);

        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "./",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 6,
              "ObjectInstantiationType": 1,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        // Plain (non-Forms) codegen names the generated class "<Element>Runtime" — same
        // convention as plain MonoGame — so the file is TestScreenRuntime.Generated.cs.
        string generatedPath = Path.Combine(TempDirectory, "Screens", "TestScreenRuntime.Generated.cs");
        File.Exists(generatedPath).ShouldBeTrue(
            customMessage: "codegen should have written the generated screen file");
        string generatedContents = File.ReadAllText(generatedPath);
        generatedContents.ShouldContain("using Gum.GueDeriving;");
        generatedContents.ShouldContain("SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default)");
    }

    [Fact]
    public void Codegen_WhenInstanceNamesAreNotLegalCSharp_EscapesThemWithTheSharedNameRules()
    {
        // The CLI's C# name check is the same NameRules the tool's NameVerifier delegates to (#7025).
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "Screens", "TestScreen.gusx"),
            """
            <?xml version="1.0" encoding="utf-8"?>
            <ScreenSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>TestScreen</Name>
              <State>
                <Name>Default</Name>
              </State>
              <Instance>
                <Name>class</Name>
                <BaseType>Text</BaseType>
                <DefinedByBase>false</DefinedByBase>
              </Instance>
              <Instance>
                <Name>1stText</Name>
                <BaseType>Text</BaseType>
                <DefinedByBase>false</DefinedByBase>
              </Instance>
            </ScreenSave>
            """);
        string gumxContent = File.ReadAllText(gumxPath);
        File.WriteAllText(gumxPath, gumxContent.Replace("</GumProjectSave>",
            "  <ScreenReference Name=\"TestScreen\" />\n</GumProjectSave>"));
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "./",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        string generated = File.ReadAllText(Path.Combine(TempDirectory, "Screens", "TestScreen.Generated.cs"));
        generated.ShouldContain("@class");
        generated.ShouldContain("_1stText");
    }

    [Fact]
    public void Codegen_WritesStandardElementsFallbackFile()
    {
        // Issue #3505: CI's Codegen Drift Check regeneration (Tests/GenerateAllCodeGenProjects.bat,
        // which shells out to this exact "gumcli codegen" path) needs the fallback file produced.
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "./",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        string generatedPath = Path.Combine(TempDirectory, "StandardElements.Generated.cs");
        File.Exists(generatedPath).ShouldBeTrue(
            customMessage: "codegen should have written the Standard Elements fallback file");
        string contents = File.ReadAllText(generatedPath);
        contents.ShouldContain("[ModuleInitializer]");
        contents.ShouldContain("ObjectFinder.Self.RegisterFallbackStandardElements(");
    }

    [Fact]
    public void Codegen_WithElementOption_DoesNotWriteStandardElementsFallbackFile()
    {
        // Issue #6042: the tool's per-element generation never writes the fallback file, so
        // --element must not either; only a full run does.
        string gumxPath = CreateProjectWithScreen("TestScreen", "");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--element", "TestScreen");

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(Path.Combine(TempDirectory, "Screens", "TestScreen.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "StandardElements.Generated.cs")).ShouldBeFalse();
    }

    [Fact]
    public void Codegen_WhenCodeProjectRootCannotBeCreated_ReportsTheErrorAndReturnsExitCode1()
    {
        // A file where the output folder should be makes directory creation fail on every OS, the
        // same way a committed absolute path to another machine's folder does.
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "Blocked"), "not a folder");
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "Blocked/Output/",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(1, customMessage: result.StandardError);
        result.StandardError.ShouldNotContain("Unhandled exception");
        result.StandardError.ShouldContain("Blocked");
    }

    [Fact]
    public void Codegen_WhenRaylibWithFullyInCode_ReturnsExitCode1WithClearError()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);

        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "./",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 6,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("FindByName");
    }

    [Fact]
    public void Codegen_WithoutPrune_LeavesOrphanedGeneratedFileAlone()
    {
        string gumxPath = CreateProjectWithCodeSettings();
        string orphanPath = WriteGeneratedFile("DeletedScreen");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath);

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(orphanPath).ShouldBeTrue(
            customMessage: "codegen must not remove anything unless --prune is passed");
    }

    [Fact]
    public void Codegen_WithPrune_DeletesOrphanedGeneratedFile()
    {
        string gumxPath = CreateProjectWithCodeSettings();
        string orphanPath = WriteGeneratedFile("DeletedScreen");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--prune");

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(orphanPath).ShouldBeFalse(
            customMessage: "a .Generated.cs file with no matching element is derived data and should be pruned");
        result.StandardOutput.ShouldContain("Pruned 1");
    }

    [Fact]
    public void Codegen_WithPrune_ReportsButDoesNotDeleteOrphanedCustomCodeFile()
    {
        string gumxPath = CreateProjectWithCodeSettings();
        WriteGeneratedFile("DeletedScreen");
        string customCodePath = Path.Combine(TempDirectory, "Screens", "DeletedScreen.cs");
        File.WriteAllText(customCodePath, "partial class DeletedScreen { }");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--prune");

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(customCodePath).ShouldBeTrue(
            customMessage: "custom code is user-authored and unrecoverable, so --prune must never delete it");
        result.StandardOutput.ShouldContain("DeletedScreen.cs");
    }

    [Fact]
    public void Codegen_WithPrune_AfterRemovingAnElement_DeletesItsUntouchedCustomStub()
    {
        string gumxPath = CreateProjectWithScreen("Shop", "");
        CliTestHelper.Run("codegen", gumxPath).ExitCode.ShouldBe(0);
        string customPath = Path.Combine(TempDirectory, "Screens", "Shop.cs");
        File.Exists(customPath).ShouldBeTrue("codegen writes the stub");
        RunEdit(gumxPath, """{ "op": "removeScreen", "name": "Shop" }""");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--prune");

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(Path.Combine(TempDirectory, "Screens", "Shop.Generated.cs")).ShouldBeFalse();
        File.Exists(customPath).ShouldBeFalse(
            "an untouched stub left without its generated half breaks the build (CS0759) and holds nothing to lose");
        result.StandardOutput.ShouldContain("Pruned " + customPath);
        result.StandardOutput.ShouldNotContain("Orphaned custom code file");
    }

    [Fact]
    public void Codegen_WithPrune_AfterRemovingAnElement_KeepsAnEditedCustomFile()
    {
        string gumxPath = CreateProjectWithScreen("Shop", "");
        CliTestHelper.Run("codegen", gumxPath).ExitCode.ShouldBe(0);
        string customPath = Path.Combine(TempDirectory, "Screens", "Shop.cs");
        string stub = File.ReadAllText(customPath);
        stub.ShouldContain("partial void CustomInitialize()");
        File.WriteAllText(customPath, stub.Replace("partial void CustomInitialize()", "int score; partial void CustomInitialize()"));
        RunEdit(gumxPath, """{ "op": "removeScreen", "name": "Shop" }""");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--prune");

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        File.Exists(customPath).ShouldBeTrue("a custom file with any code in it is user-authored and stays");
        result.StandardOutput.ShouldContain("Orphaned custom code file (not removed): " + customPath);
    }

    [Fact]
    public void Codegen_WithPrune_WhenNothingOrphaned_ReportsNothingPruned()
    {
        string gumxPath = CreateProjectWithCodeSettings();

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--prune");

        result.ExitCode.ShouldBe(0, customMessage: result.StandardError);
        result.StandardOutput.ShouldContain("Pruned 0");
    }

    /// <summary>
    /// An element whose .codsj cannot be read is skipped, as is one whose code uses it; the rest generate, and
    /// --prune removes nothing (#9871).
    /// </summary>
    [Fact]
    public void Codegen_UnreadableElementCodeSettings_SkipsThatElement_GeneratesTheOthers_AndPrunesNothing()
    {
        string gumxPath = CreateProjectWithCodeSettings();
        RunEdit(gumxPath, """
            { "op": "addComponent", "name": "Broken" },
            { "op": "addComponent", "name": "Fine" },
            { "op": "addScreen", "name": "UsesBroken" },
            { "op": "addInstance", "element": "UsesBroken", "name": "Inner", "type": "Broken" }
            """);
        string settingsPath = Path.Combine(TempDirectory, "Components", "Broken.codsj");
        File.WriteAllText(settingsPath, "{ \"Namespace\": ");
        string leftover = WriteGeneratedFile("DeletedScreen");

        CliTestHelper result = CliTestHelper.Run("codegen", gumxPath, "--prune");

        result.ExitCode.ShouldBe(1, customMessage: result.StandardOutput);
        result.StandardError.ShouldContain("Did not generate code for \"Broken\"");
        result.StandardError.ShouldContain("Did not generate code for \"UsesBroken\"");
        result.StandardError.ShouldContain("Broken.codsj");
        result.StandardError.ShouldContain("Did not look for orphaned code files");
        string[] generated = Directory.GetFiles(TempDirectory, "*.Generated.cs", SearchOption.AllDirectories);
        generated.ShouldContain(file => Path.GetFileName(file).StartsWith("Fine"));
        generated.ShouldNotContain(file => Path.GetFileName(file).StartsWith("Broken") || Path.GetFileName(file).StartsWith("UsesBroken"));
        File.Exists(leftover).ShouldBeTrue();
        File.ReadAllText(settingsPath).ShouldBe("{ \"Namespace\": ");
    }

    private string CreateProjectWithCodeSettings()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "./",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);
        return gumxPath;
    }

    private string CreateProjectWithScreen(string screenName, string generatedCodeFolderPrefix,
        string customCodeFolder = "", string generatedCodeFolder = "", bool markGeneratedCodeFolder = false)
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new ProjectCreator().Create(gumxPath);
        File.WriteAllText(Path.Combine(TempDirectory, "Screens", screenName + ".gusx"),
            $"""
            <?xml version="1.0" encoding="utf-8"?>
            <ScreenSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <Name>{screenName}</Name>
              <State>
                <Name>Default</Name>
              </State>
            </ScreenSave>
            """);
        string gumxContent = File.ReadAllText(gumxPath);
        File.WriteAllText(gumxPath, gumxContent.Replace("</GumProjectSave>",
            $"  <ScreenReference Name=\"{screenName}\" />\n</GumProjectSave>"));
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            $$"""
            {
              "CodeProjectRoot": "./",
              "GeneratedCodeFolder": "{{generatedCodeFolder}}",
              "CustomCodeFolder": "{{customCodeFolder}}",
              "MarkGeneratedCodeFolder": {{markGeneratedCodeFolder.ToString().ToLowerInvariant()}},
              "GeneratedCodeFolderPrefix": "{{generatedCodeFolderPrefix}}",
              "RootNamespace": "TestNamespace",
              "OutputLibrary": 5,
              "ObjectInstantiationType": 0,
              "SyntaxVersion": "*"
            }
            """);
        return gumxPath;
    }

    private void RunEdit(string gumxPath, string operationJson)
    {
        string operationsPath = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(operationsPath, $$"""{ "version": 1, "operations": [ {{operationJson}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", gumxPath, operationsPath);
        result.ExitCode.ShouldBe(0, customMessage: result.StandardError + result.StandardOutput);
    }

    private string WriteGeneratedFile(string elementName)
    {
        string screensDirectory = Path.Combine(TempDirectory, "Screens");
        Directory.CreateDirectory(screensDirectory);
        string path = Path.Combine(screensDirectory, elementName + ".Generated.cs");
        File.WriteAllText(path, $"//Code for {elementName}\r\npublic partial class {elementName} {{ }}");
        return path;
    }
}
