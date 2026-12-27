using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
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

    public static Option<int?> CreateWidthOption() => new Option<int?>(
        "--width",
        "Width of the output image in pixels. Defaults to the project canvas width.");

    public static Option<int?> CreateHeightOption() => new Option<int?>(
        "--height",
        "Height of the output image in pixels. Defaults to the project canvas height.");

    public static Option<string[]> CreateImageSizeOption() => CreateSizeOption(
        "Size of the output image as WIDTHxHEIGHT, such as 1280x720, instead of --width and --height. Repeat it for one "
            + "image per size, each with the size in its file name (Hud_1280x720.png).");

    public static Option<string?> CreateBackgroundOption() => new Option<string?>(
        "--background",
        "Background color to clear to before rendering, as 6-digit (RRGGBB) or 8-digit "
            + "(RRGGBBAA) hex, with or without a leading '#'. Defaults to fully transparent.");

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

    /// <summary>The service <c>screenshot</c> uses without <c>--backend</c>.</summary>
    public static IScreenshotService CreateDefaultService() => new MonoGameScreenshotService();

    /// <summary>The service for a <c>--backend</c> value, or null after printing why there is none.</summary>
    public static IScreenshotService? CreateService(string backend)
    {
        switch (backend.ToLowerInvariant())
        {
            case MonoGameBackend:
                return CreateDefaultService();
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

    /// <summary>
    /// The sizes to render, empty for the one <paramref name="width"/> and <paramref name="height"/> give, or null after
    /// printing why the options do not go together.
    /// </summary>
    public static List<(int Width, int Height)>? ParseImageSizes(string[] sizeTexts, int? width, int? height)
    {
        List<(int Width, int Height)>? sizes = ParseSizes(sizeTexts);
        if (sizes?.Count > 0 && (width != null || height != null))
        {
            Console.Error.WriteLine("error: --size cannot be combined with --width or --height.");
            return null;
        }
        return sizes;
    }

    /// <summary>False, after printing it, when a <c>--background</c> value is not a color.</summary>
    public static bool TryParseBackground(string? background, out ScreenshotColor? color)
    {
        color = null;
        if (background == null)
        {
            return true;
        }
        if (!ScreenshotColor.TryParse(background, out ScreenshotColor parsedColor))
        {
            Console.Error.WriteLine(
                $"error: Invalid --background value '{background}'. Expected 6-digit (RRGGBB) or "
                    + "8-digit (RRGGBBAA) hex, with or without a leading '#'.");
            return false;
        }
        color = parsedColor;
        return true;
    }

    /// <summary>
    /// One request per size, each with the size in its file name when there are several, or one for
    /// <paramref name="width"/> and <paramref name="height"/> when <paramref name="sizes"/> is empty.
    /// </summary>
    public static IEnumerable<ScreenshotRequest> CreateRequests(IReadOnlyList<(int Width, int Height)> sizes, int? width, int? height,
        string outputPath, Func<int?, int?, string, ScreenshotRequest> createRequest) =>
        sizes.Count == 0
            ? new[] { createRequest(width, height, outputPath) }
            : sizes.Select(size => createRequest(size.Width, size.Height,
                sizes.Count == 1 ? outputPath : AddSizeToName(outputPath, size.Width, size.Height)));

    // Hud.png becomes Hud_1280x720.png, and a folder of frames becomes frames_1280x720.
    private static string AddSizeToName(string outputPath, int width, int height)
    {
        string path = Path.TrimEndingDirectorySeparator(outputPath);
        string extension = Path.GetExtension(path);
        return $"{path.Substring(0, path.Length - extension.Length)}_{width}x{height}{extension}";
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
    /// <paramref name="projectWithoutFonts"/> is the project to run <c>gumcli fonts</c> on, or null when its fonts were just generated.
    /// </summary>
    public static int Run(IScreenshotService service, IEnumerable<ScreenshotRequest> requests, string? projectWithoutFonts, bool hasOverrides,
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
            Console.Error.WriteLine(MissingFontHint.BuildHint(missingFonts.Files, projectWithoutFonts, hasOverrides));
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
