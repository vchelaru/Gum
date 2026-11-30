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

namespace Gum.ByName.Benchmarks;

/// <summary>One way of building BallGum: per-batch time and the bytes each build allocates.</summary>
public sealed record RowResult(string Name, double[] BatchMsPerBuild, double BytesPerBuild);

/// <summary>Per-run result; serialized as JSON by the desktop child process and the browser page.</summary>
public sealed record BenchResult(string GumConfiguration, int BuildsPerBatch, int WarmupBatches, RowResult[] Rows);

/// <summary>
/// Builds IGB4's BallGum (container + 3 circles + rectangle) three ways, each followed by a BallColorCategory state:
/// by-name (SetGraphicalUiElement from the loaded ElementSave, as the FindByName VisualTemplate does),
/// generated (the FullyInCode class gumcli writes into Generated/) and floor (the same visuals set by hand).
/// Headless: no SystemManagers, no graphics device.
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

    public static readonly (string Name, Func<int, GraphicalUiElement> Build)[] Rows =
    {
        ("by-name", BuildByName),
        ("generated", BuildGenerated),
        ("floor", BuildFloor),
    };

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

        // Fail early if a build does not produce what IGB4 gets.
        foreach ((string name, Func<int, GraphicalUiElement> build) in Rows)
        {
            GraphicalUiElement probe = build(0);
            if (probe.Children.Count != 4)
            {
                throw new InvalidOperationException($"{name} built {probe.Children.Count} children, expected 4");
            }
        }
    }

    public static GraphicalUiElement BuildByName(int index)
    {
        // The VisualTemplate constructs its root with layout suspended (#8615).
        Gum.GueDeriving.ContainerRuntime visual;
        GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            visual = new Gum.GueDeriving.ContainerRuntime();
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }
        _ball.SetGraphicalUiElement(visual, null!);
        visual.ApplyState(_colorStates[index % _colorStates.Length]);
        return visual;
    }

    /// <summary>The FullyInCode class, called as a game calls it. Includes the Forms wrapper, which the other rows do not build.</summary>
    public static GraphicalUiElement BuildGenerated(int index)
    {
        var ball = new BenchGenerated.Components.BallGum();
        ball.BallColorCategoryState = (BenchGenerated.Components.BallGum.BallColorCategory)(index % 5);
        return ball.Visual;
    }

    // BallColorCategory's Circle fill colors, in the category's order.
    private static readonly (int Red, int Green, int Blue)[] FloorColors =
    {
        (247, 182, 200), (184, 38, 74), (91, 192, 248), (255, 154, 61), (255, 226, 122),
    };

    /// <summary>
    /// The lower bound: the same visuals with BallGum's values set as typed properties; no ElementSave, states or
    /// standard defaults. Layout is suspended while building and runs once at the end, as in the generated constructor.
    /// </summary>
    public static GraphicalUiElement BuildFloor(int index)
    {
        bool wasSuspended = GraphicalUiElement.IsAllLayoutSuspended;
        GraphicalUiElement.IsAllLayoutSuspended = true;
        var root = new Gum.GueDeriving.ContainerRuntime
        {
            Width = 40,
            Height = 40,
            XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center,
            YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center,
        };
        (int red, int green, int blue) = FloorColors[index % FloorColors.Length];
        var circle = new Gum.GueDeriving.CircleRuntime { IsFilled = true, StrokeWidth = 0, FillRed = red, FillGreen = green, FillBlue = blue };
        FillParentCentered(circle);
        var outline = new Gum.GueDeriving.CircleRuntime
        {
            IsFilled = false, StrokeWidth = 2, StrokeAlpha = 110, StrokeRed = 20, StrokeGreen = 16, StrokeBlue = 40,
        };
        FillParentCentered(outline);
        var highlight = new Gum.GueDeriving.RectangleRuntime
        {
            IsFilled = true, StrokeWidth = 0, CornerRadius = 5, Rotation = 35,
            FillAlpha = 170, FillRed = 255, FillGreen = 255, FillBlue = 255,
        };
        PlaceByPercent(highlight, x: 36, y: 30, width: 38, height: 20);
        var sparkle = new Gum.GueDeriving.CircleRuntime
        {
            IsFilled = true, StrokeWidth = 0, Visible = false, FillRed = 255, FillGreen = 255, FillBlue = 255,
        };
        PlaceByPercent(sparkle, x: 30, y: 26, width: 22, height: 22);
        root.AddChild(circle);
        root.AddChild(outline);
        root.AddChild(highlight);
        root.AddChild(sparkle);
        GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        if (!wasSuspended)
        {
            root.UpdateLayout();
        }
        return root;
    }

    private static void FillParentCentered(GraphicalUiElement child)
    {
        child.Width = 0;
        child.Height = 0;
        child.WidthUnits = DimensionUnitType.RelativeToParent;
        child.HeightUnits = DimensionUnitType.RelativeToParent;
        child.XUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        child.YUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        child.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        child.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
    }

    private static void PlaceByPercent(GraphicalUiElement child, float x, float y, float width, float height)
    {
        child.X = x;
        child.Y = y;
        child.Width = width;
        child.Height = height;
        child.XUnits = Gum.Converters.GeneralUnitType.Percentage;
        child.YUnits = Gum.Converters.GeneralUnitType.Percentage;
        child.WidthUnits = DimensionUnitType.PercentageOfParent;
        child.HeightUnits = DimensionUnitType.PercentageOfParent;
        child.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        child.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
    }

    /// <summary>
    /// Runs <paramref name="warmupBatches"/> unreported rounds, then <paramref name="batches"/> timed ones. Each round
    /// runs one batch of every row, starting from a different row each round so no row always runs first.
    /// </summary>
    public static BenchResult Run(int batches, int buildsPerBatch, int warmupBatches)
    {
        var batchMs = new double[Rows.Length][];
        var bytes = new long[Rows.Length];
        for (int row = 0; row < Rows.Length; row++)
        {
            batchMs[row] = new double[batches];
        }
        GraphicalUiElement? last = null;
        for (int batch = -warmupBatches; batch < batches; batch++)
        {
            for (int offset = 0; offset < Rows.Length; offset++)
            {
                int row = (batch + warmupBatches + offset) % Rows.Length;
                Func<int, GraphicalUiElement> build = Rows[row].Build;
                long startBytes = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < buildsPerBatch; i++)
                {
                    last = build(i);
                }
                double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - startBytes;
                if (batch >= 0)
                {
                    batchMs[row][batch] = elapsedMs / buildsPerBatch;
                    bytes[row] += allocated;
                }
            }
        }
        GC.KeepAlive(last);
        RowResult[] rows = Rows.Select((item, row) =>
            new RowResult(item.Name, batchMs[row], (double)bytes[row] / ((long)batches * buildsPerBatch))).ToArray();
        return new BenchResult(GumConfiguration, buildsPerBatch, warmupBatches, rows);
    }

    public static string ToJson(BenchResult result) => JsonSerializer.Serialize(result);
}
