using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Finds the standard variables a project's version hides: ones the built-in defaults tag with a
/// <see cref="VariableSave.MinimumGumxVersion"/> above the project's version, which the load's back-fill
/// therefore left out of the project's standard element.
/// </summary>
internal static class StandardVariableVersionGate
{
    /// <summary>
    /// Returns the project version that adds <paramref name="variableName"/> to <paramref name="typeElement"/>'s
    /// root standard element, or null when the project already has it or no version gates it.
    /// </summary>
    public static int? GetVersionNeeded(ElementSave typeElement, string variableName)
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        StandardElementSave? rootStandard = ObjectFinder.Self.GetRootStandardElementSave(typeElement);
        if (project == null || rootStandard == null
            || rootStandard.DefaultState?.Variables.Any(variable => variable.Name == variableName) == true)
        {
            return null;
        }
        VariableSave? builtIn = StandardElementsManager.Self
            .TryGetDefaultStateFor(rootStandard.Name, throwExceptionOnMissing: false)?
            .Variables.FirstOrDefault(variable => variable.Name == variableName);
        return builtIn != null && builtIn.MinimumGumxVersion > project.Version ? builtIn.MinimumGumxVersion : null;
    }
}
