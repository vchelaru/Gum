#pragma warning disable CS0618, GUM001 // Default visuals intentionally use deprecated MonoGameGum.GueDeriving shim types for backward compatibility until V1/V2/V3 visuals are retired. See issue #2715.
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Wireframe;
#if XNALIKE
using Microsoft.Xna.Framework;
using MonoGameGum.GueDeriving;
#else
using Gum.GueDeriving;
#endif
using RenderingLibrary.Graphics;
#if SKIA
using Color = SkiaSharp.SKColor;
#endif

namespace Gum.Forms.DefaultVisuals.V3;

/// <summary>
/// Default V3 visual for a TabItem: a background sized to its header text. The selected tab shows the
/// primary color.
/// </summary>
public class TabItemVisual : InteractiveGue
{
    /// <summary>The tab's background, colored by the TabItemCategory states.</summary>
    public NineSliceRuntime Background { get; private set; }

    /// <summary>The header text.</summary>
    public TextRuntime TextInstance { get; private set; }

    /// <summary>The bar under the tab shown while it has focus, matching the V3 Button and RadioButton.</summary>
    public NineSliceRuntime FocusedIndicator { get; private set; }

    /// <summary>
    /// The TabItemCategory states. The TabItem sets the interaction states (On is the selected tab,
    /// Off an unselected one); Selected and Unselected remain for visuals that only define those.
    /// </summary>
    public class TabItemCategoryStates
    {
        public StateSave Selected { get; set; } = new StateSave() { Name = FrameworkElement.SelectedStateName };
        public StateSave Unselected { get; set; } = new StateSave() { Name = "Unselected" };
        public StateSave EnabledOn { get; set; } = new StateSave() { Name = nameof(EnabledOn) };
        public StateSave EnabledOff { get; set; } = new StateSave() { Name = nameof(EnabledOff) };
        public StateSave HighlightedOn { get; set; } = new StateSave() { Name = nameof(HighlightedOn) };
        public StateSave HighlightedOff { get; set; } = new StateSave() { Name = nameof(HighlightedOff) };
        public StateSave PushedOn { get; set; } = new StateSave() { Name = nameof(PushedOn) };
        public StateSave PushedOff { get; set; } = new StateSave() { Name = nameof(PushedOff) };
        public StateSave DisabledOn { get; set; } = new StateSave() { Name = nameof(DisabledOn) };
        public StateSave DisabledOff { get; set; } = new StateSave() { Name = nameof(DisabledOff) };
        public StateSave FocusedOn { get; set; } = new StateSave() { Name = nameof(FocusedOn) };
        public StateSave FocusedOff { get; set; } = new StateSave() { Name = nameof(FocusedOff) };
        public StateSave HighlightedFocusedOn { get; set; } = new StateSave() { Name = nameof(HighlightedFocusedOn) };
        public StateSave HighlightedFocusedOff { get; set; } = new StateSave() { Name = nameof(HighlightedFocusedOff) };
        public StateSave DisabledFocusedOn { get; set; } = new StateSave() { Name = nameof(DisabledFocusedOn) };
        public StateSave DisabledFocusedOff { get; set; } = new StateSave() { Name = nameof(DisabledFocusedOff) };
    }

    /// <summary>This visual's category states, typed by name. Hides the untyped States dictionary on GraphicalUiElement.</summary>
    public new TabItemCategoryStates States;

    /// <summary>The state category the TabItem sets.</summary>
    public StateSaveCategory TabItemCategory { get; private set; }

    /// <summary>The background color of the selected tab.</summary>
    public Color SelectedBackgroundColor { get; set; }

    /// <summary>The background color of an unselected tab.</summary>
    public Color UnselectedBackgroundColor { get; set; }

    /// <summary>The header text color of the selected tab.</summary>
    public Color SelectedForegroundColor { get; set; } = new Color(16, 16, 16);

    /// <summary>The header text color of an unselected tab.</summary>
    public Color ForegroundColor { get; set; }

    /// <summary>
    /// The background of a disabled unselected tab. A disabled selected tab blends it toward
    /// <see cref="SelectedBackgroundColor"/>. When null, the unselected background in darkened gray is used.
    /// </summary>
    public Color? DisabledBackgroundColor { get; set; }

    /// <summary>
    /// The header text color of a disabled tab, selected or not. When null, the disabled tab shows its
    /// enabled text color in darkened gray.
    /// </summary>
    public Color? DisabledForegroundColor { get; set; }

    /// <summary>
    /// The background of a disabled selected tab. When null, the disabled background blended part way
    /// toward <see cref="SelectedBackgroundColor"/> is used.
    /// </summary>
    public Color? DisabledSelectedBackgroundColor { get; set; }

    /// <summary>The color of <see cref="FocusedIndicator"/>.</summary>
    public Color FocusedIndicatorColor { get; set; }

    public TabItemVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true) : base(new InvisibleRenderable())
    {
        HasEvents = true;
        Width = 16;
        WidthUnits = DimensionUnitType.RelativeToChildren;
        Height = 0;
        HeightUnits = DimensionUnitType.RelativeToParent;

        Background = new NineSliceRuntime();
        Background.Name = "Background";
        Background.Width = 0;
        Background.WidthUnits = DimensionUnitType.RelativeToParent;
        Background.Height = 0;
        Background.HeightUnits = DimensionUnitType.RelativeToParent;
        Background.Texture = Styling.ActiveStyle.SpriteSheet;
        Background.ApplyState(Styling.ActiveStyle.NineSlice.Solid);
        AddChild(Background);

        TextInstance = new TextRuntime(fullInstantiation: true, systemManagers: null, leaveLayoutSuspended: true);
        try
        {
            TextInstance.Name = "TextInstance";
            TextInstance.Text = "Tab";
            TextInstance.X = 0;
            TextInstance.XUnits = GeneralUnitType.PixelsFromMiddle;
            TextInstance.XOrigin = HorizontalAlignment.Center;
            TextInstance.Y = 0;
            TextInstance.YUnits = GeneralUnitType.PixelsFromMiddle;
            TextInstance.YOrigin = VerticalAlignment.Center;
            TextInstance.Width = 0;
            TextInstance.WidthUnits = DimensionUnitType.RelativeToChildren;
            TextInstance.Height = 0;
            TextInstance.HeightUnits = DimensionUnitType.RelativeToChildren;
            TextInstance.ApplyState(Styling.ActiveStyle.Text.Normal);
            AddChild(TextInstance);
        }
        finally
        {
            TextInstance.ResumeLayout();
        }

        FocusedIndicator = new NineSliceRuntime();
        FocusedIndicator.Name = "FocusedIndicator";
        FocusedIndicator.X = 0;
        FocusedIndicator.Y = 2;
        FocusedIndicator.XUnits = GeneralUnitType.PixelsFromMiddle;
        FocusedIndicator.YUnits = GeneralUnitType.PixelsFromLarge;
        FocusedIndicator.XOrigin = HorizontalAlignment.Center;
        FocusedIndicator.YOrigin = VerticalAlignment.Top;
        FocusedIndicator.Width = 0;
        FocusedIndicator.Height = 2;
        FocusedIndicator.WidthUnits = DimensionUnitType.RelativeToParent;
        FocusedIndicator.HeightUnits = DimensionUnitType.Absolute;
        FocusedIndicator.Texture = Styling.ActiveStyle.SpriteSheet;
        FocusedIndicator.ApplyState(Styling.ActiveStyle.NineSlice.Solid);
        FocusedIndicator.Visible = false;
        AddChild(FocusedIndicator);

        FocusedIndicatorColor = Styling.ActiveStyle.Colors.Warning;
        SelectedBackgroundColor = Styling.ActiveStyle.Colors.Primary;
        UnselectedBackgroundColor = Styling.ActiveStyle.Colors.InputBackground;
        ForegroundColor = Styling.ActiveStyle.Colors.TextPrimary;

        TabItemCategory = new StateSaveCategory();
        TabItemCategory.Name = "TabItemCategory";
        AddCategory(TabItemCategory);

        States = new TabItemCategoryStates();
        AddState(States.Selected, isSelected: true, Interaction.None, isFocused: false);
        AddState(States.Unselected, isSelected: false, Interaction.None, isFocused: false);
        // Listed in FrameworkElement.CanonicalStateOrder.
        AddState(States.EnabledOn, isSelected: true, Interaction.None, isFocused: false);
        AddState(States.DisabledOn, isSelected: true, Interaction.Disabled, isFocused: false);
        AddState(States.HighlightedOn, isSelected: true, Interaction.Highlighted, isFocused: false);
        AddState(States.PushedOn, isSelected: true, Interaction.Pushed, isFocused: false);
        AddState(States.HighlightedFocusedOn, isSelected: true, Interaction.Highlighted, isFocused: true);
        AddState(States.FocusedOn, isSelected: true, Interaction.None, isFocused: true);
        AddState(States.DisabledFocusedOn, isSelected: true, Interaction.Disabled, isFocused: true);
        AddState(States.EnabledOff, isSelected: false, Interaction.None, isFocused: false);
        AddState(States.DisabledOff, isSelected: false, Interaction.Disabled, isFocused: false);
        AddState(States.HighlightedOff, isSelected: false, Interaction.Highlighted, isFocused: false);
        AddState(States.PushedOff, isSelected: false, Interaction.Pushed, isFocused: false);
        AddState(States.HighlightedFocusedOff, isSelected: false, Interaction.Highlighted, isFocused: true);
        AddState(States.FocusedOff, isSelected: false, Interaction.None, isFocused: true);
        AddState(States.DisabledFocusedOff, isSelected: false, Interaction.Disabled, isFocused: true);

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new TabItem(this);
        }
    }

    private enum Interaction { None, Highlighted, Pushed, Disabled }

    private void AddState(StateSave state, bool isSelected, Interaction interaction, bool isFocused)
    {
        TabItemCategory.States.Add(state);
        state.Apply = () =>
        {
            Color background = isSelected ? SelectedBackgroundColor : UnselectedBackgroundColor;
            Color foreground = isSelected ? SelectedForegroundColor : ForegroundColor;
            switch (interaction)
            {
                case Interaction.Highlighted:
                    background = background.Adjust(Styling.ActiveStyle.Colors.PercentLighten);
                    break;
                case Interaction.Pushed:
                    background = background.Adjust(Styling.ActiveStyle.Colors.PercentDarken);
                    break;
                case Interaction.Disabled:
                    Color disabledBackground = DisabledBackgroundColor ?? UnselectedBackgroundColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleDarken);
                    Color disabledForeground = DisabledForegroundColor ?? ForegroundColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleDarken);
                    if (isSelected)
                    {
                        // A disabled TabControl still shows which tab is selected: that tab's disabled
                        // background leans toward the selected color, and its text is the selected text
                        // dimmed no further than the disabled unselected tab's contrast.
                        background = DisabledSelectedBackgroundColor ?? Blend(disabledBackground, SelectedBackgroundColor, DisabledSelectedBlend);
                        foreground = DimTowardBackground(SelectedForegroundColor, background,
                            minimumContrast: ContrastRatio(disabledForeground, disabledBackground));
                    }
                    else
                    {
                        background = disabledBackground;
                        foreground = disabledForeground;
                    }
                    break;
            }
            ApplyColors(background, foreground);
            ApplyFocus(isFocused);
        };
    }

    // How far a disabled selected tab's background moves from the disabled background toward the
    // selected background, from 0 to 1.
    private const float DisabledSelectedBlend = 0.4f;

    // The most a disabled selected tab's text moves toward its background, from 0 to 1.
    private const float MaxDisabledTextDim = 0.5f;

    // Returns the text dimmed toward the background as far as the minimum contrast allows. When even
    // the undimmed text is below it, the text moves toward black or white instead until it meets it.
    private static Color DimTowardBackground(Color text, Color background, double minimumContrast)
    {
        for (float amount = MaxDisabledTextDim; amount > 0; amount -= 0.05f)
        {
            Color dimmed = Blend(text, background, amount);
            if (ContrastRatio(dimmed, background) >= minimumContrast)
            {
                return dimmed;
            }
        }
        if (ContrastRatio(text, background) >= minimumContrast)
        {
            return text;
        }
        (_, _, _, float alpha) = Channels(text);
        Color black = new Color((byte)0, (byte)0, (byte)0, (byte)alpha);
        Color white = new Color((byte)255, (byte)255, (byte)255, (byte)alpha);
        Color extreme = ContrastRatio(black, background) > ContrastRatio(white, background) ? black : white;
        for (float amount = 0.05f; amount < 1; amount += 0.05f)
        {
            Color stronger = Blend(text, extreme, amount);
            if (ContrastRatio(stronger, background) >= minimumContrast)
            {
                return stronger;
            }
        }
        return extreme;
    }

    private static Color Blend(Color from, Color to, float amount)
    {
        (float fr, float fg, float fb, float fa) = Channels(from);
        (float tr, float tg, float tb, float ta) = Channels(to);
        return new Color(
            (byte)(fr + (tr - fr) * amount),
            (byte)(fg + (tg - fg) * amount),
            (byte)(fb + (tb - fb) * amount),
            (byte)(fa + (ta - fa) * amount));
    }

    // WCAG 2 contrast ratio, ignoring alpha.
    private static double ContrastRatio(Color a, Color b)
    {
        double la = RelativeLuminance(a);
        double lb = RelativeLuminance(b);
        return (System.Math.Max(la, lb) + 0.05) / (System.Math.Min(la, lb) + 0.05);
    }

    private static double RelativeLuminance(Color color)
    {
        (float r, float g, float b, _) = Channels(color);
        return 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);
    }

    private static double Linear(float channel)
    {
        double c = channel / 255.0;
        return c <= 0.03928 ? c / 12.92 : System.Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static (float r, float g, float b, float a) Channels(Color color)
    {
#if SKIA
        return (color.Red, color.Green, color.Blue, color.Alpha);
#else
        return (color.R, color.G, color.B, color.A);
#endif
    }

    /// <summary>
    /// Paints the tab with the colors a state derives from the four color properties. A theme that
    /// replaces <see cref="Background"/> overrides this to color its own shapes.
    /// </summary>
    protected virtual void ApplyColors(Color background, Color foreground)
    {
        Background.Color = background;
        TextInstance.Color = foreground;
    }

    /// <summary>
    /// Shows or hides the focus indicator. A theme that replaces <see cref="FocusedIndicator"/> overrides
    /// this to show its own.
    /// </summary>
    protected virtual void ApplyFocus(bool isFocused)
    {
        FocusedIndicator.Visible = isFocused;
        FocusedIndicator.Color = FocusedIndicatorColor;
    }

    /// <summary>Returns the strongly-typed TabItem Forms control backing this visual.</summary>
    public TabItem FormsControl => (TabItem)FormsControlAsObject!;
}
