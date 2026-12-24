using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A corner radius, border scale or source cut row shows one shared value and four overrides. An edit of one of its
/// fields writes that value to every selected object, and each object keeps its own other four.
/// </summary>
public class OneFieldOfMixedRowScenarioTests
{
    private static readonly Dictionary<string, string[]> Channels = new()
    {
        ["CornerRadius"] = new[] { "CornerRadius", "CustomRadiusTopLeft", "CustomRadiusTopRight", "CustomRadiusBottomLeft", "CustomRadiusBottomRight" },
        ["BorderScale"] = new[] { "BorderScale", "CustomBorderScaleLeft", "CustomBorderScaleTop", "CustomBorderScaleRight", "CustomBorderScaleBottom" },
        ["CustomFrameTextureCoordinateWidth"] = new[]
        {
            "CustomFrameTextureCoordinateWidth", "CustomFrameTextureCoordinateLeft", "CustomFrameTextureCoordinateTop",
            "CustomFrameTextureCoordinateRight", "CustomFrameTextureCoordinateBottom",
        },
    };

    public static TheoryData<string, int, string> Edits()
    {
        TheoryData<string, int, string> edits = new();
        foreach (string row in Channels.Keys)
        {
            foreach (string gesture in new[] { "Enter", "Leave" })
            {
                // 0 is the shared field of the linked row, the others are the fields of the unlinked one.
                for (int channel = 0; channel < 5; channel++)
                {
                    edits.Add(row, channel, gesture);
                }
            }
        }
        return edits;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Edits))]
    public void TypedField_IsTheOnlyValueWritten_AndOneUndoRestoresIt(string row, int channel, string gesture)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave card, LinkedOverridesDisplay display) = SelectDifferent(grid, row);
        SortedDictionary<string, string> before = Stored(card);
        int historyCount = grid.UndoManager.History.Actions.Count;
        TextBox field = display.UniformTextBox;
        if (channel > 0)
        {
            display.ToggleLinked();
            grid.Settle();
            field = display.CornerTextBoxes[channel - 1];
        }
        Stored(card).ShouldBe(before);

        grid.Input.TypeInto(field, "4");
        if (gesture == "Enter")
        {
            grid.Input.Press(Key.Enter, PhysicalKey.Enter);
        }
        grid.Input.Press(Key.Tab, PhysicalKey.Tab);
        grid.Settle();

        SortedDictionary<string, string> expected = new(before)
        {
            ["First." + Channels[row][channel]] = "4",
            ["Second." + Channels[row][channel]] = "4",
        };
        Stored(card).ShouldBe(expected);
        grid.UndoManager.History.Actions.Count.ShouldBe(historyCount + 1);
        grid.Undo();
        Stored(grid.SelectedState.SelectedElement!).ShouldBe(before);
    }

    /// <summary>Dragging a corner's label writes that corner only, at each step and on release.</summary>
    [AvaloniaFact]
    public void DraggedLabel_WritesOnlyItsOwnField()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave card, LinkedOverridesDisplay display) = SelectDifferent(grid, "CornerRadius");
        SortedDictionary<string, string> before = Stored(card);
        int historyCount = grid.UndoManager.History.Actions.Count;
        display.ToggleLinked();
        grid.Settle();

        Point start = grid.Input.CenterOf(display.FieldLabels[0]);
        grid.Input.Drag(start, start + new Point(30, 0));
        grid.Settle();

        SortedDictionary<string, string> after = Stored(card);
        after.Remove("First.CustomRadiusTopLeft", out string? firstCorner).ShouldBeTrue();
        after.Remove("Second.CustomRadiusTopLeft", out string? secondCorner).ShouldBeTrue();
        secondCorner.ShouldBe(firstCorner);
        after.ShouldBe(before);
        grid.UndoManager.History.Actions.Count.ShouldBe(historyCount + 1);
    }

    /// <summary>Opened fields stay open after an edit and show it. Tab and a click go on to another visible field.</summary>
    [AvaloniaTheory]
    [InlineData("CornerRadius", "Enter")]
    [InlineData("CornerRadius", "Tab")]
    [InlineData("CornerRadius", "Click")]
    [InlineData("CornerRadius", "Drag")]
    [InlineData("BorderScale", "Enter")]
    [InlineData("BorderScale", "Tab")]
    [InlineData("BorderScale", "Click")]
    [InlineData("BorderScale", "Drag")]
    [InlineData("CustomFrameTextureCoordinateWidth", "Enter")]
    [InlineData("CustomFrameTextureCoordinateWidth", "Tab")]
    [InlineData("CustomFrameTextureCoordinateWidth", "Click")]
    [InlineData("CustomFrameTextureCoordinateWidth", "Drag")]
    public void OpenedFields_StayOpenAfterAnEdit_AndShowIt(string row, string gesture)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave card, LinkedOverridesDisplay display) = SelectDifferent(grid, row);
        grid.Input.Click(display.LinkButton);
        grid.Settle();
        TextBox edited = display.CornerTextBoxes[0];

        if (gesture == "Drag")
        {
            Point start = grid.Input.CenterOf(display.FieldLabels[0]);
            grid.Input.Drag(start, start + new Point(30, 0));
        }
        else
        {
            grid.Input.TypeInto(edited, "4");
            if (gesture == "Enter")
            {
                grid.Input.Press(Key.Enter, PhysicalKey.Enter);
            }
            else if (gesture == "Tab")
            {
                grid.Input.Press(Key.Tab, PhysicalKey.Tab);
            }
            else
            {
                grid.Input.Click(display.CornerTextBoxes[2]);
            }
        }
        grid.Settle();

        LinkedOverridesDisplay shown = grid.Editor<LinkedOverridesDisplay>(row);
        shown.IsLinked.ShouldBeFalse();
        string stored = Stored(card)["First." + Channels[row][1]];
        shown.CornerTextBoxes.Select(field => field.Text ?? "").ShouldBe(new[] { stored, "", "", "" });
        TextBox? focused = gesture switch
        {
            "Enter" => shown.CornerTextBoxes[0],
            "Tab" => shown.CornerTextBoxes[1],
            "Click" => shown.CornerTextBoxes[2],
            _ => null,
        };
        if (focused != null)
        {
            focused.IsFocused.ShouldBeTrue();
            focused.IsEffectivelyVisible.ShouldBeTrue();
        }

        // The chain closes them.
        grid.Input.Click(shown.LinkButton);
        grid.Settle();
        grid.Editor<LinkedOverridesDisplay>(row).IsLinked.ShouldBeTrue();
    }

    /// <summary>Another selection starts closed.</summary>
    [AvaloniaFact]
    public void OpenedFields_CloseWhenTheSelectionChanges()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave card, LinkedOverridesDisplay display) = SelectDifferent(grid, "CornerRadius");
        InstanceSave third = grid.Project.AddInstance(card, "Third", "Rectangle");
        card.DefaultState!.SetValue("Third.CornerRadius", 30f, "float");
        display.ToggleLinked();
        grid.Settle();

        grid.Select(card.Instances[0], third);

        grid.Editor<LinkedOverridesDisplay>("CornerRadius").IsLinked.ShouldBeTrue();
    }

    public static TheoryData<string, int, string, string> TextsThatAreNoNumber()
    {
        TheoryData<string, int, string, string> texts = new();
        foreach (string row in Channels.Keys)
        {
            foreach (string text in new[] { " ", "zz", "" })
            {
                foreach (string gesture in new[] { "Enter", "Leave" })
                {
                    // The shared field, the first field, and the one the second object has its own value for.
                    texts.Add(row, 0, text, gesture);
                    texts.Add(row, 1, text, gesture);
                    texts.Add(row, 2, text, gesture);
                }
            }
        }
        return texts;
    }

    // The empty text is a number typed and deleted again.
    [AvaloniaTheory]
    [MemberData(nameof(TextsThatAreNoNumber))]
    public void TextThatIsNoNumber_InABlankField_WritesNothing(string row, int channel, string text, string gesture)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave card, LinkedOverridesDisplay display) = SelectDifferent(grid, row);
        SortedDictionary<string, string> before = Stored(card);
        TextBox field = display.UniformTextBox;
        if (channel > 0)
        {
            display.ToggleLinked();
            grid.Settle();
            field = display.CornerTextBoxes[channel - 1];
        }

        if (text.Length == 0)
        {
            grid.Input.TypeInto(field, "4");
        }
        grid.Input.TypeInto(field, text);
        if (gesture == "Enter")
        {
            grid.Input.Press(Key.Enter, PhysicalKey.Enter);
        }
        grid.Input.Press(Key.Tab, PhysicalKey.Tab);
        grid.Settle();

        Stored(card).ShouldBe(before);
        (field.Text ?? "").ShouldBe("");
    }

    /// <summary>Linking again drops the overrides and leaves each object its own shared value.</summary>
    [AvaloniaTheory]
    [InlineData("CornerRadius")]
    [InlineData("BorderScale")]
    [InlineData("CustomFrameTextureCoordinateWidth")]
    public void LinkingAgain_KeepsEachSharedValue(string row)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave card, LinkedOverridesDisplay display) = SelectDifferent(grid, row);
        display.ToggleLinked();
        grid.Settle();

        display.ToggleLinked();
        grid.Settle();

        card.DefaultState!.GetValue("First." + row).ShouldBe(9f);
        card.DefaultState.GetValue("Second." + row).ShouldBe(20f);
        card.DefaultState.GetValue("Second." + Channels[row][2]).ShouldBeNull();
    }

    // The second object also has an override, so a write of the whole row shows there too.
    private static (ComponentSave Card, LinkedOverridesDisplay Display) SelectDifferent(VariableGridHarness grid, string row)
    {
        ComponentSave card = grid.Project.AddComponent("Card");
        string type = row == "CornerRadius" ? "Rectangle" : "NineSlice";
        InstanceSave first = grid.Project.AddInstance(card, "First", type);
        InstanceSave second = grid.Project.AddInstance(card, "Second", type);
        StateSave state = card.DefaultState!;
        state.SetValue("First." + row, 9f, "float");
        state.SetValue("Second." + row, 20f, "float");
        state.SetValue("Second." + Channels[row][2], 7f, "float?");
        grid.Select(card);
        grid.Select(first, second);
        return (card, grid.Editor<LinkedOverridesDisplay>(row));
    }

    private static SortedDictionary<string, string> Stored(ElementSave element) => new(element.DefaultState!.Variables
        .Where(item => item.Value != null).ToDictionary(item => item.Name, item => item.Value!.ToString()!));
}
