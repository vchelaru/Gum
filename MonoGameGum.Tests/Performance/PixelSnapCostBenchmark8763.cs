using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using Xunit;
using Xunit.Abstractions;

namespace MonoGameGum.Tests.Performance;

// MEASURE #8763: throwaway benchmark for the cached SnapLayoutToWholePixels design. Compiles on main
// too (the property is reached by reflection, a no-op when it does not exist).
public class PixelSnapCostBenchmark8763 : BaseTestClass
{
    const int Warmup = 50;
    const int Measured = 1000;

    readonly ITestOutputHelper _output;
    readonly List<string> _lines = new();
    static readonly Action<GraphicalUiElement, bool?>? SetSnap = CreateSetter();

    public PixelSnapCostBenchmark8763(ITestOutputHelper output) => _output = output;

    static Action<GraphicalUiElement, bool?>? CreateSetter()
    {
        var setter = typeof(GraphicalUiElement).GetProperty("SnapLayoutToWholePixels")?.GetSetMethod();
        return setter == null ? null :
            (Action<GraphicalUiElement, bool?>)Delegate.CreateDelegate(typeof(Action<GraphicalUiElement, bool?>), setter);
    }

    // 1 root + 10 panels + 100 items + 400 leaves = 511 elements. Each panel is 51 elements.
    static (ContainerRuntime Root, List<ContainerRuntime> Panels, int Count) BuildTree()
    {
        int count = 1;
        ContainerRuntime root = new();
        root.Width = 1001; root.WidthUnits = DimensionUnitType.Absolute;
        root.Height = 0; root.HeightUnits = DimensionUnitType.RelativeToChildren;
        root.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        root.StackSpacing = 3;
        List<ContainerRuntime> panels = new();
        for (int p = 0; p < 10; p++)
        {
            ContainerRuntime panel = new();
            panel.Width = 100; panel.WidthUnits = DimensionUnitType.PercentageOfParent;
            panel.Height = 0; panel.HeightUnits = DimensionUnitType.RelativeToChildren;
            panel.ChildrenLayout = ChildrenLayout.LeftToRightStack;
            root.AddChild(panel); count++;
            panels.Add(panel);
            for (int i = 0; i < 10; i++)
            {
                ContainerRuntime item = new();
                item.Width = 9.7f; item.WidthUnits = DimensionUnitType.PercentageOfParent;
                item.Height = 0; item.HeightUnits = DimensionUnitType.RelativeToChildren;
                item.ChildrenLayout = ChildrenLayout.TopToBottomStack;
                item.StackSpacing = 1.5f;
                panel.AddChild(item); count++;
                for (int l = 0; l < 4; l++)
                {
                    ContainerRuntime leaf = new();
                    leaf.Width = -3; leaf.WidthUnits = DimensionUnitType.RelativeToParent;
                    leaf.X = 0; leaf.XUnits = GeneralUnitType.PixelsFromMiddle;
                    leaf.XOrigin = RenderingLibrary.Graphics.HorizontalAlignment.Center;
                    leaf.Height = 20.3f; leaf.HeightUnits = DimensionUnitType.Absolute;
                    item.AddChild(leaf); count++;
                }
            }
        }
        return (root, panels, count);
    }

    void Report(string name, Action<int> body)
    {
        for (int i = 0; i < Warmup; i++) body(i);
        AllocationMeasurer.Drain();
        long[] ticks = new long[Measured];
        long before = AllocationMeasurer.ThreadBytes;
        for (int i = 0; i < Measured; i++)
        {
            long t0 = Stopwatch.GetTimestamp();
            body(i);
            ticks[i] = Stopwatch.GetTimestamp() - t0;
        }
        long bytes = AllocationMeasurer.ThreadBytes - before;
        double Median(long[] a, int start, int len)
        {
            var copy = new long[len];
            Array.Copy(a, start, copy, 0, len);
            Array.Sort(copy);
            return copy[len / 2] * 1e9 / Stopwatch.Frequency;
        }
        var sorted = (long[])ticks.Clone();
        Array.Sort(sorted);
        double p10 = sorted[Measured / 10] * 1e9 / Stopwatch.Frequency;
        double all = Median(ticks, 0, Measured);
        double h1 = Median(ticks, 0, Measured / 2);
        double h2 = Median(ticks, Measured / 2, Measured / 2);
        Log($"{name}\tp10_ns={p10:F0}\tmedian_ns={all:F0}\thalf1={h1:F0}\thalf2={h2:F0}\thalfDiff={(Math.Abs(h1 - h2) / Math.Min(h1, h2) * 100):F1}%\tbytes/op={(double)bytes / Measured:F1}");
    }

    void Log(string line)
    {
        _lines.Add(line);
        _output.WriteLine(line);
    }

    [Fact]
    public void Measure()
    {
        string variant = Environment.GetEnvironmentVariable("GUM8763_VARIANT") ?? "unknown";
        Log($"variant={variant} hasProperty={SetSnap != null}");

        // Instance size of the runtime type used here.
        AllocationMeasurer.Drain();
        long b0 = AllocationMeasurer.ThreadBytes;
        for (int i = 0; i < 1000; i++) RuntimeHelpers.GetUninitializedObject(typeof(ContainerRuntime));
        Log($"ContainerRuntime instance bytes={(AllocationMeasurer.ThreadBytes - b0) / 1000.0:F1}");

        var (root, panels, count) = BuildTree();
        Log($"elements={count}");
        root.UpdateLayout();

        Report("(1) layout, snap unset", _ => root.UpdateLayout());

        // Reparent a 51-element panel between the root and a detached holder. Includes the layout the
        // Parent setter runs. With root snap set to true the resolved value flips on every move.
        ContainerRuntime holder = new();
        holder.Width = 1001; holder.Height = 400;
        holder.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        var moving = panels[9];
        Report("(3) reparent 51 elems, snap unset (incl. layout)", i => moving.Parent = (i & 1) == 0 ? holder : root);
        GraphicalUiElement.IsAllLayoutSuspended = true;
        Report("(3) reparent 51 elems, snap unset, all layout suspended", i => moving.Parent = (i & 1) == 0 ? holder : root);
        GraphicalUiElement.IsAllLayoutSuspended = false;
        moving.Parent = root;
        root.UpdateLayout();

        if (SetSnap != null)
        {
            SetSnap(root, false);
            Report("(2) layout, root=false", _ => root.UpdateLayout());
            SetSnap(root, true);
            Report("(2) layout, root=true", _ => root.UpdateLayout());
            Log($"sample leaf AbsoluteWidth with snap={panels[0].Children[0].Children[0].AbsoluteWidth}");
            SetSnap(root, null);
            root.UpdateLayout();
            Log($"sample leaf AbsoluteWidth no snap={panels[0].Children[0].Children[0].AbsoluteWidth}");

            // Each set flips the resolved value, so it walks all elements. No layout inside.
            Report("(3) set root true/false (no layout)", i => SetSnap(root, (i & 1) == 0));
            SetSnap(root, true);
            Report("(3) reparent 51 elems, root=true (incl. layout)", i => moving.Parent = (i & 1) == 0 ? holder : root);
            GraphicalUiElement.IsAllLayoutSuspended = true;
            Report("(3) reparent 51 elems, root=true, all layout suspended", i => moving.Parent = (i & 1) == 0 ? holder : root);
            GraphicalUiElement.IsAllLayoutSuspended = false;
            moving.Parent = holder;
            bool offAtHolder = moving.Children[0].Children[0].EffectiveSnapLayoutToWholePixelsReflect() == false;
            moving.Parent = root;
            bool onAtRoot = moving.Children[0].Children[0].EffectiveSnapLayoutToWholePixelsReflect() == true;
            Log($"reparent updates cache: offAtHolder={offAtHolder} onAtRoot={onAtRoot}");
        }

        string? outFile = Environment.GetEnvironmentVariable("GUM8763_OUT");
        if (outFile != null)
        {
            File.AppendAllLines(outFile, _lines);
        }
    }
}

static class SnapReflectExtensions8763
{
    public static bool? EffectiveSnapLayoutToWholePixelsReflect(this GraphicalUiElement gue) =>
        (bool?)typeof(GraphicalUiElement).GetProperty("EffectiveSnapLayoutToWholePixels")?.GetValue(gue);
}
