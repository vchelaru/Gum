using Gum.GueDeriving;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.StateAnimation.Runtime;
using Gum.Wireframe;
using Xunit;
using Moq;
using RenderingLibrary;
using System.Collections.ObjectModel;

namespace MonoGameGum.Tests.Runtimes;
public class GraphicalUiElementTests : BaseTestClass
{
    // A rotated element's origin offset turns with it, so setting X on a centered-Y element moves
    // its drawn top-left by more than X alone; X must not be copied straight to the renderable (#6609).
    [Fact]
    public void X_RotatedCenteredYElement_ShouldMatchFullLayout()
    {
        ContainerRuntime parent = new();
        parent.Width = 300;
        parent.Height = 40;
        ContainerRuntime sut = new();
        sut.Height = 20;
        sut.YOrigin = VerticalAlignment.Center;
        sut.YUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        sut.Rotation = 30;
        parent.AddChild(sut);

        sut.X = 25;
        float placedX = ((IPositionedSizedObject)sut).X;
        sut.UpdateLayout();

        placedX.ShouldBe(((IPositionedSizedObject)sut).X, 0.001f);
    }

    // The Y counterpart: a root-level top-origin element turned about a centered X origin.
    [Fact]
    public void Y_RotatedCenteredXRootElement_ShouldMatchFullLayout()
    {
        ContainerRuntime sut = new();
        sut.Width = 40;
        sut.XOrigin = HorizontalAlignment.Center;
        sut.Rotation = 30;

        sut.Y = 25;
        float placedY = ((IPositionedSizedObject)sut).Y;
        sut.UpdateLayout();

        placedY.ShouldBe(((IPositionedSizedObject)sut).Y, 0.001f);
    }

    // Setting X or Y on a rotated element places it where a full layout would, for every origin.
    [Theory]
    [InlineData(30f)]
    [InlineData(-90f)]
    public void XY_RotatedRootElement_ShouldMatchFullLayoutForEveryOrigin(float rotation)
    {
        foreach (HorizontalAlignment xOrigin in new[] { HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right })
        {
            foreach (VerticalAlignment yOrigin in new[] { VerticalAlignment.Top, VerticalAlignment.Center, VerticalAlignment.Bottom })
            {
                ContainerRuntime sut = new();
                sut.Width = 40;
                sut.Height = 20;
                sut.XOrigin = xOrigin;
                sut.YOrigin = yOrigin;
                sut.Rotation = rotation;

                sut.X = 25;
                sut.Y = 15;
                float placedX = ((IPositionedSizedObject)sut).X;
                float placedY = ((IPositionedSizedObject)sut).Y;
                sut.UpdateLayout();

                placedX.ShouldBe(((IPositionedSizedObject)sut).X, 0.001f, $"X, {xOrigin}/{yOrigin}");
                placedY.ShouldBe(((IPositionedSizedObject)sut).Y, 0.001f, $"Y, {xOrigin}/{yOrigin}");
            }
        }
    }

    // Moving a root element is a pure translation for any origin, so it skips layout and still lands
    // exactly where a full layout puts it. Entities moving centered-origin visuals every frame rely on this.
    [Theory]
    [InlineData(0f)]
    [InlineData(30f)]
    public void XY_RootElementAnyOrigin_ShouldSkipLayoutAndMatchFullLayout(float rotation)
    {
        foreach (HorizontalAlignment xOrigin in new[] { HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right })
        {
            foreach (VerticalAlignment yOrigin in new[] { VerticalAlignment.Top, VerticalAlignment.Center, VerticalAlignment.Bottom })
            {
                ContainerRuntime sut = new();
                sut.Width = 37;
                sut.Height = 21;
                sut.XOrigin = xOrigin;
                sut.YOrigin = yOrigin;
                sut.Rotation = rotation;
                sut.Children.Add(new ContainerRuntime { XOrigin = HorizontalAlignment.Center, Width = 5 });

                int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;
                sut.X = 25.3f;
                sut.Y = -15.7f;
                int layouts = GraphicalUiElement.UpdateLayoutCallCount - layoutsBefore;
                float placedX = ((IPositionedSizedObject)sut).X;
                float placedY = ((IPositionedSizedObject)sut).Y;
                sut.UpdateLayout();

                layouts.ShouldBe(0, $"{xOrigin}/{yOrigin}");
                placedX.ShouldBe(((IPositionedSizedObject)sut).X, $"X, {xOrigin}/{yOrigin}");
                placedY.ShouldBe(((IPositionedSizedObject)sut).Y, $"Y, {xOrigin}/{yOrigin}");
            }
        }
    }

    [Fact]
    public void XY_CenteredChildOfRegularParent_ShouldSkipLayoutAndMatchFullLayout()
    {
        ContainerRuntime parent = new() { Width = 300, Height = 200 };
        ContainerRuntime sut = new() { Width = 37, Height = 21, XOrigin = HorizontalAlignment.Center, YOrigin = VerticalAlignment.Center };
        parent.AddChild(sut);

        int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;
        sut.X = 25.3f;
        sut.Y = 61.9f;
        int layouts = GraphicalUiElement.UpdateLayoutCallCount - layoutsBefore;
        float placedX = ((IPositionedSizedObject)sut).X;
        float placedY = ((IPositionedSizedObject)sut).Y;
        parent.UpdateLayout();

        layouts.ShouldBe(0);
        placedX.ShouldBe(((IPositionedSizedObject)sut).X);
        placedY.ShouldBe(((IPositionedSizedObject)sut).Y);
    }

    [Fact]
    public void Y_CenteredChildOfParentSizedToChildren_ShouldResizeParent()
    {
        ContainerRuntime parent = new() { HeightUnits = DimensionUnitType.RelativeToChildren, Height = 0 };
        ContainerRuntime sut = new() { Height = 20, YOrigin = VerticalAlignment.Center, Y = 10 };
        parent.AddChild(sut);
        float heightBefore = parent.GetAbsoluteHeight();

        sut.Y = 50;

        parent.GetAbsoluteHeight().ShouldBe(heightBefore + 40);
    }

    // The origin offset comes from the current size, so a size that follows children or text must
    // already be laid out when the position is placed directly.
    [Fact]
    public void X_CenteredSizedToChildren_AfterChildResize_ShouldMatchFullLayout()
    {
        ContainerRuntime sut = new() { WidthUnits = DimensionUnitType.RelativeToChildren, Width = 0, XOrigin = HorizontalAlignment.Center };
        ContainerRuntime child = new() { Width = 20 };
        sut.AddChild(child);
        child.Width = 53;

        sut.X = 11.5f;
        float placedX = ((IPositionedSizedObject)sut).X;
        sut.UpdateLayout();

        placedX.ShouldBe(((IPositionedSizedObject)sut).X);
        placedX.ShouldBe(11.5f - 53 / 2f);
    }

    [Fact]
    public void X_CenteredText_AfterTextChange_ShouldMatchFullLayout()
    {
        TextRuntime sut = new() { WidthUnits = DimensionUnitType.RelativeToChildren, Width = 0, XOrigin = HorizontalAlignment.Center };
        sut.Text = "a";
        sut.Text = "a much longer line of text";

        sut.X = 11.5f;
        float placedX = ((IPositionedSizedObject)sut).X;
        sut.UpdateLayout();

        placedX.ShouldBe(((IPositionedSizedObject)sut).X);
    }

    [Fact]
    public void X_CenteredWhileLayoutSuspended_ShouldUseSizeFromResumedLayout()
    {
        ContainerRuntime sut = new() { Width = 20, XOrigin = HorizontalAlignment.Center };

        sut.SuspendLayout();
        sut.Width = 80;
        sut.X = 10;
        sut.ResumeLayout();

        ((IPositionedSizedObject)sut).X.ShouldBe(10 - 40f);
    }

    [Fact]
    public void X_CenteredWhileAllLayoutSuspended_ShouldUseSizeFromResumedLayout()
    {
        ContainerRuntime sut = new() { Width = 20, XOrigin = HorizontalAlignment.Center };

        GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            sut.Width = 80;
            sut.X = 10;
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }
        sut.UpdateLayout();

        ((IPositionedSizedObject)sut).X.ShouldBe(10 - 40f);
    }

    // A parent sized to its children or stacking them depends on the child's position, so moving a
    // centered child there still lays the parent out.
    [Fact]
    public void X_CenteredChildOfParentSizedToChildren_ShouldResizeParent()
    {
        ContainerRuntime parent = new() { WidthUnits = DimensionUnitType.RelativeToChildren, Width = 0 };
        ContainerRuntime sut = new() { Width = 20, XOrigin = HorizontalAlignment.Center, X = 10 };
        parent.AddChild(sut);
        float widthBefore = parent.GetAbsoluteWidth();

        sut.X = 50;

        parent.GetAbsoluteWidth().ShouldBe(widthBefore + 40);
    }

    // A stacking or wrapping parent places its children, so moving a child there still lays it out:
    // the child (and the sibling after it) lands where a full layout of the parent puts it.
    [Theory]
    [InlineData(Gum.Managers.ChildrenLayout.LeftToRightStack, false)]
    [InlineData(Gum.Managers.ChildrenLayout.LeftToRightStack, true)]
    [InlineData(Gum.Managers.ChildrenLayout.TopToBottomStack, false)]
    [InlineData(Gum.Managers.ChildrenLayout.TopToBottomStack, true)]
    public void XY_ChildOfStack_ShouldMatchFullLayout(Gum.Managers.ChildrenLayout layout, bool wraps)
    {
        foreach (bool centered in new[] { false, true })
        {
            ContainerRuntime parent = new() { Width = 60, Height = 60, ChildrenLayout = layout, WrapsChildren = wraps };
            ContainerRuntime first = new() { Width = 30, Height = 30 };
            ContainerRuntime sut = new() { Width = 20, Height = 20 };
            ContainerRuntime last = new() { Width = 20, Height = 20 };
            if (centered)
            {
                sut.XOrigin = HorizontalAlignment.Center;
                sut.YOrigin = VerticalAlignment.Center;
            }
            parent.AddChild(first);
            parent.AddChild(sut);
            parent.AddChild(last);

            sut.X = 17;
            sut.Y = 23;
            float placedX = ((IPositionedSizedObject)sut).X;
            float placedY = ((IPositionedSizedObject)sut).Y;
            float lastX = ((IPositionedSizedObject)last).X;
            float lastY = ((IPositionedSizedObject)last).Y;
            parent.UpdateLayout();

            placedX.ShouldBe(((IPositionedSizedObject)sut).X, $"centered {centered}");
            placedY.ShouldBe(((IPositionedSizedObject)sut).Y, $"centered {centered}");
            lastX.ShouldBe(((IPositionedSizedObject)last).X, $"centered {centered}");
            lastY.ShouldBe(((IPositionedSizedObject)last).Y, $"centered {centered}");
        }
    }


    #region Constructor Tests

    [Fact]
    public void Constructor_ShouldCreateValidInstance()
    {
        GraphicalUiElement sut = new();


        sut.Children.ShouldNotBeNull();
    }

    #endregion

    #region AddToRoot

    [Fact]
    public void AddToRoot_ShouldAddToRootCorrectly()
    {
        GraphicalUiElement child = new();
        child.AddToRoot();

        child.Parent.ShouldBe(Gum.GumService.Default.Root);
        Gum.GumService.Default.Root.Children.ShouldContain(child);
    }

    [Fact]
    public void AddToRoot_ShouldBeInstanceMethod()
    {
        // AddToRoot is intentionally an instance method (not an extension) so it
        // resolves with zero using directives on every runtime. See issue #3119.
        System.Reflection.MethodInfo? method = typeof(GraphicalUiElement).GetMethod(
            "AddToRoot",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance,
            binder: null,
            types: Type.EmptyTypes,
            modifiers: null);

        method.ShouldNotBeNull();
    }

    [Fact]
    public void AddToRoot_ShouldThrow_WhenIGumServiceDefaultIsNotSet()
    {
        IGumService? originalDefault = IGumService.Default;
        try
        {
            IGumService.Default = null;

            GraphicalUiElement child = new();
            InvalidOperationException exception =
                Should.Throw<InvalidOperationException>(() => child.AddToRoot());
            exception.Message.ShouldContain("initialize", Case.Insensitive);
        }
        finally
        {
            IGumService.Default = originalDefault;
        }
    }

    #endregion

    #region RemoveFromRoot

    [Fact]
    public void RemoveFromRoot_ShouldBeInstanceMethod()
    {
        System.Reflection.MethodInfo? method = typeof(GraphicalUiElement).GetMethod(
            "RemoveFromRoot",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance,
            binder: null,
            types: Type.EmptyTypes,
            modifiers: null);

        method.ShouldNotBeNull();
    }

    [Fact]
    public void RemoveFromRoot_ShouldReverseAddToRoot()
    {
        GraphicalUiElement child = new();
        child.AddToRoot();
        child.RemoveFromRoot();

        child.Parent.ShouldBeNull();
        Gum.GumService.Default.Root.Children.ShouldNotContain(child);
    }

    #endregion

    #region Auto Grid

    [Fact]
    public void AutoGrid_ShouldPositionChildrenInGrid()
    {
        ContainerRuntime parent = new();
        parent.Width = 400;
        parent.Height = 400;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridHorizontal;
        parent.AutoGridHorizontalCells = 2;
        parent.AutoGridVerticalCells = 2;

        for (int i = 0; i < 4; i++)
        {
            ContainerRuntime child = new();
            parent.AddChild(child);
        }

        parent.Children[0].AbsoluteX.ShouldBe(0);
        parent.Children[0].AbsoluteY.ShouldBe(0);

        parent.Children[1].AbsoluteX.ShouldBe(200);
        parent.Children[1].AbsoluteY.ShouldBe(0);

        parent.Children[2].AbsoluteX.ShouldBe(0);
        parent.Children[2].AbsoluteY.ShouldBe(200);

        parent.Children[3].AbsoluteX.ShouldBe(200);
        parent.Children[3].AbsoluteY.ShouldBe(200);
    }

    [Fact]
    public void AutoGrid_ShouldPositionChildrenInGrid_WithSpacing()
    {
        ContainerRuntime parent = new();
        parent.Width = 405;
        parent.Height = 405;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        parent.StackSpacing = 5;

        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridHorizontal;
        parent.AutoGridHorizontalCells = 2;
        parent.AutoGridVerticalCells = 2;

        for (int i = 0; i < 4; i++)
        {
            ContainerRuntime child = new();
            parent.AddChild(child);
        }

        parent.Children[0].AbsoluteX.ShouldBe(0);
        parent.Children[0].AbsoluteY.ShouldBe(0);

        parent.Children[1].AbsoluteX.ShouldBe(205);
        parent.Children[1].AbsoluteY.ShouldBe(0);

        parent.Children[2].AbsoluteX.ShouldBe(0);
        parent.Children[2].AbsoluteY.ShouldBe(205);

        parent.Children[3].AbsoluteX.ShouldBe(205);
        parent.Children[3].AbsoluteY.ShouldBe(205);
    }

    [Fact]
    public void AutoGrid_ShouldResizeChildrenToFitGrid()
    {
        ContainerRuntime parent = new();
        parent.Width = 400;
        parent.Height = 400;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;
        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridHorizontal;
        parent.AutoGridHorizontalCells = 2;
        parent.AutoGridVerticalCells = 2;
        for (int i = 0; i < 4; i++)
        {
            ContainerRuntime child = new();
            child.Dock(Dock.Fill);
            parent.AddChild(child);
        }
        parent.Children[0].AbsoluteWidth.ShouldBe(200);
        parent.Children[0].AbsoluteHeight.ShouldBe(200);
        parent.Children[1].AbsoluteWidth.ShouldBe(200);
        parent.Children[1].AbsoluteHeight.ShouldBe(200);
        parent.Children[2].AbsoluteWidth.ShouldBe(200);
        parent.Children[2].AbsoluteHeight.ShouldBe(200);
        parent.Children[3].AbsoluteWidth.ShouldBe(200);
        parent.Children[3].AbsoluteHeight.ShouldBe(200);
    }

    [Fact]
    public void AutoGrid_ShouldResizeChildrenToFitGrid_WithSpacing()
    {
        ContainerRuntime parent = new();
        parent.Width = 405;
        parent.Height = 405;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;
        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridHorizontal;
        parent.AutoGridHorizontalCells = 2;
        parent.AutoGridVerticalCells = 2;

        parent.StackSpacing = 5;

        for (int i = 0; i < 4; i++)
        {
            ContainerRuntime child = new();
            child.Dock(Dock.Fill);
            parent.AddChild(child);
        }
        parent.Children[0].AbsoluteWidth.ShouldBe(200);
        parent.Children[0].AbsoluteHeight.ShouldBe(200);
        parent.Children[1].AbsoluteWidth.ShouldBe(200);
        parent.Children[1].AbsoluteHeight.ShouldBe(200);
        parent.Children[2].AbsoluteWidth.ShouldBe(200);
        parent.Children[2].AbsoluteHeight.ShouldBe(200);
        parent.Children[3].AbsoluteWidth.ShouldBe(200);
        parent.Children[3].AbsoluteHeight.ShouldBe(200);
    }

    [Fact]
    public void AutoGridHorizontal_ShouldSizeWidth_AccordingToColumnCount()
    {
        ContainerRuntime container = new();
        container.Width = 0;
        container.WidthUnits = DimensionUnitType.RelativeToChildren;

        container.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridHorizontal;
        container.AutoGridHorizontalCells = 2;
        container.AutoGridVerticalCells = 2;

        container.AbsoluteWidth.ShouldBe(0);

        AddChild();
        container.AbsoluteWidth.ShouldBe(200);

        AddChild();
        container.AbsoluteWidth.ShouldBe(200);

        AddChild();
        container.AbsoluteWidth.ShouldBe(200);

        AddChild();
        container.AbsoluteWidth.ShouldBe(200);

        AddChild();
        container.AbsoluteWidth.ShouldBe(200);

        void AddChild()
        {
            ContainerRuntime child = new();
            child.WidthUnits = DimensionUnitType.Absolute;
            child.Width = 100;
            container.AddChild(child);
        }
    }

    [Fact]
    public void AutoGridHorizontal_ShouldGrowHeight_AsRowsSpillPastVerticalCells()
    {
        ContainerRuntime container = new();
        container.Height = 0;
        container.HeightUnits = DimensionUnitType.RelativeToChildren;

        container.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridHorizontal;
        container.AutoGridHorizontalCells = 2;
        container.AutoGridVerticalCells = 2;

        container.AbsoluteHeight.ShouldBe(0);

        AddChild();
        container.AbsoluteHeight.ShouldBe(200);

        AddChild();
        container.AbsoluteHeight.ShouldBe(200);

        AddChild();
        container.AbsoluteHeight.ShouldBe(200);

        AddChild();
        container.AbsoluteHeight.ShouldBe(200);

        AddChild();
        container.AbsoluteHeight.ShouldBe(300);

        AddChild();
        AddChild();
        container.AbsoluteHeight.ShouldBe(400);

        void AddChild()
        {
            ContainerRuntime child = new();
            child.HeightUnits = DimensionUnitType.Absolute;
            child.Height = 100;
            container.AddChild(child);
        }
    }

    [Fact]
    public void AutoGridHorizontal_SizeRelativeToChildren_ShouldDistributExtraSize_ToAllCells()
    {
        ContainerRuntime container = new();
        container.Width = 100;
        container.WidthUnits = DimensionUnitType.RelativeToChildren;
        container.Height = 100;
        container.HeightUnits = DimensionUnitType.RelativeToChildren;

        container.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridHorizontal;
        container.AutoGridHorizontalCells = 2;
        container.AutoGridVerticalCells = 2;

        ContainerRuntime absoluteContainer = new();
        container.AddChild(absoluteContainer);
        absoluteContainer.Width = 50;
        absoluteContainer.WidthUnits = DimensionUnitType.Absolute;
        absoluteContainer.Height = 50;
        absoluteContainer.HeightUnits = DimensionUnitType.Absolute;

        ContainerRuntime fillContainer = new();
        container.AddChild(fillContainer);
        fillContainer.Dock(Dock.Fill);

        fillContainer.AbsoluteWidth.ShouldBe(100);
        fillContainer.AbsoluteHeight.ShouldBe(100);
        fillContainer.AbsoluteLeft.ShouldBe(100);

        ContainerRuntime fillContainer2 = new();
        fillContainer2.Name = nameof(fillContainer2);
        fillContainer2.Dock(Dock.Fill);
        container.AddChild(fillContainer2);

        fillContainer2.AbsoluteWidth.ShouldBe(100);
        fillContainer2.AbsoluteHeight.ShouldBe(100);
        fillContainer2.AbsoluteLeft.ShouldBe(0);
        fillContainer2.AbsoluteTop.ShouldBe(100);
    }

    [Fact]
    public void AutoGridVertical_ShouldSizeHeight_AccordingToRowCount()
    {
        ContainerRuntime container = new();
        container.Height = 0;
        container.HeightUnits = DimensionUnitType.RelativeToChildren;

        container.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridVertical;
        container.AutoGridHorizontalCells = 2;
        container.AutoGridVerticalCells = 2;

        container.AbsoluteHeight.ShouldBe(0);

        AddChild();
        container.AbsoluteHeight.ShouldBe(200);

        AddChild();
        container.AbsoluteHeight.ShouldBe(200);

        AddChild();
        container.AbsoluteHeight.ShouldBe(200);

        AddChild();
        container.AbsoluteHeight.ShouldBe(200);

        AddChild();
        container.AbsoluteHeight.ShouldBe(200);

        void AddChild()
        {
            ContainerRuntime child = new();
            child.HeightUnits = DimensionUnitType.Absolute;
            child.Height = 100;
            container.AddChild(child);
        }
    }

    [Fact]
    public void AutoGridVertical_ShouldGrowWidth_AsColumnsSpillPastHorizontalCells()
    {
        ContainerRuntime container = new();
        container.Width = 0;
        container.WidthUnits = DimensionUnitType.RelativeToChildren;

        container.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridVertical;
        container.AutoGridHorizontalCells = 2;
        container.AutoGridVerticalCells = 2;

        container.AbsoluteWidth.ShouldBe(0);

        AddChild();
        container.AbsoluteWidth.ShouldBe(200);

        AddChild();
        container.AbsoluteWidth.ShouldBe(200);

        AddChild();
        container.AbsoluteWidth.ShouldBe(200);

        AddChild();
        container.AbsoluteWidth.ShouldBe(200);

        AddChild();
        container.AbsoluteWidth.ShouldBe(300);

        AddChild();
        AddChild();
        container.AbsoluteWidth.ShouldBe(400);

        void AddChild()
        {
            ContainerRuntime child = new();
            child.WidthUnits = DimensionUnitType.Absolute;
            child.Width = 100;
            container.AddChild(child);
        }
    }


    [Fact]
    public void AutoGridVertical_SizeRelativeToChildren_ShouldDistributExtraSize_ToAllCells()
    {
        ContainerRuntime container = new();
        container.Width = 100;
        container.WidthUnits = DimensionUnitType.RelativeToChildren;
        container.Height = 100;
        container.HeightUnits = DimensionUnitType.RelativeToChildren;

        container.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridVertical;
        container.AutoGridHorizontalCells = 2;
        container.AutoGridVerticalCells = 2;

        ContainerRuntime absoluteContainer = new();
        container.AddChild(absoluteContainer);
        absoluteContainer.Width = 50;
        absoluteContainer.WidthUnits = DimensionUnitType.Absolute;
        absoluteContainer.Height = 50;
        absoluteContainer.HeightUnits = DimensionUnitType.Absolute;

        ContainerRuntime fillContainer = new();
        container.AddChild(fillContainer);
        fillContainer.Dock(Dock.Fill);

        fillContainer.AbsoluteWidth.ShouldBe(100);
        fillContainer.AbsoluteHeight.ShouldBe(100);
        fillContainer.AbsoluteLeft.ShouldBe(0);
        fillContainer.AbsoluteTop.ShouldBe(100);

        ContainerRuntime fillContainer2 = new();
        fillContainer2.Name = nameof(fillContainer2);
        fillContainer2.Dock(Dock.Fill);
        container.AddChild(fillContainer2);

        fillContainer2.AbsoluteWidth.ShouldBe(100);
        fillContainer2.AbsoluteHeight.ShouldBe(100);
        fillContainer2.AbsoluteLeft.ShouldBe(100);
        fillContainer2.AbsoluteTop.ShouldBe(0);
    }

    [Fact]
    public void AutoGridHorizontal_ShouldPackRows_WhenRowsSpillPastVerticalCells()
    {
        // Repro for #3166: an AutoGridHorizontal whose height is RelativeToChildren
        // (e.g. a ListBox InnerPanel). AutoGridVerticalCells is a *minimum* row count;
        // once the child count needs more rows than that, the rows must stay one cell
        // apart, not spread further apart with each added row. The parent height is
        // sized off max(AutoGridVerticalCells, requiredRows) rows, and the cell height
        // (which drives row offsets) must use that same row count - not the raw
        // AutoGridVerticalCells - or rows spread once they spill past the minimum.
        ContainerRuntime container = new();
        container.Width = 200;
        container.WidthUnits = DimensionUnitType.Absolute;
        container.Height = 0;
        container.HeightUnits = DimensionUnitType.RelativeToChildren;

        container.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridHorizontal;
        container.AutoGridHorizontalCells = 2;
        container.AutoGridVerticalCells = 2;

        for (int i = 0; i < 6; i++)
        {
            ContainerRuntime child = new();
            child.WidthUnits = DimensionUnitType.Absolute;
            child.Width = 100;
            child.HeightUnits = DimensionUnitType.Absolute;
            child.Height = 100;
            container.AddChild(child);
        }

        // 6 children in a 2-column grid => 3 rows (spilling past the 2 minimum rows),
        // each 100 tall.
        container.AbsoluteHeight.ShouldBe(300);

        container.Children[0].AbsoluteX.ShouldBe(0);
        container.Children[0].AbsoluteY.ShouldBe(0);

        container.Children[1].AbsoluteX.ShouldBe(100);
        container.Children[1].AbsoluteY.ShouldBe(0);

        container.Children[2].AbsoluteX.ShouldBe(0);
        container.Children[2].AbsoluteY.ShouldBe(100);

        container.Children[3].AbsoluteX.ShouldBe(100);
        container.Children[3].AbsoluteY.ShouldBe(100);

        container.Children[4].AbsoluteX.ShouldBe(0);
        container.Children[4].AbsoluteY.ShouldBe(200);

        container.Children[5].AbsoluteX.ShouldBe(100);
        container.Children[5].AbsoluteY.ShouldBe(200);
    }

    [Fact]
    public void AutoGridVertical_ShouldPackColumns_WhenColumnsSpillPastHorizontalCells()
    {
        // Symmetric counterpart to AutoGridHorizontal_ShouldPackRows_WhenRowsSpillPastVerticalCells (#3166):
        // an AutoGridVertical whose width is RelativeToChildren. AutoGridHorizontalCells
        // is a *minimum* column count; once the child count needs more columns than that,
        // the columns must stay one cell apart rather than spreading.
        ContainerRuntime container = new();
        container.Height = 200;
        container.HeightUnits = DimensionUnitType.Absolute;
        container.Width = 0;
        container.WidthUnits = DimensionUnitType.RelativeToChildren;

        container.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridVertical;
        container.AutoGridVerticalCells = 2;
        container.AutoGridHorizontalCells = 2;

        for (int i = 0; i < 6; i++)
        {
            ContainerRuntime child = new();
            child.WidthUnits = DimensionUnitType.Absolute;
            child.Width = 100;
            child.HeightUnits = DimensionUnitType.Absolute;
            child.Height = 100;
            container.AddChild(child);
        }

        // 6 children in a 2-row grid => 3 columns (spilling past the 2 minimum columns),
        // each 100 wide.
        container.AbsoluteWidth.ShouldBe(300);

        container.Children[0].AbsoluteX.ShouldBe(0);
        container.Children[0].AbsoluteY.ShouldBe(0);

        container.Children[1].AbsoluteX.ShouldBe(0);
        container.Children[1].AbsoluteY.ShouldBe(100);

        container.Children[2].AbsoluteX.ShouldBe(100);
        container.Children[2].AbsoluteY.ShouldBe(0);

        container.Children[3].AbsoluteX.ShouldBe(100);
        container.Children[3].AbsoluteY.ShouldBe(100);

        container.Children[4].AbsoluteX.ShouldBe(200);
        container.Children[4].AbsoluteY.ShouldBe(0);

        container.Children[5].AbsoluteX.ShouldBe(200);
        container.Children[5].AbsoluteY.ShouldBe(100);
    }

    #endregion

    #region Animation
    static (ComponentSave element, AnimationRuntime animation) CreateElementAndAnimation()
    {
        ComponentSave element = new();
        element.Name = "Animated component";
        element.States.Add(new StateSave { Name = "Default" });

        var category = new StateSaveCategory { Name = "Category1" };
        element.Categories.Add(category);

        var state1 = new StateSave { Name = "State1" };
        state1.Variables.Add(new() { Name = "X", Value = 0f });
        category.States.Add(state1);

        var state2 = new StateSave { Name = "State2" };
        state2.Variables.Add(new() { Name = "X", Value = 100f });
        category.States.Add(state2);

        var key1 = new KeyframeRuntime
        {
            InterpolationType = FlatRedBall.Glue.StateInterpolation.InterpolationType.Linear,
            Time = 0,
            StateName = "Category1/State1"
        };

        var key2 = new KeyframeRuntime
        {
            Time = 1,
            StateName = "Category1/State2"
        };

        var animation = new AnimationRuntime { Name = "Anim1" };
        animation.Keyframes.Add(key1);
        animation.Keyframes.Add(key2);
        animation.RefreshCumulativeStates(element);

        return (element, animation);
    }

    [Fact]
    public void UpdateAnimation_ShouldApplyAnimation()
    {
        var (element, animation) = CreateElementAndAnimation();
        var gue = new GraphicalUiElement(new InvisibleRenderable()) { ElementSave = element };

        gue.ApplyAnimation(animation, 0.5);

        gue.X.ShouldBe(50f);
    }

    [Fact]
    public void UpdateAnimation_ByIndex_ShouldApplyAnimation()
    {
        var (element, animation) = CreateElementAndAnimation();
        var gue = new GraphicalUiElement(new InvisibleRenderable())
        {
            ElementSave = element,
            Animations = new() { animation }
        };

        gue.ApplyAnimation(0, 1.0);

        gue.X.ShouldBe(100f);
    }

    [Fact]
    public void ApplyAnimation_ByName_ShouldApplyAnimation()
    {
        var (element, animation) = CreateElementAndAnimation();
        var gue = new GraphicalUiElement(new InvisibleRenderable())
        {
            ElementSave = element,
            Animations = new() { animation }
        };

        gue.ApplyAnimation("Anim1", 1.0);

        gue.X.ShouldBe(100f);
    }

    [Fact]
    public void GetAnimation_ShouldReturnNull_IfIndexInvalid()
    {
        var gue = new GraphicalUiElement(new InvisibleRenderable())
        {
            Animations = new()
        };

        gue.GetAnimation(1).ShouldBeNull();
    }

    [Fact]
    public void GetAnimation_ShouldReturnNull_IfNameInvalid()
    {
        var gue = new GraphicalUiElement(new InvisibleRenderable())
        {
            Animations = new()
        };

        gue.GetAnimation("Missing").ShouldBeNull();
    }

    [Fact]
    public void PlayAndStopAnimation_ShouldControlAnimation()
    {
        var (element, animation) = CreateElementAndAnimation();
        var gue = new GraphicalUiElement(new InvisibleRenderable())
        {
            ElementSave = element
        };

        gue.PlayAnimation(animation);
        gue.AnimateSelf(0.5);
        gue.X.ShouldBe(50f);

        gue.StopAnimation();
        gue.AnimateSelf(0.5);
        gue.X.ShouldBe(50f);
    }

    [Fact]
    public void ApplyAnimation_ShouldThrow_IfNull()
    {
        var gue = new GraphicalUiElement(new InvisibleRenderable());
        bool didThrow = false;
        try
        {
            gue.ApplyAnimation(animation: null!, timeInSeconds: 0);
        }
        catch (Exception)
        {
            didThrow = true;
        }
        didThrow.ShouldBeTrue();
    }

    [Fact]
    public void PlayAnimation_ShouldThrow_IfNull()
    {
        var gue = new GraphicalUiElement(new InvisibleRenderable());
        bool didThrow = false;
        try
        {
            gue.PlayAnimation(animation: null!);
        }
        catch (Exception)
        {
            didThrow = true;
        }
        didThrow.ShouldBeTrue();
    }

    [Fact]
    public void PlayAnimation_NullAnimationWithNoAnimationsLoadedInAnOlderProject_ShouldMentionLoadAnimations()
    {
        // A project older than version 11 needs LoadAnimations; a newer one loads its listed files itself.
        Gum.Managers.ObjectFinder.Self.GumProjectSave = new GumProjectSave { Version = 10 };
        GraphicalUiElement gue = new GraphicalUiElement(new InvisibleRenderable());
        gue.Animations = null;

        ArgumentNullException exception = Should.Throw<ArgumentNullException>(
            () => gue.PlayAnimation(animation: null!));

        exception.Message.ShouldContain("LoadAnimations");
    }

    [Fact]
    public void PlayAnimation_NullAnimationWithAnimationsLoaded_ShouldNotMentionLoadAnimations()
    {
        GraphicalUiElement gue = new GraphicalUiElement(new InvisibleRenderable());
        gue.Animations = new List<AnimationRuntime> { new AnimationRuntime { Name = "Fade" } };

        ArgumentNullException exception = Should.Throw<ArgumentNullException>(
            () => gue.PlayAnimation(animation: null!));

        exception.Message.ShouldNotContain("LoadAnimations");
        exception.Message.ShouldContain("GetAnimation");
    }

    [Fact]
    public void PlayAnimationAsync_NullAnimationWithNoAnimationsLoadedInAnOlderProject_ShouldMentionLoadAnimations()
    {
        // A project older than version 11 needs LoadAnimations; a newer one loads its listed files itself.
        Gum.Managers.ObjectFinder.Self.GumProjectSave = new GumProjectSave { Version = 10 };
        GraphicalUiElement gue = new GraphicalUiElement(new InvisibleRenderable());
        gue.Animations = null;

        ArgumentNullException exception = Should.Throw<ArgumentNullException>(
            () => gue.PlayAnimationAsync(animation: null!));

        exception.Message.ShouldContain("LoadAnimations");
    }

    [Fact]
    public void AnimationController_ShouldNotBeNull()
    {
        var gue = new GraphicalUiElement(new InvisibleRenderable());

        gue.AnimationController.ShouldNotBeNull();
    }

    [Fact]
    public void AnimationController_Pause_ShouldPauseAnimation()
    {
        var (element, animation) = CreateElementAndAnimation();
        var gue = new GraphicalUiElement(new InvisibleRenderable())
        {
            ElementSave = element
        };

        gue.PlayAnimation(animation);
        gue.AnimateSelf(0.3);
        gue.X.ShouldBeInRange(29.99f, 30.01f);

        gue.AnimationController.Pause();
        gue.AnimateSelf(0.5);

        // Should still be at 30 because animation is paused
        // tolerate floating point imprecision with a range check
        gue.X.ShouldBeInRange(29.99f, 30.01f);
        gue.AnimationController.IsPaused.ShouldBeTrue();
    }

    [Fact]
    public void AnimationController_Resume_ShouldResumeAnimation()
    {
        var (element, animation) = CreateElementAndAnimation();
        var gue = new GraphicalUiElement(new InvisibleRenderable())
        {
            ElementSave = element
        };

        gue.PlayAnimation(animation);
        gue.AnimateSelf(0.3);
        gue.AnimationController.Pause();
        gue.AnimationController.Resume();
        gue.AnimateSelf(0.2);

        gue.X.ShouldBe(50f);
        gue.AnimationController.IsPlaying.ShouldBeTrue();
    }

    [Fact]
    public void AnimationController_OnCompleted_ShouldFireWhenAnimationCompletes()
    {
        var (element, animation) = CreateElementAndAnimation();
        animation.Loops = false;
        var gue = new GraphicalUiElement(new InvisibleRenderable())
        {
            ElementSave = element
        };

        bool completedEventFired = false;
        gue.AnimationController.OnCompleted += () => completedEventFired = true;

        gue.PlayAnimation(animation);
        gue.AnimateSelf(1.5); // Exceeds animation length of 1.0

        completedEventFired.ShouldBeTrue();
        gue.AnimationController.IsStopped.ShouldBeTrue();
    }

    [Fact]
    public void AnimationController_StateProperties_ShouldReflectPlaybackState()
    {
        var (element, animation) = CreateElementAndAnimation();
        var gue = new GraphicalUiElement(new InvisibleRenderable())
        {
            ElementSave = element
        };

        gue.AnimationController.IsStopped.ShouldBeTrue();

        gue.PlayAnimation(animation);
        gue.AnimationController.IsPlaying.ShouldBeTrue();
        gue.AnimationController.CurrentAnimation.ShouldNotBeNull();

        gue.AnimationController.Pause();
        gue.AnimationController.IsPaused.ShouldBeTrue();

        gue.StopAnimation();
        gue.AnimationController.IsStopped.ShouldBeTrue();
    }
    #endregion

    #region ApplyState
    [Fact]
    public void ApplyState_ShouldApplyVariables()
    {
        ContainerRuntime container = new();
        StateSave state = new();

        state.Variables.Add(new VariableSave
        {
            Name = "X",
            Value = 42f
        });

        state.Variables.Add(new VariableSave
        {
            Name = "Y",
            Value = 84f
        });

        container.ApplyState(state);

        container.X.ShouldBe(42f);
        container.Y.ShouldBe(84f);
    }

    [Fact]
    public void ApplyState_ShouldSuspendLayout_ToReduceLayoutCallCount()
    {
        ContainerRuntime container = new();
        container.Dock(Dock.Fill);

        StateSave state = new();

        state.Variables.Add(new VariableSave
        {
            Name = "X",
            Value = 11f
        });

        state.Variables.Add(new VariableSave
        {
            Name = "Y",
            Value = 12f
        });

        state.Variables.Add(new VariableSave
        {
            Name = "Width",
            Value = 13f
        });


        state.Variables.Add(new VariableSave
        {
            Name = "Height",
            Value = 14f
        });
        int callCountBeforeApply = GraphicalUiElement.UpdateLayoutCallCount;

        container.ApplyState(state);

        int callCountAfterApply = GraphicalUiElement.UpdateLayoutCallCount;

        callCountAfterApply.ShouldBe(callCountBeforeApply + 1);
    }

    #endregion

    #region FillListWithChildrenByType
#pragma warning disable CS0618 // Test exists to cover the obsolete API; remove when the API is removed.
    [Fact]
    public void FillListWithChildrenByType_ShouldFillRecursively()
    {
        ContainerRuntime sut = new();

        sut.Children.Add(new SpriteRuntime());
        sut.Children.Add(new TextRuntime());
        ContainerRuntime childContainer = new();
        childContainer.Children.Add(new SpriteRuntime());
        sut.Children.Add(childContainer);

        var list = sut.FillListWithChildrenByTypeRecursively<SpriteRuntime>();

        list.Count.ShouldBe(2);
        list[0].ShouldBeOfType<SpriteRuntime>();
        list[1].ShouldBeOfType<SpriteRuntime>();
    }
#pragma warning restore CS0618

    #endregion

    #region Layout-related (Units, Width, Height)

    [Fact]
    public void Dock_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new ();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        ContainerRuntime dockLeft = new();
        parent.AddChild (dockLeft);
        dockLeft.Dock(Dock.Left);
        dockLeft.X.ShouldBe(0);
        dockLeft.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromSmall);
        dockLeft.XOrigin.ShouldBe(HorizontalAlignment.Left);
        dockLeft.Y.ShouldBe(0);
        dockLeft.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromMiddle);
        dockLeft.YOrigin.ShouldBe(VerticalAlignment.Center);
        dockLeft.Height.ShouldBe(0);
        dockLeft.HeightUnits.ShouldBe(DimensionUnitType.RelativeToParent);
    }

    [Fact]
    public void Anchor_TopLeft_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Center;
        anchor.YOrigin = VerticalAlignment.Center;

        // Perform action
        anchor.Anchor(Anchor.TopLeft);

        // Validate results
        anchor.X.ShouldBe(0);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromSmall);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Left);

        anchor.Y.ShouldBe(0);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromSmall);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Top);
    }

    [Fact]
    public void Anchor_Top_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Right;
        anchor.YOrigin = VerticalAlignment.Center;

        // Perform action
        anchor.Anchor(Anchor.Top);

        // Validate results
        anchor.X.ShouldBe(0);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromMiddle);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Center);

        anchor.Y.ShouldBe(0);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromSmall);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Top);
    }

    [Fact]
    public void Anchor_TopRight_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Center;
        anchor.YOrigin = VerticalAlignment.Center;

        // Perform action
        anchor.Anchor(Anchor.TopRight);

        // Validate results
        anchor.X.ShouldBe(0);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromLarge);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Right);

        anchor.Y.ShouldBe(0);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromSmall);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Top);
    }

    [Fact]
    public void Anchor_Left_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Center;
        anchor.YOrigin = VerticalAlignment.Top;

        // Perform action
        anchor.Anchor(Anchor.Left);

        // Validate results
        anchor.X.ShouldBe(0);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromSmall);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Left);

        anchor.Y.ShouldBe(0);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromMiddle);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Center);
    }

    [Fact]
    public void Anchor_Center_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Right;
        anchor.YOrigin = VerticalAlignment.Top;

        // Perform action
        anchor.Anchor(Anchor.Center);

        // Validate results
        anchor.X.ShouldBe(0);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromMiddle);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Center);

        anchor.Y.ShouldBe(0);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromMiddle);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Center);
    }

    [Fact]
    public void Anchor_Right_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Center;
        anchor.YOrigin = VerticalAlignment.Top;

        // Perform action
        anchor.Anchor(Anchor.Right);

        // Validate results
        anchor.X.ShouldBe(0);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromLarge);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Right);

        anchor.Y.ShouldBe(0);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromMiddle);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Center);
    }


    [Fact]
    public void Anchor_BottomLeft_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Center;
        anchor.YOrigin = VerticalAlignment.Top;

        // Perform action
        anchor.Anchor(Anchor.BottomLeft);

        // Validate results
        anchor.X.ShouldBe(0);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromSmall);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Left);

        anchor.Y.ShouldBe(0);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromLarge);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Bottom);
    }

    [Fact]
    public void Anchor_Bottom_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Right;
        anchor.YOrigin = VerticalAlignment.Top;

        // Perform action
        anchor.Anchor(Anchor.Bottom);

        // Validate results
        anchor.X.ShouldBe(0);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromMiddle);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Center);

        anchor.Y.ShouldBe(0);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromLarge);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Bottom);
    }

    [Fact]
    public void Anchor_BottomRight_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Center;
        anchor.YOrigin = VerticalAlignment.Top;

        // Perform action
        anchor.Anchor(Anchor.BottomRight);

        // Validate results
        anchor.X.ShouldBe(0);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromLarge);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Right);

        anchor.Y.ShouldBe(0);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromLarge);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Bottom);
    }


    [Fact]
    public void Anchor_CenterHorizontally_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Right;
        anchor.YOrigin = VerticalAlignment.Top;

        // Perform action
        anchor.Anchor(Anchor.CenterHorizontally);

        // Validate results
        anchor.X.ShouldBe(0);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromMiddle);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Center);

        // These should not have changed!
        anchor.Y.ShouldBe(200);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.Percentage);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Top);
    }


    [Fact]
    public void Anchor_CenterVertically_ShouldSetCorrectValues()
    {
        ContainerRuntime parent = new();
        parent.Width = 100;
        parent.Height = 100;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;

        // Setup control with value we want to change
        ContainerRuntime anchor = new();
        parent.AddChild(anchor);
        anchor.X = 100;
        anchor.Y = 200;
        anchor.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        anchor.XOrigin = HorizontalAlignment.Right;
        anchor.YOrigin = VerticalAlignment.Top;

        // Perform action
        anchor.Anchor(Anchor.CenterVertically);

        // Validate results
        anchor.X.ShouldBe(100);
        anchor.XUnits.ShouldBe(Gum.Converters.GeneralUnitType.Percentage);
        anchor.XOrigin.ShouldBe(HorizontalAlignment.Right);

        anchor.Y.ShouldBe(0);
        anchor.YUnits.ShouldBe(Gum.Converters.GeneralUnitType.PixelsFromMiddle);
        anchor.YOrigin.ShouldBe(VerticalAlignment.Center);
    }


    [Fact]
    public void HeightUnits_RelativeToChildren_ShouldUseChildrenHeight_AutoGrid()
    {
        ContainerRuntime parent = new();
        parent.Height = 0;
        parent.HeightUnits = DimensionUnitType.RelativeToChildren;

        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridHorizontal;
        parent.AutoGridHorizontalCells = 2;
        parent.AutoGridVerticalCells = 2;

        for (int i = 0; i < 4; i++)
        {
            ContainerRuntime child = new();
            child.Height = 100;
            child.HeightUnits = DimensionUnitType.Absolute;
            parent.AddChild(child);
        }

        parent.AbsoluteHeight.ShouldBe(200);

        parent.StackSpacing = 20;

        parent.AbsoluteHeight.ShouldBe(220);
    }

    [Fact]
    public void MaxHeight_ShouldNotWrapVerticalStack_UntilExceeded()
    {
        ContainerRuntime parent = new();
        parent.Height = 0;
        parent.HeightUnits = DimensionUnitType.RelativeToChildren;
        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack;
        parent.MaxHeight = 300;
        parent.WrapsChildren = true;

        for(int i = 0; i < 2; i++)
        {
            ContainerRuntime child = new ();
            child.Height = 100;
            child.HeightUnits = DimensionUnitType.Absolute;
            parent.AddChild(child);
        }

        parent.AbsoluteHeight.ShouldBe(200);
    }

    [Fact]
    public void MaxHeight_ShouldWrapVerticalStack_IfExceeded()
    {
        ContainerRuntime parent = new();
        parent.Height = 0;
        parent.Name = "Parent";
        parent.HeightUnits = DimensionUnitType.RelativeToChildren;
        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack;
        parent.MaxHeight = 150;
        parent.WrapsChildren = true;

        for (int i = 0; i < 2; i++)
        {
            ContainerRuntime child = new();
            child.Name = "Child " + i;
            child.Height = 100;
            child.HeightUnits = DimensionUnitType.Absolute;
            parent.AddChild(child);
        }

        parent.AbsoluteHeight.ShouldBe(100);
    }

    [Fact]
    public void MaxWidth_ShouldWrapHorizontalStack_IfExceeded()
    {
        ContainerRuntime parent = new();
        parent.Width = 0;
        parent.Name = "Parent";
        parent.WidthUnits = DimensionUnitType.RelativeToChildren;
        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.LeftToRightStack;
        parent.MaxWidth = 150;
        parent.WrapsChildren = true;

        for (int i = 0; i < 2; i++)
        {
            ContainerRuntime child = new();
            child.Name = "Child " + i;
            child.Width = 100;
            child.WidthUnits = DimensionUnitType.Absolute;
            parent.AddChild(child);
        }

        parent.AbsoluteWidth.ShouldBe(100);
    }

    [Fact]
    public void WidthUnits_RelativeToChildren_ShouldUseChildrenWidth_AutoGrid()
    {
        ContainerRuntime parent = new();
        parent.Width = 0;
        parent.WidthUnits = DimensionUnitType.RelativeToChildren;

        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.AutoGridHorizontal;
        parent.AutoGridHorizontalCells = 2;
        parent.AutoGridVerticalCells = 2;

        for (int i = 0; i < 4; i++)
        {
            ContainerRuntime child = new();
            child.Width = 100;
            child.WidthUnits = DimensionUnitType.Absolute;
            parent.AddChild(child);
        }

        parent.AbsoluteWidth.ShouldBe(200);

        parent.StackSpacing = 20;

        parent.AbsoluteWidth.ShouldBe(220);
    }

    [Fact]
    public void WidthUnits_Ratio_ShouldUseAvailableSpace()
    {
        ContainerRuntime parent = new ();
        parent.Width = 1000;

        ContainerRuntime sut = new();
        parent.Children.Add(sut);
        sut.Width = 1;
        sut.WidthUnits = DimensionUnitType.Ratio;

        sut.AbsoluteWidth.ShouldBe(1000);

        ContainerRuntime absoluteContainer = new();
        parent.AddChild(absoluteContainer);
        absoluteContainer.Width = 100;
        absoluteContainer.WidthUnits = DimensionUnitType.Absolute;

        sut.AbsoluteWidth.ShouldBe(900);

        ContainerRuntime percentContainer = new();
        parent.AddChild(percentContainer);
        percentContainer.Width = 5;
        percentContainer.WidthUnits = DimensionUnitType.PercentageOfParent;

        sut.AbsoluteWidth.ShouldBe(850);

        ContainerRuntime relativeToParentContainer = new();
        parent.AddChild(relativeToParentContainer);
        relativeToParentContainer.Width = -880; // 120 width
        relativeToParentContainer.WidthUnits = DimensionUnitType.RelativeToParent;

        sut.AbsoluteWidth.ShouldBe(850 - 120); // 730

        var mockSprite = new Mock<IPositionedSizedObject>()
            .As<IRenderable>()
            .As<IRenderableIpso>()
            .As<IVisible>()
            .As<ITextureCoordinate>();

        mockSprite
            .Setup(m=>m.SourceRectangle)
            .Returns(new System.Drawing.Rectangle(0, 0, 100, 100));
        ObservableCollection<IRenderableIpso> spriteChildren = new();
        mockSprite
            .As<IRenderableIpso>()
            .Setup(m => m.Children)
            .Returns(spriteChildren);
        mockSprite
            .As<IRenderableIpso>()
            .Setup(m => m.Width)
            .Returns(50);

        mockSprite
            .As<IVisible>()
            .Setup(m => m.AbsoluteVisible)
            .Returns(true);
        mockSprite
            .As<IVisible>()
            .Setup(m => m.Visible)
            .Returns(true);


        GraphicalUiElement percentOfSourceFile = new((IRenderable)mockSprite.Object);
        parent.AddChild(percentOfSourceFile);
        percentOfSourceFile.WidthUnits = DimensionUnitType.PercentageOfSourceFile;

        sut.AbsoluteWidth.ShouldBe(680);


        ContainerRuntime percentOtherDimension = new();
        parent.AddChild(percentOtherDimension);
        percentOtherDimension.Width = 50; // 50% of height
        percentOtherDimension.WidthUnits = DimensionUnitType.PercentageOfOtherDimension;
        percentOtherDimension.Height = 100; 
        sut.AbsoluteWidth.ShouldBe(630); 



    }

    [Fact]
    public void WidthUnits_Ratio_ShouldRespectAbsoluteMultipliedByFontScale()
    {
        GraphicalUiElement.GlobalFontScale = 2;

        ContainerRuntime parent = new();
        parent.Width = 1000;

        ContainerRuntime sut = new();
        parent.Children.Add(sut);
        sut.Width = 1;
        sut.WidthUnits = DimensionUnitType.Ratio;

        ContainerRuntime absoluteMultipliedByFontScaleContainer = new();
        parent.AddChild(absoluteMultipliedByFontScaleContainer);
        absoluteMultipliedByFontScaleContainer.Width = 100;
        absoluteMultipliedByFontScaleContainer.WidthUnits = DimensionUnitType.AbsoluteMultipliedByFontScale;

        sut.AbsoluteWidth.ShouldBe(800); // 1000 - (100 * 2)
    }

    [Fact]
    public void XValues_ShouldUpdateLayoutImmediately()
    {
        ContainerRuntime parent = new();
        parent.Width = 1000;
        parent.Height = 1000;

        ContainerRuntime child = new();
        parent.AddChild(child);

        child.AbsoluteX.ShouldBe(0);

        child.X = 80;
        child.AbsoluteX.ShouldBe(80);

        child.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        child.AbsoluteX.ShouldBe(800, 
            "because changing XUnits should immediately update parent");

        parent.Width = 500;
        child.AbsoluteX.ShouldBe(400,
            "because changing the parent width should immediately update the child");
    }


    [Fact]
    public void YUnits_ShouldBeIgnored_ForSubsequentStackedSiblings()
    {
        ContainerRuntime parent = new();
        parent.Height = 300;
        parent.HeightUnits = DimensionUnitType.Absolute;
        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack;

        ContainerRuntime child1 = new ContainerRuntime();
        parent.Children.Add(child1);
        child1.Height = 100;
        child1.HeightUnits = DimensionUnitType.Absolute;
        child1.AbsoluteTop.ShouldBe(0);

        ContainerRuntime child2 = new ();
        parent.Children.Add(child2);
        child2.YUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        child2.AbsoluteTop.ShouldBe(100);
    }

    #endregion

    #region Clone

    [Fact]
    public void Clone_ShouldNotKeepSourceParent()
    {
        ContainerRuntime parent = new();
        ContainerRuntime source = new();
        parent.AddChild(source);

        GraphicalUiElement clone = source.Clone();
        clone.UpdateLayout();

        clone.Parent.ShouldBeNull();
        parent.Children.ShouldNotContain(clone);
        ((IRenderableIpso)clone.RenderableComponent!).Parent.ShouldBeNull(
            "because layout must not parent the clone's renderable to the source's parent");
        ((IRenderableIpso)parent.RenderableComponent!).Children
            .ShouldNotContain((IRenderableIpso)clone.RenderableComponent!);
    }

    [Fact]
    public void Clone_ShouldJoinParent_WhenParentIsAssignedToSourceParent()
    {
        ContainerRuntime parent = new();
        ContainerRuntime source = new();
        parent.AddChild(source);

        GraphicalUiElement clone = source.Clone();
        clone.Parent = parent;

        parent.Children.ShouldContain(clone);
        ((IRenderableIpso)clone.RenderableComponent!).Parent.ShouldBe(parent);
    }

    [Fact]
    public void Clone_ShouldInheritBindingContextFromOwnParent_WithoutChangingSource()
    {
        ContainerRuntime sourceParent = new();
        sourceParent.BindingContext = "source context";
        ContainerRuntime source = new();
        sourceParent.AddChild(source);
        ContainerRuntime cloneParent = new();
        cloneParent.BindingContext = "clone context";

        GraphicalUiElement clone = source.Clone();
        cloneParent.AddChild(clone);

        clone.BindingContext.ShouldBe("clone context");
        source.BindingContext.ShouldBe("source context",
            "because the clone's parent change must not run the source's ParentChanged handler");
    }

    [Fact]
    public void Clone_ShouldHaveIndependentChildren()
    {
        ContainerRuntime source = new();
        ContainerRuntime sourceChild = new();
        source.AddChild(sourceChild);
        sourceChild.ElementGueContainingThis = source;

        GraphicalUiElement clone = source.Clone();
        ContainerRuntime cloneChild = new();
        clone.AddChild(cloneChild);
        cloneChild.ElementGueContainingThis = clone;

        clone.Children.ShouldNotContain(sourceChild);
        clone.ContainedElements.ShouldNotContain(sourceChild);
        clone.ContainedElements.ShouldNotBeSameAs(source.ContainedElements);
        source.Children.ShouldNotContain(cloneChild);
        source.ContainedElements.ShouldNotContain(cloneChild);
        sourceChild.Parent.ShouldBe(source);
    }

    [Fact]
    public void Clone_ShouldAddToAndRemoveFromManagersIndependently_WhenSourceWasAdded()
    {
        // Record what the add/remove hooks put on a layer, so the test doesn't depend on which
        // manager each renderable type is routed to. BaseTestClass restores the hooks.
        HashSet<IRenderableIpso> registered = new();
        GraphicalUiElement.AddRenderableToManagers = (renderable, _, _) => registered.Add(renderable);
        GraphicalUiElement.RemoveRenderableFromManagers = (renderable, _) => registered.Remove(renderable);

        SpriteRuntime source = new();
        source.AddToManagers(SystemManagers.Default, new Layer());
        IRenderableIpso sourceRenderable = (IRenderableIpso)source.RenderableComponent!;

        GraphicalUiElement clone = source.Clone();
        clone.AddToManagers(SystemManagers.Default, new Layer());
        IRenderableIpso cloneRenderable = (IRenderableIpso)clone.RenderableComponent!;

        registered.ShouldContain(cloneRenderable,
            "because the clone was never added, even though the source was");

        source.RemoveFromManagers();
        registered.ShouldNotContain(sourceRenderable);
        registered.ShouldContain(cloneRenderable, "because removing the source must not remove the clone");

        clone.RemoveFromManagers();
        registered.ShouldNotContain(cloneRenderable);
    }

    [Fact]
    public void Clone_ShouldResolveEffectiveManagersThroughNewParent_WhenSourceWasAdded()
    {
        ContainerRuntime parent = new();
        parent.AddToManagers(SystemManagers.Default, new Layer());
        ContainerRuntime source = new();
        source.AddToManagers(SystemManagers.Default, new Layer());

        GraphicalUiElement clone = source.Clone();
        clone.EffectiveManagers.ShouldBeNull("because the clone starts detached");
        parent.AddChild(clone);

        clone.EffectiveManagers.ShouldBe(SystemManagers.Default);
    }

    [Fact]
    public void Clone_ShouldNotRaiseSourceEventHandlers()
    {
        ContainerRuntime source = new();
        int clickCount = 0;
        int sizeChangedCount = 0;
        int bindingContextChangedCount = 0;
        source.Click += (_, _) => clickCount++;
        source.SizeChanged += (_, _) => sizeChangedCount++;
        source.BindingContextChanged += (_, _) => bindingContextChangedCount++;

        ContainerRuntime clone = (ContainerRuntime)source.Clone();
        clone.CallClick();
        clone.Width = source.Width + 10;
        clone.BindingContext = new object();

        clickCount.ShouldBe(0);
        sizeChangedCount.ShouldBe(0);
        bindingContextChangedCount.ShouldBe(0);

        source.CallClick();
        clickCount.ShouldBe(1, "because the source keeps its own handlers");
    }

    [Fact]
    public void Clone_OfFormsVisual_ShouldNotReferenceOrDriveSourceControl()
    {
        Gum.Forms.Controls.Button button = new();
        int buttonClickCount = 0;
        button.Click += (_, _) => buttonClickCount++;

        InteractiveGue clone = (InteractiveGue)button.Visual.Clone();
        clone.CallClick();

        clone.FormsControlAsObject.ShouldBeNull(
            "because the source's control uses the source as its Visual, not the clone");
        buttonClickCount.ShouldBe(0);
    }

    [Fact]
    public void Clone_SetBindingOnClone_ShouldNotBindSource()
    {
        CloneViewModel viewModel = new();
        ContainerRuntime source = new();
        source.BindingContext = viewModel;
        source.SetBinding(nameof(source.Width), nameof(viewModel.Width));

        GraphicalUiElement clone = source.Clone();
        clone.SetBinding(nameof(clone.Height), nameof(viewModel.Height));
        clone.BindingContext = viewModel;
        viewModel.Height = 77;

        clone.Height.ShouldBe(77);
        source.Height.ShouldNotBe(77, "because the clone's binding must not be added to the source");
    }

    [Fact]
    public void Clone_OfBoundElement_ShouldFollowItsOwnViewModel()
    {
        ContainerRuntime source = new();
        source.SetBinding(nameof(source.Width), nameof(CloneViewModel.Width));
        source.SetBinding(nameof(source.Height), "Child.Value");
        source.SetBinding(nameof(source.X), nameof(CloneViewModel.Height), "{0:N0}");

        GraphicalUiElement clone = source.Clone();
        CloneViewModel cloneViewModel = new() { Width = 40, Child = new CloneChild { Value = 12 } };
        clone.BindingContext = cloneViewModel;
        cloneViewModel.Width = 55;
        cloneViewModel.Height = 66;
        cloneViewModel.Child.Value = 13;

        clone.Width.ShouldBe(55);
        clone.Height.ShouldBe(13);
        clone.X.ShouldBe(66);
        source.Width.ShouldNotBe(55, "because the clone's context must not reach the source");
    }

    [Fact]
    public void Clone_ChangingBindingOnClone_ShouldNotChangeSourceBindings()
    {
        CloneViewModel viewModel = new();
        ContainerRuntime source = new();
        source.BindingContext = viewModel;
        source.SetBinding(nameof(source.Width), nameof(CloneViewModel.Width));

        GraphicalUiElement clone = source.Clone();
        clone.SetBinding(nameof(clone.Width), nameof(CloneViewModel.Height));
        clone.BindingContext = viewModel;
        viewModel.Height = 33;
        viewModel.Width = 44;

        clone.Width.ShouldBe(33, "because the clone's Width was rebound to Height");
        source.Width.ShouldBe(44, "because the source's Width binding must be unchanged");
    }

    [Fact]
    public void Clone_ShouldNotCopyExplicitBindingContext()
    {
        ContainerRuntime source = new();
        source.BindingContext = new CloneViewModel();
        source.SetBinding(nameof(source.Width), nameof(CloneViewModel.Width));

        GraphicalUiElement clone = source.Clone();

        clone.BindingContext.ShouldBeNull();
    }

    [Fact]
    public void Clone_ShouldReplayBindingContextBinding()
    {
        ContainerRuntime parent = new();
        ContainerRuntime source = new();
        parent.AddChild(source);
        source.SetBinding(nameof(source.BindingContext), nameof(CloneViewModel.Child));

        ContainerRuntime cloneParent = new();
        GraphicalUiElement clone = source.Clone();
        cloneParent.AddChild(clone);
        CloneViewModel cloneViewModel = new() { Child = new CloneChild { Value = 3 } };
        cloneParent.BindingContext = cloneViewModel;

        clone.BindingContext.ShouldBe(cloneViewModel.Child);
        source.BindingContext.ShouldBeNull();
    }

    [Fact]
    public void Clone_OfBoundText_ShouldNotWriteToSourceRenderable()
    {
        TextRuntime source = new();
        source.Text = "source";
        source.SetBinding(nameof(source.Text), nameof(CloneViewModel.Name));

        GraphicalUiElement clone = source.Clone();
        clone.BindingContext = new CloneViewModel { Name = "from clone view model" };

        ((TextRuntime)clone).Text.ShouldBe("from clone view model");
        source.Text.ShouldBe("source");
    }

    [Theory]
    [MemberData(nameof(RuntimeTypes))]
    public void Clone_ShouldNotKeepReferencesToSourceRenderables(Type runtimeType)
    {
        System.Reflection.ConstructorInfo constructor = runtimeType.GetConstructors()
            .First(ctor => ctor.GetParameters().All(p => p.IsOptional));
        GraphicalUiElement source = (GraphicalUiElement)constructor.Invoke(
            constructor.GetParameters().Select(p => p.DefaultValue).ToArray());
        // Runtimes cache their renderable lazily, so read every property to fill those caches.
        foreach (System.Reflection.PropertyInfo property in runtimeType.GetProperties())
        {
            if (property.GetIndexParameters().Length == 0 && property.CanRead)
            {
                try { property.GetValue(source); } catch { }
            }
        }

        GraphicalUiElement clone = source.Clone();

        for (Type? type = runtimeType; type != null && type != typeof(object); type = type.BaseType)
        {
            foreach (System.Reflection.FieldInfo field in type.GetFields(
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
            {
                object? sourceValue = field.GetValue(source);
                if (sourceValue is IRenderable)
                {
                    field.GetValue(clone).ShouldNotBeSameAs(sourceValue,
                        $"because {type.Name}.{field.Name} on the clone would write to the source's renderable");
                }
            }
        }
    }

    [Fact]
    public void Clone_AddingDefinitionsToClone_ShouldNotAddThemToSource()
    {
        ContainerRuntime source = new();
        StateSave sourceState = new() { Name = "SourceState" };
        StateSaveCategory sourceCategory = new() { Name = "SourceCategory" };
        AnimationRuntime sourceAnimation = new() { Name = "SourceAnimation" };
        source.AddStates(new List<StateSave> { sourceState });
        source.AddCategory(sourceCategory);
        source.AddExposedVariable("SourceExposed", "Child.Width");
        source.Animations = new List<AnimationRuntime> { sourceAnimation };

        GraphicalUiElement clone = source.Clone();
        clone.AddStates(new List<StateSave> { new StateSave { Name = "CloneState" } });
        clone.AddCategory(new StateSaveCategory { Name = "CloneCategory" });
        clone.AddExposedVariable("CloneExposed", "Child.Height");
        clone.Animations!.Add(new AnimationRuntime { Name = "CloneAnimation" });

        clone.States.ShouldContainKey("SourceState");
        clone.Categories.ShouldContainKey("SourceCategory");
        clone.IsExposedVariable("SourceExposed").ShouldBeTrue();
        clone.Animations.ShouldContain(sourceAnimation);

        source.States.ShouldNotContainKey("CloneState");
        source.Categories.ShouldNotContainKey("CloneCategory");
        source.IsExposedVariable("CloneExposed").ShouldBeFalse();
        source.Animations.Count.ShouldBe(1);
    }

    [Fact]
    public void Clone_ExposedVariableAddedToClone_ShouldNotRedirectSourceSetProperty()
    {
        ContainerRuntime source = new();
        ContainerRuntime sourceChild = new() { Name = "Child", Width = 10 };
        source.AddChild(sourceChild);
        sourceChild.ElementGueContainingThis = source;

        GraphicalUiElement clone = source.Clone();
        clone.AddExposedVariable("ChildWidth", "Child.Width");
        source.SetProperty("ChildWidth", 50f);

        sourceChild.Width.ShouldBe(10, "because the exposed variable was added to the clone only");
    }

    [Fact]
    public void Clone_PlayAnimationOnClone_ShouldNotPlayOnSource()
    {
        ContainerRuntime source = new();
        AnimationRuntime animation = new() { Name = "Fade" };

        GraphicalUiElement clone = source.Clone();
        clone.PlayAnimation(animation);

        clone.AnimationController.IsPlaying.ShouldBeTrue();
        source.AnimationController.IsPlaying.ShouldBeFalse();
    }

    [Fact]
    public void Clone_PendingCustomVariableSetOnClone_ShouldNotReachSourceControl()
    {
        ContainerRuntime source = new();
        source.SetProperty(nameof(CloneCustomVariableHolder.Skin), "source.png");
        source.SetProperty(nameof(CloneCustomVariableHolder.Sound), "source.wav");

        ContainerRuntime clone = (ContainerRuntime)source.Clone();
        clone.SetProperty(nameof(CloneCustomVariableHolder.Skin), "clone.png");
        CloneCustomVariableHolder sourceControl = new();
        source.FormsControlAsObject = sourceControl;
        CloneCustomVariableHolder cloneControl = new();
        clone.FormsControlAsObject = cloneControl;

        sourceControl.Skin.ShouldBe("source.png");
        sourceControl.Sound.ShouldBe("source.wav");
        cloneControl.Skin.ShouldBe("clone.png");
        cloneControl.Sound.ShouldBe("source.wav",
            "because the clone keeps the values the source was waiting to apply");
    }

    [Fact]
    public void Clone_ApplyStateOnCloneWhileSourceIsApplyingIt_ShouldApply()
    {
        ContainerRuntime source = new();
        GraphicalUiElement? clone = null;
        int applyCount = 0;
        StateSave state = new() { Name = "Recursive" };
        state.Apply = () =>
        {
            applyCount++;
            if (clone == null)
            {
                clone = source.Clone();
                clone.ApplyState(state);
            }
        };

        source.ApplyState(state);

        applyCount.ShouldBe(2, "because the clone is not in the middle of applying the state, the source is");
    }

    [Fact]
    public void Clone_OfSuspendedSource_ShouldApplySourcePendingLayoutOnResume()
    {
        ContainerRuntime source = new() { Width = 10 };
        source.SuspendLayout();
        source.Width = 123;

        GraphicalUiElement clone = source.Clone();
        clone.ResumeLayout();

        clone.AbsoluteWidth.ShouldBe(123);
    }

    [Fact]
    public void Clone_LaidOutDuringSourceLayout_ShouldNotMakeSourceRepeatChildLayout()
    {
        int independentLayouts = CountParentLayoutsWhenChildResizeLaysOutAnother(useClone: false);
        int cloneLayouts = CountParentLayoutsWhenChildResizeLaysOutAnother(useClone: true);

        cloneLayouts.ShouldBe(independentLayouts,
            "because laying out the clone must not reset which children the source already laid out");
    }

    // Lays out a content-sized parent whose second child resizes during the parent's first
    // children pass; that child's SizeChanged lays out another element mid-pass.
    private static int CountParentLayoutsWhenChildResizeLaysOutAnother(bool useClone)
    {
        ContainerRuntime parent = new() { WidthUnits = DimensionUnitType.RelativeToChildren, Width = 0 };
        ContainerRuntime first = new();
        ContainerRuntime second = new();
        parent.AddChild(first);
        parent.AddChild(second);
        GraphicalUiElement other = useClone
            ? parent.Clone()
            : new ContainerRuntime { WidthUnits = DimensionUnitType.RelativeToChildren, Width = 0 };
        second.SizeChanged += (_, _) => other.UpdateLayout();

        GraphicalUiElement.IsAllLayoutSuspended = true;
        second.Width = second.Width + 50;
        GraphicalUiElement.IsAllLayoutSuspended = false;

        int before = GraphicalUiElement.UpdateLayoutCallCount;
        parent.UpdateLayout();
        return GraphicalUiElement.UpdateLayoutCallCount - before;
    }

    [Fact]
    public void Clone_StackLayoutOnClone_ShouldNotChangeSourceRowDimensions()
    {
        ContainerRuntime source = new()
        {
            ChildrenLayout = Gum.Managers.ChildrenLayout.LeftToRightStack,
            WrapsChildren = true
        };
        source.AddChild(new ContainerRuntime { Width = 10, Height = 10 });
        source.UpdateLayout();
        source.StackedRowOrColumnDimensions.ShouldNotBeNull();
        float sourceRowHeight = source.StackedRowOrColumnDimensions![0];

        GraphicalUiElement clone = source.Clone();
        clone.AddChild(new ContainerRuntime { Width = 10, Height = sourceRowHeight + 90 });
        clone.UpdateLayout();

        source.StackedRowOrColumnDimensions[0].ShouldBe(sourceRowHeight);
    }

    // Reference-typed instance fields a clone may share with its source.
    private static readonly HashSet<string> FieldsSharedWithClone = new()
    {
        "name", // immutable string
        "<ElementSave>k__BackingField", // the element definition
        "_referenceGraph", // derived from the element definition, shared by every element built from it
        "mTagIfNoContainedObject", // user data, like an assigned BindingContext
        "<ExplicitIVisibleParent>k__BackingField", // assigned by FlatRedBall, never read by Gum
    };

    // Reference-typed instance fields that belong to one element, so a clone needs its own (or none).
    private static readonly HashSet<string> FieldsOwnedByEachElement = new()
    {
        "currentDirtyState",
        "_rowColumnPassChild",
        "_spareDirtyState",
        "fullyUpdatedChildren",
        "statesInStack",
        "_pendingCustomVariables",
        "_projectFormsValues",
        "_referenceInputs",
        "mExposedVariables",
        "mStates",
        "mCategories",
        "_appliedCategoryStates",
        "_settledDefaultPicks",
        "_buildTimeCategoryStates", "_pickedReferenceStates",
        "_contentWatch",
        "<StackedRowOrColumnDimensions>k__BackingField",
        "_placementInputs",
        "_ratioSiblingTotals",
        "<Animations>k__BackingField",
        "<AnimationsFromProject>k__BackingField",
        "_animationController",
        "_invalidateSubtreeCachesAction",
        "_markLayoutInputChangedAction",
        "mContainedObjectAsIpso",
        "mContainedObjectAsIVisible",
        "_childrenWrapper",
        "_parent",
        "mWhatContainsThis",
        "mWhatThisContains",
        "mManagers",
        // Set only while PreRender(ISystemManagers) runs, so it is null on any element being cloned.
        "_preRenderDrawingManagers",
        "mLayer",
        "_propertyRegistry",
        "_bindingTargetContextChanged",
        "mBindingContext",
        "mInheritedBindingContext",
        "SizeChanged",
        "PositionChanged",
        "VisibleChanged",
        "LayoutResumed",
        "ParentChanged",
        "PropertyChanged",
        "BindingContextChanged",
        "InheritedBindingContextChanged",
        "_formsControlAsObject",
        "_losePush",
        "Click",
        "ClickBubbling",
        "ClickPreview",
        "DoubleClick",
        "Dragging",
        "EnabledChange",
        "HoverOver",
        "MouseWheelScroll",
        "Push",
        "PushPreview",
        "RemovedAsPushed",
        "RightClick",
        "RollOff",
        "RollOffIncludingChildren",
        "RollOn",
        "RollOnIncludingChildren",
        "RollOver",
        "RollOverBubbling",
    };

    [Fact]
    public void Clone_AfterACategoricalStateWasApplied_StartsWithItAndApplyingAnotherOnTheCloneLeavesTheSource()
    {
        ContainerRuntime source = new();
        StateSaveCategory category = new StateSaveCategory { Name = "MyCategory" };
        StateSave stateA = new StateSave { Name = "A" };
        stateA.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 10f, SetsValue = true });
        StateSave stateB = new StateSave { Name = "B" };
        stateB.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 20f, SetsValue = true });
        category.States.Add(stateA);
        category.States.Add(stateB);
        source.AddCategory(category);
        source.SetProperty("MyCategoryState", "A");

        GraphicalUiElement clone = source.Clone();
        clone.Width = 0;
        clone.ReapplyAppliedCategoryStatesRecursive();
        clone.Width.ShouldBe(10f);

        clone.SetProperty("MyCategoryState", "B");
        source.Width = 0;
        source.ReapplyAppliedCategoryStatesRecursive();

        source.Width.ShouldBe(10f);
    }

    [Fact]
    public void Clone_ShouldNotShareAnyPerElementReferenceWithSource()
    {
        ContainerRuntime parent = new() { BindingContext = new CloneViewModel() };
        ContainerRuntime source = new() { ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack };
        parent.AddChild(source);
        source.ElementGueContainingThis = parent;
        source.AddChild(new ContainerRuntime());
        // An append to a stack that has a child leaves it with what its children were placed from.
        source.AddChild(new ContainerRuntime());
        // A Ratio child leaves the source with totals for its Ratio children.
        source.AddChild(new ContainerRuntime { HeightUnits = Gum.DataTypes.DimensionUnitType.Ratio });
        source.UpdateLayout();
        source.AddStates(new List<StateSave> { new StateSave { Name = "State" } });
        source.AddCategory(new StateSaveCategory { Name = "Category" });
        source.AddExposedVariable("Exposed", "Child.Width");
        source.Animations = new List<AnimationRuntime>();
        source.AnimationsFromProject = new List<AnimationRuntime>();
        source.SetProperty("NotAPropertyOfTheVisual", "pending");
        source.SetBinding(nameof(source.Width), nameof(CloneViewModel.Width));
        source.SizeChanged += (_, _) => { };
        source.Click += (_, _) => { };
        source.SuspendLayout();
        source.Height = source.Height + 10;

        GraphicalUiElement clone = source.Clone();

        foreach (Type type in new[] { typeof(GraphicalUiElement), typeof(InteractiveGue) })
        {
            foreach (System.Reflection.FieldInfo field in type.GetFields(
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
            {
                if (field.FieldType.IsValueType || FieldsSharedWithClone.Contains(field.Name))
                {
                    continue;
                }
                FieldsOwnedByEachElement.ShouldContain(field.Name,
                    $"{type.Name}.{field.Name} is a new reference field: add it to {nameof(FieldsSharedWithClone)} " +
                    $"or {nameof(FieldsOwnedByEachElement)}, and give the clone its own in Clone() if it is per-element");

                object? sourceValue = field.GetValue(source);
                if (sourceValue != null)
                {
                    field.GetValue(clone).ShouldNotBeSameAs(sourceValue,
                        $"because {type.Name}.{field.Name} belongs to the source");
                }
            }
        }
    }

    public static TheoryData<Type> RuntimeTypes()
    {
        TheoryData<Type> data = new();
        foreach (Type type in typeof(SpriteRuntime).Assembly.GetTypes()
            .Where(item => item.Namespace == typeof(SpriteRuntime).Namespace
                && item.IsSubclassOf(typeof(GraphicalUiElement))
                && !item.IsAbstract
                && item.GetConstructors().Any(ctor => ctor.GetParameters().All(p => p.IsOptional)))
            .OrderBy(item => item.Name))
        {
            data.Add(type);
        }
        return data;
    }

    // Stands in for a Forms control that owns custom variables the visual doesn't declare.
    private class CloneCustomVariableHolder
    {
        public string? Skin { get; set; }

        public string? Sound { get; set; }
    }

    private class CloneViewModel : Gum.Mvvm.ViewModel
    {
        public float Width
        {
            get => Get<float>();
            set => Set(value);
        }

        public float Height
        {
            get => Get<float>();
            set => Set(value);
        }

        public string Name
        {
            get => Get<string>();
            set => Set(value);
        }

        public CloneChild Child
        {
            get => Get<CloneChild>();
            set => Set(value);
        }
    }

    private class CloneChild : Gum.Mvvm.ViewModel
    {
        public float Value
        {
            get => Get<float>();
            set => Set(value);
        }
    }

    #endregion

    #region Parent/Children related

    [Fact]
    public void AddChild_ShouldSetParentOnChild()
    {
        ContainerRuntime parent = new ();
        ContainerRuntime child = new ();
        parent.AddChild(child);
        child.Parent.ShouldBe(parent);
    }

    [Fact]
    public void AddChild_ShouldPopulateChildren()
    {
        ContainerRuntime parent = new ();
        ContainerRuntime child = new ();
        parent.AddChild(child);
        parent.Children.ShouldContain(child);
    }

#if FULL_DIAGNOSTICS
    [Fact]
    public void AddChild_ShouldThrowException_OnAddingSelf()
    {
        ContainerRuntime container = new();
        bool didThrow = false;
        try
        {
            container.AddChild(container);
        }
        catch(Exception e)
        {
            e.Message.ShouldContain("cannot be added as a child of itself");
            didThrow = true;
        }

        didThrow.ShouldBeTrue();
    }
#endif

    [Fact]
    public void AssignParent_ShouldAddToParentsChildren()
    {
        ContainerRuntime parent = new ();
        ContainerRuntime child = new ();
        child.Parent = parent;
        parent.Children.ShouldContain(child);
    }

    [Fact]
    public void AssignParent_ShouldRemoveFromOldParentsChildren()
    {
        ContainerRuntime parent1 = new ();
        ContainerRuntime parent2 = new ();
        ContainerRuntime child = new ();
        parent1.AddChild(child);
        child.Parent = parent2;
        parent1.Children.ShouldNotContain(child);
        parent2.Children.ShouldContain(child);
    }

    [Fact]
    public void AssignParent_ToNull_ShouldRemoveFromOldParentsChildren()
    {
        ContainerRuntime parent1 = new ();
        ContainerRuntime child = new ();
        parent1.AddChild(child);
        child.Parent = null;
        parent1.Children.ShouldNotContain(child);
    }

    [Fact]
    public void ParentChanged_ShouldRaiseWhenParentChanges()
    {
        ContainerRuntime child = new ();

        int parentChangedCount = 0;
        child.ParentChanged += (_, _) => parentChangedCount++;
        child.Name = "Child";

        child.Parent = new ContainerRuntime() { Name = "ParentA" };
        parentChangedCount.ShouldBe(1);
        child.Parent = null;
        parentChangedCount.ShouldBeGreaterThan(1);

        // parent changes can be called multiple times, we want to make sure it was called
        // by checking the starting point
        var startingPoint = parentChangedCount;
        // Setting to the same parent should not raise the event:
        var parent = new ContainerRuntime();
        child.Parent = parent;
        parentChangedCount.ShouldBeGreaterThan(startingPoint);

        startingPoint = parentChangedCount;
        child.Parent = parent;
        parentChangedCount.ShouldBe(startingPoint);

        startingPoint = parentChangedCount;
        child.Parent = null;
        parentChangedCount.ShouldBeGreaterThan(startingPoint);


        var parent2 = new ContainerRuntime();
        startingPoint = parentChangedCount;
        parent.AddChild(child);
        parentChangedCount.ShouldBeGreaterThan(startingPoint);

        startingPoint = parentChangedCount;
        parent.Children.Remove(child);
        parentChangedCount.ShouldBeGreaterThan(startingPoint);

    }

    [Fact]
    public void ChildrenClear_ShouldSetChildParentsToNull()
    {
        ContainerRuntime parent = new ();

        ContainerRuntime child1 = new ();
        parent.AddChild(child1);

        child1.Parent.ShouldBe(parent);

        parent.Children!.Clear();

        child1.Parent.ShouldBeNull();
    }

    [Fact]
    public void ChildrenRemove_ShouldNullParentViaCollectionHandler()
    {
        // When removing via Children.Remove (not via the Parent setter),
        // HandleCollectionChanged should still null out the child's Parent.
        ContainerRuntime parent = new();
        ContainerRuntime child = new();
        child.Parent = parent;

        parent.Children.Remove(child);

        child.Parent.ShouldBeNull();
    }

    [Fact]
    public void SetParentToNewParent_ShouldFireParentChangedExactlyOnce()
    {
        ContainerRuntime parent1 = new();
        ContainerRuntime parent2 = new();
        ContainerRuntime child = new();
        child.Parent = parent1;

        int parentChangedCount = 0;
        child.ParentChanged += (_, _) => parentChangedCount++;

        child.Parent = parent2;

        parentChangedCount.ShouldBe(1);
    }

    [Fact]
    public void SetParentToNewParent_ShouldUpdateChildRelativeToParentSize()
    {
        // Verifies layout runs correctly when re-parenting — the child's
        // RelativeToParent size should reflect the new parent's dimensions.
        ContainerRuntime parent1 = new();
        parent1.Width = 200;
        parent1.Height = 200;
        parent1.WidthUnits = DimensionUnitType.Absolute;
        parent1.HeightUnits = DimensionUnitType.Absolute;

        ContainerRuntime parent2 = new();
        parent2.Width = 400;
        parent2.Height = 400;
        parent2.WidthUnits = DimensionUnitType.Absolute;
        parent2.HeightUnits = DimensionUnitType.Absolute;

        ContainerRuntime child = new();
        child.WidthUnits = DimensionUnitType.RelativeToParent;
        child.HeightUnits = DimensionUnitType.RelativeToParent;
        child.Width = 0;
        child.Height = 0;
        child.Parent = parent1;

        child.AbsoluteWidth.ShouldBe(200);
        child.AbsoluteHeight.ShouldBe(200);

        child.Parent = parent2;

        child.AbsoluteWidth.ShouldBe(400);
        child.AbsoluteHeight.ShouldBe(400);
    }

    [Fact]
    public void SetParentToNull_ShouldFireParentChangedExactlyOnce()
    {
        ContainerRuntime parent = new();
        ContainerRuntime child = new();
        child.Parent = parent;

        int parentChangedCount = 0;
        child.ParentChanged += (_, _) => parentChangedCount++;

        child.Parent = null;

        parentChangedCount.ShouldBe(1);
    }

    [Fact]
    public void SetParentToNull_ShouldUpdateSiblingStackLayout()
    {
        // When a child is removed from a stacking parent via Parent = null,
        // the remaining siblings should reposition.
        ContainerRuntime parent = new();
        parent.Width = 200;
        parent.Height = 200;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.HeightUnits = DimensionUnitType.Absolute;
        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack;

        ContainerRuntime child1 = new();
        child1.Height = 50;
        child1.HeightUnits = DimensionUnitType.Absolute;
        child1.Parent = parent;

        ContainerRuntime child2 = new();
        child2.Height = 50;
        child2.HeightUnits = DimensionUnitType.Absolute;
        child2.Parent = parent;

        // child2 should be stacked below child1
        child2.GetAbsoluteY().ShouldBe(50);

        // Remove child1 — child2 should move to the top
        child1.Parent = null;

        child2.GetAbsoluteY().ShouldBe(0);
    }

    #endregion

    #region RemoveChild

    [Fact]
    public void RemoveChild_ShouldSetParentToNull()
    {
        ContainerRuntime parent = new ();
        ContainerRuntime child = new ();
        parent.AddChild(child);
        parent.RemoveChild(child);
        child.Parent.ShouldBeNull();
    }

    #endregion

    #region RemoveFromRoot

    [Fact]
    public void RemoveFromRoot_ShouldRemoveFromRootCorrectly()
    {
        GraphicalUiElement child = new();
        child.AddToRoot();
        child.RemoveFromRoot();
        child.Parent.ShouldBeNull();
        Gum.GumService.Default.Root.Children.ShouldNotContain(child);
    }

    #endregion

    [Fact]
    public void SetRenderable_NameMatches()
    {
        string name = "name1";
        string name2 = "name2";

        // Initial inner obj set with name
        var gue = new GraphicalUiElement(new InvisibleRenderable() { Name = name });

        // Names should match
        gue.Name.ShouldNotBeNull();
        gue.Name.ShouldMatch(name);
        gue.Name.ShouldMatch(((InvisibleRenderable)gue.RenderableComponent).Name);

        // Name changed, should match
        gue.SetContainedObject(new InvisibleRenderable() { Name = name2 });
        gue.Name.ShouldMatch(name2);
        gue.Name.ShouldMatch(((InvisibleRenderable)gue.RenderableComponent).Name);

        // Inner obj is new obj with no name, name should match to previous name
        gue.SetContainedObject(new InvisibleRenderable());
        gue.Name.ShouldMatch(name2);
        gue.Name.ShouldMatch(((InvisibleRenderable)gue.RenderableComponent).Name);

        // RESTART: No inner obj set
        gue = new GraphicalUiElement();
        gue.Name.ShouldBeNull();

        // Inner obj set, but still null name
        gue.SetContainedObject(new InvisibleRenderable());
        gue.Name.ShouldBeNull();
        ((InvisibleRenderable)gue.RenderableComponent).Name.ShouldBeNull();

        // Change outer obj, inner obj should match
        gue.Name = name;
        gue.Name.ShouldMatch(name);
        gue.Name.ShouldMatch(((InvisibleRenderable)gue.RenderableComponent).Name);

        // Change inner obj with new name, should match inner obj
        gue.SetContainedObject(new InvisibleRenderable() { Name = name2 });
        gue.Name.ShouldMatch(name2);
        gue.Name.ShouldMatch(((InvisibleRenderable)gue.RenderableComponent).Name);
    }

    [Fact]
    public void Visible_ShouldUpdateChildren_IfWidthUnitsRatio()
    {
        ContainerRuntime parent = new();
        parent.Width = 200;
        parent.WidthUnits = DimensionUnitType.Absolute;

        ContainerRuntime leftChild = new();
        parent.AddChild(leftChild);
        leftChild.Width = 100;
        leftChild.WidthUnits = DimensionUnitType.Absolute;

        ContainerRuntime rightChild = new();
        parent.AddChild(rightChild);
        // Doesn't really matter if we anchor but let's do it to make this test more realistic
        rightChild.Anchor(Anchor.Right);
        rightChild.Width = 1;
        rightChild.WidthUnits = DimensionUnitType.Ratio;

        ContainerRuntime sut = new();
        rightChild.AddChild(sut);
        sut.Dock(Dock.Fill);

        leftChild.Visible = false;

        rightChild.AbsoluteWidth.ShouldBe(200);
        sut.AbsoluteWidth.ShouldBe(200);

        leftChild.Visible = true;

        rightChild.AbsoluteWidth.ShouldBe(100);
        sut.AbsoluteWidth.ShouldBe(100);

    }

    [Fact]
    public void Visible_ShouldUpdateChildren_IfLeftToRightStack()
    {
        ContainerRuntime parent = new();
        parent.Width = 200;
        parent.WidthUnits = DimensionUnitType.Absolute;
        parent.ChildrenLayout = Gum.Managers.ChildrenLayout.LeftToRightStack;

        ContainerRuntime leftChild = new();
        parent.AddChild(leftChild);
        leftChild.Width = 100;
        leftChild.WidthUnits = DimensionUnitType.Absolute;

        ContainerRuntime rightChild = new();
        parent.AddChild(rightChild);
        // Doesn't really matter if we anchor but let's do it to make this test more realistic
        rightChild.Width = 100;
        rightChild.WidthUnits = DimensionUnitType.Absolute;

        rightChild.GetAbsoluteLeft().ShouldBe(100);

        leftChild.Visible = false;

        rightChild.GetAbsoluteLeft().ShouldBe(0);

        leftChild.Visible = true;

        rightChild.GetAbsoluteLeft().ShouldBe(100);
    }

    #region GetParentByTypeRecursively Tests
#pragma warning disable CS0618 // Tests exist to cover the obsolete API; remove when the API is removed.

    // Subclass used to distinguish type from ContainerRuntime in parent-search tests
    private class SpecialContainer : ContainerRuntime { }

    [Fact]
    public void GetParentByTypeRecursively_ReturnsDirectParent_WhenDirectParentMatchesType()
    {
        ContainerRuntime parent = new();
        GraphicalUiElement child = new();
        parent.AddChild(child);

        var result = child.GetParentByTypeRecursively(typeof(ContainerRuntime));

        result.ShouldBe(parent);
    }

    [Fact]
    public void GetParentByTypeRecursively_ReturnsDirectParent_NotGrandparent_WhenBothMatch()
    {
        // Verifies the fix for bug where element was returned instead of element.Parent:
        // result must be the direct parent, not a grandparent or the child itself.
        ContainerRuntime grandparent = new();
        ContainerRuntime parent = new();
        GraphicalUiElement child = new();
        grandparent.AddChild(parent);
        parent.AddChild(child);

        var result = child.GetParentByTypeRecursively(typeof(ContainerRuntime));

        result.ShouldBe(parent);
        result.ShouldNotBe(grandparent);
    }

    [Fact]
    public void GetParentByTypeRecursively_SkipsNonMatchingParent_AndFindsGrandparent()
    {
        // grandparent is SpecialContainer; parent is ContainerRuntime (not SpecialContainer)
        // searching for SpecialContainer must skip the direct parent and find the grandparent.
        SpecialContainer grandparent = new();
        ContainerRuntime middleParent = new();
        GraphicalUiElement child = new();
        grandparent.AddChild(middleParent);
        middleParent.AddChild(child);

        var result = child.GetParentByTypeRecursively(typeof(SpecialContainer));

        result.ShouldBe(grandparent);
    }

    [Fact]
    public void GetParentByTypeRecursively_ReturnsNull_WhenNoAncestorMatchesType()
    {
        ContainerRuntime parent = new();
        GraphicalUiElement child = new();
        parent.AddChild(child);

        // SpecialContainer is not in the hierarchy
        var result = child.GetParentByTypeRecursively(typeof(SpecialContainer));

        result.ShouldBeNull();
    }

    [Fact]
    public void GetParentByTypeRecursively_ReturnsNull_WhenElementHasNoParent()
    {
        GraphicalUiElement element = new();

        var result = element.GetParentByTypeRecursively(typeof(ContainerRuntime));

        result.ShouldBeNull();
    }

    [Fact]
    public void GetParentByTypeRecursively_DoesNotStackOverflow_WithDeepHierarchy()
    {
        // Guards against the regression where the recursive call passed 'element' instead
        // of 'element.Parent', which caused infinite recursion and a StackOverflowException.
        SpecialContainer root = new();
        ContainerRuntime current = root;
        for (int i = 0; i < 100; i++)
        {
            ContainerRuntime next = new();
            current.AddChild(next);
            current = next;
        }

        // The leaf should find the root (SpecialContainer) by traversing 100 levels up.
        var result = current.GetParentByTypeRecursively(typeof(SpecialContainer));

        result.ShouldBe(root);
    }

#pragma warning restore CS0618
    #endregion

    #region IRenderableIpso.Children frozen empty collection

    [Fact]
    public void IpsoChildren_ShouldThrowOnAdd_WhenNoContainedRenderable()
    {
        GraphicalUiElement sut = new();
        IRenderableIpso ipso = sut;

        Should.Throw<NotSupportedException>(() => ipso.Children.Add(sut));
    }

    [Fact]
    public void IpsoChildren_ShouldNotThrowOnAdd_WhenContainedRenderableExists()
    {
        GraphicalUiElement sut = new(new InvisibleRenderable());
        IRenderableIpso ipso = sut;

        GraphicalUiElement child = new(new InvisibleRenderable());

        // Should not throw - the contained renderable has a real mutable collection
        ipso.Children.Add(child);
        ipso.Children.Count.ShouldBe(1);
    }

    [Fact]
    public void IpsoChildren_FrozenCollection_ShouldNotLeakAcrossInstances()
    {
        GraphicalUiElement first = new();
        GraphicalUiElement second = new();
        IRenderableIpso firstIpso = first;
        IRenderableIpso secondIpso = second;

        // Attempt to add to the first instance's frozen children (will throw)
        Should.Throw<NotSupportedException>(() => firstIpso.Children.Add(first));

        // The second instance's children should still be empty
        secondIpso.Children.Count.ShouldBe(0);
    }

    #endregion

    #region MoveToLayer

    [Fact]
    public void MoveToLayer_ScreenLikeElement_ShouldMoveContainedChildrenToTargetLayer()
    {
        // Reproduces the regression where a screen GUE (no contained ipso)
        // hits the wrong branch in MoveToLayer and silently fails to move
        // its children's ipsos onto the requested layer.
        GraphicalUiElement screen = new();
        screen.ElementSave = new ScreenSave();

        ContainerRuntime childA = new();
        ContainerRuntime childB = new();
        childA.ElementGueContainingThis = screen;
        childB.ElementGueContainingThis = screen;

        Layer targetLayer = new();

        screen.MoveToLayer(targetLayer);

        targetLayer.Renderables.ShouldContain(childA.RenderableComponent);
        targetLayer.Renderables.ShouldContain(childB.RenderableComponent);
    }

    [Fact]
    public void MoveToLayer_LeafElement_ShouldMoveContainedIpsoToTargetLayer()
    {
        ContainerRuntime leaf = new();

        Layer targetLayer = new();

        leaf.MoveToLayer(targetLayer);

        targetLayer.Renderables.ShouldContain(leaf.RenderableComponent);
        leaf.Layer.ShouldBe(targetLayer);
    }

    [Fact]
    public void MoveToLayer_ElementAlreadyOnALayer_ShouldRemoveFromPreviousLayer()
    {
        // Regression: MoveToLayer moved the contained ipso but never updated the tracked Layer
        // property, so a second MoveToLayer call couldn't find the previous layer to remove from -
        // the element stayed registered on both layers' Renderables at once.
        ContainerRuntime leaf = new();
        Layer oldLayer = new();
        Layer newLayer = new();

        leaf.MoveToLayer(oldLayer);
        leaf.MoveToLayer(newLayer);

        oldLayer.Renderables.ShouldNotContain(leaf.RenderableComponent);
        newLayer.Renderables.ShouldContain(leaf.RenderableComponent);
        leaf.Layer.ShouldBe(newLayer);
    }

    [Fact]
    public void MoveToLayer_NullLayerWithNoManagers_ShouldThrow()
    {
        // A leaf GUE that has never been added to managers and is asked to
        // move to a null layer has nowhere to go and should throw.
        ContainerRuntime leaf = new();

        Should.Throw<InvalidOperationException>(() => leaf.MoveToLayer(null));
    }

    [Fact]
    public void MoveToLayer_ParentedElement_ShouldThrow()
    {
        // MoveToLayer only knows how to re-home a top-level layer member. A GUE that
        // was instead added as a nested child (root.Children.Add(child)) is still
        // drawn via its parent's render-tree walk, so adding it to a layer as well
        // would double-render it. This must fail loud instead of silently doing that.
        ContainerRuntime root = new();
        ContainerRuntime child = new();
        root.Children.Add(child);

        Layer targetLayer = new();

        Should.Throw<InvalidOperationException>(() => child.MoveToLayer(targetLayer));
    }

    [Fact]
    public void MoveToLayer_ParentedElement_UnnamedParent_ShouldMentionUnnamedInMessage()
    {
        ContainerRuntime root = new();
        ContainerRuntime child = new();
        root.Children.Add(child);

        Layer targetLayer = new();

        var exception = Should.Throw<InvalidOperationException>(() => child.MoveToLayer(targetLayer));

        exception.Message.ShouldContain("unnamed");
    }

    [Fact]
    public void MoveToLayer_ParentedElement_NamedParent_ShouldIncludeParentNameInMessage()
    {
        ContainerRuntime root = new() { Name = "RootContainer" };
        ContainerRuntime child = new();
        root.Children.Add(child);

        Layer targetLayer = new();

        var exception = Should.Throw<InvalidOperationException>(() => child.MoveToLayer(targetLayer));

        exception.Message.ShouldContain("RootContainer");
    }

    #endregion

    #region Try Get Property

    [Fact]
    public void TryGetProperty_ShouldReadBoolProperty()
    {
        ContainerRuntime sut = new();
        sut.Visible = false;

        bool found = sut.TryGetProperty("Visible", out object? value);

        found.ShouldBeTrue();
        value.ShouldBe(false);
    }

    [Fact]
    public void TryGetProperty_ShouldReadEnumProperty()
    {
        ContainerRuntime sut = new();
        sut.WidthUnits = DimensionUnitType.RelativeToChildren;

        bool found = sut.TryGetProperty("WidthUnits", out object? value);

        found.ShouldBeTrue();
        value.ShouldBe(DimensionUnitType.RelativeToChildren);
    }

    [Fact]
    public void TryGetProperty_ShouldReadFloatProperty()
    {
        ContainerRuntime sut = new();
        sut.X = 12.5f;

        bool found = sut.TryGetProperty("X", out object? value);

        found.ShouldBeTrue();
        value.ShouldBe(12.5f);
    }

    [Fact]
    public void TryGetProperty_ShouldReadNullableProperty()
    {
        ContainerRuntime sut = new();

        bool foundDefault = sut.TryGetProperty("MaxWidth", out object? defaultValue);
        foundDefault.ShouldBeTrue();
        defaultValue.ShouldBeNull();

        sut.MaxWidth = 250f;
        bool found = sut.TryGetProperty("MaxWidth", out object? value);
        found.ShouldBeTrue();
        value.ShouldBe(250f);
    }

    [Fact]
    public void TryGetProperty_ShouldReadSourceFileFromTextureNameForNineSlice()
    {
        NineSliceRuntime sut = new();
        sut.Texture = MakeNamedTexture("Images/Frame.png");

        bool found = sut.TryGetProperty("SourceFile", out object? value);

        found.ShouldBeTrue();
        value.ShouldBe("Images/Frame.png");
    }

    [Fact]
    public void TryGetProperty_ShouldReadSourceFileFromTextureNameForSprite()
    {
        SpriteRuntime sut = new();
        sut.Texture = MakeNamedTexture("Images/Icon.png");

        bool found = sut.TryGetProperty("SourceFile", out object? value);

        found.ShouldBeTrue();
        value.ShouldBe("Images/Icon.png");
    }

    [Fact]
    public void TryGetProperty_ShouldReturnFalseForSourceFileWhenNoTexture()
    {
        SpriteRuntime sut = new();

        bool found = sut.TryGetProperty("SourceFile", out object? value);

        found.ShouldBeFalse();
        value.ShouldBeNull();
    }

    // Fabricates a Texture2D reference (its ctor needs a GraphicsDevice we don't have headlessly) and
    // stamps a name on it, mirroring what the content loader does when it loads a texture from a file.
    private static Microsoft.Xna.Framework.Graphics.Texture2D MakeNamedTexture(string name)
    {
        var texture = (Microsoft.Xna.Framework.Graphics.Texture2D)System.Runtime.CompilerServices
            .RuntimeHelpers.GetUninitializedObject(typeof(Microsoft.Xna.Framework.Graphics.Texture2D));
        texture.Name = name;
        return texture;
    }

    [Fact]
    public void TryGetProperty_ShouldReturnFalseForUnknownProperty()
    {
        ContainerRuntime sut = new();

        bool found = sut.TryGetProperty("ThisIsNotARealProperty", out object? value);

        found.ShouldBeFalse();
        value.ShouldBeNull();
    }

    [Fact]
    public void TryGetProperty_ShouldConvertXUnitsToPositionUnitType()
    {
        // The runtime stores units as the axis-agnostic GeneralUnitType, but the Gum tool stores
        // XUnits as the X-axis PositionUnitType. The base-set switch converts using the axis.
        ContainerRuntime sut = new();
        sut.XUnits = Gum.Converters.GeneralUnitType.PixelsFromSmall;

        bool found = sut.TryGetProperty("XUnits", out object? value);

        found.ShouldBeTrue();
        value.ShouldBe(Gum.Managers.PositionUnitType.PixelsFromLeft);
    }

    [Fact]
    public void TryGetProperty_ShouldConvertYUnitsToPositionUnitType()
    {
        ContainerRuntime sut = new();
        sut.YUnits = Gum.Converters.GeneralUnitType.PixelsFromSmall;

        bool found = sut.TryGetProperty("YUnits", out object? value);

        found.ShouldBeTrue();
        value.ShouldBe(Gum.Managers.PositionUnitType.PixelsFromTop);
    }

    [Fact]
    public void TryGetProperty_ShouldReadColorComponentViaReflection()
    {
        // "Red" is not in the base-set switch; it falls through to reflection on the concrete runtime.
        TextRuntime text = new();
        text.Red = 123;

        bool found = text.TryGetProperty("Red", out object? value);

        found.ShouldBeTrue();
        value.ShouldBe(123);
    }

    [Fact]
    public void TryGetProperty_ShouldReadFontViaReflection()
    {
        TextRuntime text = new();
        text.Font = "SomeFont";

        bool found = text.TryGetProperty("Font", out object? value);

        found.ShouldBeTrue();
        value.ShouldBe("SomeFont");
    }

    [Fact]
    public void TryGetProperty_ShouldReadTextStringViaReflection()
    {
        TextRuntime text = new();
        text.Text = "Hello";

        bool found = text.TryGetProperty("Text", out object? value);

        found.ShouldBeTrue();
        value.ShouldBe("Hello");
    }

    [Fact]
    public void TryGetProperty_ShouldReturnFalseForParent()
    {
        // Parent/child structure is captured structurally by the snapshot serializer, not read as a
        // scalar -- reflecting GraphicalUiElement.Parent would return the parent object, not a name.
        ContainerRuntime parent = new() { Name = "Parent" };
        ContainerRuntime child = new() { Name = "Child" };
        parent.AddChild(child);

        bool found = child.TryGetProperty("Parent", out object? value);

        found.ShouldBeFalse();
        value.ShouldBeNull();
    }

    #endregion

    [Fact]
    public void Z_SetOnElementWithoutRenderable_DoesNotThrow()
    {
        // A GraphicalUiElement created with no contained renderable (like a Screen) reports Z as 0.
        GraphicalUiElement element = new GraphicalUiElement();

        Should.NotThrow(() => element.Z = 3);
        element.Z.ShouldBe(0);
    }

    [Fact]
    public void UpdateLayout_ElementWithoutRenderableSizedToTextChild_DoesNotThrow()
    {
        // Like a Screen: no contained renderable, children attached through ElementGueContainingThis.
        GraphicalUiElement element = new GraphicalUiElement();
        element.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        TextRuntime text = new TextRuntime();
        text.ElementGueContainingThis = element;

        Should.NotThrow(() => element.UpdateLayout());
    }

    [Fact]
    public void SetInitialState_ElementCreatedInCode_DoesNotThrow()
    {
        GraphicalUiElement element = new GraphicalUiElement();

        Should.NotThrow(() => element.SetInitialState());
    }

    [Fact]
    public void ApplyState_ParentVariableOnElementCreatedInCode_DoesNotThrow()
    {
        ContainerRuntime element = new ContainerRuntime();
        StateSave state = new StateSave();
        state.Variables.Add(new VariableSave { Name = "Parent", Type = "string", Value = "Missing", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Child.Parent", Type = "string", Value = "Missing", SetsValue = true });

        Should.NotThrow(() => element.ApplyState(state));
    }

    // States, categories and exposed variables are created on first use (#8615), so an element that never
    // uses them allocates nothing for them. These pin that they read the same either way.
    [Fact]
    public void States_ShouldStartEmptyAndKeepAddedStates()
    {
        GraphicalUiElement sut = new();

        sut.States.ShouldBeEmpty();
        sut.Categories.ShouldBeEmpty();

        sut.AddStates(new List<StateSave> { new StateSave { Name = "A" } });
        sut.AddCategory(new StateSaveCategory { Name = "C" });

        sut.States.Keys.ShouldBe(new[] { "A" });
        sut.Categories.Keys.ShouldBe(new[] { "C" });
    }

    [Fact]
    public void ApplyState_ByName_ShouldDoNothing_WhenNoStatesOrCategoriesWereAdded()
    {
        GraphicalUiElement sut = new();

        Should.NotThrow(() =>
        {
            sut.ApplyState("Missing");
            sut.ApplyState("Category", "Missing");
            sut.SetProperty("CategoryState", "Missing");
        });
    }

    [Fact]
    public void IsExposedVariable_ShouldBeFalseUntilAdded()
    {
        GraphicalUiElement sut = new();

        sut.IsExposedVariable("Exposed").ShouldBeFalse();

        sut.AddExposedVariable("Exposed", "Child.X");

        sut.IsExposedVariable("Exposed").ShouldBeTrue();
    }

    [Fact]
    public void Clone_ShouldCopyStatesCategoriesAndExposedVariablesIndependently()
    {
        GraphicalUiElement source = new(new InvisibleRenderable());
        source.AddStates(new List<StateSave> { new StateSave { Name = "A" } });
        source.AddCategory(new StateSaveCategory { Name = "C" });
        source.AddExposedVariable("Exposed", "Child.X");

        GraphicalUiElement clone = source.Clone();
        clone.AddStates(new List<StateSave> { new StateSave { Name = "B" } });

        clone.States.Keys.ShouldBe(new[] { "A", "B" }, ignoreOrder: true);
        clone.Categories.Keys.ShouldBe(new[] { "C" });
        clone.IsExposedVariable("Exposed").ShouldBeTrue();
        source.States.Keys.ShouldBe(new[] { "A" });
    }

    [Fact]
    public void Clone_OfElementWithNoStates_ShouldNotShareStatesWithSource()
    {
        GraphicalUiElement source = new(new InvisibleRenderable());

        GraphicalUiElement clone = source.Clone();
        clone.AddStates(new List<StateSave> { new StateSave { Name = "B" } });
        clone.AddCategory(new StateSaveCategory { Name = "C" });

        source.States.ShouldBeEmpty();
        source.Categories.ShouldBeEmpty();
    }
}
