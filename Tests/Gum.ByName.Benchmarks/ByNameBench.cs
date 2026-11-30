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

        // Fail early if the build does not produce what IGB4 gets.
        GraphicalUiElement probe = BuildOne(0);
        if (probe.Children.Count != 4)
        {
            throw new InvalidOperationException($"BallGum built {probe.Children.Count} children, expected 4");
        }
    }

    public static GraphicalUiElement BuildOne(int index)
    {
        var visual = new Gum.GueDeriving.ContainerRuntime();
        _ball.SetGraphicalUiElement(visual, null!);
        visual.ApplyState(_colorStates[index % _colorStates.Length]);
        return visual;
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
