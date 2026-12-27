using Gum.DataTypes;
using Gum.Forms.Controls;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled Thumb visual. Looks the same as <see cref="ButtonVisual"/>.</summary>
public class ThumbVisual : ButtonVisual
{
    public ThumbVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true) :
        base(fullInstantiation, tryCreateFormsObject: false)
    {
        // A thumb has no label to size it.
        Height = 32;
        HeightUnits = DimensionUnitType.Absolute;

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Thumb(this);
        }
    }
}
