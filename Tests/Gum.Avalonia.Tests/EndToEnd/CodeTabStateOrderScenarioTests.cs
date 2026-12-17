using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The Code tab's preview follows every edit to a category's state order (issue #9318): the
/// generated enum lists the states in the category's order, so each edit that changes the order or
/// membership must regenerate the preview while the tab is shown.
/// </summary>
[Trait("Category", "EndToEnd")]
public class CodeTabStateOrderScenarioTests
{
    [AvaloniaFact]
    public void DraggingAState_RegeneratesTheEnum_AndUndoRestoresIt()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = AddCardWithStates(code);
        code.Select(card);
        StatesTabHarness states = code.Tree.States;
        EnumMembers(code.Preview, "Looks").ShouldBe(new[] { "A", "B", "C" });

        states.Drag(states.ItemFor("Looks", "C"), states.ItemFor("Looks", "A"), 0.2);

        states.Shown().ShouldBe(new[] { "Looks: C, A, B", "Size: Big" });
        EnumMembers(code.Preview, "Looks").ShouldBe(new[] { "C", "A", "B" });

        code.Undo();
        EnumMembers(code.Preview, "Looks").ShouldBe(new[] { "A", "B", "C" });
    }

    [AvaloniaFact]
    public void SortingACategoryAlphabetically_RegeneratesTheEnum()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        StateSaveCategory looks = code.Project.AddCategory(card, "Looks");
        code.Project.AddState(card, looks, "Zed");
        code.Project.AddState(card, looks, "Alpha");
        code.Tree.SaveAll();
        code.Select(card);
        StatesTabHarness states = code.Tree.States;
        EnumMembers(code.Preview, "Looks").ShouldBe(new[] { "Zed", "Alpha" });

        states.RightClick(states.ItemFor("Looks"));
        states.PickMenu("Sort Alphabetically");

        EnumMembers(code.Preview, "Looks").ShouldBe(new[] { "Alpha", "Zed" });
    }

    [AvaloniaFact]
    public void MovingAStateToAnotherCategory_RegeneratesBothEnums()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = AddCardWithStates(code);
        code.Select(card);
        StatesTabHarness states = code.Tree.States;

        states.RightClick(states.ItemFor("Looks", "B"));
        states.PickMenu("Move to category", "Size");

        states.Shown().ShouldBe(new[] { "Looks: A, C", "Size: Big, B" });
        EnumMembers(code.Preview, "Looks").ShouldBe(new[] { "A", "C" });
        EnumMembers(code.Preview, "Size").ShouldBe(new[] { "Big", "B" });
    }

    private static ComponentSave AddCardWithStates(CodeTabHarness code)
    {
        ComponentSave card = code.Project.AddComponent("Card");
        StateSaveCategory looks = code.Project.AddCategory(card, "Looks");
        code.Project.AddState(card, looks, "A");
        code.Project.AddState(card, looks, "B");
        code.Project.AddState(card, looks, "C");
        code.Project.AddState(card, code.Project.AddCategory(card, "Size"), "Big");
        code.Tree.SaveAll();
        return card;
    }

    // The members of "public enum <name> { ... }" in the preview, in order.
    private static List<string> EnumMembers(string preview, string enumName)
    {
        Match match = Regex.Match(preview, @"public enum " + enumName + @"\s*\{(?<body>[^}]*)\}");
        match.Success.ShouldBeTrue($"the preview has no enum {enumName}:\n{preview}");
        return match.Groups["body"].Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
    }
}
