using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Shouldly;
using Hazard = Gum.Themes.Hazard;
using V3 = Gum.Forms.DefaultVisuals.V3;

namespace Gum.Themes.Tests;

/// <summary>
/// A selected Hazard ListBoxItem fills with the yellow Selection or Accent swatch, so its text must be
/// the dark PressedText ink, or the row reads as yellow on yellow (#8986). ComboBox dropdown rows use
/// the same ListBoxItem template.
/// </summary>
public class HazardSelectedItemTextTests
{
    [Fact]
    public void ListBoxItem_StatesWithOpaqueFill_UseDarkPressedText()
    {
        Dictionary<Type, VisualTemplate> previousTemplates = new(FrameworkElement.DefaultFormsTemplates);
        try
        {
            Hazard.HazardTheme.ConfigureStyling();
            Hazard.HazardTheme.RegisterVisuals();

            ListBoxItem item = new();
            V3.ListBoxItemVisual visual = (V3.ListBoxItemVisual)item.Visual;
            RectangleRuntime fill = (RectangleRuntime)visual.GetGraphicalUiElementByName("HazardListItemFill")!;
            Hazard.HazardColors colors = Hazard.HazardStyling.ActiveStyle.Colors;

            List<string> yellowFilled = new();
            foreach (StateSave state in visual.ListBoxItemCategory.States)
            {
                state.Apply!();
                bool isYellowFill = fill.FillColor == colors.Selection || fill.FillColor == colors.Accent;
                if (isYellowFill)
                {
                    yellowFilled.Add(state.Name);
                    visual.TextInstance.Color.ShouldBe(new Color(10, 10, 8), state.Name);
                }
            }

            yellowFilled.ShouldBe(new[] { "Selected", "Focused" }, ignoreOrder: true);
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
