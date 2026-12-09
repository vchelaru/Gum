using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>Which rows of a project read a design token: the Tokens tab's Used by count and delete warning (#9018).</summary>
public class DesignTokenUsagesTests
{
    private readonly GumProjectSave _project = new GumProjectSave();

    private ComponentSave AddComponent(string name)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        _project.Components.Add(component);
        return component;
    }

    private static void AddReferences(StateSave state, string? owner, params string[] lines) =>
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = owner == null ? "VariableReferences" : owner + ".VariableReferences",
            Type = "string",
            Value = lines.ToList(),
        });

    [Fact]
    public void Find_ShouldListEveryRowAndTextTagThatReadsTheToken_AndNothingElse()
    {
        ComponentSave card = AddComponent("Card");
        AddReferences(card.DefaultState!, "Background", "FillColor = {Design:colors.primary}", "Width = {Design:numbers.padding} * 2");
        AddReferences(card.DefaultState!, null, "Height = {Design:colors.primaryDark}", "// Y = {Design:colors.primary}");
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        StateSave highlighted = new StateSave { Name = "Highlighted", ParentContainer = card };
        category.States.Add(highlighted);
        card.Categories.Add(category);
        AddReferences(highlighted, "Background", "Color = {Design:colors.primary}.Red");
        ScreenSave screen = new ScreenSave { Name = "Main" };
        StateSave screenState = new StateSave { Name = "Default", ParentContainer = screen };
        screenState.Variables.Add(new VariableSave { Name = "Title.Text", Type = "string", Value = "[Color={Design:colors.primary}]Hi[/Color]", SetsValue = true });
        screen.States.Add(screenState);
        _project.Screens.Add(screen);

        IReadOnlyList<DesignTokenUsage> usages = DesignTokenUsages.Find(_project, "{Design:colors.primary}");

        usages.Select(usage => usage.Describe()).ShouldBe(new[]
        {
            "Screens/Main · Title.Text (BBCode tag)",
            "Components/Card · Background.FillColor",
            "Components/Card · Background.Color (Highlighted)",
        }, ignoreOrder: true);
    }

    [Fact]
    public void CountByReference_ShouldCountEachRowOnce()
    {
        ComponentSave card = AddComponent("Card");
        AddReferences(card.DefaultState!, null, "X = {Design:numbers.padding} + {Design:numbers.padding}", "Y = {Design:numbers.padding}");

        IReadOnlyDictionary<string, int> counts = DesignTokenUsages.CountByReference(_project);

        counts["{Design:numbers.padding}"].ShouldBe(2);
        counts.ContainsKey("{Design:colors.primary}").ShouldBeFalse();
    }
}
