using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// A DarkPro FocusedIndicator whose stroke starts exactly where a body instance's stroke ends leaves a
/// thin seam along the corner arcs: both strokes half-cover the same arc pixels and the background shows
/// through. The ring's stroke must reach halfway into the body's stroke (the code theme's
/// <c>DarkProStyling.FocusRingStrokeWidth</c>, pinned by <c>DarkProFocusRingSeamTests</c>).
/// </summary>
public class DarkProFocusRingTemplateTests
{
    [Fact]
    public void FocusedIndicator_AbuttingABodyStroke_ShouldOverlapItByHalfTheBodyStroke()
    {
        StandardElementsManager.Self.Initialize();
        string darkProDir = Path.Combine(FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "DarkPro");
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(darkProDir, "GumProject.gumx"));
        result.Success.ShouldBeTrue();

        List<string> checkedComponents = new List<string>();
        List<string> failures = new List<string>();

        foreach (ComponentSave component in result.Project!.Components)
        {
            StateSave? state = component.DefaultState;
            if (state?.GetVariableSave("FocusedIndicator.StrokeWidth") == null)
            {
                continue;
            }
            float ringStroke = GetFloat(state, "FocusedIndicator.StrokeWidth");

            foreach (InstanceSave body in component.Instances.Where(i => i.Name != "FocusedIndicator"))
            {
                float bodyStroke = GetFloat(state, body.Name + ".StrokeWidth");
                if (bodyStroke <= 0 || !TryGetOutset(state, body.Name, out float outset))
                {
                    continue;
                }

                // The ring's inner edge sits at the body's outer edge minus (ringStroke - outset).
                // Abutting means the 1px ring would end exactly where the body's stroke begins.
                bool abutsWhenRingIsOutsetWide = outset > 0 && outset <= bodyStroke;
                if (!abutsWhenRingIsOutsetWide)
                {
                    continue;
                }

                checkedComponents.Add(component.Name);
                float expected = outset + bodyStroke / 2f;
                if (ringStroke != expected)
                {
                    failures.Add($"{component.Name}: FocusedIndicator.StrokeWidth {ringStroke} sits {outset}px outside " +
                        $"{body.Name}'s {bodyStroke}px stroke; expected {expected}");
                }
            }
        }

        checkedComponents.ShouldContain("DarkPro/Button");
        failures.ShouldBeEmpty();
    }

    [Fact]
    public void FocusedIndicator_ShouldDrawAboveEveryStrokedOrFilledBodyInstance()
    {
        // A body drawn after the ring paints its anti-aliased corner pixels over the ring, which leaves a seam
        // at the corners even when the ring overlaps the body's stroke.
        StandardElementsManager.Self.Initialize();
        string darkProDir = Path.Combine(FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "DarkPro");
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(darkProDir, "GumProject.gumx"));
        result.Success.ShouldBeTrue();

        List<string> failures = new List<string>();
        foreach (ComponentSave component in result.Project!.Components)
        {
            StateSave? state = component.DefaultState;
            int ringIndex = component.Instances.FindIndex(i => i.Name == "FocusedIndicator");
            if (state == null || ringIndex < 0)
            {
                continue;
            }
            for (int i = ringIndex + 1; i < component.Instances.Count; i++)
            {
                InstanceSave instance = component.Instances[i];
                bool sameParent = state.GetValue(instance.Name + ".Parent") as string == state.GetValue("FocusedIndicator.Parent") as string;
                bool drawsBody = instance.BaseType == "Rectangle"
                    && (GetFloat(state, instance.Name + ".StrokeWidth") > 0 || state.GetValue(instance.Name + ".IsFilled") as bool? != false)
                    && state.GetValue(instance.Name + ".WidthUnits") is DimensionUnitType.RelativeToParent;
                if (sameParent && drawsBody)
                {
                    failures.Add($"{component.Name}: {instance.Name} draws after FocusedIndicator");
                }
            }
        }

        failures.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("FocusedOn")]
    [InlineData("HighlightedFocusedOn")]
    [InlineData("DisabledFocusedOn")]
    public void ToggleButtonFocusedIndicator_InAFocusedOnState_ShouldDifferFromTheBody(string stateName)
    {
        // A checked toggle's Accent body hides an Accent ring, so the focused On states use Styles.Text.
        StandardElementsManager.Self.Initialize();
        string darkProDir = Path.Combine(FindRepoRoot(),
            "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "DarkPro");
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(darkProDir, "GumProject.gumx"));
        result.Success.ShouldBeTrue();

        ComponentSave toggle = result.Project!.Components.Single(c => c.Name == "DarkPro/ToggleButton");
        StateSave defaults = toggle.DefaultState.ShouldNotBeNull();
        StateSave state = toggle.Categories.Single(c => c.Name == "ToggleCategory").States.Single(s => s.Name == stateName);

        string ring = Rgb(defaults, state, "FocusedIndicator.Stroke");
        ring.ShouldNotBe(Rgb(defaults, state, "Background.Fill"));
        ring.ShouldNotBe(Rgb(defaults, state, "Background.Stroke"));

        List<string> references = ((List<string>?)state.GetValue("FocusedIndicator.VariableReferences")) ?? new List<string>();
        references.ShouldContain("StrokeColor = Components/DarkPro/Styles.Text.FillColor");
    }

    private static string Rgb(StateSave defaults, StateSave state, string prefix)
    {
        string Channel(string name) => (state.GetValue(prefix + name) ?? defaults.GetValue(prefix + name))?.ToString() ?? "unset";
        return $"{Channel("Red")},{Channel("Green")},{Channel("Blue")}";
    }

    // Outset per side of FocusedIndicator relative to the body, when both size from the same parent
    // and center on it (RelativeToParent + PixelsFromMiddle) or both are absolute and left-anchored.
    private static bool TryGetOutset(StateSave state, string body, out float outset)
    {
        outset = 0;
        object? ringUnits = state.GetValue("FocusedIndicator.WidthUnits");
        object? bodyUnits = state.GetValue(body + ".WidthUnits");
        if (ringUnits == null || bodyUnits == null || !ringUnits.Equals(bodyUnits))
        {
            return false;
        }
        if (state.GetValue("FocusedIndicator.Parent") as string != state.GetValue(body + ".Parent") as string)
        {
            return false;
        }

        float ringWidth = GetFloat(state, "FocusedIndicator.Width");
        float bodyWidth = GetFloat(state, body + ".Width");
        if (ringUnits.Equals(DimensionUnitType.RelativeToParent))
        {
            outset = (ringWidth - bodyWidth) / 2f;
            return true;
        }
        if (ringUnits.Equals(DimensionUnitType.Absolute))
        {
            outset = GetFloat(state, body + ".X") - GetFloat(state, "FocusedIndicator.X");
            float otherSide = (ringWidth - bodyWidth) - outset;
            return otherSide == outset;
        }
        return false;
    }

    private static float GetFloat(StateSave state, string name)
    {
        object? value = state.GetValue(name);
        return value == null ? 0 : System.Convert.ToSingle(value, CultureInfo.InvariantCulture);
    }

    private static string FindRepoRoot()
    {
        string? dir = System.AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Gum.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }
        return dir ?? throw new DirectoryNotFoundException("Could not find repo root (Gum.slnx).");
    }
}
