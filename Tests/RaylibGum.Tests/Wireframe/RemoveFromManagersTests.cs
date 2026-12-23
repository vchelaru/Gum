using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace RaylibGum.Tests.Wireframe;

/// <summary>
/// Pins the symmetry of <see cref="GraphicalUiElement.AddToManagers(ISystemManagers, Layer?)"/> and
/// <see cref="GraphicalUiElement.RemoveFromManagers"/> on the Raylib backend (issue #3048). On Raylib
/// the contained renderable is added directly to a <see cref="Layer"/>; removal must detach it again,
/// otherwise removed visuals keep rendering every frame.
/// </summary>
public class RemoveFromManagersTests : BaseTestClass
{
    [Fact]
    public void AddToManagers_PutsRenderableOnLayer()
    {
        SystemManagers managersAtStart = SystemManagers.Default;
        RectangleRuntime sut = new() { Width = 50, Height = 50 };

        sut.AddToManagers(SystemManagers.Default);

        IsContainedRenderableOnAnyLayer(sut).ShouldBeTrue(DescribeManagers(sut, managersAtStart));
    }

    [Fact]
    public void RemoveFromManagers_DetachesRenderableFromLayer()
    {
        RectangleRuntime sut = new() { Width = 50, Height = 50 };
        sut.AddToManagers(SystemManagers.Default);

        sut.RemoveFromManagers();

        IsContainedRenderableOnAnyLayer(sut).ShouldBeFalse();
    }

    // The test depends on process-wide state other tests change, so a failure reports that state.
    private static string DescribeManagers(GraphicalUiElement element, SystemManagers managersAtStart)
    {
        IEnumerable<string> layers = SystemManagers.Default.Renderer.Layers
            .Select((layer, index) => $"[{index}] {layer.Renderables.Count} renderables");
        return $"AddRenderableToManagers assigned: {GraphicalUiElement.AddRenderableToManagers != null}; "
            + $"contained renderable: {element.RenderableComponent?.GetType().Name ?? "null"}; "
            + $"element holds the default managers: {ReferenceEquals(element.Managers, SystemManagers.Default)}; "
            + $"default managers unchanged during the test: {ReferenceEquals(managersAtStart, SystemManagers.Default)}; "
            + $"default managers unchanged since the last bootstrap: {ReferenceEquals(TestAssemblyInitialize.LastAppliedManagers, SystemManagers.Default)}; "
            + $"last bootstrap run by: {TestAssemblyInitialize.LastAppliedBy}; "
            + $"layers: {string.Join(", ", layers)}";
    }

    private static bool IsContainedRenderableOnAnyLayer(GraphicalUiElement element)
    {
        IRenderableIpso renderable = (IRenderableIpso)element.RenderableComponent;
        foreach (Layer layer in SystemManagers.Default.Renderer.Layers)
        {
            if (layer.Renderables.Contains(renderable))
            {
                return true;
            }
        }
        return false;
    }
}
