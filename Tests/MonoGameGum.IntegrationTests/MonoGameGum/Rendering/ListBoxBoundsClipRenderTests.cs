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
            float itemHeight = listBox.ListBoxItems[0].Visual.GetAbsoluteHeight();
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

    private static Color[] Render(MinimalGame game, ListBox listBox, ClipMode mode, string fileName)
    {
        listBox.ClipMode = mode;
        GraphicsDevice device = game.Game.GraphicsDevice;
        using RenderTarget2D target = new(device, Width, Height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(target);
        device.Clear(new Color(40, 40, 48));
        SystemManagers.Default.Renderer.Draw(SystemManagers.Default);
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
