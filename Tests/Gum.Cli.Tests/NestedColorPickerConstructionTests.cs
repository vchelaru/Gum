using Gum.Wireframe;
using Shouldly;
using System.Reflection;

namespace Gum.Cli.Tests;

[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class NestedColorPickerConstructionTests : GeneratedFormsConstructionHarness
{
    public NestedColorPickerConstructionTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    // A ColorPicker built as an instance inside a screen attaches while its parent's build has layout suspended, so
    // it places its indicators from a container height of 0. Black (value 0) belongs at the bottom of the 160-tall
    // saturation/value square.
    [Fact]
    public void ColorPickerInstanceInScreen_PlacesSaturationValueIndicatorAtBottomForBlack_InBothBuilds()
    {
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(editProject: project =>
                AddScreen(project, "Screens/PickerHost", null, ("Picker", "Controls/ColorPickerStandard")));
            LoadProjectForFindByName();

            GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated, "PickerHost"));
            GraphicalUiElement byName = BuildByNameWithoutGeneratedClasses(generated, "Screens/PickerHost");

            byName.GetGraphicalUiElementByName("Picker")!.GetGraphicalUiElementByName("SaturationValueIndicator")!.Y
                .ShouldBe(160f, "by-name");
            fullyInCode.GetGraphicalUiElementByName("Picker")!.GetGraphicalUiElementByName("SaturationValueIndicator")!.Y
                .ShouldBe(160f, "FullyInCode");
        });
    }
}
