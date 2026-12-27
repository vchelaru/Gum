using Gum.Converters;
using Gum.DataTypes;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Microsoft.Xna.Framework;
#endif
using RenderingLibrary.Graphics;

namespace Gum.Themes.Mainframe;

/// <summary>
/// The outline, caret and text highlight shared by <see cref="TextBoxVisual"/> and <see cref="PasswordBoxVisual"/>,
/// which extend different base visuals.
/// </summary>
internal sealed class MainframeTextInputDecoration
{
    private const float CaretWidth = 2f;

    private readonly RectangleRuntime _focusRing;
    private readonly RectangleRuntime _fill;
    private readonly RectangleRuntime _border;
    private readonly RectangleRuntime _selection;
    private readonly RectangleRuntime _caret;

    /// <summary>Restyles the host. Call before the host creates its Forms control, which looks up the caret and highlight.</summary>
    public MainframeTextInputDecoration(TextBoxBaseVisual host)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        host.Background.Parent = null;
        host.FocusedIndicator.Parent = null;
        host.ClipContainer.Parent = null;

        _focusRing = MainframeShapes.FocusRing(colors.Accent, name: "TextInputFocusRing");
        host.AddChild(_focusRing);
        _fill = MainframeShapes.Fill(colors.Surface1, "TextInputFill");
        host.AddChild(_fill);
        _border = MainframeShapes.Border(colors.Border, "TextInputBorder");
        host.AddChild(_border);
        host.AddChild(host.ClipContainer);

        // The TextBox finds these two by name and moves them. The highlight goes first, behind the text.
        _selection = Replace(host.SelectionInstance, colors.TextSelection);
        host.ClipContainer.Children.Insert(0, _selection);
        _caret = Replace(host.CaretInstance, colors.Accent);
        _caret.Width = CaretWidth;
        host.ClipContainer.AddChild(_caret);

        WireStates(host);
    }

    // A solid rectangle with the name and layout of the stock element, which leaves the tree.
    private static RectangleRuntime Replace(Gum.Wireframe.GraphicalUiElement stock, Color color)
    {
        stock.Parent = null;
        RectangleRuntime shape = MainframeShapes.Block(color, stock.X, stock.Y, stock.Width, stock.Height, stock.Name!);
        shape.XUnits = stock.XUnits;
        shape.YUnits = stock.YUnits;
        shape.XOrigin = stock.XOrigin;
        shape.YOrigin = stock.YOrigin;
        shape.WidthUnits = stock.WidthUnits;
        shape.HeightUnits = stock.HeightUnits;
        return shape;
    }

    private void WireStates(TextBoxBaseVisual host)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        host.States.Enabled.Apply = () => Apply(host,
            fill: colors.Surface1, border: colors.Border, text: colors.Text, ring: false);

        host.States.Highlighted.Apply = () => Apply(host,
            fill: colors.Surface1, border: colors.BorderHover, text: colors.Text, ring: false);

        host.States.Focused.Apply = () => Apply(host,
            fill: colors.Surface1, border: colors.Accent, text: colors.Text, ring: true);

        host.States.Disabled.Apply = () => Apply(host,
            fill: colors.DisabledFill, border: colors.DisabledBorder, text: colors.DisabledText, ring: false);
    }

    private void Apply(TextBoxBaseVisual host, Color fill, Color border, Color text, bool ring)
    {
        MainframeColors colors = MainframeStyling.ActiveStyle.Colors;
        _fill.FillColor = fill;
        _border.StrokeColor = border;
        host.TextInstance.Color = text;
        host.PlaceholderTextInstance.Color = colors.Placeholder;
        _caret.FillColor = text;
        _selection.FillColor = colors.TextSelection;
        _focusRing.Visible = ring;
    }
}
