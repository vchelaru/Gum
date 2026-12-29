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

    [Fact]
    public void VerticalSliderAfterAddFormsUpdatedTheBehavior_ChecksAndGeneratesItsOrientation()
    {
        string gumx = CreateProject(isBehaviorOld: true, isComponentOld: true);
        CliTestHelper.Run("add-forms", gumx, "--behaviors-only", "--overwrite-behaviors").ExitCode.ShouldBe(0);
        XElement category = XDocument.Load(Path.Combine(TempDirectory, "Components", "Controls", "Slider.gucx")).Root!.Elements("Category")
            .Single(element => (string?)element.Element("Name") == "OrientationCategory");
        category.Elements("State").Select(state => (string?)state.Element("Name")).ShouldBe(new[] { "Horizontal", "Vertical" });
        category.Descendants("Variable").ShouldBeEmpty();
        Edit(gumx, """
            { "op": "addScreen", "name": "VolumeScreen" },
            { "op": "addInstance", "element": "VolumeScreen", "name": "Volume", "type": "Controls/Slider" },
            { "op": "setVariable", "element": "VolumeScreen", "name": "Volume.Orientation", "value": "Vertical" }
            """);

        string code = ShouldCheckAndGenerate(gumx);

        code.ShouldContain("Volume.Orientation = global::Gum.Forms.Controls.Orientation.Vertical");
        code.ShouldNotContain("ThumbInstance");
        // The type is saved as a hand edit saves it.
        XDocument.Load(Path.Combine(TempDirectory, "Screens", "VolumeScreen.gusx")).Descendants("Variable")
            .Single(variable => (string?)variable.Attribute("Name") == "Volume.ThumbInstance.YUnits").Attribute("Type")!.Value.ShouldBe("PositionUnitType");
    }

    /// <summary>
    /// A horizontal slider saves only its thumb's X beside what the author set, as it did before it had an Orientation. An
    /// empty range saves a 0 too.
    /// </summary>
    [Theory]
    [InlineData(0, 100, 30, 30)]
    [InlineData(10, 90, 50, 50)]
    [InlineData(5, 5, 5, 0)]
    public void HorizontalSliderWithAValue_SavesOnlyItsThumbX(double minimum, double maximum, double value, double thumbX)
    {
        string gumx = CreateProject(isBehaviorOld: false, isComponentOld: false);

        Edit(gumx, $$"""
            { "op": "addScreen", "name": "VolumeScreen" },
            { "op": "addInstance", "element": "VolumeScreen", "name": "Volume", "type": "Controls/Slider" },
            { "op": "setVariable", "element": "VolumeScreen", "name": "Volume.Minimum", "value": {{minimum}} },
            { "op": "setVariable", "element": "VolumeScreen", "name": "Volume.Maximum", "value": {{maximum}} },
            { "op": "setVariable", "element": "VolumeScreen", "name": "Volume.Value", "value": {{value}} }
            """);

        XDocument.Load(Path.Combine(TempDirectory, "Screens", "VolumeScreen.gusx")).Descendants("Variable")
            .Select(variable => $"{(string?)variable.Attribute("Type")} {(string?)variable.Attribute("Name")} = {variable.Element("Value")?.Value}")
            .ShouldBe(new[]
            {
                $"double Volume.Maximum = {maximum}",
                $"double Volume.Minimum = {minimum}",
                $"float Volume.ThumbInstance.X = {thumbX}",
                $"double Volume.Value = {value}",
            }, ignoreOrder: true);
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
            (element.Name.LocalName == "string" && element.Value is "OrientationCategoryState" or "ThumbInstance.Y" or
                "ThumbInstance.XOrigin" or "ThumbInstance.XUnits" or "ThumbInstance.YUnits") ||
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
