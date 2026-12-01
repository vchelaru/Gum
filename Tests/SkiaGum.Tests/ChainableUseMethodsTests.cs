using Gum;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Wireframe;
using RenderingLibrary;
using GumRuntime;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests;

/// <summary>
/// Every <c>Use...</c> and <c>Enable...</c> call returns the concrete <c>GumService</c>, so the calls chain
/// (#7765, #8680).
/// </summary>
public class ChainableUseMethodsTests : BaseTestClass
{
    private readonly Func<Gum.DataTypes.Variables.StateSave, string, string?, GraphicalUiElement?, object?>? _savedExpression =
        ElementSaveExtensions.CustomEvaluateExpression;
    private readonly Func<Gum.ShaderSource, SkiaSharp.SKRuntimeEffect?>? _savedResolver =
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver;

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = _savedExpression;
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = _savedResolver;
        FrameworkElement.KeyboardsForUiControl.Clear();
        FrameworkElement.GamePadsForUiControl.Clear();
        base.Dispose();
    }

    [Fact]
    public void EnableCalls_ChainOnTheConcreteService()
    {
        string sourceDirectory = Path.Combine(Path.GetTempPath(), "SkiaChainableEnable_" + Path.GetRandomFileName());
        Directory.CreateDirectory(sourceDirectory);
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        try
        {
            GumService result = GumService.Default
                .EnableZoomToWindow()
                .EnableExpandToWindow()
                .EnableHotReload(Path.Combine(sourceDirectory, "Project.gumx"))
                .UseSingleThreadedAsync();

            result.ShouldBeSameAs(GumService.Default);
        }
        finally
        {
            GumService.Default.Uninitialize();
            Directory.Delete(sourceDirectory, recursive: true);
        }
    }

    [Fact]
    public void UseCalls_ChainOnTheConcreteService()
    {
        GumService service = new GumService();
        FormsUtilities.SetKeyboard(new Moq.Mock<IInputReceiverKeyboard>().Object);

        GumService result = service
            .UseKeyboardDefaults()
            .UseGamepadDefaults()
            .UseSingleThreadedAsync()
            .UseShadowDusk()
            .UseExpressions();

        result.ShouldBeSameAs(service);
        ElementSaveExtensions.CustomEvaluateExpression.ShouldNotBeNull();
        CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver.ShouldNotBeNull();
    }
}
