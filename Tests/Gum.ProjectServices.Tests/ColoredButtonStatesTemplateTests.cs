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
        StandardElementsManager.Self.Initialize();
        string templates = Path.Combine(RepoPaths.Root, "Tools", "Gum.ProjectServices", "Templates");
        List<string> themeDirectories = Directory.GetDirectories(Path.Combine(templates, "FormsThemes"))
            .Append(Path.Combine(templates, "FormsTemplate"))
            .Where(directory => Directory.EnumerateFiles(directory, button + ".gucx", SearchOption.AllDirectories).Any())
            .ToList();
        themeDirectories.Select(Path.GetFileName).ShouldBe(new[] { "Editor", "FormsTemplate" }, ignoreOrder: true);

        List<string> offenders = new();
        foreach (string directory in themeDirectories)
        {
            ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(directory, "GumProject.gumx"));
            result.Success.ShouldBeTrue();
            ComponentSave component = result.Project!.Components.Single(c => c.Name.EndsWith("/" + button, StringComparison.Ordinal));
            StateSave styles = result.Project.Components
                .Single(c => c.Name == "Styles" || c.Name.EndsWith("/Styles", StringComparison.Ordinal)).DefaultState!;
            List<StateSave> states = component.Categories.Single(c => c.Name == "ButtonCategory").States;

            foreach ((string stateName, (string expectedSwatch, Func<int, int> shade)) in expectedByState)
            {
                StateSave state = states.Single(s => s.Name == stateName);
                string where = $"{component.Name} [{stateName}]";
                List<string> lines = state.VariableLists
                    .Where(list => list.GetRootName() == "VariableReferences")
                    .SelectMany(list => list.ValueAsIList.Cast<string>().Select(line => $"{list.SourceObject}: {line}"))
                    .ToList();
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
}
