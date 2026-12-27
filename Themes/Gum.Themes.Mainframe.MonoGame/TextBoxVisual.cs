using BaseTextBoxVisual = Gum.Forms.DefaultVisuals.V3.TextBoxVisual;

namespace Gum.Themes.Mainframe;

/// <summary>Mainframe styled TextBox visual. Looks the same as <see cref="PasswordBoxVisual"/>.</summary>
public class TextBoxVisual : BaseTextBoxVisual
{
    public TextBoxVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, tryCreateFormsObject: false)
    {
        new MainframeTextInputDecoration(this);

        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Gum.Forms.Controls.TextBox(this);
        }
    }
}
