using Gum.Forms.Controls;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled ItemsControl visual. Looks the same as <see cref="ScrollViewerVisual"/>.</summary>
public class ItemsControlVisual : ScrollViewerVisual
{
    public ItemsControlVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true) :
        // Created below, so that it is an ItemsControl and not a ScrollViewer.
        base(fullInstantiation, tryCreateFormsObject: false)
    {
        HasEvents = true;
        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new ItemsControl(this);
        }
    }

    /// <summary>The ItemsControl this visual belongs to.</summary>
    public new ItemsControl? FormsControl => (ItemsControl?)FormsControlAsObject;
}
