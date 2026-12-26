using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Renderables;
using Gum.Wireframe;
using KernSmith.Gum;
using Raylib_cs;
using RaylibGum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System.Globalization;
using Text = Gum.Renderables.Text;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// Issue #9431: a text with FontSize S and GlobalFontScale G is the same as a text with FontSize S*G and
/// GlobalFontScale 1. Drawn with real fonts, whose sizes are not exact multiples of each other.
/// </summary>
public class TextGlobalFontScaleSizeTests : BaseTestClass
{
    private static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf");

    private readonly bool _savedUseFontOversampling = TextRuntime.UseFontOversampling;
    private readonly IRaylibFontCreator? _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
    private readonly float _savedGlobalFontScale = SystemManagers.GlobalFontScale;

    public override void Dispose()
    {
        TextRuntime.UseFontOversampling = _savedUseFontOversampling;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        SystemManagers.GlobalFontScale = _savedGlobalFontScale;
        base.Dispose();
    }

    private sealed class RecordingFontCreator : IRaylibFontCreator
    {
        private readonly KernSmithRaylibFontCreator _inner = new();

        public List<float> RequestedSizes { get; } = new List<float>();
        public Func<float, bool> CanMake { get; init; } = _ => true;

        public Font? TryCreateFont(BmfcSave bmfcSave)
        {
            RequestedSizes.Add(bmfcSave.FontSize);
            BmfcSave font = bmfcSave.Clone();
            font.FontFile = FontPath;
            return CanMake(bmfcSave.FontSize) ? _inner.TryCreateFont(font) : null;
        }
    }

    private static void Configure(TextRuntime text, float fontSize, float scale, string markup)
    {
        // A family only the creator knows, so nothing else supplies a size it lacks.
        text.Font = "NoSuchFamily";
        text.WidthUnits = DimensionUnitType.Absolute;
        text.Width = 200;
        text.HeightUnits = DimensionUnitType.RelativeToChildren;
        text.Height = 0;
        text.FontScale = 1;
        text.FontSize = fontSize;
        text.LetterSpacing = 1 * scale;
        text.HasDropshadow = true;
        text.DropshadowOffsetX = 2 * scale;
        text.DropshadowOffsetY = 2 * scale;
        text.DropshadowBlur = 0;
        text.Text = markup;
    }

    [Theory]
    [InlineData(16, 1.5f, false)]
    [InlineData(16, 1.5f, true)]
    [InlineData(28, 0.5f, false)]
    [InlineData(18, 1.25f, false)]
    public void TextAtGlobalFontScale_DrawsTheTextOfThatFontSize(float fontSize, float globalFontScale, bool isOversampling)
    {
        TextRuntime.UseFontOversampling = isOversampling;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new RecordingFontCreator();

        foreach (string format in new[] { "Ride the wave to the end", "Ride [FontSize={0}]the wave[/FontSize] to the end", "Ride [FontScale=1.5]the[/FontScale] wave" })
        {
            Color[] Render(float size, float runSize, float lengths, float scale, out string measured)
            {
                SystemManagers.GlobalFontScale = scale;
                TextRuntime? drawn = null;
                Color[] pixels = TextInkRender.Render(string.Empty, 4, 4, text =>
                {
                    Configure(text, size, lengths, string.Format(CultureInfo.InvariantCulture, format, runSize));
                    drawn = text;
                });
                Text renderable = (Text)drawn!.RenderableComponent!;
                measured = FormattableString.Invariant(
                    $"{string.Join("|", renderable.WrappedText)} {drawn.AbsoluteHeight:0.##} {renderable.WrappedTextWidth:0.##} font {renderable.Font.BaseSize}");
                return pixels;
            }

            Color[] expected = Render(fontSize * globalFontScale, 20 * globalFontScale, globalFontScale, 1, out string expectedMeasured);
            Color[] actual = Render(fontSize, 20, 1, globalFontScale, out string actualMeasured);

            actualMeasured.ShouldBe(expectedMeasured, format);
            actual.Zip(expected).Count(pair => pair.First.A != pair.Second.A || pair.First.R != pair.Second.R)
                .ShouldBe(0, $"pixels that differ in '{format}'");
        }
    }

    [Fact]
    public void NoFontOfTheScaledSize_StretchesTheNormalFont_AndIsNotTriedAgain()
    {
        RecordingFontCreator creator = new() { CanMake = size => size == 17 };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime text = new();
        Configure(text, 17, 1, "Wave");
        float widthAtOne = ((Text)text.RenderableComponent!).WrappedTextWidth;

        SystemManagers.GlobalFontScale = 1.5f;
        text.UpdateLayout();

        ((Text)text.RenderableComponent!).WrappedTextWidth.ShouldBe(widthAtOne * 1.5f, tolerance: 0.01f);
        ((Text)text.RenderableComponent!).NominalFontScale.ShouldBe(1.5f);
        creator.RequestedSizes.ShouldContain(25.5f);
        creator.RequestedSizes.Clear();
        text.UpdateLayout();
        text.FontSize = 18;
        text.FontSize = 17;
        creator.RequestedSizes.ShouldNotContain(25.5f);
    }

    [Fact]
    public void GlobalFontScaleChangesAndReturns_NextLayoutUsesTheMatchingFont()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new RecordingFontCreator();
        TextRuntime text = new();
        Configure(text, 16, 1, "Ride the wave to the end");
        Text renderable = (Text)text.RenderableComponent!;
        uint textureAtOne = renderable.Font.Texture.Id;
        float heightAtOne = text.AbsoluteHeight;

        SystemManagers.GlobalFontScale = 1.5f;
        text.UpdateLayout();
        renderable.NominalFontScale.ShouldBe(1);
        renderable.Font.Texture.Id.ShouldNotBe(textureAtOne);

        SystemManagers.GlobalFontScale = 1;
        text.UpdateLayout();
        renderable.Font.Texture.Id.ShouldBe(textureAtOne);
        text.AbsoluteHeight.ShouldBe(heightAtOne);
    }
}
