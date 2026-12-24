using Gum.DataTypes;
using Gum.Wireframe;

#if FRB
using FlatRedBall.Forms.Controls.Primitives;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls;
#else
using Gum.Forms.Controls.Primitives;
namespace Gum.Forms.Controls;
#endif

/// <summary>
/// A control which displays progress as a value between Minimum and Maximum. It does not take input.
/// The Visual's IndicatorInstance is sized as a percentage of its parent (usually TrackInstance)
/// according to Value.
/// </summary>
public class ProgressBar : RangeBase
{
    GraphicalUiElement? _indicator;

    #region Initialize

    public ProgressBar() : base() { }

    public ProgressBar(InteractiveGue visual) : base(visual) { }

    private protected override void ReactToVisualChangedBeforeRangeDefaults() => RefreshNamedChildren();

    internal override void RefreshNamedChildren()
    {
        _indicator = Visual.GetGraphicalUiElementByName("IndicatorInstance");
        UpdateVisualToValue();
    }

    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();

        // The range defaults assigned in base may not change Value, so the new indicator is sized here.
        UpdateVisualToValue();
    }

    #endregion

    #region Value Methods

    private protected override void UpdateVisualToValue()
    {
        if (_indicator == null)
        {
            return;
        }

        double ratio = Maximum > Minimum
            ? (Value - Minimum) / (Maximum - Minimum)
            : 0;

        _indicator.WidthUnits = DimensionUnitType.PercentageOfParent;
        _indicator.Width = (float)(ratio * 100);
    }

    #endregion
}
