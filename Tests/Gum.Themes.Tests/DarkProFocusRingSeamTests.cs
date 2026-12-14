using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Themes.Tests;

/// <summary>
/// A DarkPro focus ring sits 1px outside the control's 1px border. Two abutting 1px strokes leave a
/// thin seam along the corner arcs, where each stroke only half-covers the same pixels and the
/// background shows through both. A 1.5px ring covers the arc and its inner edge ends inside the
/// border's solid stroke; 2px would stack its anti-aliased inner edge on the border's.
/// </summary>
public class DarkProFocusRingSeamTests
{
    public static IEnumerable<object[]> VisualTypes()
    {
        yield return new object[] { typeof(DarkPro.ButtonVisual) };
        yield return new object[] { typeof(DarkPro.CheckBoxVisual) };
        yield return new object[] { typeof(DarkPro.ComboBoxVisual) };
        yield return new object[] { typeof(DarkPro.ListBoxVisual) };
        yield return new object[] { typeof(DarkPro.PasswordBoxVisual) };
        yield return new object[] { typeof(DarkPro.RadioButtonVisual) };
        yield return new object[] { typeof(DarkPro.ScrollViewerVisual) };
        yield return new object[] { typeof(DarkPro.TabItemVisual) };
        yield return new object[] { typeof(DarkPro.TextBoxVisual) };
        yield return new object[] { typeof(DarkPro.ToggleButtonVisual) };
    }

    [Theory]
    [MemberData(nameof(VisualTypes))]
    public void FocusRing_ShouldOverlapBorderByHalfAPixel(Type visualType)
    {
        GraphicalUiElement visual = (GraphicalUiElement)CreateWithDefaults(visualType);

        GraphicalUiElement ring = visual.Children
            .OfType<GraphicalUiElement>()
            .Single(c => c.Name != null && c.Name.EndsWith("FocusRing"));

        float strokeWidth = ring switch
        {
            RectangleRuntime rectangle => rectangle.StrokeWidth,
            CircleRuntime circle => circle.StrokeWidth,
            _ => throw new InvalidOperationException($"Unexpected focus ring type {ring.GetType().Name}"),
        };

        strokeWidth.ShouldBe(1.5f, $"{visualType.Name}'s focus ring abuts its 1px border, so its stroke must be 1.5px to cover the corner seam");
    }

    [Theory]
    [MemberData(nameof(VisualTypes))]
    public void FocusRing_ShouldDrawAboveTheBodyShapes(Type visualType)
    {
        // A body drawn after the ring paints its anti-aliased corner pixels over the ring, which leaves
        // a seam at the corners even at 1.5px.
        GraphicalUiElement visual = (GraphicalUiElement)CreateWithDefaults(visualType);
        List<GraphicalUiElement> children = visual.Children.OfType<GraphicalUiElement>().ToList();

        int ringIndex = children.FindIndex(c => c.Name != null && c.Name.EndsWith("FocusRing"));
        int lastBodyShape = children.FindLastIndex(c => c.Name != null && (c.Name.EndsWith("Fill") || c.Name.EndsWith("Border")));
        lastBodyShape.ShouldBeGreaterThanOrEqualTo(0, $"{visualType.Name} has no fill or border shape");

        ringIndex.ShouldBeGreaterThan(lastBodyShape, $"{visualType.Name}'s focus ring must be added after its fill and border");
    }

    // The template side is checked by ThemeFocusIndicatorTests (#7459): the ring stays inside the control.
    [Theory]
    [InlineData(typeof(DarkPro.CheckBoxVisual))]
    [InlineData(typeof(DarkPro.RadioButtonVisual))]
    public void FocusRing_BesideALabel_ShouldStayInsideTheControl(Type visualType)
    {
        GraphicalUiElement visual = (GraphicalUiElement)CreateWithDefaults(visualType);
        visual.UpdateLayout();
        GraphicalUiElement ring = visual.Children.OfType<GraphicalUiElement>().Single(c => c.Name != null && c.Name.EndsWith("FocusRing"));

        string bounds = $"ring x {ring.AbsoluteLeft}..{ring.AbsoluteLeft + ring.GetAbsoluteWidth()} y {ring.AbsoluteTop}..{ring.AbsoluteTop + ring.GetAbsoluteHeight()}, " +
            $"control x {visual.AbsoluteLeft}..{visual.AbsoluteLeft + visual.GetAbsoluteWidth()} y {visual.AbsoluteTop}..{visual.AbsoluteTop + visual.GetAbsoluteHeight()}";
        bool inside = ring.AbsoluteLeft >= visual.AbsoluteLeft && ring.AbsoluteTop >= visual.AbsoluteTop
            && ring.AbsoluteLeft + ring.GetAbsoluteWidth() <= visual.AbsoluteLeft + visual.GetAbsoluteWidth()
            && ring.AbsoluteTop + ring.GetAbsoluteHeight() <= visual.AbsoluteTop + visual.GetAbsoluteHeight();
        inside.ShouldBeTrue($"{visualType.Name}: {bounds}");
    }

    // Code visual, its ring's body shape, the Add Forms template file and that template's body instance.
    // ButtonIcon has no code visual.
    public static IEnumerable<object[]> TemplatePairs()
    {
        yield return new object[] { typeof(DarkPro.ButtonVisual), "DarkProBorder", "Button", "Background" };
        yield return new object[] { typeof(DarkPro.ToggleButtonVisual), "DarkProToggleBorder", "ToggleButton", "Background" };
        yield return new object[] { typeof(DarkPro.CheckBoxVisual), "DarkProBoxBorder", "CheckBox", "BoxBorder" };
        yield return new object[] { typeof(DarkPro.ComboBoxVisual), "DarkProComboBorder", "ComboBox", "BorderInstance" };
        yield return new object[] { typeof(DarkPro.ListBoxVisual), "DarkProListBoxBorder", "ListBox", "BorderInstance" };
        yield return new object[] { typeof(DarkPro.PasswordBoxVisual), "DarkProTextInputBorder", "PasswordBox", "BorderInstance" };
        yield return new object[] { typeof(DarkPro.RadioButtonVisual), "DarkProRadioOuterFill", "RadioButton", "RadioBackground" };
        yield return new object[] { typeof(DarkPro.ScrollViewerVisual), "DarkProScrollViewerBorder", "ScrollViewer", "BorderInstance" };
        yield return new object[] { typeof(DarkPro.SliderThumbVisual), "DarkProSliderThumbBody", "SliderThumb", "Body" };
        yield return new object[] { typeof(DarkPro.TabItemVisual), "DarkProTabBorder", "TabItem", "BorderInstance" };
        yield return new object[] { typeof(DarkPro.TextBoxVisual), "DarkProTextInputBorder", "TextBox", "BorderInstance" };
    }

    [Theory]
    [MemberData(nameof(TemplatePairs))]
    public void TemplateFocusRing_ShouldMatchCodeVisualRing(Type visualType, string codeBody, string templateFile, string templateBody)
    {
        GraphicalUiElement visual = (GraphicalUiElement)CreateWithDefaults(visualType);
        List<GraphicalUiElement> children = visual.Children.OfType<GraphicalUiElement>().ToList();
        GraphicalUiElement ring = children.Single(c => c.Name != null && c.Name.EndsWith("FocusRing"));
        GraphicalUiElement body = children.Single(c => c.Name == codeBody);
        string code = Describe(
            Outset(ring.Width, body.Width, ring.X, body.X, ring.WidthUnits == Gum.DataTypes.DimensionUnitType.Absolute),
            CornerRadius(ring) - CornerRadius(body),
            StrokeWidth(ring),
            children.IndexOf(ring) > children.IndexOf(body),
            StrokeWidth(body));

        Dictionary<string, string> template = ReadDefaultState(templateFile, out List<string> instanceOrder);
        float Get(string name) => template.TryGetValue(name, out string? value) ? float.Parse(value, CultureInfo.InvariantCulture) : 0f;
        bool absolute = !template.TryGetValue("FocusedIndicator.WidthUnits", out string? units) || units == "0";
        string fromTemplate = Describe(
            Outset(Get("FocusedIndicator.Width"), Get(templateBody + ".Width"), Get("FocusedIndicator.X"), Get(templateBody + ".X"), absolute),
            Get("FocusedIndicator.CornerRadius") - Get(templateBody + ".CornerRadius"),
            Get("FocusedIndicator.StrokeWidth"),
            instanceOrder.IndexOf("FocusedIndicator") > instanceOrder.IndexOf(templateBody),
            Get(templateBody + ".StrokeWidth"));

        fromTemplate.ShouldBe(code, $"DarkPro/{templateFile}.gucx's FocusedIndicator must match {visualType.Name}'s focus ring");
    }

    // Code visual, a shape in it, the Add Forms template file, that template's matching instance, and the
    // properties compared: W/H = size with units, R = corner radius, S = stroke width, X = left offset,
    // F = font size.
    public static IEnumerable<object[]> ShapePairs()
    {
        yield return new object[] { typeof(DarkPro.ButtonVisual), "DarkProBorder", "Button", "Background", "W,H,R,S" };
        yield return new object[] { typeof(DarkPro.ToggleButtonVisual), "DarkProToggleBorder", "ToggleButton", "Background", "W,H,R,S" };
        yield return new object[] { typeof(DarkPro.CheckBoxVisual), "DarkProBoxBorder", "CheckBox", "BoxBorder", "W,H,R,S,X" };
        yield return new object[] { typeof(DarkPro.CheckBoxVisual), "DarkProBoxFill", "CheckBox", "CheckBoxBackground", "W,H,R,X" };
        yield return new object[] { typeof(DarkPro.CheckBoxVisual), "DarkProDashIndicator", "CheckBox", "DashIndicator", "W,H,R" };
        yield return new object[] { typeof(DarkPro.CheckBoxVisual), "DarkProCheckGlyph", "CheckBox", "InnerCheck", "F" };
        yield return new object[] { typeof(DarkPro.CheckBoxVisual), "TextInstance", "CheckBox", "TextInstance", "W" };
        yield return new object[] { typeof(DarkPro.RadioButtonVisual), "DarkProRadioOuterFill", "RadioButton", "RadioBackground", "W,H,S,X" };
        yield return new object[] { typeof(DarkPro.RadioButtonVisual), "DarkProRadioInnerDot", "RadioButton", "Radio", "W,H" };
        yield return new object[] { typeof(DarkPro.RadioButtonVisual), "TextInstance", "RadioButton", "TextInstance", "W" };
        yield return new object[] { typeof(DarkPro.ComboBoxVisual), "DarkProComboBorder", "ComboBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { typeof(DarkPro.ListBoxVisual), "DarkProListBoxBorder", "ListBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { typeof(DarkPro.ScrollViewerVisual), "DarkProScrollViewerBorder", "ScrollViewer", "BorderInstance", "W,H,R,S" };
        yield return new object[] { typeof(DarkPro.TextBoxVisual), "DarkProTextInputBorder", "TextBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { typeof(DarkPro.PasswordBoxVisual), "DarkProTextInputBorder", "PasswordBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { typeof(DarkPro.TabItemVisual), "DarkProTabBorder", "TabItem", "BorderInstance", "W,H,R,S" };
        yield return new object[] { typeof(DarkPro.SliderThumbVisual), "DarkProSliderThumbBody", "SliderThumb", "Body", "W,H,S" };
        yield return new object[] { typeof(DarkPro.ScrollBarThumbVisual), "DarkProScrollThumbBody", "ScrollBarThumb", "Body", "W,H,R,S" };
        yield return new object[] { typeof(DarkPro.ListBoxItemVisual), "DarkProListItemFill", "ListBoxItem", "Background", "W,H,R" };
        yield return new object[] { typeof(DarkPro.MenuItemVisual), "DarkProMenuItemFill", "MenuItem", "Background", "W,H,R" };
        yield return new object[] { typeof(DarkPro.MenuVisual), "DarkProMenuBottomSeparator", "Menu", "BottomSeparator", "W,H" };
        yield return new object[] { typeof(DarkPro.SplitterVisual), "DarkProSplitterFill", "Splitter", "LineInstance", "W,H,R" };
        yield return new object[] { typeof(DarkPro.WindowVisual), "DarkProWindowTitleBarSeparator", "Window", "TitleBarSeparator", "W,H" };
        yield return new object[] { typeof(DarkPro.ProgressBarVisual), "ProgressBarBorder", "ProgressBar", "BorderInstance", "W,H,R,S" };
    }

    [Theory]
    [MemberData(nameof(ShapePairs))]
    public void TemplateShape_ShouldMatchCodeVisualGeometry(Type visualType, string codeShape, string templateFile, string templateInstance, string properties)
    {
        GraphicalUiElement visual = (GraphicalUiElement)CreateWithDefaults(visualType);
        GraphicalUiElement shape = Descendants(visual).FirstOrDefault(c => c.Name == codeShape)
            ?? throw new InvalidOperationException($"{visualType.Name} has no {codeShape}");
        Dictionary<string, string> template = ReadDefaultState(templateFile, out List<string> instanceOrder);
        instanceOrder.ShouldContain(templateInstance, $"DarkPro/{templateFile}.gucx has no {templateInstance}");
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
                    Add("Width", shape.Width, Raw("Width"));
                    Add("WidthUnits", (int)shape.WidthUnits, Raw("WidthUnits"));
                    break;
                case "H":
                    Add("Height", shape.Height, Raw("Height"));
                    Add("HeightUnits", (int)shape.HeightUnits, Raw("HeightUnits"));
                    break;
                case "R": Add("CornerRadius", CornerRadius(shape), Raw("CornerRadius")); break;
                case "S": Add("StrokeWidth", StrokeWidth(shape), Raw("StrokeWidth")); break;
                case "X": Add("X", shape.X, Raw("X")); break;
                case "F": Add("FontSize", ((TextRuntime)shape).FontSize, Raw("FontSize")); break;
                default: throw new ArgumentException(property);
            }
        }

        string.Join(", ", fromTemplate).ShouldBe(string.Join(", ", code),
            $"DarkPro/{templateFile}.gucx's {templateInstance} must match {visualType.Name}'s {codeShape}");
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

    // Draw order only matters when the ring touches the body's stroke; a ring with a gap can sit either side.
    private static string Describe(float? outset, float radiusOverBody, float stroke, bool drawsAboveBody, float bodyStroke) =>
        $"outset {(outset?.ToString(CultureInfo.InvariantCulture) ?? "off-center")}, radius +{radiusOverBody.ToString(CultureInfo.InvariantCulture)}, " +
        $"stroke {stroke.ToString(CultureInfo.InvariantCulture)}" + (outset <= bodyStroke ? $", above body {drawsAboveBody}" : "");

    // Per-side distance from the body's edge to the ring's edge, or null when the ring isn't centered on the body.
    private static float? Outset(float ringWidth, float bodyWidth, float ringX, float bodyX, bool leftAnchored)
    {
        float outset = (ringWidth - bodyWidth) / 2f;
        if (leftAnchored && bodyX - ringX != outset)
        {
            return null;
        }
        return outset;
    }

    private static float CornerRadius(GraphicalUiElement shape) => shape is RectangleRuntime rectangle ? rectangle.CornerRadius : 0f;

    private static float StrokeWidth(GraphicalUiElement shape) => shape switch
    {
        RectangleRuntime rectangle => rectangle.StrokeWidth,
        CircleRuntime circle => circle.StrokeWidth,
        _ => 0f,
    };

    private static Dictionary<string, string> ReadDefaultState(string templateFile, out List<string> instanceOrder)
    {
        string relative = Path.Combine("Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "DarkPro", "Components", "DarkPro", templateFile + ".gucx");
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
