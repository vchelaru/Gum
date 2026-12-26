using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Gum.ProjectServices.Screenshot;

namespace Gum.Cli.Commands;

/// <summary>
/// Defines the <c>gumcli layout</c> command, which prints where each instance of a Screen or Component ends up and names
/// the ones that reach outside the canvas or their parent.
/// </summary>
public static class LayoutCommand
{
    /// <summary>
    /// Creates the <c>layout</c> command definition.
    /// </summary>
    public static Command Create()
    {
        Argument<string> projectArgument = new Argument<string>("project", ProjectArgument.Description);
        Argument<string> elementArgument = new Argument<string>("element", "Name of the Screen or Component to lay out.");
        Option<string[]> sizeOption = RenderOptions.CreateSizeOption(
            "Canvas size to lay out at, as WIDTHxHEIGHT, such as 1280x720. Repeatable. Defaults to the project canvas size.");
        Option<string[]> setOption = RenderOptions.CreateSetOption();
        Option<string> backendOption = RenderOptions.CreateBackendOption();
        Option<bool> jsonOption = new Option<bool>("--json", "Output the layout as a JSON document.");

        Command command = new Command(
            "layout",
            "Print the final position and size of each instance in a Screen or Component, and name the ones that reach outside the canvas or their parent.")
        {
            projectArgument,
            elementArgument,
            sizeOption,
            setOption,
            backendOption,
            jsonOption,
        };

        command.SetHandler((InvocationContext context) =>
        {
            context.ExitCode = Execute(
                context.ParseResult.GetValueForArgument(projectArgument),
                context.ParseResult.GetValueForArgument(elementArgument),
                context.ParseResult.GetValueForOption(sizeOption)!,
                context.ParseResult.GetValueForOption(setOption)!,
                context.ParseResult.GetValueForOption(backendOption)!,
                context.ParseResult.GetValueForOption(jsonOption));
        });

        return command;
    }

    private static int Execute(string projectPath, string elementName, string[] sizeTexts, string[] sets, string backend, bool json)
    {
        if (RenderOptions.ParseSizes(sizeTexts) is not { } sizes
            || RenderOptions.ParseSets(sets) is not { } overrides
            || RenderOptions.FindProject(projectPath) is not { } fullProjectPath
            || RenderOptions.CreateService(backend) is not { } service)
        {
            return 2;
        }

        IEnumerable<(int Width, int Height)?> canvases = sizes.Count == 0
            ? new (int Width, int Height)?[] { null }
            : sizes.Select(size => ((int Width, int Height)?)size);
        List<ElementLayout> layouts = new List<ElementLayout>();
        int exitCode = RenderOptions.Run(service, canvases.Select(canvas => new ScreenshotRequest
        {
            ProjectPath = fullProjectPath,
            ElementName = elementName,
            OutputPath = "",
            Width = canvas?.Width,
            Height = canvas?.Height,
            VariableOverrides = overrides,
            LayoutOnly = true,
        }), fullProjectPath, overrides.Count > 0, result => layouts.Add(result.Layout!));

        if (exitCode == 0)
        {
            Console.WriteLine(json ? ToJson(elementName, layouts) : string.Join(Environment.NewLine + Environment.NewLine, layouts.Select(ToText)));
        }
        return exitCode;
    }

    private static string ToText(ElementLayout layout)
    {
        List<(string Label, LayoutRectangle? Bounds)> rows = new List<(string, LayoutRectangle?)> { (layout.Element, layout.Bounds) };
        AddRows(rows, layout.Instances, parent: null, indent: "  ");

        string[] headings = { "x", "y", "width", "height" };
        List<string[]> cells = rows.Select(row => row.Bounds is { } bounds
            ? new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height }.Select(Format).ToArray()
            : new[] { "", "", "", "" }).ToList();
        int nameWidth = rows.Max(row => row.Label.Length);
        int[] widths = headings.Select((heading, i) => cells.Select(cell => cell[i].Length).Append(heading.Length).Max()).ToArray();
        string Line(string label, string[] values) =>
            label.PadRight(nameWidth) + string.Concat(values.Select((value, i) => "  " + value.PadLeft(widths[i])));

        StringBuilder text = new StringBuilder();
        text.AppendLine($"{layout.Element} on a {Format(layout.CanvasWidth)}x{Format(layout.CanvasHeight)} canvas");
        text.AppendLine(Line("", headings));
        for (int i = 0; i < rows.Count; i++)
        {
            text.AppendLine(rows[i].Bounds == null ? $"{rows[i].Label.PadRight(nameWidth)}  hidden" : Line(rows[i].Label, cells[i]));
        }

        List<string> outside = layout.Instances.SelectMany(instance => new[]
            {
                (instance.Name, Overflow: instance.OutsideCanvas, Of: "the canvas"),
                (instance.Name, Overflow: instance.OutsideParent, Of: $"\"{instance.Parent ?? layout.Element}\""),
            })
            .Where(item => item.Overflow != null)
            .Select(item => $"  {item.Name}: {Describe(item.Overflow!)} of {item.Of}")
            .ToList();
        text.Append(outside.Count == 0 ? "Outside the canvas or its parent: none" : "Outside the canvas or its parent:");
        foreach (string line in outside)
        {
            text.AppendLine().Append(line);
        }
        return text.ToString();
    }

    // Each instance follows its parent, indented, in the order the element has them.
    private static void AddRows(List<(string, LayoutRectangle?)> rows, IReadOnlyList<InstanceLayout> instances, string? parent, string indent)
    {
        foreach (InstanceLayout instance in instances.Where(item => item.Parent?.Split('.')[0] == parent))
        {
            rows.Add((indent + instance.Name, instance.Bounds));
            AddRows(rows, instances, instance.Name, indent + "  ");
        }
    }

    private static string Describe(LayoutOverflow overflow) => string.Join(", ",
        new[] { ("left", overflow.Left), ("top", overflow.Top), ("right", overflow.Right), ("bottom", overflow.Bottom) }
            .Where(edge => edge.Item2 > 0)
            .Select(edge => $"{Format(edge.Item2)} past the {edge.Item1}"));

    private static string Format(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string ToJson(string elementName, IReadOnlyList<ElementLayout> layouts)
    {
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("element", elementName);
            writer.WriteStartArray("layouts");
            foreach (ElementLayout layout in layouts)
            {
                writer.WriteStartObject();
                writer.WriteStartObject("canvas");
                writer.WriteNumber("width", layout.CanvasWidth);
                writer.WriteNumber("height", layout.CanvasHeight);
                writer.WriteEndObject();
                WriteBounds(writer, layout.Bounds);
                writer.WriteStartArray("instances");
                foreach (InstanceLayout instance in layout.Instances)
                {
                    writer.WriteStartObject();
                    writer.WriteString("name", instance.Name);
                    writer.WriteString("type", instance.Type);
                    writer.WriteString("parent", instance.Parent);
                    writer.WriteBoolean("visible", instance.Bounds != null);
                    WriteBounds(writer, instance.Bounds);
                    WriteOverflow(writer, "outsideCanvas", instance.OutsideCanvas);
                    WriteOverflow(writer, "outsideParent", instance.OutsideParent);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteBounds(Utf8JsonWriter writer, LayoutRectangle? bounds)
    {
        if (bounds == null)
        {
            return;
        }
        writer.WriteNumber("x", bounds.X);
        writer.WriteNumber("y", bounds.Y);
        writer.WriteNumber("width", bounds.Width);
        writer.WriteNumber("height", bounds.Height);
    }

    private static void WriteOverflow(Utf8JsonWriter writer, string name, LayoutOverflow? overflow)
    {
        if (overflow == null)
        {
            return;
        }
        writer.WriteStartObject(name);
        writer.WriteNumber("left", overflow.Left);
        writer.WriteNumber("top", overflow.Top);
        writer.WriteNumber("right", overflow.Right);
        writer.WriteNumber("bottom", overflow.Bottom);
        writer.WriteEndObject();
    }
}
