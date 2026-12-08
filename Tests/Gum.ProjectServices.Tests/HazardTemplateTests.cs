using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Validates the bundled Hazard theme template (#4135, the second theme ported to Add Forms
/// tool content after Bubblegum). Mirrors <see cref="BubblegumTemplateTests"/> - see that class
/// for the reasoning behind each check.
/// </summary>
public class HazardTemplateTests
{
    private static readonly string[] RetiredStandards = { "ColoredRectangle", "RoundedRectangle", "ColoredCircle" };
    private static readonly string[] LegacyColorChannels = { "Red", "Green", "Blue", "Alpha" };

    private static GumProjectSave LoadHazard()
    {
        StandardElementsManager.Self.Initialize();

        string hazardDir = Path.Combine(FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "Hazard");
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(hazardDir, "GumProject.gumx"));

        result.Success.ShouldBeTrue();
        result.LoadErrors.ShouldBeEmpty();
        return result.Project!;
    }

    private static GumProjectSave LoadFormsTemplate()
    {
        StandardElementsManager.Self.Initialize();

        string formsTemplateDir = Path.Combine(FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate");
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(formsTemplateDir, "GumProject.gumx"));

        result.Success.ShouldBeTrue();
        result.LoadErrors.ShouldBeEmpty();
        return result.Project!;
    }

    [Fact]
    public void Load_SharedBehaviorReferences_ShouldResolveWithNoSourceFileMissing()
    {
        // Both themes link the same ~24 behaviors from Templates/FormsBehaviors/ via
        // BehaviorReference.SourcePath (#4070) instead of each keeping its own physical copy.
        GumProjectSave hazard = LoadHazard();
        GumProjectSave formsTemplate = LoadFormsTemplate();

        hazard.Behaviors.ShouldNotBeEmpty();
        formsTemplate.Behaviors.ShouldNotBeEmpty();
        hazard.Behaviors.ShouldAllBe(b => !b.IsSourceFileMissing, customMessage:
            "every Hazard behavior reference (shared or theme-local) must resolve to a real file");
        formsTemplate.Behaviors.ShouldAllBe(b => !b.IsSourceFileMissing, customMessage:
            "every FormsTemplate behavior reference (shared or theme-local) must resolve to a real file");
    }

    [Fact]
    public void Load_SharedButtonBehavior_ShouldUsePerThemeDefaultImplementationOverride()
    {
        // ButtonBehavior's Categories/FormsProperties/RequiredVariables are shared, but each
        // theme needs its own default-visual path - that's what DefaultImplementationOverride
        // supplies per BehaviorReference without writing a theme-specific value into the shared file.
        GumProjectSave hazard = LoadHazard();
        GumProjectSave formsTemplate = LoadFormsTemplate();

        hazard.Behaviors.Single(b => b.Name == "ButtonBehavior").DefaultImplementation
            .ShouldBe("Hazard/Button");
        formsTemplate.Behaviors.Single(b => b.Name == "ButtonBehavior").DefaultImplementation
            .ShouldBe("Controls/ButtonStandard");
    }

    [Fact]
    public void Load_CircleInstances_ShouldNotCarryRadiusVariable()
    {
        // Circle sizes via Width/Height since #2947 — "Radius" was dropped from the standard.
        // Read the committed files without Initialize: Initialize migrates Radius to
        // Width/Height (#5167), which would hide a lingering Radius from this check.
        string themeDir = Path.Combine(FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "Hazard");
        GumProjectSave project = GumProjectSave.Load(Path.Combine(themeDir, "GumProject.gumx"))!;

        List<string> offenders = new();
        foreach (ElementSave element in project.AllElements)
        {
            foreach (StateSave state in element.AllStates)
            {
                foreach (VariableSave variable in state.Variables)
                {
                    if (variable.Name != null && GetLastNameSegment(variable.Name) == "Radius")
                    {
                        offenders.Add($"{element.Name} / {state.Name}: {variable.Name}");
                    }
                }
            }
        }

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void Load_ShouldNotReferenceRetiredStandardFiles()
    {
        string standardsDir = Path.Combine(FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "Hazard", "Standards");

        foreach (string retired in RetiredStandards)
        {
            File.Exists(Path.Combine(standardsDir, retired + ".gutx"))
                .ShouldBeFalse($"{retired}.gutx should have been removed");
        }
    }

    [Fact]
    public void Load_ShouldNotUseRetiredBaseTypes()
    {
        GumProjectSave project = LoadHazard();

        List<string> offenders = new();
        foreach (ElementSave element in project.AllElements)
        {
            foreach (InstanceSave instance in element.Instances)
            {
                if (RetiredStandards.Contains(instance.BaseType))
                {
                    offenders.Add($"{element.Name}.{instance.Name} -> {instance.BaseType}");
                }
            }
        }

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void Load_StylesColorReferences_ShouldTargetFillChannels()
    {
        GumProjectSave project = LoadHazard();

        List<string> dangling = new();
        foreach (ElementSave element in project.AllElements)
        {
            foreach (StateSave state in element.AllStates)
            {
                foreach (VariableListSave variableList in state.VariableLists)
                {
                    if (variableList.GetRootName() != "VariableReferences")
                    {
                        continue;
                    }

                    foreach (string referenceString in variableList.ValueAsIList.Cast<string>())
                    {
                        int equalsIndex = referenceString.IndexOf('=');
                        if (equalsIndex < 0)
                        {
                            continue;
                        }

                        string right = referenceString.Substring(equalsIndex + 1).Trim();
                        if (!right.Contains("Styles."))
                        {
                            continue;
                        }

                        string channel = right.Substring(right.LastIndexOf('.') + 1);
                        if (LegacyColorChannels.Contains(channel))
                        {
                            dangling.Add($"{element.Name} / {state.Name}: {referenceString}");
                        }
                    }
                }
            }
        }

        dangling.ShouldBeEmpty();
    }

    private static readonly string[] ColorChannelSuffixes =
    {
        "FillRed", "FillGreen", "FillBlue",
        "StrokeRed", "StrokeGreen", "StrokeBlue",
        "Red", "Green", "Blue"
    };

    [Fact]
    public void AllColorVariables_ShouldBeStylesWired()
    {
        // The whole point of Components/Hazard/Styles.gucx is that every control routes its
        // colors through it via VariableReferences instead of hardcoding values - in every
        // state, not just Default. A control can look correctly wired at a glance (Default state
        // references Styles) while every one of its categorized states (Enabled/Disabled/
        // Highlighted/Pushed/...) still hardcodes the same colors directly.
        GumProjectSave project = LoadHazard();

        List<string> offenders = new();
        foreach (ComponentSave component in project.Components)
        {
            if (component.Name == "Hazard/Styles")
            {
                continue;
            }

            // ColorPicker's chrome is intentionally theme-neutral (a gray outline plus a
            // black/white contrast pair that must stay legible against any user-picked hue),
            // matching the code-only ColorPickerVisual, which hardcodes the same colors rather
            // than reading them from a theme's Colors class.
            if (component.Name == "Hazard/ColorPicker")
            {
                continue;
            }

            foreach (StateSave state in component.AllStates)
            {
                HashSet<string> wired = new();
                foreach (VariableListSave variableList in state.VariableLists)
                {
                    if (variableList.GetRootName() != "VariableReferences")
                    {
                        continue;
                    }

                    string? sourceObject = variableList.SourceObject;
                    foreach (string referenceString in variableList.ValueAsIList.Cast<string>())
                    {
                        int equalsIndex = referenceString.IndexOf('=');
                        if (equalsIndex < 0)
                        {
                            continue;
                        }

                        string left = referenceString.Substring(0, equalsIndex).Trim();

                        // A collapsed composite reference (e.g. "FillColor = Other.FillColor", #4153)
                        // wires all 3 of its channel scalars at apply time (GumRuntime.ElementSaveExtensions),
                        // not a literal "FillColor" scalar - so it must mark Red/Green/Blue as wired here too.
                        if (left.EndsWith("Color", StringComparison.Ordinal))
                        {
                            string colorPrefix = left.Substring(0, left.Length - "Color".Length);
                            foreach (string channelToken in new[] { "Red", "Green", "Blue" })
                            {
                                string channelLeft = colorPrefix + channelToken;
                                wired.Add(string.IsNullOrEmpty(sourceObject) ? channelLeft : $"{sourceObject}.{channelLeft}");
                            }
                        }
                        else
                        {
                            string effectiveLeft = string.IsNullOrEmpty(sourceObject) ? left : $"{sourceObject}.{left}";
                            wired.Add(effectiveLeft);
                        }
                    }
                }

                Dictionary<string, VariableSave> variablesByName = state.Variables
                    .Where(v => v.Name != null)
                    .GroupBy(v => v.Name!)
                    .ToDictionary(g => g.Key, g => g.First());

                foreach (VariableSave variable in state.Variables)
                {
                    if (variable.SetsValue != true || variable.Name == null)
                    {
                        continue;
                    }

                    string channel = GetLastNameSegment(variable.Name);
                    if (!ColorChannelSuffixes.Contains(channel))
                    {
                        continue;
                    }

                    if (wired.Contains(variable.Name))
                    {
                        continue;
                    }

                    // A fully transparent fill's RGB is never visible, so it doesn't need to
                    // route through Styles - it's not "touching color" in any observable way.
                    if (channel.StartsWith("Fill", StringComparison.Ordinal))
                    {
                        string prefix = variable.Name.Substring(0, variable.Name.Length - channel.Length - 1);
                        if (variablesByName.TryGetValue($"{prefix}.FillAlpha", out VariableSave? alphaVariable)
                            && alphaVariable.SetsValue == true
                            && alphaVariable.Value != null
                            && Convert.ToInt32(alphaVariable.Value) == 0)
                        {
                            continue;
                        }
                    }

                    offenders.Add($"{component.Name} [{state.Name}]: {variable.Name}");
                }
            }
        }

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void AllPhysicalComponentFiles_ShouldBeHazardNamespaced()
    {
        // Add Forms imports only what the theme's own GumProject.gumx registers, but a file whose
        // own <Name> tag was left unrenamed during the Hazard/ namespacing pass would collide with
        // (or duplicate) another theme's content as soon as someone registers it.
        string hazardDir = Path.Combine(FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "Hazard");

        List<string> componentFiles = Directory
            .GetFiles(Path.Combine(hazardDir, "Components"), "*.gucx", SearchOption.AllDirectories)
            .ToList();

        List<string> offenders = new();
        foreach (string file in componentFiles)
        {
            string? name = XDocument.Load(file).Root?.Element("Name")?.Value;
            if (name != null && !name.StartsWith("Hazard/", StringComparison.Ordinal))
            {
                offenders.Add($"{Path.GetFileName(file)}: <Name>{name}</Name>");
            }
        }

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void AllBehaviorFiles_ShouldBeSharedAndUnnamespaced()
    {
        // Unlike Components (which define a theme's look), Behaviors declare the generic
        // category-state/FormsProperty contract every theme's visuals plug into - the same
        // content every project and theme needs. They live in the single shared
        // Templates/FormsBehaviors/ folder, linked into each theme's GumProject.gumx via
        // BehaviorReference.SourcePath (#4070) rather than duplicated per theme, so this
        // folder is normally empty. This test guards that a future Hazard-only behavior
        // (if one is ever added here instead of shared) stays unnamespaced.
        string behaviorsDir = Path.Combine(FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "Hazard", "Behaviors");

        // Git doesn't track empty directories, so this folder may not physically exist at all
        // once every behavior it used to hold has been shared out to Templates/FormsBehaviors/.
        if (!Directory.Exists(behaviorsDir))
        {
            return;
        }

        List<string> topLevelBehaviorFiles = Directory
            .GetFiles(behaviorsDir, "*.behx", SearchOption.TopDirectoryOnly)
            .ToList();
        List<string> allBehaviorFiles = Directory
            .GetFiles(behaviorsDir, "*.behx", SearchOption.AllDirectories)
            .ToList();

        allBehaviorFiles.ShouldBe(topLevelBehaviorFiles, ignoreOrder: true,
            customMessage: "Behavior files must live directly under Behaviors/, not in a per-theme subfolder.");

        List<string> offenders = new();
        foreach (string file in topLevelBehaviorFiles)
        {
            string? name = XDocument.Load(file).Root?.Element("Name")?.Value;
            if (name != null && name.StartsWith("Hazard/", StringComparison.Ordinal))
            {
                offenders.Add($"{Path.GetFileName(file)}: <Name>{name}</Name>");
            }
        }

        offenders.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Hazard/TextBox")]
    [InlineData("Hazard/PasswordBox")]
    public void SelectionHighlight_ShouldReferenceBand(string componentName)
    {
        GumProjectSave project = LoadHazard();
        ComponentSave component = project.Components.Single(c => c.Name == componentName);
        StateSave defaultState = component.DefaultState;

        VariableListSave references = defaultState.VariableLists
            .Single(v => v.Name == "SelectionInstance.VariableReferences");
        references.ValueAsIList.Cast<string>()
            .ShouldBe(new[] { "FillColor = Components/Hazard/Styles.Band.FillColor" });

        defaultState.GetValue("SelectionInstance.FillRed").ShouldBe(44);
        defaultState.GetValue("SelectionInstance.FillGreen").ShouldBe(40);
        defaultState.GetValue("SelectionInstance.FillBlue").ShouldBe(16);
    }

    [Fact]
    public void StylesPalette_ShouldExactlyMatchCodeOnlyHazardColors()
    {
        // Components/Hazard/Styles.gucx exists so tool content can reference one set of
        // color/text tokens instead of hardcoding values. Its swatch names must match
        // Themes/Gum.Themes.Hazard.MonoGame/HazardStyling.cs's HazardColors/HazardText
        // properties exactly, and carry no swatch beyond what that class defines - otherwise
        // the tool content silently drifts from the theme it's supposed to mirror. Excluded by
        // design (computed/alias properties with no distinct settable value of their own):
        // HoverFill (pure alias of Surface2), TextPrimary/TextMuted/Primary (guardrail aliases).
        string[] expectedColorSwatches =
        {
            "Accent", "AccentHover", "AccentPressed", "Background", "Band", "Border",
            "BorderHover", "DisabledAccent", "DisabledBorder", "DisabledFill", "DisabledText",
            "Ink", "Muted", "Placeholder", "PressedFill", "PressedText", "Selection",
            "Surface1", "Surface2", "Text", "TextBright", "TextSelection"
        };
        string[] expectedTextStyles = { "Tiny", "Small", "Normal", "Emphasis", "Strong", "H3", "H2", "H1", "Title" };

        GumProjectSave project = LoadHazard();
        ComponentSave styles = project.Components.Single(c => c.Name == "Hazard/Styles");

        List<string> actualColorSwatches = styles.Instances
            .Where(i => i.BaseType is "Rectangle")
            .Select(i => i.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        List<string> actualTextStyles = styles.Instances
            .Where(i => i.BaseType is "Text")
            .Select(i => i.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        actualColorSwatches.ShouldBe(expectedColorSwatches.OrderBy(n => n, StringComparer.Ordinal).ToList());
        actualTextStyles.ShouldBe(expectedTextStyles.OrderBy(n => n, StringComparer.Ordinal).ToList());
    }

    [Fact]
    public void ListBoxItem_StatesWithSelectionFill_ShouldUseDarkPressedText()
    {
        // A selected row fills with the yellow Selection swatch, so its text must be the dark
        // PressedText ink (as the code-only ListBoxItemVisual and the tool's MenuItem do), not a
        // yellow that disappears into the fill (#8986). Every state with that fill is checked, so a
        // later SelectedHighlighted state is covered too; ComboBox dropdown rows use this component.
        GumProjectSave project = LoadHazard();
        ComponentSave listBoxItem = project.Components.Single(c => c.Name == "Hazard/ListBoxItem");
        List<StateSave> selectionFilled = listBoxItem.Categories.Single(c => c.Name == "ListBoxItemCategory")
            .States
            .Where(s => s.VariableLists.Any(l => l.Name == "Background.VariableReferences"
                && l.ValueAsIList.Cast<string>().Contains("FillColor = Components/Hazard/Styles.Selection.FillColor")))
            .ToList();

        selectionFilled.Select(s => s.Name).ShouldBe(new[] { "Selected", "Focused" }, ignoreOrder: true);
        foreach (StateSave state in selectionFilled)
        {
            state.VariableLists.Single(l => l.Name == "TextInstance.VariableReferences")
                .ValueAsIList.Cast<string>()
                .ShouldContain("Color = Components/Hazard/Styles.PressedText.FillColor", state.Name);

            Convert.ToInt32(state.GetValue("TextInstance.Red")).ShouldBe(10, state.Name);
            Convert.ToInt32(state.GetValue("TextInstance.Green")).ShouldBe(10, state.Name);
            Convert.ToInt32(state.GetValue("TextInstance.Blue")).ShouldBe(8, state.Name);
        }
    }

    private static string GetLastNameSegment(string variableName)
    {
        int lastDotIndex = variableName.LastIndexOf('.');
        return lastDotIndex < 0 ? variableName : variableName.Substring(lastDotIndex + 1);
    }

    private static string FindRepoRoot()
    {
        string current = AppContext.BaseDirectory;
        for (int i = 0; i < 10; i++)
        {
            string templatesDir = Path.Combine(current, "Tools", "Gum.ProjectServices", "Templates");
            if (Directory.Exists(templatesDir))
            {
                return current;
            }
            string? parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || parent == current)
            {
                break;
            }
            current = parent;
        }
        throw new InvalidOperationException("could not locate repo root from " + AppContext.BaseDirectory);
    }
}
