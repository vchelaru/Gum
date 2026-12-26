using System.IO;
using RenderingLibrary.Graphics.Fonts;
using ToolsUtilities;

namespace Gum.ProjectServices;

/// <summary>
/// How the Project Properties store a file reference: relative to the project's folder. Shared by the tool's
/// Project Properties page and <c>gumcli edit</c>'s <c>setProjectProperty</c>.
/// </summary>
public static class ProjectRelativePaths
{
    /// <summary>
    /// <paramref name="path"/> relative to <paramref name="projectDirectory"/> with forward slashes, or absolute
    /// when the project has no folder yet (an unsaved project). See <see cref="FileManager.ToStoredFilePath"/>.
    /// </summary>
    public static string ToProjectRelative(string path, string? projectDirectory) =>
        FileManager.ToStoredFilePath(path, projectDirectory);

    /// <summary>
    /// A <c>Font</c> value as the project stores it: a font file as <see cref="ToProjectRelative"/> gives it, and the name
    /// of an installed font unchanged. <c>StateSave.SetValue</c> does not do this, because Font is not a file variable.
    /// </summary>
    public static string ToStoredFont(string font, string? projectDirectory) =>
        BmfcSave.IsFontFilePath(font) ? ToProjectRelative(font, projectDirectory) : font;

    /// <summary>
    /// The engine profile reference as the project stores it: relative to <paramref name="projectDirectory"/> with forward
    /// slashes ("../" segments for a profile outside it). A rooted path stays as it is when the project has no folder yet
    /// or the profile is on another drive.
    /// </summary>
    public static string ToProjectRelativeReference(string reference, string? projectDirectory)
    {
        string path = reference.Replace('\\', '/');
        if (projectDirectory == null || !Path.IsPathRooted(path))
        {
            return path;
        }

        string relative = Path.GetRelativePath(projectDirectory, path).Replace('\\', '/');
        return Path.IsPathRooted(relative) ? path : relative;
    }
}
