using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A color row shows R, G and B of every selected object. An edit of one channel writes only that channel, and each
/// object keeps its own other two. The hex field writes the whole color.
/// </summary>
public class OneColorChannelOfMixedRowScenarioTests
{
    private static readonly (string Type, string Row, string? Switch)[] Rows =
    {
        ("Rectangle", "FillColor", "IsFilled"),
        ("Rectangle", "StrokeColor", null),
        ("Rectangle", "Color2", "UseGradient"),
        ("Rectangle", "DropshadowColor", "HasDropshadow"),
        ("Text", "Color", null),
        ("Sprite", "Color", null),
    };

    public static TheoryData<string, string, string?> ColorRows()
    {
        TheoryData<string, string, string?> rows = new();
        foreach ((string type, string row, string? toggle) in Rows)
        {
            rows.Add(type, row, toggle);
        }
        return rows;
    }

    public static TheoryData<string, string, string?, int> Edits()
    {
        TheoryData<string, string, string?, int> edits = new();
        foreach ((string type, string row, string? toggle) in Rows)
        {
            for (int channel = 0; channel < 3; channel++)
            {
                edits.Add(type, row, toggle, channel);
            }
        }
        return edits;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Edits))]
    public void TypedChannel_IsTheOnlyValueWritten_AndOneUndoRestoresIt(string type, string row, string? toggle, int channel)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, type, row, toggle);
        SortedDictionary<string, string> before = Stored(card);
        int historyCount = grid.UndoManager.History.Actions.Count;
        CompactColorPicker picker = OpenPicker(grid, row);

        TypeChannel(grid, picker, channel, "50");
        CloseFlyout(grid, row);

        SortedDictionary<string, string> expected = new(before)
        {
            ["First." + ChannelName(row, channel)] = "50",
            ["Second." + ChannelName(row, channel)] = "50",
        };
        Stored(card).ShouldBe(expected);
        grid.UndoManager.History.Actions.Count.ShouldBe(historyCount + 1);
        grid.Undo();
        Stored(grid.SelectedState.SelectedElement!).ShouldBe(before);
    }

    /// <summary>A blank channel field takes 0 like any number, and the typed value stays visible.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Edits))]
    public void ChannelFields_ShowWhatTheObjectsShare_AndTakeZero(string type, string row, string? toggle, int channel)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, type, row, toggle);
        SortedDictionary<string, string> before = Stored(card);
        int historyCount = grid.UndoManager.History.Actions.Count;
        CompactColorPicker picker = OpenPicker(grid, row);
        ShownChannels(picker).ShouldBe(new[] { "", "", "" });

        foreach (string typed in new[] { "50", "0" })
        {
            TypeChannel(grid, picker, channel, typed);
            string[] expected = { "", "", "" };
            expected[channel] = typed;
            ShownChannels(picker).ShouldBe(expected);
            CloseFlyout(grid, row);

            Stored(card)["First." + ChannelName(row, channel)].ShouldBe(typed);
            Stored(card)["Second." + ChannelName(row, channel)].ShouldBe(typed);
            ShownChannels(grid.Editor<ColorDisplay>(row).ColorPicker).ShouldBe(expected);
            picker.Color.ShouldBe(Colors.Black);
            grid.Editor<ColorDisplay>(row).HexTextBox.Text.ShouldBeNullOrEmpty();
        }

        grid.UndoManager.History.Actions.Count.ShouldBe(historyCount + 2);
        grid.Undo();
        grid.Undo();
        Stored(grid.SelectedState.SelectedElement!).ShouldBe(before);
    }

    /// <summary>A 0 typed first, in a field that is blank.</summary>
    [AvaloniaFact]
    public void ZeroInABlankChannelField_WritesZero()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, "Rectangle", "StrokeColor", null);
        CompactColorPicker picker = OpenPicker(grid, "StrokeColor");

        TypeChannel(grid, picker, 1, "0");
        CloseFlyout(grid, "StrokeColor");

        StoredColor(card, "First").ShouldBe((10, 0, 10));
        StoredColor(card, "Second").ShouldBe((200, 0, 200));
    }

    [AvaloniaTheory]
    [InlineData(" ")]
    [InlineData("zz")]
    public void TextThatIsNoNumber_InABlankChannelField_WritesNothing(string text)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, "Rectangle", "StrokeColor", null);
        SortedDictionary<string, string> before = Stored(card);
        CompactColorPicker picker = OpenPicker(grid, "StrokeColor");

        TypeChannel(grid, picker, 0, text);
        grid.Input.TypeInto(picker.ChannelTextBoxes[1], text);
        grid.Input.Press(Key.Tab, PhysicalKey.Tab);
        CloseFlyout(grid, "StrokeColor");

        Stored(card).ShouldBe(before);
        ShownChannels(picker).ShouldBe(new[] { "", "", "" });
    }

    /// <summary>The picker's hex field is blank too, and black typed there is written to all as one undo.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(ColorRows))]
    public void BlackInThePickersHexField_WritesBlackToAll(string type, string row, string? toggle)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, type, row, toggle);
        SortedDictionary<string, string> before = Stored(card);
        int historyCount = grid.UndoManager.History.Actions.Count;
        CompactColorPicker picker = OpenPicker(grid, row);
        picker.HexTextBox.Text.ShouldBeNullOrEmpty();

        grid.Input.TypeInto(picker.HexTextBox, "000000");
        grid.Input.Press(Key.Enter, PhysicalKey.Enter);
        CloseFlyout(grid, row);

        for (int channel = 0; channel < 3; channel++)
        {
            Stored(card)["First." + ChannelName(row, channel)].ShouldBe("0");
            Stored(card)["Second." + ChannelName(row, channel)].ShouldBe("0");
        }
        ShownChannels(picker).ShouldBe(new[] { "0", "0", "0" });
        grid.UndoManager.History.Actions.Count.ShouldBe(historyCount + 1);
        grid.Undo();
        Stored(grid.SelectedState.SelectedElement!).ShouldBe(before);
    }

    /// <summary>Turning the hue of the black area changes no color.</summary>
    [AvaloniaFact]
    public void HueOfTheBlackArea_WritesNothing_AndBlackInTheHexFieldWritesBlack()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, "Rectangle", "StrokeColor", null);
        SortedDictionary<string, string> before = Stored(card);
        CompactColorPicker picker = OpenPicker(grid, "StrokeColor");

        Point center = grid.Input.CenterOf(picker.HueRing);
        double radius = picker.HueRing.Bounds.Width / 2 - 5;
        grid.Input.Drag(center + new Point(radius, 0), center + new Point(0, radius));
        CloseFlyout(grid, "StrokeColor");
        Stored(card).ShouldBe(before);
        ShownChannels(picker).ShouldBe(new[] { "", "", "" });

        ColorDisplay display = grid.Editor<ColorDisplay>("StrokeColor");
        display.HexTextBox.Text = "000000";
        display.CommitHexText();
        grid.Settle();
        StoredColor(card, "First").ShouldBe((0, 0, 0));
        StoredColor(card, "Second").ShouldBe((0, 0, 0));
    }

    /// <summary>The value on release is the dragged one, also when the row refreshes during the drag.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Edits))]
    public void DraggedChannel_IsTheOnlyValueWritten_AndOneUndoRestoresIt(string type, string row, string? toggle, int channel)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, type, row, toggle);
        SortedDictionary<string, string> before = Stored(card);
        int historyCount = grid.UndoManager.History.Actions.Count;
        CompactColorPicker picker = OpenPicker(grid, row);
        Point center = grid.Input.CenterOf(picker.ChannelSliders[channel]);
        string name = ChannelName(row, channel);

        grid.Input.PressLeftAt(center);
        grid.Input.MoveWithLeftHeld(center + new Point(30, 0));
        SortedDictionary<string, string> dragged = Stored(card);
        grid.Editor<ColorDisplay>(row).Refresh();
        grid.Input.LosePointerCapture();
        grid.Settle();

        SortedDictionary<string, string> after = Stored(card);
        after.ShouldBe(dragged);
        after["First." + name].ShouldNotBe("0");
        after["Second." + name].ShouldBe(after["First." + name]);
        after["First." + name] = before["First." + name];
        after["Second." + name] = before["Second." + name];
        after.ShouldBe(before);
        grid.UndoManager.History.Actions.Count.ShouldBe(historyCount + 1);
        grid.Undo();
        Stored(grid.SelectedState.SelectedElement!).ShouldBe(before);
    }

    [AvaloniaFact]
    public void TwoTypedChannels_LeaveTheThirdAlone()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, "Rectangle", "StrokeColor", null);
        CompactColorPicker picker = OpenPicker(grid, "StrokeColor");

        TypeChannel(grid, picker, 0, "50");
        TypeChannel(grid, picker, 1, "60");
        picker.IsAttachedToVisualTree().ShouldBeTrue("the picker stays open");
        CloseFlyout(grid, "StrokeColor");

        StoredColor(card, "First").ShouldBe((50, 60, 10));
        StoredColor(card, "Second").ShouldBe((50, 60, 200));
    }

    [AvaloniaFact]
    public void Hex_WritesTheWholeColor_AlsoAfterAChannel()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, "Rectangle", "StrokeColor", null);
        CompactColorPicker picker = OpenPicker(grid, "StrokeColor");

        TypeChannel(grid, picker, 0, "50");
        picker.HexTextBox.Text = "#112233";
        CloseFlyout(grid, "StrokeColor");

        StoredColor(card, "First").ShouldBe((17, 34, 51));
        StoredColor(card, "Second").ShouldBe((17, 34, 51));
    }

    /// <summary>Every edit that leaves the objects with one color shows it at once, and undo and redo follow.</summary>
    [AvaloniaTheory]
    [InlineData("the one differing field")]
    [InlineData("the one differing slider")]
    [InlineData("R, G and B fields")]
    [InlineData("R, G and B sliders")]
    [InlineData("color area")]
    [InlineData("picker hex")]
    [InlineData("paste")]
    [InlineData("row hex")]
    public async Task EditThatMakesTheColorsEqual_ShowsTheColor_AndUndoBlanksItAgain(string edit)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, "Rectangle", "StrokeColor", null, onlyRedDiffers: edit.StartsWith("the one"));
        SortedDictionary<string, string> before = Stored(card);
        int historyCount = grid.UndoManager.History.Actions.Count;
        ShouldShowNoColor(grid);
        CompactColorPicker picker = OpenPicker(grid, "StrokeColor");

        switch (edit)
        {
            case "the one differing field":
                TypeChannel(grid, picker, 0, "50");
                break;
            case "the one differing slider":
                DragSlider(grid, picker, 0);
                break;
            case "R, G and B fields":
                TypeChannel(grid, picker, 0, "50");
                TypeChannel(grid, picker, 1, "60");
                ShouldShowNoColor(grid);
                TypeChannel(grid, picker, 2, "70");
                break;
            case "R, G and B sliders":
                DragSlider(grid, picker, 0);
                DragSlider(grid, picker, 1);
                ShouldShowNoColor(grid);
                DragSlider(grid, picker, 2);
                break;
            case "color area":
                grid.Input.ClickAt(grid.Input.CenterOf(picker.Spectrum));
                break;
            case "picker hex":
                grid.Input.TypeInto(picker.HexTextBox, "112233");
                grid.Input.Press(Key.Enter, PhysicalKey.Enter);
                break;
            case "paste":
                await TopLevel.GetTopLevel(picker)!.Clipboard!.SetTextAsync("#112233");
                await picker.PasteAsync();
                break;
            case "row hex":
                ColorDisplay display = grid.Editor<ColorDisplay>("StrokeColor");
                display.HexTextBox.Text = "112233";
                display.CommitHexText();
                break;
        }
        grid.Settle();

        ShouldShowTheStoredColor(grid, card);
        // Closed for real, so a field of the picker has no focus during the undo.
        grid.Editor<ColorDisplay>("StrokeColor").GetVisualDescendants().OfType<Button>().First().Flyout!.Hide();
        grid.Settle();
        ShouldShowTheStoredColor(grid, card);
        SortedDictionary<string, string> after = Stored(card);

        // Each slider commits on its release, so three of them are three steps.
        int steps = grid.UndoManager.History.Actions.Count - historyCount;
        for (int i = 0; i < steps; i++)
        {
            grid.Undo();
        }
        Stored(grid.SelectedState.SelectedElement!).ShouldBe(before);
        ShouldShowNoColor(grid);
        for (int i = 0; i < steps; i++)
        {
            grid.Redo();
        }
        Stored(grid.SelectedState.SelectedElement!).ShouldBe(after);
        ShouldShowTheStoredColor(grid, grid.SelectedState.SelectedElement!);
    }

    /// <summary>The picker, still open, edits the color the objects have in common now.</summary>
    [AvaloniaFact]
    public void HueRing_AfterAFieldMadeTheColorsEqual_WritesTheTurnedColor()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, "Rectangle", "StrokeColor", null, onlyRedDiffers: true);
        CompactColorPicker picker = OpenPicker(grid, "StrokeColor");
        TypeChannel(grid, picker, 0, "50");
        StoredColor(card, "First").ShouldBe((50, 120, 220));

        Point center = grid.Input.CenterOf(picker.HueRing);
        double radius = picker.HueRing.Bounds.Width / 2 - 5;
        grid.Input.Drag(center + new Point(radius, 0), center + new Point(0, radius));
        CloseFlyout(grid, "StrokeColor");

        StoredColor(card, "First").ShouldNotBe((50, 120, 220));
        ShouldShowTheStoredColor(grid, card);
    }

    /// <summary>The row ignores a refresh while the picker's edit is pending, so it looks again when the edit ends.</summary>
    [AvaloniaFact]
    public void ColorsThatDifferOnceAPendingEditEnds_ShowNoColor()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, "Rectangle", "StrokeColor", null, onlyRedDiffers: true);
        CompactColorPicker picker = OpenPicker(grid, "StrokeColor");
        TypeChannel(grid, picker, 0, "50");
        ShouldShowTheStoredColor(grid, card);

        card.DefaultState!.SetValue("Second.StrokeBlue", 7, "int");
        CloseFlyout(grid, "StrokeColor");

        StoredColor(card, "First").ShouldBe((50, 120, 220));
        StoredColor(card, "Second").ShouldBe((50, 120, 7));
        ShouldShowNoColor(grid);
        ShownChannels(picker).ShouldBe(new[] { "50", "120", "" });
    }

    [AvaloniaTheory]
    [InlineData(0.1)]
    [InlineData(0.5)]
    [InlineData(0.9)]
    public void ClickOnBlackInTheColorArea_WritesBlackToAll_AsOneUndo(double across)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, "Rectangle", "StrokeColor", null);
        SortedDictionary<string, string> before = Stored(card);
        int historyCount = grid.UndoManager.History.Actions.Count;
        CompactColorPicker picker = OpenPicker(grid, "StrokeColor");
        Rect area = picker.Spectrum.Bounds;

        grid.Input.ClickAt(grid.Input.CenterOf(picker.Spectrum) + new Point(area.Width * (across - 0.5), area.Height / 2 - 1));
        CloseFlyout(grid, "StrokeColor");

        StoredColor(card, "First").ShouldBe((0, 0, 0));
        StoredColor(card, "Second").ShouldBe((0, 0, 0));
        ShouldShowTheStoredColor(grid, card);
        grid.UndoManager.History.Actions.Count.ShouldBe(historyCount + 1);
        grid.Undo();
        Stored(grid.SelectedState.SelectedElement!).ShouldBe(before);
    }

    /// <summary>The color bar is an empty, crossed out swatch in the theme's panel color, so it does not look like a color.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(ColorRows))]
    public void BarOfDifferentColors_IsDrawnEmptyAndCrossedOut_InBothThemes(string type, string row, string? toggle)
    {
        foreach (bool onlyRedDiffers in new[] { false, true })
        {
            using VariableGridHarness grid = new VariableGridHarness();
            SelectDifferent(grid, type, row, toggle, onlyRedDiffers);
            foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                grid.Input.Window.RequestedThemeVariant = theme;
                grid.Settle();
                Border swatch = grid.Editor<ColorDisplay>(row).Swatch;
                swatch.TryFindResource("Frb.Surface01", theme, out object? panel).ShouldBeTrue();

                List<Color> pixels = BarPixels(grid, row);

                Color panelColor = ((ISolidColorBrush)panel!).Color;
                pixels.Count(pixel => pixel == panelColor).ShouldBeGreaterThan(pixels.Count / 2, $"{theme}");
                pixels.ShouldContain(pixel => pixel != panelColor, $"{theme}: the diagonal line");
            }
        }
    }

    [AvaloniaFact]
    public void Bar_IsDrawnInTheColor_ForOneObject_ForEqualColors_AndAfterAPick()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = SelectDifferent(grid, "Rectangle", "StrokeColor", null);
        InstanceSave first = card.Instances[0];
        InstanceSave second = card.Instances[1];

        grid.Select(first);
        BarPixels(grid, "StrokeColor").Distinct().ShouldBe(new[] { Color.FromRgb(10, 10, 10) });

        grid.Select(first, second);
        BarPixels(grid, "StrokeColor").Distinct().Count().ShouldBeGreaterThan(1);
        CompactColorPicker picker = OpenPicker(grid, "StrokeColor");
        grid.Input.ClickAt(grid.Input.CenterOf(picker.Spectrum));
        CloseFlyout(grid, "StrokeColor");
        grid.Editor<ColorDisplay>("StrokeColor").GetVisualDescendants().OfType<Button>().First().Flyout!.Hide();
        grid.Settle();
        ShouldShowTheStoredColor(grid, card);
        Color picked = picker.Color;
        BarPixels(grid, "StrokeColor").Distinct().ShouldBe(new[] { picked });

        grid.Select(second);
        grid.Select(first, second);
        BarPixels(grid, "StrokeColor").Distinct().ShouldBe(new[] { picked });
    }

    // What is drawn inside the swatch's border.
    private static List<Color> BarPixels(VariableGridHarness grid, string row)
    {
        Border swatch = grid.Editor<ColorDisplay>(row).Swatch;
        swatch.BringIntoView();
        grid.Settle();
        Point topLeft = swatch.TranslatePoint(new Point(3, 3), grid.Input.Window)!.Value;
        return grid.Input.PixelsIn(topLeft, (int)swatch.Bounds.Width - 6, (int)swatch.Bounds.Height - 6).Cast<Color>().ToList();
    }

    private static void DragSlider(VariableGridHarness grid, CompactColorPicker picker, int channel)
    {
        Point center = grid.Input.CenterOf(picker.ChannelSliders[channel]);
        grid.Input.Drag(center, center + new Point(20, 0));
        grid.Settle();
    }

    private static void ShouldShowNoColor(VariableGridHarness grid)
    {
        ColorDisplay display = grid.Editor<ColorDisplay>("StrokeColor");
        display.Swatch.Background.ShouldBeNull();
        display.DifferentColorsMark.IsVisible.ShouldBeTrue();
        display.HexTextBox.Text.ShouldBeNullOrEmpty();
        display.ColorPicker.HexTextBox.Text.ShouldBeNullOrEmpty();
        display.ColorPicker.CopyButton.IsEnabled.ShouldBeFalse();
    }

    private static void ShouldShowTheStoredColor(VariableGridHarness grid, ElementSave card)
    {
        (object? red, object? green, object? blue) = StoredColor(card, "First");
        StoredColor(card, "Second").ShouldBe((red, green, blue));
        Color color = Color.FromRgb(Convert.ToByte(red), Convert.ToByte(green), Convert.ToByte(blue));
        string hex = $"{color.R:X2}{color.G:X2}{color.B:X2}";
        ColorDisplay display = grid.Editor<ColorDisplay>("StrokeColor");
        display.Swatch.Background.ShouldBeOfType<SolidColorBrush>().Color.ShouldBe(color);
        display.DifferentColorsMark.IsVisible.ShouldBeFalse();
        display.HexTextBox.Text.ShouldBe(hex);
        display.ColorPicker.Color.ShouldBe(color);
        (display.ColorPicker.HexTextBox.Text ?? "").TrimStart('#').ShouldBe(hex);
        ShownChannels(display.ColorPicker).ShouldBe(new[] { $"{red}", $"{green}", $"{blue}" });
        display.ColorPicker.CopyButton.IsEnabled.ShouldBeTrue();
    }

    private static string[] ShownChannels(CompactColorPicker picker) =>
        picker.ChannelTextBoxes.Select(field => field.Text ?? "").ToArray();

    private static CompactColorPicker OpenPicker(VariableGridHarness grid, string row)
    {
        ColorDisplay display = grid.Editor<ColorDisplay>(row);
        grid.Input.Click(display.GetVisualDescendants().OfType<Button>().First());
        // Hit testing reads the last rendered frame, which does not have the flyout yet.
        grid.Input.RenderFrame();
        return display.ColorPicker;
    }

    private static void TypeChannel(VariableGridHarness grid, CompactColorPicker picker, int channel, string text)
    {
        grid.Input.TypeInto(picker.ChannelTextBoxes[channel], text);
        grid.Input.Press(Key.Enter, PhysicalKey.Enter);
        grid.Settle();
    }

    private static void CloseFlyout(VariableGridHarness grid, string row)
    {
        grid.Editor<ColorDisplay>(row).CommitPendingFull();
        grid.Settle();
    }

    private static ComponentSave SelectDifferent(VariableGridHarness grid, string type, string row, string? toggle,
        bool onlyRedDiffers = false)
    {
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave first = grid.Project.AddInstance(card, "First", type);
        InstanceSave second = grid.Project.AddInstance(card, "Second", type);
        StateSave state = card.DefaultState!;
        for (int channel = 0; channel < 3; channel++)
        {
            bool isShared = onlyRedDiffers && channel > 0;
            state.SetValue("First." + ChannelName(row, channel), isShared ? 20 + 100 * channel : 10, "int");
            state.SetValue("Second." + ChannelName(row, channel), isShared ? 20 + 100 * channel : 200, "int");
        }
        if (toggle != null)
        {
            state.SetValue("First." + toggle, true, "bool");
            state.SetValue("Second." + toggle, true, "bool");
        }
        grid.Select(card);
        grid.Select(first, second);
        return card;
    }

    private static string ChannelName(string row, int channel) =>
        row.Replace("Color", new[] { "Red", "Green", "Blue" }[channel]);

    private static (object?, object?, object?) StoredColor(ElementSave card, string instance) =>
        (card.DefaultState!.GetValue(instance + ".StrokeRed"), card.DefaultState.GetValue(instance + ".StrokeGreen"),
            card.DefaultState.GetValue(instance + ".StrokeBlue"));

    private static SortedDictionary<string, string> Stored(ElementSave element) => new(element.DefaultState!.Variables
        .Where(item => item.Value != null).ToDictionary(item => item.Name, item => item.Value!.ToString()!));
}
