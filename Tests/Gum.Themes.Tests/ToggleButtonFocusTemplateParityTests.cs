using System.Globalization;
using System.Xml.Linq;
using Gum.Converters;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Gum.GueDeriving;
using RenderingLibrary.Graphics;
using Shouldly;
using V3 = Gum.Forms.DefaultVisuals.V3;

namespace Gum.Themes.Tests;

/// <summary>
/// A focused ToggleButton made from a template shows focus the way the theme's code visual does: every
/// template's ToggleCategory has the six Focused states the runtime selects, and its focus indicator
/// has the code visual's geometry, color and visibility in every state. Standard matches V3.
/// </summary>
public class ToggleButtonFocusTemplateParityTests
{
    private static readonly string[] FocusedStates =
    {
        "FocusedOn", "FocusedOff", "HighlightedFocusedOn", "HighlightedFocusedOff", "DisabledFocusedOn", "DisabledFocusedOff",
    };

    private sealed record Theme(
        string TemplatePath,
        string TemplateIndicator,
        string? CodeIndicator,
        Action Configure,
        Func<GraphicalUiElement> CreateVisual);

    private static readonly Dictionary<string, Theme> Themes = new()
    {
        ["Standard"] = new(Path.Combine("FormsTemplate", "Components", "Controls", "ToggleButton.gucx"),
            "FocusedIndicator", "FocusedIndicator", () => { }, () => new V3.ToggleButtonVisual()),
        ["Editor"] = new(ThemePath("Editor"), "FocusedIndicator", "FocusedIndicator",
            Editor.EditorTheme.ConfigureStyling, () => new V3.ToggleButtonVisual()),
        ["Bubblegum"] = new(ThemePath("Bubblegum"), "FocusedIndicator", "BubblegumToggleFocusRing",
            Bubblegum.BubblegumTheme.ConfigureStyling, () => new Bubblegum.ToggleButtonVisual()),
        ["DarkPro"] = new(ThemePath("DarkPro"), "FocusedIndicator", "DarkProToggleFocusRing",
            DarkPro.DarkProTheme.ConfigureStyling, () => new DarkPro.ToggleButtonVisual()),
        ["ForestGlade"] = new(ThemePath("ForestGlade"), "FocusRing", "ForestGladeButtonFocusRing",
            ForestGlade.ForestGladeTheme.ConfigureStyling, () => new ForestGlade.ToggleButtonVisual()),
        ["Hazard"] = new(ThemePath("Hazard"), "FocusedIndicator", "FocusRing",
            Hazard.HazardTheme.ConfigureStyling, () => new Hazard.ToggleButtonVisual()),
        ["Meadow"] = new(ThemePath("Meadow"), "FocusedIndicator", "MeadowToggleFocusRing",
            Meadow.MeadowTheme.ConfigureStyling, () => new Meadow.ToggleButtonVisual()),
        ["Neon"] = new(ThemePath("Neon"), "FocusedIndicator", "NeonToggleFocusRing",
            Neon.NeonTheme.ConfigureStyling, () => new Neon.ToggleButtonVisual()),
        // The Retro95 code toggle draws no focus mark, so its template's focus rectangle stays hidden.
        ["Retro95"] = new(ThemePath("Retro95"), "FocusRectInstance", null,
            Retro95.Retro95Theme.ConfigureStyling, () => new Retro95.ToggleButtonVisual()),
    };

    public static IEnumerable<object[]> ThemeNames => Themes.Keys.Select(k => new object[] { k });

    [Fact]
    public void ToggleBehavior_DeclaresTheFocusedStates()
    {
        XElement root = XDocument.Load(Path.Combine(TemplatesFolder(), "FormsBehaviors", "ToggleBehavior.behx")).Root!;
        List<string> declared = root.Elements("Category").Single(c => c.Element("Name")!.Value == "ToggleCategory")
            .Elements("State").Select(s => s.Element("Name")!.Value).ToList();

        FocusedStates.Where(s => !declared.Contains(s)).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void FocusIndicator_MatchesCodeVisualInEveryState(string themeName)
    {
        Theme theme = Themes[themeName];
        theme.Configure();

        XElement root = XDocument.Load(Path.Combine(TemplatesFolder(), theme.TemplatePath)).Root!;
        XElement category = root.Elements("Category").Single(c => c.Element("Name")!.Value == "ToggleCategory");
        List<string> templateStates = category.Elements("State").Select(s => s.Element("Name")!.Value).ToList();
        FocusedStates.Where(s => !templateStates.Contains(s)).ShouldBeEmpty($"{themeName} template lacks Focused states");

        Dictionary<string, string> defaults = ReadIndicator(root.Element("State")!, theme.TemplateIndicator);
        GraphicalUiElement visual = theme.CreateVisual();
        GraphicalUiElement? codePart = theme.CodeIndicator == null ? null : visual.GetGraphicalUiElementByName(theme.CodeIndicator);
        if (theme.CodeIndicator != null)
        {
            codePart.ShouldNotBeNull($"{themeName} code part {theme.CodeIndicator}");
        }

        List<string> mismatches = new();
        foreach (XElement state in category.Elements("State"))
        {
            string stateName = state.Element("Name")!.Value;
            Dictionary<string, string> expected = new(defaults);
            foreach (KeyValuePair<string, string> pair in ReadIndicator(state, theme.TemplateIndicator))
            {
                expected[pair.Key] = pair.Value;
            }
            bool templateVisible = expected.TryGetValue("Visible", out string? visibleText) && bool.Parse(visibleText);

            if (codePart == null)
            {
                if (templateVisible)
                {
                    mismatches.Add($"{stateName}: indicator visible, code shows no focus mark");
                }
                continue;
            }

            visual.Categories["ToggleCategory"].States.Single(s => s.Name == stateName).Apply!();
            if (templateVisible != codePart.Visible)
            {
                mismatches.Add($"{stateName}: Visible {templateVisible}, code {codePart.Visible}");
            }
            if (!expected.ContainsKey("Width"))
            {
                mismatches.Add($"{stateName}: template has no {theme.TemplateIndicator}");
                continue;
            }
            foreach (KeyValuePair<string, string> pair in expected)
            {
                string? problem = Compare(codePart, pair.Key, pair.Value, expected);
                if (problem != null)
                {
                    mismatches.Add($"{stateName}: {pair.Key} {problem}");
                }
            }
        }

        mismatches.ShouldBeEmpty(themeName + ":\n" + string.Join("\n", mismatches.Distinct()));
    }

    private static string? Compare(GraphicalUiElement part, string property, string value, Dictionary<string, string> all)
    {
        float Number() => float.Parse(value, CultureInfo.InvariantCulture);
        string? Floats(float actual) => Math.Abs(actual - Number()) < 0.01f ? null : $"is {value}, code {actual}";
        string? Ints(int actual) => actual == int.Parse(value) ? null : $"is {value}, code {actual}";

        switch (property)
        {
            case "X": return Floats(part.X);
            case "Y": return Floats(part.Y);
            case "Width": return Floats(part.Width);
            case "Height": return Floats(part.Height);
            case "WidthUnits": return Ints((int)part.WidthUnits);
            case "HeightUnits": return Ints((int)part.HeightUnits);
            case "XOrigin": return Ints((int)part.XOrigin);
            case "YOrigin": return Ints((int)part.YOrigin);
            case "XUnits":
                return part.XUnits == UnitConverter.ConvertToGeneralUnit((PositionUnitType)int.Parse(value)) ? null : $"is {value}, code {part.XUnits}";
            case "YUnits":
                return part.YUnits == UnitConverter.ConvertToGeneralUnit((PositionUnitType)int.Parse(value)) ? null : $"is {value}, code {part.YUnits}";
            case "CornerRadius":
                return part is RectangleRuntime cornered ? Floats(cornered.CornerRadius) : $"set, code part is {part.GetType().Name}";
            case "StrokeWidth":
                return part is RectangleRuntime stroked ? Floats(stroked.StrokeWidth) : $"set, code part is {part.GetType().Name}";
            case "StrokeRed": return Ints(StrokeColor(part).R);
            case "StrokeGreen": return Ints(StrokeColor(part).G);
            case "StrokeBlue": return Ints(StrokeColor(part).B);
            case "StrokeAlpha": return Ints(StrokeColor(part).A);
            case "Red": return part is NineSliceRuntime red ? Ints(red.Color.R) : $"set, code part is {part.GetType().Name}";
            case "Green": return part is NineSliceRuntime green ? Ints(green.Color.G) : $"set, code part is {part.GetType().Name}";
            case "Blue": return part is NineSliceRuntime blue ? Ints(blue.Color.B) : $"set, code part is {part.GetType().Name}";
            default: return null;
        }
    }

    private static Color StrokeColor(GraphicalUiElement part) =>
        part is RectangleRuntime rectangle ? rectangle.StrokeColor : new Color(-1, -1, -1, -1);

    private static Dictionary<string, string> ReadIndicator(XElement state, string indicator)
    {
        Dictionary<string, string> values = new();
        string prefix = indicator + ".";
        foreach (XElement variable in state.Elements("Variable"))
        {
            string name = variable.Attribute("Name")!.Value;
            string? value = variable.Element("Value")?.Value;
            if (name.StartsWith(prefix) && value != null && variable.Attribute("SetsValue")?.Value != "false")
            {
                values[name.Substring(prefix.Length)] = value;
            }
        }
        return values;
    }

    private static string ThemePath(string theme) => Path.Combine("FormsThemes", theme, "Components", theme, "ToggleButton.gucx");

    private static string TemplatesFolder()
    {
        string relative = Path.Combine("Tools", "Gum.ProjectServices", "Templates");
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }
        throw new DirectoryNotFoundException(relative);
    }
}
