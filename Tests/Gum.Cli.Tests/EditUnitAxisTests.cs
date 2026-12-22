using System.Text.Json;
using Gum.Cli.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// #9457: <c>gumcli edit</c> refuses a position unit of the other axis, such as <c>PixelsFromLeft</c> for
/// <c>YUnits</c>, and <c>gumcli describe</c> does not list it. One that is already stored stays.
/// </summary>
public class EditUnitAxisTests : BaseTestClass
{
    [Theory]
    [InlineData("Panel.YUnits", "\"PixelsFromLeft\"", "PixelsFromLeft, which is an X-axis unit", "PixelsFromTop")]
    [InlineData("Panel.YUnits", "\"PixelsFromRight\"", "PixelsFromRight, which is an X-axis unit", "PixelsFromBottom")]
    [InlineData("Panel.YUnits", "\"PixelsFromCenterX\"", "PixelsFromCenterX, which is an X-axis unit", "PixelsFromCenterY")]
    [InlineData("Panel.YUnits", "\"PercentageWidth\"", "PercentageWidth, which is an X-axis unit", "PercentageHeight")]
    [InlineData("Panel.YUnits", "0", "PixelsFromLeft, which is an X-axis unit", "PixelsFromTop")]
    [InlineData("Panel.XUnits", "\"PixelsFromTop\"", "PixelsFromTop, which is a Y-axis unit", "PixelsFromLeft")]
    [InlineData("Panel.XUnits", "\"PixelsFromBaseline\"", "PixelsFromBaseline, which is a Y-axis unit", "PixelsFromLeft")]
    [InlineData("Panel.GradientY1Units", "\"PixelsFromLeft\"", "PixelsFromLeft, which is an X-axis unit", "PixelsFromTop")]
    [InlineData("YUnits", "\"PixelsFromLeft\"", "PixelsFromLeft, which is an X-axis unit", "PixelsFromTop")]
    [InlineData("PanelUnits", "\"PixelsFromLeft\"", "PixelsFromLeft, which is an X-axis unit", "PixelsFromTop")]
    public void SetVariable_UnitOfTheOtherAxis_IsRefusedNamingTheUnitsToUse(string name, string value, string reason, string suggested)
    {
        (GumProjectSave project, _) = CreateProject();

        ProjectEditResult result = Apply(project,
            $$"""{ "op": "setVariable", "element": "Hud", "name": "{{name}}", "value": {{value}} }""");

        result.Failure.ShouldBe(ProjectEditFailure.OperationFailed);
        result.Message.ShouldNotBeNull().ShouldContain($"\"{name}\" cannot be set to {reason}");
        result.Message.Split("Use one of:")[1].ShouldContain(suggested);
    }

    // Baseline and CenterYInverted have no X counterpart but are Y units.
    [Theory]
    [InlineData("Panel.YUnits", PositionUnitType.PixelsFromBottom)]
    [InlineData("Panel.YUnits", PositionUnitType.PixelsFromBaseline)]
    [InlineData("Panel.YUnits", PositionUnitType.PixelsFromCenterYInverted)]
    [InlineData("Panel.XUnits", PositionUnitType.PixelsFromRight)]
    [InlineData("Panel.GradientX1Units", PositionUnitType.PercentageWidth)]
    public void SetVariable_UnitOfItsOwnAxis_IsStored(string name, PositionUnitType value)
    {
        (GumProjectSave project, ComponentSave hud) = CreateProject();

        ProjectEditResult result = Apply(project,
            $$"""{ "op": "setVariable", "element": "Hud", "name": "{{name}}", "value": "{{value}}" }""");

        result.Succeeded.ShouldBeTrue(result.Message);
        hud.DefaultState!.GetValue(name).ShouldBe(value);
    }

    [Theory]
    [InlineData("YUnits = PositionUnitType.PixelsFromLeft")]
    [InlineData("YUnits = \"PixelsFromLeft\"")]
    [InlineData("YUnits = Panel.Visible ? PositionUnitType.PixelsFromTop : PositionUnitType.PixelsFromLeft")]
    public void SetVariableReferences_NewRowWithAUnitOfTheOtherAxis_IsRefused_ButAStoredOneStays(string line)
    {
        (GumProjectSave project, ComponentSave hud) = CreateProject();
        string stored = JsonSerializer.Serialize(line);

        ProjectEditResult typed = Apply(project,
            $$"""{ "op": "setVariableReferences", "element": "Hud", "instance": "Label", "lines": [ {{stored}} ] }""");

        typed.Failure.ShouldBe(ProjectEditFailure.OperationFailed);
        typed.Message.ShouldNotBeNull().ShouldContain("PixelsFromLeft, which is an X-axis unit");

        hud.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Label.VariableReferences", Type = "string", Value = new List<string> { line }
        });
        ProjectEditResult added = Apply(project,
            $$"""{ "op": "setVariableReferences", "element": "Hud", "instance": "Label", "lines": [ {{stored}}, "X = Panel.X" ] }""");

        added.Succeeded.ShouldBeTrue(added.Message);
        hud.DefaultState.GetVariableListSave("Label.VariableReferences")!.ValueAsIList.Cast<string>().ShouldContain(line);
    }

    [Fact]
    public void SetVariableReferences_ConditionThatComparesTheOtherAxis_IsAccepted()
    {
        (GumProjectSave project, _) = CreateProject();

        ProjectEditResult result = Apply(project, """
            { "op": "setVariableReferences", "element": "Hud", "instance": "Label", "lines": [
              "YUnits = Panel.XUnits == PositionUnitType.PixelsFromLeft ? PositionUnitType.PixelsFromTop : PositionUnitType.PixelsFromBottom" ] }
            """);

        result.Succeeded.ShouldBeTrue(result.Message);
    }

    [Fact]
    public void Describe_ListsOnlyUnitsThatSetVariableAccepts()
    {
        (GumProjectSave project, ComponentSave hud) = CreateProject();
        ElementDescription description = new ElementDescriptionService(new VariableDefinedByTypeLogic(), new DefaultTypeResolver())
            .Describe(hud, hud.GetInstance("Panel"));

        foreach (string name in new[] { "Panel.XUnits", "Panel.YUnits", "Panel.GradientX2Units", "Panel.GradientY2Units" })
        {
            IReadOnlyList<string> listed = description.Variables.Single(item => item.Name == name).Values.ShouldNotBeNull();
            string[] accepted = Enum.GetNames<PositionUnitType>()
                .Where(unit => Apply(project, $$"""{ "op": "setVariable", "element": "Hud", "name": "{{name}}", "value": "{{unit}}" }""").Succeeded)
                .ToArray();
            listed.ShouldBe(accepted, name);
            accepted.Length.ShouldBeInRange(4, 6);
        }
    }

    private (GumProjectSave Project, ComponentSave Hud) CreateProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        ProjectEditResult setup = Apply(project, """
            { "op": "addComponent", "name": "Hud" },
            { "op": "addInstance", "element": "Hud", "name": "Panel", "type": "Rectangle" },
            { "op": "addInstance", "element": "Hud", "name": "Label", "type": "Text" },
            { "op": "exposeVariable", "element": "Hud", "instance": "Panel", "variable": "YUnits", "name": "PanelUnits" }
            """);
        setup.Succeeded.ShouldBeTrue(setup.Message);
        return (project, project.Components.Single(item => item.Name == "Hud"));
    }

    private static ProjectEditResult Apply(GumProjectSave project, string operations) =>
        EditCommand.CreateEditService().Apply(project, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
}
