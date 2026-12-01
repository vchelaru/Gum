using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Gum.Cli.Tests;

// #8699: a Forms control that reads laid-out sizes (ColorPicker placing its indicators) ends with the same values in
// a FullyInCode build as in a by-name build, although both attach it while layout is still suspended.
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FormsTemplateParityTests : GeneratedFormsConstructionHarness
{
    public FormsTemplateParityTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Fact]
    public void FullyInCode_ColorPickerTemplate_PlacesSaturationValueIndicatorLikeByName()
    {
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile();
            LoadProjectForFindByName();

            GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated, "ColorPickerStandard"));
            GraphicalUiElement byName = BuildByNameWithoutGeneratedClasses(generated, "Controls/ColorPickerStandard");

            GraphicalUiElement byNameIndicator = byName.GetGraphicalUiElementByName("SaturationValueIndicator")!;
            byNameIndicator.Y.ShouldBe(160f);
            fullyInCode.GetGraphicalUiElementByName("SaturationValueIndicator")!.Y.ShouldBe(byNameIndicator.Y);
        });
    }

    // Every template control at its default state. Layout values inside a hidden subtree are left out: a hidden child
    // keeps its last layout (#6307), so those differ by build order without being visible.
    [Fact]
    public void FullyInCode_EveryFormsTemplateControl_MatchesByNameAtDefaultState()
    {
        List<string> differences = new List<string>();
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile();
            LoadProjectForFindByName();
            List<ElementSave> controls = ObjectFinder.Self.GumProjectSave!.Components
                .Where(item => item.Name.StartsWith("Controls/")).Cast<ElementSave>().ToList();
            controls.ShouldNotBeEmpty();
            foreach (ElementSave control in controls)
            {
                List<string> hiddenPrefixes = new List<string>();
                AddHiddenPrefixes(BuildByNameWithoutGeneratedClasses(generated, control.Name), control.Name, isHidden: false, hiddenPrefixes);
                differences.AddRange(CompareElementWithByName(generated, OutputLibrary.GumForms, control)
                    .Where(item => !IsHiddenLayoutDifference(item, hiddenPrefixes)));
            }
        });

        differences.ShouldBeEmpty($"{differences.Count} differences:\n" + string.Join("\n", differences.Take(200)));
    }

    // A laid-out value (Absolute*, or the renderable's own position and size) of an element that is hidden or sits
    // under a hidden parent, found by the element's path or by its renderable's slot under its parent's renderable.
    private static readonly Regex HiddenLayoutKey =
        new Regex(@"^(Absolute(X|Y|Left|Top|Right|Bottom|Width|Height)|R\.(X|Y|Width|Height))$");

    private static bool IsHiddenLayoutDifference(string difference, List<string> hiddenPrefixes)
    {
        string key = difference.Substring(0, difference.IndexOf(": by-name=", StringComparison.Ordinal));
        return hiddenPrefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal) &&
            HiddenLayoutKey.IsMatch(key.Substring(prefix.Length)));
    }

    private static void AddHiddenPrefixes(GraphicalUiElement visual, string path, bool isHidden, List<string> hiddenPrefixes)
    {
        isHidden |= !visual.Visible;
        if (isHidden)
        {
            hiddenPrefixes.Add(path + ".");
        }
        if (visual.RenderableComponent is IRenderableIpso renderable)
        {
            int index = 0;
            foreach (IRenderableIpso child in renderable.Children)
            {
                if (isHidden || !child.Visible)
                {
                    hiddenPrefixes.Add($"{path}.R.C{index}.");
                }
                index++;
            }
        }
        foreach (GraphicalUiElement child in visual.Children.OfType<GraphicalUiElement>())
        {
            AddHiddenPrefixes(child, path + "/" + child.Name, isHidden, hiddenPrefixes);
        }
    }
}
