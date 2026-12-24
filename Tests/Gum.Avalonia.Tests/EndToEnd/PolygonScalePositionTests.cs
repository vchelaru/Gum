using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>Many small steps of a polygon's resize leave X and Y a hair off, which the release rounds away (#9757).</summary>
public class PolygonScalePositionTests
{
    [AvaloniaTheory]
#pragma warning disable CS0618 // PixelsFromCenterYInverted is obsolete but still loads from older projects
    [InlineData(PositionUnitType.PixelsFromTop, false)]
    [InlineData(PositionUnitType.PixelsFromCenterYInverted, false)]
    [InlineData(PositionUnitType.PixelsFromTop, true)]
#pragma warning restore CS0618
    public void Release_LeavesNoFloatNoise(PositionUnitType yUnits, bool isParentFlipped)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave polygon = tree.Project.AddInstance(card, "Shape", "Polygon");
        StateSave state = card.DefaultState!;
        state.SetValue("Shape.X", 100f, "float");
        state.SetValue("Shape.Y", 100f, "float");
        state.SetValue("Shape.YUnits", yUnits, nameof(PositionUnitType));
        tree.SaveAll();
        tree.Grid.Select(polygon);

        using (HandlerDrag drag = new HandlerDrag(isParentFlipped: isParentFlipped))
        {
            drag.ScalePolygon(ResizeSide.TopLeft, Enumerable.Range(0, 31).Select(step => (-7 - step * .1f, -7 - step * .1f)).ToArray());
        }

        float x = (float)state.GetValue("Shape.X")!;
        float y = (float)state.GetValue("Shape.Y")!;
        (x, y).ShouldBe((MathF.Round(x, 2), MathF.Round(y, 2)));
        MathF.Abs(y - 100).ShouldBe(10, .01f);
    }
}
