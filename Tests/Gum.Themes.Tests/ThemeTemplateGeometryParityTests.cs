using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Themes.Tests;

/// <summary>
/// A Forms control looks the same in its code theme (Themes/Gum.Themes.&lt;Name&gt;.*) and its Add Forms
/// template (Tools/Gum.ProjectServices/Templates/FormsThemes/&lt;Name&gt;). Colors are pinned elsewhere; this
/// compares geometry: size and units, corner radius, stroke width, X and font size.
/// </summary>
/// <remarks>
/// Known differences left on purpose, each needing more than a value change:
/// <list type="bullet">
/// <item>Meadow ToggleButton: the code visual has a 2.5px border and a focus ring; the template has neither
/// instance, so adding them means new state wiring.</item>
/// <item>Meadow ListBox and ScrollViewer: the template has a FocusedIndicator ring; the code visuals have none.
/// TemplateOnlyFocusRing_ShouldFollowBodyRadius keeps that ring's corners in step with the body.</item>
/// <item>Meadow ListBoxItem: the code visual draws a 2px inset outline on a selected row; the template has no
/// such instance.</item>
/// <item>Meadow ScrollBarThumb: the template has a FocusedIndicator ring; the code thumb has none.</item>
/// <item>Meadow SliderThumb: the template body has a 2px teal border; the code body is a plain filled circle.
/// Both read as a deliberate look, so the body stroke is not compared.</item>
/// <item>Text inside a TextBox/PasswordBox clip container: the two sides offset the clip container differently,
/// so the text X values are not comparable one to one.</item>
/// </list>
/// </remarks>
public class ThemeTemplateGeometryParityTests
{
    // Theme, code visual, a shape in it, the template file, that template's matching instance, and the
    // properties compared: W/H = size with units, R = corner radius, S = stroke width, X = left offset,
    // F = font size.
    public static IEnumerable<object[]> ShapePairs()
    {
        yield return new object[] { "Meadow", typeof(Meadow.ButtonVisual), "MeadowFill", "Button", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.ButtonVisual), "MeadowFocusRing", "Button", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ToggleButtonVisual), "MeadowToggleFill", "ToggleButton", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "MeadowBoxFill", "CheckBox", "CheckBoxBackground", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "MeadowBoxBorder", "CheckBox", "BoxBorder", "W,H,R,S,X" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "MeadowBoxFocusRing", "CheckBox", "FocusedIndicator", "W,H,R,S,X" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "MeadowCheckGlyph", "CheckBox", "InnerCheck", "W,H,F" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "MeadowDashIndicator", "CheckBox", "DashIndicator", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "TextInstance", "CheckBox", "TextInstance", "W" };
        yield return new object[] { "Meadow", typeof(Meadow.RadioButtonVisual), "MeadowRadioOuterFill", "RadioButton", "RadioBackground", "W,H,S,X" };
        yield return new object[] { "Meadow", typeof(Meadow.RadioButtonVisual), "MeadowRadioInnerDot", "RadioButton", "Radio", "W,H" };
        yield return new object[] { "Meadow", typeof(Meadow.RadioButtonVisual), "MeadowRadioFocusRing", "RadioButton", "FocusedIndicator", "W,H,S,X" };
        yield return new object[] { "Meadow", typeof(Meadow.RadioButtonVisual), "TextInstance", "RadioButton", "TextInstance", "W,X" };
        yield return new object[] { "Meadow", typeof(Meadow.ComboBoxVisual), "MeadowComboFill", "ComboBox", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.ComboBoxVisual), "MeadowComboBorder", "ComboBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ComboBoxVisual), "MeadowComboFocusRing", "ComboBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ComboBoxVisual), "MeadowDropdownGlyph", "ComboBox", "IconInstance", "W,H,F" };
        yield return new object[] { "Meadow", typeof(Meadow.ListBoxVisual), "MeadowListBoxFill", "ListBox", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.ListBoxVisual), "MeadowListBoxBorder", "ListBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ListBoxItemVisual), "MeadowListItemFill", "ListBoxItem", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.ScrollViewerVisual), "MeadowScrollViewerFill", "ScrollViewer", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.ScrollViewerVisual), "MeadowScrollViewerBorder", "ScrollViewer", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.TextBoxVisual), "MeadowTextInputFill", "TextBox", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.TextBoxVisual), "MeadowTextInputBorder", "TextBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.TextBoxVisual), "MeadowTextInputFocusRing", "TextBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.PasswordBoxVisual), "MeadowTextInputFill", "PasswordBox", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.PasswordBoxVisual), "MeadowTextInputBorder", "PasswordBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.PasswordBoxVisual), "MeadowTextInputFocusRing", "PasswordBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.TabItemVisual), "MeadowTabFill", "TabItem", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.TabItemVisual), "MeadowTabBorder", "TabItem", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.TabItemVisual), "MeadowTabFocusRing", "TabItem", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.TabControlVisual), "MeadowTabControlFill", "TabControl", "ContentBackground", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.TabControlVisual), "MeadowTabControlBorder", "TabControl", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.SliderVisual), "MeadowSliderTrack", "Slider", "TrackBackground", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.SliderThumbVisual), "MeadowSliderThumbBody", "SliderThumb", "Body", "W,H" };
        yield return new object[] { "Meadow", typeof(Meadow.SliderThumbVisual), "MeadowSliderThumbFocusRing", "SliderThumb", "FocusedIndicator", "W,H,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ScrollBarThumbVisual), "MeadowScrollThumbBody", "ScrollBarThumb", "Background", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ProgressBarVisual), "IndicatorInstance", "ProgressBar", "IndicatorInstance", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.MenuVisual), "MeadowMenuBottomSeparator", "Menu", "BottomSeparator", "W,H" };
        yield return new object[] { "Meadow", typeof(Meadow.MenuItemVisual), "MeadowMenuItemFill", "MenuItem", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.SplitterVisual), "MeadowSplitterFill", "Splitter", "LineInstance", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.WindowVisual), "MeadowWindowFill", "Window", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.WindowVisual), "MeadowWindowBorder", "Window", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.WindowVisual), "MeadowWindowTitleBarSeparator", "Window", "TitleBarSeparator", "W,H" };
    }

    [Theory]
    [MemberData(nameof(ShapePairs))]
    public void TemplateShape_ShouldMatchCodeVisualGeometry(string theme, Type visualType, string codeShape, string templateFile, string templateInstance, string properties)
    {
        GraphicalUiElement visual = (GraphicalUiElement)CreateWithDefaults(visualType);
        GraphicalUiElement shape = Descendants(visual).FirstOrDefault(c => c.Name == codeShape)
            ?? throw new InvalidOperationException($"{visualType.Name} has no {codeShape}");
        Dictionary<string, string> template = ReadDefaultState(theme, templateFile, out List<string> instanceOrder);
        instanceOrder.ShouldContain(templateInstance, $"{theme}/{templateFile}.gucx has no {templateInstance}");
        // An unset CornerRadius is the Rectangle default, 0. Adding 0 turns a stored -0 into 0.
        string Raw(string name) =>
            !template.TryGetValue(templateInstance + "." + name, out string? value) ? (name == "CornerRadius" ? "0" : "unset")
            : float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? (number + 0f).ToString(CultureInfo.InvariantCulture)
            : value;

        List<string> code = new();
        List<string> fromTemplate = new();
        void Add(string name, object codeValue, string templateValue)
        {
            code.Add($"{name} {Convert.ToString(codeValue, CultureInfo.InvariantCulture)}");
            fromTemplate.Add($"{name} {templateValue}");
        }
        foreach (string property in properties.Split(','))
        {
            switch (property)
            {
                case "W":
                    Add("Width", shape.Width + 0f, Raw("Width"));
                    Add("WidthUnits", (int)shape.WidthUnits, Raw("WidthUnits"));
                    break;
                case "H":
                    Add("Height", shape.Height + 0f, Raw("Height"));
                    Add("HeightUnits", (int)shape.HeightUnits, Raw("HeightUnits"));
                    break;
                case "R": Add("CornerRadius", CornerRadius(shape), Raw("CornerRadius")); break;
                case "S": Add("StrokeWidth", StrokeWidth(shape), Raw("StrokeWidth")); break;
                case "X": Add("X", shape.X + 0f, Raw("X")); break;
                case "F": Add("FontSize", ((TextRuntime)shape).FontSize, Raw("FontSize")); break;
                default: throw new ArgumentException(property);
            }
        }

        string.Join(", ", fromTemplate).ShouldBe(string.Join(", ", code),
            $"{theme}/{templateFile}.gucx's {templateInstance} must match {visualType.Name}'s {codeShape}");
    }

    // A focus ring the code visual doesn't have still has to hug the template's body: its corner radius is the
    // body's plus the inset, as every code ring is built.
    [Theory]
    [InlineData("Meadow", "ListBox", "BorderInstance")]
    [InlineData("Meadow", "ScrollViewer", "BorderInstance")]
    public void TemplateOnlyFocusRing_ShouldFollowBodyRadius(string theme, string templateFile, string body)
    {
        Dictionary<string, string> template = ReadDefaultState(theme, templateFile, out _);
        float Get(string name) => float.Parse(template[name], CultureInfo.InvariantCulture);
        float inset = (Get("FocusedIndicator.Width") - Get(body + ".Width")) / 2f;

        Get("FocusedIndicator.CornerRadius").ShouldBe(Get(body + ".CornerRadius") + inset,
            $"{theme}/{templateFile}.gucx's FocusedIndicator must round like its {body} plus the {inset}px inset");
    }

    private static IEnumerable<GraphicalUiElement> Descendants(GraphicalUiElement parent)
    {
        foreach (GraphicalUiElement child in parent.Children.OfType<GraphicalUiElement>())
        {
            yield return child;
            foreach (GraphicalUiElement grandchild in Descendants(child))
            {
                yield return grandchild;
            }
        }
    }

    private static float CornerRadius(GraphicalUiElement shape) => shape is RectangleRuntime rectangle ? rectangle.CornerRadius : 0f;

    private static float StrokeWidth(GraphicalUiElement shape) => shape switch
    {
        RectangleRuntime rectangle => rectangle.StrokeWidth,
        CircleRuntime circle => circle.StrokeWidth,
        _ => 0f,
    };

    private static Dictionary<string, string> ReadDefaultState(string theme, string templateFile, out List<string> instanceOrder)
    {
        string relative = Path.Combine("Tools", "Gum.ProjectServices", "Templates", "FormsThemes", theme, "Components", theme, templateFile + ".gucx");
        string? path = null;
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null && path == null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            path = File.Exists(candidate) ? candidate : null;
        }
        XElement root = XDocument.Load(path ?? throw new FileNotFoundException(relative)).Root!;
        instanceOrder = root.Elements("Instance").Select(i => (string)i.Attribute("Name")!).ToList();
        return root.Element("State")!.Elements("Variable")
            .ToDictionary(v => (string)v.Attribute("Name")!, v => (string?)v.Element("Value") ?? "");
    }

    private static object CreateWithDefaults(Type type)
    {
        ConstructorInfo ctor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        object?[] args = ctor.GetParameters()
            .Select(p => p.HasDefaultValue ? p.DefaultValue : null)
            .ToArray();
        return ctor.Invoke(args);
    }
}
