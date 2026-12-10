using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A color picker open on a row stays open while other values change: an edit that rebuilds the grid
/// (a variable that adds or hides rows, an element with references, undo) keeps every row that still
/// exists instead of recreating it.
/// </summary>
public class ColorPickerStaysOpenScenarioTests
{
    private static InstanceSave AddRectangle(VariableGridHarness grid, bool withReference)
    {
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave rectangle = grid.Project.AddInstance(button, "Background", "Rectangle");
        grid.Select(rectangle);
        if (withReference)
        {
            grid.TypeLinesAndApply("VariableReferences", "Height = Width");
        }
        return rectangle;
    }

    private static (ColorDisplay Display, Flyout Flyout) OpenPicker(VariableGridHarness grid, string rowName)
    {
        ColorDisplay display = grid.Editor<ColorDisplay>(rowName);
        Button swatch = display.GetVisualDescendants().OfType<Button>().First(button => button.Flyout != null);
        Flyout flyout = (Flyout)swatch.Flyout!;
        flyout.ShowAt(swatch);
        grid.Input.RenderFrame();
        flyout.IsOpen.ShouldBeTrue();
        return (display, flyout);
    }

    // Typed from the keyboard: a click outside the picker would close it by itself (light dismiss).
    private static void TypeAndEnterWithoutClick(VariableGridHarness grid, string rowName, string text)
    {
        TextBox field = grid.TextField(rowName);
        field.Focus();
        field.SelectAll();
        grid.Input.TypeText(text);
        grid.Input.Press(Key.Enter, PhysicalKey.Enter);
        grid.Settle();
    }

    private static void ShouldStillBeOpen(VariableGridHarness grid, ColorDisplay display, Flyout flyout, string rowName)
    {
        grid.Editor<ColorDisplay>(rowName).ShouldBeSameAs(display, "the row should keep its editor");
        flyout.IsOpen.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void EditingAValue_OnAnInstanceWithReferences_KeepsThePickerOpen()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddRectangle(grid, withReference: true);
        (ColorDisplay display, Flyout flyout) = OpenPicker(grid, "StrokeColor");

        TypeAndEnterWithoutClick(grid, "X", "7");

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Background.X").ShouldBe(7f);
        ShouldStillBeOpen(grid, display, flyout, "StrokeColor");
    }

    [AvaloniaFact]
    public void EditingAValue_OnAnInstanceWithReferences_KeepsTheReferenceRowDrivenAndNoted()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddRectangle(grid, withReference: true);
        string note = grid.Member("Height").DetailText!;
        (ColorDisplay display, Flyout flyout) = OpenPicker(grid, "StrokeColor");

        TypeAndEnterWithoutClick(grid, "X", "7");

        grid.Member("Height").IsReadOnly.ShouldBeTrue();
        grid.Member("Height").DetailText.ShouldBe(note);
        note.ShouldContain("Width");
        ShouldStillBeOpen(grid, display, flyout, "StrokeColor");
    }

    [AvaloniaFact]
    public void PickingAColor_OnAnInstanceWithReferences_KeepsThePickerOpen()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddRectangle(grid, withReference: true);
        (ColorDisplay display, Flyout flyout) = OpenPicker(grid, "StrokeColor");

        display.HexTextBox.Text = "336699";
        display.CommitHexText();
        grid.Settle();

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Background.StrokeRed").ShouldBe(0x33);
        ShouldStillBeOpen(grid, display, flyout, "StrokeColor");
    }

    [AvaloniaFact]
    public void EditingStrokeWidth_KeepsThePickerOpen()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddRectangle(grid, withReference: false);
        (ColorDisplay display, Flyout flyout) = OpenPicker(grid, "StrokeColor");

        TypeAndEnterWithoutClick(grid, "StrokeWidth", "3");

        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Background.StrokeWidth").ShouldBe(3f);
        ShouldStillBeOpen(grid, display, flyout, "StrokeColor");
    }

    [AvaloniaFact]
    public void EditingX_WithoutReferences_KeepsThePickerOpen()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddRectangle(grid, withReference: false);
        (ColorDisplay display, Flyout flyout) = OpenPicker(grid, "StrokeColor");

        TypeAndEnterWithoutClick(grid, "X", "7");

        ShouldStillBeOpen(grid, display, flyout, "StrokeColor");
    }

    [AvaloniaFact]
    public void TogglingIsFilled_ChangesTheRows_AndKeepsThePickerOpen()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddRectangle(grid, withReference: false);
        grid.ShownMemberNames().ShouldNotContain("FillColor");
        (ColorDisplay display, Flyout flyout) = OpenPicker(grid, "StrokeColor");

        grid.Member("IsFilled").Value = true;
        grid.Settle();

        grid.ShownMemberNames().ShouldContain("FillColor");
        ShouldStillBeOpen(grid, display, flyout, "StrokeColor");

        grid.Member("IsFilled").Value = false;
        grid.Settle();

        grid.ShownMemberNames().ShouldNotContain("FillColor");
        ShouldStillBeOpen(grid, display, flyout, "StrokeColor");
    }

    [AvaloniaFact]
    public void Undo_KeepsThePickerOpen_AndShowsTheRestoredValue()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddRectangle(grid, withReference: false);
        (ColorDisplay display, Flyout flyout) = OpenPicker(grid, "StrokeColor");
        TypeAndEnterWithoutClick(grid, "X", "7");

        grid.Undo();

        grid.FieldText("X").ShouldBe("0");
        ShouldStillBeOpen(grid, display, flyout, "StrokeColor");
    }
}
