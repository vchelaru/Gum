using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Finds position units a variable cannot use: those of the other axis, such as
/// <see cref="PositionUnitType.PixelsFromLeft"/> for <c>YUnits</c> or <c>GradientY1Units</c>, and those it ignores, such
/// as <see cref="PositionUnitType.PixelsFromBaseline"/> for a gradient. Every such variable has the type
/// <see cref="PositionUnitType"/>, so the type allows them. Layout reads a unit of the other axis as its counterpart on
/// the variable's own axis, so one that is already stored keeps working; only new writes are refused.
/// </summary>
internal static class UnitAxis
{
    /// <summary>
    /// Why <paramref name="variableName"/> on <paramref name="element"/> (<c>Instance.Variable</c> for an instance's
    /// variable) cannot be set to <paramref name="value"/>, or null when it can or the value is not a position unit.
    /// </summary>
    public static string? GetWhyCannotSet(ElementSave element, string variableName, object? value, string displayName)
    {
        if (value is not PositionUnitType unit || CanSet(element, variableName, unit))
        {
            return null;
        }
        // The inverted center is obsolete: a file that has it still works, but nobody should be sent to it.
        IEnumerable<string> suggested = Enum.GetValues<PositionUnitType>()
            .Where(candidate => candidate != PositionUnitType.PixelsFromCenterYInverted && CanSet(element, variableName, candidate))
            .Select(candidate => candidate.ToString());
        string reason = !IsOtherAxis(element, variableName, unit) ? "which it ignores"
            : IsXAxisUnit(unit) ? "which is an X-axis unit"
            : "which is a Y-axis unit";
        return $"\"{displayName}\" cannot be set to {unit}, {reason}. Use one of: {string.Join(", ", suggested)}.";
    }

    /// <summary>Whether <paramref name="variableName"/> can use <paramref name="unit"/>.</summary>
    public static bool CanSet(ElementSave element, string variableName, PositionUnitType unit) =>
        !IsOtherAxis(element, variableName, unit)
        && ObjectFinder.Self.GetRootVariable(variableName, element)?.ExcludedValuesForEnum.Contains(unit) != true;

    /// <summary>Whether <paramref name="unit"/> measures the axis that <paramref name="variableName"/> does not.</summary>
    public static bool IsOtherAxis(ElementSave element, string variableName, PositionUnitType unit)
    {
        // The standards' defaults exclude the other axis' units from each unit variable, which gives its axis.
        // A custom variable of this type excludes nothing and takes any unit.
        List<object>? excluded = ObjectFinder.Self.GetRootVariable(variableName, element)?.ExcludedValuesForEnum;
        return excluded != null
            && excluded.Contains(IsXAxisUnit(unit) ? PositionUnitType.PixelsFromLeft : PositionUnitType.PixelsFromTop);
    }

    private static bool IsXAxisUnit(PositionUnitType unit)
    {
        GeneralUnitType general = UnitConverter.ConvertToGeneralUnit(unit);
        return UnitConverter.ConvertToPositionUnit(general, isXAxis: true) == unit
            && UnitConverter.ConvertToPositionUnit(general, isXAxis: false) != unit;
    }
}
