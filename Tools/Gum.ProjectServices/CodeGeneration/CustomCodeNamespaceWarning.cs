using Gum.DataTypes;
using System;
using System.IO;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// The <c>gumcli codegen</c> warning for a custom code file that declares a different namespace than
/// its element's generated code, which makes the two partial class halves separate classes (CS0759).
/// Codegen writes the custom file only once, so a Namespace change made outside the tool leaves it
/// behind; the tool rewrites it through its Update Custom Code prompt instead.
/// </summary>
public static class CustomCodeNamespaceWarning
{
    /// <summary>The warning text, or null when the file is missing, unreadable, has no partial class, or matches.</summary>
    public static string? GetMessage(ElementSave element, CodeOutputElementSettings elementSettings,
        CodeOutputProjectSettings projectSettings, CodeGenerator codeGenerator, CodeGenerationFileLocationsService fileLocations)
    {
        string? path = fileLocations.GetCustomCodeFileName(element, elementSettings, projectSettings,
            codeGenerator.GetVisualApiForElement(element))?.FullPath;
        if (path == null || !File.Exists(path))
        {
            return null;
        }

        string contents;
        try
        {
            contents = File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            return null;
        }

        string? declared = CustomCodeNamespace.GetDeclaredNamespace(contents);
        string expected = codeGenerator.GetElementNamespace(element, elementSettings, projectSettings);
        if (declared == null || declared == expected)
        {
            return null;
        }

        string? folder = fileLocations.GetCustomCodeOutputFolder(projectSettings);
        string shownPath = folder == null ? path : Path.GetRelativePath(folder, path).Replace('\\', '/');
        string fileSide = declared.Length == 0
            ? $"{shownPath} has no namespace declaration"
            : $"{shownPath} declares namespace {declared}";
        string generatedSide = expected.Length == 0
            ? $"the generated code for \"{element.Name}\" has none"
            : $"the generated code for \"{element.Name}\" is in namespace {expected}";
        return $"{fileSide}, but {generatedSide}, so the two halves of the partial class will not compile together. " +
            (expected.Length == 0 ? "Remove the file's namespace declaration." : $"Change the file's namespace to {expected}.");
    }
}
