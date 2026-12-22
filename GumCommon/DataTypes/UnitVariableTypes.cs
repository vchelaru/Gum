using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Converters;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.DataTypes;

/// <summary>
/// Units variables whose stored type is not the one their standard element (or custom variable) declares, such as a
/// <c>YUnits</c> stored as <see cref="GeneralUnitType"/>. The unit enums number their values differently, so a value
/// is only meaningful with its own type (#9510).
/// </summary>
internal static class UnitVariableTypes
{
    // Stops a circular base type, or a component that exposes a variable of its own kind.
    private const int MaxDeclarationDepth = 64;

    /// <summary>
    /// Gives every units variable in <paramref name="project"/> its declared type, converting the value to the same
    /// unit. A value the declared type has no counterpart for keeps its stored type. Only memory changes, and what a
    /// game draws does not, so this does not count as a load-time modification.
    /// </summary>
    public static void UseDeclaredTypes(GumProjectSave project)
    {
        ObjectFinder finder = new ObjectFinder { GumProjectSave = project };
        Dictionary<string, Type> typesByName = new Dictionary<string, Type>();
        foreach (StandardElementSave standard in project.StandardElements)
        {
            UseDeclaredTypes(standard, finder, typesByName: null);
            foreach (VariableSave variable in standard.DefaultState?.Variables ?? Enumerable.Empty<VariableSave>())
            {
                if (variable.Name != null && GetUnitType(variable.Type) is { } type)
                {
                    typesByName[variable.Name] = type;
                }
            }
        }
        foreach (ElementSave element in project.Screens.Cast<ElementSave>().Concat(project.Components))
        {
            UseDeclaredTypes(element, finder, typesByName);
        }
    }

    /// <summary>As the project overload, for one element of the project <see cref="ObjectFinder.Self"/> has.</summary>
    public static void UseDeclaredTypes(ElementSave element) =>
        UseDeclaredTypes(element, ObjectFinder.Self, typesByName: null);

    // typesByName, when given, has the standards' own units variables. One already stored with its standard's type is
    // skipped without looking its declaration up, which leaves almost nothing to look up in a normal project.
    private static void UseDeclaredTypes(ElementSave element, ObjectFinder finder, Dictionary<string, Type>? typesByName)
    {
        foreach (StateSave state in element.AllStates)
        {
            foreach (VariableSave variable in state.Variables)
            {
                if (variable.Name == null || GetUnitType(variable.Type) is not { } storedType)
                {
                    continue;
                }
                if (typesByName != null && typesByName.TryGetValue(variable.GetRootName(), out Type? usualType) && usualType == storedType)
                {
                    continue;
                }
                if (FindDeclaration(variable.Name, element, finder, 0) is { } declaration)
                {
                    UseType(variable, storedType, declaration);
                }
            }
        }
    }

    /// <summary>
    /// Gives the units variables of <paramref name="incoming"/>, a copy of <paramref name="source"/>, and of
    /// <paramref name="existing"/> the same types, so that equal units compare equal. A side whose project has no
    /// declaration uses the other's. A variable keeps its stored type, and so compares as different, when the projects
    /// declare different types or when a borrowed declaration would turn a size unit into a position unit or back, which
    /// loses the unit. A custom variable keeps the type it declares.
    /// </summary>
    public static void UseSameTypes(ElementSave incoming, ElementSave source, ObjectFinder sourceFinder,
        ElementSave existing, ObjectFinder existingFinder)
    {
        UseSameTypes(incoming, source, sourceFinder, existing, existingFinder);
        UseSameTypes(existing, existing, existingFinder, source, sourceFinder);

        static void UseSameTypes(ElementSave element, ElementSave own, ObjectFinder ownFinder, ElementSave other, ObjectFinder otherFinder)
        {
            foreach (VariableSave variable in element.AllStates.SelectMany(state => state.Variables))
            {
                if (variable.Name == null || variable.IsCustomVariable || GetUnitType(variable.Type) is not { } storedType)
                {
                    continue;
                }
                VariableSave? ownDeclaration = FindDeclaration(variable.Name, own, ownFinder, 0);
                VariableSave? otherDeclaration = FindDeclaration(variable.Name, other, otherFinder, 0);
                if ((ownDeclaration ?? otherDeclaration) is not { } declaration)
                {
                    continue;
                }
                Type? declaredType = GetUnitType(declaration.Type);
                bool keepsUnit = ownDeclaration == null
                    ? (storedType == typeof(DimensionUnitType)) == (declaredType == typeof(DimensionUnitType))
                    : otherDeclaration == null || GetUnitType(otherDeclaration.Type) == declaredType;
                if (keepsUnit)
                {
                    UseType(variable, storedType, declaration);
                }
            }
        }
    }

    /// <summary>
    /// The type to use for <paramref name="variableName"/> on <paramref name="element"/>: the declared one when
    /// <paramref name="storedType"/> is a unit type, otherwise <paramref name="storedType"/>.
    /// </summary>
    public static string? GetDeclaredType(string? storedType, string variableName, ElementSave element) =>
        GetUnitType(storedType) != null
        && FindDeclaration(variableName, element, ObjectFinder.Self, 0) is { } declaration
        && GetUnitType(declaration.Type) != null
            ? declaration.Type
            : storedType;

    /// <summary>
    /// Sets <paramref name="variable"/>'s type to its value's when both are unit types and they differ, so the number
    /// that is saved loads as the same unit.
    /// </summary>
    public static void MatchTypeToValue(VariableSave variable)
    {
        if (variable.Value is PositionUnitType or GeneralUnitType or DimensionUnitType
            && GetUnitType(variable.Type) is { } type && type != variable.Value.GetType())
        {
            variable.Type = variable.Value.GetType().Name;
        }
    }

    /// <summary>
    /// Whether a variable of <paramref name="type"/> is what a behavior that requires <paramref name="requiredType"/>
    /// asks for. <see cref="GeneralUnitType"/> has every unit, so a units variable with its own declared type meets it.
    /// </summary>
    public static bool MeetsRequirement(string? requiredType, string? type) =>
        type == requiredType || (GetUnitType(requiredType) == typeof(GeneralUnitType) && GetUnitType(type) != null);

    /// <summary>
    /// Whether both are unit types. Entries of one units variable can differ in type, since a value the declared type
    /// has no counterpart for keeps its stored type.
    /// </summary>
    public static bool AreUnitTypes(string? first, string? second) => GetUnitType(first) != null && GetUnitType(second) != null;

    private static Type? GetUnitType(string? typeName) => typeName switch
    {
        "PositionUnitType" or "Gum.Managers.PositionUnitType" => typeof(PositionUnitType),
        "GeneralUnitType" or "Gum.Converters.GeneralUnitType" => typeof(GeneralUnitType),
        "DimensionUnitType" or "Gum.DataTypes.DimensionUnitType" => typeof(DimensionUnitType),
        _ => null
    };

    // ObjectFinder.GetRootVariable returns the project's own .gutx entry, which can itself be stored with the wrong
    // type, and recurses without end on a circular base type, which a project being loaded can have.
    private static VariableSave? FindDeclaration(string name, ElementSave element, ObjectFinder finder, int depth)
    {
        List<VariableSave>? variables = element.DefaultState?.Variables;
        if (variables == null || depth > MaxDeclarationDepth)
        {
            return null;
        }
        if (element is StandardElementSave)
        {
            return Find(StandardElementsManager.Self.GetDefaultStateFor(element.Name, throwExceptionOnMissing: false)?.Variables, name)
                ?? Find(variables, name);
        }

        foreach (VariableSave variable in variables)
        {
            if (variable.ExposedAsName == name)
            {
                name = variable.Name;
                break;
            }
        }

        int dot = name.IndexOf('.');
        if (dot >= 0)
        {
            return element.GetInstance(name.Substring(0, dot)) is { } instance && finder.GetElementSave(instance) is { } type
                ? FindDeclaration(name.Substring(dot + 1), type, finder, depth + 1)
                : null;
        }
        if (Find(variables, name) is { IsCustomVariable: true } custom)
        {
            return custom;
        }
        return finder.GetBaseElement(element) is { } baseElement
            ? FindDeclaration(name, baseElement, finder, depth + 1)
            : null;
    }

    private static VariableSave? Find(List<VariableSave>? variables, string name)
    {
        foreach (VariableSave variable in variables ?? Enumerable.Empty<VariableSave>())
        {
            if (variable.Name == name)
            {
                return variable;
            }
        }
        return null;
    }

    private static void UseType(VariableSave variable, Type storedType, VariableSave declaration)
    {
        Type? declaredType = GetUnitType(declaration.Type);
        if (declaredType == null || declaredType == storedType)
        {
            return;
        }
        if (variable.Value != null)
        {
            if (Convert(variable.Value, declaredType, declaration.ExcludedValuesForEnum) is not { } converted)
            {
                return;
            }
            variable.Value = converted;
        }
        variable.Type = declaration.Type;
    }

    /// <summary>
    /// <paramref name="value"/> as the unit of <paramref name="declaredType"/> that the runtimes already read it as,
    /// or null when there is none.
    /// </summary>
    private static object? Convert(object value, Type declaredType, List<object> excludedValues)
    {
        if (value is not (PositionUnitType or GeneralUnitType or DimensionUnitType))
        {
            return null;
        }
        if (declaredType == typeof(DimensionUnitType))
        {
            // The runtimes read a size unit by its number, whatever enum it is.
            DimensionUnitType dimension = (DimensionUnitType)System.Convert.ToInt32(value);
            return Enum.IsDefined(typeof(DimensionUnitType), dimension) ? dimension : null;
        }
        if (!Enum.IsDefined(value.GetType(), value) || !UnitConverter.TryConvertToGeneralUnit(value, out GeneralUnitType general))
        {
            return null;
        }
        if (declaredType == typeof(GeneralUnitType))
        {
            return general;
        }

        // The standards exclude the other axis' units. A custom variable excludes nothing and takes either axis.
        bool isYAxis = excludedValues.Contains(PositionUnitType.PixelsFromLeft);
        PositionUnitType position = UnitConverter.ConvertToPositionUnit(general, isXAxis: !isYAxis);
        if (excludedValues.Count == 0 && UnitConverter.ConvertToGeneralUnit(position) != general)
        {
            position = UnitConverter.ConvertToPositionUnit(general, isXAxis: false);
        }
        return UnitConverter.ConvertToGeneralUnit(position) == general ? position : null;
    }
}
