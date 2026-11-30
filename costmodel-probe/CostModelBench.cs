using System.Diagnostics;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Microsoft.Xna.Framework;

namespace GumSetPropertyRepro;

/// <summary>
/// Issue #8615 cost model. Mode from env COSTMODEL: "bench" (default) = floor + base build + allocations,
/// "trace" = builds in a loop for COSTMODEL_SECONDS (default 12) for a sampling profiler.
/// </summary>
public sealed class CostModelBench
{
    private readonly Action<string> _out;
    public CostModelBench(Action<string> output) => _out = output;
    private void Line(string s) => _out("[cm] " + s);
    private static double Us(long ticks) => ticks * 1_000_000.0 / Stopwatch.Frequency;

    public static Func<object>? Prototype; // set by a probe build to compare against the base build

    static object BuildBase(int i) => new BallGum { BallColorCategoryState = (BallGum.BallColorCategory)(i % 5) };

    public void Run()
    {
        string mode = Environment.GetEnvironmentVariable("COSTMODEL") ?? (OperatingSystem.IsBrowser() ? "plan" : "bench");
        bool web = OperatingSystem.IsBrowser();
        for (int i = 0; i < 50; i++) { BuildBase(i); Floor(); }

        if (CostProbe.Count)
        {
            CostProbe.Reset();
            const int nb = 100;
            for (int i = 0; i < nb; i++) BuildBase(i);
            Line($"per build: SetProperty {CostProbe.SetPropertyCalls / (double)nb} (plain {CostProbe.SetPropertyPlain / (double)nb}, dotted {CostProbe.SetPropertyDotted / (double)nb}, plain no-change {CostProbe.SetPropertyNoChange / (double)nb}, plain unreadable {CostProbe.SetPropertyUnreadable / (double)nb}); GetReferenceAudience {CostProbe.RefAudienceCalls / (double)nb}; UpdateLayout(full entry) {CostProbe.UpdateLayoutCalls / (double)nb}; ApplyState {CostProbe.ApplyStateCalls / (double)nb}; AddStates {CostProbe.AddStatesCalls / (double)nb}; ObjectFinder.GetElementSave {CostProbe.GetElementSaveCalls / (double)nb}");
            foreach (var kv in CostProbe.ChangeByName.OrderBy(k => k.Key)) Line($"  CHANGE {kv.Key} x{kv.Value / (double)nb}");
            foreach (var kv in CostProbe.NoChangeByName.OrderBy(k => k.Key)) Line($"  same   {kv.Key} x{kv.Value / (double)nb}");
            foreach (var kv in CostProbe.Unreadable.OrderBy(k => k.Key)) Line($"  unread {kv.Key} x{kv.Value / (double)nb}");
            return;
        }
        if (mode == "plan")
        {
            var pS = new PlanPrototype("BallGum", addStates: true);
            var pN = new PlanPrototype("BallGum", addStates: false);
            var pA = new PlanPrototype("BallGum", addStates: false, all: true);
            Line($"plan A (no skipping): {pA.TotalAssigns} assignments ({pA.TypedAssigns} typed, rest SetProperty)");
            pA.Verify(Line, typed: true); Line($"verify plan A: {pA.CheckedVariables} values checked, {pA.Mismatches} mismatches");
            Line($"plan: {pS.TotalAssigns} assignments differ from constructors ({pS.TypedAssigns} have a typed setter)");
            pS.Verify(Line, typed: false); Line($"verify SetProperty plan: {pS.CheckedVariables} values checked, {pS.Mismatches} mismatches");
            pN.Verify(Line, typed: true); Line($"verify typed plan, no states: {pN.CheckedVariables} values checked, {pN.Mismatches} mismatches");
            for (int i = 0; i < 50; i++) { pS.Build(false); pN.Build(true); }
            int nb = web ? 400 : 4000;
            for (int round = 0; round < 2; round++)
            {
                Measure($"r{round} base by-name build (incl. category set)", nb, i => BuildBase(i));
                Measure($"r{round} P1 plan, SetProperty, states copied, + category", nb, i => { var r = pS.Build(false); ((BallGum)r.FormsControlAsObject!).BallColorCategoryState = (BallGum.BallColorCategory)(i % 5); return r; });
                Measure($"r{round} P2 plan, typed setters, states copied, + category", nb, i => { var r = pS.Build(true); ((BallGum)r.FormsControlAsObject!).BallColorCategoryState = (BallGum.BallColorCategory)(i % 5); return r; });
                Measure($"r{round} P3 plan, typed, no state copy, + category", nb, i => { var r = pN.Build(true); ((BallGum)r.FormsControlAsObject!).BallColorCategoryState = (BallGum.BallColorCategory)(i % 5); return r; });
                Measure($"r{round} P3 without Forms wrap/category", nb, i => pN.Build(true, wrapForms: false));
                Measure($"r{round} A all sets, typed where available, + category", nb, i => { var r = pA.Build(true); ((BallGum)r.FormsControlAsObject!).BallColorCategoryState = (BallGum.BallColorCategory)(i % 5); return r; });
                Measure($"r{round} A all sets, without Forms/category", nb, i => pA.Build(true, wrapForms: false));
                Measure($"r{round} P3 + Forms wrap, no category", nb, i => pN.Build(true));
                Measure($"r{round} floor suspended", nb, i => FloorSuspended());
                var keep = pN.Build(true); var bg = (BallGum)keep.FormsControlAsObject!;
                Measure($"r{round} category set alone on a built BallGum", nb, i => { bg.BallColorCategoryState = (BallGum.BallColorCategory)(i % 5); return bg; });
            }
            return;
        }
        if (mode == "trace")
        {
            double secs = double.TryParse(Environment.GetEnvironmentVariable("COSTMODEL_SECONDS"), out var s) ? s : 12;
            var sw = Stopwatch.StartNew(); long n = 0;
            while (sw.Elapsed.TotalSeconds < secs) { for (int i = 0; i < 100; i++) BuildBase(i); n += 100; }
            Line($"trace: {n} builds in {sw.Elapsed.TotalSeconds:0.0}s = {sw.Elapsed.TotalMilliseconds * 1000 / n:0.0} us/build");
            return;
        }

        int builds = web ? 400 : 4000;
        for (int round = 0; round < 2; round++)
        {
            Measure($"r{round} base by-name build (incl. category set)", builds, i => BuildBase(i));
            Measure($"r{round} base by-name build, no category set", builds, i => new BallGum());
            Measure($"r{round} floor: raw ctors + typed sets + AddChild", builds, i => Floor());
            Measure($"r{round} floor, all-layout suspended + 1 UpdateLayout", builds, i => FloorSuspended());
            Measure($"r{round} new ContainerRuntime()", builds, i => new ContainerRuntime());
            Measure($"r{round} new CircleRuntime()", builds, i => new CircleRuntime());
            Measure($"r{round} new RectangleRuntime()", builds, i => new RectangleRuntime());
            Measure($"r{round} new GraphicalUiElement()", builds, i => new GraphicalUiElement());
            Measure($"r{round} new CircleRuntime(false)", builds, i => new CircleRuntime(false));
            if (Prototype != null) Measure($"r{round} PROTOTYPE", builds, i => Prototype());
        }
    }

    private void Measure(string name, int n, Func<int, object> f)
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long b0 = GC.GetAllocatedBytesForCurrentThread();
        long t0 = Stopwatch.GetTimestamp();
        for (int i = 0; i < n; i++) f(i);
        long t = Stopwatch.GetTimestamp() - t0;
        long b = GC.GetAllocatedBytesForCurrentThread() - b0;
        Line($"{name}: {Us(t) / n:0.00} us, {b / (double)n:0} B/call");
    }

    // The cheapest code that produces BallGum's visual (Pink): raw constructors, typed setters for the
    // values that differ from what each constructor sets, parent attached.
    public static ContainerRuntime Floor()
    {
        var root = new ContainerRuntime();
        root.Width = 40; root.Height = 40;
        root.XOrigin = RenderingLibrary.Graphics.HorizontalAlignment.Center;
        root.YOrigin = RenderingLibrary.Graphics.VerticalAlignment.Center;
        AddFullCircle(root, "Circle", filled: true).FillColor = new Color(255, 140, 180); // Pink-ish (category values)
        var outline = AddFullCircle(root, "Outline", filled: false);
        outline.StrokeWidth = 2; outline.StrokeColor = new Color(20, 16, 40, 110);
        var hl = new RectangleRuntime();
        hl.Name = "Highlight";
        hl.IsFilled = true; hl.StrokeWidth = 0; hl.CornerRadius = 5; hl.Rotation = 35;
        hl.FillColor = new Color(255, 255, 255, 170);
        hl.WidthUnits = DimensionUnitType.PercentageOfParent; hl.Width = 38;
        hl.HeightUnits = DimensionUnitType.PercentageOfParent; hl.Height = 20;
        hl.XUnits = GeneralUnitType.Percentage; hl.X = 36; hl.YUnits = GeneralUnitType.Percentage; hl.Y = 30;
        hl.XOrigin = RenderingLibrary.Graphics.HorizontalAlignment.Center; hl.YOrigin = RenderingLibrary.Graphics.VerticalAlignment.Center;
        root.AddChild(hl);
        var sp = new CircleRuntime();
        sp.Name = "Sparkle";
        sp.IsFilled = true; sp.StrokeWidth = 0; sp.Visible = false;
        sp.WidthUnits = DimensionUnitType.PercentageOfParent; sp.Width = 22;
        sp.HeightUnits = DimensionUnitType.PercentageOfParent; sp.Height = 22;
        sp.XUnits = GeneralUnitType.Percentage; sp.X = 30; sp.YUnits = GeneralUnitType.Percentage; sp.Y = 26;
        sp.XOrigin = RenderingLibrary.Graphics.HorizontalAlignment.Center; sp.YOrigin = RenderingLibrary.Graphics.VerticalAlignment.Center;
        root.AddChild(sp);
        return root;
    }

    static CircleRuntime AddFullCircle(ContainerRuntime root, string name, bool filled)
    {
        var c = new CircleRuntime();
        c.Name = name;
        c.IsFilled = filled; c.StrokeWidth = 0;
        c.WidthUnits = DimensionUnitType.RelativeToParent; c.Width = 0;
        c.HeightUnits = DimensionUnitType.RelativeToParent; c.Height = 0;
        c.XUnits = GeneralUnitType.PixelsFromMiddle; c.YUnits = GeneralUnitType.PixelsFromMiddle;
        c.XOrigin = RenderingLibrary.Graphics.HorizontalAlignment.Center; c.YOrigin = RenderingLibrary.Graphics.VerticalAlignment.Center;
        root.AddChild(c);
        return c;
    }

    public static ContainerRuntime FloorSuspended()
    {
        GraphicalUiElement.IsAllLayoutSuspended = true;
        var r = Floor();
        GraphicalUiElement.IsAllLayoutSuspended = false;
        r.UpdateLayout();
        return r;
    }
}
