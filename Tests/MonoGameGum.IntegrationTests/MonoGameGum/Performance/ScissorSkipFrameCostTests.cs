using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Performance;

/// <summary>
/// #8673 spike measurement: CPU time of <c>GumService.Draw</c> per frame with the skip-unneeded-scissor
/// check on and off. Runs only when GUM_8673_MEASURE_OUT names a file to write the table to; meant for a
/// Release build.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class ScissorSkipFrameCostTests : BaseTestClass
{
    private const int FramesPerRun = 400;
    private const int BlocksPerVariant = 10;

    [Fact]
    public void MeasureFrameCost()
    {
        string? outPath = Environment.GetEnvironmentVariable("GUM_8673_MEASURE_OUT");
        Assert.SkipWhen(string.IsNullOrEmpty(outPath), "Set GUM_8673_MEASURE_OUT to run the #8673 measurement.");

        using MinimalGame game = new();
        game.RunOneFrame();
        int previousMargin = SystemManagers.Default.Renderer.OffscreenCullMarginInPixels;
        StringBuilder table = new();
        table.AppendLine("| Scenario | Margin | Skip off (baseline), ms | Skip on, ms | Difference, ms | Difference, % | Faster/Slower | Begins off -> on | Halves off / on, ms |");
        table.AppendLine("|---|---|---|---|---|---|---|---|---|");
        try
        {
            Measure(table, "1000 children, all inside", 15, () => BuildClips(1, 1000, lastInMargin: false));
            Measure(table, "1000 children, last in margin (kept)", 15, () => BuildClips(1, 1000, lastInMargin: true));
            Measure(table, "5 children, last in margin (kept)", 15, () => BuildClips(1, 5, lastInMargin: true));
            Measure(table, "100 containers x 3, all inside", 15, () => BuildClips(100, 3, lastInMargin: false));
            Measure(table, "100 containers x 3, last in margin (kept)", 15, () => BuildClips(100, 3, lastInMargin: true));
            Measure(table, "V3 screen as-is", 15, () => V3FormsScreen(boundsListBox: false));
            Measure(table, "V3 screen, ListBox Bounds", 0, () => V3FormsScreen(boundsListBox: true));
        }
        finally
        {
            SystemManagers.Default.Renderer.OffscreenCullMarginInPixels = previousMargin;
            HierarchicalOrderer.SkipUnneededScissor = true;
        }
        File.WriteAllText(outPath!, table.ToString());
    }

    private static void Measure(StringBuilder table, string name, int margin, Func<ContainerRuntime> build)
    {
        SystemManagers.Default.Renderer.OffscreenCullMarginInPixels = margin;
        ContainerRuntime root = build();
        global::Gum.GumService.Default.Root.UpdateLayout();
        try
        {
            // Warm both paths, then alternate short blocks so drift lands on both, and take the median
            // block of each half so a GC or scheduler hiccup in one block does not move the result.
            RunFrames(false, 60);
            RunFrames(true, 60);
            List<double> offBlocks = new();
            List<double> onBlocks = new();
            int offBegins = 0;
            int onBegins = 0;
            for (int block = 0; block < BlocksPerVariant; block++)
            {
                offBlocks.Add(RunFrames(false, FramesPerRun / BlocksPerVariant));
                offBegins = SystemManagers.Default.Renderer.GetDrawStateSummary().BeginCount;
                onBlocks.Add(RunFrames(true, FramesPerRun / BlocksPerVariant));
                onBegins = SystemManagers.Default.Renderer.GetDrawStateSummary().BeginCount;
            }
            int half = BlocksPerVariant / 2;
            double off1 = Median(offBlocks.GetRange(0, half));
            double off2 = Median(offBlocks.GetRange(half, half));
            double on1 = Median(onBlocks.GetRange(0, half));
            double on2 = Median(onBlocks.GetRange(half, half));
            double off = Median(offBlocks);
            double on = Median(onBlocks);
            double diff = (on - off) / 1000;
            double percent = (on - off) / off * 100;
            string verdict = Math.Abs(percent) < 3 ? "Same (within noise)" : percent < 0 ? "Faster" : "Slower";
            table.AppendLine($"| {name} | {margin} | {off / 1000:F3} | {on / 1000:F3} | {diff:+0.000;-0.000} | {percent:+0.0;-0.0}% | {verdict} | {offBegins} -> {onBegins} | {off1 / 1000:F3}/{off2 / 1000:F3} ; {on1 / 1000:F3}/{on2 / 1000:F3} |");
        }
        finally
        {
            root.RemoveFromRoot();
            HierarchicalOrderer.SkipUnneededScissor = true;
        }
    }

    private static double Median(List<double> values)
    {
        List<double> sorted = new(values);
        sorted.Sort();
        int middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    // Microseconds per frame of GumService.Draw, CPU side.
    private static double RunFrames(bool skip, int frames)
    {
        HierarchicalOrderer.SkipUnneededScissor = skip;
        Stopwatch stopwatch = Stopwatch.StartNew();
        for (int i = 0; i < frames; i++)
        {
            global::Gum.GumService.Default.Draw();
        }
        stopwatch.Stop();
        return stopwatch.Elapsed.TotalMilliseconds * 1000 / frames;
    }

    // Containers in a row, each with a rectangle drawn before and after it so a scissor breaks a batch.
    private static ContainerRuntime BuildClips(int containerCount, int childrenPerContainer, bool lastInMargin)
    {
        ContainerRuntime root = new();
        root.Width = 800;
        root.Height = 480;
        root.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        root.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        int columns = containerCount == 1 ? 1 : 20;
        float size = containerCount == 1 ? 300 : 38;
        for (int c = 0; c < containerCount; c++)
        {
            float x = 10 + (c % columns) * (size + 2);
            float y = 10 + (c / columns) * (size + 2);
            root.AddChild(Rectangle(x, y, 2, 2));
            ContainerRuntime clip = new();
            clip.X = x;
            clip.Y = y;
            clip.Width = size;
            clip.Height = size;
            clip.ClipsChildren = true;
            root.AddChild(clip);
            for (int i = 0; i < childrenPerContainer; i++)
            {
                bool inMargin = lastInMargin && i == childrenPerContainer - 1;
                float offset = inMargin ? 1 : 16;
                clip.AddChild(Rectangle(offset, offset, 4, 4));
            }
            root.AddChild(Rectangle(x + 1, y + 1, 2, 2));
        }
        root.AddToRoot();
        return root;
    }

    private static ColoredRectangleRuntime Rectangle(float x, float y, float width, float height)
    {
        ColoredRectangleRuntime rectangle = new();
        rectangle.X = x;
        rectangle.Y = y;
        rectangle.Width = width;
        rectangle.Height = height;
        return rectangle;
    }

    private static ContainerRuntime V3FormsScreen(bool boundsListBox)
    {
        StackPanel panel = new();
        panel.Spacing = 4;
        panel.Visual.X = 10;
        panel.Visual.Y = 10;
        panel.AddChild(new Label { Text = "Settings" });
        panel.AddChild(new Button { Text = "OK" });
        panel.AddChild(new Button { Text = "Cancel" });
        panel.AddChild(new CheckBox { Text = "Fullscreen" });
        panel.AddChild(new RadioButton { Text = "Easy" });
        panel.AddChild(new RadioButton { Text = "Hard" });
        panel.AddChild(new Slider { Minimum = 0, Maximum = 100, Value = 40 });
        panel.AddChild(new TextBox { Text = "Player" });
        ComboBox comboBox = new();
        comboBox.Items.Add("Low");
        comboBox.Items.Add("High");
        panel.AddChild(comboBox);
        ListBox listBox = new();
        for (int i = 0; i < 8; i++)
        {
            listBox.Items.Add("Item " + i);
        }
        panel.AddChild(listBox);
        if (boundsListBox)
        {
            ((ContainerRuntime)listBox.ClipContainer).ClipMode = ClipMode.Bounds;
        }

        ContainerRuntime screen = new();
        screen.AddChild(panel.Visual);
        screen.AddToRoot();
        return screen;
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
