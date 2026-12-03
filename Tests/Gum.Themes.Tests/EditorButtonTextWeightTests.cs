using System;
using System.Collections.Generic;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Themes.Editor;
using Gum.Wireframe;
using Shouldly;
using Xunit;
using V3 = Gum.Forms.DefaultVisuals.V3;

namespace Gum.Themes.Tests;

/// <summary>
/// The Editor theme's code-only Button and ToggleButton text stays regular, even though stock V3 buttons use the
/// bold Strong style (#8471).
/// </summary>
public class EditorButtonTextWeightTests : IDisposable
{
    private readonly Dictionary<Type, VisualTemplate> _previousTemplates = new(FrameworkElement.DefaultFormsTemplates);
    private readonly V3.Text _previousText = V3.Styling.ActiveStyle.Text;

    public void Dispose()
    {
        V3.Styling.ActiveStyle.Text = _previousText;
        FrameworkElement.DefaultFormsTemplates.Clear();
        foreach (KeyValuePair<Type, VisualTemplate> pair in _previousTemplates)
        {
            FrameworkElement.DefaultFormsTemplates[pair.Key] = pair.Value;
        }
    }

    [Fact]
    public void Button_Text_IsNotBold()
    {
        EditorTheme.ConfigureStyling();
        EditorTheme.RegisterVisuals();

        TextOf(new Button().Visual).IsBold.ShouldBeFalse();
    }

    [Fact]
    public void ToggleButton_Text_IsNotBold()
    {
        EditorTheme.ConfigureStyling();
        EditorTheme.RegisterVisuals();

        TextOf(new ToggleButton().Visual).IsBold.ShouldBeFalse();
    }

    private static TextRuntime TextOf(GraphicalUiElement visual) =>
        (TextRuntime)visual.GetType().GetProperty("TextInstance")!.GetValue(visual)!;
}
