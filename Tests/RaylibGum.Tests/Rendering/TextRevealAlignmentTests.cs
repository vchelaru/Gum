using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using Raylib_cs;
using RenderingLibrary.Graphics;
using Shouldly;
using static RaylibGum.Tests.Rendering.TextInkRender;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// #9973: a centered or right-aligned line partly revealed by MaxLettersToShow is placed by the width of the whole
/// line, as on MonoGame, so its letters appear where the full text draws them.
/// </summary>
public class TextRevealAlignmentTests : BaseTestClass
{
    private static Color[] RenderAligned(string markup, HorizontalAlignment alignment, int? letters, Action<TextRuntime>? configure = null) =>
        Render(markup, 20, 20, text =>
        {
            text.WidthUnits = DimensionUnitType.Absolute;
            text.Width = 200;
            text.HorizontalAlignment = alignment;
            text.MaxLettersToShow = letters;
            configure?.Invoke(text);
        });

    [Theory]
    [InlineData("WXAMKE")]
    [InlineData("W[Color=Red]XAM[/Color]KE")]
    [InlineData("WXA MKE HWX AMK")]
    [InlineData("[Color=Red]WXA MKE[/Color] HWX AMK")]
    [InlineData("WXAM \nKE")]
    [InlineData("WX[FontScale=2]AM[/FontScale]")]
    public void Draw_EveryRevealStep_DrawsTheLettersWhereTheFullTextDoes(string markup)
    {
        foreach (HorizontalAlignment alignment in new[] { HorizontalAlignment.Center, HorizontalAlignment.Right })
        {
            int letterCount = 0;
            Color[] full = RenderAligned(markup, alignment, letters: null,
                text => letterCount = string.Concat(((Gum.Renderables.Text)text.RenderableComponent!).WrappedText).Length);

            for (int letters = 1; letters < letterCount; letters++)
            {
                Color[] revealed = RenderAligned(markup, alignment, letters);

                revealed.Count(pixel => pixel.A > 128).ShouldBeGreaterThan(0);
                int misplaced = 0;
                for (int i = 0; i < full.Length; i++)
                {
                    if (revealed[i].A > full[i].A + 2)
                    {
                        misplaced++;
                    }
                }
                misplaced.ShouldBe(0, $"{alignment}, {letters} letters of {markup}");
            }
        }
    }

    [Theory]
    [InlineData("WXAMKE", HorizontalAlignment.Center)]
    [InlineData("WXAMKE", HorizontalAlignment.Right)]
    [InlineData("W[Color=Red]XAM[/Color]KE", HorizontalAlignment.Center)]
    public void HitTest_DuringAReveal_FindsTheDrawnLetters(string markup, HorizontalAlignment alignment)
    {
        TextRuntime? runtime = null;
        Bounds ink = InkBounds(RenderAligned(markup, alignment, letters: 2, text => runtime = text));

        runtime!.GetCharacterIndexAtPosition(ink.Left + 2, ink.Top + 2, TextHitMode.CharacterUnderPoint).ShouldBe(0);
        runtime.GetCharacterIndexAtPosition(ink.Right - 3, ink.Top + 2, TextHitMode.CharacterUnderPoint).ShouldBe(1);
        runtime.GetCharacterIndexAtPosition(ink.Left - 3, ink.Top + 2, TextHitMode.CharacterUnderPoint).ShouldBe(-1);
    }
}
