using Gum;
using Gum.Graphics.Animation;
using Gum.Wireframe;
using Shouldly;
using SkiaGum.Renderables;
using SkiaSharp;

namespace SkiaGum.Tests;

/// <summary>
/// GumService.Update animates the popup and modal roots, not only Root (#9391).
/// </summary>
public class GumServicePopupModalAnimationTests : BaseTestClass
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Update_ShouldAdvanceChain_WhenSpriteIsInPopupOrModalRoot(bool isPopup)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 100));
        GumService.Default.Initialize(surface.Canvas, 200, 100);
        AnimationChain chain = new() { Name = "Chain" };
        chain.Add(new AnimationFrame { FrameLength = 10 });
        AnimationChainList chains = new();
        chains.Add(chain);
        Sprite sprite = new();
        sprite.AnimationLogic.AnimationChains = chains;
        sprite.AnimationLogic.Animate = true;
        GraphicalUiElement element = new(sprite);
        // Sets the clock, whatever an earlier test left it at, before the sprite joins a root.
        GumService.Default.Update(1000);
        InteractiveGue root = isPopup ? GumService.Default.PopupRoot : GumService.Default.ModalRoot;
        root.AddChild(element);
        try
        {
            GumService.Default.Update(1000.1);
            GumService.Default.Update(1000.2);

            sprite.AnimationLogic.TimeIntoAnimation.ShouldBe(0.2, 0.0001);
        }
        finally
        {
            root.Children.Remove(element);
        }
    }
}
