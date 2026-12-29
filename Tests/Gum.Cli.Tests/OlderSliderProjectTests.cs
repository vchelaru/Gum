using System.Xml.Linq;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// A project made before the shipped Slider had an Orientation keeps working (#10024), whether it has only its old component
/// (behaviors updated by <c>add-forms --overwrite-behaviors</c>) or its old behavior too.
/// </summary>
public class OlderSliderProjectTests : BaseTestClass
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void SliderWithoutTheOrientationEntries_ChecksAndGeneratesCodeWithoutAMessage(bool isBehaviorOld, bool isComponentOld)
    {
        string gumx = CreateProject(isBehaviorOld, isComponentOld);
        Edit(gumx, """
            { "op": "addScreen", "name": "VolumeScreen" },
            { "op": "addInstance", "element": "VolumeScreen", "name": "Volume", "type": "Controls/Slider" },
            { "op": "setVariable", "element": "VolumeScreen", "name": "Volume.Value", "value": 30 }
            """);

        ShouldCheckAndGenerate(gumx).ShouldContain("Volume.Value = 30");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VerticalSlider_ChecksAndGeneratesItsOrientation(bool isComponentOld)
    {
        string gumx = CreateProject(isBehaviorOld: false, isComponentOld);
        Edit(gumx, """
            { "op": "addScreen", "name": "VolumeScreen" },
            { "op": "addInstance", "element": "VolumeScreen", "name": "Volume", "type": "Controls/Slider" },
            { "op": "setVariable", "element": "VolumeScreen", "name": "Volume.Orientation", "value": "Vertical" }
            """);

        string code = ShouldCheckAndGenerate(gumx);

        code.ShouldContain("Volume.Orientation = global::Gum.Forms.Controls.Orientation.Vertical");
        // The control places its thumb, and Volume.Visual has no member for it.
        code.ShouldNotContain("ThumbInstance");
    }

    private string CreateProject(bool isBehaviorOld, bool isComponentOld)
    {
        string gumx = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", gumx, "--template", "forms").ExitCode.ShouldBe(0);
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        File.WriteAllText(Path.Combine(TempDirectory, "ProjectCodeSettings.codsj"),
            """{ "CodeProjectRoot": "./", "RootNamespace": "MyGame", "OutputLibrary": "GumForms", "ObjectInstantiationType": "FullyInCode" }""");
        if (isBehaviorOld)
        {
            RemoveOrientation(Path.Combine(TempDirectory, "Behaviors", "SliderBehavior.behx"));
        }
        if (isComponentOld)
        {
            RemoveOrientation(Path.Combine(TempDirectory, "Components", "Controls", "Slider.gucx"));
        }
        return gumx;
    }

    private static void RemoveOrientation(string file)
    {
        XDocument document = XDocument.Load(file);
        List<XElement> added = document.Root!.Descendants().Where(element =>
            (element.Name.LocalName == "Category" && (string?)element.Element("Name") == "OrientationCategory") ||
            ((string?)element.Attribute("Name") is "Orientation" or "OrientationCategoryState") ||
            (element.Name.LocalName == "string" && element.Value is "OrientationCategoryState" or "ThumbInstance.Y") ||
            (element.Name.LocalName == "ToolOnlyVariableReference" && element.Value.Contains("Orientation"))).ToList();
        added.Count.ShouldBeGreaterThan(2);
        added.Remove();
        document.Save(file);
    }

    private void Edit(string gumx, string operations)
    {
        string file = Path.Combine(TempDirectory, "operations.json");
        File.WriteAllText(file, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", gumx, file);
        result.ExitCode.ShouldBe(0, result.StandardError);
    }

    // The generated code of VolumeScreen.
    private string ShouldCheckAndGenerate(string gumx)
    {
        CliTestHelper check = CliTestHelper.Run("check", gumx);
        check.ExitCode.ShouldBe(0, check.StandardOutput + check.StandardError);
        check.StandardOutput.Trim().ShouldEndWith("No errors found.");
        (check.StandardOutput + check.StandardError).ShouldNotContain("warning", Case.Insensitive);

        CliTestHelper codegen = CliTestHelper.Run("codegen", gumx);
        codegen.ExitCode.ShouldBe(0, codegen.StandardOutput + codegen.StandardError);
        (codegen.StandardOutput + codegen.StandardError).ShouldNotContain("warning", Case.Insensitive);
        codegen.StandardError.Trim().Split('\n').Length.ShouldBe(1, "only the version line: " + codegen.StandardError);
        return File.ReadAllText(Directory.GetFiles(TempDirectory, "VolumeScreen*.Generated.cs", SearchOption.AllDirectories).Single());
    }
}
