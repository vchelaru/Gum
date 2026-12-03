using BaseButtonVisual = Gum.Forms.DefaultVisuals.V3.ButtonVisual;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif

namespace Gum.Themes.Editor;

public class ButtonVisual : BaseButtonVisual
{
    public ButtonVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true) :
        base(fullInstantiation, tryCreateFormsObject)
    {
        // remove the old focused indicator, we don't use it:
        FocusedIndicator.Parent = null;

        this.Height = 2;
        this.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.Width = 18;
        this.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;

        this.TextInstance.Width = 0;
        this.TextInstance.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        // Regular text, unlike the stock V3 button's bold Strong (#8471).
        this.TextInstance.ApplyState(Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle.Text.Normal);

        var rectangle = new RectangleRuntime();
        this.Children.Add(rectangle);
        rectangle.Dock(Gum.Wireframe.Dock.Fill);

        this.States.Enabled.Apply += () =>
        {
            rectangle.Visible = false;
        };
        this.States.Highlighted.Apply += () =>
        {
            rectangle.Visible = true;
            rectangle.StrokeColor = EditorStyling.ActiveStyle.Colors.BorderHover;
        };
        this.States.Pushed.Apply += () =>
        {
            rectangle.Visible = true;

            rectangle.StrokeColor = EditorStyling.ActiveStyle.Colors.BorderPushed;
        };
        this.States.Disabled.Apply += () =>
        {
            rectangle.Visible = false;

        };
    }
}
