using System.IO;
using System.Linq;
using Gum.DataTypes;

namespace Gum.ProjectServices;

/// <summary>
/// Writes the Gum project for a new project: from a theme, the plain Forms template, or the empty standards.
/// The one place that choice is made, shared by the Gum-only and the platform paths.
/// </summary>
internal static class GumProjectTemplateWriter
{
    /// <param name="gumProjectPath">Absolute path ending in .gumj or .gumx.</param>
    /// <param name="includeFormsTemplate">Plain Forms controls; ignored when <paramref name="themeDirectory"/> is set.</param>
    /// <param name="themeDirectory">A Forms theme folder, which takes precedence.</param>
    /// <param name="includeDemoScreen">False removes the template's demo screen (its file, sidecars and reference).</param>
    internal static void Write(string gumProjectPath, bool includeFormsTemplate, string? themeDirectory, bool includeDemoScreen = true)
    {
        if (themeDirectory != null)
        {
            new FormsTemplateCreator().CreateFromTheme(gumProjectPath, themeDirectory);
        }
        else if (includeFormsTemplate)
        {
            new FormsTemplateCreator().Create(gumProjectPath);
        }
        else
        {
            new ProjectCreator().Create(gumProjectPath);
        }

        GumProjectSave project = NewProjectDefaults.Load(gumProjectPath);
        bool isChanged = NewProjectDefaults.Apply(project);
        if (!includeDemoScreen)
        {
            isChanged |= project.ScreenReferences.RemoveAll(reference => DemoScreenRule.IsDemoScreenName(reference.Name)) > 0;
        }
        if (isChanged)
        {
            project.Save(gumProjectPath, saveElements: false);
        }
        if (!includeDemoScreen)
        {
            DeleteDemoScreenFiles(gumProjectPath);
        }
    }

    // Deletes every file under Screens named for the demo screen (the screen and its animation sidecar) and any folder
    // that leaves empty (a theme's Screens/<Theme>).
    private static void DeleteDemoScreenFiles(string gumProjectPath)
    {
        string projectDirectory = Path.GetDirectoryName(gumProjectPath) ?? "";
        string screensDirectory = Path.Combine(projectDirectory, "Screens");
        if (!Directory.Exists(screensDirectory))
        {
            return;
        }

        foreach (string file in Directory.GetFiles(screensDirectory, "*", SearchOption.AllDirectories))
        {
            if (DemoScreenRule.IsDemoScreenFile(Path.GetRelativePath(projectDirectory, file)))
            {
                File.Delete(file);
            }
        }

        foreach (string directory in Directory.GetDirectories(screensDirectory, "*", SearchOption.AllDirectories)
                     .OrderByDescending(item => item.Length))
        {
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
    }
}
