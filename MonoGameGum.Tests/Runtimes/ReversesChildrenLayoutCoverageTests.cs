using System;
using System.IO;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Input;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Gum.Converters;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Coverage of ReversesChildren: each child configuration a reversed stack lays out as the
/// mirror of the same configuration unreversed, on the stacking axis only.
/// </summary>
public class ReversesChildrenLayoutCoverageTests : BaseTestClass
{
    static ContainerRuntime Box(float width, float height)
    {
        ContainerRuntime box = new();
        box.WidthUnits = DimensionUnitType.Absolute;
        box.HeightUnits = DimensionUnitType.Absolute;
        box.Width = width;
        box.Height = height;
        return box;
    }

    // Builds a 200x200 stack with three children; configure changes the middle one.
    static (ContainerRuntime parent, ContainerRuntime[] children) Build(ChildrenLayout stack, bool reverses, Action<ContainerRuntime, ContainerRuntime[]> configure)
    {
        ContainerRuntime parent = Box(200, 200);
        parent.ChildrenLayout = stack;
        parent.StackSpacing = 5;
        parent.ReversesChildren = reverses;
        ContainerRuntime[] children = { Box(20, 20), Box(30, 30), Box(40, 40) };
        foreach (var child in children)
        {
            parent.AddChild(child);
        }
        configure(parent, children);
        parent.UpdateLayout();
        return (parent, children);
    }

    static void AssertMirrored(ChildrenLayout stack, Action<ContainerRuntime, ContainerRuntime[]> configure)
    {
        var (_, normal) = Build(stack, false, configure);
        var (_, reversed) = Build(stack, true, configure);
        for (int i = 0; i < normal.Length; i++)
        {
            var n = normal[i];
            var r = reversed[i];
            r.AbsoluteWidth.ShouldBe(n.AbsoluteWidth, $"child {i} width");
            r.AbsoluteHeight.ShouldBe(n.AbsoluteHeight, $"child {i} height");
            if (stack == ChildrenLayout.TopToBottomStack)
            {
                r.AbsoluteLeft.ShouldBe(n.AbsoluteLeft, 0.01f, $"child {i} cross X");
                r.AbsoluteTop.ShouldBe(200 - n.AbsoluteTop - n.AbsoluteHeight, 0.01f, $"child {i} mirrored Y (normal top {n.AbsoluteTop})");
            }
            else
            {
                r.AbsoluteTop.ShouldBe(n.AbsoluteTop, 0.01f, $"child {i} cross Y");
                r.AbsoluteLeft.ShouldBe(200 - n.AbsoluteLeft - n.AbsoluteWidth, 0.01f, $"child {i} mirrored X (normal left {n.AbsoluteLeft})");
            }
        }
    }

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack)]
    [InlineData(ChildrenLayout.LeftToRightStack)]
    public void DockFill_ShouldMirror(ChildrenLayout stack) =>
        AssertMirrored(stack, (_, c) => c[1].Dock(Dock.Fill));

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack)]
    [InlineData(ChildrenLayout.LeftToRightStack)]
    public void DockBottom_ShouldMirror(ChildrenLayout stack) =>
        AssertMirrored(stack, (_, c) => c[1].Dock(Dock.Bottom));

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack)]
    [InlineData(ChildrenLayout.LeftToRightStack)]
    public void AnchorCenter_ShouldMirror(ChildrenLayout stack) =>
        AssertMirrored(stack, (_, c) => c[1].Anchor(Anchor.Center));

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack)]
    [InlineData(ChildrenLayout.LeftToRightStack)]
    public void PercentageOfParentUnits_ShouldMirror(ChildrenLayout stack) =>
        AssertMirrored(stack, (_, c) =>
        {
            c[1].XUnits = GeneralUnitType.Percentage;
            c[1].YUnits = GeneralUnitType.Percentage;
            c[1].X = 10;
            c[1].Y = 10;
        });

    [Theory]
    [InlineData(ChildrenLayout.TopToBottomStack)]
    [InlineData(ChildrenLayout.LeftToRightStack)]
    public void CenteredOrigin_ShouldMirror(ChildrenLayout stack) =>
        AssertMirrored(stack, (_, c) =>
        {
            c[1].XOrigin = HorizontalAlignment.Center;
            c[1].YOrigin = VerticalAlignment.Center;
            c[1].XUnits = GeneralUnitType.PixelsFromMiddle;
            c[1].YUnits = GeneralUnitType.PixelsFromMiddle;
        });

    [Fact]
    public void RatioWidth_ShouldMirror_InLeftToRightStack() =>
        AssertMirrored(ChildrenLayout.LeftToRightStack, (_, c) =>
        {
            c[0].WidthUnits = DimensionUnitType.Ratio;
            c[0].Width = 1;
            c[2].WidthUnits = DimensionUnitType.Ratio;
            c[2].Width = 2;
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NestedReversedStack_ShouldMirrorInsideMirroredParent(bool innerSizesToChildren)
    {
        ContainerRuntime outer = Box(200, 200);
        outer.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        outer.ReversesChildren = true;
        ContainerRuntime a = Box(50, 20);
        ContainerRuntime inner = Box(50, 100);
        inner.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        inner.ReversesChildren = true;
        if (innerSizesToChildren)
        {
            inner.HeightUnits = DimensionUnitType.RelativeToChildren;
            inner.Height = 0;
        }
        ContainerRuntime c1 = Box(50, 10);
        ContainerRuntime c2 = Box(50, 20);
        inner.AddChild(c1);
        inner.AddChild(c2);
        outer.AddChild(a);
        outer.AddChild(inner);
        outer.UpdateLayout();

        float innerHeight = innerSizesToChildren ? 30 : 100;
        a.AbsoluteTop.ShouldBe(180);
        inner.AbsoluteHeight.ShouldBe(innerHeight);
        inner.AbsoluteTop.ShouldBe(180 - innerHeight);
        c1.AbsoluteTop.ShouldBe(180 - 10);
        c2.AbsoluteTop.ShouldBe(180 - 30);
    }

    [Fact]
    public void HitTest_ShouldHitReversedChild()
    {
        ContainerRuntime parent = Box(200, 200);
        parent.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        parent.ReversesChildren = true;
        ContainerRuntime first = Box(50, 20);
        ContainerRuntime second = Box(50, 20);
        parent.AddChild(first);
        parent.AddChild(second);
        parent.UpdateLayout();

        Mock<ICursor> cursor = new();
        cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(10);
        cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(190);
        cursor.Setup(c => c.X).Returns(10);
        cursor.Setup(c => c.Y).Returns(190);

        first.HasCursorOver(cursor.Object).ShouldBeTrue();
        second.HasCursorOver(cursor.Object).ShouldBeFalse();
    }

    [Fact]
    public void StackPanel_ShouldStackFromBottom_WhenVisualReversed()
    {
        StackPanel panel = new();
        panel.Visual.HeightUnits = DimensionUnitType.Absolute;
        panel.Visual.Height = 200;
        panel.Visual.ReversesChildren = true;
        Button first = new();
        Button second = new();
        panel.AddChild(first);
        panel.AddChild(second);

        first.Visual.AbsoluteBottom.ShouldBe(panel.Visual.AbsoluteBottom);
        second.Visual.AbsoluteBottom.ShouldBe(first.Visual.AbsoluteTop - panel.Spacing, 0.01f);
    }

    static Mock<ICursor> PushAt(float x, float y)
    {
        Mock<ICursor> cursor = new();
        cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
        cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
        cursor.Setup(c => c.X).Returns((int)x);
        cursor.Setup(c => c.Y).Returns((int)y);
        cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
        cursor.Setup(c => c.PrimaryPush).Returns(true);
        cursor.SetupProperty(c => c.VisualOver);
        cursor.SetupProperty(c => c.WindowPushed);
        FrameworkElement.MainCursor = cursor.Object;
        return cursor;
    }

    [Fact]
    public void ListBox_ShouldSelectItemUnderCursor_WhenInnerPanelReversedAndScrolled()
    {
        ListBox listBox = new();
        listBox.AddToRoot();
        listBox.InnerPanel.ReversesChildren = true;
        for (int i = 0; i < 30; i++)
        {
            listBox.Items!.Add("Item " + i);
        }
        listBox.Visual.UpdateLayout();
        var clip = listBox.InnerPanel.Parent!;

        // Scrolled to the top, the top of the viewport shows the last item.
        listBox.VerticalScrollBarValue = 0;
        float x = clip.AbsoluteLeft + clip.AbsoluteWidth / 2;
        var cursor = PushAt(x, clip.AbsoluteTop + 3);
        GueInteractiveExtensionMethods.DoUiActivityRecursively(listBox.Visual, cursor.Object, null!, 0);
        listBox.SelectedIndex.ShouldBe(29);

        // Scrolled to the bottom, the bottom of the viewport shows item 0.
        listBox.ScrollToBottom();
        cursor = PushAt(x, clip.AbsoluteBottom - 3);
        GueInteractiveExtensionMethods.DoUiActivityRecursively(listBox.Visual, cursor.Object, null!, 0);
        listBox.SelectedIndex.ShouldBe(0);
        listBox.ListBoxItems[0].Visual.AbsoluteBottom.ShouldBe(clip.AbsoluteBottom, 0.5f);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void SaveAndReload_ShouldRoundTripReversesChildren_AndApplyAtRuntime(bool compact, bool json)
    {
        GumProjectSave project = new();
        StandardRuntimeRegistrations.Register();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            ComponentSave component = new() { Name = "Chat", BaseType = "Container" };
            StateSave state = new() { Name = "Default", ParentContainer = component };
            component.States.Add(state);
            state.Variables.Add(new VariableSave { Name = "ChildrenLayout", Type = "ChildrenLayout", Value = ChildrenLayout.TopToBottomStack, SetsValue = true });
            state.Variables.Add(new VariableSave { Name = "ReversesChildren", Type = "bool", Value = true, SetsValue = true });

            string dir = Path.Combine(Path.GetTempPath(), "ReversesChildren_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "Chat." + component.GetFileExtension(json));
            component.Save(path, compact);
            File.ReadAllText(path).ShouldContain("ReversesChildren");

            ComponentSave loaded = ElementReference.DeserializeElement<ComponentSave>(path, (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences);
            foreach (var s in loaded.States) { s.ParentContainer = loaded; }
            var variable = loaded.DefaultState.GetVariableSave("ReversesChildren");
            variable.ShouldNotBeNull();
            variable!.Value.ShouldBe(true);

            project.Components.Add(loaded);
            var runtime = loaded.ToGraphicalUiElement();
            runtime.ReversesChildren.ShouldBeTrue();
            Directory.Delete(dir, true);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }
}
