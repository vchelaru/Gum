using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Fonts;

/// <summary>
/// TextRuntime.CanShowCharacter through the real KernSmithFontCreator: the font file's character map
/// answers for characters not yet in the atlas, for a font file and for a system font.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class TextRuntimeCanShowCharacterRealFontTests : BaseTestClass
{
    private static readonly string OrbitronPath = System.IO.Path.Combine(
        AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf");

    [Fact]
    public void CanShowCharacter_FontFile_AnswersFromTheFileWithoutGrowingTheAtlas()
    {
        RunWithKernSmith(() =>
        {
            TextRuntime textRuntime = new();
            textRuntime.UseCustomFont = true;
            textRuntime.CustomFontFile = OrbitronPath;
            textRuntime.FontSize = 24;
            Text text = (Text)textRuntime.RenderableComponent;

            // U+20AC is in Orbitron-Black.ttf but outside the default ranges; U+2192 is not in the file.
            textRuntime.CanShowCharacter('€').ShouldBeTrue();
            textRuntime.CanShowCharacter('→').ShouldBeFalse();
            textRuntime.CanShowCharacter('A').ShouldBeTrue();
            text.BitmapFont.HasCharacter('€').ShouldBeFalse("because asking must not rasterize the glyph");
        });
    }

    [Fact]
    public void CanShowCharacter_SystemFont_AnswersFromTheFamilysFile()
    {
        RunWithKernSmith(() =>
        {
            TextRuntime textRuntime = new();
            textRuntime.Font = "Arial";
            textRuntime.FontSize = 20;

            // Arial (or the bundled Liberation Sans standing in for it) has U+20AC but no emoji.
            textRuntime.CanShowCharacter('€').ShouldBeTrue();
            textRuntime.CanShowCharacters("\U0001F600").ShouldBeFalse();
        });
    }

    private static void RunWithKernSmith(System.Action body)
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime.UseAutomaticFontGrowth = false;
            body();
        }
        finally
        {
            TextRuntime.UseAutomaticFontGrowth = savedGrowth;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    private sealed class MinimalGame : SharedGameLease
    {
        public Gum.GumService GumService { get; } = new Gum.GumService();

        protected override void OnInitialize() => GumService.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (GumService.IsInitialized)
            {
                GumService.Uninitialize();
            }
        }
    }
}
