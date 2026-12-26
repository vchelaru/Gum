using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.IO;
using System.Linq;
using Gum.ProjectServices.Screenshot;

namespace Gum.Cli.Commands;

/// <summary>
/// Defines the <c>gumcli screenshot</c> command which renders a Gum Screen or Component to a PNG file.
/// </summary>
/// <remarks>
/// Defaults to MonoGame (DesktopGL); <c>--backend raylib</c> renders the same element via raylib
/// instead, so the two outputs can be diffed pixel-for-pixel against the same project (#4174) —
/// exactly the gap that let raylib's rendering silently diverge from the tool's undetected (#4172).
/// <c>--backend skia</c> renders through SkiaGum for games that draw with Skia (#7965).
/// All backends are referenced directly (see Gum.Cli.csproj) rather than loaded via a custom
/// AssemblyLoadContext: each `gumcli screenshot` invocation is a one-shot process that only ever
/// initializes one backend, so the static-singleton collision a shared-process concurrent-init would
/// risk never arises in practice.
/// </remarks>
public static class ScreenshotCommand
{
    /// <summary>
    /// Creates the <c>screenshot</c> command definition.
    /// </summary>
    public static Command Create()
    {
        Argument<string> projectArgument = new Argument<string>(
            "project",
            ProjectArgument.Description);

        Argument<string> elementArgument = new Argument<string>(
            "element",
            "Name of the Screen or Component to render.");

        Option<string> outputOption = new Option<string>(
            "--output",
            "Path for the output PNG file. Defaults to <element>.png in the current directory.");

        Option<int?> widthOption = new Option<int?>(
            "--width",
            "Width of the output image in pixels. Defaults to the project canvas width.");

        Option<int?> heightOption = new Option<int?>(
            "--height",
            "Height of the output image in pixels. Defaults to the project canvas height.");

        Option<string[]> sizeOption = RenderOptions.CreateSizeOption(
            "Size of the output image as WIDTHxHEIGHT, such as 1280x720, instead of --width and --height. Repeat it for one "
                + "image per size, each with the size in its file name (Hud_1280x720.png).");

        Option<bool> zoomOption = new Option<bool>(
            "--zoom",
            "Show the element as a game that calls GumUI.EnableZoomToWindow() does in a window of the given size: "
                + "zoomed from the project canvas size, by height. Needs --size, or --width and --height.");

        Option<string> backendOption = RenderOptions.CreateBackendOption();

        Option<string?> backgroundOption = new Option<string?>(
            "--background",
            "Background color to clear to before rendering, as 6-digit (RRGGBB) or 8-digit "
                + "(RRGGBBAA) hex, with or without a leading '#'. Defaults to fully transparent.");

        Option<string?> scaleOption = new Option<string?>(
            "--scale",
            "Whole number (1 or more) to enlarge the finished image by, with nearest-neighbor sampling. "
                + "The element still lays out at the canvas size or --width/--height. Defaults to 1.");

        Option<string[]> setOption = RenderOptions.CreateSetOption();

        Option<string?> animationOption = new Option<string?>(
            "--animation",
            "Render this animation of the element frame by frame instead of one still image. --output must then be "
                + "a .gif file (an animated GIF) or a folder (numbered PNGs). Defaults to <element>.gif.");

        Option<string?> fpsOption = new Option<string?>(
            "--fps",
            $"Frames per second for --animation, from 1 to {ScreenshotFrameWriter.MaxFramesPerSecond}. "
                + $"Defaults to {ScreenshotFrameWriter.DefaultFramesPerSecond}.");

        Command command = new Command("screenshot", "Render a Gum Screen or Component to a PNG file, or one of its animations to a GIF.")
        {
            projectArgument,
            elementArgument,
            outputOption,
            widthOption,
            heightOption,
            sizeOption,
            zoomOption,
            backendOption,
            backgroundOption,
            scaleOption,
            setOption,
            animationOption,
            fpsOption,
        };

        command.SetHandler((InvocationContext context) =>
        {
            string projectPath = context.ParseResult.GetValueForArgument(projectArgument);
            string elementName = context.ParseResult.GetValueForArgument(elementArgument);
            string? output = context.ParseResult.GetValueForOption(outputOption);
            int? width = context.ParseResult.GetValueForOption(widthOption);
            int? height = context.ParseResult.GetValueForOption(heightOption);
            string[] sizes = context.ParseResult.GetValueForOption(sizeOption)!;
            bool zoom = context.ParseResult.GetValueForOption(zoomOption);
            string backend = context.ParseResult.GetValueForOption(backendOption)!;
            string? background = context.ParseResult.GetValueForOption(backgroundOption);
            string? scale = context.ParseResult.GetValueForOption(scaleOption);
            string[] sets = context.ParseResult.GetValueForOption(setOption) ?? Array.Empty<string>();
            string? animation = context.ParseResult.GetValueForOption(animationOption);
            string? fps = context.ParseResult.GetValueForOption(fpsOption);

            string outputPath = output ?? (animation != null ? $"{elementName}.gif" : $"{elementName}.png");

            context.ExitCode = Execute(
                projectPath, elementName, outputPath, width, height, sizes, zoom, backend, background, scale, sets, animation, fps);
        });

        return command;
    }

    private static int Execute(
        string projectPath, string elementName, string outputPath, int? width, int? height, string[] sizeTexts, bool zoom,
        string backend, string? background, string? scaleText, string[] sets, string? animation, string? fpsText)
    {
        if (RenderOptions.ParseSizes(sizeTexts) is not { } sizes)
        {
            return 2;
        }
        if (sizes.Count > 0 && (width != null || height != null))
        {
            Console.Error.WriteLine("error: --size cannot be combined with --width or --height.");
            return 2;
        }
        if (zoom && sizes.Count == 0 && (width == null || height == null))
        {
            Console.Error.WriteLine("error: --zoom needs the window's size: add --size, such as --size 1920x1080.");
            return 2;
        }

        int scale = 1;
        if (scaleText != null && (!int.TryParse(scaleText, out scale) || scale < 1))
        {
            Console.Error.WriteLine($"error: Invalid --scale value '{scaleText}'. Expected a whole number of 1 or more.");
            return 2;
        }

        int fps = ScreenshotFrameWriter.DefaultFramesPerSecond;
        if (fpsText != null
            && (!int.TryParse(fpsText, out fps) || fps < 1 || fps > ScreenshotFrameWriter.MaxFramesPerSecond))
        {
            Console.Error.WriteLine(
                $"error: Invalid --fps value '{fpsText}'. Expected a whole number from 1 to {ScreenshotFrameWriter.MaxFramesPerSecond}.");
            return 2;
        }

        if (animation != null && !ScreenshotFrameWriter.IsAnimationOutput(outputPath))
        {
            Console.Error.WriteLine(
                $"error: --animation writes a .gif file or a folder of PNGs, so --output '{outputPath}' cannot receive it.");
            return 2;
        }

        if (RenderOptions.ParseSets(sets) is not { } overrides)
        {
            return 2;
        }

        ScreenshotColor? backgroundColor = null;
        if (background != null)
        {
            if (!ScreenshotColor.TryParse(background, out ScreenshotColor parsedColor))
            {
                Console.Error.WriteLine(
                    $"error: Invalid --background value '{background}'. Expected 6-digit (RRGGBB) or "
                        + "8-digit (RRGGBBAA) hex, with or without a leading '#'.");
                return 2;
            }

            backgroundColor = parsedColor;
        }

        if (RenderOptions.FindProject(projectPath) is not { } fullProjectPath
            || RenderOptions.CreateService(backend) is not { } service)
        {
            return 2;
        }

        ScreenshotRequest CreateRequest(int? imageWidth, int? imageHeight, string imagePath) => new ScreenshotRequest
        {
            ProjectPath = fullProjectPath,
            ElementName = elementName,
            OutputPath = imagePath,
            Width = imageWidth,
            Height = imageHeight,
            ZoomToSize = zoom,
            BackgroundColor = backgroundColor,
            VariableOverrides = overrides,
            Scale = scale,
            AnimationName = animation,
            FramesPerSecond = fps,
        };

        IEnumerable<ScreenshotRequest> requests = sizes.Count == 0
            ? new[] { CreateRequest(width, height, outputPath) }
            : sizes.Select(size => CreateRequest(size.Width, size.Height,
                sizes.Count == 1 ? outputPath : AddSizeToName(outputPath, size.Width, size.Height)));

        return RenderOptions.Run(service, requests, fullProjectPath, overrides.Count > 0, result =>
            Console.WriteLine(animation != null
                ? $"Animation written to: {result.OutputPath}"
                : $"Screenshot written to: {result.OutputPath}"));
    }

    // Hud.png becomes Hud_1280x720.png, and a folder of frames becomes frames_1280x720.
    private static string AddSizeToName(string outputPath, int width, int height)
    {
        string path = Path.TrimEndingDirectorySeparator(outputPath);
        string extension = Path.GetExtension(path);
        return $"{path.Substring(0, path.Length - extension.Length)}_{width}x{height}{extension}";
    }
}
