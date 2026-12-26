using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            // The file in the project's own format replaces one an upgrade listed in the other format.
            string otherFormatPath = GetRelativePath(element, element.Name, !GumProjectSave.IsJsonFormat(project.FullFileName));
            element.AnimationFiles.RemoveAll(existing =>
                string.Equals(existing.Replace('\\', '/'), otherFormatPath, System.StringComparison.OrdinalIgnoreCase));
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
    /// Lists, in <see cref="ElementSave.AnimationFiles"/>, each element's sidecar that exists on disk but is not listed
    /// yet, and returns the elements that changed so the caller can save them. This is the upgrade step for a project
    /// raised to <see cref="GumProjectSave.GumxVersions.ExplicitAnimationFileReferences"/> from a version that found
    /// sidecars by name; without it the runtime stops loading their animations. It runs on every load as well as on a
    /// version raise, because a version edited by hand in the .gumx arrives already raised. Does nothing below that
    /// version.
    /// </summary>
    public static IReadOnlyList<ElementSave> ListExistingSidecars(GumProjectSave project)
    {
        List<ElementSave> changed = new List<ElementSave>();
        if (!project.UsesExplicitAnimationFileReferences || string.IsNullOrEmpty(project.FullFileName))
        {
            return changed;
        }

        foreach (ElementSave element in project.AllElements)
        {
            if (ListExistingSidecar(element, project))
            {
                changed.Add(element);
            }
        }
        return changed;
    }

    /// <summary>
    /// Lists <paramref name="element"/>'s sidecar in <see cref="ElementSave.AnimationFiles"/> when the file is on disk
    /// and not listed yet, as loading the project would. A new element whose name matches a file left behind adopts it
    /// this way before its first save (#9351). Returns whether the element changed.
    /// </summary>
    public static bool ListExistingSidecar(ElementSave element, GumProjectSave project) =>
        GetPath(element, project) is { } path && path.Exists()
        && UpdateReference(element, project, hasAnimations: true);

    /// <summary>
    /// The project-relative path of the sidecar an upgrade to
    /// <see cref="GumProjectSave.GumxVersions.ExplicitAnimationFileReferences"/> lists for <paramref name="element"/>: the
    /// file in the project's own format or, when only that exists, the one in the other format (a <c>.ganx</c> in a
    /// <c>.gumj</c> project), which a game loads too. Null when there is neither.
    /// </summary>
    internal static string? FindSidecarToList(ElementSave element, GumProjectSave project)
    {
        if (string.IsNullOrEmpty(project.FullFileName))
        {
            return null;
        }
        string directory = FileManager.GetDirectory(project.FullFileName);
        bool isJsonFormat = GumProjectSave.IsJsonFormat(project.FullFileName);
        foreach (bool format in new[] { isJsonFormat, !isJsonFormat })
        {
            string relativePath = GetRelativePath(element, element.Name, format);
            if (File.Exists(Path.Combine(directory, relativePath)))
            {
                return relativePath;
            }
        }
        return null;
    }

    /// <summary>
    /// Lists each element's <see cref="FindSidecarToList"/> file. Only for a project that just stopped finding sidecars
    /// by name: on a later load a file in the other format is a leftover, not one the element uses.
    /// </summary>
    internal static void ListSidecarsInEitherFormat(GumProjectSave project)
    {
        foreach (ElementSave element in project.AllElements)
        {
            if (FindSidecarToList(element, project) is { } path && !element.AnimationFiles.Contains(path))
            {
                element.AnimationFiles.Add(path);
            }
        }
    }

    /// <summary>
    /// The sidecar path relative to the project folder, with the element name's own casing, such as
    /// <c>Components/Menus/PopupAnimations.ganx</c>.
    /// </summary>
    public static string GetRelativePath(ElementSave element, GumProjectSave project) =>
        GetRelativePath(element, element.Name, project);

    private static string GetRelativePath(ElementSave element, string elementName, GumProjectSave project) =>
        GetRelativePath(element, elementName, GumProjectSave.IsJsonFormat(project.FullFileName ?? ""));

    private static string GetRelativePath(ElementSave element, string elementName, bool isJsonFormat) =>
        element.Subfolder + "/" + elementName.Replace('\\', '/') + ElementAnimationsSave.GetFileNameSuffix(isJsonFormat);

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
    /// Why <paramref name="element"/> can't be renamed or moved from <paramref name="oldName"/> to
    /// <paramref name="newName"/>, or null when it can: its sidecar takes the new name, and an animation file already
    /// there would be replaced. A rename that changes only letter case finds the element's own file.
    /// </summary>
    public static string? WhyCannotRename(ElementSave element, string oldName, string newName, GumProjectSave project)
    {
        if (string.IsNullOrEmpty(project.FullFileName))
        {
            return null;
        }
        string newPath = GetRelativePath(element, newName, project);
        bool isOwnFile = string.Equals(newPath, GetRelativePath(element, oldName, project), System.StringComparison.OrdinalIgnoreCase);
        if (isOwnFile || !File.Exists(Path.Combine(FileManager.GetDirectory(project.FullFileName), newPath)))
        {
            return null;
        }
        return $"\"{oldName}\" can't be renamed to \"{newName}\" because the animation file \"{newPath}\" already exists. " +
            "Rename or delete that file, then try again.";
    }

    /// <summary>
    /// Removes the keyframes of <paramref name="save"/> that play an animation of the instance named
    /// <paramref name="instanceName"/>, such as <c>Label.FadeIn</c>. Returns whether there were any.
    /// </summary>
    public static bool RemoveKeyframesPlaying(ElementAnimationsSave save, string instanceName) =>
        save.Animations.Sum(animation => animation.Animations.RemoveAll(item => item.SourceObject == instanceName)) > 0;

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
