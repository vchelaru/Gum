using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Reactive;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AvaloniaDataUi;
using AvaloniaDataUi.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Documents;
using FluentIcons.Avalonia;
using Gum.Avalonia.Plugins.TreeView;

namespace Gum.Avalonia.Themes;

/// <summary>
/// Styles that give the head's controls the WPF tool's look, drawn from the same palette brushes.
/// The control colors themselves come from <see cref="FrbThemeResources"/>, which points the Fluent
/// theme's resources at the palette; these styles cover what the WPF head restyles beyond color:
/// <list type="bullet">
/// <item>The main panel's tabs (<c>Gum/Themes/MainPanelControl.Styles.xaml</c>): headers at the body
/// font size, so they scale with the app zoom; subtle text; and the selected tab on Surface01 with
/// a 2px Primary rule along its top.</item>
/// <item>Property grid categories (<c>Frb.Styles.Defaults.xaml</c>): Contrast01 behind a category
/// with no header color, and the name in ThemeContrast.</item>
/// <item>The property grid's option buttons: a field-colored group whose chosen button has a
/// Primary outline rather than a fill.</item>
/// <item>Check boxes: the WPF template, a small outlined box instead of Fluent's 20px box on a 32px row.</item>
/// <item>Buttons: the WPF default <c>Button</c> style, bold text on a Primary fill, lighter when
/// hovered and darker when pressed; <see cref="FlatButtonClass"/> (the WPF head's borderless tool
/// buttons) and <see cref="IconButtonClass"/> (the WPF <c>IconButton</c>) opt out.</item>
/// <item>Menus, separators, scroll bars and combo box rows: the WPF metrics and colors on Fluent's
/// templates.</item>
/// </list>
/// </summary>
public static class GumChromeStyles
{
    /// <summary>The class the main panel puts on its tab regions.</summary>
    public const string MainTabsClass = "gumMainTabs";

    /// <summary>The class for a flat, outlined button, the WPF head's <c>IconButton</c> style.</summary>
    public const string IconButtonClass = "gumIconButton";

    /// <summary>The class for a borderless button that shows a fill only on hover, the WPF head's tool buttons.</summary>
    public const string FlatButtonClass = "gumFlatButton";

    /// <summary>The class for the Alignment tab's icon buttons, the WPF head's <c>AlignmentIconButton</c> style.</summary>
    public const string AlignmentButtonClass = "gumAlignmentButton";

    /// <summary>The class for a tree view whose rows keep the WPF 19px expander column rather than Fluent's 36px.</summary>
    public const string CompactTreeClass = "gumCompactTree";

    /// <summary>
    /// The class for a button whose content <em>is</em> the value being displayed rather than
    /// chrome around it - the Variables tab's color swatch, say. A disabled button turns grey so it
    /// reads as unavailable, which for these would render a value the variable does not hold, so they
    /// keep their enabled look when disabled.
    /// </summary>
    public const string ValuePreviewButtonClass = "gumValuePreviewButton";

    /// <summary>A converter that multiplies a font size, for text and icons sized off the app's base size.</summary>
    public static IValueConverter ScaleFontSize(double factor) => new FuncValueConverter<double, double>(size => size * factor);

    /// <summary>Creates the macOS-only styles. Add them after <see cref="Create"/>.</summary>
    public static Styles CreateMacOS() => new Styles
    {
        // Fluent stretches a text box's text area to the box's height and draws the line at its top;
        // the macOS font metrics leave that visibly high (#5013). Multi-line boxes keep their text at the top.
        new Style(selector => selector.OfType<TextBox>().Not(inner => inner.PropertyEquals(TextBox.AcceptsReturnProperty, true)))
        {
            Setters = { new Setter(TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center) },
        },
    };

    /// <summary>Creates the styles. Add them after the Fluent theme so they take precedence.</summary>
    public static Styles Create()
    {
        RegisterComboBoxColumnFollowsZoom();
        RegisterRadioButtonFollowsZoom();
        RegisterTreeViewItemFollowsZoom();
        return CreateStyles();
    }

    private static bool _treeViewItemRegistered;

    // Fluent writes the per-level indent (16, through a converter built from a StaticResource), the chevron's 12px
    // size and its margin into the template, so each tree item binds them to the scaled resources once its template
    // is applied. A compact tree keeps the WPF 19px expander column rather than Fluent's 36px (#4694).
    private static void RegisterTreeViewItemFollowsZoom()
    {
        if (_treeViewItemRegistered)
        {
            return;
        }
        _treeViewItemRegistered = true;
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<TreeViewItem>((item, e) =>
        {
            if (e.NameScope.Find<Control>("PART_Header") is { } header)
            {
                double indent = 16;
                void ApplyIndent() => header.Margin = new Thickness(item.Level * indent, 0, 0, 0);
                header.GetResourceObservable(FrbThemeResources.TreeIndentKey).Subscribe(new AnonymousObserver<object?>(value =>
                {
                    indent = value is double size ? size : 16;
                    ApplyIndent();
                }));
                item.GetObservable(TreeViewItem.LevelProperty).Subscribe(new AnonymousObserver<int>(_ => ApplyIndent()));
            }
            if (e.NameScope.Find<Control>("PART_ExpandCollapseChevronContainer") is { } container)
            {
                bool isCompact = item.FindAncestorOfType<TreeView>()?.Classes.Contains(CompactTreeClass) == true;
                container.Bind(Layoutable.MarginProperty, container.GetResourceObservable(
                    isCompact ? FrbThemeResources.CompactTreeChevronMarginKey : FrbThemeResources.TreeChevronMarginKey));
            }
            BindSize(e.NameScope.Find<Control>("PART_ExpandCollapseChevron"), FrbThemeResources.TreeChevronSizeKey);
        });
    }

    private static bool _radioButtonRegistered;

    // Fluent writes the radio ring (20), dot (8), row height (24), glyph column (20) and the content's left margin (8)
    // into the template itself, so each radio button binds them to the scaled resources once its template is applied.
    private static void RegisterRadioButtonFollowsZoom()
    {
        if (_radioButtonRegistered)
        {
            return;
        }
        _radioButtonRegistered = true;
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<RadioButton>((radio, e) =>
        {
            foreach (string name in new[] { "OuterEllipse", "CheckOuterEllipse" })
            {
                BindSize(e.NameScope.Find<Control>(name), FrbThemeResources.RadioGlyphSizeKey);
            }
            BindSize(e.NameScope.Find<Control>("CheckGlyph"), FrbThemeResources.RadioDotSizeKey);
            if (e.NameScope.Find<Control>("OuterEllipse") is { Parent: Grid row })
            {
                row.Bind(Layoutable.HeightProperty, row.GetResourceObservable(FrbThemeResources.RadioRowHeightKey));
                if (row.Parent is Grid root && root.ColumnDefinitions.Count == 2)
                {
                    root.ColumnDefinitions[0].Bind(ColumnDefinition.WidthProperty, root.GetResourceObservable(FrbThemeResources.RadioGlyphColumnKey));
                }
            }
            if (e.NameScope.Find<Control>("PART_ContentPresenter") is { } content)
            {
                content.Bind(Layoutable.MarginProperty, content.GetResourceObservable(FrbThemeResources.RadioContentMarginKey));
            }
        });
    }

    private static void BindSize(Control? part, string resourceKey)
    {
        if (part != null)
        {
            part.Bind(Layoutable.WidthProperty, part.GetResourceObservable(resourceKey));
            part.Bind(Layoutable.HeightProperty, part.GetResourceObservable(resourceKey));
        }
    }

    private static bool _comboBoxColumnRegistered;

    // Fluent writes the chevron's 12px size, its 10px margin and its 32px column into the template itself,
    // beyond the reach of a style, so each combo box binds them to the scaled resources once its template is applied.
    private static void RegisterComboBoxColumnFollowsZoom()
    {
        if (_comboBoxColumnRegistered)
        {
            return;
        }
        _comboBoxColumnRegistered = true;
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<ComboBox>((combo, e) =>
        {
            if (e.NameScope.Find<Control>("DropDownGlyph") is { Parent: Grid grid } glyph && grid.ColumnDefinitions.Count == 2)
            {
                glyph.Bind(Layoutable.WidthProperty, glyph.GetResourceObservable(FrbThemeResources.ComboBoxGlyphSizeKey));
                glyph.Bind(Layoutable.HeightProperty, glyph.GetResourceObservable(FrbThemeResources.ComboBoxGlyphSizeKey));
                glyph.Bind(Layoutable.MarginProperty, glyph.GetResourceObservable(FrbThemeResources.ComboBoxGlyphMarginKey));
                grid.ColumnDefinitions[1].Bind(ColumnDefinition.WidthProperty, grid.GetResourceObservable(FrbThemeResources.ComboBoxGlyphColumnKey));
            }
        });
    }

    private static Styles CreateStyles() => new Styles
    {
        new Style(selector => selector.Is<DataUiGrid>())
        {
            Setters =
            {
                new Setter(DataUiGrid.CategoryHeaderBackgroundProperty, Resource("Frb.Brushes.Contrast01")),
                new Setter(DataUiGrid.CategoryHeaderForegroundProperty, Resource("Frb.Brushes.ThemeContrast")),
                // As the WPF head's grids: no green or gray tint on default and mixed values.
                new Setter(DataUiGrid.OverridesIsDefaultStylingProperty, true),
            },
        },

        new Style(MainTabItem)
        {
            Setters =
            {
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<TabItem>(BuildMainTabItem)),
                new Setter(TemplatedControl.FontSizeProperty, new Binding(nameof(TabControl.FontSize))
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(TabControl) },
                }),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.Normal),
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground.Subtle")),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(6, OperatingSystem.IsMacOS() ? 4 : 1, 6, 3)),
                new Setter(Layoutable.MinHeightProperty, 0d),
                new Setter(Layoutable.MarginProperty, new Thickness(0)),
            },
        },
        new Style(selector => MainTabItem(selector).Class(":pointerover"))
        {
            Setters =
            {
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground")),
                new Setter(TemplatedControl.BackgroundProperty, Resource("Frb.Surface01")),
            },
        },
        new Style(selector => MainTabItem(selector).Class(":selected"))
        {
            Setters =
            {
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.ThemeContrast")),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.Medium),
                new Setter(TemplatedControl.BackgroundProperty, Resource("Frb.Surface01")),
                new Setter(TemplatedControl.BorderBrushProperty, Resource("Frb.Brushes.Primary")),
            },
        },

        // Check boxes use the WPF head's own template (Frb.Styles.Defaults.xaml); Fluent's writes a 20px
        // box on a 32px row into the template itself, beyond the reach of a style.
        new Style(selector => selector.OfType<CheckBox>())
        {
            Setters =
            {
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<CheckBox>(BuildCheckBox)),
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground")),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(0)),
                new Setter(Layoutable.MinHeightProperty, 0d),
            },
        },
        new Style(selector => selector.OfType<CheckBox>().Class(":disabled"))
        {
            Setters = { new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground.Disabled")) },
        },
        new Style(selector => selector.OfType<CheckBox>().Template().OfType<Border>().Name("PART_Box"))
        {
            Setters =
            {
                new Setter(Border.BackgroundProperty, Brushes.Transparent),
                new Setter(Border.BorderBrushProperty, new Binding(nameof(TemplatedControl.Foreground))
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent),
                }),
            },
        },
        new Style(selector => selector.OfType<CheckBox>().Class(":pointerover").Template().OfType<Border>().Name("PART_Box"))
        {
            Setters =
            {
                new Setter(Border.BackgroundProperty, Resource("Frb.Brushes.Primary.Transparent")),
                new Setter(Border.BorderBrushProperty, Resource("Frb.Brushes.Primary")),
            },
        },

        new Style(selector => selector.OfType<Border>().Class(ToggleButtonOptionDisplay.OptionGroupClass))
        {
            Setters =
            {
                new Setter(Border.BackgroundProperty, Resource("Frb.Brushes.Field.Background")),
                new Setter(Border.BorderBrushProperty, Resource("Frb.Brushes.Border.Secondary")),
                new Setter(Border.BorderThicknessProperty, new Thickness(1)),
                new Setter(Border.CornerRadiusProperty, new CornerRadius(2)),
                new Setter(Decorator.PaddingProperty, new Thickness(1)),
            },
        },
        new Style(selector => selector.OfType<ToggleButton>().Class(ToggleButtonOptionDisplay.OptionClass))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground")),
            },
        },
        ButtonPart<ToggleButton>(ToggleButtonOptionDisplay.OptionClass, new[] { ":pointerover" }, Resource("Frb.Brushes.Surface.Fill"), Resource("Frb.Brushes.Border.Secondary")),
        ButtonPart<ToggleButton>(ToggleButtonOptionDisplay.OptionClass, new[] { ":pressed" }, Resource("Frb.Brushes.Surface.Fill"), Resource("Frb.Brushes.Border.Secondary")),
        ButtonPart<ToggleButton>(ToggleButtonOptionDisplay.OptionClass, new[] { ":checked" }, Brushes.Transparent, Resource("Frb.Brushes.Primary")),
        ButtonPart<ToggleButton>(ToggleButtonOptionDisplay.OptionClass, new[] { ":checked", ":pointerover" }, Resource("Frb.Brushes.Surface.Fill"), Resource("Frb.Brushes.Primary")),

        // The WPF default Button (Frb.Styles.Defaults.xaml): a bold Primary fill, lighter when hovered,
        // darker when pressed, grey when disabled. Declared before the flat and icon classes, which
        // override it.
        new Style(selector => selector.OfType<Button>())
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Resource("Frb.Brushes.Primary")),
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Primary.Contrast")),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(2)),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.Bold),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(4, 2, 4, 3)),
                // WPF centers a button's content; Fluent stretches it, which left-aligns a short
                // label in a button wider than its text (a dialog's OK beside Cancel).
                new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center),
                new Setter(ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center),
            },
        },
        ButtonPart<Button>(null, new[] { ":pointerover" }, Resource("Frb.Brushes.Primary.Light"), Brushes.Transparent, Resource("Frb.Brushes.Primary.Contrast")),
        ButtonPart<Button>(null, new[] { ":pressed" }, Resource("Frb.Brushes.Primary.Dark"), Brushes.Transparent, Resource("Frb.Brushes.Primary.Contrast")),
        // A Primary fill reads as clickable even dimmed, so a disabled button is a neutral grey with muted text.
        ButtonPart<Button>(null, new[] { ":disabled" }, Resource("Frb.Brushes.Contrast01"), Brushes.Transparent, Resource("Frb.Brushes.Foreground.Disabled")),
        ButtonPart<Button>(ValuePreviewButtonClass, new[] { ":disabled" }, Resource("Frb.Brushes.Primary"), Brushes.Transparent, Resource("Frb.Brushes.Primary.Contrast")),

        new Style(selector => selector.OfType<Button>().Class(IconButtonClass))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderBrushProperty, Resource("Frb.Brushes.Border.Secondary")),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground")),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.Normal),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(4, 2, 4, 3)),
            },
        },
        ButtonPart<Button>(IconButtonClass, new[] { ":pointerover" }, Resource("Frb.Brushes.Surface.Fill"), Resource("Frb.Brushes.Border.Secondary")),
        ButtonPart<Button>(IconButtonClass, new[] { ":pressed" }, Resource("Frb.Brushes.Surface.Fill"), Resource("Frb.Brushes.Primary")),
        ButtonPart<Button>(IconButtonClass, new[] { ":disabled" }, Brushes.Transparent, Resource("Frb.Brushes.Border.Secondary"), Resource("Frb.Brushes.Foreground.Disabled")),

        new Style(selector => selector.OfType<Button>().Class(FlatButtonClass))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground")),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.Normal),
            },
        },
        ButtonPart<Button>(FlatButtonClass, new[] { ":pointerover" }, Resource("Frb.Brushes.Surface.Fill"), Brushes.Transparent),
        ButtonPart<Button>(FlatButtonClass, new[] { ":pressed" }, Resource("Frb.Brushes.Surface.Fill"), Brushes.Transparent),
        ButtonPart<Button>(FlatButtonClass, new[] { ":disabled" }, Brushes.Transparent, Brushes.Transparent, Resource("Frb.Brushes.Foreground.Disabled")),

        // The Alignment tab's buttons (Frb.Buttons.xaml AlignmentIconButton): a rounded Contrast.Subtle
        // tile that fills with Contrast01 under the pointer; the icon takes the text color.
        new Style(selector => selector.OfType<Button>().Class(AlignmentButtonClass))
        {
            Setters =
            {
                new Setter(TemplatedControl.BackgroundProperty, Resource("Frb.Brushes.Contrast.Subtle")),
                new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(4)),
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground")),
                new Setter(TemplatedControl.FontWeightProperty, FontWeight.Normal),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(4)),
                new Setter(Layoutable.MarginProperty, new Thickness(2)),
            },
        },
        ButtonPart<Button>(AlignmentButtonClass, new[] { ":pointerover" }, Resource("Frb.Brushes.Contrast01"), Brushes.Transparent),
        ButtonPart<Button>(AlignmentButtonClass, new[] { ":pressed" }, Resource("Frb.Brushes.Contrast01"), Brushes.Transparent),
        ButtonPart<Button>(AlignmentButtonClass, new[] { ":disabled" }, Resource("Frb.Brushes.Contrast.Subtle"), Brushes.Transparent, Resource("Frb.Brushes.Foreground.Disabled")),

        // The main panel's tab content sits flush with its region, as in the WPF MainPanelControl,
        // on Surface01 while the strip around the headers shows the window background.
        new Style(selector => selector.OfType<TabControl>().Class(MainTabsClass))
        {
            Setters = { new Setter(TemplatedControl.PaddingProperty, new Thickness(0)) },
        },
        new Style(selector => selector.OfType<TabControl>().Class(MainTabsClass).Template().OfType<ContentPresenter>().Name("PART_SelectedContentHost"))
        {
            Setters = { new Setter(ContentPresenter.BackgroundProperty, Resource("Frb.Surface01")) },
        },
        // Fluent's template leaves 2px under the headers, which the strip shows through.
        new Style(selector => selector.OfType<TabControl>().Class(MainTabsClass).Template().OfType<ItemsPresenter>().Name("PART_ItemsPresenter"))
        {
            Setters = { new Setter(Layoutable.MarginProperty, new Thickness(0)) },
        },

        // Menus (Frb.Styles.Defaults.xaml Menu, MenuItem, ContextMenu, Separator): compact rows in
        // the body font; a hovered row washed with Primary; the open top-level item joined to its
        // drop-down by a Primary outline. The drop-down surfaces themselves come from the
        // MenuFlyout* resources in FrbThemeResources.
        new Style(selector => selector.OfType<Menu>())
        {
            Setters =
            {
                new Setter(Layoutable.HeightProperty, double.NaN),
                new Setter(Layoutable.MinHeightProperty, 0d),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(0)),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
            },
        },
        new Style(selector => selector.OfType<MenuItem>())
        {
            Setters =
            {
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground")),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
                new Setter(Layoutable.MinHeightProperty, 0d),
            },
        },
        new Style(selector => selector.OfType<MenuItem>().Class(":disabled"))
        {
            Setters = { new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground.Disabled")) },
        },
        // Menu bar headers: 6px beside the text, as the WPF top-level items.
        new Style(MenuBarItem)
        {
            Setters = { new Setter(TemplatedControl.PaddingProperty, new Thickness(6, 3)) },
        },
        DropDownItemStyles(MenuDropDownItem),
        DropDownItemStyles(ContextMenuItem),
        DropDownItemStyles(MenuFlyoutItem),
        MenuItemRoot(MenuBarItem, new[] { ":selected" }, Resource("Frb.Brushes.Contrast01"), Brushes.Transparent, new Thickness(0)),
        MenuItemRoot(MenuBarItem, new[] { ":open" }, Resource("Frb.Surface01"), Resource("Frb.Brushes.Primary"), new Thickness(1, 1, 1, 0)),
        new Style(selector => selector.OfType<ContextMenu>())
        {
            Setters =
            {
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground")),
                new Setter(TemplatedControl.BackgroundProperty, Resource("Frb.Surface01")),
                new Setter(TemplatedControl.BorderBrushProperty, Resource("Frb.Brushes.Primary")),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(2)),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(4)),
            },
        },
        new Style(selector => selector.OfType<Separator>())
        {
            Setters =
            {
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<Separator>((separator, _) =>
                    new Border { [!Border.BackgroundProperty] = separator[!TemplatedControl.BackgroundProperty] })),
                new Setter(TemplatedControl.BackgroundProperty, Resource("Frb.Brushes.Primary")),
                new Setter(Layoutable.HeightProperty, 1d),
                new Setter(Layoutable.MinHeightProperty, 0d),
                new Setter(Layoutable.MarginProperty, new Thickness(4, 2)),
            },
        },

        // Scroll bars (Frb.Styles.Defaults.xaml ScrollBar): 8px wide, always shown, no line buttons,
        // a rounded thumb.
        // The viewer's own setting decides whether content is laid out under the bar; the bar's
        // only decides whether it collapses. Both off: rows end beside the bar, as in WPF.
        new Style(selector => selector.OfType<ScrollViewer>())
        {
            Setters = { new Setter(ScrollViewer.AllowAutoHideProperty, false) },
        },
        // A text box's inner viewer takes its setting from the box's attached property through a
        // template binding, which outranks the viewer style above, so set it on the box too (#5669).
        new Style(selector => selector.OfType<TextBox>())
        {
            Setters = { new Setter(ScrollViewer.AllowAutoHideProperty, false) },
        },
        new Style(selector => selector.OfType<ScrollBar>())
        {
            Setters = { new Setter(ScrollBar.AllowAutoHideProperty, false) },
        },
        new Style(selector => selector.OfType<ScrollBar>().Class(":vertical"))
        {
            Setters = { new Setter(Layoutable.WidthProperty, 8d), new Setter(Layoutable.MinWidthProperty, 0d) },
        },
        new Style(selector => selector.OfType<ScrollBar>().Class(":horizontal"))
        {
            Setters = { new Setter(Layoutable.HeightProperty, 8d), new Setter(Layoutable.MinHeightProperty, 0d) },
        },
        ScrollBarPart("PART_LineUpButton"),
        ScrollBarPart("PART_LineDownButton"),
        ScrollBarPart("PART_LineLeftButton"),
        ScrollBarPart("PART_LineRightButton"),
        new Style(selector => selector.OfType<ScrollBar>().Template().OfType<Thumb>())
        {
            Setters =
            {
                new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<Thumb>((thumb, _) =>
                    new Border { CornerRadius = new CornerRadius(4), [!Border.BackgroundProperty] = thumb[!TemplatedControl.BackgroundProperty] })),
            },
        },

        // Combo box drop-down rows (Frb.Styles.Defaults.xaml ComboBoxItem): tight padding, filled
        // with Primary on hover, the chosen row outlined in Primary.
        new Style(selector => selector.OfType<ComboBoxItem>())
        {
            Setters =
            {
                new Setter(TemplatedControl.PaddingProperty, new Thickness(3, 2)),
                new Setter(Layoutable.MinHeightProperty, 0d),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
                new Setter(TemplatedControl.ForegroundProperty, Resource("Frb.Brushes.Foreground")),
            },
        },
        // An editable combo box's text sits vertically centered, not at the top of a field that is taller than it.
        new Style(selector => selector.OfType<ComboBox>().Template().OfType<TextBox>().Name("PART_EditableTextBox"))
        {
            Setters = { new Setter(TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center) },
        },
        ButtonPart<ComboBoxItem>(null, new[] { ":pointerover" }, Resource("Frb.Brushes.Primary"), Resource("Frb.Brushes.Primary")),
        ButtonPart<ComboBoxItem>(null, new[] { ":selected" }, Brushes.Transparent, Resource("Frb.Brushes.Primary")),
        ButtonPart<ComboBoxItem>(null, new[] { ":selected", ":pointerover" }, Resource("Frb.Brushes.Primary"), Resource("Frb.Brushes.Primary")),
        ChromeIconInkStyles(),
    };

    // Chrome icons (GumIcons, Fluent glyphs and menu icons drawn with tree artwork) draw in the muted ink
    // and go up to the text color on a highlighted menu item or button. An icon with its own color (a
    // warning, a tree row icon's tint) sets it locally, which a
    // style does not override. A menu item's icon is its logical child; a descendant selector would
    // also light up every icon in the item's open submenu.
    private static Styles ChromeIconInkStyles()
    {
        Styles styles = new Styles();
        foreach (Func<Selector?, Selector> icon in new Func<Selector?, Selector>[]
        {
            s => s.Is<GumIcon>(),
            s => s.Is<Plugins.StateAnimation.EasingCurveIcon>(),
            s => s.Is<FluentIcon>(),
            s => s.OfType<Rectangle>().Class(Shell.AvaloniaContextMenus.TreeArtworkIconClass),
        })
        {
            styles.Add(IconInk(selector => icon(selector), ChromeIconInk.MutedKey));
            foreach (string state in new[] { ":pointerover", ":pressed" })
            {
                styles.Add(IconInk(selector => icon(selector.Is<Button>().Class(state).Descendant()), ChromeIconInk.Key));
            }
            styles.Add(IconInk(selector => icon(selector.Is<ToggleButton>().Class(":checked").Descendant()), ChromeIconInk.Key));
            styles.Add(IconInk(selector => icon(selector.Is<ListBoxItem>().Class(":selected").Descendant()), ChromeIconInk.Key));
            styles.Add(IconInk(selector => icon(selector.Is<TreeViewItem>().Class(":selected").Descendant()), ChromeIconInk.Key));
            // A selected row's child rows are its logical descendants too; they stay muted.
            styles.Add(IconInk(selector => icon(selector.Is<TreeViewItem>().Class(":selected").Descendant()
                .Is<TreeViewItem>().Not(item => item.Class(":selected")).Descendant()), ChromeIconInk.MutedKey));
            // A Primary-filled button (the default Button style; the icon, flat and alignment classes are
            // transparent) draws its icon in the button's own foreground, in every state. After the state rules, so it wins.
            styles.Add(new Style(selector => icon(selector.OfType<Button>()
                .Not(button => button.Class(IconButtonClass))
                .Not(button => button.Class(FlatButtonClass))
                .Not(button => button.Class(AlignmentButtonClass))
                .Descendant()))
            {
                Setters =
                {
                    new Setter(TextElement.ForegroundProperty, new Binding(nameof(TemplatedControl.Foreground))
                    {
                        RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(Button) },
                    }),
                },
            });
            // A menu is a logical descendant of the control it opens from (a Primary button's flyout, a
            // selected row's right-click menu), so the rules above reach its icons; the menu item's own
            // state decides instead. After them, so it wins; the :not(:selected) condition makes the muted
            // rule a triggered style, which a plain style would lose to the triggered rules above.
            styles.Add(IconInk(selector => icon(selector.OfType<MenuItem>().Not(item => item.Class(":selected")).Child()), ChromeIconInk.MutedKey));
            styles.Add(IconInk(selector => icon(selector.OfType<MenuItem>().Class(":selected").Child()), ChromeIconInk.Key));
            // An icon inside any disabled control is itself :disabled (IsEffectivelyEnabled), and dims like
            // the label beside it. Last, so it beats every rule above.
            styles.Add(IconInk(selector => icon(selector).Class(":disabled"), "Frb.Brushes.Foreground.Disabled"));
        }
        return styles;
    }

    private static Style IconInk(Func<Selector?, Selector> selector, string brushKey) =>
        new Style(selector) { Setters = { new Setter(TextElement.ForegroundProperty, Resource(brushKey)) } };

    // A menu item's row background and outline in the given states (the Fluent template's
    // PART_LayoutRoot, which Fluent's own state styles color).
    // Avalonia has no :toplevel pseudo-class (MenuItem.IsTopLevel is "Parent is Menu"), so the two
    // kinds of item are told apart by structure: a Menu's child is a bar header, a MenuItem's or a
    // ContextMenu's descendant is a drop-down row.
    private static Selector MenuBarItem(Selector? selector) => selector.OfType<Menu>().Child().OfType<MenuItem>();

    private static Selector MenuDropDownItem(Selector? selector) => selector.OfType<MenuItem>().Descendant().OfType<MenuItem>();

    private static Selector ContextMenuItem(Selector? selector) => selector.OfType<ContextMenu>().Descendant().OfType<MenuItem>();

    // A MenuFlyout (a button's drop-down menu) shows its items in a MenuFlyoutPresenter, not a ContextMenu.
    private static Selector MenuFlyoutItem(Selector? selector) => selector.OfType<MenuFlyoutPresenter>().Descendant().OfType<MenuItem>();

    // The WPF SubmenuItemTemplate's check: a 13px box in the text color, crossed when checked.
    private static Control CheckGlyph(bool checkedMark)
    {
        BindingBase foreground = new Binding(nameof(MenuItem.Foreground))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(MenuItem) },
        };
        Border box = new Border
        {
            Width = 13,
            Height = 13,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            [!Border.BorderBrushProperty] = foreground,
        };
        AvaloniaTreeIcons.FollowBaseFontSize(box, 13);
        if (checkedMark)
        {
            box.Child = new global::Avalonia.Controls.Shapes.Path
            {
                Width = 7,
                Height = 7,
                Data = Geometry.Parse("M 0 0 L 7 7 M 0 7 L 7 0"),
                StrokeThickness = 2,
                Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                [!global::Avalonia.Controls.Shapes.Shape.StrokeProperty] = foreground,
            };
            AvaloniaTreeIcons.FollowBaseFontSize((Control)box.Child, 7);
        }
        return box;
    }

    // The WPF drop-down row (SubmenuItemTemplate) for one structural kind of item. An Or selector
    // does not reach into template parts, so the styles are built once per kind.
    private static Styles DropDownItemStyles(Func<Selector?, Selector> kind) => new Styles
    {
        // Rows have no padding of their own in WPF: the icon column is the gutter.
        new Style(selector => kind(selector))
        {
            Setters = { new Setter(TemplatedControl.PaddingProperty, new Thickness(0, 2)) },
        },
        // WPF draws a checkable item's box in the icon column; Fluent adds a second shared column
        // that appears once any item is checked and pushes every row right. Hide Fluent's and put
        // the WPF box (an X when checked) in the icon column instead.
        new Style(selector => kind(selector).Class(":toggle").Template().Is<Control>().Name("PART_ToggleIconPresenter"))
        {
            Setters = { new Setter(Visual.IsVisibleProperty, false) },
        },
        new Style(selector => kind(selector).Class(":toggle").Template().Is<ContentControl>().Name("PART_IconPresenter"))
        {
            Setters = { new Setter(ContentControl.ContentProperty, new FuncTemplate<Control>(() => CheckGlyph(checkedMark: false))) },
        },
        new Style(selector => kind(selector).Class(":toggle").Class(":checked").Template().Is<ContentControl>().Name("PART_IconPresenter"))
        {
            Setters = { new Setter(ContentControl.ContentProperty, new FuncTemplate<Control>(() => CheckGlyph(checkedMark: true))) },
        },
        // WPF's SubmenuItemTemplate keeps its 16px icon column whether or not the item has an icon,
        // so every header starts 28px in; Fluent collapses the presenter when there is no icon.
        // The template sets IsVisible and a fixed 16px size itself, which outrank a plain style; the
        // :icon and :not(:icon) conditions make these triggered styles, which outrank the template.
        // The column follows the base font size, so icons grow with the menu text.
        new Style(selector => kind(selector).Not(item => item.Class(":icon")).Template().Is<Control>().Name("PART_IconPresenter"))
        {
            Setters =
            {
                new Setter(Visual.IsVisibleProperty, true),
                new Setter(Layoutable.WidthProperty, Resource(FrbThemeResources.MenuIconSizeKey)),
                new Setter(Layoutable.HeightProperty, Resource(FrbThemeResources.MenuIconSizeKey)),
            },
        },
        new Style(selector => kind(selector).Class(":icon").Template().Is<Control>().Name("PART_IconPresenter"))
        {
            Setters =
            {
                new Setter(Layoutable.WidthProperty, Resource(FrbThemeResources.MenuIconSizeKey)),
                new Setter(Layoutable.HeightProperty, Resource(FrbThemeResources.MenuIconSizeKey)),
            },
        },
        MenuItemRoot(kind, new[] { ":selected" }, Resource("Frb.Brushes.Primary.Transparent"), Brushes.Transparent, new Thickness(0)),
    };

    private static Style MenuItemRoot(Func<Selector?, Selector> kind, string[] states, object background, object borderBrush, Thickness borderThickness) =>
        new Style(selector =>
        {
            Selector item = kind(selector);
            foreach (string state in states)
            {
                item = item.Class(state);
            }
            return item.Template().OfType<Border>().Name("PART_LayoutRoot");
        })
        {
            Setters =
            {
                new Setter(Border.BackgroundProperty, background),
                new Setter(Border.BorderBrushProperty, borderBrush),
                new Setter(Border.BorderThicknessProperty, borderThickness),
            },
        };

    // Hides one of the Fluent scroll bar's line buttons.
    private static Style ScrollBarPart(string name) =>
        new Style(selector => selector.OfType<ScrollBar>().Template().OfType<RepeatButton>().Name(name))
        {
            Setters = { new Setter(Visual.IsVisibleProperty, false) },
        };

    // The tab control's own items only, so a plugin view's nested tab control keeps its look.
    private static Selector MainTabItem(Selector? selector) =>
        selector.OfType<TabControl>().Class(MainTabsClass).Child().OfType<TabItem>();

    // A button's presenter colors in the given states. The Fluent theme colors the same template
    // part in its own state styles, which these outrank.
    private static Style ButtonPart<TButton>(string? buttonClass, string[] states, object background, object borderBrush, object? foreground = null)
        where TButton : Control =>
        new Style(selector =>
        {
            Selector button = buttonClass == null ? selector.OfType<TButton>() : selector.OfType<TButton>().Class(buttonClass);
            foreach (string state in states)
            {
                button = button.Class(state);
            }
            return button.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");
        })
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, background),
                new Setter(ContentPresenter.BorderBrushProperty, borderBrush),
                new Setter(ContentPresenter.ForegroundProperty, foreground ?? Resource("Frb.Brushes.Foreground")),
            },
        };

    private static Control BuildMainTabItem(TabItem item, INameScope scope)
    {
        ContentPresenter header = new ContentPresenter
        {
            Name = "PART_ContentPresenter",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            [!ContentPresenter.ContentProperty] = item[!HeaderedContentControl.HeaderProperty],
            [!ContentPresenter.ContentTemplateProperty] = item[!HeaderedContentControl.HeaderTemplateProperty],
        };
        header.RegisterInNameScope(scope);

        return new Border
        {
            BorderThickness = new Thickness(0, 2, 0, 0),
            [!Border.BackgroundProperty] = item[!TemplatedControl.BackgroundProperty],
            [!Border.BorderBrushProperty] = item[!TemplatedControl.BorderBrushProperty],
            [!Decorator.PaddingProperty] = item[!TemplatedControl.PaddingProperty],
            Child = header,
        };
    }

    private static readonly Geometry CheckMark = Geometry.Parse("M 1 4 L 3 7 L 8 1");
    private static readonly IValueConverter IsTrue = new FuncValueConverter<bool?, bool>(value => value == true);
    private static readonly IValueConverter IsNull = new FuncValueConverter<bool?, bool>(value => value == null);

    // A box the size of the text, outlined in the text color, with a stroked check mark (or a small
    // square when mixed), and the content to its right.
    private static Control BuildCheckBox(CheckBox checkBox, INameScope scope)
    {
        Border box = new Border
        {
            Name = "PART_Box",
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(1),
            VerticalAlignment = VerticalAlignment.Center,
            [!Layoutable.WidthProperty] = checkBox[!TemplatedControl.FontSizeProperty],
            [!Layoutable.HeightProperty] = checkBox[!TemplatedControl.FontSizeProperty],
        };
        box.RegisterInNameScope(scope);

        Path check = new Path
        {
            Name = "PART_Check",
            Data = CheckMark,
            StrokeThickness = 2,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = FollowsFontSize(checkBox),
            [!Shape.StrokeProperty] = checkBox[!TemplatedControl.ForegroundProperty],
        };
        check.Bind(Visual.IsVisibleProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = checkBox, Converter = IsTrue });

        Border mixed = new Border
        {
            Name = "PART_Mixed",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            [!Border.BackgroundProperty] = checkBox[!TemplatedControl.ForegroundProperty],
        };
        mixed.Bind(Layoutable.WidthProperty, FontSizeTimes(checkBox, 0.5));
        mixed.Bind(Layoutable.HeightProperty, FontSizeTimes(checkBox, 0.5));
        mixed.Bind(Visual.IsVisibleProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = checkBox, Converter = IsNull });

        ContentPresenter content = new ContentPresenter
        {
            Name = "PART_ContentPresenter",
            VerticalAlignment = VerticalAlignment.Center,
            [!Layoutable.MarginProperty] = new Binding(nameof(TemplatedControl.FontSize)) { Source = checkBox, Converter = new FuncValueConverter<double, Thickness>(size => new Thickness(size / 3, 0, 0, 0)) },
            [!ContentPresenter.ContentProperty] = checkBox[!ContentControl.ContentProperty],
            [!ContentPresenter.ContentTemplateProperty] = checkBox[!ContentControl.ContentTemplateProperty],
        };
        content.RegisterInNameScope(scope);
        Grid.SetColumn(content, 1);

        Grid root = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            [!Panel.BackgroundProperty] = checkBox[!TemplatedControl.BackgroundProperty],
        };
        root.Children.Add(box);
        root.Children.Add(check);
        root.Children.Add(mixed);
        root.Children.Add(content);
        return root;
    }

    // The check box is drawn for the default 12 and scales with its font size (the box itself is one font size square).
    private static readonly IValueConverter FontSizeToScale = new FuncValueConverter<double, double>(size => size / FrbThemeResources.DefaultBaseFontSize);

    private static ScaleTransform FollowsFontSize(Control source)
    {
        ScaleTransform transform = new ScaleTransform();
        BindingBase scale = new Binding(nameof(TemplatedControl.FontSize)) { Source = source, Converter = FontSizeToScale };
        transform.Bind(ScaleTransform.ScaleXProperty, scale);
        transform.Bind(ScaleTransform.ScaleYProperty, scale);
        return transform;
    }

    private static BindingBase FontSizeTimes(Control source, double factor) =>
        new Binding(nameof(TemplatedControl.FontSize)) { Source = source, Converter = new FuncValueConverter<double, double>(size => size * factor) };
    private static BindingBase Resource(string key) => new DynamicResourceExtension(key);
}
