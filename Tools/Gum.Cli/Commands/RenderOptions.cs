using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using Gum.ProjectServices.MonoGame;
using Gum.ProjectServices.Raylib;
using Gum.ProjectServices.Screenshot;
using Gum.ProjectServices.SkiaGum;

namespace Gum.Cli.Commands;

/// <summary>
/// The options <c>gumcli screenshot</c> and <c>gumcli layout</c> share, and the run they share: both load, set and lay out
/// the element through the same <see cref="IScreenshotService"/>.
/// </summary>
internal static class RenderOptions
{
    private const string MonoGameBackend = "monogame";
    private const string RaylibBackend = "raylib";
    private const string SkiaBackend = "skia";

    public static Option<string> CreateBackendOption() => new Option<string>(
        "--backend",
        () => MonoGameBackend,
        $"Rendering backend to use: '{MonoGameBackend}' (default), '{RaylibBackend}' or '{SkiaBackend}'.");

    public static Option<string[]> CreateSetOption() => new Option<string[]>(
        "--set",
        "Override a variable for this run only, as Name=Value (Width=300, Hud.Text=Hello, "
            + "Hud.BossState=Visible). Repeatable; nothing is saved.")
    {
        AllowMultipleArgumentsPerToken = false,
    };

    public static Option<string[]> CreateSizeOption(string description) => new Option<string[]>("--size", description)
    {
        AllowMultipleArgumentsPerToken = false,
    };

    public static Option<bool> CreateZoomOption(string description) => new Option<bool>("--zoom", description);

    /// <summary>False, after printing it, when <c>--zoom</c> has no size to zoom to.</summary>
    public static bool HasSizeForZoom(bool zoom, bool hasSize)
    {
        if (zoom && !hasSize)
        {
            Console.Error.WriteLine("error: --zoom needs the window's size: add --size, such as --size 1920x1080.");
            return false;
        }
        return true;
    }

    /// <summary>The service for a <c>--backend</c> value, or null after printing why there is none.</summary>
    public static IScreenshotService? CreateService(string backend)
    {
        switch (backend.ToLowerInvariant())
        {
            case MonoGameBackend:
                return new MonoGameScreenshotService();
            case RaylibBackend:
                return new RaylibScreenshotService();
            case SkiaBackend:
                return new SkiaGumScreenshotService();
            default:
                Console.Error.WriteLine(
                    $"error: Unknown backend '{backend}'. Expected '{MonoGameBackend}', '{RaylibBackend}' or '{SkiaBackend}'.");
                return null;
        }
    }

    /// <summary>The <c>--set</c> values, or null after printing which one is not Name=Value.</summary>
    public static List<ScreenshotVariableOverride>? ParseSets(string[] sets)
    {
        List<ScreenshotVariableOverride> overrides = new List<ScreenshotVariableOverride>();
        foreach (string set in sets)
        {
            if (!ScreenshotVariableOverride.TryParse(set, out ScreenshotVariableOverride? variableOverride))
            {
                Console.Error.WriteLine($"error: Invalid --set value '{set}'. Expected Name=Value, such as Width=300.");
                return null;
            }
            overrides.Add(variableOverride!);
        }
        return overrides;
    }

    /// <summary>The <c>--size</c> values, or null after printing which one is not a size.</summary>
    public static List<(int Width, int Height)>? ParseSizes(string[] sizes)
    {
        List<(int Width, int Height)> parsed = new List<(int Width, int Height)>();
        foreach (string size in sizes)
        {
            if (PixelSize.Parse(size) is not { } value)
            {
                Console.Error.WriteLine($"error: Invalid --size value '{size}'. Expected WIDTHxHEIGHT, such as 1280x720.");
                return null;
            }
            parsed.Add(value);
        }
        return parsed;
    }

    /// <summary>The full path of the project file, or null after printing that it does not exist.</summary>
    public static string? FindProject(string projectPath)
    {
        string fullProjectPath = Path.GetFullPath(projectPath);
        if (!File.Exists(fullProjectPath))
        {
            Console.Error.WriteLine($"error: Project file not found: {fullProjectPath}");
            return null;
        }
        return fullProjectPath;
    }

    /// <summary>
    /// Runs <paramref name="requests"/> in order up to the first one that fails, passing each result to
    /// <paramref name="onResult"/>, and ends with one hint when fonts were missing and one for a picture's note. Returns the exit code.
    /// </summary>
    public static int Run(IScreenshotService service, IEnumerable<ScreenshotRequest> requests, string projectPath, bool hasOverrides,
        Action<ScreenshotResult> onResult)
    {
        // MonoGame/KNI/FNA and raylib each compile their own copy of the runtime's property-assignment
        // dispatcher, so each has its own error event; the backend that renders raises the one it binds.
        MissingFontHint missingFonts = new MissingFontHint();
        Action<string> onRuntimeError = missingFonts.Add;
        string? error = null;
        string? note = null;
        Gum.Wireframe.CustomSetPropertyOnRenderable.PropertyAssignmentError += onRuntimeError;
        RaylibGum.Renderables.CustomSetPropertyOnRenderable.PropertyAssignmentError += onRuntimeError;
        try
        {
            foreach (ScreenshotRequest request in requests)
            {
                ScreenshotResult result = service.TakeScreenshot(request);
                if (!result.Success)
                {
                    error = result.ErrorMessage;
                    break;
                }
                note ??= result.Note;
                onResult(result);
            }
        }
        finally
        {
            Gum.Wireframe.CustomSetPropertyOnRenderable.PropertyAssignmentError -= onRuntimeError;
            RaylibGum.Renderables.CustomSetPropertyOnRenderable.PropertyAssignmentError -= onRuntimeError;
        }

        if (missingFonts.Files.Count > 0)
        {
            Console.Error.WriteLine(MissingFontHint.BuildHint(missingFonts.Files, projectPath, hasOverrides));
        }
        if (note != null)
        {
            Console.Error.WriteLine($"hint: {note}");
        }
        if (error != null)
        {
            Console.Error.WriteLine($"error: {error}");
            return 1;
        }
        return 0;
    }
}
