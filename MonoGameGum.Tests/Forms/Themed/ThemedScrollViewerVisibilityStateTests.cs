using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms.Themed;

/// <summary>
/// A tool-authored ScrollViewer with its horizontal bar Hidden applies the ScrollBarVisibility state that
/// matches its content, whatever state the project saved on it.
/// </summary>
public class ThemedScrollViewerVisibilityStateTests : FileThemeInputTestBase
{
    private const int FittingRows = 2;
    private const int OverflowingRows = 30;

    private ScrollViewer PlaceViewer(string theme, int rowCount, bool visibilityStoredAsInt = false)
    {
        GumProjectSave project = LoadTheme(theme);
        string rowType = ComponentName(project, "ListBoxItem");
        return Place<ScrollViewer>(project, "ScrollViewer", (screen, _) =>
        {
            void Set(string name, string type, object value) =>
                screen.DefaultState!.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

            Set("Box.Width", "float", 200f);
            Set("Box.WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute);
            Set("Box.Height", "float", 150f);
            Set("Box.HeightUnits", "DimensionUnitType", DimensionUnitType.Absolute);
            if (visibilityStoredAsInt)
            {
                Set("Box.HorizontalScrollBarVisibility", "ScrollBarVisibility", (int)ScrollBarVisibility.Hidden);
                Set("Box.VerticalScrollBarVisibility", "ScrollBarVisibility", (int)ScrollBarVisibility.Auto);
            }
            else
            {
                Set("Box.HorizontalScrollBarVisibility", "ScrollBarVisibility", ScrollBarVisibility.Hidden);
                Set("Box.ScrollBarVisibilityState", "ScrollBarVisibility", "VerticalScrollVisible");
            }
            for (int i = 0; i < rowCount; i++)
            {
                screen.Instances.Add(new InstanceSave { Name = "Row" + i, BaseType = rowType, ParentContainer = screen });
                Set("Row" + i + ".Parent", "string", "Box.InnerPanelInstance");
            }
        });
    }

    private static void AssertNoScrollBar(ScrollViewer viewer, string theme)
    {
        GraphicalUiElement clip = viewer.Visual.GetGraphicalUiElementByName("ClipContainerInstance")!;
        viewer.HorizontalScrollBarVisibility.ShouldBe(ScrollBarVisibility.Hidden);
        viewer.Visual.GetAppliedState("ScrollBarVisibility").ShouldBe("NoScrollBar", Label(theme));
        viewer.VerticalScrollBar!.IsVisible.ShouldBeFalse(Label(theme));
        viewer.HorizontalScrollBar!.IsVisible.ShouldBeFalse(Label(theme));
        // The content takes the bar's space: the same gap on the right as on the left.
        (viewer.Visual.AbsoluteRight - clip.AbsoluteRight).ShouldBe(
            clip.AbsoluteLeft - viewer.Visual.AbsoluteLeft, 0.01f, Label(theme));
    }

    private static void AssertVerticalScrollVisible(ScrollViewer viewer, string theme)
    {
        GraphicalUiElement clip = viewer.Visual.GetGraphicalUiElementByName("ClipContainerInstance")!;
        viewer.HorizontalScrollBarVisibility.ShouldBe(ScrollBarVisibility.Hidden);
        viewer.Visual.GetAppliedState("ScrollBarVisibility").ShouldBe("VerticalScrollVisible", Label(theme));
        viewer.VerticalScrollBar!.IsVisible.ShouldBeTrue(Label(theme));
        viewer.HorizontalScrollBar!.IsVisible.ShouldBeFalse(Label(theme));
        clip.AbsoluteRight.ShouldBeLessThanOrEqualTo(viewer.VerticalScrollBar.Visual.AbsoluteLeft, Label(theme));
    }

    [Theory]
    [MemberData(nameof(RepresentativeThemes))]
    public void HorizontalHidden_ContentFits_AppliesNoScrollBar(string theme)
    {
        ScrollViewer viewer = PlaceViewer(theme, FittingRows);

        AssertNoScrollBar(viewer, theme);
    }

    [Theory]
    [MemberData(nameof(RepresentativeThemes))]
    public void HorizontalHidden_ContentOverflowsThenIsClearedFromCode_ReturnsToNoScrollBar(string theme)
    {
        ScrollViewer viewer = PlaceViewer(theme, OverflowingRows);
        AssertVerticalScrollVisible(viewer, theme);
        viewer.VerticalScrollBarValue = viewer.VerticalScrollBarMaximum;
        viewer.VerticalScrollBarValue.ShouldBeGreaterThan(0);

        foreach (GraphicalUiElement row in viewer.InnerPanel.Children.OfType<GraphicalUiElement>().Skip(FittingRows).ToList())
        {
            row.Parent = null;
        }
        Driver.Step(2);

        AssertNoScrollBar(viewer, theme);
        viewer.VerticalScrollBarValue.ShouldBe(0);
    }

    [Theory]
    [MemberData(nameof(RepresentativeThemes))]
    public void HorizontalHiddenStoredAsInt_ActsAsHidden(string theme)
    {
        AssertNoScrollBar(PlaceViewer(theme, FittingRows, visibilityStoredAsInt: true), theme);
        Gum.GumService.Default.Root.Children.Clear();

        AssertVerticalScrollVisible(PlaceViewer(theme, OverflowingRows, visibilityStoredAsInt: true), theme);
    }
}
