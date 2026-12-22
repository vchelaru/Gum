using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using ToolsUtilities;

namespace Gum.ProjectServices.Upgrading;

/// <summary>Finds what an upgrade changes by upgrading a copy of the project with the code that does the real one.</summary>
internal static class UpgradeValueComparer
{
    /// <summary>
    /// The variables whose saved value changes when the project crosses <paramref name="version"/>, each as its element,
    /// variable and state. <paramref name="project"/> is left as it is.
    /// </summary>
    public static List<string> FindChangedValues(GumProjectSave project, GumProjectSave.GumxVersions version)
    {
        using BuiltInStateParents builtInStateParents = new BuiltInStateParents(project);
        GumProjectSave copy = Copy(project);
        using (ObjectFinder.UseOnThisThread(new ObjectFinder { GumProjectSave = copy }))
        {
            ProjectVersionRaiser.Raise(copy, (int)version - 1);
            Dictionary<StateSave, Dictionary<string, object?>> before = ReadValues(copy);
            ProjectVersionRaiser.Raise(copy, (int)version);
            Dictionary<StateSave, Dictionary<string, object?>> after = ReadValues(copy);

            List<string> changed = new List<string>();
            foreach (ElementSave element in copy.AllElements)
            {
                foreach (StateSave state in element.AllStates)
                {
                    changed.AddRange(before[state].Keys.Union(after[state].Keys)
                        .Where(name => IsChanged(before[state], after[state], name))
                        .Select(name => ProjectVersionEffects.DescribeVariable(element, state, name)));
                }
            }
            return changed;
        }
    }

    private static bool IsChanged(Dictionary<string, object?> before, Dictionary<string, object?> after, string name) =>
        before.TryGetValue(name, out object? old) != after.TryGetValue(name, out object? current) || !Equals(old, current);

    private static Dictionary<StateSave, Dictionary<string, object?>> ReadValues(GumProjectSave project)
    {
        Dictionary<StateSave, Dictionary<string, object?>> values = new Dictionary<StateSave, Dictionary<string, object?>>();
        foreach (StateSave state in project.AllElements.SelectMany(element => element.AllStates))
        {
            Dictionary<string, object?> stateValues = new Dictionary<string, object?>();
            foreach (VariableSave variable in state.Variables.Where(variable => variable.SetsValue))
            {
                stateValues[variable.Name] = variable.Value;
            }
            values[state] = stateValues;
        }
        return values;
    }

    private static GumProjectSave Copy(GumProjectSave project)
    {
        GumProjectSave copy = FileManager.CloneSaveObject(project);
        copy.FullFileName = project.FullFileName;
        copy.LocalizationFiles = project.LocalizationFiles.ToList();
        copy.Screens.AddRange(project.Screens.Select(FileManager.CloneSaveObject));
        copy.Components.AddRange(project.Components.Select(FileManager.CloneSaveObject));
        copy.StandardElements.AddRange(project.StandardElements.Select(FileManager.CloneSaveObject));
        copy.Behaviors.AddRange(project.Behaviors.Select(FileManager.CloneSaveObject));
        return copy;
    }
}
