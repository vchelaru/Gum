using Gum.GueDeriving;
using Gum.Wireframe;
using GumCrossRuntimeTests;
using KernSmith.Gum;
using RenderingLibrary.Graphics.Fonts;
using System;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Fonts;

/// <inheritdoc/>
[Collection(SharedGame.CollectionName)]
public class OversampledTextBaselineTests : OversampledTextBaselineTestsBase
{
    /// <inheritdoc/>
    protected override void WithFontCreator(Action test)
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool? savedUseFontOversampling = TextRuntime.UseFontOversamplingFromCode;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime.UseFontOversampling = true;
            test();
        }
        finally
        {
            TextRuntime.UseFontOversamplingFromCode = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    private sealed class MinimalGame : SharedGameLease
    {
        protected override void OnInitialize() => Gum.GumService.Default.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (Gum.GumService.Default.IsInitialized)
            {
                Gum.GumService.Default.Uninitialize();
            }
        }
    }
}
