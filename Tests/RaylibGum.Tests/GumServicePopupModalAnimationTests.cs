using Gum.Graphics.Animation;
using Gum.Renderables;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace RaylibGum.Tests;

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
        AnimationChain chain = new() { Name = "Chain" };
        chain.Add(new AnimationFrame { FrameLength = 10 });
        AnimationChainList chains = new();
        chains.Add(chain);
        Sprite sprite = new();
        sprite.AnimationLogic.AnimationChains = chains;
        sprite.AnimationLogic.Animate = true;
        GraphicalUiElement element = new(sprite);
        // Sets the clock, whatever an earlier test left it at, before the sprite joins a root.
        Gum.GumService.Default.Update(1000);
        InteractiveGue root = isPopup ? Gum.GumService.Default.PopupRoot : Gum.GumService.Default.ModalRoot;
        root.AddChild(element);
        try
        {
            Gum.GumService.Default.Update(1000.1);
            Gum.GumService.Default.Update(1000.2);

            sprite.AnimationLogic.TimeIntoAnimation.ShouldBe(0.2, 0.0001);
        }
        finally
        {
            root.Children.Remove(element);
        }
    }
}
