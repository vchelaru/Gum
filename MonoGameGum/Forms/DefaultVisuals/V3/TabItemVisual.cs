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

        TextInstance = new TextRuntime();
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

        SelectedBackgroundColor = Styling.ActiveStyle.Colors.Primary;
        UnselectedBackgroundColor = Styling.ActiveStyle.Colors.InputBackground;
        ForegroundColor = Styling.ActiveStyle.Colors.TextPrimary;

        TabItemCategory = new StateSaveCategory();
        TabItemCategory.Name = "TabItemCategory";
        AddCategory(TabItemCategory);

        States = new TabItemCategoryStates();
        AddState(States.Selected, isSelected: true, Interaction.None);
        AddState(States.Unselected, isSelected: false, Interaction.None);
        // The tab has no focus indicator, so each focused state looks like its unfocused counterpart.
        AddState(States.EnabledOn, isSelected: true, Interaction.None);
        AddState(States.EnabledOff, isSelected: false, Interaction.None);
        AddState(States.HighlightedOn, isSelected: true, Interaction.Highlighted);
        AddState(States.HighlightedOff, isSelected: false, Interaction.Highlighted);
        AddState(States.PushedOn, isSelected: true, Interaction.Pushed);
        AddState(States.PushedOff, isSelected: false, Interaction.Pushed);
        AddState(States.DisabledOn, isSelected: true, Interaction.Disabled);
        AddState(States.DisabledOff, isSelected: false, Interaction.Disabled);
        AddState(States.FocusedOn, isSelected: true, Interaction.None);
        AddState(States.FocusedOff, isSelected: false, Interaction.None);
        AddState(States.HighlightedFocusedOn, isSelected: true, Interaction.Highlighted);
        AddState(States.HighlightedFocusedOff, isSelected: false, Interaction.Highlighted);
        AddState(States.DisabledFocusedOn, isSelected: true, Interaction.Disabled);
        AddState(States.DisabledFocusedOff, isSelected: false, Interaction.Disabled);

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new TabItem(this);
        }
    }

    private enum Interaction { None, Highlighted, Pushed, Disabled }

    private void AddState(StateSave state, bool isSelected, Interaction interaction)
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
                    // A disabled TabControl still shows which tab is selected: that tab's disabled
                    // background leans toward the selected color.
                    background = isSelected
                        ? Blend(disabledBackground, SelectedBackgroundColor, SelectedDisabledBlend)
                        : disabledBackground;
                    foreground = DisabledForegroundColor ?? foreground.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleDarken);
                    break;
            }
            ApplyColors(background, foreground);
        };
    }

    // How far a selected disabled tab's background moves from the disabled background toward the
    // selected background, from 0 to 1.
    private const float SelectedDisabledBlend = 0.4f;

    private static Color Blend(Color from, Color to, float amount)
    {
#if SKIA
        float fr = from.Red, fg = from.Green, fb = from.Blue, fa = from.Alpha;
        float tr = to.Red, tg = to.Green, tb = to.Blue, ta = to.Alpha;
#else
        float fr = from.R, fg = from.G, fb = from.B, fa = from.A;
        float tr = to.R, tg = to.G, tb = to.B, ta = to.A;
#endif
        return new Color(
            (byte)(fr + (tr - fr) * amount),
            (byte)(fg + (tg - fg) * amount),
            (byte)(fb + (tb - fb) * amount),
            (byte)(fa + (ta - fa) * amount));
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

    /// <summary>Returns the strongly-typed TabItem Forms control backing this visual.</summary>
    public TabItem FormsControl => (TabItem)FormsControlAsObject!;
}
