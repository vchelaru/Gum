using Gum;
using Gum.Forms.Controls;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using RenderingLibrary;
using Shouldly;
using SkiaGum.Tests.Performance;
using SkiaSharp;

namespace SkiaGum.Tests.Rendering;

/// <summary>
/// #8797 on Skia: a ListBox scrolled 1.5 items, drawn with <see cref="ClipMode.Scissor"/> and
/// <see cref="ClipMode.Bounds"/>. The frames differ only on the rows of the items the list's edges cut,
/// matching the MonoGame test of the same name.
/// </summary>
public class ListBoxBoundsClipSkiaRenderTests : BaseTestClass
{
    private const int Width = 200;
    private const int Height = 160;

    [Fact]
    public void ScrolledListBox_BoundsMode_DiffersFromScissorOnlyOnCutItemRows()
    {
        using SkiaSceneHost host = new SkiaSceneHost(Width, Height);
        ListBox listBox = new();
        for (int i = 0; i < 10; i++)
        {
            listBox.Items.Add("Item " + i);
        }
        listBox.Visual.X = 10;
        listBox.Visual.Y = 10;
        listBox.Visual.Width = 150;
        listBox.Visual.Height = 100;
        listBox.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        listBox.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        listBox.Visual.AddToRoot();
        GumService.Default.Root.UpdateLayout();
        float itemHeight = listBox.ListBoxItems[0].Visual.AbsoluteHeight;
        listBox.VerticalScrollBarValue = itemHeight * 1.5;
        GumService.Default.Root.UpdateLayout();

        GraphicalUiElement clip = listBox.ClipContainer;
        int clipTop = (int)MathF.Round(clip.AbsoluteTop);
        int clipBottom = (int)MathF.Round(clip.AbsoluteBottom);

        byte[] scissor = Render(host, listBox, ClipMode.Scissor, "8797-skia-scissor.png");
        byte[] bounds = Render(host, listBox, ClipMode.Bounds, "8797-skia-bounds.png");

        bool[] cutRows = new bool[Height];
        foreach (ListBoxItem item in listBox.ListBoxItems)
        {
            int top = (int)MathF.Floor(item.Visual.AbsoluteTop);
            int bottom = (int)MathF.Ceiling(item.Visual.AbsoluteBottom);
            bool crossesEdge = (top < clipTop && bottom > clipTop) || (top < clipBottom && bottom > clipBottom);
            if (crossesEdge)
            {
                for (int y = Math.Max(top, clipTop); y < Math.Min(bottom, clipBottom); y++)
                {
                    cutRows[y] = true;
                }
            }
        }

        int rowBytes = scissor.Length / Height;
        int differingCutRows = 0;
        for (int y = 0; y < Height; y++)
        {
            bool rowDiffers = !scissor.AsSpan(y * rowBytes, rowBytes).SequenceEqual(bounds.AsSpan(y * rowBytes, rowBytes));
            if (rowDiffers)
            {
                cutRows[y].ShouldBeTrue($"row {y} differs but no cut item covers it");
                differingCutRows++;
            }
        }
        differingCutRows.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void BoundsClip_ScissorClipperLargerThanIt_DrawsNothingOutsideBoundsContainer()
    {
        using SkiaSceneHost host = new SkiaSceneHost(Width, Height);
        global::Gum.GueDeriving.ContainerRuntime boundsContainer = new();
        boundsContainer.Width = 100;
        boundsContainer.Height = 100;
        boundsContainer.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        boundsContainer.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        boundsContainer.ClipsChildren = true;
        boundsContainer.ClipMode = ClipMode.Bounds;
        global::Gum.GueDeriving.ContainerRuntime scroller = new();
        scroller.Y = -30;
        scroller.Width = 100;
        scroller.Height = 150;
        scroller.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        scroller.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        scroller.ClipsChildren = true;
        boundsContainer.AddChild(scroller);
#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest solid fill.
        global::Gum.GueDeriving.ColoredRectangleRuntime fill = new();
#pragma warning restore CS0618
        fill.Width = 100;
        fill.Height = 150;
        fill.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        fill.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        scroller.AddChild(fill);
        boundsContainer.AddToRoot();
        GumService.Default.Root.UpdateLayout();

        host.Clear();
        host.Draw();
        byte[] pixels = host.CaptureBytes();

        int rowBytes = pixels.Length / Height;
        int pixelBytes = rowBytes / Width;
        // y = 110 is inside the scroller's scissor but below the Bounds container; x = 150 is empty.
        bool belowBoundsIsEmpty = pixels.AsSpan(110 * rowBytes + 50 * pixelBytes, pixelBytes)
            .SequenceEqual(pixels.AsSpan(110 * rowBytes + 150 * pixelBytes, pixelBytes));
        bool insideIsEmpty = pixels.AsSpan(50 * rowBytes + 50 * pixelBytes, pixelBytes)
            .SequenceEqual(pixels.AsSpan(110 * rowBytes + 150 * pixelBytes, pixelBytes));
        insideIsEmpty.ShouldBeFalse("the fill draws inside the Bounds container");
        belowBoundsIsEmpty.ShouldBeTrue("the fill must not draw below the Bounds container");
    }

    private static byte[] Render(SkiaSceneHost host, ListBox listBox, ClipMode mode, string fileName)
    {
        ((global::Gum.GueDeriving.ContainerRuntime)listBox.ClipContainer).ClipMode = mode;
        host.Clear();
        host.Draw();
        byte[] pixels = host.CaptureBytes();

        string? outDir = Environment.GetEnvironmentVariable("GUM_8797_SCREENSHOT_DIR");
        if (!string.IsNullOrEmpty(outDir))
        {
            Directory.CreateDirectory(outDir);
            using SKBitmap bitmap = new SKBitmap(new SKImageInfo(Width, Height));
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
            using SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(outDir, fileName), data.ToArray());
        }
        return pixels;
    }
}
