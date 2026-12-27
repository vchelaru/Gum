using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using GumRuntime;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// The bundled Base theme, the plain theme that new themes are copied from. What makes it a good start is that
/// editing Styles alone changes every color and font. It exists only as tool content: there is no
/// Gum.Themes.Base package, so it is left out of the tests that compare a theme with its C# twin.
/// </summary>
public class BaseTemplateTests : BaseTestClass
{
    private const string GlyphFont = "Fonts/DejaVuSansMono.ttf";

    private static readonly string[] AccentFills = { "Accent", "AccentHover", "AccentPressed" };
    private static readonly string[] Swatches =
        { "Background", "Surface", "Border", "Text", "Muted", "Accent", "AccentHover", "AccentPressed", "TextOnAccent" };
    private static readonly string[] TextStyles =
        { "Tiny", "Small", "Normal", "Emphasis", "Strong", "H3", "H2", "H1", "Title" };

    private readonly GumProjectSave _base;
    private readonly ComponentSave _styles;

    public BaseTemplateTests()
    {
        GumExpressionService.Initialize();
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(FindThemeDirectory(), "GumProject.gumx"));
        result.Success.ShouldBeTrue();
        result.LoadErrors.ShouldBeEmpty();
        _base = result.Project!;
        ObjectFinder.Self.GumProjectSave = _base;
        _styles = _base.Components.Single(component => component.Name == "Base/Styles");
    }

    [Fact]
    public void Colors_OfEveryControlAndState_ShouldFollowStyles()
    {
        // Colors no other swatch or literal uses, so a color that was not updated stands out.
        HashSet<string> newColors = new HashSet<string>();
        for (int i = 0; i < Swatches.Length; i++)
        {
            int[] color = { 101 + i, 151 + i, 201 + i };
            newColors.Add(string.Join(",", color));
            _styles.DefaultState!.SetValue(Swatches[i] + ".FillRed", color[0], "int");
            _styles.DefaultState.SetValue(Swatches[i] + ".FillGreen", color[1], "int");
            _styles.DefaultState.SetValue(Swatches[i] + ".FillBlue", color[2], "int");
        }

        _base.ApplyAllVariableReferences();

        List<string> kept = new List<string>();
        int checkedColors = 0;
        foreach ((ElementSave element, StateSave state) in ControlStates())
        {
            foreach (VariableSave red in state.Variables.Where(variable => variable.SetsValue && variable.Name.EndsWith("Red")))
            {
                string prefix = red.Name.Substring(0, red.Name.Length - "Red".Length);
                bool isInvisibleFill = prefix.EndsWith("Fill") && Equals(state.GetValue(prefix + "Alpha"), 0);
                // The Enabled state always covers these Default values.
                bool isCoveredByEnabled = element is ComponentSave component
                    && EnabledStateReferenceRule.IsDefaultValueReferencedByEnabled(_base, component, state, red.Name);
                if (isInvisibleFill || isCoveredByEnabled)
                {
                    continue;
                }

                checkedColors++;
                string color = ColorOf(state, prefix);
                if (!newColors.Contains(color))
                {
                    kept.Add($"{element.Name} [{state.Name}] {prefix}: {color}");
                }
            }
        }

        kept.ShouldBeEmpty();
        checkedColors.ShouldBeGreaterThan(200);
    }

    // The Enabled state always covers these values, so no reference updates them and a leftover from another theme
    // is easy to miss.
    [Fact]
    public void Colors_OfDefaultCoveredByEnabled_ShouldBeStylesColors()
    {
        HashSet<string> stylesColors = Swatches.Select(swatch => ColorOf(_styles.DefaultState!, swatch + ".Fill")).ToHashSet();
        List<string> leftovers = new List<string>();
        int checkedColors = 0;
        foreach (ComponentSave component in _base.Components.Where(component => component != _styles))
        {
            StateSave state = component.DefaultState!;
            foreach (VariableSave red in state.Variables.Where(variable => variable.SetsValue && variable.Name.EndsWith("Red")
                && EnabledStateReferenceRule.IsDefaultValueReferencedByEnabled(_base, component, state, variable.Name)))
            {
                checkedColors++;
                string prefix = red.Name.Substring(0, red.Name.Length - "Red".Length);
                string color = ColorOf(state, prefix);
                if (!stylesColors.Contains(color))
                {
                    leftovers.Add($"{component.Name} {prefix}: {color}");
                }
            }
        }

        leftovers.ShouldBeEmpty();
        checkedColors.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Corners_ShouldAllHaveTheSameRadius()
    {
        ControlStates()
            .SelectMany(item => item.State.Variables.Where(variable => variable.Name.EndsWith("CornerRadius")))
            .Select(variable => Convert.ToSingle(variable.Value))
            .Distinct()
            .ShouldBe(new[] { 0f });
    }

    [Fact]
    public void FocusRings_ShouldAllUseTheTextColorAndTheSameThickness()
    {
        List<string> looks = _base.Components
            .Where(component => component.Instances.Any(instance => instance.Name == "FocusedIndicator"))
            .SelectMany(component => component.AllStates
                .SelectMany(state => References(state, "FocusedIndicator"))
                .Append("StrokeWidth " + component.DefaultState!.GetValue("FocusedIndicator.StrokeWidth")))
            .Distinct()
            .ToList();

        looks.ShouldBe(new[] { "StrokeColor = Components/Base/Styles.Text.FillColor", "StrokeWidth 2" }, ignoreOrder: true);
    }

    [Fact]
    public void Fonts_OfEveryControlAndState_ShouldFollowStyles()
    {
        HashSet<string> newFonts = new HashSet<string>();
        foreach (string style in TextStyles)
        {
            newFonts.Add($"Fonts/New{style}.ttf");
            _styles.DefaultState!.SetValue(style + ".Font", $"Fonts/New{style}.ttf", "string");
        }

        _base.ApplyAllVariableReferences();

        List<string> kept = ControlStates()
            .SelectMany(item => item.State.Variables
                .Where(variable => variable.IsFont && variable.Value is string font && font != GlyphFont && !newFonts.Contains(font))
                .Select(variable => $"{item.Element.Name} [{item.State.Name}] {variable.Name}: {variable.Value}"))
            .ToList();
        List<string> withoutFont = _base.Components.Where(component => component != _styles).Cast<ElementSave>().Concat(_base.Screens)
            .SelectMany(element => element.Instances
                .Where(instance => instance.BaseType == "Text" && element.DefaultState!.GetValue(instance.Name + ".Font") == null)
                .Select(instance => $"{element.Name}.{instance.Name}"))
            .ToList();

        kept.ShouldBeEmpty();
        withoutFont.ShouldBeEmpty("a Text with no Font uses the Text standard's, which Styles does not change");
    }

    [Fact]
    public void Look_ShouldBeFlatShapes()
    {
        // The Icon's sprite sheet and the ColorPicker's color fields are the only pictures.
        string[] withPictures = { "Base/Icon", "Base/ColorPicker" };

        _base.Components.Cast<ElementSave>().Concat(_base.Screens)
            .SelectMany(element => element.Instances
                .Where(instance => instance.BaseType == "NineSlice"
                    || (instance.BaseType == "Sprite" && !withPictures.Contains(element.Name)))
                .Select(instance => $"{element.Name}.{instance.Name}: {instance.BaseType}"))
            .ShouldBeEmpty();
        ControlStates()
            .SelectMany(item => item.State.Variables
                .Where(variable => variable.Name.Contains("Dropshadow") || variable.Name.Contains("Gradient"))
                .Select(variable => $"{item.Element.Name} [{item.State.Name}] {variable.Name}"))
            .ShouldBeEmpty();
    }

    [Theory]
    [InlineData("TextOnAccent", "Accent", 4.5)]
    [InlineData("TextOnAccent", "AccentHover", 4.5)]
    [InlineData("TextOnAccent", "AccentPressed", 4.5)]
    [InlineData("Text", "Background", 4.5)]
    [InlineData("Text", "Surface", 4.5)]
    [InlineData("Text", "Border", 4.5)]
    [InlineData("Muted", "Background", 4.5)]
    [InlineData("Muted", "Surface", 4.5)]
    [InlineData("Muted", "Border", 3)]
    public void Palette_TextOnFill_ShouldBeReadable(string text, string fill, double minimumContrast)
    {
        double first = Luminance(text);
        double second = Luminance(fill);

        ((Math.Max(first, second) + .05) / (Math.Min(first, second) + .05)).ShouldBeGreaterThanOrEqualTo(minimumContrast);
    }

    [Fact]
    public void Styles_ShouldHaveNineColorsAndNineTextStyles()
    {
        _styles.Instances.Where(instance => instance.BaseType == "Rectangle").Select(instance => instance.Name).ShouldBe(Swatches);
        _styles.Instances.Where(instance => instance.BaseType == "Text").Select(instance => instance.Name).ShouldBe(TextStyles);
    }

    [Theory]
    [InlineData("Button", "Background", "TextInstance")]
    [InlineData("ButtonIcon", "Background", "IconInstance")]
    [InlineData("CheckBox", "CheckBoxBackground", "InnerCheck")]
    [InlineData("CheckBox", "CheckBoxBackground", "DashIndicator")]
    [InlineData("ListBoxItem", "Background", "TextInstance")]
    [InlineData("MenuItem", "Background", "TextInstance")]
    [InlineData("MenuItem", "Background", "SubmenuIndicatorInstance")]
    [InlineData("RadioButton", "RadioBackground", "Radio")]
    [InlineData("TabItem", "Background", "TextInstance")]
    [InlineData("ToggleButton", "Background", "TextInstance")]
    public void TextOnAccent_ShouldBeUsedExactlyOnAccentFills(string control, string fill, string mark)
    {
        ComponentSave component = _base.Components.Single(item => item.Name == "Base/" + control);
        List<string> wrong = new List<string>();
        int onAccent = 0;
        foreach (StateSave state in component.Categories.SelectMany(category => category.States))
        {
            string? markColor = SwatchOf(state, mark);
            if (markColor == null || Equals(state.GetValue(mark + ".Visible"), false))
            {
                continue;
            }

            string? fillColor = SwatchOf(state, fill);
            bool isOnAccent = AccentFills.Contains(fillColor);
            onAccent += isOnAccent ? 1 : 0;
            if (isOnAccent != (markColor == "TextOnAccent"))
            {
                wrong.Add($"{state.Name}: {markColor} on {fillColor}");
            }
        }

        wrong.ShouldBeEmpty();
        onAccent.ShouldBeGreaterThan(0);
    }

    private IEnumerable<(ElementSave Element, StateSave State)> ControlStates() =>
        _base.Components.Where(component => component != _styles).Cast<ElementSave>().Concat(_base.Screens)
            .SelectMany(element => element.AllStates.Select(state => (element, state)));

    private static string ColorOf(StateSave state, string prefix) =>
        $"{state.GetValue(prefix + "Red")},{state.GetValue(prefix + "Green")},{state.GetValue(prefix + "Blue")}";

    private double Luminance(string swatch)
    {
        double Channel(string name)
        {
            double value = Convert.ToInt32(_styles.DefaultState!.GetValue($"{swatch}.Fill{name}")) / 255.0;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }
        return .2126 * Channel("Red") + .7152 * Channel("Green") + .0722 * Channel("Blue");
    }

    private static IEnumerable<string> References(StateSave state, string instance) =>
        state.GetVariableListSave(instance + ".VariableReferences")?.ValueAsIList?.Cast<string>() ?? Enumerable.Empty<string>();

    // The swatch the instance's Color or FillColor row names, such as Accent.
    private static string? SwatchOf(StateSave state, string instance) =>
        References(state, instance)
            .Where(row => row.StartsWith("Color =") || row.StartsWith("FillColor ="))
            .Select(row => row.Split("Styles.")[1].Split('.')[0])
            .FirstOrDefault();

    private static string FindThemeDirectory()
    {
        DirectoryInfo? current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null)
        {
            string directory = Path.Combine(current.FullName, "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "Base");
            if (Directory.Exists(directory))
            {
                return directory;
            }
            current = current.Parent;
        }
        throw new InvalidOperationException("Base theme not found above " + AppContext.BaseDirectory);
    }
}
