using System.Xml.Linq;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Shouldly;

namespace Gum.Themes.Tests;

/// <summary>
/// The Meadow ListBoxItem template must color each row state the way Meadow's code ListBoxItemVisual does.
/// </summary>
public class MeadowListBoxItemTemplateColorTests
{
    [Theory]
    [InlineData("Highlighted")]
    [InlineData("Selected")]
    [InlineData("Focused")]
    [InlineData("Disabled")]
    public void TemplateState_ShouldMatchCodeVisualColors(string state)
    {
        Meadow.ListBoxItemVisual visual = new();
        Gum.Forms.DefaultVisuals.V3.ListBoxItemVisual.ListBoxItemCategoryStates states = visual.States;
        (state switch
        {
            "Highlighted" => states.Highlighted,
            "Selected" => states.Selected,
            "Focused" => states.Focused,
            _ => states.Disabled,
        }).Apply!();
        RectangleRuntime fill = (RectangleRuntime)visual.Children.OfType<GraphicalUiElement>().Single(c => c.Name == "MeadowListItemFill");
        Color text = ((TextRuntime)visual.Children.OfType<GraphicalUiElement>().Single(c => c.Name == "TextInstance")).Color;

        Dictionary<string, string> template = ReadState(state);
        string Rgb(string prefix) => $"{template.GetValueOrDefault(prefix + "Red", "unset")},{template.GetValueOrDefault(prefix + "Green", "unset")},{template.GetValueOrDefault(prefix + "Blue", "unset")}";

        string code = $"text {text.R},{text.G},{text.B}" + (fill.FillColor.A == 0 ? "" : $", fill {fill.FillColor.R},{fill.FillColor.G},{fill.FillColor.B}");
        string fromTemplate = $"text {Rgb("TextInstance.")}" + (fill.FillColor.A == 0 ? "" : $", fill {Rgb("Background.Fill")}");

        fromTemplate.ShouldBe(code, $"Meadow/ListBoxItem.gucx's {state} state must match ListBoxItemVisual");
    }

    private static Dictionary<string, string> ReadState(string state)
    {
        string relative = Path.Combine("Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "Meadow", "Components", "Meadow", "ListBoxItem.gucx");
        string? path = null;
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null && path == null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            path = File.Exists(candidate) ? candidate : null;
        }
        XElement root = XDocument.Load(path ?? throw new FileNotFoundException(relative)).Root!;
        XElement stateElement = root.Descendants("State").Single(s => (string?)s.Element("Name") == state);
        return stateElement.Elements("Variable")
            .ToDictionary(v => (string)v.Attribute("Name")!, v => (string?)v.Element("Value") ?? "");
    }
}
