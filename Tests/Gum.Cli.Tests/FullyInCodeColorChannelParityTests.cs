using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Gum.Cli.Tests;

[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FullyInCodeColorChannelParityTests : GeneratedFormsConstructionHarness
{
    public FullyInCodeColorChannelParityTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    // Every color channel a standard declares (plain, Stroke, Fill, Dropshadow, gradient), set alone and all
    // together, on an instance in the default state and in category states, and on a Gum Forms template's child.
    // A v3 Rectangle or Circle declares no plain Red/Green/Blue/Alpha, so those are not authored here (#8696).
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_ColorChannelsInStates_MatchByName(OutputLibrary outputLibrary)
    {
        string[] channels = ColorChannels;
        string[] families = { "", "Stroke", "Fill", "Dropshadow" };
        string[] gradientSuffixes = { "", "1", "2" };
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            foreach (string standardName in new[] { "Rectangle", "Circle", "Polygon", "Text", "Sprite", "NineSlice" })
            {
                StandardElementSave standard = project.StandardElements.SingleOrDefault(item => item.Name == standardName)
                    .ShouldNotBeNull(standardName + " in " + string.Join(",", project.StandardElements.Select(item => item.Name)));
                List<string> declared = families
                    .SelectMany(family => gradientSuffixes.Select(suffix => (family, suffix)))
                    .SelectMany(pair => channels.Select(channel => pair.family + channel + pair.suffix))
                    .Where(name => standard.DefaultState!.Variables.Any(item => item.Name == name))
                    .ToList();
                declared.ShouldNotBeEmpty(standardName);
                ComponentSave component = AddComponent(project, "Channels/On" + standardName, "Container", ("Item", standardName));
                foreach (string name in declared.Where(item => item.Contains("Blue")))
                {
                    SetValue(component, "Item." + name, "int", 30);
                }
                AddChannelStates(component, "Item.", declared, channels);
            }

            // Template components are Gum Forms output; legacy MonoGame is out of scope for them.
            if (outputLibrary == OutputLibrary.GumForms)
            {
                ComponentSave button = AddComponent(project, "Channels/TintedButton", "Controls/ButtonStandard", ("Extra", "Container"));
                AddChannelStates(button, "Background.", channels.ToList(), channels);
            }
        }, element => element.Name.StartsWith("Channels/"));

        // Non-color values are left out: the template's hidden children differ in layout for an unrelated reason
        // (#8699). Anything else (a build failure, a missing state property, different children) still fails.
        List<string> colorDifferences = differences
            .Where(item => !Regex.IsMatch(item, @"\.\w+: by-name=") || Regex.IsMatch(item, @"\.\w*(Red|Green|Blue|Alpha|Color)\w*: by-name="))
            .ToList();
        colorDifferences.ShouldBeEmpty($"{colorDifferences.Count} differences:\n" + string.Join("\n", colorDifferences.Take(100)));
    }

    private static readonly string[] ColorChannels = { "Red", "Green", "Blue", "Alpha" };

    // One state per channel setting only that channel of every declared family, and one setting all of them.
    private static void AddChannelStates(ComponentSave component, string prefix, List<string> declared, string[] channels)
    {
        StateSaveCategory category = new StateSaveCategory { Name = "Tint" };
        foreach (string channel in channels.Append("All"))
        {
            StateSave state = new StateSave { Name = "Only" + channel, ParentContainer = component };
            foreach (string name in declared.Where(item => channel == "All" || item.Contains(channel)))
            {
                int value = 10 + 20 * System.Array.FindIndex(channels, item => name.Contains(item));
                state.Variables.Add(new VariableSave { Name = prefix + name, Type = "int", Value = value, SetsValue = true });
            }
            category.States.Add(state);
        }
        component.Categories.Add(category);
    }
}
