using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A field is blank when the selected objects have different values. Enter in it, or leaving it, without typing writes
/// nothing, in every kind of field.
/// </summary>
public class BlankMixedFieldScenarioTests
{
    [AvaloniaTheory]
    [InlineData("Number", "Enter")]
    [InlineData("Number", "Leave")]
    [InlineData("Width", "Enter")]
    [InlineData("Width", "Leave")]
    [InlineData("Angle", "Enter")]
    [InlineData("Angle", "Leave")]
    [InlineData("Slider", "Enter")]
    [InlineData("Slider", "Leave")]
    [InlineData("CornerRadius", "Enter")]
    [InlineData("CornerRadius", "Leave")]
    [InlineData("Corner", "Enter")]
    [InlineData("Corner", "Leave")]
    [InlineData("BorderScale", "Enter")]
    [InlineData("BorderScale", "Leave")]
    [InlineData("SourceCut", "Enter")]
    [InlineData("SourceCut", "Leave")]
    [InlineData("ColorHex", "Enter")]
    [InlineData("ColorHex", "Leave")]
    [InlineData("Text", "Apply")]
    [InlineData("Text", "Leave")]
    [InlineData("StringId", "Enter")]
    [InlineData("StringId", "Leave")]
    [InlineData("Parent", "Enter")]
    [InlineData("Parent", "Leave")]
    [InlineData("File", "Enter")]
    [InlineData("File", "Leave")]
    public void UntouchedBlankField_WritesNothing(string kind, string gesture)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        LocalizationService localization = TestAppBuilder.Services.GetRequiredService<LocalizationService>();
        if (kind == "StringId")
        {
            // Makes the Text row an editable drop-down of string IDs.
            localization.AddDatabase(new Dictionary<string, string[]> { ["T_Play"] = new[] { "T_Play", "Play" } },
                new List<string> { "String ID", "English" });
        }
        try
        {
            TextBox field = SelectAndGetField(grid, card, kind, "9", "20");
            (field.Text ?? "").ShouldBe("");
            string before = Stored(card);
            int historyCount = grid.UndoManager.History.Actions.Count;
            field.Focus();
            grid.Settle();
            field.IsFocused.ShouldBeTrue();

            Press(grid, gesture);

            Stored(card).ShouldBe(before);
            grid.UndoManager.History.Actions.Count.ShouldBe(historyCount);
            (field.Text ?? "").ShouldBe("");
        }
        finally
        {
            localization.Clear();
        }
    }

    /// <summary>Emptying a field that shows a value is an edit. Corner radius and border scale refuse an empty value and keep theirs.</summary>
    [AvaloniaTheory]
    [InlineData("Number", "First.X", 0f)]
    [InlineData("Angle", "First.Rotation", 0f)]
    [InlineData("Slider", "First.StrokeAlpha", 0)]
    [InlineData("CornerRadius", "First.CornerRadius", 9f)]
    [InlineData("BorderScale", "First.BorderScale", 9f)]
    [InlineData("SourceCut", "First.CustomFrameTextureCoordinateWidth", null)]
    public void EmptyingAFieldThatShowsAValue_IsAnEdit(string kind, string variable, object? expected)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        TextBox field = SelectAndGetField(grid, card, kind, "9", "9");
        field.Text.ShouldBe("9");
        field.Focus();
        field.SelectAll();

        grid.Input.Press(Key.Back, PhysicalKey.Backspace);
        grid.Input.Press(Key.Enter, PhysicalKey.Enter);
        grid.Settle();

        card.DefaultState!.GetValue(variable).ShouldBe(expected);
        card.DefaultState.GetValue(variable.Replace("First", "Second")).ShouldBe(expected);
    }

    private static void Press(VariableGridHarness grid, string gesture)
    {
        switch (gesture)
        {
            case "Enter":
                grid.Input.Press(Key.Enter, PhysicalKey.Enter);
                break;
            case "Apply":
                grid.Input.Press(Key.Enter, PhysicalKey.Enter, RawInputModifiers.Control);
                break;
            default:
                grid.Input.Press(Key.Tab, PhysicalKey.Tab);
                break;
        }
        grid.Settle();
        grid.ThrowIfPluginFailed();
    }

    private static TextBox SelectAndGetField(VariableGridHarness grid, ComponentSave card, string kind, string first, string second)
    {
        (string type, string row, string valueType) = kind switch
        {
            "Number" => ("Rectangle", "X", "float"),
            "Width" => ("Rectangle", "Width", "float"),
            "Angle" => ("Rectangle", "Rotation", "float"),
            "Slider" => ("Rectangle", "StrokeAlpha", "int"),
            "CornerRadius" or "Corner" => ("Rectangle", "CornerRadius", "float"),
            "BorderScale" => ("NineSlice", "BorderScale", "float"),
            "SourceCut" => ("NineSlice", "CustomFrameTextureCoordinateWidth", "float"),
            "ColorHex" => ("Rectangle", "StrokeColor", "int"),
            "Text" or "StringId" => ("Text", "Text", "string"),
            "Parent" => ("Rectangle", "Parent", "string"),
            "File" => ("Sprite", "SourceFile", "string"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No such field."),
        };
        if (kind == "Parent")
        {
            grid.Project.AddInstance(card, first, "Container");
            grid.Project.AddInstance(card, second, "Container");
        }
        InstanceSave one = grid.Project.AddInstance(card, "First", type);
        InstanceSave two = grid.Project.AddInstance(card, "Second", type);
        string variable = kind == "ColorHex" ? "StrokeRed" : row;
        foreach ((string owner, string text) in new[] { ("First", first), ("Second", second) })
        {
            object value = valueType switch { "float" => float.Parse(text), "int" => int.Parse(text), _ => text };
            card.DefaultState!.SetValue($"{owner}.{variable}", value, valueType);
        }
        grid.Select(card);
        grid.Select(one, two);
        if (grid.Row(row).Displayer is LinkedOverridesDisplay linked)
        {
            if (kind == "Corner")
            {
                linked.ToggleLinked();
                grid.Settle();
                return linked.CornerTextBoxes[0];
            }
            return linked.UniformTextBox;
        }
        return grid.TextField(row);
    }

    private static string Stored(ComponentSave card) =>
        string.Join(", ", card.DefaultState!.Variables.Select(item => $"{item.Name}={item.Value ?? "null"}").Order());
}
