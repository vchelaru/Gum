namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// Path settings in .codsj files are stored with '/', which every OS accepts, the way element file
/// variables are saved.
/// </summary>
internal static class PathSeparators
{
    // A null (from a .codsj holding null) stays null so callers' null checks behave as before.
    public static string ToForwardSlashes(string path) => path?.Replace('\\', '/')!;
}
