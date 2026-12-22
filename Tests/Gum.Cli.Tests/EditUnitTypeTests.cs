using Gum.Cli.Commands;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// #9510: <c>gumcli describe</c> and <c>edit</c> use the same unit names for a units variable that a file stores as
/// <c>GeneralUnitType</c>, and a refusal suggests only units that work.
/// </summary>
public class EditUnitTypeTests : BaseTestClass
{
    // PercentageOfFile has no PositionUnitType counterpart, so it keeps its stored type after loading.
    [Theory]
    [InlineData("Panel.YUnits", GeneralUnitType.PixelsFromLarge)]
    [InlineData("Panel.XUnits", GeneralUnitType.PercentageOfFile)]
    [InlineData("Panel.GradientY1Units", GeneralUnitType.PixelsFromMiddle)]
    public void StoredAsGeneralUnitType_DescribeAndEditAgree(string name, GeneralUnitType stored)
    {
        string projectPath = CreateProjectFile(name, stored);
        GumProjectSave project = Load(projectPath);

        AssertEditTakesWhatDescribeLists(project, "Hud", "Panel", name);
    }

    [Fact]
    public void ExposedVariableStoredAsGeneralUnitType_DescribeAndEditAgree()
    {
        string projectPath = CreateProjectFile("Panel.YUnits", GeneralUnitType.PercentageOfFile);
        GumProjectSave project = Load(projectPath);
        Apply(project, """
            { "op": "exposeVariable", "element": "Hud", "instance": "Panel", "variable": "YUnits", "name": "PanelUnits" },
            { "op": "addComponent", "name": "Outer" },
            { "op": "addInstance", "element": "Outer", "name": "Inner", "type": "Hud" }
            """).Succeeded.ShouldBeTrue();

        AssertEditTakesWhatDescribeLists(project, "Outer", "Inner", "Inner.PanelUnits");
    }

    [Fact]
    public void SetVariable_OnAUnitWithNoCounterpart_StoresTheDeclaredType()
    {
        string projectPath = CreateProjectFile("Panel.XUnits", GeneralUnitType.PercentageOfFile);
        GumProjectSave project = Load(projectPath);

        Apply(project, """{ "op": "setVariable", "element": "Hud", "name": "Panel.XUnits", "value": "PixelsFromRight" }""")
            .Succeeded.ShouldBeTrue();

        VariableSave variable = project.Components.Single().DefaultState!.GetVariableSave("Panel.XUnits")!;
        variable.Type.ShouldBe(nameof(PositionUnitType));
        variable.Value.ShouldBe(PositionUnitType.PixelsFromRight);
    }

    [Theory]
    [InlineData("Panel.XUnits", "PixelsFromTop", "PixelsFromLeft, PercentageWidth, PixelsFromRight, PixelsFromCenterX.")]
    [InlineData("Panel.YUnits", "PixelsFromLeft", "PixelsFromTop, PercentageHeight, PixelsFromBottom, PixelsFromCenterY, PixelsFromBaseline.")]
    [InlineData("Panel.GradientY1Units", "PixelsFromLeft", "PixelsFromTop, PercentageHeight, PixelsFromBottom, PixelsFromCenterY.")]
    [InlineData("Panel.GradientY1Units", "PixelsFromBaseline", "PixelsFromTop, PercentageHeight, PixelsFromBottom, PixelsFromCenterY.")]
    public void Refusal_SuggestsOnlyUnitsThatWork(string name, string value, string suggested)
    {
        GumProjectSave project = Load(CreateProjectFile("Panel.YUnits", GeneralUnitType.PixelsFromSmall));

        ProjectEditResult result = Apply(project,
            $$"""{ "op": "setVariable", "element": "Hud", "name": "{{name}}", "value": "{{value}}" }""");

        result.Failure.ShouldBe(ProjectEditFailure.OperationFailed);
        result.Message.ShouldNotBeNull().ShouldEndWith("Use one of: " + suggested);
    }

    private static void AssertEditTakesWhatDescribeLists(GumProjectSave project, string elementName, string instanceName, string name)
    {
        ElementSave element = project.Components.Single(item => item.Name == elementName);
        IReadOnlyList<string> listed = new ElementDescriptionService(new VariableDefinedByTypeLogic(), new DefaultTypeResolver())
            .Describe(element, element.GetInstance(instanceName)).Variables.Single(item => item.Name == name).Values.ShouldNotBeNull();

        listed.ShouldContain(nameof(PositionUnitType.PixelsFromTop).Replace("Top", name.Contains('X') ? "Left" : "Top"));
        string[] accepted = Enum.GetNames<PositionUnitType>().Concat(Enum.GetNames<GeneralUnitType>()).Distinct()
            .Where(unit => Apply(project,
                $$"""{ "op": "setVariable", "element": "{{elementName}}", "name": "{{name}}", "value": "{{unit}}" }""").Succeeded)
            .ToArray();
        listed.ShouldBe(accepted, ignoreOrder: true);
    }

    private string CreateProjectFile(string name, GeneralUnitType stored)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        GumProjectSave project = Load(projectPath);
        Apply(project, """
            { "op": "addComponent", "name": "Hud" },
            { "op": "addInstance", "element": "Hud", "name": "Panel", "type": "Rectangle" }
            """).Succeeded.ShouldBeTrue();
        project.Components.Single().DefaultState!.Variables.Add(new VariableSave
        {
            Name = name, Type = nameof(GeneralUnitType), Value = (int)stored, SetsValue = true
        });
        project.Save(projectPath, saveElements: true);
        return projectPath;
    }

    private static GumProjectSave Load(string projectPath)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        return project;
    }

    private static ProjectEditResult Apply(GumProjectSave project, string operations) =>
        EditCommand.CreateEditService().Apply(project, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
}
