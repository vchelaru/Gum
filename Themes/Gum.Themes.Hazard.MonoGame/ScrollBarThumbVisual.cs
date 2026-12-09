using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;

namespace Gum.Themes.Hazard;

/// <summary>
/// Hazard scroll-bar thumb. An <see cref="InteractiveGue"/> with a square
/// body sized so <c>ThumbRangeBase</c> can wrap it in a <see cref="Button"/> and drive
/// its visual states via the "ButtonCategory" state set. Mirrors the
/// <see cref="SliderThumbVisual"/> trick — the V3 ScrollBar instantiates
/// <c>new ButtonVisual()</c> directly for its thumb, so the Hazard Button
/// template never gets a chance to apply; the subclass swaps in this visual
/// instead. Uses the Button's hazard-yellow palette (Accent / AccentHover / AccentDark),
/// matching the tool content.
/// </summary>
public class ScrollBarThumbVisual : InteractiveGue
{
    private const float CornerRadius = 0f;

    private readonly RectangleRuntime _body;

    private StateSaveCategory _buttonCategory = null!;

    public ScrollBarThumbVisual() : base(new InvisibleRenderable())
    {
        HasEvents = true;
        // Size is driven by the parent ThumbContainer in the ScrollBar layout;
        // start at full container size and rely on the consumer to inset.
        Width = 0f;
        Height = 0f;
        WidthUnits = DimensionUnitType.RelativeToParent;
        HeightUnits = DimensionUnitType.RelativeToParent;

        _body = HazardShapes.Fill(HazardStyling.ActiveStyle.Colors.Accent, CornerRadius, "HazardScrollThumbBody");
        AddChild(_body);

        WireStates();
    }

    private void WireStates()
    {
        _buttonCategory = new StateSaveCategory();
        _buttonCategory.Name = Button.ButtonCategoryName;
        AddCategory(_buttonCategory);

        HazardColors c = HazardStyling.ActiveStyle.Colors;

        // The tool content's Hazard/ScrollBarThumb is a hazard-yellow slab like the Button:
        // Accent at rest, AccentHover on hover, AccentDark while dragged, Raised when disabled.
        // No focus ring on a scroll-bar thumb — keyboard scroll focus lives on the scrollable
        // container, not the thumb itself — so the focused states match their unfocused ones.
        Add(_buttonCategory, FrameworkElement.EnabledStateName, () => _body.FillColor = c.Accent);
        Add(_buttonCategory, FrameworkElement.HighlightedStateName, () => _body.FillColor = c.AccentHover);
        Add(_buttonCategory, FrameworkElement.PushedStateName, () => _body.FillColor = c.AccentDark);
        Add(_buttonCategory, FrameworkElement.FocusedStateName, () => _body.FillColor = c.Accent);
        Add(_buttonCategory, FrameworkElement.HighlightedFocusedStateName, () => _body.FillColor = c.AccentHover);
        Add(_buttonCategory, FrameworkElement.DisabledStateName, () => _body.FillColor = c.Raised);
        Add(_buttonCategory, FrameworkElement.DisabledFocusedStateName, () => _body.FillColor = c.Raised);
    }

    // Duplicated from SliderThumbVisual rather than shared — each thumb visual
    // keeps its own copy so the template files stay self-contained.
    private static void Add(StateSaveCategory category, string name, System.Action apply)
    {
        StateSave state = new StateSave { Name = name };
        state.Apply = apply;
        category.States.Add(state);
    }
}
