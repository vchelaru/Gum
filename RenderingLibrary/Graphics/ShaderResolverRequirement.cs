namespace RenderingLibrary.Graphics;

/// <summary>
/// The messages for a <c>SourceShaderFile</c> that no shader resolver handled (#7053). Shared by the
/// MonoGame/KNI/FNA/raylib and Skia dispatchers, which each pass the ShadowDusk package id for the
/// runtime they are compiled for. Every ShadowDusk package sets itself up when the GumService initializes (#9367,
/// #9366), so there is no call to order. Nothing here depends on the file's extension.
/// </summary>
internal static class ShaderResolverRequirement
{
    /// <summary>
    /// The message for a file assigned while no resolver is registered.
    /// </summary>
    public static string BuildNoResolverMessage(string file, object? tag, string packageId)
    {
        string message = "Error setting SourceShaderFile on Container";
        if (tag != null)
        {
            message += $" in {tag}";
        }
        message += $"\n{file}";
        message += "\nThe shader cannot load because no shader resolver is registered. " + BuildFix(packageId);
        return message;
    }

    /// <summary>
    /// Whether <paramref name="exception"/> from a resolver means the shader was read but did not compile, as opposed
    /// to a file that could not be read or a format the resolver does not support.
    /// </summary>
    public static bool IsCompileFailure(System.Exception? exception) =>
        exception != null
        && exception is not System.IO.IOException
        && exception is not System.UnauthorizedAccessException
        && exception is not System.NotSupportedException;

    /// <summary>
    /// The message for a shader that was read but did not compile. The exception's message carries the compiler's
    /// own errors (code, file, line), so nothing here suggests the file is missing.
    /// </summary>
    public static string BuildCompileFailureMessage(string file, object? tag, System.Exception exception)
    {
        string message = $"Could not compile the SourceShaderFile {file} on Container";
        if (tag != null)
        {
            message += $" in {tag}";
        }
        return message + ":\n" + exception.Message;
    }

    /// <summary>
    /// The text to append when a registered resolver returned nothing for the file, so it did not handle it.
    /// </summary>
    public static string BuildDeclinedHint(string packageId)
    {
        return "The registered shader resolver did not handle this file. " + BuildFix(packageId);
    }

    /// <summary>
    /// The fix: add the package, which sets itself up when the GumService initializes.
    /// </summary>
    public static string BuildFix(string packageId) =>
        $"Register a shader resolver, for example the {packageId} package: add it to the game project, and it sets itself up when the GumService initializes.";
}
