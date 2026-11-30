#pragma warning disable CS0618 // the MonoGameGum.GueDeriving shims are what SystemManagers registers in a real app
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Renderables;
using Gum.Wireframe;
using GumRuntime;
using ToolsUtilities;
using Gum.Converters;

namespace Gum.ByName.Benchmarks;

/// <summary>Per-run result; serialized as JSON by the desktop child process and the browser page.</summary>
public sealed record BenchResult(string GumConfiguration, int BuildsPerBatch, int WarmupBatches, double[] BatchMsPerBuild);

/// <summary>
/// Builds IGB4's BallGum (container + 3 circles + rectangle) by name, the way its generated
/// VisualTemplate does: a ContainerRuntime, SetGraphicalUiElement from the loaded ElementSave,
/// then a BallColorCategory state. Headless: no SystemManagers, no graphics device.
/// Shared by the desktop host and the WASM host, so both measure the same code.
/// </summary>
public static class ByNameBench
{
    private const string ResourcePrefix = "GumProject/";

    private static ElementSave _ball = null!;
    private static StateSave[] _colorStates = null!;

    /// <summary>The configuration GumCommon was built with (Release defines FULL_DIAGNOSTICS, Release_No_Diagnostics does not).</summary>
    public static string GumConfiguration =>
        typeof(GraphicalUiElement).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration ?? "?";

    public static void Setup()
    {
        // The project is embedded, so the same code loads it on desktop and in the browser.
        Assembly assembly = typeof(ByNameBench).Assembly;
        // RecursiveDir in the LogicalName keeps the OS separator, so match on normalized names.
        Dictionary<string, string> resources = assembly.GetManifestResourceNames()
            .ToDictionary(name => name.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
        FileManager.CustomGetStreamFromFile = path =>
        {
            string normalized = path.Replace('\\', '/');
            int index = normalized.LastIndexOf(ResourcePrefix, StringComparison.OrdinalIgnoreCase);
            string name = index >= 0 ? normalized.Substring(index) : normalized;
            return resources.TryGetValue(name, out string? resource)
                ? assembly.GetManifestResourceStream(resource)!
                : throw new FileNotFoundException($"Not embedded: {name} (requested {path})");
        };

        // Circles and rectangles get Apos shape renderables, as in IGB4. The shape add-on hands those out only once
        // ShapeRenderer has a graphics device; the bench has none, so it sets the flag the shape tests use.
        // Renderables are created but never drawn.
        typeof(ShapeRenderer).GetMethod("SetIsInitializedForTesting", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(ShapeRenderer.Self, new object[] { true });
        Gum.GueDeriving.AposShapeRuntime.RegisterRuntimeTypes();

        // The property hooks SystemManagers.Initialize installs (it needs a graphics device, so it is not called).
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
        GraphicalUiElement.UpdateFontFromProperties = CustomSetPropertyOnRenderable.UpdateToFontValues;
        GraphicalUiElement.ThrowExceptionsForMissingFiles = CustomSetPropertyOnRenderable.ThrowExceptionsForMissingFiles;
        GraphicalUiElement.AddRenderableToManagers = CustomSetPropertyOnRenderable.AddRenderableToManagers;
        GraphicalUiElement.RemoveRenderableFromManagers = CustomSetPropertyOnRenderable.RemoveRenderableFromManagers;

        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new MonoGameGum.GueDeriving.ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Circle", () => new MonoGameGum.GueDeriving.CircleRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Rectangle", () => new MonoGameGum.GueDeriving.RectangleRuntime(systemManagers: null));

        // The same steps GumService runs after loading a project.
        GumProjectSave project = GumProjectSave.Load("GumProject/GumProject.gumj", out GumLoadResult result)
            ?? throw new InvalidOperationException("Could not load the project: " + result.ErrorMessage);
        ObjectFinder.Self.GumProjectSave = project;
        StandardElementsManager.Self.RegisterExtendedDefaultStates();
        project.Initialize();
        // BallGum has no variable references, so GumService's reference pass before the first build is skipped.

        _ball = ObjectFinder.Self.GetRequiredElementSave("BallGum");
        _colorStates = _ball.Categories.First(item => item.Name == "BallColorCategory").States.ToArray();

        ApplyRow();
        // Fail early if the build does not produce what IGB4 gets.
        GraphicalUiElement probe = BuildOne(0);
        if (probe.Children.Count != 4)
        {
            throw new InvalidOperationException($"BallGum built {probe.Children.Count} children, expected 4");
        }
    }

    /// <summary>#8615 hybrid spike rows: 0 by-name (no Forms), 1 by-name through the registry with BallGum flagged
    /// as hot-reloaded (today's IGB4 path, Forms wrapper), 2 by-name through the registry routed to the generated
    /// constructor, 3 generated constructor directly, 4 hand-built floor.</summary>
    public static int Row { get; set; }

    public static GraphicalUiElement BuildOne(int index)
    {
        GraphicalUiElement visual;
        switch (Row)
        {
            case 1:
            case 2:
                visual = ElementSaveExtensions.CreateGueForElement(_ball);
                break;
            case 3:
                visual = new Components.BallGum().Visual;
                break;
            case 4:
                return BuildFloor(index);
            default:
                visual = new Gum.GueDeriving.ContainerRuntime();
                _ball.SetGraphicalUiElement(visual, null!);
                break;
        }
        visual.ApplyState(_colorStates[index % _colorStates.Length]);
        return visual;
    }

    public static void ApplyRow()
    {
        ElementSaveExtensions.ResetByNameBuilds();
        if (Row == 1) ElementSaveExtensions.UseByNameBuild("BallGum");
    }

    // The same objects with the same values, set by hand with layout suspended: no ElementSave, states or registry.
    private static GraphicalUiElement BuildFloor(int index)
    {
        bool wasSuspended = GraphicalUiElement.IsAllLayoutSuspended;
        GraphicalUiElement.IsAllLayoutSuspended = true;
        var root = new Gum.GueDeriving.ContainerRuntime { Width = 40, Height = 40,
            XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center, YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center };
        var circle = new Gum.GueDeriving.CircleRuntime { Width = 0, Height = 0, WidthUnits = DimensionUnitType.RelativeToParent,
            HeightUnits = DimensionUnitType.RelativeToParent, IsFilled = true, StrokeWidth = 0 };
        var outline = new Gum.GueDeriving.CircleRuntime { Width = 0, Height = 0, WidthUnits = DimensionUnitType.RelativeToParent,
            HeightUnits = DimensionUnitType.RelativeToParent, IsFilled = false, StrokeWidth = 2 };
        var highlight = new Gum.GueDeriving.RectangleRuntime { Width = 38, Height = 20, WidthUnits = DimensionUnitType.PercentageOfParent,
            HeightUnits = DimensionUnitType.PercentageOfParent, IsFilled = true, StrokeWidth = 0, Rotation = 35, CornerRadius = 5 };
        var sparkle = new Gum.GueDeriving.CircleRuntime { Width = 22, Height = 22, WidthUnits = DimensionUnitType.PercentageOfParent,
            HeightUnits = DimensionUnitType.PercentageOfParent, IsFilled = true, Visible = false };
        root.AddChild(circle);
        root.AddChild(outline);
        root.AddChild(highlight);
        root.AddChild(sparkle);
        circle.FillRed = (index & 1) == 0 ? 247 : 184;
        GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        root.UpdateLayout();
        return root;
    }

    /// <summary>Builds BallGum genuinely by name and routed, then compares every readable value-typed public property
    /// of each visual and its renderable after layout. Returns the differences.</summary>
    public static List<string> CompareRoutedWithByName()
    {
        int saved = Row;
        var diffs = new List<string>();
        for (int index = 0; index < _colorStates.Length; index++)
        {
            Row = 1; ApplyRow();
            GraphicalUiElement byName = BuildOne(index);
            Row = 2; ApplyRow();
            GraphicalUiElement routed = BuildOne(index);
            if ((byName as InteractiveGue)?.FormsControlAsObject?.GetType() != (routed as InteractiveGue)?.FormsControlAsObject?.GetType())
                diffs.Add($"Forms: {(byName as InteractiveGue)?.FormsControlAsObject?.GetType().Name} vs {(routed as InteractiveGue)?.FormsControlAsObject?.GetType().Name}");
            CompareTree(byName, routed, "BallGum", diffs);
        }
        Row = saved; ApplyRow();
        return diffs;
    }

    private static void CompareTree(GraphicalUiElement a, GraphicalUiElement b, string path, List<string> diffs)
    {
        CompareObject(a, b, path, diffs);
        CompareObject(a.RenderableComponent, b.RenderableComponent, path + ".renderable", diffs);
        if (!ReferenceEquals(a.ElementSave, b.ElementSave)) diffs.Add($"{path}.ElementSave: {a.ElementSave?.Name} vs {b.ElementSave?.Name} (not same instance)");
        if (!ReferenceEquals(a.Tag, b.Tag)) diffs.Add($"{path}.Tag: {a.Tag} vs {b.Tag} (not same instance)");
        var ac = a.Children.Cast<GraphicalUiElement>().ToList();
        var bc = b.Children.Cast<GraphicalUiElement>().ToList();
        if (ac.Count != bc.Count) { diffs.Add($"{path}.Children.Count: {ac.Count} vs {bc.Count}"); return; }
        for (int i = 0; i < ac.Count; i++) CompareTree(ac[i], bc[i], path + "." + ac[i].Name, diffs);
    }

    private static void CompareObject(object? a, object? b, string path, List<string> diffs)
    {
        if (a == null || b == null) { if (a != b) diffs.Add($"{path}: null mismatch"); return; }
        Type common = a.GetType().IsInstanceOfType(b) ? a.GetType() : b.GetType().IsInstanceOfType(a) ? b.GetType() : null!;
        if (common == null) { diffs.Add($"{path}: type {a.GetType().FullName} vs {b.GetType().FullName}"); return; }
        if (a.GetType() != b.GetType() && path.EndsWith(".renderable") == false) diffs.Add($"{path}: type {a.GetType().FullName} vs {b.GetType().FullName} (compared as {common.Name})");
        foreach (PropertyInfo property in common.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || property.GetIndexParameters().Length > 0) continue;
            Type type = property.PropertyType;
            if (!type.IsValueType && type != typeof(string)) continue;
            object? va, vb;
            try { va = property.GetValue(a); vb = property.GetValue(b); }
            catch (Exception) { continue; }
            if (!Equals(va, vb)) diffs.Add($"{path}.{property.Name}: {va} vs {vb}");
        }
    }

    /// <summary>Runs <paramref name="warmupBatches"/> unreported batches, then <paramref name="batches"/> timed ones.</summary>
    public static BenchResult Run(int batches, int buildsPerBatch, int warmupBatches)
    {
        var batchMs = new double[batches];
        GraphicalUiElement? last = null;
        for (int batch = -warmupBatches; batch < batches; batch++)
        {
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < buildsPerBatch; i++)
            {
                last = BuildOne(i);
            }
            double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (batch >= 0)
            {
                batchMs[batch] = elapsedMs / buildsPerBatch;
            }
        }
        GC.KeepAlive(last);
        return new BenchResult(GumConfiguration, buildsPerBatch, warmupBatches, batchMs);
    }

    public static string ToJson(BenchResult result) => JsonSerializer.Serialize(result);
}
