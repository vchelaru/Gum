using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Input;
using Gum.Managers;
using Gum.Plugins;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Collections.Generic;

namespace Gum.Presentation.Tests;

/// <summary>
/// Canvas picking and marquee selection ignore the parts of an instance that a ClipsChildren
/// ancestor cuts away (#9299).
/// </summary>
public class PreciseHitTesterClipTests : BaseTestClass
{
    private static GraphicalUiElement CreateBox(float x, float y, float width, float height, GraphicalUiElement? parent = null)
    {
        GraphicalUiElement element = new GraphicalUiElement(new InvisibleRenderable())
        {
            X = x,
            Y = y,
            Width = width,
            Height = height,
            WidthUnits = DimensionUnitType.Absolute,
            HeightUnits = DimensionUnitType.Absolute,
        };
        if (parent != null)
        {
            element.Parent = parent;
        }
        return element;
    }

    [Fact]
    public void HasCursorOver_ChildOutsideNonClippingParent_IsHit()
    {
        GraphicalUiElement parent = CreateBox(100, 100, 200, 200);
        GraphicalUiElement child = CreateBox(0, 210, 200, 60, parent);

        new PreciseHitTester().HasCursorOver(child, 200, 340).ShouldBeTrue();
    }

    [Fact]
    public void HasCursorOver_ChildClippedOut_IsNotHit()
    {
        GraphicalUiElement parent = CreateBox(100, 100, 200, 200);
        parent.ClipsChildren = true;
        GraphicalUiElement child = CreateBox(0, 210, 200, 60, parent);

        new PreciseHitTester().HasCursorOver(child, 200, 340).ShouldBeFalse();
    }

    [Fact]
    public void HasCursorOver_ChildPartlyClipped_IsHitOnlyOnVisiblePart()
    {
        GraphicalUiElement parent = CreateBox(100, 100, 200, 200);
        parent.ClipsChildren = true;
        // Spans y 270-330; the clip ends at 300.
        GraphicalUiElement child = CreateBox(0, 170, 200, 60, parent);
        PreciseHitTester tester = new PreciseHitTester();

        tester.HasCursorOver(child, 200, 280).ShouldBeTrue();
        tester.HasCursorOver(child, 200, 320).ShouldBeFalse();
    }

    [Fact]
    public void HasCursorOver_NestedClip_UsesEveryClippingAncestor()
    {
        GraphicalUiElement outer = CreateBox(100, 100, 200, 200);
        outer.ClipsChildren = true;
        // A non-clipping layer in between does not stop the walk.
        GraphicalUiElement middle = CreateBox(0, 0, 200, 200, outer);
        GraphicalUiElement inner = CreateBox(0, 0, 200, 100, middle);
        inner.ClipsChildren = true;
        // Spans y 150-250: inside the outer clip, half outside the inner one (y 100-200).
        GraphicalUiElement grandchild = CreateBox(0, 50, 200, 100, inner);
        PreciseHitTester tester = new PreciseHitTester();

        tester.HasCursorOver(grandchild, 200, 175).ShouldBeTrue();
        tester.HasCursorOver(grandchild, 200, 225).ShouldBeFalse();
    }

    [Fact]
    public void HasCursorOver_RotatedClippingParent_ClipsToItsUnrotatedBounds()
    {
        // The renderer's scissor for a turned clipper is its unrotated box: x 100-300, y 100-300.
        GraphicalUiElement parent = CreateBox(100, 100, 200, 200);
        parent.ClipsChildren = true;
        parent.Rotation = 90;
        // Turned with the parent, the child covers x 100-150, y 50-100: outside the scissor.
        GraphicalUiElement child = CreateBox(0, 0, 50, 50, parent);
        GraphicalUiElement unclippedTwin = CreateBox(100, 100, 50, 50);
        unclippedTwin.Rotation = 90;
        PreciseHitTester tester = new PreciseHitTester();

        tester.HasCursorOver(unclippedTwin, 125, 75).ShouldBeTrue();
        tester.HasCursorOver(child, 125, 75).ShouldBeFalse();
    }

    [Fact]
    public void IntersectsRectangle_ChildOutsideNonClippingParent_IsSelected()
    {
        GraphicalUiElement parent = CreateBox(100, 100, 200, 200);
        GraphicalUiElement child = CreateBox(0, 210, 200, 60, parent);

        new PreciseHitTester().IntersectsRectangle(child, 150, 320, 250, 350).ShouldBeTrue();
    }

    [Fact]
    public void IntersectsRectangle_OnlyClippedPartEnclosed_IsNotSelected()
    {
        GraphicalUiElement parent = CreateBox(100, 100, 200, 200);
        parent.ClipsChildren = true;
        // Spans y 270-330; the clip ends at 300.
        GraphicalUiElement child = CreateBox(0, 170, 200, 60, parent);
        PreciseHitTester tester = new PreciseHitTester();

        tester.IntersectsRectangle(child, 150, 310, 250, 400).ShouldBeFalse();
        tester.IntersectsRectangle(child, 150, 290, 250, 400).ShouldBeTrue();
    }

    [Fact]
    public void IntersectsRectangle_NestedClip_UsesEveryClippingAncestor()
    {
        GraphicalUiElement outer = CreateBox(100, 100, 200, 200);
        outer.ClipsChildren = true;
        GraphicalUiElement inner = CreateBox(0, 0, 200, 100, outer);
        inner.ClipsChildren = true;
        // Spans y 150-250: inside the outer clip, half outside the inner one (y 100-200).
        GraphicalUiElement grandchild = CreateBox(0, 50, 200, 100, inner);
        PreciseHitTester tester = new PreciseHitTester();

        tester.IntersectsRectangle(grandchild, 150, 210, 250, 290).ShouldBeFalse();
        tester.IntersectsRectangle(grandchild, 150, 190, 250, 290).ShouldBeTrue();
    }

    [Fact]
    public void BoundsClip_ChildCrossingTheEdge_IsNotHitAnywhere()
    {
        GraphicalUiElement parent = CreateBox(100, 100, 200, 200);
        parent.ClipsChildren = true;
        parent.SetProperty("ClipMode", ClipMode.Bounds);
        // Spans y 270-330: crosses the bottom edge at 300, so the renderer skips it whole.
        GraphicalUiElement crossing = CreateBox(0, 170, 200, 60, parent);
        GraphicalUiElement inside = CreateBox(0, 0, 200, 60, parent);
        PreciseHitTester tester = new PreciseHitTester();

        tester.HasCursorOver(inside, 200, 130).ShouldBeTrue();
        tester.IntersectsRectangle(inside, 150, 120, 250, 140).ShouldBeTrue();
        tester.HasCursorOver(crossing, 200, 280).ShouldBeFalse();
        tester.IntersectsRectangle(crossing, 150, 260, 250, 290).ShouldBeFalse();
    }

    [Fact]
    public void BoundsClip_GrandchildOfASkippedChild_IsNotHit()
    {
        GraphicalUiElement parent = CreateBox(100, 100, 200, 200);
        parent.ClipsChildren = true;
        parent.SetProperty("ClipMode", ClipMode.Bounds);
        GraphicalUiElement crossing = CreateBox(0, 170, 200, 60, parent);
        // Inside the clip itself, but its parent is skipped with its whole subtree.
        GraphicalUiElement grandchild = CreateBox(0, 0, 50, 20, crossing);

        new PreciseHitTester().HasCursorOver(grandchild, 125, 280).ShouldBeFalse();
    }

    [Fact]
    public void BoundsClip_ChildLargerThanTheClip_IsNotHit_ButItsInsideChildrenAre()
    {
        GraphicalUiElement parent = CreateBox(100, 100, 200, 200);
        parent.ClipsChildren = true;
        parent.SetProperty("ClipMode", ClipMode.Bounds);
        // Taller than the clip: not drawn itself, children tested one by one (a scrolling panel).
        GraphicalUiElement panel = CreateBox(0, 0, 200, 400, parent);
        GraphicalUiElement row = CreateBox(0, 10, 200, 50, panel);
        PreciseHitTester tester = new PreciseHitTester();

        tester.HasCursorOver(panel, 200, 280).ShouldBeFalse();
        tester.HasCursorOver(row, 200, 130).ShouldBeTrue();
    }

    [Fact]
    public void RenderTargetContainer_CropsItsChildren_ForPointAndMarquee()
    {
        // A render target bakes into a texture sized to its own bounds, so it crops like a clip.
        GraphicalUiElement container = CreateBox(100, 100, 200, 200);
        ((InvisibleRenderable)container.RenderableComponent).IsRenderTarget = true;
        // Spans y 270-330; the bake ends at 300.
        GraphicalUiElement child = CreateBox(0, 170, 200, 60, container);
        PreciseHitTester tester = new PreciseHitTester();

        tester.HasCursorOver(child, 200, 280).ShouldBeTrue();
        tester.HasCursorOver(child, 200, 320).ShouldBeFalse();
        tester.IntersectsRectangle(child, 150, 290, 250, 400).ShouldBeTrue();
        tester.IntersectsRectangle(child, 150, 310, 250, 400).ShouldBeFalse();
    }

    [Fact]
    public void ComponentInstanceClipper_ClipsItsChildren()
    {
        // A component instance's internal children have the instance as their parent visual.
        GraphicalUiElement componentInstance = CreateBox(100, 100, 200, 200);
        componentInstance.ElementSave = new ComponentSave { Name = "ScrollView" };
        componentInstance.ClipsChildren = true;
        GraphicalUiElement internalChild = CreateBox(0, 210, 200, 60, componentInstance);
        internalChild.ElementGueContainingThis = componentInstance;

        new PreciseHitTester().HasCursorOver(internalChild, 200, 340).ShouldBeFalse();
        new PreciseHitTester().HasCursorOver(componentInstance, 200, 200).ShouldBeTrue();
    }

    [Fact]
    public void GetRepresentationAt_ClickWhereClippedItemWouldBe_SelectsNothing_AndInvisibleFallbackStillWorks()
    {
        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        InstanceSave scrollViewInstance = new InstanceSave { Name = "ScrollView", ParentContainer = screen };
        InstanceSave clippedInstance = new InstanceSave { Name = "Item5", ParentContainer = screen };
        InstanceSave hiddenInstance = new InstanceSave { Name = "Hidden", ParentContainer = screen };
        screen.Instances.Add(scrollViewInstance);
        screen.Instances.Add(clippedInstance);
        screen.Instances.Add(hiddenInstance);

        GraphicalUiElement screenGue = new GraphicalUiElement(new InvisibleRenderable()) { Name = "TestScreen", Tag = screen };
        GraphicalUiElement scrollView = CreateBox(100, 100, 200, 200, screenGue);
        scrollView.Tag = scrollViewInstance;
        scrollView.ClipsChildren = true;
        GraphicalUiElement clipped = CreateBox(0, 280, 200, 60, scrollView);
        clipped.Tag = clippedInstance;
        // A Visible=false instance off to the side stays selectable by clicking where it would be.
        GraphicalUiElement hidden = CreateBox(400, 100, 50, 50, screenGue);
        hidden.Tag = hiddenInstance;
        hidden.Visible = false;

        List<GraphicalUiElement> allIpsos = new List<GraphicalUiElement> { screenGue, scrollView, clipped, hidden };
        Mock<IWireframeObjectManager> wireframeManager = new Mock<IWireframeObjectManager>();
        wireframeManager.SetupGet(x => x.AllIpsos).Returns(allIpsos);
        wireframeManager.Setup(x => x.IsRepresentation(It.IsAny<IPositionedSizedObject>()))
            .Returns((IPositionedSizedObject ipso) => allIpsos.Contains(ipso));
        wireframeManager.Setup(x => x.GetSelectedRepresentations()).Returns(System.Array.Empty<GraphicalUiElement>());
        wireframeManager.Setup(x => x.GetRepresentation(It.IsAny<InstanceSave>(), It.IsAny<List<ElementWithState>>()))
            .Returns((InstanceSave instance, List<ElementWithState> _) => allIpsos.Find(item => item.Tag == instance));

        SelectionManager selectionManager = new SelectionManager(
            Mock.Of<ISelectedState>(),
            Mock.Of<IUndoManager>(),
            Mock.Of<IContextMenuState>(),
            Mock.Of<IDialogService>(),
            Mock.Of<IHotkeyManager>(),
            wireframeManager.Object,
            Mock.Of<IGuiCommands>(),
            Mock.Of<IWireframeEditorFactory>(),
            Mock.Of<INineSliceCoordinateRefresher>(),
            new PreciseHitTester(),
            Mock.Of<IMessenger>());
        List<ElementWithState> elementStack = new List<ElementWithState> { new ElementWithState(screen) };

        selectionManager.GetRepresentationAt(200, 410, trySkipSelected: false, elementStack).ShouldBeNull();
        selectionManager.GetRepresentationAt(425, 125, trySkipSelected: false, elementStack).ShouldBe(hidden);
    }
}
