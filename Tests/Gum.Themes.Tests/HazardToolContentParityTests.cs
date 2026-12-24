using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Shouldly;
using Hazard = Gum.Themes.Hazard;

namespace Gum.Themes.Tests;

/// <summary>
/// The code-only Hazard theme must draw every control state the way the Hazard tool content
/// (Tools/Gum.ProjectServices/Templates/FormsThemes/Hazard) does. For each state in a control's
/// .gucx this reads the swatch each part references (and its Visible, StrokeWidth and alpha
/// values), applies the same state on the code visual, and compares the matching code part.
/// </summary>
public class HazardToolContentParityTests
{
    private sealed record Control(
        string ContentFile,
        string Category,
        Func<GraphicalUiElement> CreateVisual,
        Dictionary<string, string> CodeNameOf,
        Dictionary<string, string>? StateAlias = null,
        string[]? SizeSkips = null);

    private static readonly Dictionary<string, Control> Controls = new()
    {
        ["Button"] = new("Button", "ButtonCategory", () => new Button().Visual, new()
        {
            ["Background"] = "Fill",
            ["TextInstance"] = "TextInstance",
            ["FocusedIndicator"] = "FocusRing",
        }),
        ["ToggleButton"] = new("ToggleButton", "ToggleCategory", () => new ToggleButton().Visual, new()
        {
            ["Background"] = "Fill",
            ["TextInstance"] = "TextInstance",
        }),
        ["CheckBox"] = new("CheckBox", "CheckBoxCategory", () => new CheckBox().Visual, new()
        {
            ["CheckBoxBackground"] = "HazardBoxFill",
            ["BoxBorder"] = "HazardBoxBorder",
            ["InnerCheck"] = "HazardCheckGlyph",
            ["DashIndicator"] = "HazardDashIndicator",
            ["TextInstance"] = "TextInstance",
            ["FocusedIndicator"] = "HazardBoxFocusRing",
        }),
        ["RadioButton"] = new("RadioButton", "RadioButtonCategory", () => new RadioButton().Visual, new()
        {
            ["RadioBackground"] = "HazardRadioOuterFill",
            ["Radio"] = "HazardRadioInnerDot",
            ["TextInstance"] = "TextInstance",
            ["FocusedIndicator"] = "HazardRadioFocusRing",
        }),
        ["TextBox"] = new("TextBox", "TextBoxCategory", () => new TextBox().Visual, TextInputNames()),
        ["PasswordBox"] = new("PasswordBox", "PasswordBoxCategory", () => new PasswordBox().Visual, TextInputNames(),
            StateAlias: new() { ["Selected"] = "Focused" },
            // A one-line placeholder looks the same sized to its text (code) or to the box (content).
            // The content's placeholder uses TruncateLine, so it must be a full font line tall; the code's spills over.
            SizeSkips: new[] { "PlaceholderTextInstance.Width", "PlaceholderTextInstance.WidthUnits",
                "PlaceholderTextInstance.Height" }),
        ["ComboBox"] = new("ComboBox", "ComboBoxCategory", () => new ComboBox().Visual, new()
        {
            ["Background"] = "Fill",
            ["BorderInstance"] = "Border",
            ["FocusedIndicator"] = "FocusRing",
            ["IconInstance"] = "HazardDropdownGlyph",
            ["TextInstance"] = "TextInstance",
        }),
        ["ListBox"] = new("ListBox", "ListBoxCategory", () => new ListBox().Visual, new()
        {
            ["Background"] = "Fill",
            ["BorderInstance"] = "Border",
            ["FocusedIndicator"] = "FocusRing",
        }),
        ["ListBoxItem"] = new("ListBoxItem", "ListBoxItemCategory", () => new ListBoxItem().Visual, new()
        {
            ["Background"] = "HazardListItemFill",
            ["TextInstance"] = "TextInstance",
        }),
        ["MenuItem"] = new("MenuItem", "MenuItemCategory", () => new MenuItem().Visual, new()
        {
            ["Background"] = "HazardMenuItemFill",
            ["TextInstance"] = "TextInstance",
            ["SubmenuIndicatorInstance"] = "SubmenuIndicatorIcon",
        },
            // The content's submenu arrow is a text glyph sized to its text; the code's is a sprite.
            SizeSkips: new[] { "SubmenuIndicatorInstance.Width", "SubmenuIndicatorInstance.Height",
                "SubmenuIndicatorInstance.WidthUnits", "SubmenuIndicatorInstance.HeightUnits" }),
        ["TabItem"] = new("TabItem", "TabItemCategory", () => new TabItem().Visual, new()
        {
            ["Background"] = "HazardTabFill",
            ["BorderInstance"] = "HazardTabBorder",
            ["TextInstance"] = "TextInstance",
            ["FocusedIndicator"] = "HazardTabFocusRing",
        },
            // The content tab is a fixed 32x32; the code tab grows with its label and fills the strip's height.
            SizeSkips: new[] { "Width", "Height", "WidthUnits", "HeightUnits" }),
        ["Slider"] = new("Slider", "SliderCategory", () => new Slider().Visual, new()
        {
            ["TrackBackground"] = "SliderTrack",
            ["ThumbInstance"] = "ThumbInstance",
        }),
        ["SliderThumb"] = new("SliderThumb", "ButtonCategory", () => new Hazard.SliderThumbVisual(), new()
        {
            ["Body"] = "ThumbBody",
            ["FocusedIndicator"] = "FocusRing",
        }),
        ["ScrollBarThumb"] = new("ScrollBarThumb", "ButtonCategory", () => new Hazard.ScrollBarThumbVisual(), new()
        {
            ["Background"] = "HazardScrollThumbBody",
        },
            // The scroll bar sizes its thumb; the content's standalone thumb is a Button-sized copy.
            SizeSkips: new[] { "Width", "Height", "WidthUnits", "HeightUnits" }),
        ["ScrollBar"] = new("ScrollBar", "OrientationCategory", () => new ScrollBar().Visual, new(),
            // The content bar fills its parent's height; a standalone code bar is 128 tall until a parent sizes it.
            SizeSkips: new[] { "Height", "HeightUnits" }),
        ["ScrollViewer"] = new("ScrollViewer", "ScrollViewerCategory", () => new ScrollViewer().Visual, new()
        {
            ["Background"] = "Fill",
            ["BorderInstance"] = "Border",
            ["FocusedIndicator"] = "FocusRing",
        }),
    };

    private static Dictionary<string, string> TextInputNames() => new()
    {
        ["Background"] = "TextInputFill",
        ["BorderInstance"] = "TextInputBorder",
        ["FocusedIndicator"] = "TextInputFocusRing",
        ["TextInstance"] = "TextInstance",
        ["PlaceholderTextInstance"] = "PlaceholderTextInstance",
        ["CaretInstance"] = "CaretInstance",
    };

    public static IEnumerable<object[]> ControlNames => Controls.Keys.Select(k => new object[] { k });

    [Theory]
    [MemberData(nameof(ControlNames))]
    public void EveryContentState_MatchesCodeVisual(string controlName)
    {
        Control control = Controls[controlName];
        Dictionary<Type, VisualTemplate> previousTemplates = new(FrameworkElement.DefaultFormsTemplates);
        try
        {
            Hazard.HazardTheme.ConfigureStyling();
            Hazard.HazardTheme.RegisterVisuals();

            XElement root = XDocument.Load(Path.Combine(HazardContentFolder(), control.ContentFile + ".gucx")).Root!;
            Dictionary<string, Expected> defaults = ReadState(root.Element("State")!);
            XElement category = root.Elements("Category").Single(c => c.Element("Name")!.Value == control.Category);

            GraphicalUiElement visual = control.CreateVisual();
            List<string> mismatches = new();
            foreach (XElement contentState in category.Elements("State"))
            {
                string stateName = contentState.Element("Name")!.Value;
                string codeStateName = control.StateAlias != null && control.StateAlias.TryGetValue(stateName, out string? alias)
                    ? alias : stateName;
                Gum.DataTypes.Variables.StateSave? codeState = visual.Categories[control.Category].States
                    .FirstOrDefault(s => s.Name == codeStateName);
                if (codeState == null)
                {
                    mismatches.Add($"{stateName}: no code state");
                    continue;
                }
                codeState.Apply!();

                Dictionary<string, Expected> expected = new(defaults);
                foreach (KeyValuePair<string, Expected> pair in ReadState(contentState))
                {
                    expected[pair.Key] = expected.TryGetValue(pair.Key, out Expected? existing)
                        ? existing.OverlaidWith(pair.Value) : pair.Value;
                }

                foreach (KeyValuePair<string, Expected> pair in expected)
                {
                    string instance = pair.Key.Substring(0, pair.Key.IndexOf('.'));
                    string property = pair.Key.Substring(pair.Key.IndexOf('.') + 1);
                    if (!control.CodeNameOf.TryGetValue(instance, out string? codeName))
                    {
                        continue;
                    }
                    GraphicalUiElement? part = visual.GetGraphicalUiElementByName(codeName);
                    if (part == null)
                    {
                        mismatches.Add($"{stateName}: code part {codeName} not found");
                        continue;
                    }
                    string? problem = Compare(part, property, pair.Value);
                    if (problem != null)
                    {
                        mismatches.Add($"{stateName}: {instance}.{property} {problem}");
                    }
                }
            }

            mismatches.ShouldBeEmpty(controlName + ":\n" + string.Join("\n", mismatches));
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

    private static readonly string[] SizeProperties = { "Width", "Height", "WidthUnits", "HeightUnits" };

    /// <summary>
    /// Sizes are part of the look too: control and box sizes, the focus ring's outset, the slider
    /// track and thumb, and the scroll bar's width. This compares the Width/Height (and their units,
    /// where the content sets them) of the control and each mapped part in the default state.
    /// </summary>
    [Theory]
    [MemberData(nameof(ControlNames))]
    public void DefaultSizes_MatchCodeVisual(string controlName)
    {
        Control control = Controls[controlName];
        Dictionary<Type, VisualTemplate> previousTemplates = new(FrameworkElement.DefaultFormsTemplates);
        try
        {
            Hazard.HazardTheme.ConfigureStyling();
            Hazard.HazardTheme.RegisterVisuals();

            XElement root = XDocument.Load(Path.Combine(HazardContentFolder(), control.ContentFile + ".gucx")).Root!;
            GraphicalUiElement visual = control.CreateVisual();
            List<string> mismatches = new();
            foreach (XElement variable in root.Element("State")!.Elements("Variable"))
            {
                string name = variable.Attribute("Name")!.Value;
                string? value = variable.Element("Value")?.Value;
                int dot = name.IndexOf('.');
                string instance = dot < 0 ? "" : name.Substring(0, dot);
                string property = name.Substring(dot + 1);
                if (value == null || !SizeProperties.Contains(property) || control.SizeSkips?.Contains(name) == true)
                {
                    continue;
                }
                GraphicalUiElement? part = visual;
                if (instance != "")
                {
                    if (!control.CodeNameOf.TryGetValue(instance, out string? codeName))
                    {
                        continue;
                    }
                    part = visual.GetGraphicalUiElementByName(codeName);
                    if (part == null)
                    {
                        mismatches.Add($"code part {codeName} not found");
                        continue;
                    }
                }
                string actual = property switch
                {
                    "Width" => part.Width.ToString(CultureInfo.InvariantCulture),
                    "Height" => part.Height.ToString(CultureInfo.InvariantCulture),
                    "WidthUnits" => ((int)part.WidthUnits).ToString(CultureInfo.InvariantCulture),
                    _ => ((int)part.HeightUnits).ToString(CultureInfo.InvariantCulture),
                };
                string want = property.EndsWith("Units")
                    ? value
                    : float.Parse(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                if (actual != want)
                {
                    mismatches.Add($"{(instance == "" ? "" : instance + ".")}{property} is {actual}, content {want}");
                }
            }

            mismatches.ShouldBeEmpty(controlName + ":\n" + string.Join("\n", mismatches));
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

    /// <summary>
    /// What the content sets for one instance property. A color comes from a swatch reference
    /// plus an optional alpha override (the content's StrokeAlpha / FillAlpha); everything else is a
    /// plain value.
    /// </summary>
    private sealed record Expected(string? Swatch, int? Alpha, string? Value)
    {
        public Expected OverlaidWith(Expected newer) =>
            new(newer.Swatch ?? Swatch, newer.Alpha ?? Alpha, newer.Value ?? Value);
    }

    private static readonly string[] PlainProperties = { "Visible", "StrokeWidth" };

    /// <summary>Reads one content state into "Instance.Property" → expected value.</summary>
    private static Dictionary<string, Expected> ReadState(XElement state)
    {
        Dictionary<string, Expected> result = new();
        void Set(string key, Expected value) =>
            result[key] = result.TryGetValue(key, out Expected? existing) ? existing.OverlaidWith(value) : value;

        foreach (XElement variable in state.Elements("Variable"))
        {
            string name = variable.Attribute("Name")!.Value;
            int dot = name.IndexOf('.');
            if (dot < 0)
            {
                continue;
            }
            string instance = name.Substring(0, dot);
            string property = name.Substring(dot + 1);
            string? value = variable.Element("Value")?.Value;
            if (value == null)
            {
                continue;
            }
            if (PlainProperties.Contains(property))
            {
                Set(name, new Expected(null, null, value));
            }
            else if (property is "StrokeAlpha" or "FillAlpha")
            {
                string colorProperty = property == "StrokeAlpha" ? "StrokeColor" : "FillColor";
                Set($"{instance}.{colorProperty}", new Expected(null, int.Parse(value, CultureInfo.InvariantCulture), null));
            }
        }

        foreach (XElement list in state.Elements("VariableList"))
        {
            string listName = list.Element("Name")!.Value;
            string instance = listName.Substring(0, listName.IndexOf('.'));
            foreach (XElement line in list.Element("Value")?.Elements("string") ?? Enumerable.Empty<XElement>())
            {
                // e.g. "FillColor = Components/Hazard/Styles.Accent.FillColor"
                string[] sides = line.Value.Split('=', 2);
                string property = sides[0].Trim();
                string source = sides[1].Trim();
                const string stylesPrefix = "Components/Hazard/Styles.";
                if (!source.StartsWith(stylesPrefix) || !source.EndsWith(".FillColor"))
                {
                    continue;
                }
                if (property is not ("FillColor" or "StrokeColor" or "Color"))
                {
                    continue;
                }
                string swatch = source.Substring(stylesPrefix.Length, source.Length - stylesPrefix.Length - ".FillColor".Length);
                Set($"{instance}.{property}", new Expected(swatch, null, null));
            }
        }
        return result;
    }

    private static string? Compare(GraphicalUiElement part, string property, Expected expected)
    {
        if (property == "Visible")
        {
            bool want = bool.Parse(expected.Value!);
            return part.Visible == want ? null : $"Visible is {part.Visible}, content {want}";
        }

        PropertyInfo? info = part.GetType().GetProperty(property);
        if (info == null && property == "FillColor")
        {
            // A Sprite or Text part carries the color the content puts in a Rectangle's FillColor.
            info = part.GetType().GetProperty("Color");
        }
        if (info == null && property == "StrokeWidth")
        {
            // The content draws the caret as a Rectangle; the code caret is a Sprite with no stroke.
            return null;
        }
        if (info == null)
        {
            return $"has no code property on {part.GetType().Name}";
        }

        object? actual = info.GetValue(part);
        if (property == "StrokeWidth")
        {
            float want = float.Parse(expected.Value!, CultureInfo.InvariantCulture);
            return Math.Abs(Convert.ToSingle(actual) - want) < 0.001f ? null : $"is {actual}, content {want}";
        }

        Color color = (Color)actual!;
        if (expected.Swatch != null)
        {
            Color swatch = SwatchColor(expected.Swatch);
            if (color.R != swatch.R || color.G != swatch.G || color.B != swatch.B)
            {
                return $"is {Describe(color)}, content {expected.Swatch}";
            }
        }
        int wantAlpha = expected.Alpha ?? (expected.Swatch != null ? SwatchColor(expected.Swatch).A : color.A);
        if (color.A != wantAlpha)
        {
            return $"alpha is {color.A}, content {wantAlpha}";
        }
        return null;
    }

    private static Color SwatchColor(string swatch) =>
        (Color)typeof(Hazard.HazardColors).GetProperty(swatch)!.GetValue(Hazard.HazardStyling.ActiveStyle.Colors)!;

    private static string Describe(Color color)
    {
        foreach (PropertyInfo property in typeof(Hazard.HazardColors).GetProperties())
        {
            if (property.PropertyType == typeof(Color) && property.Name is not ("TextPrimary" or "TextMuted" or "Primary"))
            {
                Color swatch = (Color)property.GetValue(Hazard.HazardStyling.ActiveStyle.Colors)!;
                if (swatch.R == color.R && swatch.G == color.G && swatch.B == color.B)
                {
                    return property.Name;
                }
            }
        }
        return $"({color.R},{color.G},{color.B},{color.A})";
    }

    private static string HazardContentFolder()
    {
        string relative = Path.Combine("Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "Hazard", "Components", "Hazard");
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }
        throw new DirectoryNotFoundException("Hazard tool content not found above " + AppContext.BaseDirectory);
    }
}
