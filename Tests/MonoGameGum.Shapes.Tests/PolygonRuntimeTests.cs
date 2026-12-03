using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Renderables;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using RenderingLibrary.Math.Geometry;
using Shouldly;
using System.Collections.Generic;
using NumericsVector2 = System.Numerics.Vector2;

namespace MonoGameGum.Shapes.Tests;

// Issue #8598: under MonoGameGumShapes a PolygonRuntime gets an Apos fill slot, drawn under its
// LinePolygon outline. The no-package path (outline only) is in MonoGameGum.Tests.
public class PolygonRuntimeTests : RegistrationIsolatedTest
{
    public PolygonRuntimeTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
    }

    [Fact]
    public void Constructor_BindsFillAsContainedObject_OutlineAsChild()
    {
        PolygonRuntime sut = new();

        FilledPolygon fill = sut.RenderableComponent.ShouldBeOfType<FilledPolygon>();
        fill.Children.Count.ShouldBe(1);
        fill.Children[0].ShouldBeOfType<LinePolygon>();
    }

    [Fact]
    public void FillColor_ReachesFillSlot_OnlyWhileFilled()
    {
        PolygonRuntime sut = new();
        FilledPolygon fill = (FilledPolygon)sut.RenderableComponent!;

        sut.FillColor = Color.Red;
        fill.Color.A.ShouldBe((byte)0);

        sut.IsFilled = true;
        fill.Color.ShouldBe(Color.Red);

        sut.IsFilled = false;
        fill.Color.A.ShouldBe((byte)0);
    }

    [Fact]
    public void FillVariables_ReachFillSlot_ThroughSetProperty()
    {
        // #8605: a loaded .gumx sets the fill as IsFilled plus one variable per channel.
        PolygonRuntime sut = new();
        FilledPolygon fill = (FilledPolygon)sut.RenderableComponent!;

        sut.SetProperty("FillRed", 10);
        sut.SetProperty("FillGreen", 20);
        sut.SetProperty("FillBlue", 30);
        sut.SetProperty("FillAlpha", 40);
        sut.SetProperty("IsFilled", true);

        fill.Color.ShouldBe(new Color(10, 20, 30, 40));
        sut.FillRed.ShouldBe(10);
        sut.FillGreen.ShouldBe(20);
        sut.FillBlue.ShouldBe(30);
        sut.FillAlpha.ShouldBe(40);
    }

    [Fact]
    public void Points_ReachFillAndOutline_ThroughSettersAndSetProperty()
    {
        PolygonRuntime sut = new();
        FilledPolygon fill = (FilledPolygon)sut.RenderableComponent!;
        LinePolygon outline = (LinePolygon)fill.Children[0];

        sut.SetPoints(new[] { new NumericsVector2(0, 0), new NumericsVector2(10, 0), new NumericsVector2(0, 10) });
        sut.SetPointAt(new NumericsVector2(20, 0), 1);
        sut.InsertPointAt(new NumericsVector2(5, 5), 1);
        sut.RemovePointAtIndex(0);

        fill.Points.ShouldBe(new[] { new NumericsVector2(5, 5), new NumericsVector2(20, 0), new NumericsVector2(0, 10) });
        outline.PointCount.ShouldBe(3);

        // A loaded .gumx assigns Points by name.
        sut.SetProperty("Points", new List<NumericsVector2> { new(1, 1), new(2, 2), new(3, 1) });

        fill.Points.ShouldBe(new[] { new NumericsVector2(1, 1), new NumericsVector2(2, 2), new NumericsVector2(3, 1) });
        outline.PointAt(2).ShouldBe(new NumericsVector2(3, 1));
        sut.GetPointAt(1).ShouldBe(new NumericsVector2(2, 2));
    }

    [Fact]
    public void Color_StillRoutesToOutline_WhenFillIsContained()
    {
        PolygonRuntime sut = new();
        LinePolygon outline = (LinePolygon)((FilledPolygon)sut.RenderableComponent!).Children[0];

        sut.SetProperty("Red", 10);
        outline.Color.R.ShouldBe((byte)10);

        sut.Color = new Color(1, 2, 3, 4);

        outline.Color.ShouldBe(System.Drawing.Color.FromArgb(4, 1, 2, 3));
        sut.OutlinePolygon.ShouldBeSameAs(outline);
    }

    [Fact]
    public void Clone_GetsItsOwnFillAndOutline()
    {
        PolygonRuntime source = new();
        source.IsFilled = true;
        source.FillColor = Color.Blue;
        source.SetPoints(new[] { new NumericsVector2(0, 0), new NumericsVector2(8, 0), new NumericsVector2(0, 8) });

        PolygonRuntime clone = (PolygonRuntime)source.Clone();
        clone.SetPointAt(new NumericsVector2(99, 99), 0);

        FilledPolygon cloneFill = clone.RenderableComponent.ShouldBeOfType<FilledPolygon>();
        cloneFill.ShouldNotBeSameAs(source.RenderableComponent);
        cloneFill.Color.ShouldBe(Color.Blue);
        cloneFill.Children.Count.ShouldBe(1);
        LinePolygon cloneOutline = cloneFill.Children[0].ShouldBeOfType<LinePolygon>();
        cloneOutline.ShouldNotBeSameAs(source.OutlinePolygon);
        cloneOutline.PointAt(0).ShouldBe(new NumericsVector2(99, 99));
        source.GetPointAt(0).ShouldBe(new NumericsVector2(0, 0));
        ((FilledPolygon)source.RenderableComponent!).Points[0].ShouldBe(new NumericsVector2(0, 0));
    }
}
