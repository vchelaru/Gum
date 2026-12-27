using BasePasswordBoxVisual = Gum.Forms.DefaultVisuals.V3.PasswordBoxVisual;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled PasswordBox visual. Looks the same as <see cref="TextBoxVisual"/>.</summary>
public class PasswordBoxVisual : BasePasswordBoxVisual
{
    public PasswordBoxVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject: false)
    {
        new MainframeTextInputDecoration(this);

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Gum.Forms.Controls.PasswordBox(this);
        }
    }
}
