using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Serialization.Json;
using Gum.Logic.FileWatch;
using Gum.StateAnimation.SaveClasses;
using ToolsUtilities;

namespace Gum.ProjectServices;

/// <inheritdoc/>
public class ConvertProjectToJsonService : IConvertProjectToJsonService
{
    private readonly IFileWatchIgnoreList _fileWatchIgnoreList;

    public ConvertProjectToJsonService(IFileWatchIgnoreList fileWatchIgnoreList)
    {
        _fileWatchIgnoreList = fileWatchIgnoreList;
    }

    /// <inheritdoc/>
    public ConvertProjectToJsonResult ConvertToJson(GumProjectSave project)
    {
        string sourceDirectory = ValidateAndGetSourceDirectory(project);
        return ConvertToJsonCore(project, sourceDirectory, outputDirectory: sourceDirectory);
    }

    /// <inheritdoc/>
    public ConvertProjectToJsonResult ConvertToJson(GumProjectSave project, string outputDirectory)
    {
        string sourceDirectory = ValidateAndGetSourceDirectory(project);
        // Every path in this class is built with hardcoded "/" (matching project.FullFileName's own
        // convention - see the class's other callers), so normalize a caller-supplied directory
        // (e.g. one built with Path.Combine, which uses the OS separator) the same way.
        outputDirectory = outputDirectory.Replace('\\', '/');
        if (!outputDirectory.EndsWith("/"))
        {
            outputDirectory += "/";
        }
        return ConvertToJsonCore(project, sourceDirectory, outputDirectory);
    }

    private static string ValidateAndGetSourceDirectory(GumProjectSave project)
    {
        if (project == null)
        {
            throw new ArgumentNullException(nameof(project));
        }
        if (string.IsNullOrEmpty(project.FullFileName))
        {
            throw new InvalidOperationException(
                "The project must be saved to a .gumx file before it can be converted to JSON.");
        }
        if (string.Equals(FileManager.GetExtension(project.FullFileName), GumProjectSave.ProjectJsonExtension, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The project is already in JSON format.");
        }

        return FileManager.GetDirectory(project.FullFileName);
    }

    private ConvertProjectToJsonResult ConvertToJsonCore(GumProjectSave project, string sourceDirectory, string outputDirectory)
    {
        // ValidateAndGetSourceDirectory already rejected a project with no file name.
        string projectFullFileName = project.FullFileName!;
        string projectFileNameNoExtension = Path.GetFileNameWithoutExtension(projectFullFileName);
        string jsonProjectPath = outputDirectory + projectFileNameNoExtension + "." + GumProjectSave.ProjectJsonExtension;

        // GumProjectSave.Save dispatches XML vs JSON purely off the target path's extension, and
        // cascades to every Screen/Component/StandardElement (skipping IsSourceFileMissing stubs -
        // issue #3369). It does NOT cascade to Behaviors or element animations - those aren't part
        // of the project's own referenced-element save cascade, so this method converts them below.
        //
        // Every one of those cascaded writes must be registered with IgnoreNextChangeUntil first
        // (issue #4219) - otherwise the file watcher reacts to each write as an external change and
        // triggers a full element reload + tree-view refresh per file, mirroring the pattern already
        // used by FileCommands/ProjectManager when they save.
        string xmlProjectPath = projectFullFileName;
        IgnoreUpcomingElementWrites(project, outputDirectory);
        _fileWatchIgnoreList.IgnoreNextChangeUntil(jsonProjectPath);
        // The JSON elements list the .ganj sidecars ConvertAnimations writes below (#7981); the open project keeps
        // its .ganx list.
        Dictionary<ElementSave, List<string>> xmlAnimationFiles = project.AllElements.ToDictionary(
            element => element, element => element.AnimationFiles);
        foreach (ElementSave element in project.AllElements)
        {
            element.AnimationFiles = element.AnimationFiles.Select(ToJsonAnimationPath).ToList();
        }
        try
        {
            project.Save(jsonProjectPath, saveElements: true);
        }
        finally
        {
            foreach (KeyValuePair<ElementSave, List<string>> pair in xmlAnimationFiles)
            {
                pair.Key.AnimationFiles = pair.Value;
            }
        }

        ConvertProjectToJsonResult result = new ConvertProjectToJsonResult
        {
            ProjectFilePath = jsonProjectPath,
            ScreenCount = project.Screens.Count(s => !s.IsSourceFileMissing),
            ComponentCount = project.Components.Count(c => !c.IsSourceFileMissing),
            StandardElementCount = project.StandardElements.Count(s => !s.IsSourceFileMissing),
        };

        AddIfOnDisk(result.ConvertedXmlFiles, xmlProjectPath);
        foreach (ElementSave element in project.AllElements.Where(e => !e.IsSourceFileMissing))
        {
            AddIfOnDisk(result.ConvertedXmlFiles, GetElementXmlPath(element, sourceDirectory));
        }
        result.BehaviorCount = ConvertBehaviors(project, sourceDirectory, outputDirectory, result.ConvertedXmlFiles);
        result.AnimationCount = ConvertAnimations(project, sourceDirectory, outputDirectory, result.ConvertedXmlFiles);

        return result;
    }

    private static void AddIfOnDisk(List<FilePath> files, string path)
    {
        if (FileManager.FileExists(path))
        {
            files.Add(new FilePath(path));
        }
    }

    private void IgnoreUpcomingElementWrites(GumProjectSave project, string projectDirectory)
    {
        foreach (ScreenSave screen in project.Screens)
        {
            IgnoreElementJsonWrite(screen, projectDirectory);
        }
        foreach (ComponentSave component in project.Components)
        {
            IgnoreElementJsonWrite(component, projectDirectory);
        }
        foreach (StandardElementSave standard in project.StandardElements)
        {
            IgnoreElementJsonWrite(standard, projectDirectory);
        }
    }

    private void IgnoreElementJsonWrite(ElementSave element, string projectDirectory)
    {
        if (element.IsSourceFileMissing)
        {
            return;
        }

        string elementXmlPath = GetElementXmlPath(element, projectDirectory);
        _fileWatchIgnoreList.IgnoreNextChangeUntil(ToJsonSiblingPath(elementXmlPath));
    }

    private int ConvertBehaviors(GumProjectSave project, string sourceDirectory, string outputDirectory, List<FilePath> convertedXmlFiles)
    {
        int count = 0;

        foreach (BehaviorSave behavior in project.Behaviors)
        {
            if (behavior.IsSourceFileMissing)
            {
                continue;
            }

            BehaviorReference? reference = project.BehaviorReferences
                .FirstOrDefault(r => r.Name == behavior.Name);
            if (reference == null)
            {
                continue;
            }

            string relativeXmlPath = reference.GetRelativeFilePath(isJsonFormat: false);
            string jsonPath = ToJsonSiblingPath(outputDirectory + relativeXmlPath);
            _fileWatchIgnoreList.IgnoreNextChangeUntil(jsonPath);
            behavior.Save(jsonPath);
            AddIfOnDisk(convertedXmlFiles, sourceDirectory + relativeXmlPath);
            count++;
        }

        return count;
    }

    private int ConvertAnimations(GumProjectSave project, string sourceDirectory, string outputDirectory, List<FilePath> convertedXmlFiles)
    {
        int count = 0;

        foreach (ElementSave element in project.AllElements)
        {
            count += ConvertAnimationIfPresent(element, sourceDirectory, outputDirectory, convertedXmlFiles);
        }

        return count;
    }

    /// <summary>
    /// Converts <paramref name="element"/>'s <c>{ElementName}Animations.ganx</c> to
    /// <c>{ElementName}Animations.ganj</c> (see <c>GumService.LoadAnimationsFromProvider</c> for the
    /// same naming convention) when that file exists. The source <c>.ganx</c> is read from
    /// <paramref name="sourceDirectory"/> — the project's own directory, where that XML actually
    /// lives — while the <c>.ganj</c> is written under <paramref name="outputDirectory"/>, which
    /// differs from the source when converting to a throwaway copy elsewhere. Returns 1 when
    /// converted (adding the <c>.ganx</c> to <paramref name="convertedXmlFiles"/>), 0 otherwise.
    /// </summary>
    private int ConvertAnimationIfPresent(ElementSave element, string sourceDirectory, string outputDirectory, List<FilePath> convertedXmlFiles)
    {
        if (element.IsSourceFileMissing)
        {
            return 0;
        }

        string sourceElementXmlPath = GetElementXmlPath(element, sourceDirectory);
        string animationXmlPath = FileManager.RemoveExtension(sourceElementXmlPath) + ElementAnimationsSave.GetFileNameSuffix(isJsonFormat: false);

        if (!FileManager.FileExists(animationXmlPath))
        {
            return 0;
        }

        ElementAnimationsSave animations = ElementAnimationsSave.Load(animationXmlPath);
        string outputElementXmlPath = GetElementXmlPath(element, outputDirectory);
        string animationJsonPath = FileManager.RemoveExtension(outputElementXmlPath) + ElementAnimationsSave.GetFileNameSuffix(isJsonFormat: true);
        _fileWatchIgnoreList.IgnoreNextChangeUntil(animationJsonPath);
        GumJsonFileSerializer.WriteToFile(animationJsonPath, GumAnimationJsonFileSerializer.SerializeElementAnimations(animations));
        convertedXmlFiles.Add(new FilePath(animationXmlPath));

        return 1;
    }

    private static string ToJsonAnimationPath(string path) =>
        path.EndsWith("." + ElementAnimationsSave.FileExtension, StringComparison.OrdinalIgnoreCase)
            ? path.Substring(0, path.Length - ElementAnimationsSave.FileExtension.Length) + ElementAnimationsSave.JsonFileExtension
            : path;

    private string GetElementXmlPath(ElementSave element, string projectDirectory) =>
        projectDirectory + element.Subfolder + "/" + element.Name + "." + element.FileExtension;

    /// <summary>
    /// Every JSON sibling extension in this format is its XML counterpart with the trailing "x"
    /// swapped for "j" (behx-&gt;behj), matching the convention used throughout
    /// <see cref="GumJsonFileSerializer"/>/<see cref="BehaviorSave.Save"/>.
    /// </summary>
    private string ToJsonSiblingPath(string xmlPath) =>
        xmlPath.Substring(0, xmlPath.Length - 1) + "j";
}
