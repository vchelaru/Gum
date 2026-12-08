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
/// The design token chip (#8975): it shows over the marker while a row whose type has tokens is hovered, and its menu
/// binds the row with one undo step.
/// </summary>
public class DesignTokenChipScenarioTests
{
    private const string TokenJson = """
        {
          "spacing": { "md": { "$type": "dimension", "$value": "16px", "$description": "Medium gap" } },
          "color": { "primary": { "$type": "color", "$value": "#3366ff" } }
        }
        """;

    private static (VariableGridHarness Grid, ComponentSave Button, InstanceSave Label) Create()
    {
        VariableGridHarness grid = new VariableGridHarness();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Brand.tokens.json"), TokenJson);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        return (grid, button, label);
    }

    private static Border Chip(VariableGridHarness grid, string memberName)
    {
        Grid frame = grid.Row(memberName).GetVisualAncestors().OfType<Grid>().First();
        return frame.Children.OfType<Border>().Single(border => border.Classes.Contains(DesignTokenChip.ChipClass));
    }

    private static Border BoundBox(VariableGridHarness grid, string memberName)
    {
        Grid frame = grid.Row(memberName).GetVisualAncestors().OfType<Grid>().First();
        return frame.Children.OfType<Border>().Single(border => border.Classes.Contains(DesignTokenChip.BoundBoxClass));
    }

    private static void HoverRow(VariableGridHarness grid, string memberName)
    {
        Control row = grid.Row(memberName);
        row.BringIntoView();
        grid.Settle();
        grid.Input.Hover(row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), grid.Input.Window)!.Value);
    }

    private static MenuFlyout OpenMenu(VariableGridHarness grid, string memberName)
    {
        HoverRow(grid, memberName);
        // A bound row opens the menu from its box (it has no chip), an unbound one from the chip.
        Border host = BoundBox(grid, memberName);
        Control anchor = host.IsVisible ? host : Chip(grid, memberName);
        Control target = host.IsVisible ? (Control)host.Child! : anchor;
        grid.Input.ClickAt(target.TranslatePoint(new Point(host.IsVisible ? 8 : target.Bounds.Width / 2, target.Bounds.Height / 2), grid.Input.Window)!.Value);
        return (MenuFlyout)FlyoutBase.GetAttachedFlyout(anchor)!;
    }

    private static MenuItem Find(IEnumerable<object?> items, string header) =>
        items.OfType<MenuItem>().SelectMany(item => new[] { item }.Concat(item.ItemsSource?.OfType<MenuItem>() ?? Enumerable.Empty<MenuItem>()))
            .First(item => item.Header is Control control && Equals(control.Tag, header));

    [AvaloniaFact]
    public void HoveringARow_ShowsTheChipOnlyOnThatCell_AndOnlyWhenTokensFit()
    {
        (VariableGridHarness grid, _, _) = Create();
        using (grid)
        {
            Chip(grid, "X").IsVisible.ShouldBeFalse();

            HoverRow(grid, "X");
            Chip(grid, "X").IsVisible.ShouldBeTrue();
            Chip(grid, "Y").IsVisible.ShouldBeFalse();

            HoverRow(grid, "Visible");
            Chip(grid, "X").IsVisible.ShouldBeFalse();
            Chip(grid, "Visible").IsVisible.ShouldBeFalse();
        }
    }

    [AvaloniaFact]
    public void PickingAToken_FromAnUnlistedFile_BindsTheRowAndListsTheFile_AndUndoesBothInOneStep()
    {
        (VariableGridHarness grid, ComponentSave button, _) = Create();
        using (grid)
        {
            MenuFlyout menu = OpenMenu(grid, "X");
            Chip(grid, "X").IsVisible.ShouldBeTrue();

            Find(menu.Items, "md").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Hide();
            grid.Settle();

            ElementSave element = grid.SelectedState.SelectedElement!;
            VariableGridHarness.StoredValue(element, "Label.X").ShouldBe(16f);
            element.DefaultState.GetVariableListSave("Label.VariableReferences")!.ValueAsIList.Cast<string>()
                .ShouldBe(new[] { "X = {Brand:spacing.md}" });
            grid.Project.Project.DesignTokenFiles.Single().Path.ShouldBe("Brand.tokens.json");

            grid.Undo();

            element = grid.SelectedState.SelectedElement!;
            (element.DefaultState.GetVariableListSave("Label.VariableReferences")?.ValueAsIList.Count ?? 0).ShouldBe(0);
            VariableGridHarness.StoredValue(element, "Label.X").ShouldNotBe(16f);
            // The token file the pick added to the .gumx goes with the binding, and comes back with it.
            grid.Project.Project.DesignTokenFiles.ShouldBeEmpty();

            grid.Redo();

            grid.Project.Project.DesignTokenFiles.Single().Alias.ShouldBe("Brand");
            grid.SelectedState.SelectedElement!.DefaultState.GetVariableListSave("Label.VariableReferences")!.ValueAsIList.Cast<string>()
                .ShouldBe(new[] { "X = {Brand:spacing.md}" });
        }
    }

    // Save as Token (#9016) is on the right-click menu of every unbound row that takes tokens, and leaves once it is bound.
    [AvaloniaFact]
    public void RightClickMenu_OffersSaveAsToken_OnUnboundTokenRowsOnly()
    {
        const string saveAsToken = Gum.Plugins.InternalPlugins.VariableGrid.DesignTokenPicker.SaveAsTokenHeader;
        (VariableGridHarness grid, ComponentSave button, InstanceSave label) = Create();
        using (grid)
        {
            // A system font: a font file is saved as no token (#9019).
            UseSystemFont(grid, button, label);
            foreach (string row in new[] { "X", "Width", "FontSize", "Visible", "Font", "IsBold", "Color" })
            {
                grid.Member(row).ContextMenuEvents.Keys.ShouldContain(saveAsToken, row);
            }

            MenuFlyout menu = OpenMenu(grid, "X");
            Find(menu.Items, "md").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Hide();
            grid.Settle();

            grid.Member("X").ContextMenuEvents.Keys.ShouldNotContain(saveAsToken);
            grid.Member("Y").ContextMenuEvents.Keys.ShouldContain(saveAsToken);
        }
    }

    // Name and BaseType are properties of the element or instance, not variables, so a reference row cannot set them:
    // no chip and no Save as Token, whichever is selected.
    [AvaloniaFact]
    public void RowsThatAreNotVariables_TakeNoTokens()
    {
        const string saveAsToken = Gum.Plugins.InternalPlugins.VariableGrid.DesignTokenPicker.SaveAsTokenHeader;
        (VariableGridHarness grid, ComponentSave button, InstanceSave label) = Create();
        using (grid)
        {
            Gum.Plugins.InternalPlugins.VariableGrid.IDesignTokenPicker picker =
                TestAppBuilder.Services.GetRequiredService<Gum.Plugins.InternalPlugins.VariableGrid.IDesignTokenPicker>();
            foreach (Action select in new Action[] { () => grid.Select(button), () => grid.Select(label) })
            {
                select();
                foreach (string row in new[] { "Name", "BaseType" })
                {
                    picker.GetRow(grid.Member(row)).ShouldBeNull(row);
                    grid.Member(row).ContextMenuEvents.Keys.ShouldNotContain(saveAsToken, row);
                }
            }
        }
    }

    private static void UseSystemFont(VariableGridHarness grid, ComponentSave button, InstanceSave label)
    {
        button.DefaultState!.SetValue("Label.Font", "Arial", "string");
        grid.Select(button);
        grid.Select(label);
    }

    // Save Text Style as Token (#9019) is on the Font row's right-click menu only, and only for a system font: a font
    // file (the new project default) is no fontFamily, so its Font row offers no token at all.
    [AvaloniaFact]
    public void RightClickMenu_OffersSaveTextStyleAsToken_OnASystemFontRowOnly()
    {
        const string saveTextStyle = Gum.Plugins.InternalPlugins.VariableGrid.DesignTokenPicker.SaveTextStyleAsTokenHeader;
        const string saveAsToken = Gum.Plugins.InternalPlugins.VariableGrid.DesignTokenPicker.SaveAsTokenHeader;
        (VariableGridHarness grid, ComponentSave button, InstanceSave label) = Create();
        using (grid)
        {
            (button.DefaultState!.GetValueRecursive("Label.Font") as string).ShouldNotBeNull().ShouldEndWith(".ttf");
            grid.Member("Font").ContextMenuEvents.Keys.ShouldNotContain(saveTextStyle);
            grid.Member("Font").ContextMenuEvents.Keys.ShouldNotContain(saveAsToken);

            UseSystemFont(grid, button, label);
            grid.Member("Font").ContextMenuEvents.Keys.ShouldContain(saveTextStyle);
            foreach (string row in new[] { "FontSize", "IsBold", "X", "Color" })
            {
                grid.Member(row).ContextMenuEvents.Keys.ShouldNotContain(saveTextStyle, row);
            }
        }
    }

    [AvaloniaFact]
    public void MultiSelect_PickBindsEveryInstanceInOneUndoStep_CheckShowsOnlyAShared()
    {
        (VariableGridHarness grid, ComponentSave button, InstanceSave label) = Create();
        using (grid)
        {
            InstanceSave caption = grid.Project.AddInstance(button, "Caption", "Text");
            grid.Select(label, caption);

            MenuFlyout menu = OpenMenu(grid, "X");
            Chip(grid, "X").IsVisible.ShouldBeTrue();
            Find(menu.Items, "md").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Hide();
            grid.Settle();

            ElementSave element = grid.SelectedState.SelectedElement!;
            foreach (string name in new[] { "Label", "Caption" })
            {
                VariableGridHarness.StoredValue(element, name + ".X").ShouldBe(16f);
                element.DefaultState.GetVariableListSave(name + ".VariableReferences")!.ValueAsIList.Cast<string>()
                    .ShouldBe(new[] { "X = {Brand:spacing.md}" });
            }
            menu = OpenMenu(grid, "X");
            Find(menu.Items, "md").Icon.ShouldNotBeNull();
            menu.Hide();

            grid.Undo();

            element = grid.SelectedState.SelectedElement!;
            foreach (string name in new[] { "Label", "Caption" })
            {
                (element.DefaultState.GetVariableListSave(name + ".VariableReferences")?.ValueAsIList.Count ?? 0).ShouldBe(0);
            }

            // Only Label bound: the instances differ, so nothing is checked.
            element.DefaultState.VariableLists.Add(new VariableListSave<string>
            {
                Name = "Label.VariableReferences",
                Type = "string",
                Value = new List<string> { "X = {Brand:spacing.md}" },
            });
            grid.Select(label, caption);
            menu = OpenMenu(grid, "X");
            Find(menu.Items, "md").Icon.ShouldBeNull();
            menu.Hide();
        }
    }

    [AvaloniaFact]
    public void TokenFileAddedAfterFirstHover_ChipAppears_OnceTheWatcherReportsIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        HoverRow(grid, "X");
        Chip(grid, "X").IsVisible.ShouldBeFalse();

        string path = Path.Combine(grid.Project.ProjectFolder, "Brand.tokens.json");
        File.WriteAllText(path, TokenJson);
        TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>().ReactToFileChanged(new FilePath(path));
        HoverRow(grid, "Visible");
        HoverRow(grid, "X");

        Chip(grid, "X").IsVisible.ShouldBeTrue();
    }
    [AvaloniaFact]
    public void PickingAColorToken_ShowsABoxInPlaceOfTheEditor_AndItsDetachIconRemovesTheToken()
    {
        (VariableGridHarness grid, _, _) = Create();
        using (grid)
        {
            MenuFlyout menu = OpenMenu(grid, "Color");
            Find(menu.Items, "primary").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Hide();
            grid.Settle();

            Border host = BoundBox(grid, "Color");
            host.IsVisible.ShouldBeTrue();
            Border box = (Border)host.Child!;
            ToolTip.GetTip(box).ShouldBe("#3366FF");
            host.GetVisualDescendants().OfType<TextBlock>().ShouldContain(text => text.Text == "primary");
            // A color shows its swatch, with the hex after the name when it fits.
            host.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains(DesignTokenChip.BoundValueClass)).Text.ShouldBe("· #3366FF");
            string.IsNullOrEmpty(grid.Member("Color").DetailText).ShouldBeTrue();
            string.IsNullOrEmpty(grid.Member("Alpha").DetailText).ShouldBeTrue();
            // The box covers the whole value editor: the Color row's swatch, "#" and hex field, and the Alpha
            // slider's "0" and "255" labels and its field, do not show beside or under it.
            foreach (string member in new[] { "Color", "Alpha" })
            {
                Border memberHost = BoundBox(grid, member);
                memberHost.IsVisible.ShouldBeTrue();
                Rect covered = new Rect(memberHost.Bounds.Size);
                List<Control> editorParts = grid.Row(member).GetVisualDescendants().OfType<Control>()
                    .Where(control => control.IsEffectivelyVisible && (control is TextBox or Button || control is TextBlock { Text: "0" or "255" or "#" }))
                    .ToList();
                editorParts.ShouldNotBeEmpty();
                foreach (Control part in editorParts)
                {
                    Point topLeft = part.TranslatePoint(new Point(0, 0), memberHost)!.Value;
                    covered.Contains(new Rect(topLeft, part.Bounds.Size)).ShouldBeTrue($"{member}: {part.GetType().Name} at {topLeft} outside {covered}");
                }
            }
            // Shaped like the field it replaces: as tall as the hex text box.
            box.Bounds.Height.ShouldBe(grid.Row("Color").GetVisualDescendants().OfType<TextBox>().First(text => text.IsEffectivelyVisible).Bounds.Height, 0.5);

            Button detach = box.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains(DesignTokenChip.DetachClass));
            ((FluentIcons.Avalonia.FluentIcon)detach.Content!).Icon.ShouldBe(FluentIcons.Common.Icon.Dismiss);
            // Every bound box starts at the same x, whatever the editor under it.
            BoundBox(grid, "Color").Child!.TranslatePoint(new Point(0, 0), grid.Input.Window)!.Value.X
                .ShouldBe(BoundBox(grid, "Alpha").Child!.TranslatePoint(new Point(0, 0), grid.Input.Window)!.Value.X, 0.5);
            // The x shows only while the row is hovered, and is the row's only unbind control: a bound row has no chip.
            HoverRow(grid, "Visible");
            detach.IsVisible.ShouldBeFalse();
            HoverRow(grid, "Color");
            detach.IsVisible.ShouldBeTrue();
            Chip(grid, "Color").IsVisible.ShouldBeFalse();

            detach.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            grid.Settle();

            (grid.SelectedState.SelectedElement!.DefaultState!.GetVariableListSave("Label.VariableReferences")?.ValueAsIList.Count ?? 0).ShouldBe(0);
            BoundBox(grid, "Color").IsVisible.ShouldBeFalse();
        }
    }

    [AvaloniaFact]
    public void PickingANumberToken_ShowsABox_AndDetachingKeepsOtherLines_AndMakesTheFieldEditableAgain()
    {
        (VariableGridHarness grid, ComponentSave button, _) = Create();
        using (grid)
        {
            button.DefaultState!.VariableLists.Add(new VariableListSave<string>
            {
                Name = "Label.VariableReferences",
                Type = "string",
                Value = new List<string> { "Y = 3" },
            });
            grid.Select(button);
            grid.Select(button.Instances.Single(instance => instance.Name == "Label"));

            MenuFlyout menu = OpenMenu(grid, "Width");
            menu.Items.OfType<MenuItem>().ShouldAllBe(item => item.ItemsSource == null);
            Find(menu.Items, "md").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Hide();
            grid.Settle();

            List<string> Lines() => ((VariableListSave<string>)grid.SelectedState.SelectedElement!.DefaultState!.VariableLists
                .Single(list => list.Name == "Label.VariableReferences")).Value;
            Lines().ShouldBe(new[] { "Y = 3", "Width = {Brand:spacing.md}" }, ignoreOrder: true);
            grid.Member("Width").IsReadOnly.ShouldBeTrue();
            string.IsNullOrEmpty(grid.Member("Width").DetailText).ShouldBeTrue();
            // A non-token reference keeps its "Set by" line.
            grid.Member("Y").DetailText!.ShouldContain("Set by 3");

            Border host = BoundBox(grid, "Width");
            host.IsVisible.ShouldBeTrue();
            host.GetVisualDescendants().OfType<TextBlock>().ShouldContain(text => text.Text == "md");
            // The token's name reads with the value it resolves to.
            host.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains(DesignTokenChip.BoundValueClass)).Text.ShouldBe("· 16");

            host.GetVisualDescendants().OfType<Button>().Single(item => item.Classes.Contains(DesignTokenChip.DetachClass))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            grid.Settle();

            Lines().ShouldBe(new[] { "Y = 3" });
            BoundBox(grid, "Width").IsVisible.ShouldBeFalse();
            grid.Member("Width").IsReadOnly.ShouldBeFalse();
        }
    }

    [AvaloniaFact]
    public void MixedMultiSelect_ShowsAMixedBox_ItsMenuChecksNothing_AndDetachingUnbindsEveryInstance()
    {
        (VariableGridHarness grid, ComponentSave button, InstanceSave label) = Create();
        using (grid)
        {
            InstanceSave caption = grid.Project.AddInstance(button, "Caption", "Text");
            button.DefaultState!.VariableLists.Add(new VariableListSave<string>
            {
                Name = "Label.VariableReferences",
                Type = "string",
                Value = new List<string> { "X = {Brand:spacing.md}" },
            });
            grid.Select(button);
            grid.Select(label, caption);

            Border host = BoundBox(grid, "X");
            host.IsVisible.ShouldBeTrue();
            host.GetVisualDescendants().OfType<TextBlock>().ShouldContain(text => text.Text == "Mixed");

            Border pill = (Border)host.Child!;
            grid.Input.ClickAt(pill.TranslatePoint(new Point(8, pill.Bounds.Height / 2), grid.Input.Window)!.Value);
            MenuFlyout menu = (MenuFlyout)FlyoutBase.GetAttachedFlyout(host)!;
            menu.Items.OfType<MenuItem>().ShouldAllBe(item => item.Icon == null);
            menu.Hide();

            host.GetVisualDescendants().OfType<Button>().Single(item => item.Classes.Contains(DesignTokenChip.DetachClass))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            grid.Settle();

            ElementSave element = grid.SelectedState.SelectedElement!;
            foreach (string name in new[] { "Label", "Caption" })
            {
                (element.DefaultState!.GetVariableListSave(name + ".VariableReferences")?.ValueAsIList.Count ?? 0).ShouldBe(0);
            }
            BoundBox(grid, "X").IsVisible.ShouldBeFalse();
        }
    }

    [AvaloniaFact]
    public void ClickingTheBox_OpensTheFlatMenu_WithTheBoundTokenChecked()
    {
        (VariableGridHarness grid, _, _) = Create();
        using (grid)
        {
            MenuFlyout menu = OpenMenu(grid, "Color");
            Find(menu.Items, "primary").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Hide();
            grid.Settle();

            Border pill = (Border)BoundBox(grid, "Color").Child!;
            grid.Input.ClickAt(pill.TranslatePoint(new Point(8, pill.Bounds.Height / 2), grid.Input.Window)!.Value);
            menu = (MenuFlyout)FlyoutBase.GetAttachedFlyout(BoundBox(grid, "Color"))!;

            menu.Items.OfType<MenuItem>().ShouldAllBe(item => item.ItemsSource == null);
            Find(menu.Items, "primary").Icon.ShouldNotBeNull();
            menu.Hide();
        }
    }
}
