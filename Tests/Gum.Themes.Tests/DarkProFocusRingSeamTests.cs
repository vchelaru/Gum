using System.Reflection;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Themes.Tests;

/// <summary>
/// A DarkPro focus ring sits 1px outside the control's 1px border. Two abutting 1px strokes leave a
/// thin seam along the corner arcs, where each stroke only half-covers the same pixels and the
/// background shows through both. A 1.5px ring covers the arc and its inner edge ends inside the
/// border's solid stroke; 2px would stack its anti-aliased inner edge on the border's.
/// </summary>
public class DarkProFocusRingSeamTests
{
    public static IEnumerable<object[]> VisualTypes()
    {
        yield return new object[] { typeof(DarkPro.ButtonVisual) };
        yield return new object[] { typeof(DarkPro.CheckBoxVisual) };
        yield return new object[] { typeof(DarkPro.ComboBoxVisual) };
        yield return new object[] { typeof(DarkPro.ListBoxVisual) };
        yield return new object[] { typeof(DarkPro.PasswordBoxVisual) };
        yield return new object[] { typeof(DarkPro.RadioButtonVisual) };
        yield return new object[] { typeof(DarkPro.ScrollViewerVisual) };
        yield return new object[] { typeof(DarkPro.TabItemVisual) };
        yield return new object[] { typeof(DarkPro.TextBoxVisual) };
        yield return new object[] { typeof(DarkPro.ToggleButtonVisual) };
    }

    [Theory]
    [MemberData(nameof(VisualTypes))]
    public void FocusRing_ShouldOverlapBorderByHalfAPixel(Type visualType)
    {
        GraphicalUiElement visual = (GraphicalUiElement)CreateWithDefaults(visualType);

        GraphicalUiElement ring = visual.Children
            .OfType<GraphicalUiElement>()
            .Single(c => c.Name != null && c.Name.EndsWith("FocusRing"));

        float strokeWidth = ring switch
        {
            RectangleRuntime rectangle => rectangle.StrokeWidth,
            CircleRuntime circle => circle.StrokeWidth,
            _ => throw new InvalidOperationException($"Unexpected focus ring type {ring.GetType().Name}"),
        };

        strokeWidth.ShouldBe(1.5f, $"{visualType.Name}'s focus ring abuts its 1px border, so its stroke must be 1.5px to cover the corner seam");
    }

    [Theory]
    [MemberData(nameof(VisualTypes))]
    public void FocusRing_ShouldDrawAboveTheBodyShapes(Type visualType)
    {
        // A body drawn after the ring paints its anti-aliased corner pixels over the ring, which leaves
        // a seam at the corners even at 1.5px.
        GraphicalUiElement visual = (GraphicalUiElement)CreateWithDefaults(visualType);
        List<GraphicalUiElement> children = visual.Children.OfType<GraphicalUiElement>().ToList();

        int ringIndex = children.FindIndex(c => c.Name != null && c.Name.EndsWith("FocusRing"));
        int lastBodyShape = children.FindLastIndex(c => c.Name != null && (c.Name.EndsWith("Fill") || c.Name.EndsWith("Border")));
        lastBodyShape.ShouldBeGreaterThanOrEqualTo(0, $"{visualType.Name} has no fill or border shape");

        ringIndex.ShouldBeGreaterThan(lastBodyShape, $"{visualType.Name}'s focus ring must be added after its fill and border");
    }

    private static object CreateWithDefaults(Type type)
    {
        ConstructorInfo ctor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        object?[] args = ctor.GetParameters()
            .Select(p => p.HasDefaultValue ? p.DefaultValue : null)
            .ToArray();
        return ctor.Invoke(args);
    }
}
