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

/// <summary>The thumb of a <see cref="ScrollBarVisual"/>: a solid block, dim at rest so a scroll bar stays in the background.</summary>
public class ScrollBarThumbVisual : InteractiveGue
{
    private readonly RectangleRuntime _body;

    public ScrollBarThumbVisual() : base(new InvisibleRenderable())
    {
        HasEvents = true;
        Width = 0;
        Height = 0;
        WidthUnits = DimensionUnitType.RelativeToParent;
        HeightUnits = DimensionUnitType.RelativeToParent;

        _body = MainframeShapes.Fill(MainframeStyling.ActiveStyle.Colors.Border, "ScrollThumbBody");
        AddChild(_body);

        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        StateSaveCategory category = new StateSaveCategory { Name = Button.ButtonCategoryName };
        AddCategory(category);
        AddState(category, FrameworkElement.EnabledStateName, () => colors.Border);
        AddState(category, FrameworkElement.DisabledStateName, () => colors.DisabledBorder);
        AddState(category, FrameworkElement.HighlightedStateName, () => colors.BorderHover);
        AddState(category, FrameworkElement.PushedStateName, () => colors.Accent);
        AddState(category, FrameworkElement.HighlightedFocusedStateName, () => colors.BorderHover);
        AddState(category, FrameworkElement.FocusedStateName, () => colors.Border);
        AddState(category, FrameworkElement.DisabledFocusedStateName, () => colors.DisabledBorder);
    }

    private void AddState(StateSaveCategory category, string name, Func<Color> getColor)
    {
        category.States.Add(new StateSave { Name = name, Apply = () => _body.FillColor = getColor() });
    }
}
