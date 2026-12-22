using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Upgrading;

/// <summary>
/// Writes the outline Circle and Rectangle drew with below
/// <see cref="GumProjectSave.GumxVersions.ShapeVariableExpansion"/>, so the variables that version adds do not
/// change how a project's shapes look. Only a version raise calls it: a load cannot tell whether a file at that
/// version or above that lacks the variables ever drew the old way.
/// </summary>
internal static class ShapeLookKeeper
{
    private static readonly string[] ColorChannels = { "Red", "Green", "Blue", "Alpha" };

    /// <summary>Call while <paramref name="project"/>'s standards still hold only the variables of the old version.</summary>
    public static void Keep(GumProjectSave project)
    {
        foreach (StandardElementSave standard in project.StandardElements.Where(standard => standard.Name is "Circle" or "Rectangle"))
        {
            StateSave? state = standard.States.FirstOrDefault();
            StateSave? builtIn = StandardElementsManager.Self.TryGetDefaultStateFor(standard.Name, throwExceptionOnMissing: false);
            if (state == null || builtIn == null)
            {
                continue;
            }

            // The old outline was 1 pixel wide and colored by Red, Green, Blue and Alpha.
            AddIfMissing(state, builtIn, "StrokeWidth", 1f);
            foreach (string channel in ColorChannels)
            {
                if (Find(state, channel) is { SetsValue: true, Value: { } oldColor })
                {
                    AddIfMissing(state, builtIn, "Stroke" + channel, oldColor);
                }
            }
        }
    }

    // Copies the built-in variable for its type and category.
    private static void AddIfMissing(StateSave state, StateSave builtIn, string variableName, object value)
    {
        if (Find(state, variableName) == null && Find(builtIn, variableName) is { } source)
        {
            VariableSave added = source.Clone();
            added.Value = value;
            state.Variables.Add(added);
        }
    }

    private static VariableSave? Find(StateSave state, string name) =>
        state.Variables.FirstOrDefault(variable => variable.Name == name);
}
