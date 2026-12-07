using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Forms.Controls.Games;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// The texts of the V3 default visuals: each loads its font once while the visual is built, and is left resumed
/// and laid out inside the visual. Linked into RaylibGum.Tests and SkiaGum.Tests, which build the same visuals.
/// </summary>
public class DefaultVisualTextConstructionTests : BaseTestClass
{
    [Theory]
    [InlineData("Label", 1)]
    [InlineData("Button", 1)]
    [InlineData("CheckBox", 1)]
    [InlineData("ListBoxItem", 1)]
    [InlineData("RadioButton", 1)]
    [InlineData("ToggleButton", 1)]
    [InlineData("MenuItem", 1)]
    [InlineData("TabItem", 1)]
    [InlineData("Tooltip", 1)]
    [InlineData("DialogBox", 1)]
    [InlineData("TextBox", 2)]
    [InlineData("PasswordBox", 2)]
    // The scroll bar's up, down and thumb buttons each hold a text.
    [InlineData("ListBox", 3)]
    [InlineData("ComboBox", 4)]
    public void Constructor_ShouldLoadEachTextsFontOnceInsideTheVisual(string control, int textCount)
    {
        Create(control);
        Action<IText, GraphicalUiElement>? loadFont = GraphicalUiElement.UpdateFontFromProperties;
        List<(GraphicalUiElement text, GraphicalUiElement? parent)> loads = new();
        GraphicalUiElement.UpdateFontFromProperties = (text, element) =>
        {
            loads.Add((element, element.Parent as GraphicalUiElement));
            loadFont?.Invoke(text, element);
        };
        GraphicalUiElement visual;

        try
        {
            visual = Create(control);
        }
        finally
        {
            GraphicalUiElement.UpdateFontFromProperties = loadFont;
        }

        loads.Count.ShouldBe(textCount);
        foreach ((GraphicalUiElement text, GraphicalUiElement? parent) in loads)
        {
            // Loading before the text is added lays out its parent-relative size against the canvas.
            (text == visual || parent != null).ShouldBeTrue(text.Name);
        }
    }

    [Fact]
    public void Constructor_Label_ShouldLayOutOnce()
    {
        new Label();
        int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;

        new Label();

        (GraphicalUiElement.UpdateLayoutCallCount - layoutsBefore).ShouldBe(1);
    }

    [Theory]
    [InlineData("Label")]
    [InlineData("Button")]
    [InlineData("CheckBox")]
    [InlineData("ListBoxItem")]
    [InlineData("RadioButton")]
    [InlineData("ToggleButton")]
    [InlineData("MenuItem")]
    [InlineData("TabItem")]
    [InlineData("Tooltip")]
    [InlineData("DialogBox")]
    [InlineData("TextBox")]
    [InlineData("PasswordBox")]
    [InlineData("ComboBox")]
    public void Constructor_ShouldLeaveEveryTextResumedAndLaidOutWithItsFont(string control)
    {
        GraphicalUiElement visual = Create(control);
        List<GraphicalUiElement> elements = new();
        AddWithDescendants(visual, elements);
        List<(float left, float top, float width, float height)> built = Measure(elements);

        foreach (GraphicalUiElement element in elements)
        {
            element.IsLayoutSuspended.ShouldBeFalse(element.Name);
            if (element is TextRuntime text)
            {
                text.UpdateToFontValues();
            }
        }
        visual.UpdateLayout();

        Measure(elements).ShouldBe(built);
    }

    [Theory]
    [InlineData("Label")]
    [InlineData("Button")]
    public void Constructor_StyleThrows_ShouldNotLeaveTheTextSuspended(string control)
    {
        StateSave style = control == "Button" ? Styling.ActiveStyle.Text.Strong : Styling.ActiveStyle.Text.Normal;
        VariableSave throwing = new() { Name = "ThrowWhileStyling", Type = "string", Value = "x" };
        Func<IRenderableIpso, GraphicalUiElement, string, object?, bool> setOnRenderable =
            GraphicalUiElement.SetPropertyOnRenderable;
        GraphicalUiElement? styled = null;
        GraphicalUiElement.SetPropertyOnRenderable = (renderable, element, name, value) =>
        {
            if (name == throwing.Name)
            {
                styled = element;
                throw new InvalidOperationException(name);
            }
            return setOnRenderable(renderable, element, name, value);
        };
        style.Variables.Add(throwing);

        try
        {
            Should.Throw<InvalidOperationException>(() => Create(control));
        }
        finally
        {
            style.Variables.Remove(throwing);
            GraphicalUiElement.SetPropertyOnRenderable = setOnRenderable;
        }

        styled.ShouldNotBeNull();
        styled.IsLayoutSuspended.ShouldBeFalse();
    }

    private static GraphicalUiElement Create(string control) => control switch
    {
        "Label" => new Label().Visual,
        "Button" => new Button().Visual,
        "CheckBox" => new CheckBox().Visual,
        "ListBoxItem" => new ListBoxItem().Visual,
        "RadioButton" => new RadioButton().Visual,
        "ToggleButton" => new ToggleButton().Visual,
        "MenuItem" => new MenuItem().Visual,
        "TabItem" => new TabItem().Visual,
        "Tooltip" => new Tooltip().Visual,
        "DialogBox" => new DialogBox().Visual,
        "TextBox" => new TextBox().Visual,
        "PasswordBox" => new PasswordBox().Visual,
        "ListBox" => new ListBox().Visual,
        "ComboBox" => new ComboBox().Visual,
        _ => throw new ArgumentOutOfRangeException(nameof(control)),
    };

    private static void AddWithDescendants(GraphicalUiElement element, List<GraphicalUiElement> elements)
    {
        elements.Add(element);
        foreach (GraphicalUiElement child in element.Children)
        {
            AddWithDescendants(child, elements);
        }
    }

    private static List<(float, float, float, float)> Measure(List<GraphicalUiElement> elements)
    {
        List<(float, float, float, float)> bounds = new();
        foreach (GraphicalUiElement element in elements)
        {
            bounds.Add((element.AbsoluteLeft, element.AbsoluteTop, element.AbsoluteWidth, element.AbsoluteHeight));
        }
        return bounds;
    }
}
