using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>The design token chip (#8975) in the real window: each hover state, both themes, default and narrow width.</summary>
[Trait("Category", PrScreenshot.Category)]
public class DesignTokenChipScreenshotTests
{
    // The sample file docs/gum-tool/design-tokens.md offers for download, so the docs screenshots match it.
    private static readonly string TokenFile = Path.Combine(AppContext.BaseDirectory, "DesignTokens", "Brand.tokens.json");

    [Fact]
    public void States() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        MainWindow window = ShowLabel(tree);
        Grid panel = window.GetVisualDescendants().OfType<Grid>().First(g => g.ColumnDefinitions.Count == 5 && g.ColumnDefinitions[2].Width.IsAbsolute);
        GridLength defaultWidth = panel.ColumnDefinitions[2].Width;
        string dir = PrScreenshot.OutputDirectory!;
        (string Shot, string Row, bool Menu)[] shots =
        {
            ("no hover", "", false),
            ("number (FontSize)", "FontSize", false),
            ("color", "Color", false),
            ("X/Y pair (X)", "X", false),
            ("bound (Width)", "Width", false),
            ("no tokens (Visible)", "Visible", false),
            ("menu open (X)", "X", true),
        };
        foreach ((string widthName, GridLength width) in new[] { ("default", defaultWidth), ("200", new GridLength(200)) })
        {
            panel.ColumnDefinitions[2].Width = width;
            foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                window.RequestedThemeVariant = theme;
                ScreenshotWindow.Pump(window);
                List<(string Label, SKBitmap Image)> tiles = new List<(string, SKBitmap)>();
                foreach ((string shot, string row, bool menu) in shots)
                {
                    tiles.Add((shot, Shoot(window, row, menu)));
                }
                string t = theme.Key.ToString()!.ToLowerInvariant();
                SaveSheet(tiles, Path.Combine(dir, $"sheet-{widthName}-{t}.png"), $"Token chip, Variables width {widthName}, {t}");
                foreach ((string _, SKBitmap image) in tiles)
                {
                    image.Dispose();
                }
            }
        }
    });

    [Fact]
    public void ColorMenu() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        MainWindow window = ShowLabel(tree);
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            ScreenshotWindow.Pump(window);
            using SKBitmap image = Shoot(window, "Color", openMenu: true, openGroup: "color");
            using SKData data = SKImage.FromBitmap(image).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(PrScreenshot.OutputDirectory!, $"menu-color-{theme.Key.ToString()!.ToLowerInvariant()}.png"), data.ToArray());
            using SKBitmap alpha = Shoot(window, "Alpha", openMenu: false);
            using SKData alphaData = SKImage.FromBitmap(alpha).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(PrScreenshot.OutputDirectory!, $"caption-alpha-{theme.Key.ToString()!.ToLowerInvariant()}.png"), alphaData.ToArray());
        }
    });

    // The bound Color row and its open menu, for a before/after review of #8996. Compiles against main, which opens the
    // "color" submenu (no-op once the menu is flat). The second run adds a second token file with a color group.
    [Fact]
    public void BoundRowAndMenu() => PrScreenshot.Run(() =>
    {
        foreach (bool twoFiles in new[] { false, true })
        {
            using ProjectTreeHarness tree = new ProjectTreeHarness();
            if (twoFiles)
            {
                File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, "Theme.tokens.json"),
                    """{ "color": { "accent": { "$type": "color", "$value": "#22aa66" }, "muted": { "$type": "color", "$value": "#888888" } } }""");
                tree.Project.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Theme", Path = "Theme.tokens.json" });
            }
            MainWindow window = ShowLabel(tree);
            window.RequestedThemeVariant = ThemeVariant.Dark;
            ScreenshotWindow.Pump(window);
            string suffix = twoFiles ? "-twofiles" : "";
            if (!twoFiles)
            {
                using SKBitmap row = Shoot(window, "Color", openMenu: false);
                using SKData rowData = SKImage.FromBitmap(row).Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(Path.Combine(PrScreenshot.OutputDirectory!, "8996-bound-row.png"), rowData.ToArray());
            }
            using SKBitmap menu = Shoot(window, "Color", openMenu: true, openGroup: "color");
            using SKData menuData = SKImage.FromBitmap(menu).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(PrScreenshot.OutputDirectory!, $"8996-menu{suffix}.png"), menuData.ToArray());
        }
    });

    // Each kind of bound row (#8996): a color, a dimension and a typography token (Font, FontSize and the bool IsBold),
    // unhovered and hovered, beside the same rows unbound, at zoom 9, 12 and 24 in both themes.
    [Fact]
    public void ReviewBoundVsUnbound() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        MainWindow window = ShowLabel(tree);
        ComponentSave button = tree.Project.Project.Components.First(c => c.Name == "Button");
        InstanceSave label = button.Instances.First(i => i.Name == "Label");
        button.DefaultState!.GetVariableListSave("Label.VariableReferences")!.ValueAsIList.Add("Typography = {Brand:type.body}");
        // The values the typography token bakes, as picking it in the tool would.
        button.DefaultState.Variables.Add(new VariableSave { Name = "Label.Font", Type = "string", Value = "Arial", SetsValue = true });
        button.DefaultState.Variables.Add(new VariableSave { Name = "Label.FontSize", Type = "int", Value = 18, SetsValue = true });
        button.DefaultState.Variables.Add(new VariableSave { Name = "Label.IsBold", Type = "bool", Value = false, SetsValue = true });
        InstanceSave caption = tree.Project.AddInstance(button, "Caption", "Text");
        button.DefaultState.Variables.Add(new VariableSave { Name = "Caption.Red", Type = "int", Value = 60, SetsValue = true });
        button.DefaultState.Variables.Add(new VariableSave { Name = "Caption.Green", Type = "int", Value = 120, SetsValue = true });
        button.DefaultState.Variables.Add(new VariableSave { Name = "Caption.Blue", Type = "int", Value = 200, SetsValue = true });
        Gum.ToolStates.ISelectedState selected = TestAppBuilder.Services.GetRequiredService<Gum.ToolStates.ISelectedState>();
        Gum.Services.IAppScaleProvider scale = TestAppBuilder.Services.GetRequiredService<Gum.Services.IAppScaleProvider>();
        double originalSize = scale.BaseFontSize;
        using IDisposable follower = AppWideWindowInput.FollowBaseFontSize(window, scale);
        (string Kind, string Row, string Title)[] kinds =
        {
            ("color", "Color", "Color bound to {Brand:color.danger}"),
            ("dimension", "Width", "Width bound to {Brand:spacing.lg}"),
            ("typography", "Font", "Font, FontSize, IsBold bound to {Brand:type.body}"),
        };
        try
        {
            foreach ((string kind, string row, string title) in kinds)
            {
                foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
                {
                    window.RequestedThemeVariant = theme;
                    foreach (double size in new[] { 9.0, 12.0, 24.0 })
                    {
                        scale.BaseFontSize = size;
                        ScreenshotWindow.Pump(window);
                        using SKBitmap bound = ShootTab(window, selected, label, row, hover: false);
                        using SKBitmap hovered = ShootTab(window, selected, label, row, hover: true);
                        using SKBitmap unbound = ShootTab(window, selected, caption, row, hover: false);
                        using SKSurface surface = SKSurface.Create(new SKImageInfo(bound.Width + hovered.Width + unbound.Width + 50, Math.Max(bound.Height, unbound.Height) + 30));
                        surface.Canvas.Clear(new SKColor(128, 128, 128));
                        using SKFont font = new SKFont(SKTypeface.Default, 14);
                        using SKPaint text = new SKPaint { Color = SKColors.White, IsAntialias = true };
                        surface.Canvas.DrawText("Label: " + title, 5, 18, font, text);
                        surface.Canvas.DrawText($"Label, {row} row hovered", bound.Width + 25, 18, font, text);
                        surface.Canvas.DrawText("Caption (not bound)", bound.Width + hovered.Width + 45, 18, font, text);
                        surface.Canvas.DrawBitmap(bound, 5, 25);
                        surface.Canvas.DrawBitmap(hovered, bound.Width + 25, 25);
                        surface.Canvas.DrawBitmap(unbound, bound.Width + hovered.Width + 45, 25);
                        using SKImage image = surface.Snapshot();
                        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
                        File.WriteAllBytes(Path.Combine(PrScreenshot.OutputDirectory!, $"8999-review-{kind}-{theme.Key.ToString()!.ToLowerInvariant()}-zoom-{size}.png"), data.ToArray());
                    }
                }
            }
        }
        finally
        {
            scale.BaseFontSize = originalSize;
        }
    });

    // Selects the instance, scrolls the row to a third of the tab, hovers that row or moves the mouse away, returns the whole tab.
    private static SKBitmap ShootTab(Window window, Gum.ToolStates.ISelectedState selected, InstanceSave instance, string rowName, bool hover)
    {
        selected.SelectedInstance = null;
        Dispatcher.UIThread.RunJobs();
        selected.SelectedInstance = instance;
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(new Point(2, 2), RawInputModifiers.None);
        ScreenshotWindow.Pump(window);
        VariablesTabView tab = Tab(window);
        DataUiDisplayBase display = tab.GetVisualDescendants().OfType<DataUiDisplayBase>()
            .First(d => d.InstanceMember?.Name is string n && (n == rowName || n.EndsWith("." + rowName)));
        ScrollViewer scroller = display.GetVisualAncestors().OfType<ScrollViewer>().First();
        Point inContent = display.TranslatePoint(new Point(0, 0), (Visual)scroller.Content!)!.Value;
        scroller.Offset = new Vector(0, Math.Max(0, inContent.Y - tab.Bounds.Height / 3));
        ScreenshotWindow.Pump(window);
        if (hover)
        {
            window.MouseMove(display.TranslatePoint(new Point(display.Bounds.Width / 2, Math.Min(11, display.Bounds.Height / 2)), window)!.Value, RawInputModifiers.None);
            ScreenshotWindow.Pump(window);
        }
        Point tabTopLeft = tab.TranslatePoint(new Point(0, 0), window)!.Value;
        string path = PrScreenshot.SaveWindow(window, "8999-review-frame");
        using SKBitmap full = SKBitmap.Decode(path);
        File.Delete(path);
        int left = (int)Math.Max(0, tabTopLeft.X - 4);
        int top = (int)Math.Max(0, tabTopLeft.Y - 4);
        int width = (int)Math.Min(full.Width - left, tab.Bounds.Width + 8);
        int height = (int)Math.Min(full.Height - top, tab.Bounds.Height + 8);
        SKBitmap crop = new SKBitmap(width, height);
        full.ExtractSubset(crop, new SKRectI(left, top, left + width, top + height));
        return crop.Copy();
    }
    // The chip on a hovered row, for the docs page.
    [Fact]
    public void HoverChip() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        MainWindow window = ShowLabel(tree);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        ScreenshotWindow.Pump(window);
        using SKBitmap image = Shoot(window, "FontSize", openMenu: false);
        using SKData data = SKImage.FromBitmap(image).Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(PrScreenshot.OutputDirectory!, "hover-fontsize-dark.png"), data.ToArray());
    });

    // The unbound Color row's right-click menu with Save as Token (#9016), for the docs and the PR.
    [Fact]
    public void SaveAsTokenRightClickMenu() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        MainWindow window = ShowLabel(tree);
        ComponentSave button = tree.Project.Project.Components.First(c => c.Name == "Button");
        button.DefaultState!.GetVariableListSave("Label.VariableReferences")!.ValueAsIList.Remove("Color = {Brand:color.danger}");
        Gum.ToolStates.ISelectedState selected = TestAppBuilder.Services.GetRequiredService<Gum.ToolStates.ISelectedState>();
        InstanceSave label = button.Instances.First(i => i.Name == "Label");
        selected.SelectedInstance = null;
        Dispatcher.UIThread.RunJobs();
        selected.SelectedInstance = label;
        Dispatcher.UIThread.RunJobs();
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            ScreenshotWindow.Pump(window);
            DataUiDisplayBase display = Tab(window).GetVisualDescendants().OfType<DataUiDisplayBase>()
                .First(d => d.InstanceMember?.Name is string n && (n == "Color" || n.EndsWith(".Color")));
            ScrollViewer scroller = display.GetVisualAncestors().OfType<ScrollViewer>().First();
            Point inContent = display.TranslatePoint(new Point(0, 0), (Visual)scroller.Content!)!.Value;
            scroller.Offset = new Vector(0, Math.Max(0, inContent.Y - 120));
            ScreenshotWindow.Pump(window);
            Point p = display.TranslatePoint(new Point(40, Math.Min(11, display.Bounds.Height / 2)), window)!.Value;
            window.MouseDown(p, MouseButton.Right, RawInputModifiers.None);
            window.MouseUp(p, MouseButton.Right, RawInputModifiers.None);
            ScreenshotWindow.Pump(window);
            PrScreenshot.SaveWindow(window, $"9016-save-as-token-menu-{theme.Key.ToString()!.ToLowerInvariant()}");
            display.ContextMenu!.Close();
            ScreenshotWindow.Pump(window);
        }
    });

    // The Font row's right-click menu with Save Text Style as Token (#9019), for the docs and the PR.
    [Fact]
    public void SaveTextStyleAsTokenRightClickMenu() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        MainWindow window = ShowLabel(tree);
        // A system font: a font file is saved as no token.
        ComponentSave button = tree.Project.Project.Components.First(c => c.Name == "Button");
        button.DefaultState!.SetValue("Label.Font", "Arial", "string");
        Gum.ToolStates.ISelectedState selected = TestAppBuilder.Services.GetRequiredService<Gum.ToolStates.ISelectedState>();
        InstanceSave label = button.Instances.First(i => i.Name == "Label");
        selected.SelectedInstance = null;
        Dispatcher.UIThread.RunJobs();
        selected.SelectedInstance = label;
        Dispatcher.UIThread.RunJobs();
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            ScreenshotWindow.Pump(window);
            DataUiDisplayBase display = Tab(window).GetVisualDescendants().OfType<DataUiDisplayBase>()
                .First(d => d.InstanceMember?.Name is string n && (n == "Font" || n.EndsWith(".Font")));
            ScrollViewer scroller = display.GetVisualAncestors().OfType<ScrollViewer>().First();
            Point inContent = display.TranslatePoint(new Point(0, 0), (Visual)scroller.Content!)!.Value;
            scroller.Offset = new Vector(0, Math.Max(0, inContent.Y - 120));
            ScreenshotWindow.Pump(window);
            Point p = display.TranslatePoint(new Point(40, Math.Min(11, display.Bounds.Height / 2)), window)!.Value;
            window.MouseDown(p, MouseButton.Right, RawInputModifiers.None);
            window.MouseUp(p, MouseButton.Right, RawInputModifiers.None);
            ScreenshotWindow.Pump(window);
            PrScreenshot.SaveWindow(window, $"9019-save-text-style-menu-{theme.Key.ToString()!.ToLowerInvariant()}");
            display.ContextMenu!.Close();
            ScreenshotWindow.Pump(window);
        }
    });

    private static MainWindow ShowLabel(ProjectTreeHarness tree)
    {
        File.Copy(TokenFile, Path.Combine(tree.Project.ProjectFolder, "Brand.tokens.json"), overwrite: true);
        tree.Project.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave button = tree.Project.AddComponent("Button");
        InstanceSave label = tree.Project.AddInstance(button, "Label", "Text");
        button.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Label.VariableReferences",
            Type = "string",
            ValueAsIList = new List<string> { "Width = {Brand:spacing.lg}", "Color = {Brand:color.danger}" },
        });
        // The values the rows bake.
        button.DefaultState.Variables.Add(new VariableSave { Name = "Label.Width", Type = "float", Value = 24f, SetsValue = true });
        button.DefaultState.Variables.Add(new VariableSave { Name = "Label.Red", Type = "int", Value = 224, SetsValue = true });
        button.DefaultState.Variables.Add(new VariableSave { Name = "Label.Green", Type = "int", Value = 48, SetsValue = true });
        button.DefaultState.Variables.Add(new VariableSave { Name = "Label.Blue", Type = "int", Value = 48, SetsValue = true });
        tree.Click(tree.NodeFor(label));
        Gum.ToolStates.ISelectedState selected = TestAppBuilder.Services.GetRequiredService<Gum.ToolStates.ISelectedState>();
        tree.Input.Window.Content = null;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1100;
        window.Height = 900;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        Dispatcher.UIThread.RunJobs();
        selected.SelectedInstance = null;
        Dispatcher.UIThread.RunJobs();
        selected.SelectedInstance = label;
        Dispatcher.UIThread.RunJobs();
        ScreenshotWindow.Pump(window);
        return window;
    }


    private static VariablesTabView Tab(Window window) => window.GetVisualDescendants().OfType<VariablesTabView>().First();

    // Hovers the row (nothing for an empty name), optionally opens its menu, and returns the Variables panel around it.
    private static SKBitmap Shoot(Window window, string rowName, bool openMenu, string? openGroup = null)
    {
        window.MouseMove(new Point(2, 2), RawInputModifiers.None);
        ScreenshotWindow.Pump(window);
        VariablesTabView tab = Tab(window);
        Point tabTopLeft = tab.TranslatePoint(new Point(0, 0), window)!.Value;
        double focusY = tabTopLeft.Y + 200;
        MenuFlyout? flyout = null;
        if (rowName.Length > 0)
        {
            DataUiDisplayBase display = tab.GetVisualDescendants().OfType<DataUiDisplayBase>()
                .First(d => d.InstanceMember?.Name is string n && (n == rowName || n.EndsWith("." + rowName)));
            ScrollViewer scroller = display.GetVisualAncestors().OfType<ScrollViewer>().First();
            Point inContent = display.TranslatePoint(new Point(0, 0), (Visual)scroller.Content!)!.Value;
            scroller.Offset = new Vector(0, Math.Max(0, inContent.Y - 120));
            ScreenshotWindow.Pump(window);
            Point p = display.TranslatePoint(new Point(30, Math.Min(11, display.Bounds.Height / 2)), window)!.Value;
            window.MouseMove(p, RawInputModifiers.None);
            ScreenshotWindow.Pump(window);
            focusY = p.Y;
            if (openMenu)
            {
                Grid frame = display.GetVisualAncestors().OfType<Grid>().First(g => g.Children.OfType<Border>().Any(b => b.Classes.Contains(DesignTokenChip.ChipClass)));
                // A bound row opens the menu from its box (it has no chip), an unbound one from the chip.
                Border host = frame.Children.OfType<Border>().First(b => b.Classes.Contains(DesignTokenChip.BoundBoxClass));
                Control chip = host.IsVisible ? host : frame.Children.OfType<Border>().First(b => b.Classes.Contains(DesignTokenChip.ChipClass));
                Control target = host.IsVisible ? (Control)host.Child! : chip;
                Point c = target.TranslatePoint(new Point(host.IsVisible ? 8 : target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
                window.MouseDown(c, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(c, MouseButton.Left, RawInputModifiers.None);
                ScreenshotWindow.Pump(window);
                flyout = FlyoutBase.GetAttachedFlyout(chip) as MenuFlyout;
                MenuItem? group = flyout?.Items.OfType<MenuItem>().FirstOrDefault(item => item.Header is Control control && Equals(control.Tag, openGroup));
                if (group != null)
                {
                    group.IsSubMenuOpen = true;
                    ScreenshotWindow.Pump(window);
                }
            }
        }
        else
        {
            ScrollViewer scroller = tab.GetVisualDescendants().OfType<ScrollViewer>().First();
            scroller.Offset = new Vector(0, 0);
            ScreenshotWindow.Pump(window);
        }

        string path = PrScreenshot.SaveWindow(window, "8975-p3-frame");
        flyout?.Hide();
        ScreenshotWindow.Pump(window);
        using SKBitmap full = SKBitmap.Decode(path);
        File.Delete(path);
        int left = (int)Math.Max(0, tabTopLeft.X - 4);
        int width = (int)Math.Min(full.Width - left, tab.Bounds.Width + (openMenu ? 520 : 8));
        int top = (int)Math.Max(0, focusY - (openMenu ? 40 : 150));
        int height = Math.Min(full.Height - top, openMenu ? 360 : 300);
        SKBitmap crop = new SKBitmap(width, height);
        full.ExtractSubset(crop, new SKRectI(left, top, left + width, top + height));
        return crop.Copy();
    }

    private static void SaveSheet(List<(string Label, SKBitmap Image)> tiles, string path, string title)
    {
        const int pad = 10;
        const int labelHeight = 22;
        int columns = 4;
        int rows = (tiles.Count + columns - 1) / columns;
        int cellWidth = tiles.Max(tile => tile.Image.Width);
        int cellHeight = tiles.Max(tile => tile.Image.Height) + labelHeight;
        using SKSurface surface = SKSurface.Create(new SKImageInfo(columns * (cellWidth + pad) + pad, rows * (cellHeight + pad) + pad + 30));
        SKCanvas canvas = surface.Canvas;
        canvas.Clear(new SKColor(128, 128, 128));
        using SKFont font = new SKFont(SKTypeface.Default, 16);
        using SKPaint text = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawText(title, pad, 22, font, text);
        for (int i = 0; i < tiles.Count; i++)
        {
            float x = pad + (i % columns) * (cellWidth + pad);
            float y = 30 + pad + (i / columns) * (cellHeight + pad);
            canvas.DrawText(tiles[i].Label, x, y + 16, font, text);
            canvas.DrawBitmap(tiles[i].Image, x, y + labelHeight);
        }
        using SKImage image = surface.Snapshot();
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }
}
