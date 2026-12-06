using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using System;
using System.Diagnostics;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Performance;

// SPIKE ONLY (plain-reference constant): prints bytes and ns per operation to a scratch file. Not an assertion test.
public class PlainReferenceConstantMeasurement : BaseTestClass
{
    private const string OutputFolder = @"C:\Users\VICPER~1\AppData\Local\Temp\claude\s\935673679307\scratchpad";

    public PlainReferenceConstantMeasurement()
    {
        StandardElementsManager.Self.Initialize();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private static ComponentSave NewPair(string name, params string[] targetRows)
    {
        ComponentSave element = new ComponentSave { Name = name, BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = element };
        element.States.Add(state);
        element.Instances.Add(new InstanceSave { Name = "Source", BaseType = "Container", ParentContainer = element });
        element.Instances.Add(new InstanceSave { Name = "Target", BaseType = "Container", ParentContainer = element });
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "Target.VariableReferences" };
        list.Value.AddRange(targetRows);
        state.VariableLists.Add(list);
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(element);
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(StandardElementsManager.Self.GetDefaultStateFor("Container")!);
        container.DefaultState!.ParentContainer = container;
        project.StandardElements.Add(container);
        ObjectFinder.Self.GumProjectSave = project;
        return element;
    }

    private static string Run(string label, Action action, int warmup, int half)
    {
        for (int i = 0; i < warmup; i++) action();
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        Stopwatch first = Stopwatch.StartNew();
        for (int i = 0; i < half; i++) action();
        first.Stop();
        Stopwatch second = Stopwatch.StartNew();
        for (int i = 0; i < half; i++) action();
        second.Stop();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        double ns1 = first.Elapsed.TotalMilliseconds * 1e6 / half;
        double ns2 = second.Elapsed.TotalMilliseconds * 1e6 / half;
        return $"{label}: {bytes / (2.0 * half):F1} B/op, halves {ns1:F0} / {ns2:F0} ns/op";
    }

    [Fact]
    public void Measure()
    {
        string tag = Environment.GetEnvironmentVariable("PLAINMARGIN_LABEL") ?? "unlabeled";
        using StreamWriter writer = new StreamWriter(Path.Combine(OutputFolder, $"plainmargin-measure-{tag}.txt"));

        foreach (string row in new[] { "Width = Source.Width", "Width = Source.Width - 50" })
        {
            ComponentSave element = NewPair("Pair", row);
            GraphicalUiElement gue = element.ToGraphicalUiElement();
            GraphicalUiElement source = gue.GetGraphicalUiElementByName("Source")!;
            GraphicalUiElement target = gue.GetGraphicalUiElementByName("Target")!;
            bool toggle = false;
            writer.WriteLine(Run($"update '{row}'", () =>
            {
                source.Width = toggle ? 100 : 200;
                toggle = !toggle;
            }, 5000, 100000));
            writer.WriteLine($"  after: Target.Width = {target.Width}");
        }

        // Load: building an element whose rows do not use the feature (graph build + creation apply).
        ComponentSave loaded = NewPair("Load", "Width = Source.Width", "Height = Source.Height", "X = Source.X",
            "Y = Source.Y", "Visible = !Source.Visible", "MinWidth = Source.Width");
        writer.WriteLine(Run("load (6 plain rows, no constant)", () => loaded.ToGraphicalUiElement(), 500, 5000));
        bool sink = false;
        writer.WriteLine(Run("NeedsExpressions(Source.Width)", () => sink ^= ElementSaveExtensions.NeedsExpressions("Source.Width"), 100000, 2000000));
        writer.WriteLine(Run("NeedsExpressions(Source.Width * 2)", () => sink ^= ElementSaveExtensions.NeedsExpressions("Source.Width * 2"), 100000, 2000000));
        // In-process A/B of an update: one row without, one with a constant, each triggered by its own source variable.
        {
            ComponentSave both = NewPair("Both", "Width = Source.Width", "Height = Source.Height - 50");
            GraphicalUiElement gue = both.ToGraphicalUiElement();
            GraphicalUiElement source = gue.GetGraphicalUiElementByName("Source")!;
            GraphicalUiElement target = gue.GetGraphicalUiElementByName("Target")!;
            bool flip = false;
            double plainTotal = 0, constantTotal = 0;
            long plainBytes = 0, constantBytes = 0;
            const int n = 20000;
            for (int round = 0; round < 6; round++)
            {
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                Stopwatch a = Stopwatch.StartNew();
                for (int i = 0; i < n; i++) { source.Width = flip ? 100 : 200; flip = !flip; }
                a.Stop();
                long b1 = GC.GetAllocatedBytesForCurrentThread();
                Stopwatch b = Stopwatch.StartNew();
                for (int i = 0; i < n; i++) { source.Height = flip ? 100 : 200; flip = !flip; }
                b.Stop();
                long b2 = GC.GetAllocatedBytesForCurrentThread();
                if (round > 0)
                {
                    plainTotal += a.Elapsed.TotalMilliseconds; constantTotal += b.Elapsed.TotalMilliseconds;
                    plainBytes += b1 - b0; constantBytes += b2 - b1;
                }
                writer.WriteLine($"  A/B update round {round}: plain {a.Elapsed.TotalMilliseconds * 1e6 / n:F0} ns, constant {b.Elapsed.TotalMilliseconds * 1e6 / n:F0} ns");
            }
            writer.WriteLine($"A/B update: plain {plainTotal * 1e6 / (5 * n):F0} ns {plainBytes / (5.0 * n):F1} B, constant {constantTotal * 1e6 / (5 * n):F0} ns {constantBytes / (5.0 * n):F1} B; Target {target.Width}x{target.Height}");
        }

        // In-process A/B, alternating rounds, against a copy of origin/main's NeedsExpressions: the machine is shared.
        foreach (string right in new[] { "Source.Width", "GraphicalUiElement.CanvasHeight", "Source.Width * 2" })
        {
            double oldTotal = 0, newTotal = 0;
            for (int round = 0; round < 6; round++)
            {
                Stopwatch a = Stopwatch.StartNew();
                for (int i = 0; i < 300000; i++) sink ^= MainNeedsExpressions(right);
                a.Stop();
                Stopwatch b = Stopwatch.StartNew();
                for (int i = 0; i < 300000; i++) sink ^= ElementSaveExtensions.NeedsExpressions(right);
                b.Stop();
                if (round > 0) { oldTotal += a.Elapsed.TotalMilliseconds; newTotal += b.Elapsed.TotalMilliseconds; }
                writer.WriteLine($"  A/B '{right}' round {round}: main {a.Elapsed.TotalMilliseconds * 1e6 / 300000:F1} ns, spike {b.Elapsed.TotalMilliseconds * 1e6 / 300000:F1} ns");
            }
            writer.WriteLine($"A/B '{right}': main {oldTotal * 1e6 / 1500000:F1} ns, spike {newTotal * 1e6 / 1500000:F1} ns");
        }
        writer.WriteLine($"  sink {sink}");
    }

    private static bool MainNeedsExpressions(string right)
    {
        int index = 0;
        while (index < right.Length && (right[index] == '!' || char.IsWhiteSpace(right[index])))
        {
            index++;
        }
        return !MainIsPlainPath(index == 0 ? right : right.Substring(index));
    }

    private static bool MainIsPlainPath(string right)
    {
        if (right.Length == 0 || !(char.IsLetter(right[0]) || right[0] == '_'))
        {
            return false;
        }
        for (int i = 1; i < right.Length; i++)
        {
            char c = right[i];
            if (!(char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '/' || c == ':'))
            {
                return false;
            }
        }
        return true;
    }
}
