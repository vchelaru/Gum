using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Renderables;
using Microsoft.Xna.Framework;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>#9977: ArcRuntime without the optional Gum.Shapes package.</summary>
public class ArcRuntimeTests : BaseTestClass
{
    [Fact]
    public void Clone_KeepsItsOwnValues()
    {
        ArcRuntime original = new ArcRuntime { SweepAngle = 200, Color = Color.Red, UseGradient = true, GradientX2 = 40 };
        ArcRuntime clone = (ArcRuntime)original.Clone();

        original.SweepAngle = 10;
        original.Color = Color.Blue;
        original.GradientX2 = 5;

        clone.SweepAngle.ShouldBe(200);
        clone.Color.ShouldBe(Color.Red);
        clone.UseGradient.ShouldBeTrue();
        clone.GradientX2.ShouldBe(40);
    }

    [Fact]
    public void Clone_PreRender_SetsTheClonesStrokeWidth()
    {
        ArcRuntime original = new ArcRuntime { Thickness = 20 };
        ArcRuntime clone = (ArcRuntime)original.Clone();
        clone.Thickness = 30;
        // The setters push the value too, so put another one on both arcs: only PreRender can change it.
        ((IArcRenderable)clone.RenderableComponent!).StrokeWidth = 10;
        ((IArcRenderable)original.RenderableComponent!).StrokeWidth = 10;

        clone.RenderableComponent!.PreRender();

        ((IArcRenderable)clone.RenderableComponent).StrokeWidth.ShouldBe(30);
        ((IArcRenderable)original.RenderableComponent!).StrokeWidth.ShouldBe(10);
    }

    [Fact]
    public void Constructor_UsesThePlainArc_WithTheDocumentedDefaults()
    {
        ArcRuntime arc = new ArcRuntime();

        arc.RenderableComponent.ShouldBeOfType<DefaultArcRenderable>();
        arc.Width.ShouldBe(100);
        arc.Height.ShouldBe(100);
        arc.Thickness.ShouldBe(10);
        arc.StartAngle.ShouldBe(0);
        arc.SweepAngle.ShouldBe(90);
        arc.IsEndRounded.ShouldBeFalse();
        arc.Color.ShouldBe(Color.White);
        arc.Color2.ShouldBe(new Color(255, 255, 0, 255));
        arc.IsAntialiased.ShouldBeTrue();
        arc.DropshadowColor.ShouldBe(Color.Black);
        arc.DropshadowBlur.ShouldBe(3);
    }

    [Fact]
    public void PropertiesThePlainArcCannotDraw_KeepTheirValues()
    {
        ArcRuntime arc = new ArcRuntime
        {
            IsEndRounded = true,
            UseGradient = true,
            GradientX1Units = GeneralUnitType.Percentage,
            GradientOuterRadiusUnits = DimensionUnitType.PercentageOfParent,
            HasDropshadow = true,
            DropshadowColor = Color.Lime,
            DropshadowBlur = 7,
            StrokeDashLength = 4,
            StrokeGapLength = 5,
            IsAntialiased = false,
            Blend = Gum.RenderingLibrary.Blend.Additive,
        };

        arc.IsEndRounded.ShouldBeTrue();
        arc.UseGradient.ShouldBeTrue();
        arc.GradientX1Units.ShouldBe(GeneralUnitType.Percentage);
        arc.GradientOuterRadiusUnits.ShouldBe(DimensionUnitType.PercentageOfParent);
        arc.HasDropshadow.ShouldBeTrue();
        arc.DropshadowColor.ShouldBe(Color.Lime);
        arc.DropshadowBlur.ShouldBe(7);
        arc.StrokeDashLength.ShouldBe(4);
        arc.StrokeGapLength.ShouldBe(5);
        arc.IsAntialiased.ShouldBeFalse();
        arc.Blend.ShouldBe(Gum.RenderingLibrary.Blend.Additive);
    }

    // The renderer visits the renderable, so the renderable has to run the runtime's PreRender.
    [Fact]
    public void RenderablePreRender_TakesThicknessFromTheRuntime()
    {
        ArcRuntime arc = new ArcRuntime();
        arc.SetProperty("Thickness", 25f);

        arc.RenderableComponent!.PreRender();

        ((IArcRenderable)arc.RenderableComponent).StrokeWidth.ShouldBe(25);
    }

    [Fact]
    public void SetProperty_Color_AcceptsAProjectsColor()
    {
        ArcRuntime arc = new ArcRuntime();

        arc.SetProperty("Color", System.Drawing.Color.FromArgb(4, 1, 2, 3));

        arc.Color.ShouldBe(new Color((byte)1, (byte)2, (byte)3, (byte)4));
    }

    [Fact]
    public void Thickness_RaisesPropertyChanged_ForItselfAndStrokeWidth()
    {
        ArcRuntime arc = new ArcRuntime();
        List<string?> changed = new List<string?>();
        arc.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        arc.Thickness = 3;

        changed.ShouldBe(new[] { "StrokeWidth", "Thickness" });
    }
}
