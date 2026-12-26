using Gum;
using SkiaHostTests;
using SkiaSharp;

namespace GodotGum.Tests;

/// <summary>
/// Events reach only the live service's cursor and keyboard: after Uninitialize or a second Initialize, the old ones
/// get nothing. The cases live in the shared base; the "devices" here are the devices GumNode passes events to.
/// </summary>
public class InputSubscriptionTests : InputSubscriptionTestsBase
{
    private sealed class GodotRig : IHostInputRig
    {
        public void Initialize() => InitializeService();

        public void Type(string text)
        {
            foreach (System.Text.Rune rune in text.EnumerateRunes())
            {
                GumService.Default.HostKeyboard?.HandleKey(Godot.Key.None, Godot.Key.None, Godot.KeyLocation.Unspecified, rune.Value, isPressed: true);
            }
        }

        public void Scroll(float notches) => GumService.Default.HostCursor?.HandleScroll(notches);
    }

    private static void InitializeService()
    {
        SKSurface surface = SKSurface.Create(new SKImageInfo(SkiaHostTestFramework.CanvasWidth, SkiaHostTestFramework.CanvasHeight));
        GumService.Default.InitializeWithoutNode(surface.Canvas, SkiaHostTestFramework.CanvasWidth, SkiaHostTestFramework.CanvasHeight);
    }

    protected override IHostInputRig CreateRig() => new GodotRig();

    protected override void RestoreSharedService()
    {
        GumService.Default.Uninitialize();
        InitializeService();
    }
}
