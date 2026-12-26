using Gum.DataTypes;
using System.IO;
using System.Linq;

namespace Gum.ProjectServices;

/// <summary>
/// The parameters every command that renders one Screen or Component to a file shares.
/// </summary>
public abstract class ElementRenderRequest
{
    /// <summary>
    /// Absolute path to the .gumx project file.
    /// </summary>
    public required string ProjectPath { get; init; }

    /// <summary>
    /// Name of the Screen or Component to render.
    /// </summary>
    public required string ElementName { get; init; }

    /// <summary>
    /// Absolute or relative path for the output file.
    /// </summary>
    public required string OutputPath { get; init; }

    /// <summary>
    /// Width in pixels of the canvas the element lays out in. Defaults to the project canvas width.
    /// </summary>
    public int? Width { get; init; }

    /// <summary>
    /// Height in pixels of the canvas the element lays out in. Defaults to the project canvas height.
    /// </summary>
    public int? Height { get; init; }

    /// <summary>
    /// The canvas size to lay out at: <see cref="Width"/>/<see cref="Height"/> when set, otherwise the
    /// project's canvas size, otherwise 800x600.
    /// </summary>
    public (int Width, int Height) ResolveSize(GumProjectSave project)
    {
        (int width, int height) = GetProjectCanvasSize(project);
        return (Width ?? width, Height ?? height);
    }

    /// <summary>The project's canvas size, or 800x600 when it has none.</summary>
    protected static (int Width, int Height) GetProjectCanvasSize(GumProjectSave project) =>
        (project.DefaultCanvasWidth > 0 ? project.DefaultCanvasWidth : 800,
            project.DefaultCanvasHeight > 0 ? project.DefaultCanvasHeight : 600);

    /// <summary>
    /// The project's Screen or Component named <see cref="ElementName"/>, or null when there is none.
    /// </summary>
    public ElementSave? FindElement(GumProjectSave project) =>
        project.AllElements.FirstOrDefault(e => e.Name == ElementName);

    /// <summary>
    /// Resolves <see cref="OutputPath"/> to a full path and creates its folder.
    /// </summary>
    public string PrepareOutputPath()
    {
        string outputPath = Path.GetFullPath(OutputPath);
        string? outputDir = Path.GetDirectoryName(outputPath);
        if (outputDir != null)
        {
            Directory.CreateDirectory(outputDir);
        }
        return outputPath;
    }
}
