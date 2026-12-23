using Microsoft.Xna.Framework.Graphics;
using MonoGameGum.Tests.RenderingLibraries;
using MonoGameGum.Tests.Runtimes;
using MonoGameGum.TestsCommon;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using Xunit;
using Xunit.Abstractions;

namespace MonoGameGum.Tests.Performance;

/// <summary>
/// Retained memory of a <see cref="NineSlice"/>, which keeps nine <see cref="Sprite"/> sections that never animate
/// and never have children.
/// </summary>
public class NineSliceAllocationTests : BaseTestClass
{
    private readonly ITestOutputHelper _output;

    public NineSliceAllocationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void NineSlice_ShouldKeepNoAnimationStateOrChildrenForItsSections()
    {
        // With them, a nine-slice keeps about twice this.
        const double maxBytes = 3000;
        Texture2D texture = NineSliceSourceCutRenderTests.MakeTexture(12, 12);
        SpriteRenderer spriteRenderer = SystemManagers.Default.Renderer.SpriteRenderer;

        NineSlice CreateDrawn()
        {
            NineSlice nineSlice = new() { Width = 40, Height = 30 };
            nineSlice.SetSingleTexture(texture);
            SpriteSubmissions.Record(spriteRenderer, () => nineSlice.Render(SystemManagers.Default)).Count.ShouldBe(9);
            return nineSlice;
        }

        NineSlice source = CreateDrawn();
        RetainedMemoryResult drawn = RetainedMemoryMeasurer.Measure(CreateDrawn, 2000);
        RetainedMemoryResult cloned = RetainedMemoryMeasurer.Measure(() => source.Clone(), 2000);

        _output.WriteLine($"Drawn: {drawn}");
        _output.WriteLine($"Cloned: {cloned}");
        drawn.BytesPerInstance.ShouldBeLessThan(maxBytes, drawn.ToString());
        cloned.BytesPerInstance.ShouldBeLessThan(maxBytes, cloned.ToString());
    }
}
