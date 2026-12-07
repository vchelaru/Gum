#pragma warning disable CS0618, GUM001 // Default visuals intentionally use deprecated MonoGameGum.GueDeriving shim types for backward compatibility until V1/V2/V3 visuals are retired. See issue #2715.
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using System.Collections.Generic;


#if XNALIKE
#if XNALIKE
using MonoGameGum.GueDeriving;
#else
using Gum.GueDeriving;
#endif
using Microsoft.Xna.Framework;
#else
#if XNALIKE
using MonoGameGum.GueDeriving;
#else
using Gum.GueDeriving;
#endif
#endif
using Gum.Forms.Controls;
namespace Gum.Forms.DefaultVisuals.V3;

/// <summary>
/// Default V3 visual for a Label control. Extends TextRuntime directly, sized to its text content.
/// </summary>
public class LabelVisual : TextRuntime
{
    /// <summary>
    /// One state per text style in <see cref="Styling.ActiveStyle"/>'s Text ladder, copied when the visual is created.
    /// </summary>
    public class TextCategoryStates
    {
        public StateSave Tiny { get; set; } = new StateSave() { Name = "Tiny" };
        public StateSave Small { get; set; } = new StateSave() { Name = "Small" };
        public StateSave Normal { get; set; } = new StateSave() { Name = "Normal" };
        public StateSave Emphasis { get; set; } = new StateSave() { Name = "Emphasis" };
        public StateSave Strong { get; set; } = new StateSave() { Name = "Strong" };
        public StateSave H3 { get; set; } = new StateSave() { Name = "H3" };
        public StateSave H2 { get; set; } = new StateSave() { Name = "H2" };
        public StateSave H1 { get; set; } = new StateSave() { Name = "H1" };
        public StateSave Title { get; set; } = new StateSave() { Name = "Title" };
    }

    /// <summary>
    /// The text style states, matching the TextCategory on the tool's Label component.
    /// Apply one with ApplyState or by setting the "TextCategoryState" property to its name.
    /// </summary>
    public new TextCategoryStates States;

    /// <summary>
    /// The category holding <see cref="States"/>, named TextCategory like the tool's Label component.
    /// </summary>
    public StateSaveCategory TextCategory { get; private set; }

    public LabelVisual(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        : base(fullInstantiation, systemManagers: null, leaveLayoutSuspended: true)
    {
        try
        {
            States = new TextCategoryStates();
            var styles = Styling.ActiveStyle.Text;
            TextCategory = new StateSaveCategory { Name = "TextCategory" };
            AddTextStyleState(States.Tiny, styles.Tiny);
            AddTextStyleState(States.Small, styles.Small);
            AddTextStyleState(States.Normal, styles.Normal);
            AddTextStyleState(States.Emphasis, styles.Emphasis);
            AddTextStyleState(States.Strong, styles.Strong);
            AddTextStyleState(States.H3, styles.H3);
            AddTextStyleState(States.H2, styles.H2);
            AddTextStyleState(States.H1, styles.H1);
            AddTextStyleState(States.Title, styles.Title);
            this.AddCategory(TextCategory);

            if (fullInstantiation)
            {
                Name = "TextInstance";
                Text = "Label";
                X = 0;
                Y = 0;
                Width = 0;
                WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
                Height = 0;
                HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
                this.Color = Styling.ActiveStyle.Colors.TextPrimary;

                this.ApplyState(Styling.ActiveStyle.Text.Normal);
            }
        }
        finally
        {
            // The base constructor suspends only a full instantiation.
            if (fullInstantiation)
            {
                this.ResumeLayout();
            }
        }
        if (tryCreateFormsObject)
        {
            FormsControlAsObject = new Label(this);
        }
    }

    /// <summary>
    /// Returns the strongly-typed Label Forms control backing this visual.
    /// </summary>
    public Label FormsControl => (Label)FormsControlAsObject!;

    private void AddTextStyleState(StateSave state, StateSave textStyle)
    {
        List<VariableSave> styleVariables = textStyle.Variables;
        for (int i = 0; i < styleVariables.Count; i++)
        {
            state.Variables.Add(styleVariables[i].Clone());
        }
        TextCategory.States.Add(state);
    }
}
