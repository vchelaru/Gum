using System.Collections.Generic;
using System.Linq;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.ToolStates;
using Gum.Wireframe;
using Gum.Wireframe.Editors;
using Gum.Wireframe.Editors.Visuals;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>Canvas gradient guides for the gradient field hovered or focused in the Variables tab.</summary>
public class GradientGuideVisualTests : BaseTestClass
{
    private readonly SystemManagers? _previousDefault;
    private readonly VariableHighlightState _highlightState = new VariableHighlightState();
    private readonly EditorContext _context;
    private readonly GradientGuideVisual _visual;

    public GradientGuideVisualTests()
    {
        _previousDefault = SystemManagers.Default;
        SystemManagers.Default = new SystemManagers
        {
            Renderer = new Renderer(),
            ShapeManager = new ShapeManager(),
            TextManager = new TextManager()
        };
        _context = EditorContextTestHelper.Create();
        _visual = new GradientGuideVisual(_context, Mock.Of<IToolFontService>(), new VariableHighlightMatcher(_highlightState));
    }

    public override void Dispose()
    {
        _visual.Destroy();
        SystemManagers.Default = _previousDefault!;
        base.Dispose();
    }

    private GraphicalUiElement SelectGradientRectangle(InstanceSave tag, bool useGradient)
    {
#pragma warning disable CS0618 // the guide reads the RenderableShapeBase; the single-slot runtime gives it directly
        RoundedRectangleRuntime rectangle = new RoundedRectangleRuntime
        {
            Tag = tag,
            Width = 540,
            Height = 330,
            IsFilled = true,
            UseGradient = useGradient,
            GradientType = GradientType.Linear,
            GradientX1 = 90,
            GradientX1Units = GeneralUnitType.PixelsFromSmall,
            GradientY1 = 60,
            GradientX2 = -90,
            GradientX2Units = GeneralUnitType.PixelsFromLarge,
            GradientY2 = -60,
            GradientY2Units = GeneralUnitType.PixelsFromLarge,
        };
#pragma warning restore CS0618
        _context.SelectedObjects.Add(rectangle);
        return rectangle;
    }

    private List<string> ShownTexts()
    {
        _visual.Update();
        return _context.OverlayLayer.Renderables.OfType<Text>()
            .Where(text => text.Visible)
            .Select(text => text.RawText ?? "")
            .OrderBy(text => text)
            .ToList();
    }


    [Fact]
    public void FocusedX1_ShowsPointLabelsAndOffset_ClearingHidesThem()
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        SelectGradientRectangle(box, useGradient: true);
        ShownTexts().ShouldBeEmpty();

        _highlightState.SetFocused("x1 row", new[] { new HighlightedVariable(box, "GradientX1") });

        ShownTexts().ShouldBe(new[] { "1", "2", "90 px from left" });
        _visual.Visible.ShouldBeTrue();

        _highlightState.ClearFocused("x1 row");
        ShownTexts().ShouldBeEmpty();
        _visual.Visible.ShouldBeFalse();
    }

    [Fact]
    public void HoveredGradientType_ShowsOnlyTheBaseLayer()
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        SelectGradientRectangle(box, useGradient: true);

        _highlightState.SetHovered("type row", new[] { new HighlightedVariable(box, "GradientType") });

        ShownTexts().ShouldBe(new[] { "1", "2" });
    }

    [Theory]
    [InlineData("Width", true)]
    [InlineData("GradientX1", false)]
    public void NonGradientFieldOrGradientOff_ShowsNothing(string field, bool useGradient)
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        SelectGradientRectangle(box, useGradient);

        _highlightState.SetFocused("row", new[] { new HighlightedVariable(box, field) });

        ShownTexts().ShouldBeEmpty();
        _visual.Visible.ShouldBeFalse();
    }
}
