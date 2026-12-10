using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.Converters;
using Gum.DataTypes;
using Gum.Wireframe.Editors;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>Where the canvas gradient guides go and which parts the hovered or focused field highlights.</summary>
public class GradientGuideLayoutTests
{
    private static GradientGuideInput Linear(
        float x1 = 90, GeneralUnitType x1Units = GeneralUnitType.PixelsFromSmall,
        float y1 = 60, GeneralUnitType y1Units = GeneralUnitType.PixelsFromSmall,
        float x2 = -90, GeneralUnitType x2Units = GeneralUnitType.PixelsFromLarge,
        float y2 = -60, GeneralUnitType y2Units = GeneralUnitType.PixelsFromLarge) =>
        new GradientGuideInput(GradientType.Linear, 540, 330,
            x1, x1Units, y1, y1Units, x2, x2Units, y2, y2Units,
            0, DimensionUnitType.Absolute, 0, DimensionUnitType.Absolute);

    private static GradientGuideInput Radial(
        float innerRadius, DimensionUnitType innerUnits,
        float outerRadius, DimensionUnitType outerUnits) =>
        new GradientGuideInput(GradientType.Radial, 540, 330,
            50, GeneralUnitType.Percentage, 50, GeneralUnitType.Percentage,
            0, GeneralUnitType.PixelsFromSmall, 0, GeneralUnitType.PixelsFromSmall,
            innerRadius, innerUnits, outerRadius, outerUnits);

    [Theory]
    [InlineData(GeneralUnitType.PixelsFromSmall, 90, 90, "90 px from left")]
    [InlineData(GeneralUnitType.PixelsFromMiddle, 10, 280, "10 px from center")]
    [InlineData(GeneralUnitType.PixelsFromLarge, -90, 450, "-90 px from right")]
    [InlineData(GeneralUnitType.Percentage, 25, 135, "25% of width (135 px)")]
    public void FocusedX1_PlacesPointAndLabelsItsOffset(GeneralUnitType units, float value, float expectedX, string expectedText)
    {
        GradientGuide guide = GradientGuideLayout.Create(Linear(x1: value, x1Units: units), new[] { "GradientX1" });

        guide.Point1.ShouldBe(new Vector2(expectedX, 60));
        guide.IsPoint1Highlighted.ShouldBeTrue();
        guide.IsPoint2Highlighted.ShouldBeFalse();
        guide.DetailText.ShouldBe(expectedText);
        guide.DetailLine.ShouldNotBeNull();
        guide.DetailLine!.Value.End.ShouldBe(guide.Point1);
    }

    [Theory]
    [InlineData(GeneralUnitType.PixelsFromSmall, 40, 40, "40 px from top")]
    [InlineData(GeneralUnitType.PixelsFromMiddle, -5, 160, "-5 px from center")]
    [InlineData(GeneralUnitType.PixelsFromLarge, -60, 270, "-60 px from bottom")]
    [InlineData(GeneralUnitType.Percentage, 50, 165, "50% of height (165 px)")]
    public void HoveredY2Units_PlacesPoint2AndLabelsItsReferenceEdge(GeneralUnitType units, float value, float expectedY, string expectedText)
    {
        GradientGuide guide = GradientGuideLayout.Create(Linear(y2: value, y2Units: units), new[] { "GradientY2Units" });

        guide.Point2.ShouldBe(new Vector2(450, expectedY));
        guide.IsPoint2Highlighted.ShouldBeTrue();
        guide.IsPoint1Highlighted.ShouldBeFalse();
        guide.DetailText.ShouldBe(expectedText);
    }

    [Theory]
    [InlineData("UseGradient")]
    [InlineData("GradientType")]
    public void BaseField_ShowsPointsAndConnectorWithNothingHighlighted(string field)
    {
        GradientGuide guide = GradientGuideLayout.Create(Linear(), new[] { field });

        guide.IsPoint1Shown.ShouldBeTrue();
        guide.IsPoint2Shown.ShouldBeTrue();
        guide.Connector.ShouldBe(new GuideSegment(new Vector2(90, 60), new Vector2(450, 270)));
        guide.IsArrowShown.ShouldBeTrue();
        guide.IsPoint1Highlighted.ShouldBeFalse();
        guide.IsPoint2Highlighted.ShouldBeFalse();
        guide.DetailLine.ShouldBeNull();
        guide.DetailText.ShouldBeNull();
    }

    [Fact]
    public void PointOutsideBounds_IsHiddenAndConnectorAndOffsetLineAreClipped()
    {
        // X2 is 100 px past the right edge, Y2 60 px below the top: point 2 sits outside.
        GradientGuide guide = GradientGuideLayout.Create(
            Linear(x2: 100, x2Units: GeneralUnitType.PixelsFromLarge, y2: 60, y2Units: GeneralUnitType.PixelsFromSmall),
            new[] { "GradientX2" });

        guide.Point2.ShouldBe(new Vector2(640, 60));
        guide.IsPoint2Shown.ShouldBeFalse();
        guide.IsArrowShown.ShouldBeFalse();
        guide.Connector.ShouldBe(new GuideSegment(new Vector2(90, 60), new Vector2(540, 60)));
        // The offset line runs from the right edge outward, so nothing of it is inside.
        guide.DetailLine.ShouldBeNull();
        guide.DetailText.ShouldBe("100 px from right");
        guide.DetailTextAnchor.ShouldBe(new Vector2(540, 60));
    }

    [Theory]
    [InlineData(DimensionUnitType.Absolute, 40, 40, "40 px")]
    [InlineData(DimensionUnitType.PercentageOfParent, 40, 216, "40% of width (216 px)")]
    [InlineData(DimensionUnitType.RelativeToParent, -440, 100, "width + -440 (100 px)")]
    [InlineData(DimensionUnitType.Absolute, 0, 100, "100 px (default)")]
    public void FocusedOuterRadius_HighlightsOuterCircleAndLabelsRadius(DimensionUnitType units, float value, float expectedRadius, string expectedText)
    {
        GradientGuide guide = GradientGuideLayout.Create(Radial(20, DimensionUnitType.Absolute, value, units), new[] { "GradientOuterRadius" });

        guide.IsLinear.ShouldBeFalse();
        guide.Point1.ShouldBe(new Vector2(270, 165));
        guide.OuterRadius.ShouldBe(expectedRadius);
        guide.IsOuterHighlighted.ShouldBeTrue();
        guide.IsInnerHighlighted.ShouldBeFalse();
        guide.IsPoint1Highlighted.ShouldBeFalse();
        guide.DetailText.ShouldBe(expectedText);
        guide.DetailLine.ShouldBe(new GuideSegment(new Vector2(270, 165), new Vector2(270 + expectedRadius, 165)));
        guide.IsDetailLineOffset.ShouldBeFalse();
    }

    [Theory]
    [InlineData("GradientInnerRadius")]
    [InlineData("GradientInnerRadiusUnits")]
    public void FocusedInnerRadius_HighlightsInnerCircleOnly(string field)
    {
        GradientGuide guide = GradientGuideLayout.Create(Radial(10, DimensionUnitType.PercentageOfParent, 40, DimensionUnitType.PercentageOfParent), new[] { field });

        guide.InnerRadius.ShouldBe(54);
        guide.IsInnerHighlighted.ShouldBeTrue();
        guide.IsOuterHighlighted.ShouldBeFalse();
        guide.DetailText.ShouldBe("10% of width (54 px)");
    }

    [Fact]
    public void RadialX1_HighlightsCenter()
    {
        GradientGuide guide = GradientGuideLayout.Create(Radial(0, DimensionUnitType.Absolute, 40, DimensionUnitType.Absolute), new[] { "GradientX1" });

        guide.IsPoint1Highlighted.ShouldBeTrue();
        guide.IsOuterHighlighted.ShouldBeFalse();
        guide.DetailText.ShouldBe("50% of width (270 px)");
    }

    [Fact]
    public void CircleInside_IsOneFullArc_CircleCrossingEdges_IsCut()
    {
        GradientGuideLayout.ClipCircle(new Vector2(270, 165), 100, 540, 330)
            .ShouldBe(new[] { new GuideArc(0, MathF.PI * 2) });

        // Radius 216 around the center crosses the top and bottom edges (165 from center) only.
        IReadOnlyList<GuideArc> arcs = GradientGuideLayout.ClipCircle(new Vector2(270, 165), 216, 540, 330);
        arcs.Count.ShouldBe(2);
        float crossing = MathF.Asin(165f / 216f);
        // The right arc runs through angle 0, from -crossing to +crossing.
        arcs.Single(arc => arc.StartRadians > MathF.PI).SweepRadians.ShouldBe(2 * crossing, 0.001f);
        arcs.Single(arc => arc.StartRadians < MathF.PI).StartRadians.ShouldBe(MathF.PI - crossing, 0.001f);

        GradientGuideLayout.ClipCircle(new Vector2(-500, -500), 10, 540, 330).ShouldBeEmpty();
    }
}
