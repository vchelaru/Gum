using MonoGameGum.TestsCommon;
using RenderingLibrary;
using Shouldly;
using SkiaSharp;
using Xunit.Abstractions;

namespace SkiaGum.Tests.Performance;

/// <summary>
/// The first paint of a changed Skia <c>Text</c> draws with one reused <see cref="SKFont"/> and blob builder, not a new
/// font, blob and paints for each line as RichTextKit's paint does (#8740).
/// </summary>
public class TextFirstPaintAllocationTests : BaseTestClass
{
    private readonly ITestOutputHelper _output;

    public TextFirstPaintAllocationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    // The frame includes the new text's layout. Windows Debug reads 1,224 bytes; painting through RichTextKit read 2,376.
    [Fact]
    public void Render_FiveLineTextChangedEveryFrame_AllocatesLittlePerLine()
    {
        string[] strings = new string[1000];
        for (int i = 0; i < strings.Length; i++)
        {
            strings[i] = $"{i:000} first\nsecond\nthird\nfourth\nfifth";
        }
        Text text = new Text();
        text.FontSize = 18;
        text.RawText = strings[0];
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 200));
        SystemManagers managers = new SystemManagers { Canvas = surface.Canvas };
        int frame = 0;

        AllocationResult changed = AllocationMeasurer.Measure(
            () =>
            {
                frame++;
                text.RawText = strings[frame % strings.Length];
                text.Render(managers);
            },
            warmupIterations: 50,
            measuredIterations: 300);

        _output.WriteLine($"Five-line text changed every frame: {changed.BytesPerIteration:N0} bytes/frame");
        changed.BytesPerIteration.ShouldBeLessThanOrEqualTo(1700);
    }
}
