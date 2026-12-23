using Gum.Commands;
using Gum.DataTypes;
using Gum.Localization;
using Gum.Plugins;
using Gum.Services.Dialogs;
using Gum.Services.Fonts;
using Gum.ToolStates;
using Gum.Wireframe;
using GumRuntime;
using Moq;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// <see cref="WireframeObjectManager.LayoutWithoutSnapping"/> lays the canvas out again on the way in and on the
/// way out. A layout that throws in either place must not leave the canvas unsnapped.
/// </summary>
public class WireframeObjectManagerLayoutWithoutSnappingTests : BaseTestClass
{
    private readonly WireframeObjectManager _sut;
    private readonly GraphicalUiElement _root;
    private int _layoutsToFail;

    public WireframeObjectManagerLayoutWithoutSnappingTests()
    {
        ScreenSave screen = new ScreenSave { Name = "Screen" };
        GumProjectSave project = new GumProjectSave { SnapLayoutToWholePixels = true };
        project.Screens.Add(screen);

        _root = new GraphicalUiElement(new InvisibleRenderable()) { Width = 100.4f, Height = 50 };
        _root.SizeChanged += (_, _) =>
        {
            if (_layoutsToFail > 0)
            {
                _layoutsToFail--;
                throw new InvalidOperationException("layout failed");
            }
        };

        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.Setup(x => x.SelectedElements).Returns(new List<ElementSave> { screen });
        selectedState.Setup(x => x.SelectedElement).Returns(screen);
        Mock<IPluginManager> pluginManager = new Mock<IPluginManager>();
        pluginManager.Setup(x => x.CreateGraphicalUiElement(It.IsAny<ElementSave>())).Returns(_root);
        Mock<IProjectState> projectState = new Mock<IProjectState>();
        projectState.Setup(x => x.GumProjectSave).Returns(project);

        _sut = new WireframeObjectManager(Mock.Of<IFontManager>(), selectedState.Object, Mock.Of<IDialogService>(),
            Mock.Of<IGuiCommands>(), new LocalizationService(), pluginManager.Object, projectState.Object);
        _sut.RefreshAll(forceLayout: true);
    }

    [Theory]
    [InlineData(1)]
    // The layout that puts the snapping back meets the same bad value.
    [InlineData(2)]
    public void LayoutWithoutSnapping_ShouldLeaveTheCanvasSnapped_WhenItsOwnLayoutThrows(int layoutsToFail)
    {
        _root.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();
        _layoutsToFail = layoutsToFail;

        Should.Throw<InvalidOperationException>(() => _sut.LayoutWithoutSnapping());

        _layoutsToFail.ShouldBe(0);
        _root.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();
        AssertNextScopeUnsnapsAndSnapsAgain();
    }

    [Fact]
    public void LayoutWithoutSnapping_ShouldLeaveTheCanvasSnapped_WhenTheLayoutAtTheEndOfTheScopeThrows()
    {
        IDisposable unsnapped = _sut.LayoutWithoutSnapping();
        _layoutsToFail = 1;

        Should.Throw<InvalidOperationException>(() => unsnapped.Dispose());

        _layoutsToFail.ShouldBe(0);
        _root.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();
        AssertNextScopeUnsnapsAndSnapsAgain();
    }

    private void AssertNextScopeUnsnapsAndSnapsAgain()
    {
        using (_sut.LayoutWithoutSnapping())
        {
            _root.EffectiveSnapLayoutToWholePixels.ShouldBeFalse();
            _root.GetAbsoluteWidth().ShouldBe(100.4f);
        }
        _root.EffectiveSnapLayoutToWholePixels.ShouldBeTrue();
        _root.GetAbsoluteWidth().ShouldBe(100);
    }
}
