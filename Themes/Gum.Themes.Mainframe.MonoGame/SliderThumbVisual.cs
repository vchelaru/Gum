using System;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif

namespace Gum.Themes.Mainframe;

/// <summary>The thumb of a <see cref="SliderVisual"/>: a solid amber block. The Slider sets its states through the button state category.</summary>
public class SliderThumbVisual : InteractiveGue
{
    internal const float ThumbWidth = 10f;
    private const float ThumbHeight = 18f;

    private readonly RectangleRuntime _body;

    public SliderThumbVisual() : base(new InvisibleRenderable())
    {
        HasEvents = true;
        Width = ThumbWidth;
        Height = ThumbHeight;
        WidthUnits = DimensionUnitType.Absolute;
        HeightUnits = DimensionUnitType.Absolute;

        _body = MainframeShapes.Fill(MainframeStyling.ActiveStyle.Colors.Accent, "SliderThumbBody");
        AddChild(_body);

        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        StateSaveCategory category = new StateSaveCategory { Name = Button.ButtonCategoryName };
        AddCategory(category);
        AddState(category, FrameworkElement.EnabledStateName, () => colors.Accent);
        AddState(category, FrameworkElement.DisabledStateName, () => colors.DisabledText);
        AddState(category, FrameworkElement.HighlightedStateName, () => colors.AccentHover);
        AddState(category, FrameworkElement.PushedStateName, () => colors.AccentPressed);
        AddState(category, FrameworkElement.HighlightedFocusedStateName, () => colors.AccentHover);
        AddState(category, FrameworkElement.FocusedStateName, () => colors.Accent);
        AddState(category, FrameworkElement.DisabledFocusedStateName, () => colors.DisabledText);
    }

    private void AddState(StateSaveCategory category, string name, Func<Color> getColor)
    {
        category.States.Add(new StateSave { Name = name, Apply = () => _body.FillColor = getColor() });
    }
}
