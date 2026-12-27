using System;
using System.Collections.Generic;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Shouldly;
using Xunit;
using V3 = Gum.Forms.DefaultVisuals.V3;

namespace Gum.Themes.Tests;

/// <summary>
/// A code-only theme styles TabControl and TabItem like its tool-content tabs instead of leaving the
/// stock V3 visuals in place (#7936). TabPage has nothing to theme, so each theme pins the stock one.
/// </summary>
public class ThemeTabVisualTests : IDisposable
{
    private readonly Dictionary<Type, VisualTemplate> _previousTemplates = new(FrameworkElement.DefaultFormsTemplates);

    public void Dispose()
    {
        FrameworkElement.DefaultFormsTemplates.Clear();
        foreach (KeyValuePair<Type, VisualTemplate> pair in _previousTemplates)
        {
            FrameworkElement.DefaultFormsTemplates[pair.Key] = pair.Value;
        }
    }

    public static IEnumerable<object[]> Themes()
    {
        foreach (object[] row in ThemesWithSelectedFill())
        {
            yield return new[] { row[0], row[1], row[2] };
        }
    }

    // Theme name, configure, register, and the fill a selected tab shows (the theme's selection color).
    public static IEnumerable<object[]> ThemesWithSelectedFill()
    {
        yield return new object[] { "Bubblegum", (Action)Bubblegum.BubblegumTheme.ConfigureStyling, (Action)Bubblegum.BubblegumTheme.RegisterVisuals,
            (Func<Color>)(() => Bubblegum.BubblegumStyling.ActiveStyle.Colors.SelectedRow) };
        yield return new object[] { "DarkPro", (Action)DarkPro.DarkProTheme.ConfigureStyling, (Action)DarkPro.DarkProTheme.RegisterVisuals,
            (Func<Color>)(() => DarkPro.DarkProStyling.ActiveStyle.Colors.Accent) };
        yield return new object[] { "Editor", (Action)Editor.EditorTheme.ConfigureStyling, (Action)Editor.EditorTheme.RegisterVisuals,
            (Func<Color>)(() => Editor.EditorStyling.ActiveStyle.Colors.Selection) };
        yield return new object[] { "ForestGlade", (Action)ForestGlade.ForestGladeTheme.ConfigureStyling, (Action)ForestGlade.ForestGladeTheme.RegisterVisuals,
            (Func<Color>)(() => ForestGlade.ForestGladeStyling.ActiveStyle.Colors.ButtonRestFillTop) };
        yield return new object[] { "Hazard", (Action)Hazard.HazardTheme.ConfigureStyling, (Action)Hazard.HazardTheme.RegisterVisuals,
            (Func<Color>)(() => Hazard.HazardStyling.ActiveStyle.Colors.Accent) };
        yield return new object[] { "Mainframe", (Action)Mainframe.MainframeTheme.ConfigureStyling, (Action)Mainframe.MainframeTheme.RegisterVisuals,
            (Func<Color>)(() => Mainframe.MainframeStyling.ActiveStyle.Colors.Accent) };
        yield return new object[] { "Meadow", (Action)Meadow.MeadowTheme.ConfigureStyling, (Action)Meadow.MeadowTheme.RegisterVisuals,
            (Func<Color>)(() => Meadow.MeadowStyling.ActiveStyle.Colors.Blue) };
        yield return new object[] { "Neon", (Action)Neon.NeonTheme.ConfigureStyling, (Action)Neon.NeonTheme.RegisterVisuals,
            (Func<Color>)(() => Neon.NeonStyling.ActiveStyle.Colors.SelectedTab) };
        yield return new object[] { "Retro95", (Action)Retro95.Retro95Theme.ConfigureStyling, (Action)Retro95.Retro95Theme.RegisterVisuals,
            (Func<Color>)(() => Retro95.Retro95Styling.ActiveStyle.Colors.Selection) };
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void RegisterVisuals_TabItem_UsesThemeVisual(string themeName, Action configureStyling, Action registerVisuals)
    {
        configureStyling();
        registerVisuals();

        new TabItem().Visual.GetType().Namespace.ShouldBe("Gum.Themes." + themeName);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void RegisterVisuals_TabControl_UsesThemeVisualOrStockForEditor(string themeName, Action configureStyling, Action registerVisuals)
    {
        configureStyling();
        registerVisuals();

        Type visualType = new TabControl().Visual.GetType();
        if (themeName == "Editor")
        {
            // Editor's tool tabs use the stock content panel look, so only its TabItem is themed.
            visualType.ShouldBe(typeof(V3.TabControlVisual), themeName);
        }
        else
        {
            visualType.Namespace.ShouldBe("Gum.Themes." + themeName);
        }
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void RegisterVisuals_TabPage_PinsStockVisual(string themeName, Action configureStyling, Action registerVisuals)
    {
        configureStyling();
        registerVisuals();

        new TabPage().Visual.GetType().ShouldBe(typeof(V3.TabPageVisual), themeName);
    }

    [Theory]
    [MemberData(nameof(ThemesWithSelectedFill))]
    public void TabItem_Selected_ShowsThemeSelectionFill(string themeName, Action configureStyling, Action registerVisuals, Func<Color> selectedFill)
    {
        configureStyling();
        registerVisuals();

        TabItem tab = new TabItem { Header = "One" };

        FillColors(tab.Visual).ShouldNotContain(selectedFill(), themeName);

        tab.IsSelected = true;
        FillColors(tab.Visual).ShouldContain(selectedFill(), themeName);

        tab.IsSelected = false;
        FillColors(tab.Visual).ShouldNotContain(selectedFill(), themeName);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void TabItem_Disabled_LooksDifferentThanEnabled(string themeName, Action configureStyling, Action registerVisuals)
    {
        configureStyling();
        registerVisuals();

        foreach (bool isSelected in new[] { false, true })
        {
            TabItem tab = new TabItem { Header = "One", IsSelected = isSelected };
            List<Color> enabledColors = FillAndTextColors(tab.Visual);

            tab.IsEnabled = false;

            FillAndTextColors(tab.Visual).ShouldNotBe(enabledColors, themeName + (isSelected ? " selected" : " unselected"));
        }
    }

    // A disabled TabControl still shows which tab is selected.
    [Theory]
    [MemberData(nameof(Themes))]
    public void TabItem_DisabledSelected_HasDifferentFillThanDisabledUnselected(string themeName, Action configureStyling, Action registerVisuals)
    {
        configureStyling();
        registerVisuals();

        TabItem unselected = new TabItem { Header = "One", IsEnabled = false };
        TabItem selected = new TabItem { Header = "One", IsSelected = true, IsEnabled = false };

        FillColors(selected.Visual).ShouldNotBe(FillColors(unselected.Visual), themeName);
    }

    // Disabled text is exempt from WCAG contrast, so the bar is the theme's own disabled unselected tab.
    [Theory]
    [MemberData(nameof(Themes))]
    public void TabItem_DisabledOnText_ContrastsAtLeastAsMuchAsDisabledOff(string themeName, Action configureStyling, Action registerVisuals)
    {
        configureStyling();
        registerVisuals();
        TabItem tab = new TabItem { Header = "One" };

        tab.Visual.SetProperty("TabItemCategoryState", "DisabledOff");
        double offContrast = TextContrast(tab.Visual);
        tab.Visual.SetProperty("TabItemCategoryState", "DisabledOn");
        double onContrast = TextContrast(tab.Visual);

        onContrast.ShouldBeGreaterThanOrEqualTo(offContrast, themeName);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void TabItem_Focused_ShowsAFocusIndicator(string themeName, Action configureStyling, Action registerVisuals)
    {
        configureStyling();
        registerVisuals();
        TabItem tab = new TabItem { Header = "One" };

        foreach (string suffix in new[] { "On", "Off" })
        {
            tab.Visual.SetProperty("TabItemCategoryState", "Enabled" + suffix);
            List<string> enabledVisible = VisibleNames(tab.Visual);
            tab.Visual.SetProperty("TabItemCategoryState", "Focused" + suffix);

            VisibleNames(tab.Visual).ShouldNotBe(enabledVisible, themeName + " " + suffix);
        }
    }

    [Theory]
    [MemberData(nameof(ThemesWithSelectedFill))]
    public void TabControl_SelectedTabFollowsSelection(string themeName, Action configureStyling, Action registerVisuals, Func<Color> selectedFill)
    {
        configureStyling();
        registerVisuals();

        TabControl tabControl = new TabControl();
        TabItem first = tabControl.AddTab("One");
        TabItem second = tabControl.AddTab("Two");

        tabControl.SelectedIndex = 1;

        FillColors(first.Visual).ShouldNotContain(selectedFill(), themeName);
        FillColors(second.Visual).ShouldContain(selectedFill(), themeName);
    }

    private static List<Color> FillAndTextColors(GraphicalUiElement root)
    {
        List<Color> colors = FillColors(root);
        foreach (GraphicalUiElement child in root.Children)
        {
            if (child is TextRuntime text)
            {
                colors.Add(text.Color);
            }
        }
        return colors;
    }

    private static List<Color> FillColors(GraphicalUiElement root)
    {
        List<Color> colors = new();
        Collect(root, colors);
        return colors;
    }

    private static void Collect(GraphicalUiElement element, List<Color> colors)
    {
        if (element is RectangleRuntime rectangle && rectangle.IsFilled)
        {
            colors.Add(rectangle.FillColor);
        }
        else if (element is NineSliceRuntime nineSlice)
        {
            colors.Add(nineSlice.Color);
        }

        foreach (GraphicalUiElement child in element.Children)
        {
            Collect(child, colors);
        }
    }

    private static List<string> VisibleNames(GraphicalUiElement root)
    {
        List<string> names = new();
        foreach (GraphicalUiElement child in root.Children)
        {
            if (child.Visible)
            {
                names.Add(child.Name);
                names.AddRange(VisibleNames(child));
            }
        }
        return names;
    }

    // The contrast of the header text against the tab's own fill: the theme's *TabFill rectangle,
    // the Retro95 bevel fill, or the stock NineSlice background.
    private static double TextContrast(GraphicalUiElement tab)
    {
        Color? fill = null;
        Color? text = null;
        foreach (GraphicalUiElement child in tab.Children)
        {
            if (child is RectangleRuntime rectangle && rectangle.IsFilled &&
                (child.Name.EndsWith("TabFill") || child.Name == "Retro95BevelFill"))
            {
                fill = rectangle.FillColor;
            }
            else if (child is NineSliceRuntime nineSlice && child.Name == "Background")
            {
                fill = nineSlice.Color;
            }
            else if (child is TextRuntime textRuntime)
            {
                text = textRuntime.Color;
            }
        }
        fill.ShouldNotBeNull();
        text.ShouldNotBeNull();
        double a = Luminance(text.Value);
        double b = Luminance(fill.Value);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(Color color) =>
        0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

    private static double Linear(byte channel)
    {
        double c = channel / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}
