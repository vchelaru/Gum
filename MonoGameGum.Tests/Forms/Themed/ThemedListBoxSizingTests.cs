using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms.Themed;

/// <summary>
/// A theme ListBox switched from SizingCategory FitChildren to Fixed must not keep FitChildren's
/// ClipContainerInstance.MaxHeight cap. The Fixed state clears it with an explicit null, which the
/// runtime applies because MaxHeight's type is nullable. #7662
/// </summary>
public class ThemedListBoxSizingTests : FileThemeInputTestBase
{
    [Theory]
    [MemberData(nameof(AllThemes))]
    public void FitChildrenThenFixed_ShouldNotCapTheClipContainer(string theme)
    {
        GumProjectSave project = LoadTheme(theme);
        ListBox listBox = Place<ListBox>(project, "ListBox");
        for (int i = 0; i < 100; i++) { listBox.Items.Add("Item " + i); }
        GraphicalUiElement visual = listBox.Visual;

        visual.SetProperty("SizingCategoryState", "FitChildren");
        Driver.Step(2);
        visual.SetProperty("SizingCategoryState", "Fixed");
        visual.HeightUnits = DimensionUnitType.Absolute;
        visual.Height = 420;
        Driver.Step(3);

        GraphicalUiElement clip = visual.GetGraphicalUiElementByName("ClipContainerInstance")!;
        clip.AbsoluteHeight.ShouldBeGreaterThan(400, $"{Label(theme)}: clip container in a 420 px Fixed ListBox");
    }
}
