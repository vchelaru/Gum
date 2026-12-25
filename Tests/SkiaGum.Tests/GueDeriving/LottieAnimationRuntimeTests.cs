using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Content;
using Shouldly;
using SkiaSharp;
using System;
using System.IO;
using Xunit;

namespace SkiaGum.Tests.GueDeriving;

public class LottieAnimationRuntimeTests : BaseTestClass
{
    public LottieAnimationRuntimeTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    [Fact]
    public void SourceFile_SetToFileThenNull_LoadsThenClearsAnimation()
    {
        string path = Path.Combine(Path.GetTempPath(), "GumLottieRuntimeTest_" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{\"v\":\"5.5.2\",\"fr\":30,\"ip\":0,\"op\":30,\"w\":10,\"h\":10,\"nm\":\"t\",\"ddd\":0,\"assets\":[],\"layers\":[]}");
        LoaderManager.Self.ContentLoader = new RenderingLibrary.Content.ContentLoader();

        try
        {
            LottieAnimationRuntime sut = new LottieAnimationRuntime();
            sut.SourceFile = path;
            sut.Animation.ShouldNotBeNull();
            sut.SourceFile.ShouldBe(path);

            sut.SourceFile = null;

            sut.Animation.ShouldBeNull();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Draw_ShouldShowTheMomentGumUpdatedTo()
    {
        // Red until half a second in, then blue.
        const string json = """
            {"v":"5.5.0","w":10,"h":10,"fr":30,"ip":0,"op":60,"layers":[
            {"ty":1,"ind":1,"ip":0,"op":15,"st":0,"sw":10,"sh":10,"sc":"#ff0000","ks":{}},
            {"ty":1,"ind":2,"ip":15,"op":60,"st":0,"sw":10,"sh":10,"sc":"#0000ff","ks":{}}]}
            """;
        using SKSurface surface = SKSurface.Create(new SKImageInfo(10, 10));
        GumService.Default.Initialize(surface.Canvas, 10, 10);
        LottieAnimationRuntime sut = new LottieAnimationRuntime
        {
            Animation = SkiaSharp.Skottie.Animation.Parse(json),
            Width = 10,
            Height = 10,
        };
        // Sets the clock, whatever an earlier test left it at, before the animation joins the root.
        GumService.Default.Update(1000);
        sut.AddToRoot();
        try
        {
            GumService.Default.Draw();
            SKColor atStart = CenterOf(surface);
            GumService.Default.Update(1001);
            GumService.Default.Draw();
            SKColor afterASecond = CenterOf(surface);

            atStart.ShouldBe(SKColors.Red);
            afterASecond.ShouldBe(SKColors.Blue);
        }
        finally
        {
            sut.RemoveFromRoot();
        }
    }

    private static SKColor CenterOf(SKSurface surface)
    {
        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        return bitmap.GetPixel(5, 5);
    }
}
