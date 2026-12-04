using System.IO;
using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Gum.StateAnimation.SaveClasses;
using ToolsUtilities;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Where an element's animation sidecar (<c>.ganx</c>, or <c>.ganj</c> in a JSON project) lives and how it is
/// written. The tool and the CLI both go through it.
/// </summary>
public static class ElementAnimationFiles
{
    /// <summary>
    /// The sidecar path for <paramref name="element"/>, in the project's own format, or null when the project has no
    /// file name yet. The suffix follows the project so a <c>.gumj</c> project finds <c>.ganj</c>.
    /// </summary>
    public static FilePath? GetPath(ElementSave element, GumProjectSave project)
    {
        if (string.IsNullOrEmpty(project.FullFileName))
        {
            return null;
        }

        string projectDirectory = FileManager.GetDirectory(project.FullFileName);
        FilePath? elementXmlPath = ElementFilePathHelper.GetFullPathXmlFile(element, projectDirectory);
        if (elementXmlPath == null)
        {
            return null;
        }

        return elementXmlPath.RemoveExtension() +
            ElementAnimationsSave.GetFileNameSuffix(GumProjectSave.IsJsonFormat(project.FullFileName));
    }

    /// <summary>
    /// Keeps <see cref="ElementSave.AnimationFiles"/> in step with the element's sidecar (#7981): lists it, relative to
    /// the project folder, while the element has animations and drops it when the last one is deleted. Does nothing in
    /// a project below <see cref="GumProjectSave.GumxVersions.ExplicitAnimationFileReferences"/>, which finds sidecars
    /// by name. Returns whether the element changed, so the caller knows to save it.
    /// </summary>
    public static bool UpdateReference(ElementSave element, GumProjectSave project, bool hasAnimations)
    {
        if (!project.UsesExplicitAnimationFileReferences || string.IsNullOrEmpty(project.FullFileName))
        {
            return false;
        }

        string relativePath = GetRelativePath(element, project);
        int index = element.AnimationFiles.FindIndex(existing =>
            string.Equals(existing.Replace('\\', '/'), relativePath, System.StringComparison.OrdinalIgnoreCase));

        if (hasAnimations && index < 0)
        {
            element.AnimationFiles.Add(relativePath);
            return true;
        }
        if (!hasAnimations && index >= 0)
        {
            element.AnimationFiles.RemoveAt(index);
            return true;
        }
        return false;
    }

    /// <summary>
    /// The sidecar path relative to the project folder, with the element name's own casing, such as
    /// <c>Components/Menus/PopupAnimations.ganx</c>.
    /// </summary>
    public static string GetRelativePath(ElementSave element, GumProjectSave project) =>
        GetRelativePath(element, element.Name, project);

    private static string GetRelativePath(ElementSave element, string elementName, GumProjectSave project) =>
        element.Subfolder + "/" + elementName.Replace('\\', '/') +
        ElementAnimationsSave.GetFileNameSuffix(GumProjectSave.IsJsonFormat(project.FullFileName ?? ""));

    /// <summary>
    /// After an element is renamed or copied from <paramref name="oldElementName"/>, replaces the sidecar path the
    /// old name produced with the one the element's current name produces. Returns whether the element changed.
    /// </summary>
    public static bool RetargetReference(ElementSave element, GumProjectSave project, string oldElementName)
    {
        string oldPath = GetRelativePath(element, oldElementName, project);
        int index = element.AnimationFiles.FindIndex(existing =>
            string.Equals(existing.Replace('\\', '/'), oldPath, System.StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return false;
        }
        element.AnimationFiles[index] = GetRelativePath(element, project);
        return true;
    }

    /// <summary>
    /// Writes <paramref name="save"/> to <paramref name="path"/>. A save with no animations deletes the file instead,
    /// so an element with none has no sidecar.
    /// </summary>
    public static void WriteOrDelete(string path, ElementAnimationsSave save)
    {
        if (save.Animations.Count > 0)
        {
            save.Save(path);
        }
        else if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
