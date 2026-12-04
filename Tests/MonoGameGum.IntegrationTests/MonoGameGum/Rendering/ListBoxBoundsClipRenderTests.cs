using System;
using System.IO;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// #8797: a V3 ListBox scrolled 1.5 items, rendered with <see cref="ClipMode.Scissor"/> and
/// <see cref="ClipMode.Bounds"/>. The two frames differ only on the rows of the items the list's edges
/// cut: Scissor draws their visible part, Bounds leaves those rows empty.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class ListBoxBoundsClipRenderTests : BaseTestClass
{
    private const int Width = 200;
    private const int Height = 160;

    [Fact]
    public void ScrolledListBox_BoundsMode_DiffersFromScissorOnlyOnCutItemRows()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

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
        try
        {
            global::Gum.GumService.Default.Root.UpdateLayout();
            float itemHeight = listBox.ListBoxItems[0].Visual.AbsoluteHeight;
            listBox.VerticalScrollBarValue = itemHeight * 1.5;
            global::Gum.GumService.Default.Root.UpdateLayout();

            GraphicalUiElement clip = listBox.ClipContainer;
            int clipTop = (int)MathF.Round(clip.AbsoluteTop);
            int clipBottom = (int)MathF.Round(clip.AbsoluteBottom);

            Color[] scissor = Render(game, listBox, ClipMode.Scissor, "8797-monogame-scissor.png");
            Color[] bounds = Render(game, listBox, ClipMode.Bounds, "8797-monogame-bounds.png");

            // Rows covered by an item the clip cuts (partially inside, partially outside).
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

            int differingCutRows = 0;
            for (int y = 0; y < Height; y++)
            {
                bool rowDiffers = false;
                for (int x = 0; x < Width; x++)
                {
                    if (scissor[y * Width + x] != bounds[y * Width + x])
                    {
                        rowDiffers = true;
                        break;
                    }
                }
                if (rowDiffers)
                {
                    cutRows[y].ShouldBeTrue($"row {y} differs but no cut item covers it");
                    differingCutRows++;
                }
            }
            differingCutRows.ShouldBeGreaterThan(0);
        }
        finally
        {
            listBox.Visual.RemoveFromRoot();
        }
    }

    [Fact]
    public void ScrolledListBox_BoundsMode_GumBatchImmediateDrawMatchesLayeredDraw()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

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
        try
        {
            global::Gum.GumService.Default.Root.UpdateLayout();
            listBox.VerticalScrollBarValue = listBox.ListBoxItems[0].Visual.AbsoluteHeight * 1.5;
            global::Gum.GumService.Default.Root.UpdateLayout();

            Color[] layered = Render(game, listBox, ClipMode.Bounds, "8797-monogame-bounds.png");
            Color[] gumBatch = Render(game, listBox, ClipMode.Bounds, "8797-monogame-bounds-gumbatch.png", useGumBatch: true);

            int differing = 0;
            for (int i = 0; i < layered.Length; i++)
            {
                if (layered[i] != gumBatch[i])
                {
                    differing++;
                }
            }
            differing.ShouldBe(0);
        }
        finally
        {
            listBox.Visual.RemoveFromRoot();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BoundsClip_ScissorClipperLargerThanIt_DrawsNothingOutsideBoundsContainer(bool useGumBatch)
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        ContainerRuntime boundsContainer = new();
        boundsContainer.Width = 100;
        boundsContainer.Height = 100;
        boundsContainer.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        boundsContainer.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        boundsContainer.ClipsChildren = true;
        boundsContainer.ClipMode = ClipMode.Bounds;
        ContainerRuntime scroller = new();
        scroller.Y = -30;
        scroller.Width = 100;
        scroller.Height = 150;
        scroller.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        scroller.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        scroller.ClipsChildren = true;
        boundsContainer.AddChild(scroller);
        ColoredRectangleRuntime fill = new();
        fill.Width = 100;
        fill.Height = 150;
        fill.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        fill.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        fill.Color = Color.Red;
        scroller.AddChild(fill);
        boundsContainer.AddToRoot();
        try
        {
            global::Gum.GumService.Default.Root.UpdateLayout();
            Color[] pixels = RenderFrame(game, boundsContainer, useGumBatch);

            // y = 110 is inside the scroller's scissor but below the Bounds container.
            pixels[50 * Width + 50].ShouldBe(Color.Red);
            pixels[110 * Width + 50].ShouldBe(Background);
        }
        finally
        {
            boundsContainer.RemoveFromRoot();
        }
    }

    // Renders the docs image for docs/code/controls/listbox.md: the same list scrolled 1.5 items, Scissor on
    // the left and Bounds on the right, on the background the page's other images use. Set
    // GUM_8797_DOCS_IMAGE to a .png path to save it.
    [Fact]
    public void DocsImage_ScissorBesideBounds_DifferOnlyInCutItems()
    {
        const int imageWidth = 330;
        const int imageHeight = 170;
        using MinimalGame game = new();
        game.RunOneFrame();

        ListBox[] lists = new ListBox[2];
        for (int l = 0; l < 2; l++)
        {
            ListBox listBox = new();
            for (int i = 0; i < 10; i++)
            {
                listBox.Items.Add(i);
            }
            listBox.Visual.X = 10 + l * 160;
            listBox.Visual.Y = 10;
            listBox.Visual.Width = 150;
            listBox.Visual.Height = 150;
            listBox.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            listBox.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            ((global::Gum.GueDeriving.ContainerRuntime)listBox.ClipContainer).ClipMode = l == 0 ? ClipMode.Scissor : ClipMode.Bounds;
            listBox.Visual.AddToRoot();
            lists[l] = listBox;
        }
        try
        {
            global::Gum.GumService.Default.Root.UpdateLayout();
            foreach (ListBox listBox in lists)
            {
                listBox.VerticalScrollBarValue = listBox.ListBoxItems[0].Visual.AbsoluteHeight * 1.5;
            }
            global::Gum.GumService.Default.Root.UpdateLayout();

            GraphicsDevice device = game.Game.GraphicsDevice;
            using RenderTarget2D target = new(device, imageWidth, imageHeight, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            device.SetRenderTarget(target);
            device.Clear(Color.CornflowerBlue);
            SystemManagers.Default.Renderer.Draw(SystemManagers.Default);
            device.SetRenderTarget(null);

            string? path = Environment.GetEnvironmentVariable("GUM_8797_DOCS_IMAGE");
            if (!string.IsNullOrEmpty(path))
            {
                using FileStream stream = File.Create(path);
                target.SaveAsPng(stream, imageWidth, imageHeight);
            }

            Color[] pixels = new Color[imageWidth * imageHeight];
            target.GetData(pixels);
            int differing = 0;
            for (int y = 0; y < imageHeight; y++)
            {
                for (int x = 0; x < 160; x++)
                {
                    if (pixels[y * imageWidth + x] != pixels[y * imageWidth + x + 160])
                    {
                        differing++;
                    }
                }
            }
            differing.ShouldBeGreaterThan(0);
        }
        finally
        {
            foreach (ListBox listBox in lists)
            {
                listBox.Visual.RemoveFromRoot();
            }
        }
    }

    private static readonly Color Background = new(40, 40, 48);

    private static Color[] RenderFrame(MinimalGame game, GraphicalUiElement root, bool useGumBatch)
    {
        GraphicsDevice device = game.Game.GraphicsDevice;
        using RenderTarget2D target = new(device, Width, Height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(target);
        device.Clear(Background);
        if (useGumBatch)
        {
            global::RenderingLibrary.Graphics.GumBatch batch = new(SystemManagers.Default);
            batch.Begin();
            batch.Draw(root);
            batch.End();
        }
        else
        {
            SystemManagers.Default.Renderer.Draw(SystemManagers.Default);
        }
        device.SetRenderTarget(null);
        Color[] pixels = new Color[Width * Height];
        target.GetData(pixels);
        return pixels;
    }

    private static Color[] Render(MinimalGame game, ListBox listBox, ClipMode mode, string fileName, bool useGumBatch = false)
    {
        ((global::Gum.GueDeriving.ContainerRuntime)listBox.ClipContainer).ClipMode = mode;
        GraphicsDevice device = game.Game.GraphicsDevice;
        using RenderTarget2D target = new(device, Width, Height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(target);
        device.Clear(new Color(40, 40, 48));
        if (useGumBatch)
        {
            global::RenderingLibrary.Graphics.GumBatch batch = new(SystemManagers.Default);
            batch.Begin();
            batch.Draw(listBox.Visual);
            batch.End();
        }
        else
        {
            SystemManagers.Default.Renderer.Draw(SystemManagers.Default);
        }
        device.SetRenderTarget(null);

        string? outDir = Environment.GetEnvironmentVariable("GUM_8797_SCREENSHOT_DIR");
        if (!string.IsNullOrEmpty(outDir))
        {
            Directory.CreateDirectory(outDir);
            using FileStream stream = File.Create(Path.Combine(outDir, fileName));
            target.SaveAsPng(stream, Width, Height);
        }

        Color[] pixels = new Color[Width * Height];
        target.GetData(pixels);
        return pixels;
    }

    private sealed class MinimalGame : SharedGameLease
    {
        protected override void OnInitialize() => global::Gum.GumService.Default.Initialize(Game, global::Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (global::Gum.GumService.Default.IsInitialized)
            {
                global::Gum.GumService.Default.Uninitialize();
            }
        }
    }
}
