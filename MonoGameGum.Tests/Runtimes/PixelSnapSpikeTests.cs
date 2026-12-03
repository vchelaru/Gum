using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// SPIKE #8763: probes for the layout-level whole-pixel snap. Not for merge.
public class PixelSnapSpikeTests : BaseTestClass
{
    private static ProgressBar CreateProgressBar(bool? snap, out ContainerRuntime indicator)
    {
        ContainerRuntime visual = new() { Width = 128, SnapLayoutToWholePixels = snap };
        ContainerRuntime track = new() { Name = "TrackInstance", Width = 0, WidthUnits = DimensionUnitType.RelativeToParent };
        visual.AddChild(track);
        indicator = new ContainerRuntime { Name = "IndicatorInstance" };
        track.AddChild(indicator);
        return new ProgressBar(visual);
    }

    [Fact]
    public void ProgressBar_Off_IsFractional()
    {
        var bar = CreateProgressBar(null, out var indicator);
        bar.Value = 10;
        indicator.AbsoluteWidth.ShouldBe(12.8f, 0.001f);
    }

    [Fact]
    public void ProgressBar_On_IsWhole()
    {
        var bar = CreateProgressBar(true, out var indicator);
        bar.Value = 10;
        indicator.AbsoluteWidth.ShouldBe(13f);
        bar.Value = 33;
        indicator.AbsoluteWidth.ShouldBe(42f);
    }

    [Fact]
    public void Centered_On_IsWhole()
    {
        ContainerRuntime parent = new() { Width = 101, Height = 101, SnapLayoutToWholePixels = true };
        ContainerRuntime child = new() { Width = 10, Height = 10 };
        parent.AddChild(child);
        child.Anchor(Anchor.Center);
        child.AbsoluteLeft.ShouldBe((float)System.Math.Round(child.AbsoluteLeft));
    }

    [Fact]
    public void Ratio_On_SumsToParent()
    {
        ContainerRuntime parent = new() { Width = 100, Height = 10, SnapLayoutToWholePixels = true,
            ChildrenLayout = ChildrenLayout.LeftToRightStack };
        ContainerRuntime[] kids = new ContainerRuntime[3];
        for (int i = 0; i < 3; i++)
        {
            kids[i] = new ContainerRuntime { Width = 1, WidthUnits = DimensionUnitType.Ratio };
            parent.AddChild(kids[i]);
        }
        parent.UpdateLayout();
        float sum = kids[0].AbsoluteWidth + kids[1].AbsoluteWidth + kids[2].AbsoluteWidth;
        sum.ShouldBe(100f);
    }

    [Fact]
    public void Percentage_On_SiblingsSumToParent()
    {
        ContainerRuntime parent = new() { Width = 101, Height = 10, SnapLayoutToWholePixels = true,
            ChildrenLayout = ChildrenLayout.LeftToRightStack };
        for (int i = 0; i < 3; i++)
        {
            parent.AddChild(new ContainerRuntime { Width = 100 / 3f, WidthUnits = DimensionUnitType.PercentageOfParent });
        }
        parent.UpdateLayout();
        var last = (GraphicalUiElement)parent.Children[2];
        (last.AbsoluteLeft + last.AbsoluteWidth).ShouldBe(101f);
    }

    [Fact]
    public void FastPathXSetter_On_IsWhole()
    {
        ContainerRuntime parent = new() { Width = 100, Height = 100, SnapLayoutToWholePixels = true };
        ContainerRuntime child = new() { Width = 10, Height = 10 };
        parent.AddChild(child);
        parent.UpdateLayout();
        child.X = 10.4f;
        child.AbsoluteLeft.ShouldBe(10f);
    }

    [Fact]
    public void RotatedParent_On_ChildOffsetIsWhole()
    {
        ContainerRuntime parent = new() { Width = 100, Height = 100, Rotation = 30, SnapLayoutToWholePixels = true };
        ContainerRuntime child = new() { X = 10, Y = 0, Width = 10, Height = 10 };
        parent.AddChild(child);
        parent.UpdateLayout();
        // Rotated offset 10*cos30 = 8.66 rounds to 9, so the child's distance from the parent origin changes.
        float dx = child.AbsoluteLeft - parent.AbsoluteLeft;
        float dy = child.AbsoluteTop - parent.AbsoluteTop;
        System.MathF.Sqrt(dx * dx + dy * dy).ShouldBe(10f, 0.01f);
    }

    [Fact]
    public void TextRelativeToChildren_On_DoesNotWrap()
    {
        ContainerRuntime parent = new() { Width = 300, Height = 100, SnapLayoutToWholePixels = true };
        TextRuntime text = new() { Text = "Hello world ijl", Width = 0, WidthUnits = DimensionUnitType.RelativeToChildren };
        parent.AddChild(text);
        parent.UpdateLayout();
        text.AbsoluteWidth.ShouldBe((float)System.Math.Round(text.AbsoluteWidth));
        text.WrappedText.Count.ShouldBe(1);
    }
}
