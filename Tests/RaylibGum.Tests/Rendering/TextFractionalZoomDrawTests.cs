using System.Numerics;
using Gum.GueDeriving;
using Gum.Renderables;
using Raylib_cs;
using RaylibGum.Tests.Helpers;
using RenderingLibrary.Graphics;
using Shouldly;
using static Raylib_cs.Raylib;
using LetterCustomization = Gum.Renderables.LetterCustomization;
using Text = Gum.Renderables.Text;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// #9939: text snaps to the camera's screen pixels, so at any zoom its letters keep the same pixels wherever the
/// text and the camera are.
/// </summary>
public class TextFractionalZoomDrawTests : BaseTestClass
{
    private const int TargetWidth = 400;
    private const int TargetHeight = 300;

    private static readonly Vector2[] Positions =
    {
        new(40, 40), new(40, 41), new(41, 40), new(43, 42), new(40.3f, 41.6f), new(42.5f, 40.5f),
    };

    private static readonly Vector2[] CameraTargets = { new(0, 0), new(3, 1), new(0.3f, 0.7f), new(5.5f, 2.25f) };

    public static TheoryData<string, float> Cases()
    {
        TheoryData<string, float> cases = new();
        foreach (string kind in new[] { "Plain", "Aligned", "Styled", "CustomScale", "QuarterTurn", "TwoLines" })
        {
            foreach (float zoom in new[] { 0.75f, 1.25f, 1.3f, 1.5f, 1.75f, 2.5f })
            {
                cases.Add(kind, zoom);
            }
        }
        return cases;
    }

    private static TextRuntime CreateText(string kind)
    {
        TextRuntime text = new() { Text = "Buy" };
        switch (kind)
        {
            case "Aligned":
                text.Width = 61;
                text.Height = 33;
                text.HorizontalAlignment = HorizontalAlignment.Center;
                text.VerticalAlignment = VerticalAlignment.Center;
                break;
            case "Styled":
                text.Text = "[Color=Red]Bu[/Color]y";
                break;
            case "CustomScale":
                Text.Customizations["Wide"] = (_, _) => new LetterCustomization { ScaleX = 2 };
                text.Text = "[Custom=Wide]B[/Custom]";
                break;
            case "QuarterTurn":
                text.Rotation = 90;
                break;
            case "TwoLines":
                text.Text = "Buy\nBuy";
                break;
        }
        return text;
    }

    private static PixelGrid Render(TextRuntime text, Vector2 position, float zoom, Vector2 cameraTarget)
    {
        text.X = position.X;
        text.Y = position.Y;
        Gum.GumService.Default.Root.Children!.Add(text);
        Gum.GumService.Default.Root.UpdateLayout();
        RenderTexture2D target = LoadRenderTexture(TargetWidth, TargetHeight);
        try
        {
            BeginDrawing();
            BeginTextureMode(target);
            ClearBackground(Color.Blank);
            Gum.GumService.Default.Draw(new Camera2D { Zoom = zoom, Target = cameraTarget });
            EndTextureMode();
            EndDrawing();
            return RaylibPixelHarness.Read(target, TargetWidth, TargetHeight);
        }
        finally
        {
            UnloadRenderTexture(target);
            Gum.GumService.Default.Root.Children!.Clear();
            Renderer.Self.Camera.X = 0;
            Renderer.Self.Camera.Y = 0;
            Renderer.Self.Camera.Zoom = 1;
        }
    }

    // One line per pixel row the letters touch, cut to the columns they touch.
    private static string GetInk(PixelGrid grid)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                if (grid[x, y].A > 0)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }
        right.ShouldBeGreaterThan(-1, "because something is drawn");
        IEnumerable<string> rows = Enumerable.Range(top, bottom - top + 1).Select(y =>
            string.Concat(Enumerable.Range(left, right - left + 1).Select(x => grid[x, y].A > 128 ? '#' : grid[x, y].A > 0 ? '+' : '.')));
        return string.Join("\n", rows);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Draw_AtFractionalZoom_KeepsTheSameInkAtEveryPositionAndCamera(string kind, float zoom)
    {
        TextRuntime text = CreateText(kind);
        string expected = GetInk(Render(text, Positions[0], zoom, CameraTargets[0]));

        foreach (Vector2 cameraTarget in CameraTargets)
        {
            foreach (Vector2 position in Positions)
            {
                string ink = GetInk(Render(text, position, zoom, cameraTarget));
                ink.ShouldBe(expected, $"text at {position}, camera at {cameraTarget}");
            }
        }
    }

    [Theory]
    [InlineData(1.1f, 14)]
    [InlineData(1.2f, 16)]
    [InlineData(1.25f, 16)]
    [InlineData(1.3f, 17)]
    [InlineData(1.4f, 18)]
    [InlineData(1.6f, 21)]
    [InlineData(1.7f, 22)]
    [InlineData(1.75f, 23)]
    [InlineData(1.8f, 23)]
    public void Draw_AtFractionalZoom_RoundsTheLetterHeightAndKeepsRunsOnOneBaseline(float zoom, int expectedRows)
    {
        // The H is 13 rows tall. The larger one before it is on the same line, so both end on the same row.
        string[] single = GetInk(Render(new TextRuntime { Text = "H" }, new Vector2(20, 20), zoom, Vector2.Zero)).Split('\n');
        string[] runs = GetInk(Render(new TextRuntime { Text = "[FontScale=2]H[/FontScale]H" }, new Vector2(20, 20), zoom, Vector2.Zero)).Split('\n');

        single.Length.ShouldBe(expectedRows);
        runs[^1][0].ShouldNotBe('.');
        runs[^1][^1].ShouldNotBe('.');
    }

    [Theory]
    [InlineData(TextPositionRoundingMode.RoundToInt, 40, 42)]
    [InlineData(TextPositionRoundingMode.Floor, 40, 41)]
    [InlineData(TextPositionRoundingMode.Ceiling, 41, 42)]
    public void Draw_AtWholeNumberZoom_SnapsToWholeCanvasUnits(TextPositionRoundingMode roundingMode, float expectedX, float expectedY)
    {
        TextPositionRoundingMode savedRoundingMode = Text.TextPositionRoundingMode;
        try
        {
            Text.TextPositionRoundingMode = roundingMode;
            foreach (string kind in new[] { "Plain", "Styled", "QuarterTurn" })
            {
                TextRuntime text = CreateText(kind);
                foreach (float zoom in new[] { 1f, 2f })
                {
                    PixelGrid expected = Render(text, new Vector2(expectedX, expectedY), zoom, Vector2.Zero);
                    PixelGrid actual = Render(text, new Vector2(40.3f, 41.6f), zoom, Vector2.Zero);

                    actual.CountDifferences(expected).ShouldBe(0, $"{kind}, zoom {zoom}");
                }
            }
        }
        finally
        {
            Text.TextPositionRoundingMode = savedRoundingMode;
        }
    }
}
