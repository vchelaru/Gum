using System.IO;
using System.Reflection;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Forms.Controls.Games;
using Gum.Forms.DefaultVisuals.V3;
#if !RAYLIB && !SKIA
using Microsoft.Xna.Framework.Graphics;
#endif
using V3 = Gum.Forms.DefaultVisuals.V3;

namespace Gum.Themes.Mainframe;

/// <summary>
/// Entry point for the Mainframe theme. Call <see cref="Apply()"/> once after initializing Gum, before creating controls.
/// </summary>
public static class MainframeTheme
{
    // To bundle another font, replace the TTF and its license in Content/Fonts and change these two names. The projects
    // embed whatever TTF is in that folder.
    internal const string BundledFontFamily = "Share Tech Mono";
    private const string BundledFontFile = "ShareTechMono-Regular.ttf";

    /// <summary>
    /// Registers the bundled font, sets the shared V3 styling, and makes the theme's visuals the defaults for new Forms
    /// controls.
    /// </summary>
    public static void Apply()
    {
        ThemePlatform.WireInMemoryFontCreator();
        ThemeShapePlatform.InitializeShapeRenderer();
        RegisterBundledFont();
        ConfigureStyling();
        RegisterVisuals();
    }

#if !RAYLIB && !SKIA
    /// <summary>
    /// Same as <see cref="Apply()"/>, matching the other themes. The graphics device comes from Gum, so the argument is
    /// ignored.
    /// </summary>
    public static void Apply(GraphicsDevice graphicsDevice) => Apply();
#endif

    private static void RegisterBundledFont()
    {
        // The font has a single weight, so bold and italic requests get the regular face.
        foreach (string? style in new[] { null, "Bold", "Italic", "BoldItalic" })
        {
            RegisterEmbeddedFont(BundledFontFamily, BundledFontFile, style);
        }
    }

    private static void RegisterEmbeddedFont(string family, string fileName, string? style)
    {
        // Each backend's project embeds the font under its own assembly name.
        Assembly assembly = typeof(MainframeTheme).Assembly;
        string resourceName = $"{assembly.GetName().Name}.Content.Fonts.{fileName}";

        using Stream? stream = assembly.GetManifestResourceStream(resourceName);
        if (stream == null)
        {
            throw new FileNotFoundException(
                $"Embedded font resource '{resourceName}' not found. " +
                "Verify the .ttf is included as <EmbeddedResource> in the theme csproj.");
        }

        using MemoryStream buffer = new MemoryStream();
        stream.CopyTo(buffer);
        ThemePlatform.RegisterFont(family, buffer.ToArray(), style);
    }

    // Internal so tests can run it without Apply, which needs a graphics device.
    internal static void ConfigureStyling()
    {
        Styling styling = Styling.ActiveStyle;
        MainframeText text = MainframeStyling.ActiveStyle.Text;
        ThemeTextStyles.ApplyLadder(styling.Text, text.FontFamily, text.FontSize,
            headingFont: text.FontFamily, titleFont: text.FontFamily);

        // Label keeps its stock visual, which reads these.
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        styling.Colors.TextPrimary = colors.TextPrimary;
        styling.Colors.TextMuted = colors.TextMuted;
        styling.Colors.Primary = colors.Primary;
        styling.Colors.Accent = colors.Accent;
    }

    internal static void RegisterVisuals()
    {
        MenuItem.DefaultSubmenuPopupTemplate = new VisualTemplate(() =>
        {
            ScrollViewerVisual visual = new ScrollViewerVisual(fullInstantiation: true, tryCreateFormsObject: false);
            visual.HasEvents = true;
            visual.MakeSizedToChildren();
            return visual;
        });

        FrameworkElement.DefaultFormsTemplates[typeof(Button)] =
            new VisualTemplate((_, c) => new ButtonVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(Thumb)] =
            new VisualTemplate((_, c) => new ThumbVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(TextBox)] =
            new VisualTemplate((_, c) => new TextBoxVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(PasswordBox)] =
            new VisualTemplate((_, c) => new PasswordBoxVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(Slider)] =
            new VisualTemplate((_, c) => new SliderVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(ProgressBar)] =
            new VisualTemplate((_, c) => new ProgressBarVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(CheckBox)] =
            new VisualTemplate((_, c) => new CheckBoxVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(RadioButton)] =
            new VisualTemplate((_, c) => new RadioButtonVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(ToggleButton)] =
            new VisualTemplate((_, c) => new ToggleButtonVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(ComboBox)] =
            new VisualTemplate((_, c) => new ComboBoxVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(ListBox)] =
            new VisualTemplate((_, c) => new ListBoxVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(ListBoxItem)] =
            new VisualTemplate((_, c) => new ListBoxItemVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(ScrollBar)] =
            new VisualTemplate((_, c) => new ScrollBarVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(ScrollViewer)] =
            new VisualTemplate((_, c) => new ScrollViewerVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(ItemsControl)] =
            new VisualTemplate((_, c) => new ItemsControlVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(Menu)] =
            new VisualTemplate((_, c) => new MenuVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(MenuItem)] =
            new VisualTemplate((_, c) => new MenuItemVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(Window)] =
            new VisualTemplate((_, c) => new WindowVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(Splitter)] =
            new VisualTemplate((_, c) => new SplitterVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(Tooltip)] =
            new VisualTemplate((_, c) => new TooltipVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(TabControl)] =
            new VisualTemplate((_, c) => new TabControlVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(TabItem)] =
            new VisualTemplate((_, c) => new TabItemVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(DialogBox)] =
            new VisualTemplate((_, c) => new DialogBoxVisual(tryCreateFormsObject: c));

        // Nothing to restyle. Registered so that switching from another theme replaces its visuals.
        FrameworkElement.DefaultFormsTemplates[typeof(Label)] =
            new VisualTemplate((_, c) => new V3.LabelVisual(tryCreateFormsObject: c));
        FrameworkElement.DefaultFormsTemplates[typeof(TabPage)] =
            new VisualTemplate((_, c) => new V3.TabPageVisual(tryCreateFormsObject: c));
    }
}
