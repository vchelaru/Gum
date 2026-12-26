using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #9930: the red and green buttons keep their own hue while hovered or pressed instead of taking
/// the project's Primary color.
/// </summary>
public class ColoredButtonStatesTemplateTests
{
    [Theory]
    [InlineData("ButtonDeny", "Danger")]
    [InlineData("ButtonConfirm", "Success")]
    public void HoverAndPressedStates_ShouldShadeTheButtonsOwnColor(string button, string swatch)
    {
        // The V3 shading of Styling.Colors.PercentLighten and PercentDarken (Adjust +15 / -15).
        Dictionary<string, (string Swatch, Func<int, int> Shade)> expectedByState = new()
        {
            ["Highlighted"] = (swatch + "Light", channel => (int)(channel + (255 - channel) * 0.15f)),
            ["HighlightedFocused"] = (swatch + "Light", channel => (int)(channel + (255 - channel) * 0.15f)),
            ["Pushed"] = (swatch + "Dark", channel => (int)(channel * 0.85f)),
        };

        List<string> offenders = new();
        foreach ((GumProjectSave project, ComponentSave component) in LoadFromEveryThemeWith(button))
        {
            StateSave styles = project.Components
                .Single(c => c.Name == "Styles" || c.Name.EndsWith("/Styles", StringComparison.Ordinal)).DefaultState!;
            List<StateSave> states = ButtonStates(component);

            foreach ((string stateName, (string expectedSwatch, Func<int, int> shade)) in expectedByState)
            {
                StateSave state = states.Single(s => s.Name == stateName);
                string where = $"{component.Name} [{stateName}]";
                List<string> lines = ReferenceLines(state);
                offenders.AddRange(lines.Where(line => line.Contains("Styles.Primary")).Select(line => $"{where} {line}"));
                if (!lines.Any(line => line.StartsWith("Background: Color = ") && line.EndsWith($"/Styles.{expectedSwatch}.FillColor")))
                {
                    offenders.Add($"{where} Background does not reference {expectedSwatch}");
                }

                foreach (string channel in new[] { "Red", "Green", "Blue" })
                {
                    int expected = shade(Convert.ToInt32(styles.GetValue($"{swatch}.Fill{channel}")));
                    int actual = Convert.ToInt32(state.GetValue($"Background.{channel}"));
                    if (actual != expected)
                    {
                        offenders.Add($"{where} Background.{channel} is {actual}, expected {expected}");
                    }
                }
            }
        }

        offenders.ShouldBeEmpty();
    }

    /// <summary>
    /// #9932: text on the green and red fills is white. The Editor theme's gray TextPrimary is meant
    /// for its dark controls and is unreadable on these.
    /// </summary>
    [Theory]
    [InlineData("ButtonDeny")]
    [InlineData("ButtonConfirm")]
    public void TextOnTheColoredFill_ShouldBeWhite(string button)
    {
        List<string> offenders = new();
        foreach ((GumProjectSave _, ComponentSave component) in LoadFromEveryThemeWith(button))
        {
            foreach (StateSave state in ButtonStates(component).Where(s => !s.Name.StartsWith("Disabled", StringComparison.Ordinal)))
            {
                bool referencesWhite = ReferenceLines(state)
                    .Any(line => line.StartsWith("TextInstance: Color = ") && line.EndsWith("/Styles.White.FillColor"));
                bool storesWhite = new[] { "Red", "Green", "Blue" }
                    .All(channel => Convert.ToInt32(state.GetValue($"TextInstance.{channel}")) == 255);
                if (!referencesWhite || !storesWhite)
                {
                    offenders.Add($"{component.Name} [{state.Name}]");
                }
            }
        }

        offenders.ShouldBeEmpty();
    }

    private static List<StateSave> ButtonStates(ComponentSave component) =>
        component.Categories.Single(c => c.Name == "ButtonCategory").States;

    private static List<string> ReferenceLines(StateSave state) => state.VariableLists
        .Where(list => list.GetRootName() == "VariableReferences")
        .SelectMany(list => list.ValueAsIList.Cast<string>().Select(line => $"{list.SourceObject}: {line}"))
        .ToList();

    private static List<(GumProjectSave Project, ComponentSave Component)> LoadFromEveryThemeWith(string button)
    {
        StandardElementsManager.Self.Initialize();
        string templates = Path.Combine(RepoPaths.Root, "Tools", "Gum.ProjectServices", "Templates");
        List<string> themeDirectories = Directory.GetDirectories(Path.Combine(templates, "FormsThemes"))
            .Append(Path.Combine(templates, "FormsTemplate"))
            .Where(directory => Directory.EnumerateFiles(directory, button + ".gucx", SearchOption.AllDirectories).Any())
            .ToList();
        themeDirectories.Select(Path.GetFileName).ShouldBe(new[] { "Editor", "FormsTemplate" }, ignoreOrder: true);

        List<(GumProjectSave, ComponentSave)> loaded = new();
        foreach (string directory in themeDirectories)
        {
            ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(directory, "GumProject.gumx"));
            result.Success.ShouldBeTrue();
            loaded.Add((result.Project!, result.Project!.Components.Single(c => c.Name.EndsWith("/" + button, StringComparison.Ordinal))));
        }
        return loaded;
    }
}
