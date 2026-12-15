using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Design token bindings where one binding drives several variables (#8975): a composite (Color, Typography) next to
/// a line that also writes one of its members (Alpha, FontSize, Font), driven through the real chip menu, the
/// Variable References box and undo. A row naming a variable wins over a composite row that also sets it, whatever the line order.
/// </summary>
public class DesignTokenOverlapScenarioTests
{
    private const string TokenJson = """
        {
          "color": {
            "half": { "$type": "color", "$value": "#ff000080" },
            "solid": { "$type": "color", "$value": "#00ff00" }
          },
          "op": { "quarter": { "$type": "number", "$value": 64 } },
          "size": { "lg": { "$type": "dimension", "$value": "30px" } },
          "fam": { "mono": { "$type": "fontFamily", "$value": "Courier" } },
          "type": { "body": { "$type": "typography", "$value": { "fontFamily": "Inter", "fontSize": "20px", "fontWeight": 700, "letterSpacing": "0px", "lineHeight": 1.2 } } }
        }
        """;

    private static VariableGridHarness Create(string type = "Text", bool withOther = false, Action<InstanceSave, StateSave>? setUp = null)
    {
        VariableGridHarness grid = new VariableGridHarness();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Brand.tokens.json"), TokenJson);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", type);
        if (withOther)
        {
            grid.Project.AddInstance(button, "Other", "Text");
        }
        setUp?.Invoke(label, button.DefaultState);
        grid.Select(button);
        grid.Select(label);
        return grid;
    }

    private static Border Chip(VariableGridHarness grid, string memberName) =>
        grid.Row(memberName).GetVisualAncestors().OfType<Grid>().First().Children.OfType<Border>()
            .Single(border => border.Classes.Contains(DesignTokenChip.ChipClass));

    private static MenuFlyout OpenMenu(VariableGridHarness grid, string memberName)
    {
        Control row = grid.Row(memberName);
        row.BringIntoView();
        grid.Settle();
        grid.Input.Hover(row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), grid.Input.Window)!.Value);
        // A bound row opens the menu from its box (it has no chip), an unbound one from the chip.
        Border host = BoundBox(grid, memberName);
        Control anchor = host.IsVisible ? host : Chip(grid, memberName);
        Control target = host.IsVisible ? (Control)host.Child! : anchor;
        target.IsVisible.ShouldBeTrue($"chip or box on {memberName}");
        grid.Input.ClickAt(target.TranslatePoint(new Point(host.IsVisible ? 8 : target.Bounds.Width / 2, target.Bounds.Height / 2), grid.Input.Window)!.Value);
        return (MenuFlyout)FlyoutBase.GetAttachedFlyout(anchor)!;
    }

    private static IEnumerable<MenuItem> AllItems(MenuFlyout menu) =>
        menu.Items.OfType<MenuItem>().SelectMany(item => new[] { item }.Concat(item.ItemsSource?.OfType<MenuItem>() ?? Enumerable.Empty<MenuItem>()));

    private static string? HeaderOf(MenuItem item) => (item.Header as Control)?.Tag?.ToString() ?? item.Header?.ToString();

    private static void Pick(VariableGridHarness grid, string memberName, string header)
    {
        MenuFlyout menu = OpenMenu(grid, memberName);
        AllItems(menu).First(item => HeaderOf(item) == header).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Hide();
        grid.Settle();
        grid.ThrowIfPluginFailed();
    }

    /// <summary>The distinct headers the row's menu shows a checkmark on.</summary>
    private static List<string?> Checked(VariableGridHarness grid, string memberName)
    {
        MenuFlyout menu = OpenMenu(grid, memberName);
        // The check mark is the only Fluent icon; command items carry GumIcons.
        List<string?> result = AllItems(menu).Where(item => item.Icon is FluentIcons.Avalonia.FluentIcon).Select(HeaderOf).Distinct().ToList();
        menu.Hide();
        grid.Settle();
        return result;
    }

    private static List<string> Lines(VariableGridHarness grid) =>
        grid.SelectedState.SelectedElement!.DefaultState.GetVariableListSave("Label.VariableReferences")?.ValueAsIList.Cast<string>().ToList() ?? new();

    private static object? Value(VariableGridHarness grid, string variable) =>
        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Label." + variable);

    private static string Caption(VariableGridHarness grid, string member) => (grid.Member(member).DetailText ?? "").Split('\n')[0];

    private static Border BoundBox(VariableGridHarness grid, string member) =>
        grid.Row(member).GetVisualAncestors().OfType<Grid>().First().Children.OfType<Border>()
            .Single(border => border.Classes.Contains(DesignTokenChip.BoundBoxClass));

    /// <summary>The token the row's bound box shows (#8996), or null when the row shows no box.</summary>
    private static string? BoundToken(VariableGridHarness grid, string member)
    {
        Border host = BoundBox(grid, member);
        return host.IsVisible ? (host.Child as Border)?.Tag as string : null;
    }

    /// <summary>The resolved value the row's bound box shows after the token's name, or null when it shows none.</summary>
    private static string? BoundValue(VariableGridHarness grid, string member) =>
        BoundBox(grid, member).GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(text => text.Classes.Contains(DesignTokenChip.BoundValueClass))?.Text;

    /// <summary>Clicks the row's detach icon, which removes the token binding the row.</summary>
    private static void Detach(VariableGridHarness grid, string member)
    {
        Border host = BoundBox(grid, member);
        host.IsVisible.ShouldBeTrue($"bound box on {member}");
        host.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains(DesignTokenChip.DetachClass))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        grid.Settle();
        grid.ThrowIfPluginFailed();
    }

    private static List<string> ErrorCodes(VariableGridHarness grid) =>
        TestAppBuilder.Services.GetRequiredService<IErrorChecker>()
            .GetErrorsFor(grid.SelectedState.SelectedElement!, grid.Project.Project)
            .Select(error => error.Code + ": " + error.Message).ToList();

    private static void ReapplyTokens(VariableGridHarness grid)
    {
        string path = Path.Combine(grid.Project.ProjectFolder, "Brand.tokens.json");
        File.WriteAllText(path, TokenJson);
        TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>().ReactToFileChanged(new FilePath(path));
        grid.Settle();
    }

    #region Composite alone

    [AvaloniaFact]
    public void ColorTokenWithAlpha_SetsAllFourChannels_AndMakesTheRowsReadOnly()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Color", "half");

        Lines(grid).ShouldBe(new[] { "Color = {Brand:color.half}" });
        new[] { Value(grid, "Red"), Value(grid, "Green"), Value(grid, "Blue"), Value(grid, "Alpha") }.ShouldBe(new object?[] { 255, 0, 0, 128 });
        BoundToken(grid, "Color").ShouldBe("{Brand:color.half}");
        BoundToken(grid, "Alpha").ShouldBe("{Brand:color.half}");
        grid.Member("Color").IsReadOnly.ShouldBeTrue();
        grid.Member("Alpha").IsReadOnly.ShouldBeTrue();
        Checked(grid, "Color").ShouldBe(new[] { "half" });
    }

    [AvaloniaFact]
    public void ColorTokenOnStrokeColor_SetsStrokeChannelsAndStrokeAlpha()
    {
        using VariableGridHarness grid = Create("Rectangle");
        Pick(grid, "StrokeColor", "half");

        Lines(grid).ShouldBe(new[] { "StrokeColor = {Brand:color.half}" });
        new[] { Value(grid, "StrokeRed"), Value(grid, "StrokeGreen"), Value(grid, "StrokeBlue"), Value(grid, "StrokeAlpha") }
            .ShouldBe(new object?[] { 255, 0, 0, 128 });
        BoundToken(grid, "StrokeAlpha").ShouldBe("{Brand:color.half}");
    }

    [AvaloniaFact]
    public void ColorTokenOnFillAndDropshadowColor_SetsThoseChannelsAndAlpha()
    {
        using VariableGridHarness grid = Create("Rectangle", setUp: (label, state) =>
        {
            state.SetValue("Label.IsFilled", true, "bool");
            state.SetValue("Label.HasDropshadow", true, "bool");
        });
        Pick(grid, "FillColor", "half");
        Pick(grid, "DropshadowColor", "solid");

        Lines(grid).ShouldBe(new[] { "FillColor = {Brand:color.half}", "DropshadowColor = {Brand:color.solid}" });
        new[] { Value(grid, "FillRed"), Value(grid, "FillAlpha") }.ShouldBe(new object?[] { 255, 128 });
        new[] { Value(grid, "DropshadowGreen"), Value(grid, "DropshadowAlpha") }.ShouldBe(new object?[] { 255, 255 });
        BoundToken(grid, "FillColor").ShouldBe("{Brand:color.half}");
        BoundToken(grid, "DropshadowColor").ShouldBe("{Brand:color.solid}");
    }

    [AvaloniaFact]
    public void TypographyToken_SetsEveryTextVariable_ReadOnlyAndCaptioned()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Font", "body");

        Lines(grid).ShouldBe(new[] { "Typography = {Brand:type.body}" });
        new[] { Value(grid, "Font"), Value(grid, "FontSize"), Value(grid, "IsBold"), Value(grid, "LetterSpacing"), Value(grid, "LineHeightMultiplier") }
            .ShouldBe(new object?[] { "Inter", 20, true, 0f, 1.2f });
        foreach (string member in new[] { "Font", "FontSize", "IsBold", "LetterSpacing", "LineHeightMultiplier" })
        {
            BoundToken(grid, member).ShouldBe("{Brand:type.body}", member);
            grid.Member(member).IsReadOnly.ShouldBeTrue(member);
        }
        // Each box reads as the token's name with the value it resolves to; the bool shows a read-only check box.
        BoundValue(grid, "Font").ShouldBe("· Inter");
        BoundValue(grid, "FontSize").ShouldBe("· 20");
        BoundValue(grid, "IsBold").ShouldBeNull();
        BoundBox(grid, "IsBold").GetVisualDescendants().OfType<CheckBox>().Single().IsChecked.ShouldBe(true);
        // The bound check box row keeps its label, lined up with the unbound check box rows' labels.
        TextBlock boldLabel = grid.Row("IsBold").GetVisualAncestors().OfType<Grid>().First().Children.OfType<TextBlock>()
            .Single(text => text.Classes.Contains(DesignTokenChip.CheckLabelClass));
        boldLabel.IsVisible.ShouldBeTrue();
        boldLabel.Text.ShouldBe(grid.Member("IsBold").DisplayName);
        TextBlock italicLabel = grid.Row("IsItalic").GetVisualDescendants().OfType<CheckBox>().Single()
            .GetVisualDescendants().OfType<TextBlock>().First(text => !string.IsNullOrEmpty(text.Text));
        boldLabel.TranslatePoint(new Point(0, 0), grid.Input.Window)!.Value.X
            .ShouldBe(italicLabel.TranslatePoint(new Point(0, 0), grid.Input.Window)!.Value.X, 0.5);
    }

    #endregion

    #region Composite plus an overlapping member

    [AvaloniaFact]
    public void ColorThenAlphaToken_AlphaLineWins_StableAfterReapply()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Color", "half");
        Pick(grid, "Alpha", "quarter");

        Lines(grid).ShouldBe(new[] { "Color = {Brand:color.half}", "Alpha = {Brand:op.quarter}" });
        Value(grid, "Alpha").ShouldBe(64);
        Value(grid, "Red").ShouldBe(255);
        BoundToken(grid, "Alpha").ShouldBe("{Brand:op.quarter}");

        ReapplyTokens(grid);

        Value(grid, "Alpha").ShouldBe(64);
    }

    [AvaloniaFact]
    public void TypographyThenFontSizeToken_FontSizeLineWins_StableAfterReapply()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Font", "body");
        Pick(grid, "FontSize", "lg");

        Value(grid, "FontSize").ShouldBe(30);
        BoundToken(grid, "FontSize").ShouldBe("{Brand:size.lg}");
        BoundToken(grid, "IsBold").ShouldBe("{Brand:type.body}");

        ReapplyTokens(grid);

        Value(grid, "FontSize").ShouldBe(30);
    }

    [AvaloniaFact]
    public void AlphaBoundBeforeColor_PickingAnotherAlphaToken_ChangesAlpha()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Alpha", "quarter");
        Pick(grid, "Color", "half");
        // The Alpha line names Alpha, so it wins over the later Color line.
        Value(grid, "Alpha").ShouldBe(64);
        Value(grid, "Red").ShouldBe(255);

        Pick(grid, "Alpha", "lg");

        Value(grid, "Alpha").ShouldBe(30, "picking a token on the Alpha row should set Alpha");
    }

    [AvaloniaFact]
    public void AlphaBoundBeforeColor_AlphaMenu_ChecksTheTokenThatSetsIt()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Alpha", "quarter");
        Pick(grid, "Color", "half");

        BoundToken(grid, "Alpha").ShouldBe("{Brand:op.quarter}");
        Checked(grid, "Alpha").ShouldBe(new[] { "quarter" });
    }

    [AvaloniaFact]
    public void ColorToken_AlphaMenu_DoesNotClaimNoToken()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Color", "half");

        BoundToken(grid, "Alpha").ShouldBe("{Brand:color.half}");
        Checked(grid, "Alpha").ShouldNotContain("No token", "Alpha is set by the color token");
    }

    [AvaloniaFact]
    public void TypographyThenFontToken_FontMenu_ChecksTheFontToken()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Font", "body");
        Pick(grid, "Font", "mono");

        Lines(grid).ShouldBe(new[] { "Typography = {Brand:type.body}", "Font = {Brand:fam.mono}" });
        Value(grid, "Font").ShouldBe("Courier");
        BoundToken(grid, "Font").ShouldBe("{Brand:fam.mono}");
        Checked(grid, "Font").ShouldBe(new[] { "mono" });
    }

    [AvaloniaFact]
    public void TypographyThenFontToken_DetachingTheFontToken_RemovesTheFontLine()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Font", "body");
        Pick(grid, "Font", "mono");

        Detach(grid, "Font");

        // Today it removes the Typography line (unbinding FontSize, IsBold, LetterSpacing, LineHeightMultiplier) and
        // leaves Font = mono.
        Lines(grid).ShouldBe(new[] { "Typography = {Brand:type.body}" });
    }

    #endregion

    #region Removing one of two

    [AvaloniaFact]
    public void DetachingTheColorToken_WhileAlphaIsBound_KeepsAlphaBinding_AndRgbKeepsItsValue()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Color", "half");
        Pick(grid, "Alpha", "quarter");

        Detach(grid, "Color");

        Lines(grid).ShouldBe(new[] { "Alpha = {Brand:op.quarter}" });
        Value(grid, "Red").ShouldBe(255);
        Value(grid, "Alpha").ShouldBe(64);
        Caption(grid, "Color").ShouldBe("");
        BoundToken(grid, "Color").ShouldBeNull();
        grid.Member("Color").IsReadOnly.ShouldBeFalse();
        BoundToken(grid, "Alpha").ShouldBe("{Brand:op.quarter}");

        grid.Undo();
        Lines(grid).ShouldBe(new[] { "Color = {Brand:color.half}", "Alpha = {Brand:op.quarter}" });
    }

    [AvaloniaFact]
    public void DetachingTheAlphaToken_WhileColorIsBound_AlphaReturnsToTheColorTokensAlpha()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Color", "half");
        Pick(grid, "Alpha", "quarter");

        Detach(grid, "Alpha");

        Lines(grid).ShouldBe(new[] { "Color = {Brand:color.half}" });
        Value(grid, "Alpha").ShouldBe(128);
        BoundToken(grid, "Alpha").ShouldBe("{Brand:color.half}");
    }

    [AvaloniaFact]
    public void DeletingTheTypographyLineInTheBox_KeepsTheLastValues_AndClearsTheCaptions()
    {
        using VariableGridHarness grid = Create();
        Pick(grid, "Font", "body");
        Pick(grid, "FontSize", "lg");

        grid.TypeLinesAndApply("VariableReferences", "FontSize = {Brand:size.lg}");

        Value(grid, "Font").ShouldBe("Inter");
        Value(grid, "IsBold").ShouldBe(true);
        Value(grid, "FontSize").ShouldBe(30);
        Caption(grid, "Font").ShouldBe("");
        BoundToken(grid, "Font").ShouldBeNull();
        grid.Member("IsBold").IsReadOnly.ShouldBeFalse();
        BoundToken(grid, "FontSize").ShouldBe("{Brand:size.lg}");
    }

    #endregion

    #region Typed values and plain references

    [AvaloniaFact]
    public void TypedValues_OverwrittenByComposites_OneUndoEachRestoresThem_RedoReapplies()
    {
        using VariableGridHarness grid = Create();
        grid.TypeAndEnter("FontSize", "33");
        grid.TypeAndEnter("Alpha", "77");

        Pick(grid, "Font", "body");
        Pick(grid, "Color", "half");
        Value(grid, "FontSize").ShouldBe(20);
        Value(grid, "Alpha").ShouldBe(128);

        grid.Undo();
        Value(grid, "Alpha").ShouldBe(77);
        Value(grid, "Red").ShouldBeNull();
        Value(grid, "FontSize").ShouldBe(20);

        grid.Undo();
        Value(grid, "FontSize").ShouldBe(33);
        Value(grid, "Font").ShouldBeNull();
        Value(grid, "IsBold").ShouldBeNull();
        Lines(grid).ShouldBeEmpty();

        grid.Redo();
        Value(grid, "FontSize").ShouldBe(20);
        Lines(grid).ShouldBe(new[] { "Typography = {Brand:type.body}" });
    }

    [AvaloniaFact]
    public void PlainColorReference_ThenColorToken_ReplacesTheLineInPlace()
    {
        using VariableGridHarness grid = Create(withOther: true);
        grid.TypeLinesAndApply("VariableReferences", "Color = Other.Color");

        Pick(grid, "Color", "half");

        Lines(grid).ShouldBe(new[] { "Color = {Brand:color.half}" });
        Value(grid, "Green").ShouldBe(0);
        Value(grid, "Alpha").ShouldBe(128);
    }

    [AvaloniaFact]
    public void PlainFontSizeReference_ThenTypography_NoGum0002ClaimingAnExplicitValue()
    {
        using VariableGridHarness grid = Create(withOther: true);
        grid.TypeLinesAndApply("VariableReferences", "FontSize = Other.FontSize");

        Pick(grid, "Font", "body");

        // The FontSize line names FontSize, so it wins over the later Typography line, which sets the other text variables.
        Lines(grid).ShouldBe(new[] { "FontSize = Other.FontSize", "Typography = {Brand:type.body}" });
        Value(grid, "FontSize").ShouldBe(VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Other.FontSize") ?? 18);
        Value(grid, "Font").ShouldBe("Inter");
        ErrorCodes(grid).Where(error => error.StartsWith("GUM0002")).ShouldBeEmpty();
    }

    // A project saved before the rule, with a plain composite and a row naming one of its channels in either order: the
    // named row wins.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void PlainColorReference_AndANamedChannel_TheNamedRowWinsInEitherOrder(bool namedRowFirst)
    {
        string[] rows = namedRowFirst
            ? new[] { "Red = 5", "Alpha = 5", "Color = Other.Color" }
            : new[] { "Color = Other.Color", "Red = 5", "Alpha = 5" };
        using VariableGridHarness grid = Create(withOther: true, setUp: (label, state) =>
        {
            state.SetValue("Other.Red", 200, "int");
            state.SetValue("Other.Green", 100, "int");
        });

        grid.TypeLinesAndApply("VariableReferences", rows);

        Value(grid, "Red").ShouldBe(5);
        Value(grid, "Alpha").ShouldBe(5);
        Value(grid, "Green").ShouldBe(100);
        ErrorCodes(grid).ShouldNotContain(error => error.StartsWith("GUM0052"));
    }

    [AvaloniaFact]
    public void TwoRowsNamingTheSameVariable_AreReported()
    {
        using VariableGridHarness grid = Create();

        grid.TypeLinesAndApply("VariableReferences", "Alpha = 5", "Alpha = {Brand:op.quarter}");

        ErrorCodes(grid).ShouldContain(error => error.StartsWith("GUM0052") && error.Contains("Alpha"));
    }

    #endregion

    #region Element and X/Y

    [AvaloniaFact]
    public void OnTheElementItself_ColorTypographyAndXYTokens_Apply()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Brand.tokens.json"), TokenJson);
        ComponentSave caption = grid.Project.AddComponent("Caption", "Text");
        grid.Select(caption);

        Pick(grid, "Color", "half");
        Pick(grid, "Font", "body");
        Pick(grid, "X", "lg");
        Pick(grid, "Y", "lg");

        ElementSave element = grid.SelectedState.SelectedElement!;
        element.DefaultState.GetVariableListSave("VariableReferences")!.ValueAsIList.Cast<string>()
            .ShouldBe(new[] { "Color = {Brand:color.half}", "Typography = {Brand:type.body}", "X = {Brand:size.lg}", "Y = {Brand:size.lg}" });
        VariableGridHarness.StoredValue(element, "Alpha").ShouldBe(128);
        VariableGridHarness.StoredValue(element, "FontSize").ShouldBe(20);
        VariableGridHarness.StoredValue(element, "Y").ShouldBe(30f);
        BoundToken(grid, "Alpha").ShouldBe("{Brand:color.half}");
    }

    #endregion
}
