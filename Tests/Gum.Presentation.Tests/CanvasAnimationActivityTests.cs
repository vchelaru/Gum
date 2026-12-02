using EditorTabPlugin_XNA.Services;
using Gum.Graphics.Animation;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

public class CanvasAnimationActivityTests
{
    private sealed class AnimatingRenderable : InvisibleRenderable, IAnimatingRenderable
    {
        public bool IsAnimating { get; set; }
    }

    private static AnimationChainList ChainWithFrames(int frameCount)
    {
        AnimationChain chain = new AnimationChain { Name = "Walk" };
        for (int i = 0; i < frameCount; i++)
        {
            chain.Add(new AnimationFrame { FrameLength = 0.1f });
        }
        AnimationChainList chains = new AnimationChainList();
        chains.Add(chain);
        return chains;
    }

    [Fact]
    public void IsAnimating_IsTrue_OnlyForAVisibleSpritePlayingAMultiFrameChain()
    {
        Sprite sprite = new Sprite(null) { AnimationChains = ChainWithFrames(2), Animate = true };
        GraphicalUiElement parent = new GraphicalUiElement(new InvisibleRenderable());
        GraphicalUiElement spriteGue = new GraphicalUiElement(sprite);
        spriteGue.Parent = parent;

        CanvasAnimationActivity.IsAnimating(parent).ShouldBeTrue();

        parent.Visible = false;
        CanvasAnimationActivity.IsAnimating(parent).ShouldBeFalse("hidden subtrees don't animate");
        parent.Visible = true;

        sprite.Animate = false;
        CanvasAnimationActivity.IsAnimating(parent).ShouldBeFalse("not playing");
        sprite.Animate = true;

        sprite.AnimationChains = ChainWithFrames(1);
        CanvasAnimationActivity.IsAnimating(parent).ShouldBeFalse("a single frame never changes");

        CanvasAnimationActivity.IsAnimating(null).ShouldBeFalse();
    }

    [Fact]
    public void IsAnimating_IsTrue_ForAPlayingNineSlice()
    {
        NineSlice nineSlice = new NineSlice { AnimationChains = ChainWithFrames(3), Animate = true };
        GraphicalUiElement gue = new GraphicalUiElement(nineSlice);

        CanvasAnimationActivity.IsAnimating(gue).ShouldBeTrue();
    }

    [Fact]
    public void IsAnimating_IsTrue_OnlyForATextShowingAnEffect()
    {
        Text text = new Text(null, "ab");
        GraphicalUiElement gue = new GraphicalUiElement(text);

        CanvasAnimationActivity.IsAnimating(gue).ShouldBeFalse("plain text never changes on its own");

        text.InlineVariables.Add(new InlineVariable { VariableName = "Color", StartIndex = 0, CharacterCount = 1, Value = System.Drawing.Color.Red });
        CanvasAnimationActivity.IsAnimating(gue).ShouldBeFalse("a color tag never changes on its own");

        // Built-in effects ([Wave], ...) ride this same per-letter call; their parse path is pinned in
        // BbCodeTextEffectTests.
        text.InlineVariables.Add(new InlineVariable
        {
            VariableName = "Custom",
            StartIndex = 1,
            CharacterCount = 1,
            Value = new ParameterizedLetterCustomizationCall { FunctionName = "Wobble8730", CharacterIndex = 1, TextBlock = "b" }
        });
        Text.Customizations["Wobble8730"] = (index, block) => new LetterCustomization();
        try
        {
            CanvasAnimationActivity.IsAnimating(gue).ShouldBeTrue();
        }
        finally
        {
            Text.Customizations.Remove("Wobble8730");
        }
    }

    [Fact]
    public void IsAnimating_FollowsAnyAnimatingRenderable()
    {
        AnimatingRenderable renderable = new AnimatingRenderable { IsAnimating = true };
        GraphicalUiElement gue = new GraphicalUiElement(renderable);

        CanvasAnimationActivity.IsAnimating(gue).ShouldBeTrue();

        renderable.IsAnimating = false;
        CanvasAnimationActivity.IsAnimating(gue).ShouldBeFalse();
    }
}
