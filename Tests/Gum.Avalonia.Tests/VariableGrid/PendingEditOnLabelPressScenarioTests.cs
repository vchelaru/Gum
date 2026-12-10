using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using AvaloniaDataUi.Controls;
using Gum.Commands;
using Gum.DataTypes;
using RenderingLibrary.Graphics;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A field holding typed, unapplied text keeps that text when the user then presses a scrubbable
/// label: the press moves focus out of the field, which applies the edit once, before any scrub.
/// </summary>
public class PendingEditOnLabelPressScenarioTests
{
    private const string Typed = "Typed but not applied";

    [AvaloniaTheory]
    [InlineData("Width")]
    [InlineData("Height")]
    [InlineData("X")]
    [InlineData("Y")]
    public void TypedText_ThenPressingANumericLabel_AppliesTheText_Once(string labelRow)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave text = SelectNewText(grid);
        int actionsBefore = TypeIntoTextWithoutApplying(grid);

        Control labelHost = grid.Editor<TextBoxDisplay>(labelRow).LabelHost;
        Point label = grid.Input.CenterOf(labelHost);
        grid.Input.PressLeftAt(label);
        grid.Input.Window.MouseUp(label, MouseButton.Left, RawInputModifiers.None);
        grid.Settle();

        AssertAppliedOnce(grid, text, actionsBefore);
        // Taking focus by pointer draws no focus rectangle, and Tab still skips the label.
        labelHost.IsFocused.ShouldBeTrue();
        labelHost.Classes.Contains(":focus-visible").ShouldBeFalse();
        labelHost.IsTabStop.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void TypedText_ThenScrubbingTheWidthLabel_KeepsTheText_AndScrubsWidth()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave text = SelectNewText(grid);
        int actionsBefore = TypeIntoTextWithoutApplying(grid);

        Point label = grid.Input.CenterOf(grid.Editor<TextBoxDisplay>("Width").LabelHost);
        grid.Input.PressLeftAt(label);
        grid.Input.MoveWithLeftHeld(label + new Point(10, 0));
        grid.Input.Window.MouseUp(label + new Point(10, 0), MouseButton.Left, RawInputModifiers.None);
        grid.Settle();

        ElementSave element = grid.SelectedState.SelectedElement!;
        VariableGridHarness.StoredValue(element, "Item.Text").ShouldBe(Typed);
        VariableGridHarness.StoredValue(element, "Item.Width").ShouldNotBeNull();
        grid.FieldText("Text").ShouldBe(Typed);
        grid.UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(actionsBefore + 2, "the text, then the scrub");
    }

    [AvaloniaFact]
    public void TypedText_ThenPressingAnAlignmentToggle_AppliesTheText_Once()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave text = SelectNewText(grid);
        int actionsBefore = TypeIntoTextWithoutApplying(grid);

        grid.PressToggle("HorizontalAlignment", HorizontalAlignment.Right);

        ElementSave element = grid.SelectedState.SelectedElement!;
        VariableGridHarness.StoredValue(element, "Item.Text").ShouldBe(Typed);
        grid.UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(actionsBefore + 2, "the text, then the alignment");
    }

    // A canvas move refreshes the grid's values (MoveInputHandler -> RefreshVariableValues) while the
    // text box keeps focus; the refresh must not throw the typed text away.
    [AvaloniaFact]
    public void TypedText_ThenAValueRefreshWhileFocused_KeepsTheText_AndLeavingAppliesIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave text = SelectNewText(grid);
        int actionsBefore = TypeIntoTextWithoutApplying(grid);

        grid.SelectedState.SelectedElement!.DefaultState.SetValue("Item.X", 33f, "float");
        TestAppBuilder.Services.GetRequiredService<IGuiCommands>().RefreshVariableValues();
        grid.Settle();

        grid.FieldText("Text").ShouldBe(Typed);
        grid.FieldText("X").ShouldBe("33");

        grid.Input.Press(Key.Tab, PhysicalKey.Tab);
        grid.Settle();

        AssertAppliedOnce(grid, text, actionsBefore);
    }

    [AvaloniaFact]
    public void TypedText_ThenEscape_StillReverts()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave text = SelectNewText(grid);
        int actionsBefore = TypeIntoTextWithoutApplying(grid);

        grid.Input.Press(Key.Escape, PhysicalKey.Escape);
        Point label = grid.Input.CenterOf(grid.Editor<TextBoxDisplay>("Width").LabelHost);
        grid.Input.PressLeftAt(label);
        grid.Input.Window.MouseUp(label, MouseButton.Left, RawInputModifiers.None);
        grid.Settle();

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Item.Text").ShouldBeNull();
        grid.FieldText("Text").ShouldNotBe(Typed);
        grid.UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(actionsBefore);
    }

    private static InstanceSave SelectNewText(VariableGridHarness grid)
    {
        ComponentSave component = grid.Project.AddComponent("Panel");
        InstanceSave text = grid.Project.AddInstance(component, "Item", "Text");
        grid.Select(component);
        grid.Select(text);
        return text;
    }

    private static int TypeIntoTextWithoutApplying(VariableGridHarness grid)
    {
        int actionsBefore = grid.UndoManager.CurrentElementHistory.ShouldNotBeNull().Actions.Count;
        TextBox field = grid.TextField("Text");
        grid.Input.Click(field);
        field.Focus();
        field.SelectAll();
        grid.Input.Window.KeyTextInput(Typed);
        grid.Settle();
        field.IsFocused.ShouldBeTrue();
        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Item.Text").ShouldBeNull("typing alone applies nothing");
        return actionsBefore;
    }

    private static void AssertAppliedOnce(VariableGridHarness grid, InstanceSave text, int actionsBefore)
    {
        ElementSave element = grid.SelectedState.SelectedElement!;
        VariableGridHarness.StoredValue(element, "Item.Text").ShouldBe(Typed);
        grid.FieldText("Text").ShouldBe(Typed);
        grid.UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(actionsBefore + 1);
    }
}
