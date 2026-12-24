using Apos.Shapes;
using Gum.Renderables;
using Shouldly;

namespace Gum.ProjectServices.MonoGame.Tests;

public class ScreenshotShapeWarmupTests
{
    [Fact]
    public void InitializeShapes_CompilesOnlyTheDefaultShader_AndRestoresTheCallersWarmup()
    {
        ShapeFeatures callersFeatures = ShapeFeatures.Gradients | ShapeFeatures.Clips;
        ShapeRenderer shapeRenderer = new ShapeRenderer { WarmupFeatures = callersFeatures };
        ShapeFeatures? featuresDuringInitialize = null;

        MonoGameScreenshotService.InitializeShapes(
            shapeRenderer, () => featuresDuringInitialize = shapeRenderer.WarmupFeatures);

        featuresDuringInitialize.ShouldBe(ShapeFeatures.None);
        shapeRenderer.WarmupFeatures.ShouldBe(callersFeatures);
    }

    [Fact]
    public void InitializeShapes_WhenInitializeThrows_RestoresTheCallersWarmup()
    {
        ShapeFeatures callersFeatures = ShapeFeatures.Gradients | ShapeFeatures.Clips;
        ShapeRenderer shapeRenderer = new ShapeRenderer { WarmupFeatures = callersFeatures };

        Should.Throw<InvalidOperationException>(() => MonoGameScreenshotService.InitializeShapes(
            shapeRenderer, () => throw new InvalidOperationException("device refused")));

        shapeRenderer.WarmupFeatures.ShouldBe(callersFeatures);
    }
}
