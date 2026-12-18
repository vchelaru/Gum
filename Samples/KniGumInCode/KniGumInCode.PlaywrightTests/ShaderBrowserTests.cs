using Microsoft.Playwright;
using Xunit;
using Xunit.Abstractions;

namespace KniGumInCode.PlaywrightTests;

/// <summary>
/// The sample draws two red squares in render-target containers; ShaderSquare's SourceShaderFile is Grayscale.fx,
/// which Gum's ShadowDusk package compiles in the browser with no setup code in the game.
/// </summary>
public class ShaderBrowserTests : IClassFixture<GumBrowserFixture>
{
    readonly GumBrowserFixture _browser;

    readonly ITestOutputHelper _output;

    public ShaderBrowserTests(GumBrowserFixture browser, ITestOutputHelper output)
    {
        _browser = browser;
        _output = output;
    }

    [Fact]
    public async Task SourceShaderFile_Fx_CompilesInTheBrowserAndRendersGray()
    {
        // The browser compiler loads its WASM modules first; until then the square draws unshaded.
        int[] shaded = await WaitForPixelAsync("ShaderSquare", IsGray, timeoutSeconds: 90);
        int[] plain = await ReadCenterPixelAsync("PlainSquare");
        double pageMs = await _browser.Page.EvaluateAsync<double>("() => performance.now()");
        _output.WriteLine($"ShaderSquare gray {pageMs:0} ms after navigation");
        lock (_browser.ConsoleMessages)
        {
            foreach (string line in _browser.ConsoleMessages.Where(line => line.Contains("ShadowDusk")))
            {
                _output.WriteLine(line);
            }
        }

        Assert.True(IsGray(shaded), $"ShaderSquare should be gray, was {Format(shaded)}");
        Assert.True(IsRed(plain), $"PlainSquare should stay red, was {Format(plain)}");

        string? screenshotPath = Environment.GetEnvironmentVariable("GUM_SHADER_SCREENSHOT");
        if (!string.IsNullOrEmpty(screenshotPath))
        {
            await _browser.Page.ScreenshotAsync(new PageScreenshotOptions { Path = screenshotPath });
        }
    }

    static bool IsGray(int[] rgb) =>
        Math.Abs(rgb[0] - rgb[1]) < 16 && Math.Abs(rgb[1] - rgb[2]) < 16 && rgb[0] > 20;

    static bool IsRed(int[] rgb) => rgb[0] > 200 && rgb[1] < 50 && rgb[2] < 50;

    static string Format(int[] rgb) => $"({rgb[0]}, {rgb[1]}, {rgb[2]})";

    async Task<int[]> WaitForPixelAsync(string name, Func<int[], bool> condition, int timeoutSeconds)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        int[] pixel = await ReadCenterPixelAsync(name);
        while (!condition(pixel) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(250);
            pixel = await ReadCenterPixelAsync(name);
        }
        return pixel;
    }

    // WebGL clears its drawing buffer after each frame, so the pixel comes from a page screenshot.
    async Task<int[]> ReadCenterPixelAsync(string name)
    {
        GumBounds bounds = await _browser.Page.GumBoundsAsync(name);
        if (bounds.Width < 1 || bounds.Height < 1 || bounds.CenterX < 0 || bounds.CenterY < 0)
        {
            throw new InvalidOperationException($"{name} is not on screen: {bounds}");
        }
        _output.WriteLine($"{name}: {bounds}");
        {
        }
        byte[] png = await _browser.Page.ScreenshotAsync(new PageScreenshotOptions
        {
            Clip = new Clip { X = (float)bounds.CenterX, Y = (float)bounds.CenterY, Width = 1, Height = 1 },
        });
        return await _browser.Page.EvaluateAsync<int[]>(@"async base64 => {
            const bytes = Uint8Array.from(atob(base64), c => c.charCodeAt(0));
            const bitmap = await createImageBitmap(new Blob([bytes], { type: 'image/png' }));
            const canvas = new OffscreenCanvas(1, 1);
            const context = canvas.getContext('2d');
            context.drawImage(bitmap, 0, 0);
            const data = context.getImageData(0, 0, 1, 1).data;
            return [data[0], data[1], data[2]];
        }", Convert.ToBase64String(png));
    }
}
