using Gum;
using SkiaHostTests;
using SkiaSharp;

namespace Sdl3Gum.Tests;

/// <summary>
/// Events reach only the live service's cursor and keyboard: after Uninitialize or a second Initialize, the old ones
/// get nothing. The cases live in the shared base; the "devices" here are the app's forwarded SDL events.
/// </summary>
public class InputSubscriptionTests : InputSubscriptionTestsBase
{
    private sealed class SdlRig : IHostInputRig
    {
        public void Initialize() => InitializeService();

        public void Type(string text) => SdlEvents.WithText(text, e => GumService.Default.HandleEvent(e));

        public void Scroll(float notches) => GumService.Default.HandleEvent(SdlEvents.Wheel(notches));
    }

    private static void InitializeService()
    {
        SKSurface surface = SKSurface.Create(new SKImageInfo(SkiaHostTestFramework.CanvasWidth, SkiaHostTestFramework.CanvasHeight));
        GumService.Default.InitializeWithoutRenderer(surface.Canvas, SkiaHostTestFramework.CanvasWidth, SkiaHostTestFramework.CanvasHeight);
    }

    protected override IHostInputRig CreateRig() => new SdlRig();

    protected override void RestoreSharedService()
    {
        GumService.Default.Uninitialize();
        InitializeService();
    }
}
