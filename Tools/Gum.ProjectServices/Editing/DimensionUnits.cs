using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The units that a size is measured in.
/// </summary>
/// <param name="VariableName">
/// The units variable, named from the element that was asked about, such as <c>Title.HeightUnits</c>, or
/// <c>PlayerHealth.Fill.WidthUnits</c> for the units behind an exposed width.
/// </param>
/// <param name="Units">The units the size uses.</param>
public record SizeUnits(string VariableName, DimensionUnitType Units)
{
    /// <summary>The name of <see cref="Units"/>, as <c>setVariable</c> takes it.</summary>
    public string UnitsName => EnumNames.Get(Units);
}

/// <summary>
/// Finds the units of a size, which a number alone does not show.
/// </summary>
public static class DimensionUnits
{
    /// <summary>
    /// The units of <paramref name="variableName"/> as <paramref name="state"/> of <paramref name="element"/> shows it, or
    /// null when the variable is not a width or height. An exposed name gives the units of the size behind it.
    /// </summary>
    public static SizeUnits? Find(ElementSave element, StateSave state, string variableName)
    {
        if (!variableName.Contains('.'))
        {
            variableName = ElementSaveExtensionMethods.FindExposedVariable(element, variableName, out _)?.Name ?? variableName;
        }
        InstanceSave? instance = VariableSave.GetSourceObject(variableName) is { } instanceName
            ? VariableBehindName.FindInstance(element, instanceName)
            : null;
        VariableBehindName behind = new VariableBehindName(VariableSave.GetRootName(variableName), instance);
        if (behind.RootName is not ("Width" or "Height"))
        {
            return null;
        }

        string unitsName = behind.RootName + "Units";
        List<string> path = new List<string>();
        if (instance != null)
        {
            path.AddRange(behind.GetOwnerPath(instance));
            path.Add(behind.Instance!.Name);
        }
        object? units = behind.IsExposed
            ? new InnerInstanceValueReader().GetValue(element, state, path, unitsName)
            : state.GetValueRecursive(string.Join(".", path.Append(unitsName)));
        // A file stores units as a number.
        return units is DimensionUnitType or int
            ? new SizeUnits(string.Join(".", path.Append(unitsName)), (DimensionUnitType)units)
            : null;
    }
}
