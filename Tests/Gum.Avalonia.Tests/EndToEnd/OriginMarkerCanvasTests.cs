using Avalonia;
using Gum.DataTypes;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;
using System.Text;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The X drawn at a selected instance's origin has two arms of the same thickness (#8690): each
/// row below and above the center shows two runs of the X color, equally wide and mirrored about
/// one vertical axis, and the arms cross on the pixel where the red and green offset lines meet, at
/// any sub-pixel position, canvas zoom, display scale and offset-line direction.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class OriginMarkerCanvasTests
{
    [Theory]
    [InlineData(300f, 300f, 100, 1)]
    [InlineData(300.3f, 300.6f, 100, 1)]
    [InlineData(300.5f, 300.5f, 100, 1)]
    [InlineData(300.3f, 300.6f, 200, 1)]
    [InlineData(300.3f, 300.6f, 300, 1)]
    [InlineData(300.3f, 300.6f, 50, 1)]
    [InlineData(301f, 301f, 33, 1)]
    [InlineData(300.3f, 300.6f, 100, 2)]
    [InlineData(-200.3f, -200.6f, 100, 1)]
    [InlineData(-200.5f, -200.5f, 200, 2)]
    public void OriginX_BothArmsCoverMirroredPixels(float x, float y, int percentZoom, int displayScale)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            InstanceSave box = canvas.AddInstance(button, "Box", "Rectangle", x: x, y: y, width: 100, height: 100);
            button.DefaultState!.SetValue("Box.XOrigin", HorizontalAlignment.Center, "HorizontalAlignment");
            button.DefaultState!.SetValue("Box.YOrigin", VerticalAlignment.Center, "VerticalAlignment");
            canvas.Wireframe.RefreshAll(forceLayout: true);
            canvas.Tree.Click(canvas.Tree.NodeFor(box));
            canvas.Canvas.DisplayScaleOverride = displayScale;
            try
            {
                canvas.Editor.PercentZoom = percentZoom;
                canvas.CenterCameraOn(x, y);
                canvas.Frame();

                System.Drawing.Color xColor = Renderer.Self.Layers
                    .SelectMany(layer => layer.Renderables)
                    .OfType<Line>()
                    .First(line => line.Name == "Resize Handle X Line 1" && line.Visible)
                    .Color;

                Point center = canvas.WindowPointOf(x, y);
                // The arms reach 7.5 device-independent pixels from the center; a little more
                // keeps the box's own outline and handles out of the read.
                int radius = (int)Math.Ceiling(7.5 * displayScale) + 2;
                Point topLeft = new Point(Math.Floor(center.X) - radius, Math.Floor(center.Y) - radius);
                global::Avalonia.Media.Color[,] pixels = canvas.PixelsIn(topLeft, radius * 2 + 1, radius * 2 + 1);
                bool IsLit(int px, int py)
                {
                    global::Avalonia.Media.Color color = pixels[px, py];
                    return color.R == xColor.R && color.G == xColor.G && color.B == xColor.B;
                }

                string diagnostics = $"x {x} y {y} zoom {percentZoom}% scale {displayScale}, center in window ({center.X}, {center.Y})\n" +
                    Draw(pixels, IsLit);

                int size = radius * 2 + 1;
                int rowsWithTwoRuns = 0;
                int? mirrorSum = null;
                List<(int Row, int LeftRunSum)> armRows = new List<(int Row, int LeftRunSum)>();
                for (int py = 0; py < size; py++)
                {
                    // The red and green offset lines end at the center and draw over the arms there.
                    if (Math.Abs(py - radius) <= 3 * displayScale)
                    {
                        continue;
                    }
                    List<(int Start, int End)> runs = new List<(int Start, int End)>();
                    for (int px = 0; px < size; px++)
                    {
                        if (!IsLit(px, py))
                        {
                            continue;
                        }
                        if (runs.Count > 0 && runs[^1].End == px - 1)
                        {
                            runs[^1] = (runs[^1].Start, px);
                        }
                        else
                        {
                            runs.Add((px, px));
                        }
                    }
                    if (runs.Count != 2)
                    {
                        continue;
                    }
                    rowsWithTwoRuns++;
                    armRows.Add((py, runs[0].Start + runs[0].End));
                    (runs[0].End - runs[0].Start).ShouldBe(runs[1].End - runs[1].Start,
                        $"row {py}: the arms are {runs[0].End - runs[0].Start + 1} and {runs[1].End - runs[1].Start + 1} pixels wide\n" + diagnostics);
                    int sum = runs[0].Start + runs[1].End;
                    mirrorSum ??= sum;
                    sum.ShouldBe(mirrorSum.Value, $"row {py}: the arms are not mirrored about the same axis as the rows above\n" + diagnostics);
                }
                rowsWithTwoRuns.ShouldBeGreaterThanOrEqualTo(8, diagnostics);

                // The arms cross on the pixel where the green (vertical) and red (horizontal)
                // offset lines meet. The crossing is covered by those lines, so it is found from
                // the arms: the mirror axis gives its column, and each row's left arm its row.
                int crossingColumn = mirrorSum!.Value / 2;
                List<int> crossingRows = armRows
                    .Select(row => row.Row < radius
                        ? row.Row + crossingColumn - row.LeftRunSum / 2
                        : row.Row - crossingColumn + row.LeftRunSum / 2)
                    .Distinct()
                    .ToList();
                List<int> greenColumns = new List<int>();
                List<int> redRows = new List<int>();
                for (int py = 0; py < size; py++)
                {
                    for (int px = 0; px < size; px++)
                    {
                        global::Avalonia.Media.Color color = pixels[px, py];
                        if (color.R == 0 && color.G == 128 && color.B == 0 && Math.Abs(py - radius) > 3 * displayScale)
                        {
                            greenColumns.Add(px);
                        }
                        if (color.R == 255 && color.G == 0 && color.B == 0 && Math.Abs(px - radius) > 3 * displayScale)
                        {
                            redRows.Add(py);
                        }
                    }
                }
                string where = $"X crosses at column {crossingColumn}, rows {string.Join(", ", crossingRows)}; " +
                    $"green columns {string.Join(", ", greenColumns.Distinct())}; red rows {string.Join(", ", redRows.Distinct())}\n" + diagnostics;
                crossingRows.Count.ShouldBe(1, where);
                greenColumns.ShouldContain(crossingColumn, where);
                redRows.ShouldContain(crossingRows[0], where);
                // The X draws in front of the offset lines, so its crossing shows its own color.
                IsLit(crossingColumn, crossingRows[0]).ShouldBeTrue($"the crossing pixel is {pixels[crossingColumn, crossingRows[0]]}; " + where);
            }
            finally
            {
                canvas.Canvas.DisplayScaleOverride = null;
                canvas.ResetCamera();
                canvas.Frame();
            }
        });
    }

    private static string Draw(global::Avalonia.Media.Color[,] pixels, Func<int, int, bool> isLit)
    {
        StringBuilder builder = new StringBuilder();
        for (int y = 0; y < pixels.GetLength(1); y++)
        {
            for (int x = 0; x < pixels.GetLength(0); x++)
            {
                builder.Append(isLit(x, y) ? '#' : '.');
            }
            builder.Append('\n');
        }
        return builder.ToString();
    }
}
