#pragma warning disable CS0618, GUM001 // Default visuals intentionally use deprecated MonoGameGum.GueDeriving shim types for backward compatibility until V1/V2/V3 visuals are retired. See issue #2715.
using Gum.Converters;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;



#if XNALIKE
using Microsoft.Xna.Framework;
#if XNALIKE
using MonoGameGum.GueDeriving;
#else
using Gum.GueDeriving;
#endif
#else
#if XNALIKE
using MonoGameGum.GueDeriving;
#else
using Gum.GueDeriving;
#endif
#endif

using Gum.Forms.Controls;
#if SKIA
using Color = SkiaSharp.SKColor;
#endif

namespace Gum.Forms.DefaultVisuals.V3;

/// <summary>
/// Default V3 visual for a RadioButton control. Contains a circular bordered background, an inner radio dot, a text label, and a focus indicator bar.
/// </summary>
public class RadioButtonVisual : InteractiveGue
{
    /// <summary>
    /// The circular bordered nine-slice background for the radio indicator area.
    /// </summary>
    public NineSliceRuntime RadioBackground { get; private set; }
    /// <summary>
    /// The sprite displayed inside the radio background showing the filled circle when selected.
    /// </summary>
    public SpriteRuntime Radio { get; private set; }
    /// <summary>
    /// The text label displayed next to the radio button.
    /// </summary>
    public TextRuntime TextInstance { get; private set; }
    /// <summary>
    /// A thin bar displayed at the bottom of the control when focused.
    /// </summary>
    public NineSliceRuntime FocusedIndicator { get; private set; }

    public class RadioButtonCategoryStates
    {
        public StateSave EnabledOn { get; set; } = new StateSave() { Name = nameof(EnabledOn) };
        public StateSave EnabledOff { get; set; } = new StateSave() { Name = nameof(EnabledOff) };
        public StateSave DisabledOn { get; set; } = new StateSave() { Name = nameof(DisabledOn) };
        public StateSave DisabledOff { get; set; } = new StateSave() { Name = nameof(DisabledOff) };
        public StateSave HighlightedOn { get; set; } = new StateSave() { Name = nameof(HighlightedOn) };
        public StateSave HighlightedOff { get; set; } = new StateSave() { Name = nameof(HighlightedOff) };
        public StateSave PushedOn { get; set; } = new StateSave() { Name = nameof(PushedOn) };
        public StateSave PushedOff { get; set; } = new StateSave() { Name = nameof(PushedOff) };
        public StateSave FocusedOn { get; set; } = new StateSave() { Name = nameof(FocusedOn) };
        public StateSave FocusedOff { get; set; } = new StateSave() { Name = nameof(FocusedOff) };
        public StateSave HighlightedFocusedOn { get; set; } = new StateSave() { Name = nameof(HighlightedFocusedOn) };
        public StateSave HighlightedFocusedOff { get; set; } = new StateSave() { Name = nameof(HighlightedFocusedOff) };
        public StateSave DisabledFocusedOn { get; set; } = new StateSave() { Name = nameof(DisabledFocusedOn) };
        public StateSave DisabledFocusedOff { get; set; } = new StateSave() { Name = nameof(DisabledFocusedOff) };

    }

    /// <summary>This visual's category states, typed by name. Hides the untyped States dictionary on GraphicalUiElement.</summary>
    public new RadioButtonCategoryStates States;

    /// <summary>
    /// The state category used by the Forms control to apply visual states.
    /// </summary>
    public StateSaveCategory RadioButtonCategory { get; private set; }


    Color _backgroundColor;
    /// <summary>
    /// The base color applied to the radio background. Setting this value immediately updates the visual.
    /// States may tint this color (for example, disabled states convert to grayscale and darken).
    /// </summary>
    public Color BackgroundColor
    {
        get => _backgroundColor;
        set
        {
            if (!value.Equals(_backgroundColor))
            {
                // Just in case FormsControl hasn't been set yet, do ?. to check for null
                // UpdateState forcefully applies the current state, so it will work regardless of whether this is
                // Highlighted or Disabled etc
                _backgroundColor = value;
                FormsControl?.UpdateState();
            }
        }
    }
    Color _foregroundColor;
    /// <summary>
    /// The base color applied to the text label. Setting this value immediately updates the visual.
    /// States may tint this color (for example, disabled states convert to grayscale and darken).
    /// </summary>
    public Color ForegroundColor
    {
        get => _foregroundColor;
        set
        {
            if (!value.Equals(_foregroundColor))
            {
                // Just in case FormsControl hasn't been set yet, do ?. to check for null
                // UpdateState forcefully applies the current state, so it will work regardless of whether this is
                // Highlighted or Disabled etc
                _foregroundColor = value;
                FormsControl?.UpdateState();
            }
        }
    }

    Color _radioColor;
    /// <summary>
    /// The base color applied to the inner radio dot. Setting this value immediately updates the visual.
    /// States may tint this color (for example, disabled states convert to grayscale and darken).
    /// </summary>
    public Color RadioColor
    {
        get => _radioColor;
        set
        {
            if (!value.Equals(_radioColor))
            {
                // Just in case FormsControl hasn't been set yet, do ?. to check for null
                // UpdateState forcefully applies the current state, so it will work regardless of whether this is
                // Highlighted or Disabled etc
                _radioColor = value;
                FormsControl?.UpdateState();
            }
        }
    }

    Color _focusedIndicatorColor;
    /// <summary>
    /// The color of the focus indicator bar shown when the control has focus.
    /// Setting this value immediately updates the visual.
    /// </summary>
    public Color FocusedIndicatorColor
    {
        get => _focusedIndicatorColor;
        set
        {
            if (!value.Equals(_focusedIndicatorColor))
            {
                _focusedIndicatorColor = value;
                FormsControl?.UpdateState();
            }
        }
    }

    public RadioButtonVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true) : base(new InvisibleRenderable())
    {
        this.HasEvents = true;
        Width = 128;
        Height = 24;

        States = new RadioButtonCategoryStates();
        var uiSpriteSheetTexture = Styling.ActiveStyle.SpriteSheet;

        RadioBackground = new NineSliceRuntime();
        RadioBackground.Name = "Background";
        RadioBackground.X = 0;
        RadioBackground.Y = 0;
        RadioBackground.XUnits = Gum.Converters.GeneralUnitType.PixelsFromSmall;
        RadioBackground.YUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        RadioBackground.XOrigin = HorizontalAlignment.Left;
        RadioBackground.YOrigin = VerticalAlignment.Center;
        RadioBackground.Width = 24;
        RadioBackground.Height = 24;
        RadioBackground.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        RadioBackground.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        RadioBackground.Texture = uiSpriteSheetTexture;
        RadioBackground.ApplyState(Styling.ActiveStyle.NineSlice.CircleBordered);
        this.AddChild(RadioBackground);

        // TOOL uses Elements/Icon, which contains an IconSprite that uses the same values (100 and PercentOfSourceFile)
        Radio = new SpriteRuntime();
        Radio.Name = "InnerCheck";
        Radio.Width = 100;
        Radio.Height = 100;
        Radio.WidthUnits = Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
        Radio.HeightUnits = Gum.DataTypes.DimensionUnitType.PercentageOfSourceFile;
        Radio.XUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        Radio.YUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        Radio.XOrigin = HorizontalAlignment.Center;
        Radio.YOrigin = VerticalAlignment.Center;
        Radio.Texture = uiSpriteSheetTexture;
        Radio.ApplyState(Styling.ActiveStyle.Icons.Circle2);
        RadioBackground.Children.Add(Radio);

        float textOffset = 28;

        TextInstance = new TextRuntime(fullInstantiation: true, systemManagers: null, leaveLayoutSuspended: true);
        try
        {
            TextInstance.Name = "TextInstance";
            TextInstance.X = textOffset;
            TextInstance.Y = 0;
            TextInstance.YUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            TextInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            TextInstance.Width = -textOffset;
            TextInstance.Height = 0;
            TextInstance.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
            TextInstance.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            TextInstance.Text = "Radio Label";
            TextInstance.VerticalAlignment = VerticalAlignment.Center;
            TextInstance.ApplyState(Styling.ActiveStyle.Text.Normal);
            this.AddChild(TextInstance);
        }
        finally
        {
            TextInstance.ResumeLayout();
        }

        FocusedIndicator = new NineSliceRuntime();
        FocusedIndicator.Name = "FocusedIndicator";
        FocusedIndicator.X = 0;
        FocusedIndicator.Y = 2;
        FocusedIndicator.XUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        FocusedIndicator.YUnits = Gum.Converters.GeneralUnitType.PixelsFromLarge;
        FocusedIndicator.XOrigin = HorizontalAlignment.Center;
        FocusedIndicator.YOrigin = VerticalAlignment.Top;
        FocusedIndicator.Width = 0;
        FocusedIndicator.Height = 2;
        FocusedIndicator.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
        FocusedIndicator.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        FocusedIndicator.Texture = uiSpriteSheetTexture;
        FocusedIndicator.ApplyState(Styling.ActiveStyle.NineSlice.Solid);
        FocusedIndicator.Visible = false;
        this.AddChild(FocusedIndicator);

        RadioButtonCategory = new Gum.DataTypes.Variables.StateSaveCategory();
        RadioButtonCategory.Name = "RadioButtonCategory";
        this.AddCategory(RadioButtonCategory);

        BackgroundColor = Styling.ActiveStyle.Colors.Primary;
        ForegroundColor = Styling.ActiveStyle.Colors.TextPrimary;
        RadioColor = Styling.ActiveStyle.Colors.IconDefault;
        FocusedIndicatorColor = Styling.ActiveStyle.Colors.Warning;

        DefineDynamicStyleChanges();

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new RadioButton(this);
        }
    }


    private void DefineDynamicStyleChanges()
    {
        // Enabled (On/Off)
        // Listed in FrameworkElement.CanonicalStateOrder.
        RadioButtonCategory.States.Add(States.EnabledOn);
        RadioButtonCategory.States.Add(States.DisabledOn);
        RadioButtonCategory.States.Add(States.HighlightedOn);
        RadioButtonCategory.States.Add(States.PushedOn);
        RadioButtonCategory.States.Add(States.HighlightedFocusedOn);
        RadioButtonCategory.States.Add(States.FocusedOn);
        RadioButtonCategory.States.Add(States.DisabledFocusedOn);
        RadioButtonCategory.States.Add(States.EnabledOff);
        RadioButtonCategory.States.Add(States.DisabledOff);
        RadioButtonCategory.States.Add(States.HighlightedOff);
        RadioButtonCategory.States.Add(States.PushedOff);
        RadioButtonCategory.States.Add(States.HighlightedFocusedOff);
        RadioButtonCategory.States.Add(States.FocusedOff);
        RadioButtonCategory.States.Add(States.DisabledFocusedOff);

        States.EnabledOn.Apply = () =>
        {
            SetValuesForState(BackgroundColor, ForegroundColor, RadioColor, false, true);
        };

        States.EnabledOff.Apply = () =>
        {
            SetValuesForState(BackgroundColor, ForegroundColor, RadioColor, false, false);
        };

        // Disabled (On/Off)
        States.DisabledOn.Apply = () =>
        {
            SetValuesForState(BackgroundColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleDarken), ForegroundColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleSuperDarken), RadioColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleSuperDarken), false, true);
        };

        States.DisabledOff.Apply = () =>
        {
            SetValuesForState(BackgroundColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleDarken), ForegroundColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleSuperDarken), RadioColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleSuperDarken), false, false);
        };

        // Disabled Focused (On/Off)
        States.DisabledFocusedOn.Apply = () =>
        {
            SetValuesForState(BackgroundColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleDarken), ForegroundColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleSuperDarken), RadioColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleSuperDarken), true, true);
        };

        States.DisabledFocusedOff.Apply = () =>
        {
            SetValuesForState(BackgroundColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleDarken), ForegroundColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleSuperDarken), RadioColor.ToGrayscale().Adjust(Styling.ActiveStyle.Colors.PercentGreyScaleSuperDarken), true, false);
        };

        // Focused (On/Off)
        States.FocusedOn.Apply = () =>
        {
            SetValuesForState(BackgroundColor, ForegroundColor, RadioColor, true, true);
        };

        States.FocusedOff.Apply = () =>
        {
            SetValuesForState(BackgroundColor, ForegroundColor, RadioColor, true, false);
        };

        // Highlighted (On/Off)
        States.HighlightedOn.Apply = () =>
        {
            SetValuesForState(BackgroundColor.Adjust(Styling.ActiveStyle.Colors.PercentLighten), ForegroundColor, RadioColor, false, true);
        };

        States.HighlightedOff.Apply = () =>
        {
            SetValuesForState(BackgroundColor.Adjust(Styling.ActiveStyle.Colors.PercentLighten), ForegroundColor, RadioColor, false, false);
        };

        // Highlighted Focused (On/Off)
        States.HighlightedFocusedOn.Apply = () =>
        {
            SetValuesForState(BackgroundColor.Adjust(Styling.ActiveStyle.Colors.PercentLighten), ForegroundColor, RadioColor, true, true);
        };

        States.HighlightedFocusedOff.Apply = () =>
        {
            SetValuesForState(BackgroundColor.Adjust(Styling.ActiveStyle.Colors.PercentLighten), ForegroundColor, RadioColor, true, false);
        };

        // Pushed (On/Off)
        States.PushedOn.Apply = () =>
        {
            SetValuesForState(BackgroundColor.Adjust(Styling.ActiveStyle.Colors.PercentDarken), ForegroundColor, RadioColor, false, true);
        };

        States.PushedOff.Apply = () =>
        {
            SetValuesForState(BackgroundColor.Adjust(Styling.ActiveStyle.Colors.PercentDarken), ForegroundColor, RadioColor, false, false);
        };
    }

    private void SetValuesForState(Color checkboxBackgroundColor, Color textColor, Color radioColor, bool isFocused, bool radioVisible)
    {
        RadioBackground.Color = checkboxBackgroundColor;
        TextInstance.Color = textColor;
        Radio.Color = radioColor;
        Radio.Visible = radioVisible;
        FocusedIndicator.Visible = isFocused;

        FocusedIndicator.Color = _focusedIndicatorColor;

    }

    /// <summary>
    /// Returns the strongly-typed RadioButton Forms control backing this visual.
    /// </summary>
    public RadioButton FormsControl => (RadioButton)FormsControlAsObject!;
}
