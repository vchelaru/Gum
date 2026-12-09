using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Microsoft.Xna.Framework;
using Shouldly;
using Hazard = Gum.Themes.Hazard;

namespace Gum.Themes.Tests;

/// <summary>
/// Hazard's TextBox and PasswordBox selection highlight is the Border swatch (#8986), matching the
/// Hazard tool content.
/// </summary>
public class HazardTextSelectionTests
{
    [Theory]
    [InlineData("TextBox")]
    [InlineData("PasswordBox")]
    public void SelectionHighlight_ShouldBeBorder(string control)
    {
        Dictionary<Type, VisualTemplate> previousTemplates = new(FrameworkElement.DefaultFormsTemplates);
        try
        {
            Hazard.HazardTheme.ConfigureStyling();
            Hazard.HazardTheme.RegisterVisuals();

            FrameworkElement element = control == "TextBox" ? new TextBox() : new PasswordBox();
            TextBoxBaseVisual visual = (TextBoxBaseVisual)element.Visual;
            visual.States.Focused.Apply!();

            Color border = Hazard.HazardStyling.ActiveStyle.Colors.Border;
            visual.SelectionInstance.Color.ShouldBe(border);
        }
        finally
        {
            FrameworkElement.DefaultFormsTemplates.Clear();
            foreach (KeyValuePair<Type, VisualTemplate> pair in previousTemplates)
            {
                FrameworkElement.DefaultFormsTemplates[pair.Key] = pair.Value;
            }
        }
    }
}
