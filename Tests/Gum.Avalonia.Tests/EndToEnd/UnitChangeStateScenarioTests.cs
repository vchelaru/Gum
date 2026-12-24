using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// With the project's convert-on-unit-change setting on, changing a unit keeps the object where it is, also when
/// the edited state inherits the value, and writes the converted value to the edited state only (#9545).
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class UnitChangeStateScenarioTests
{
    private static readonly string[] Values = { "X", "Y", "Width", "Height" };

    [Theory]
    [InlineData("Default state", "Big", "Front")]
    [InlineData("Default state", "Big", "Front,Back")]
    [InlineData("component", "Big", "Front")]
    [InlineData("component", "Big", "Front,Back")]
    [InlineData("component", "Default", "Front")]
    public void ChangingUnits_KeepsTheObjectInPlace_WhenTheStateInheritsTheValue(string inheritsFrom, string editedState, string selected)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            canvas.Project.Project.ConvertVariablesOnUnitTypeChange = true;
            (ComponentSave card, InstanceSave[] instances) = Build(canvas, inheritsFrom, selected);
            Select(canvas, card, instances, editedState);
            float[] placeBefore = Places(canvas, instances);
            string[] defaultBefore = Describe(card.GetDefaultStateOrThrow());

            foreach ((string variable, object unit) in UnitChanges)
            {
                ProjectFileSnapshot filesBefore = canvas.Tree.SnapshotFiles();
                int stepsBefore = canvas.Tree.UndoManager.History.Actions.Count;

                canvas.Tree.Grid.PressToggle(variable, unit);
                canvas.Frame();

                Places(canvas, instances).ShouldBe(placeBefore, tolerance: 0.01, $"after changing {variable}");
                canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
                ProjectFileSnapshot filesAfter = canvas.Tree.SnapshotFiles();
                canvas.Tree.Undo();
                canvas.Tree.SnapshotFiles().ShouldMatch(filesBefore, $"undoing {variable} restores the files");
                canvas.Tree.Redo();
                canvas.Tree.SnapshotFiles().ShouldMatch(filesAfter, $"redoing {variable} writes what the edit wrote");
            }

            foreach (InstanceSave instance in instances)
            {
                Values.Select(value => Stored(card, editedState, $"{instance.Name}.{value}")).ShouldBe(
                    new object?[] { 30f - 400f, 20f - 200f, 100f * 100f / 400f, 50f - 200f });
            }
            if (editedState != "Default")
            {
                Describe(card.GetDefaultStateOrThrow()).ShouldBe(defaultBefore);
                Describe(canvas.SavedElement(card).GetDefaultStateOrThrow()).ShouldBe(defaultBefore);
                // The other state of the category still shows what Default shows.
                Values.Select(value => Stored(card, "Small", $"{instances[0].Name}.{value}")).ShouldBe(new object?[] { 30f, 20f, 100f, 50f });
            }
            canvas.AssertOracles();
        });
    }

    [Fact]
    public void ChangingUnits_ConvertsNothing_WhenTheSettingIsOff()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            (ComponentSave card, InstanceSave[] instances) = Build(canvas, "Default state", "Front");
            Select(canvas, card, instances, "Big");

            foreach ((string variable, object unit) in UnitChanges)
            {
                canvas.Tree.Grid.PressToggle(variable, unit);
            }

            Values.Select(value => Stored(card, "Big", "Front." + value)).ShouldAllBe(value => value == null);
        });
    }

    [Theory]
    [InlineData("Default", 0f, DimensionUnitType.RelativeToParent, DimensionUnitType.RelativeToChildren, 40f, 30f)]
    [InlineData("Big", 0f, DimensionUnitType.RelativeToParent, DimensionUnitType.RelativeToChildren, 40f, 30f)]
    [InlineData("Default", 0f, DimensionUnitType.RelativeToChildren, DimensionUnitType.RelativeToParent, 300f, 190f)]
    [InlineData("Default", 1f, DimensionUnitType.Ratio, DimensionUnitType.RelativeToParent, 301f, 191f)]
    [InlineData("Default", 50f, DimensionUnitType.PercentageOfOtherDimension, DimensionUnitType.Absolute, 50f, 50f)]
    [InlineData("Default", 50f, DimensionUnitType.MaintainFileAspectRatio, DimensionUnitType.Absolute, 50f, 50f)]
    public void ChangingUnits_LeavesAnInheritedSize_WhenItHasNoFixedPixelSize(string editedState, float size,
        DimensionUnitType oldUnit, DimensionUnitType newUnit, float expectedWidth, float expectedHeight)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            foreach (bool isWidth in new[] { true, false })
            {
                using CanvasHarness canvas = new CanvasHarness();
                (ComponentSave card, InstanceSave front) = BuildSized(canvas, isWidth, size, oldUnit, storedOnInstance: false);
                Select(canvas, card, new[] { front }, editedState);
                string variable = isWidth ? "Width" : "Height";

                canvas.Tree.Grid.Member(variable + "Units").Value = newUnit;
                canvas.Tree.Grid.Settle();
                canvas.Frame();

                Stored(card, editedState, "Front." + variable + "Units").ShouldBe(newUnit);
                Stored(card, editedState, "Front." + variable).ShouldBeNull();
                GraphicalUiElement visual = canvas.Wireframe.GetRepresentation(front)!;
                (isWidth ? visual.AbsoluteWidth : visual.AbsoluteHeight).ShouldBe(isWidth ? expectedWidth : expectedHeight, 0.01f);
            }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ChangingUnitsFromTheFileAspectRatio_KeepsTheStoredNumber_AndIsRecorded(bool isWidth)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            (ComponentSave card, InstanceSave front) = BuildSized(canvas, isWidth, 50f, DimensionUnitType.MaintainFileAspectRatio, storedOnInstance: true);
            Select(canvas, card, new[] { front }, "Default");
            string variable = isWidth ? "Width" : "Height";
            int stepsBefore = canvas.Tree.UndoManager.History.Actions.Count;

            canvas.Tree.Grid.Member(variable + "Units").Value = DimensionUnitType.Absolute;
            canvas.Tree.Grid.Settle();

            Stored(card, "Default", "Front." + variable).ShouldBe(50f);
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
            ((DimensionUnitType)(int)canvas.SavedValue(card, "Front." + variable + "Units")!).ShouldBe(DimensionUnitType.Absolute);
        });
    }

    // Card (300 by 190) holds a Badge, which holds a 40 by 30 container.
    private static (ComponentSave Card, InstanceSave Front) BuildSized(CanvasHarness canvas, bool isWidth, float size,
        DimensionUnitType unit, bool storedOnInstance)
    {
        canvas.Project.Project.ConvertVariablesOnUnitTypeChange = true;
        ComponentSave badge = canvas.Project.AddComponent("Badge");
        canvas.AddInstance(badge, "Content", "Container", x: 0, y: 0, width: 40, height: 30);
        ComponentSave card = canvas.Project.AddComponent("Card");
        InstanceSave front = canvas.Project.AddInstance(card, "Front", "Badge");
        StateSaveCategory category = canvas.Project.AddCategory(card, "Size");
        canvas.Project.AddState(card, category, "Big");
        using (canvas.Tree.UndoManager.RequestLock(card))
        {
            StateSave cardState = card.GetDefaultStateOrThrow();
            cardState.SetValue("Width", 300f, "float");
            cardState.SetValue("Height", 190f, "float");
            StateSave owner = storedOnInstance ? cardState : badge.GetDefaultStateOrThrow();
            string variable = (storedOnInstance ? "Front." : "") + (isWidth ? "Width" : "Height");
            owner.SetValue(variable, size, "float");
            owner.SetValue(variable + "Units", unit, "DimensionUnitType");
        }
        canvas.Tree.SaveAll();
        return (card, front);
    }

    private static (string Variable, object Unit)[] UnitChanges => new (string Variable, object Unit)[]
    {
        ("XUnits", PositionUnitType.PixelsFromRight),
        ("YUnits", PositionUnitType.PixelsFromBottom),
        ("WidthUnits", DimensionUnitType.PercentageOfParent),
        ("HeightUnits", DimensionUnitType.RelativeToParent),
    };

    private static (ComponentSave Card, InstanceSave[] Instances) Build(CanvasHarness canvas, string inheritsFrom, string selected)
    {
        ComponentSave badge = canvas.Project.AddComponent("Badge");
        ComponentSave card = canvas.Project.AddComponent("Card");
        InstanceSave[] instances = selected.Split(',').Select(name => canvas.Project.AddInstance(card, name, "Badge")).ToArray();
        StateSaveCategory category = canvas.Project.AddCategory(card, "Size");
        canvas.Project.AddState(card, category, "Big");
        canvas.Project.AddState(card, category, "Small");
        using (canvas.Tree.UndoManager.RequestLock(card))
        {
            StateSave state = card.GetDefaultStateOrThrow();
            state.SetValue("Width", 400f, "float");
            state.SetValue("Height", 200f, "float");
            foreach (string prefix in inheritsFrom == "component" ? new[] { "" } : instances.Select(instance => instance.Name + "."))
            {
                StateSave owner = inheritsFrom == "component" ? badge.GetDefaultStateOrThrow() : state;
                owner.SetValue(prefix + "X", 30f, "float");
                owner.SetValue(prefix + "Y", 20f, "float");
                owner.SetValue(prefix + "Width", 100f, "float");
                owner.SetValue(prefix + "Height", 50f, "float");
            }
        }
        canvas.Tree.SaveAll();
        return (card, instances);
    }

    private static void Select(CanvasHarness canvas, ComponentSave card, InstanceSave[] instances, string state)
    {
        canvas.Tree.Click(canvas.Tree.NodeFor(card));
        canvas.Tree.Click(canvas.Tree.NodeFor(instances[0]));
        foreach (InstanceSave instance in instances.Skip(1))
        {
            canvas.Tree.Click(canvas.Tree.NodeFor(instance), RawInputModifiers.Control);
        }
        canvas.Tree.Grid.Select(card.AllStates.Single(item => item.Name == state));
        canvas.Frame();
    }

    private static float[] Places(CanvasHarness canvas, InstanceSave[] instances) =>
        instances.Select(instance => canvas.Wireframe.GetRepresentation(instance)!)
            .SelectMany(visual => new[] { visual.AbsoluteLeft, visual.AbsoluteTop, visual.AbsoluteWidth, visual.AbsoluteHeight })
            .ToArray();

    private static object? Stored(ComponentSave card, string state, string variable) =>
        VariableGridHarness.StoredValue(card, variable, card.AllStates.Single(item => item.Name == state));

    private static string[] Describe(StateSave state) =>
        state.Variables.Where(variable => variable.SetsValue).Select(variable => $"{variable.Name}={variable.Value}").Order().ToArray();
}
