using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Gum.Avalonia.Themes;

/// <summary>
/// Loads the FRB palette into the Avalonia head from the WPF tool's own resource dictionaries
/// (<c>Gum/Themes/Frb.Brushes.{Light,Dark}.xaml</c>, <c>Frb.Accents.xaml</c>, <c>Frb.Brushes.xaml</c>,
/// <c>Palette.xaml</c>), embedded unchanged, so there is one palette for both heads. The light and
/// dark dictionaries become <see cref="ThemeVariant.Light"/> / <see cref="ThemeVariant.Dark"/> theme
/// dictionaries, so every <c>Frb.*</c> key follows the requested theme variant.
/// </summary>
/// <remarks>
/// Only what the palette files contain is understood: <c>Color</c> elements and
/// <c>SolidColorBrush</c> elements whose color is a literal or a <c>StaticResource</c> /
/// <c>DynamicResource</c> reference to a color, with an optional <c>Opacity</c>. Anything else with
/// an <c>x:Key</c> is skipped.
/// </remarks>
public static class FrbThemeResources
{
    private const string ResourcePrefix = "Gum.Avalonia.Themes.";
    private static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The embedded dictionary files, by their WPF file name.</summary>
    public static IReadOnlyList<string> FileNames { get; } = new[]
    {
        "Palette.xaml", "Frb.Accents.xaml", "Frb.Brushes.xaml", "Frb.Brushes.Light.xaml", "Frb.Brushes.Dark.xaml",
    };

    /// <summary>
    /// Adds the palette to <paramref name="resources"/>: the grays, accent colors and accent brushes
    /// at the top level, and the per-variant colors and brushes as theme dictionaries.
    /// </summary>
    public static void Install(IResourceDictionary resources)
    {
        Dictionary<string, Color> palette = new Dictionary<string, Color>();
        AddTo(resources, Read("Palette.xaml"), palette);
        AddTo(resources, Read("Frb.Accents.xaml"), palette);
        AddTo(resources, Read("Frb.Brushes.xaml"), palette);

        resources.ThemeDictionaries[ThemeVariant.Light] = LoadVariant("Frb.Brushes.Light.xaml", palette);
        resources.ThemeDictionaries[ThemeVariant.Dark] = LoadVariant("Frb.Brushes.Dark.xaml", palette);

        AddControlMetrics(resources);
        ApplyControlAliases(resources);
    }

    /// <summary>
    /// Points the Fluent theme's control resources at the palette brushes, so text boxes, check
    /// boxes, combo boxes and tree items take the WPF head's colors (<c>Frb.Styles.Defaults.xaml</c>).
    /// Each alias shares the palette's brush: root-level brushes (the Primary ones, which the accent
    /// replaces) go in the root, and per-theme brushes into each theme dictionary. Call again after
    /// replacing a root brush.
    /// </summary>
    public static void ApplyControlAliases(IResourceDictionary resources)
    {
        foreach ((string alias, string source) in ControlBrushAliases())
        {
            if (source == TransparentSource)
            {
                SetIfChanged(resources, alias, Brushes.Transparent);
            }
            else if (resources.TryGetValue(source, out object? rootBrush))
            {
                SetIfChanged(resources, alias, rootBrush);
            }
            else
            {
                foreach (IThemeVariantProvider variant in resources.ThemeDictionaries.Values)
                {
                    if (variant is IResourceDictionary dictionary && dictionary.TryGetValue(source, out object? brush))
                    {
                        SetIfChanged(dictionary, alias, brush);
                    }
                }
            }
        }
    }

    // Every set notifies the whole visual tree, even when it stores the value already there.
    private static void SetIfChanged(IResourceDictionary resources, string key, object? value)
    {
        if (!resources.TryGetValue(key, out object? current) || !Equals(current, value))
        {
            resources[key] = value;
        }
    }

    /// <summary>The WPF tool's default base font size (AppScale).</summary>
    public const double DefaultBaseFontSize = 12;

    /// <summary>The resource that holds the base font size, which the tool's zoom changes.</summary>
    public const string BaseFontSizeKey = "ControlContentThemeFontSize";

    /// <summary>
    /// The resource that holds the size of a menu item's icon column, 16 at the default base font size
    /// and in proportion to it after, so menu icons grow with the menu text.
    /// </summary>
    public const string MenuIconSizeKey = "Gum.MenuIconSize";

    private const double MenuIconSizeAtDefault = 16;

    /// <summary>
    /// The font the controls render in: the OS default, as the WPF head (Segoe UI on Windows), with
    /// Fluent's Inter as the fallback for a machine without a usable default.
    /// </summary>
    public static readonly FontFamily ContentFontFamily = new FontFamily("$Default, fonts:Inter#Inter");

    /// <summary>
    /// Sets the font size the Fluent theme gives its controls (menus, combo boxes, tabs), which
    /// otherwise stays at Fluent's 14 whatever the window's font size is.
    /// </summary>
    public static void SetBaseFontSize(IResourceDictionary resources, double size)
    {
        resources[BaseFontSizeKey] = size;
        resources[MenuIconSizeKey] = size / DefaultBaseFontSize * MenuIconSizeAtDefault;
        // The WPF AppScale's Caption size: dialog validation text and other fine print.
        resources[CaptionFontSizeKey] = size * CaptionScale;
        ApplyFieldMetrics(resources, size);
    }

    /// <summary>
    /// Sizes the text box and combo box heights and padding in proportion to the base font size, so a
    /// field stays as tall as its text when the tool is zoomed out or in.
    /// </summary>
    private static void ApplyFieldMetrics(IResourceDictionary resources, double size)
    {
        double scale = size / DefaultBaseFontSize;
        resources["TextControlThemeMinHeight"] = FieldMinHeight * scale;
        resources["TextControlThemePadding"] = new Thickness(4 * scale, 1 * scale, 4 * scale, 1 * scale);
        resources["ComboBoxMinHeight"] = FieldMinHeight * scale;
        resources["ComboBoxPadding"] = new Thickness(4 * scale, 1 * scale, 0, 1 * scale);
        resources["ComboBoxThemeMinWidth"] = 64 * scale;
        resources[ComboBoxGlyphSizeKey] = 12 * scale;
        resources[ComboBoxGlyphMarginKey] = new Thickness(0, 0, 10 * scale, 0);
        resources[ComboBoxGlyphColumnKey] = new GridLength(32 * scale);
        resources[RadioGlyphSizeKey] = 20 * scale;
        resources[RadioDotSizeKey] = 8 * scale;
        resources[RadioRowHeightKey] = 24 * scale;
        resources[RadioGlyphColumnKey] = new GridLength(20 * scale);
        resources[RadioContentMarginKey] = new Thickness(8 * scale, 0, 0, 0);
        resources[TreeIndentKey] = 16 * scale;
        resources[TreeChevronSizeKey] = 12 * scale;
        resources[TreeChevronMarginKey] = new Thickness(12 * scale, 0, 12 * scale, 0);
        resources[CompactTreeChevronMarginKey] = new Thickness(2 * scale, 0, 4 * scale, 0);
    }

    /// <summary>
    /// Resource keys of a tree view item's per-level indent, expander chevron size and chevron margin, which Fluent
    /// fixes at 16, 12 and 12 each side; the compact tree's margin is the WPF 2 and 4 (<see cref="GumChromeStyles.CompactTreeClass"/>).
    /// </summary>
    public const string TreeIndentKey = "Frb.TreeView.Indent";
    public const string TreeChevronSizeKey = "Frb.TreeView.ChevronSize";
    public const string TreeChevronMarginKey = "Frb.TreeView.ChevronMargin";
    public const string CompactTreeChevronMarginKey = "Frb.TreeView.CompactChevronMargin";

    /// <summary>Resource keys of the combo box drop-down chevron's size, margin and column width, which Fluent fixes at 12, 10 and 32.</summary>
    public const string ComboBoxGlyphSizeKey = "Frb.ComboBox.GlyphSize";
    public const string ComboBoxGlyphMarginKey = "Frb.ComboBox.GlyphMargin";
    public const string ComboBoxGlyphColumnKey = "Frb.ComboBox.GlyphColumn";

    /// <summary>Resource keys of the radio button ring and dot sizes, row height, glyph column width and content margin, which Fluent fixes at 20, 8, 24, 20 and 8.</summary>
    public const string RadioGlyphSizeKey = "Frb.RadioButton.GlyphSize";
    public const string RadioDotSizeKey = "Frb.RadioButton.DotSize";
    public const string RadioRowHeightKey = "Frb.RadioButton.RowHeight";
    public const string RadioGlyphColumnKey = "Frb.RadioButton.GlyphColumn";
    public const string RadioContentMarginKey = "Frb.RadioButton.ContentMargin";

    private const double FieldMinHeight = 22;

    /// <summary>Resource key of the caption font size, 0.85 of the base size as in the WPF AppScale.</summary>
    public const string CaptionFontSizeKey = "Frb.FontSize.Caption";

    private const double CaptionScale = 0.85;

    // Sizes from the WPF control styles: body-sized text, compact fields, rows and menus, 2px
    // corners, 1px borders.
    private static void AddControlMetrics(IResourceDictionary resources)
    {
        SetBaseFontSize(resources, DefaultBaseFontSize);
        resources["ContentControlThemeFontFamily"] = ContentFontFamily;
        resources["ControlCornerRadius"] = new CornerRadius(2);
        resources["OverlayCornerRadius"] = new CornerRadius(2);
        resources["MenuFlyoutPresenterBorderThemeThickness"] = new Thickness(1);
        resources["MenuFlyoutPresenterThemePadding"] = new Thickness(0);
        resources["MenuFlyoutThemeMinHeight"] = 0d;
        // The WPF SubmenuItemTemplate: a 16px icon column with 6px margins, and the shortcut text
        // 5px after the header and 10px before the edge (Fluent puts 24px before the shortcut).
        resources["MenuIconPresenterMargin"] = new Thickness(6, 0, 6, 0);
        resources["MenuInputGestureTextMargin"] = new Thickness(5, 0, 10, 0);
        // The submenu chevron sits close to its item, as the WPF arrow does, instead of 24px out; the
        // column is shared by every item in the menu (WPF's is not), so it is kept narrow.
        resources["MenuFlyoutItemChevronMargin"] = new Thickness(4, 0, 4, 0);
        resources["ComboBoxDropdownBorderPadding"] = new Thickness(4);
        resources["TextControlBorderThemeThickness"] = new Thickness(1);
        resources["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
        resources["TreeViewItemMinHeight"] = 20d;
        resources["TreeViewItemBorderThemeThickness"] = new Thickness(1);
    }

    private const string TransparentSource = "#Transparent";

    private static IEnumerable<(string Alias, string Source)> ControlBrushAliases()
    {
        // TextBox (SimpleTextBox): the field background with a secondary border that turns Primary on
        // hover and focus; the background darkens while focused.
        foreach (string state in new[] { "", "PointerOver", "Focused" })
        {
            yield return ("TextControlForeground" + state, "Frb.Brushes.Foreground");
        }
        yield return ("TextControlForegroundDisabled", "Frb.Brushes.Foreground.Disabled");
        foreach (string state in new[] { "", "PointerOver", "Disabled" })
        {
            yield return ("TextControlBackground" + state, "Frb.Brushes.Field.Background");
        }
        yield return ("TextControlBackgroundFocused", "Frb.Brushes.Background");
        // The WPF scroll bar draws only its thumb; Fluent's filled track reads as noise (#4694).
        yield return ("ScrollBarTrackFill", TransparentSource);
        yield return ("ScrollBarTrackFillPointerOver", TransparentSource);
        // WPF's translucent Border.Secondary sits outside the fill, a shade off the surface; Avalonia
        // strokes it over the fill, where it reads as an outline. The resting border takes the fill color.
        yield return ("TextControlBorderBrush", "Frb.Brushes.Field.Background");
        yield return ("TextControlBorderBrushDisabled", "Frb.Brushes.Field.Background");
        yield return ("TextControlBorderBrushPointerOver", "Frb.Brushes.Primary");
        yield return ("TextControlBorderBrushFocused", "Frb.Brushes.Primary");
        foreach (string state in new[] { "", "PointerOver", "Focused", "Disabled" })
        {
            yield return ("TextControlPlaceholderForeground" + state, "Frb.Brushes.Foreground.Subtle");
        }

        // CheckBox: the box and check mark drawn in the text color on no fill; Primary on hover.
        foreach (string value in new[] { "Unchecked", "Checked", "Indeterminate" })
        {
            foreach (string state in new[] { "", "PointerOver", "Pressed", "Disabled" })
            {
                bool hot = state is "PointerOver" or "Pressed";
                string text = state == "Disabled" ? "Frb.Brushes.Foreground.Disabled" : "Frb.Brushes.Foreground";
                yield return ($"CheckBoxForeground{value}{state}", text);
                yield return ($"CheckBoxBackground{value}{state}", TransparentSource);
                yield return ($"CheckBoxBorderBrush{value}{state}", TransparentSource);
                yield return ($"CheckBoxCheckBackgroundFill{value}{state}", hot ? "Frb.Brushes.Primary.Transparent" : TransparentSource);
                yield return ($"CheckBoxCheckBackgroundStroke{value}{state}", hot ? "Frb.Brushes.Primary" : text);
                yield return ($"CheckBoxCheckGlyphForeground{value}{state}", text);
            }
        }

        // ComboBox: like the text box (flat at rest, Primary outline on hover and focus), with the drop-down on Surface01.
        foreach (string key in new[] { "ComboBoxBackground", "ComboBoxBackgroundPointerOver", "ComboBoxBackgroundPressed", "ComboBoxBackgroundDisabled", "ComboBoxBackgroundUnfocused" })
        {
            yield return (key, "Frb.Brushes.Field.Background");
        }
        foreach (string key in new[] { "ComboBoxBorderBrush", "ComboBoxBorderBrushDisabled", "ComboBoxBackgroundBorderBrushUnfocused" })
        {
            yield return (key, "Frb.Brushes.Field.Background");
        }
        foreach (string key in new[] { "ComboBoxBorderBrushPointerOver", "ComboBoxBorderBrushPressed", "ComboBoxBackgroundBorderBrushFocused" })
        {
            yield return (key, "Frb.Brushes.Primary");
        }
        foreach (string key in new[] { "ComboBoxForeground", "ComboBoxForegroundFocused", "ComboBoxForegroundFocusedPressed", "ComboBoxDropDownGlyphForeground", "ComboBoxDropDownGlyphForegroundFocused", "ComboBoxDropDownGlyphForegroundFocusedPressed" })
        {
            yield return (key, "Frb.Brushes.Foreground");
        }
        yield return ("ComboBoxForegroundDisabled", "Frb.Brushes.Foreground.Disabled");
        yield return ("ComboBoxDropDownGlyphForegroundDisabled", "Frb.Brushes.Foreground.Disabled");
        yield return ("ComboBoxPlaceHolderForeground", "Frb.Brushes.Foreground.Subtle");
        yield return ("ComboBoxPlaceHolderForegroundFocusedPressed", "Frb.Brushes.Foreground.Subtle");
        yield return ("ComboBoxDropDownBackground", "Frb.Surface01");
        yield return ("ComboBoxDropDownBorderBrush", "Frb.Brushes.Contrast03");

        // Menus: drop-downs on Surface01 in a Primary outline, rows washed with Primary on hover,
        // Primary separators, and every text and glyph in the foreground color.
        yield return ("MenuFlyoutPresenterBackground", "Frb.Surface01");
        yield return ("MenuFlyoutPresenterBorderBrush", "Frb.Brushes.Primary");
        yield return ("MenuFlyoutSeparatorBackground", "Frb.Brushes.Primary");
        foreach (string state in new[] { "", "PointerOver", "Pressed" })
        {
            yield return ("MenuFlyoutItemForeground" + state, "Frb.Brushes.Foreground");
            yield return ("MenuFlyoutItemKeyboardAcceleratorTextForeground" + state, "Frb.Brushes.Foreground");
            yield return ("MenuFlyoutSubItemChevron" + state, "Frb.Brushes.Foreground");
            yield return ("MenuFlyoutSubItemForeground" + state, "Frb.Brushes.Foreground");
        }
        yield return ("MenuFlyoutItemForegroundDisabled", "Frb.Brushes.Foreground.Disabled");
        yield return ("MenuFlyoutItemKeyboardAcceleratorTextForegroundDisabled", "Frb.Brushes.Foreground.Disabled");
        yield return ("MenuFlyoutSubItemChevronDisabled", "Frb.Brushes.Foreground.Disabled");
        yield return ("MenuFlyoutSubItemForegroundDisabled", "Frb.Brushes.Foreground.Disabled");
        foreach (string key in new[] { "MenuFlyoutItemBackgroundPointerOver", "MenuFlyoutItemBackgroundPressed", "MenuFlyoutSubItemBackgroundPointerOver", "MenuFlyoutSubItemBackgroundPressed", "MenuFlyoutSubItemBackgroundSubMenuOpened" })
        {
            yield return (key, "Frb.Brushes.Primary.Transparent");
        }

        // TreeViewItem: Surface.Fill on hover, and the selection as a Primary outline, not a fill.
        foreach (string state in new[] { "", "PointerOver", "Pressed", "Selected", "SelectedPointerOver", "SelectedPressed" })
        {
            yield return ("TreeViewItemForeground" + state, "Frb.Brushes.Foreground");
        }
        yield return ("TreeViewItemForegroundDisabled", "Frb.Brushes.Foreground.Disabled");
        yield return ("TreeViewItemForegroundSelectedDisabled", "Frb.Brushes.Foreground.Disabled");
        foreach (string state in new[] { "", "Disabled", "Selected", "SelectedDisabled" })
        {
            yield return ("TreeViewItemBackground" + state, TransparentSource);
        }
        foreach (string state in new[] { "PointerOver", "Pressed", "SelectedPointerOver", "SelectedPressed" })
        {
            yield return ("TreeViewItemBackground" + state, "Frb.Brushes.Surface.Fill");
        }
        foreach (string state in new[] { "", "PointerOver", "Pressed", "Disabled" })
        {
            yield return ("TreeViewItemBorderBrush" + state, TransparentSource);
        }
        foreach (string state in new[] { "Selected", "SelectedPointerOver", "SelectedPressed", "SelectedDisabled" })
        {
            yield return ("TreeViewItemBorderBrush" + state, "Frb.Brushes.Primary");
        }

        // HyperlinkButton: the WPF Hyperlink style's link color in each theme (Fluent's derives from
        // the accent, which can read poorly on either background).
        foreach (string state in new[] { "", "PointerOver", "Pressed", "Visited", "VisitedPointerOver", "VisitedPressed" })
        {
            yield return ("HyperlinkButtonForeground" + state, "Frb.Brushes.Link");
        }
        yield return ("HyperlinkButtonForegroundDisabled", "Frb.Brushes.Foreground.Disabled");
    }

    /// <summary>Builds the resource dictionary for one variant file, resolving colors against it first, then <paramref name="shared"/>.</summary>
    public static ResourceDictionary LoadVariant(string fileName, IReadOnlyDictionary<string, Color> shared)
    {
        ResourceDictionary dictionary = new ResourceDictionary();
        Dictionary<string, Color> colors = new Dictionary<string, Color>(shared);
        AddTo(dictionary, Read(fileName), colors);
        return dictionary;
    }

    private static XDocument Read(string fileName)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + fileName)
            ?? throw new InvalidOperationException($"The theme dictionary {fileName} is not embedded in the head.");
        return XDocument.Load(stream);
    }

    // Colors are added in document order, which is the order the files define them in (a brush
    // always comes after the color it references).
    private static void AddTo(IResourceDictionary target, XDocument document, Dictionary<string, Color> colors)
    {
        foreach (XElement element in document.Descendants())
        {
            if (element.Attribute(XamlNamespace + "Key")?.Value is not { } key)
            {
                continue;
            }

            switch (element.Name.LocalName)
            {
                case "Color":
                    Color color = Color.Parse(element.Value.Trim());
                    colors[key] = color;
                    target[key] = color;
                    break;
                case "SolidColorBrush":
                    if (ResolveColor(element.Attribute("Color")?.Value, colors) is { } brushColor)
                    {
                        double opacity = element.Attribute("Opacity")?.Value is { } opacityText
                            ? double.Parse(opacityText, CultureInfo.InvariantCulture)
                            : 1;
                        target[key] = new SolidColorBrush(brushColor, opacity);
                    }
                    break;
            }
        }
    }

    private static Color? ResolveColor(string? value, IReadOnlyDictionary<string, Color> colors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        value = value.Trim();
        if (value.StartsWith('{'))
        {
            // {StaticResource Key} or {DynamicResource Key}
            string referencedKey = value.Trim('{', '}').Split(' ', StringSplitOptions.RemoveEmptyEntries).Last();
            return colors.TryGetValue(referencedKey, out Color referenced) ? referenced : null;
        }

        return Color.Parse(value);
    }
}
