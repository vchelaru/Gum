using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Linq;
using System.Runtime.CompilerServices;
using Xunit;

namespace MonoGameGum.Tests.Forms.Themed;

/// <summary>
/// The Auto bar cases of <see cref="ScrollViewerAutoBarTests"/> for the visuals a project's files build, whose bar
/// states are variables instead of code.
/// </summary>
public class ThemedScrollViewerAutoBarTests : FileThemeInputTestBase
{
    [Theory]
    [MemberData(nameof(AllThemes))]
    public void VerticalScrollBar_ShouldShow_WhenRowsAreAddedInCode(string theme)
    {
        ScrollViewer viewer = CreateViewer(theme, out GumProjectSave project);
        ComponentSave rowComponent = project.Components.Single(item => item.Name == ComponentName(project, "ListBoxItem"));

        for (int i = 0; i < 20; i++)
        {
            viewer.AddChild(rowComponent.ToGraphicalUiElement());

            viewer.VerticalScrollBar!.IsVisible.ShouldBe(
                viewer.InnerPanel.AbsoluteHeight > viewer.ClipContainer.AbsoluteHeight, $"{Label(theme)} with {i + 1} rows");
        }
        viewer.VerticalScrollBar!.IsVisible.ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(AllThemes))]
    public void VerticalScrollBar_ShouldHide_WhenWrappedBoxesFitWithoutIt(string theme)
    {
        ScrollViewer viewer = CreateViewer(theme, out _);
        float boxWidth = viewer.ClipContainer.AbsoluteWidth / 2;
        ContainerRuntime boxes = new()
        {
            Width = 0,
            WidthUnits = DimensionUnitType.RelativeToParent,
            Height = 0,
            HeightUnits = DimensionUnitType.RelativeToChildren,
            ChildrenLayout = ChildrenLayout.LeftToRightStack,
            WrapsChildren = true,
        };
        viewer.AddChild(boxes);
        int fits = 2 * (int)(viewer.ClipContainer.AbsoluteHeight / 10);
        for (int i = 0; i <= fits; i++)
        {
            boxes.AddChild(new ContainerRuntime { Width = boxWidth, Height = 10 });
        }
        viewer.VerticalScrollBar!.IsVisible.ShouldBeTrue();

        boxes.Children.RemoveAt(0);

        viewer.VerticalScrollBar!.IsVisible.ShouldBeFalse();
    }

    private ScrollViewer CreateViewer(string theme, out GumProjectSave project)
    {
        GumProjectSave loaded = LoadTheme(theme);
        project = loaded;
        ComponentSave component = loaded.Components.Single(item => item.Name == ComponentName(loaded, "ScrollViewer"));
        InteractiveGue visual = (InteractiveGue)component.ToGraphicalUiElement();
        visual.WidthUnits = DimensionUnitType.Absolute;
        visual.HeightUnits = DimensionUnitType.Absolute;
        visual.Width = 200;
        visual.Height = 150;
        visual.AddToRoot();
        ScrollViewer viewer = (ScrollViewer)visual.FormsControlAsObject!;
        // The template can hold a sample row.
        viewer.InnerPanel.Children.Clear();
        // An endless update fails the test instead of killing the test host.
        viewer.ClipContainer.SizeChanged += static (_, _) => RuntimeHelpers.EnsureSufficientExecutionStack();
        viewer.InnerPanel.SizeChanged += static (_, _) => RuntimeHelpers.EnsureSufficientExecutionStack();
        return viewer;
    }
}
