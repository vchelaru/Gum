#pragma warning disable CS0618, GUM001 // Default visuals intentionally use deprecated MonoGameGum.GueDeriving shim types for backward compatibility until V1/V2/V3 visuals are retired. See issue #2715.
using Gum.Converters;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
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
/// Default V3 visual for a Slider control. Contains a track container with a background bar,
/// a draggable thumb button, and a focus indicator bar. Supports both horizontal and vertical
/// orientations via the OrientationCategory states.
/// </summary>
public class SliderVisual : InteractiveGue
{
    /// <summary>
    /// The container that holds the track background and the draggable thumb.
    /// </summary>
    public ContainerRuntime TrackInstance { get; private set; }

    /// <summary>
    /// The bordered nine-slice bar displayed behind the thumb.
    /// </summary>
    public NineSliceRuntime TrackBackground { get; private set; }

    /// <summary>
    /// The draggable button used to set the slider value.
    /// </summary>
    public ButtonVisual? ThumbInstance { get; private set; }

    /// <summary>
    /// A thin bar displayed at the bottom of the control when focused, or at its right when vertical.
    /// </summary>
    public NineSliceRuntime FocusedIndicator { get; private set; }
    public class SliderCategoryStates
    {
        public StateSave Enabled { get; set; } = new StateSave() { Name = FrameworkElement.EnabledStateName };
        public StateSave Disabled { get; set; } = new StateSave() { Name = FrameworkElement.DisabledStateName };
        public StateSave DisabledFocused { get; set; } = new StateSave() { Name = FrameworkElement.DisabledFocusedStateName };
        public StateSave Focused { get; set; } = new StateSave() { Name = FrameworkElement.FocusedStateName };
        public StateSave Highlighted { get; set; } = new StateSave() { Name = FrameworkElement.HighlightedStateName };
        public StateSave HighlightedFocused { get; set; } = new StateSave() { Name = FrameworkElement.HighlightedFocusedStateName };
        public StateSave Pushed { get; set; } = new StateSave() { Name = FrameworkElement.PushedStateName };
        public OrientationStates OrientationStates { get; set; } = new();
    }

    public class OrientationStates
    {
        public StateSave Horizontal { get; set; } = new StateSave() { Name = FrameworkElement.HorizontalStateName };
        public StateSave Vertical { get; set; } = new StateSave() { Name = FrameworkElement.VerticalStateName };
    }

    /// <summary>This visual's category states, typed by name. Hides the untyped States dictionary on GraphicalUiElement.</summary>
    public new SliderCategoryStates States;

    /// <summary>
    /// The state category used by the Forms control to apply visual states.
    /// </summary>
    public StateSaveCategory SliderCategory { get; private set; }

    /// <summary>
    /// The state category controlling horizontal vs vertical layout.
    /// </summary>
    public StateSaveCategory OrientationCategory { get; private set; }

    Color _trackBackgroundColor;
    /// <summary>
    /// The color applied to the track background bar. Setting this value immediately
    /// updates the visual.
    /// </summary>
    public Color TrackBackgroundColor
    {
        get => _trackBackgroundColor;
        set
        {
            if (!value.Equals(_trackBackgroundColor))
            {
                _trackBackgroundColor = value;
                FormsControl?.UpdateState();

            }
        }
    }

    Color _focusedIndicatorColor;
    /// <summary>
    /// The color of the focus indicator bar shown when the control has focus. Setting this
    /// value immediately updates the visual.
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

    public SliderVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true) : base(new InvisibleRenderable())
    {

        this.HasEvents = true;
        Width = 128;
        Height = 24;
        float sliderButtonWidth = 32f;
        States = new SliderCategoryStates();
        var uiSpriteSheetTexture = Styling.ActiveStyle.SpriteSheet;

        TrackInstance = new ContainerRuntime();
        TrackInstance.Name = "TrackInstance";
        TrackInstance.XUnits = GeneralUnitType.PixelsFromMiddle;
        TrackInstance.YUnits = GeneralUnitType.PixelsFromMiddle;
        TrackInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        TrackInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        TrackInstance.Width = -sliderButtonWidth;
        TrackInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        TrackInstance.Height = 0f;
        TrackInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        TrackInstance.HasEvents = true;
        this.AddChild(TrackInstance);

        TrackBackground = new NineSliceRuntime();
        TrackBackground.Name = "TrackBackground";
        TrackBackground.X = 0;
        TrackBackground.XUnits = GeneralUnitType.PixelsFromMiddle;
        TrackBackground.Y = 0;
        TrackBackground.YUnits = GeneralUnitType.PixelsFromMiddle;
        TrackBackground.XOrigin = HorizontalAlignment.Center;
        TrackBackground.YOrigin = VerticalAlignment.Center;
        TrackBackground.Width = 0f;
        TrackBackground.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        TrackBackground.Height = 8f;
        TrackBackground.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        TrackBackground.Texture = uiSpriteSheetTexture;
        TrackBackground.ApplyState(Styling.ActiveStyle.NineSlice.Bordered);
        TrackInstance.AddChild(TrackBackground);

        var thumbButton = new SliderThumb();
        var thumbVisual = thumbButton.Visual;

        thumbVisual.Name = "ThumbInstance";
        thumbButton.Text = "";
        thumbVisual.XUnits = GeneralUnitType.Percentage;
        thumbVisual.YUnits = GeneralUnitType.PixelsFromMiddle;
        thumbVisual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        thumbVisual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        thumbVisual.Width = sliderButtonWidth;
        thumbVisual.Height = 0f;
        thumbVisual.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
        TrackInstance.AddChild(thumbVisual);
        this.ThumbInstance = thumbVisual as ButtonVisual;

        FocusedIndicator = new NineSliceRuntime();
        FocusedIndicator.Name = "FocusedIndicator";
        FocusedIndicator.X = 0;
        FocusedIndicator.Y = 2;
        FocusedIndicator.XUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        FocusedIndicator.YUnits = Gum.Converters.GeneralUnitType.PixelsFromLarge;
        FocusedIndicator.XOrigin = HorizontalAlignment.Center;
        FocusedIndicator.YOrigin = VerticalAlignment.Top;
        FocusedIndicator.Width = -sliderButtonWidth;
        FocusedIndicator.Height = 2;
        FocusedIndicator.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
        FocusedIndicator.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        FocusedIndicator.Texture = uiSpriteSheetTexture;
        FocusedIndicator.ApplyState(Styling.ActiveStyle.NineSlice.Solid);
        FocusedIndicator.Visible = false;
        this.AddChild(FocusedIndicator);

        SliderCategory = new Gum.DataTypes.Variables.StateSaveCategory();
        SliderCategory.Name = "SliderCategory";
        this.AddCategory(SliderCategory);

        OrientationCategory = new Gum.DataTypes.Variables.StateSaveCategory();
        OrientationCategory.Name = "OrientationCategory";
        this.AddCategory(OrientationCategory);

        TrackBackgroundColor = Styling.ActiveStyle.Colors.InputBackground;
        FocusedIndicatorColor = Styling.ActiveStyle.Colors.Warning;

        DefineDynamicStyleChanges();
        DefineOrientationStates(thumbVisual);

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Controls.Slider(this);
        }
    }


    private void DefineDynamicStyleChanges()
    {
        // Enabled (On/Off)
        // Listed in FrameworkElement.CanonicalStateOrder.
        SliderCategory.States.Add(States.Enabled);
        SliderCategory.States.Add(States.Disabled);
        SliderCategory.States.Add(States.Highlighted);
        SliderCategory.States.Add(States.Pushed);
        SliderCategory.States.Add(States.HighlightedFocused);
        SliderCategory.States.Add(States.Focused);
        SliderCategory.States.Add(States.DisabledFocused);

        States.Enabled.Apply = () =>
        {
            SetValuesForState(isFocused: false, isEnabled: true);
        };

        States.Disabled.Apply = () =>
        {
            SetValuesForState(isFocused: false, isEnabled: false);
        };

        States.DisabledFocused.Apply = () =>
        {
            SetValuesForState(isFocused: true, isEnabled: false);
        };

        States.Focused.Apply = () =>
        {
            SetValuesForState(isFocused: true, isEnabled: true);
        };

        States.Highlighted.Apply = () =>
        {
            SetValuesForState(isFocused: false, isEnabled: true);
        };

        States.HighlightedFocused.Apply = () =>
        {
            SetValuesForState(isFocused: true, isEnabled: true);
        };

        States.Pushed.Apply = () =>
        {
            SetValuesForState(isFocused: false, isEnabled: true);
        };
    }

    private void DefineOrientationStates(InteractiveGue thumbVisual)
    {
        // A subclass can give these other lengths than the constructor did, so each state takes them over from the
        // axis the slider ran along before.
        bool isVertical = false;

        OrientationCategory.States.Add(States.OrientationStates.Horizontal);
        States.OrientationStates.Horizontal.Apply = () =>
        {
            float trackLength = isVertical ? TrackInstance.Height : TrackInstance.Width;
            float thumbLength = isVertical ? thumbVisual.Height : thumbVisual.Width;
            float indicatorLength = isVertical ? FocusedIndicator.Height : FocusedIndicator.Width;
            isVertical = false;

            Width = 128;
            Height = 24;

            TrackInstance.Width = trackLength;
            TrackInstance.Height = 0f;

            TrackBackground.Width = 0f;
            TrackBackground.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            TrackBackground.Height = 8f;
            TrackBackground.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;

            thumbVisual.Y = 0f;
            thumbVisual.YUnits = GeneralUnitType.PixelsFromMiddle;
            thumbVisual.Width = thumbLength;
            thumbVisual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            thumbVisual.Height = 0f;
            thumbVisual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

            FocusedIndicator.X = 0;
            FocusedIndicator.XUnits = GeneralUnitType.PixelsFromMiddle;
            FocusedIndicator.XOrigin = HorizontalAlignment.Center;
            FocusedIndicator.Y = 2;
            FocusedIndicator.YUnits = GeneralUnitType.PixelsFromLarge;
            FocusedIndicator.YOrigin = VerticalAlignment.Top;
            FocusedIndicator.Width = indicatorLength;
            FocusedIndicator.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            FocusedIndicator.Height = 2;
            FocusedIndicator.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        };

        OrientationCategory.States.Add(States.OrientationStates.Vertical);
        States.OrientationStates.Vertical.Apply = () =>
        {
            float trackLength = isVertical ? TrackInstance.Height : TrackInstance.Width;
            float thumbLength = isVertical ? thumbVisual.Height : thumbVisual.Width;
            float indicatorLength = isVertical ? FocusedIndicator.Height : FocusedIndicator.Width;
            isVertical = true;

            Width = 24;
            Height = 128;

            TrackInstance.Width = 0f;
            TrackInstance.Height = trackLength;

            TrackBackground.Width = 8f;
            TrackBackground.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            TrackBackground.Height = 0f;
            TrackBackground.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;

            thumbVisual.X = 0f;
            thumbVisual.XUnits = GeneralUnitType.PixelsFromMiddle;
            thumbVisual.Width = 0f;
            thumbVisual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            thumbVisual.Height = thumbLength;
            thumbVisual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;

            FocusedIndicator.X = 2;
            FocusedIndicator.XUnits = GeneralUnitType.PixelsFromLarge;
            FocusedIndicator.XOrigin = HorizontalAlignment.Left;
            FocusedIndicator.Y = 0;
            FocusedIndicator.YUnits = GeneralUnitType.PixelsFromMiddle;
            FocusedIndicator.YOrigin = VerticalAlignment.Center;
            FocusedIndicator.Width = 2;
            FocusedIndicator.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            FocusedIndicator.Height = indicatorLength;
            FocusedIndicator.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        };
    }

    private void SetValuesForState(bool isFocused, bool isEnabled)
    {
        TrackBackground.Color = _trackBackgroundColor;
        FocusedIndicator.Visible = isFocused;
        // ThumbInstance is null when the Button template registered in DefaultFormsTemplates
        // isn't a ButtonVisual - the "as ButtonVisual" cast in the constructor fails silently.
        if (ThumbInstance != null)
        {
            ThumbInstance.IsEnabled = isEnabled;
        }
        FocusedIndicator.Color = _focusedIndicatorColor;
    }

    /// <summary>
    /// Returns the strongly-typed Slider Forms control backing this visual.
    /// </summary>
    public Controls.Slider FormsControl => (Slider)FormsControlAsObject!;
}
