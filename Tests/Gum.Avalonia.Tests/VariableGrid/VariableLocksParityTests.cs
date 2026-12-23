using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Gum.PropertyGridHelpers;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// <see cref="VariableLocks"/>, which every other edit asks, agrees with the rows the Variables tab shows read-only (#9534).
/// </summary>
public class VariableLocksParityTests
{
    [AvaloniaTheory]
    [InlineData(true, false, "Visible")]
    [InlineData(true, true, "X")]
    [InlineData(false, false, "")]
    public void AnInstancesRows_MatchTheLocks(bool hasBehaviorLine, bool isCategoryStateWithALine, string locked)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = ForcedCategoryRowScenarioTests.AddButton(grid,
            hasBehaviorLine ? "ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Disabled\"" : null);
        StateSave state = button.GetDefaultStateOrThrow();
        grid.Select(button);
        if (isCategoryStateWithALine)
        {
            state = button.Categories.Single().States.Single(item => item.Name == "Disabled");
            SetLines(state, "Ring", "X = Y");
            grid.Select(state);
        }
        grid.Select(ring);

        ShouldMatch(grid, new VariableLocks(button, ring, state), locked);
    }

    // Label exposes Caption.Height as TextHeight; a line locks it from inside Label or by the exposed name.
    [AvaloniaTheory]
    [InlineData("inner", true, "TextHeight")]
    [InlineData("inner", false, "TextHeight")]
    [InlineData("exposed", true, "TextHeight")]
    public void AnExposedRow_MatchesTheLocks(string lineIs, bool isInstanceSelected, string locked)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave label = grid.Project.AddComponent("Label");
        grid.Project.AddInstance(label, "Caption", "Container");
        StateSave labelState = label.GetDefaultStateOrThrow();
        labelState.SetValue("Caption.Height", 20f, "float");
        labelState.GetVariableSave("Caption.Height")!.ExposedAsName = "TextHeight";
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave one = grid.Project.AddInstance(card, "One", "Label");
        if (lineIs == "inner")
        {
            SetLines(labelState, "Caption", "Height = Width");
        }
        else
        {
            SetLines(card.GetDefaultStateOrThrow(), "One", "TextHeight = Width");
        }
        grid.Select(isInstanceSelected ? card : label);
        if (isInstanceSelected)
        {
            grid.Select(one);
        }

        ShouldMatch(grid, isInstanceSelected
            ? new VariableLocks(card, one, card.GetDefaultStateOrThrow())
            : new VariableLocks(label, null, labelState), locked);
    }

    // The line is on the instance in the base of the base.
    [AvaloniaFact]
    public void AnInheritedInstancesRows_MatchTheLocks()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        grid.Project.AddComponent("BigCard", "Card");
        ComponentSave hugeCard = grid.Project.AddComponent("HugeCard", "BigCard");
        grid.Project.AddInstance(card, "One", "Container");
        SetLines(card.GetDefaultStateOrThrow(), "One", "Width = Height");
        InstanceSave one = hugeCard.Instances.Single();
        grid.Select(hugeCard);
        grid.Select(one);

        ShouldMatch(grid, new VariableLocks(hugeCard, one, hugeCard.GetDefaultStateOrThrow()), "Width");
    }

    [AvaloniaFact]
    public void ALockedInstancesRows_MatchTheLocks()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave one = grid.Project.AddInstance(card, "One", "Container");
        one.Locked = true;
        grid.Select(card);
        grid.Select(one);
        VariableLocks locks = new VariableLocks(card, one, card.GetDefaultStateOrThrow());

        foreach (string name in new[] { "X", "Width", "Visible", "Locked" })
        {
            locks.IsLocked(name).ShouldBe(grid.Member(name).IsReadOnly, name);
        }
        locks.IsLocked("Locked").ShouldBeFalse();
    }

    // A value the category state stores beats Default's line, unless the state also changes what the line reads.
    [AvaloniaTheory]
    [InlineData(false, false, "Width")]
    [InlineData(true, false, "")]
    [InlineData(true, true, "Width")]
    public void AValueStoredInACategoryState_MatchesTheLocks(bool storesWidth, bool storesSource, string locked)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave one = grid.Project.AddInstance(card, "One", "Container");
        grid.Project.AddInstance(card, "Two", "Container");
        StateSave hovered = grid.Project.AddState(card, grid.Project.AddCategory(card, "Look"), "Hovered");
        SetLines(card.GetDefaultStateOrThrow(), "One", "Width = Two.Width");
        if (storesWidth)
        {
            hovered.SetValue("One.Width", 70f, "float");
        }
        if (storesSource)
        {
            hovered.SetValue("Two.Width", 50f, "float");
        }
        grid.Select(card);
        grid.Select(hovered);
        grid.Select(one);

        ShouldMatch(grid, new VariableLocks(card, one, hovered), locked);
    }

    // Red, Green and Blue share the Color row, which one line on Red makes read-only.
    [AvaloniaFact]
    public void ALineOnRed_LocksTheWholeColorRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave one = grid.Project.AddInstance(card, "One", "Text");
        SetLines(card.GetDefaultStateOrThrow(), "One", "Red = Blue");
        grid.Select(card);
        grid.Select(one);
        VariableLocks locks = new VariableLocks(card, one, card.GetDefaultStateOrThrow());

        grid.Member("Color").IsReadOnly.ShouldBeTrue();
        grid.RowMenu("Color").ShouldNotContain("Make Default");
        locks.IsLocked("Green").ShouldBeTrue();
        locks.IsLocked("Alpha").ShouldBe(grid.Member("Alpha").IsReadOnly);
        locks.IsLocked("Alpha").ShouldBeFalse();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void MakeDefault_IsOffered_OnlyWhenTheInstanceIsUnlocked(bool isLocked)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave one = grid.Project.AddInstance(card, "One", "Container");
        StateSave state = card.GetDefaultStateOrThrow();
        state.SetValue("One.X", 12f, "float");
        one.Locked = isLocked;
        grid.Select(card);
        grid.Select(one);

        grid.RowMenu("X").Any(header => header.StartsWith("Make Default")).ShouldBe(!isLocked);
        grid.Member("X").IsDefault = true;

        state.GetValue("One.X").ShouldBe(isLocked ? 12f : null);
    }

    // The exposed row belongs to Card, so the inner instance's lock does not reach it.
    [AvaloniaFact]
    public void TheExposedRowOfALockedInstance_StaysEditable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave one = grid.Project.AddInstance(card, "One", "Container");
        StateSave state = card.GetDefaultStateOrThrow();
        state.SetValue("One.Height", 20f, "float");
        state.GetVariableSave("One.Height")!.ExposedAsName = "OneHeight";
        one.Locked = true;
        grid.Select(card);

        grid.Member("OneHeight").IsReadOnly.ShouldBeFalse();
        new VariableLocks(card, null, state).IsLocked("OneHeight").ShouldBeFalse();
    }

    private static void ShouldMatch(VariableGridHarness grid, VariableLocks locks, string expected)
    {
        foreach (string name in new[] { "X", "Y", "Width", "Height" }.Concat(expected.Split(',', StringSplitOptions.RemoveEmptyEntries)).Distinct())
        {
            bool isLocked = expected.Split(',').Contains(name);
            grid.Member(name).IsReadOnly.ShouldBe(isLocked, name + " in the grid");
            locks.IsLocked(name).ShouldBe(isLocked, name + " in the locks");
        }
    }

    private static void SetLines(StateSave state, string instanceName, params string[] lines) =>
        state.VariableLists.Add(new VariableListSave<string> { Name = instanceName + ".VariableReferences", Type = "string", Value = lines.ToList() });
}
