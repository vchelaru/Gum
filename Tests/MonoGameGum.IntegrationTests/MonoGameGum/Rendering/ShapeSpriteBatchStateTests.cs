using System.Linq;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// A shape draws through its own Apos.Shapes batch, which takes its blend from the shape itself,
/// so drawing one must not restart SpriteBatch with the shape's blend state.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class ShapeSpriteBatchStateTests : BaseTestClass
{
    private static SpriteRuntime CreateAdditiveSprite(Texture2D texture, float y)
    {
        SpriteRuntime sprite = new() { Texture = texture, Y = y, Width = 10, Height = 10 };
        sprite.BlendState = Microsoft.Xna.Framework.Graphics.BlendState.Additive;
        return sprite;
    }

    [Fact]
    public void Draw_ShapeBetweenSprites_LeavesSpriteBatchInTheSpriteBlend()
    {
        using ShapeGameLease game = new();
        Renderer renderer = SystemManagers.Default.Renderer;
        using Texture2D texture = new(game.GraphicsDevice, 1, 1);
        texture.SetData(new[] { Color.White });
        SpriteRuntime first = CreateAdditiveSprite(texture, 0);
        CircleRuntime circle = new() { Y = 20, Width = 10, Height = 10 };
        SpriteRuntime second = CreateAdditiveSprite(texture, 40);
        ((IRenderable)circle).BlendState.ShouldNotBe(((IRenderable)first).BlendState);

        renderer.Begin(mode: Renderer.GumBatchDrawMode.Deferred);
        renderer.Draw(first);
        renderer.Draw(circle);
        renderer.Draw(second);
        renderer.End();

        // The circle's blend differs from the sprites', which used to restart SpriteBatch with the
        // circle's blend on the way in and with the sprites' blend again on the way out.
        BeginParameters[] changes = renderer.SpriteRenderer.LastFrameDrawStates
            .Where(state => state.ObjectChangingState != null)
            .ToArray();
        changes.ShouldNotContain(state => ReferenceEquals(state.ObjectChangingState, circle));
        changes.ShouldAllBe(state => ReferenceEquals(state.BlendState, ((IRenderable)first).BlendState));
    }

    [Fact]
    public void Draw_SpriteWithOtherBlendAfterShape_RestartsSpriteBatchWithTheSpriteBlend()
    {
        using ShapeGameLease game = new();
        Renderer renderer = SystemManagers.Default.Renderer;
        using Texture2D texture = new(game.GraphicsDevice, 1, 1);
        texture.SetData(new[] { Color.White });
        SpriteRuntime first = new() { Texture = texture, Width = 10, Height = 10 };
        CircleRuntime circle = new() { Y = 20, Width = 10, Height = 10 };
        SpriteRuntime additive = CreateAdditiveSprite(texture, 40);

        renderer.Begin(mode: Renderer.GumBatchDrawMode.Deferred);
        renderer.Draw(first);
        renderer.Draw(circle);
        renderer.Draw(additive);
        renderer.End();

        renderer.SpriteRenderer.LastFrameDrawStates
            .Last(state => ReferenceEquals(state.ObjectChangingState, additive))
            .BlendState.ShouldBeSameAs(((IRenderable)additive).BlendState);
    }
}
