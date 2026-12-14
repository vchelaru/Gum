using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Themes.Tests;

/// <summary>
/// A checked DarkPro ToggleButton is filled and bordered with the Accent color, so a focus ring in the
/// same Accent disappears into the body. In the focused On states the ring must differ from the body.
/// </summary>
public class DarkProToggleFocusRingContrastTests
{
    [Theory]
    [InlineData("FocusedOn")]
    [InlineData("HighlightedFocusedOn")]
    [InlineData("DisabledFocusedOn")]
    public void FocusRing_InAFocusedOnState_ShouldDifferFromTheBody(string stateName)
    {
        DarkPro.DarkProTheme.ConfigureStyling();
        DarkPro.ToggleButtonVisual visual = new DarkPro.ToggleButtonVisual();
        visual.Categories["ToggleCategory"].States.Single(s => s.Name == stateName).Apply!();

        RectangleRuntime ring = (RectangleRuntime)visual.GetGraphicalUiElementByName("DarkProToggleFocusRing")!;
        RectangleRuntime fill = (RectangleRuntime)visual.GetGraphicalUiElementByName("DarkProToggleFill")!;
        RectangleRuntime border = (RectangleRuntime)visual.GetGraphicalUiElementByName("DarkProToggleBorder")!;

        ring.Visible.ShouldBeTrue();
        ring.StrokeColor.ShouldBe(DarkPro.DarkProStyling.ActiveStyle.Colors.Text);
        ring.StrokeColor.ShouldNotBe(fill.FillColor);
        ring.StrokeColor.ShouldNotBe(border.StrokeColor);
    }

    [Theory]
    [InlineData("FocusedOff")]
    [InlineData("HighlightedFocusedOff")]
    [InlineData("DisabledFocusedOff")]
    public void FocusRing_InAFocusedOffStateAfterOn_ShouldReturnToAccent(string stateName)
    {
        DarkPro.DarkProTheme.ConfigureStyling();
        DarkPro.ToggleButtonVisual visual = new DarkPro.ToggleButtonVisual();
        visual.Categories["ToggleCategory"].States.Single(s => s.Name == "FocusedOn").Apply!();
        visual.Categories["ToggleCategory"].States.Single(s => s.Name == stateName).Apply!();

        RectangleRuntime ring = (RectangleRuntime)visual.GetGraphicalUiElementByName("DarkProToggleFocusRing")!;
        ring.StrokeColor.ShouldBe(DarkPro.DarkProStyling.ActiveStyle.Colors.Accent);
    }
}
