using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// What <c>gumcli describe</c> reports: the variables an element, or one of its instances, can set, and the
/// element's states and categories.
/// </summary>
public record ElementDescription
{
    /// <summary>The described element's name.</summary>
    public string Element { get; init; } = "";

    /// <summary>The described instance's name, or null when the element's own variables are listed.</summary>
    public string? Instance { get; init; }

    /// <summary>The element whose type defines the listed variables: the element itself, or the instance's type.</summary>
    public string Type { get; init; } = "";

    /// <summary>The variables, named as <c>setVariable</c> takes them and sorted by name.</summary>
    public IReadOnlyList<DescribedVariable> Variables { get; init; } = Array.Empty<DescribedVariable>();

    /// <summary>The element's uncategorized states.</summary>
    public IReadOnlyList<string> States { get; init; } = Array.Empty<string>();

    /// <summary>The element's categories and their states.</summary>
    public IReadOnlyList<DescribedCategory> Categories { get; init; } = Array.Empty<DescribedCategory>();

    /// <summary>The element's base type, or null for a standard element, an element with none, or an instance description.</summary>
    public string? BaseType { get; init; }

    /// <summary>The names of the behaviors the element implements, or null for an instance description.</summary>
    public IReadOnlyList<string>? Behaviors { get; init; }

    /// <summary>The element's instances in order, inherited ones included, or null for an instance description.</summary>
    public IReadOnlyList<DescribedInstance>? Instances { get; init; }

    /// <summary>The variables the element exposes, or null for an instance description.</summary>
    public IReadOnlyList<DescribedExposedVariable>? ExposedVariables { get; init; }

    /// <summary>The element's variable reference lines, or null for an instance description.</summary>
    public IReadOnlyList<DescribedVariableReferences>? VariableReferences { get; init; }

    /// <summary>The project's version (<see cref="GumProjectSave.Version"/>).</summary>
    public int ProjectVersion { get; init; }

    /// <summary>
    /// The standard variables the type has in newer project versions but not at <see cref="ProjectVersion"/>, left out of
    /// <see cref="Variables"/> because <c>setVariable</c> refuses them. Named like <see cref="Variables"/> and sorted by name.
    /// </summary>
    public IReadOnlyList<HiddenVariable> HiddenByVersion { get; init; } = Array.Empty<HiddenVariable>();

    /// <summary>
    /// This description with only what the element itself sets in its default state: no inherited or default values, no
    /// allowed values, and no variable references of category states.
    /// </summary>
    public ElementDescription ToShort() => this with
    {
        Variables = Variables
            .Where(variable => variable.Source == VariableValueSource.SetHere)
            .Select(variable => variable with { Values = null })
            .ToList(),
        HiddenByVersion = Array.Empty<HiddenVariable>(),
        VariableReferences = VariableReferences?.Where(references => references.Category == null).ToList()
    };
}

/// <summary>
/// What <c>gumcli describe --state</c> reports: what one state sets.
/// </summary>
/// <param name="Element">The element's name.</param>
/// <param name="Instance">The instance the values are limited to, or null for all of the state's values.</param>
/// <param name="State">The state, as <c>Category/State</c> or a bare name for an uncategorized state.</param>
/// <param name="Variables">The variables the state sets, named as <c>setVariable</c> takes them and sorted by name.</param>
/// <param name="VariableReferences">The state's variable reference lines.</param>
public record StateDescription(string Element, string? Instance, string State, IReadOnlyList<DescribedVariable> Variables,
    IReadOnlyList<DescribedVariableReferences> VariableReferences);

/// <summary>
/// A standard variable the project's version is too old for.
/// </summary>
/// <param name="Name">The name, prefixed with the instance name for an instance's variable.</param>
/// <param name="VersionNeeded">The lowest project version that has the variable.</param>
public record HiddenVariable(string Name, int VersionNeeded);

/// <summary>
/// An instance in an element.
/// </summary>
/// <param name="Name">The instance name.</param>
/// <param name="Type">The instance's base type.</param>
/// <param name="Parent">The instance's Parent variable, or null when it has none.</param>
/// <param name="DefinedByBase">True when the instance comes from the element's base type.</param>
/// <param name="Locked">True when the instance is locked in the tool.</param>
public record DescribedInstance(string Name, string Type, string? Parent, bool DefinedByBase, bool Locked);

/// <summary>
/// A variable an element exposes.
/// </summary>
/// <param name="Name">The exposed name other elements set.</param>
/// <param name="Variable">The instance variable it stands for, such as <c>Label.Text</c>.</param>
public record DescribedExposedVariable(string Name, string Variable);

/// <summary>
/// The variable reference lines one state holds for the element or for one of its instances.
/// </summary>
/// <param name="Instance">The instance the lines belong to, or null for the element's own.</param>
/// <param name="State">The state holding the lines.</param>
/// <param name="Category">The state's category, or null for an uncategorized state.</param>
/// <param name="Lines">The reference lines.</param>
public record DescribedVariableReferences(string? Instance, string State, string? Category, IReadOnlyList<string> Lines);

/// <summary>
/// A variable <c>setVariable</c> accepts.
/// </summary>
/// <param name="Name">The name, prefixed with the instance name for an instance's variable.</param>
/// <param name="Type">The variable's type.</param>
/// <param name="Values">The allowed values of an enum or state variable, or null when any value of the type is allowed.</param>
/// <param name="Value">The value in the default state, an enum's as its name, or null when it has none.</param>
/// <param name="Source">
/// Where the value comes from: <c>set here</c>, <c>from {component}</c>, <c>{standard} default</c> or
/// <c>state {category}/{state} of {element}</c>. Null when nothing sets the variable.
/// </param>
/// <param name="Units">The units of a width or height, or null for any other variable.</param>
public record DescribedVariable(string Name, string Type, IReadOnlyList<string>? Values, object? Value, string? Source, SizeUnits? Units);

/// <summary>
/// A category and its states.
/// </summary>
public record DescribedCategory(string Name, IReadOnlyList<string> States);

/// <summary>
/// Lists what an element or instance can set, from <see cref="IVariableDefinedByTypeLogic"/>, so the list matches
/// what <c>gumcli edit</c>'s <c>setVariable</c> accepts.
/// </summary>
public interface IElementDescriptionService
{
    /// <summary>
    /// Describes <paramref name="element"/>, or <paramref name="instance"/> in it. The instance's type must be in the
    /// project <see cref="ObjectFinder"/> resolves.
    /// </summary>
    ElementDescription Describe(ElementSave element, InstanceSave? instance);

    /// <summary>
    /// Describes what the state <paramref name="categorizedStateName"/> (<c>Category/State</c>, or a bare name for an
    /// uncategorized state) of <paramref name="element"/> sets, for <paramref name="instance"/> only when it is given.
    /// Null when the element has no such state.
    /// </summary>
    StateDescription? DescribeState(ElementSave element, InstanceSave? instance, string categorizedStateName);
}

/// <inheritdoc/>
public class ElementDescriptionService : IElementDescriptionService
{
    private readonly IVariableDefinedByTypeLogic _variableDefinedByType;
    private readonly ITypeResolver _typeResolver;

    public ElementDescriptionService(IVariableDefinedByTypeLogic variableDefinedByType, ITypeResolver typeResolver)
    {
        _variableDefinedByType = variableDefinedByType;
        _typeResolver = typeResolver;
    }

    /// <inheritdoc/>
    public ElementDescription Describe(ElementSave element, InstanceSave? instance)
    {
        ElementSave typeElement = instance == null
            ? element
            : ObjectFinder.Self.GetElementSave(instance)
                ?? throw new InvalidOperationException($"{instance.Name}'s type {instance.BaseType} is not in the project.");
        string prefix = instance == null ? "" : instance.Name + ".";

        // A variable the project's version hides is listed apart, with the version it needs: setVariable refuses it.
        List<DescribedVariable> variables = new List<DescribedVariable>();
        List<HiddenVariable> hiddenByVersion = new List<HiddenVariable>();
        foreach (DefinedVariable variable in _variableDefinedByType.GetVariablesDefinedByType(typeElement))
        {
            // An instance cannot set its component's Default Slot.
            if (instance != null && variable.Name == DefaultSlotRule.VariableName)
            {
                continue;
            }
            if (instance != null && ObjectFinder.Self.IsVariableHiddenRecursively(typeElement, variable.Name))
            {
                continue;
            }
            if (StandardVariableVersionGate.GetVersionNeeded(typeElement, variable.Name) is int versionNeeded)
            {
                hiddenByVersion.Add(new HiddenVariable(prefix + variable.Name, versionNeeded));
            }
            else
            {
                variables.Add(DescribeVariable(element, prefix + variable.Name, variable, typeElement));
            }
        }

        if (PolygonPoints.IsPoints(PolygonPoints.VariableName, typeElement, _variableDefinedByType)
            && (instance == null || !ObjectFinder.Self.IsVariableHiddenRecursively(typeElement, PolygonPoints.VariableName)))
        {
            variables.Add(DescribePoints(element, prefix + PolygonPoints.VariableName));
        }

        bool isElement = instance == null;
        return new ElementDescription
        {
            Element = element.Name,
            Instance = instance?.Name,
            Type = typeElement.Name,
            Variables = variables.OrderBy(variable => variable.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            ProjectVersion = ObjectFinder.Self.GumProjectSave?.Version ?? 0,
            HiddenByVersion = hiddenByVersion.OrderBy(variable => variable.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            States = element.States.Select(state => state.Name).ToList(),
            Categories = element.Categories
                .Select(category => new DescribedCategory(category.Name, category.States.Select(state => state.Name).ToList()))
                .ToList(),
            BaseType = isElement && !string.IsNullOrEmpty(element.BaseType) ? element.BaseType : null,
            Behaviors = isElement ? element.Behaviors.Select(behavior => behavior.BehaviorName ?? "").ToList() : null,
            Instances = isElement ? element.Instances.Select(item => DescribeInstance(element, item)).ToList() : null,
            ExposedVariables = isElement
                ? element.GetDefaultStateOrThrow().Variables
                    .Where(variable => !string.IsNullOrEmpty(variable.ExposedAsName))
                    .Select(variable => new DescribedExposedVariable(variable.ExposedAsName!, variable.Name))
                    .ToList()
                : null,
            VariableReferences = isElement ? DescribeReferences(element) : null
        };
    }

    /// <inheritdoc/>
    public StateDescription? DescribeState(ElementSave element, InstanceSave? instance, string categorizedStateName)
    {
        StateSave? state = AnimationStateLookup.FindState(categorizedStateName, element);
        if (state == null)
        {
            return null;
        }

        bool IsListed(string name) => instance == null || VariableSave.GetSourceObject(name) == instance.Name;

        List<DescribedVariable> variables = new List<DescribedVariable>();
        foreach (VariableSave variable in state.Variables.Where(item => item.IsAppliedWhenStateApplies(state) && IsListed(item.Name)))
        {
            ElementSave? typeElement = element;
            if (VariableSave.GetSourceObject(variable.Name) is { } instanceName)
            {
                typeElement = VariableBehindName.FindInstance(element, instanceName) is { } owner
                    ? ObjectFinder.Self.GetElementSave(owner)
                    : null;
            }
            DefinedVariable defined = (typeElement == null ? null : _variableDefinedByType.GetVariablesDefinedByType(typeElement)
                    .FirstOrDefault(item => item.Name == VariableSave.GetRootName(variable.Name)))
                ?? new DefinedVariable(variable.Name, variable.Type ?? "", null);
            variables.Add(new DescribedVariable(variable.Name, defined.Type, Values: null, ToNamedValue(variable.Value, GetEnumType(defined)),
                VariableValueSource.SetHere, DimensionUnits.Find(element, state, variable.Name)));
        }
        variables.AddRange(state.VariableLists
            .Where(list => VariableSave.GetRootName(list.Name) == PolygonPoints.VariableName && IsListed(list.Name))
            .Select(list => new DescribedVariable(list.Name, PolygonPoints.ItemType + "[]", Values: null, ToPointArrays(list),
                VariableValueSource.SetHere, Units: null)));

        return new StateDescription(element.Name, instance?.Name, categorizedStateName,
            variables.OrderBy(variable => variable.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            DescribeReferences(state, element.Categories.FirstOrDefault(category => category.States.Contains(state))?.Name)
                .Where(references => instance == null || references.Instance == instance.Name)
                .ToList());
    }

    private DescribedVariable DescribeVariable(ElementSave element, string name, DefinedVariable variable, ElementSave typeElement)
    {
        StateSave state = element.GetDefaultStateOrThrow();
        return new DescribedVariable(name, variable.Type, GetValues(variable, typeElement),
            ToNamedValue(state.GetValueRecursive(name), GetEnumType(variable)),
            VariableValueSource.Find(element, name), DimensionUnits.Find(element, state, name));
    }

    // A file stores an enum as its number; it is shown by the name setVariable takes.
    private static object? ToNamedValue(object? value, Type? enumType)
    {
        if (enumType != null && value is int number)
        {
            value = Enum.ToObject(enumType, number);
        }
        return value is Enum named ? EnumNames.Get(named) : value;
    }

    // The value is written the way setVariable takes it.
    private static DescribedVariable DescribePoints(ElementSave element, string name)
    {
        VariableListSave? list = element.GetDefaultStateOrThrow().GetVariableListRecursive(name);
        return new DescribedVariable(name, PolygonPoints.ItemType + "[]", Values: null, list == null ? null : ToPointArrays(list),
            list == null ? null : VariableValueSource.FindOwner(element, list), Units: null);
    }

    private static float[][] ToPointArrays(VariableListSave list) =>
        list.ValueAsIList.OfType<Vector2>().Select(point => new[] { point.X, point.Y }).ToArray();

    private static DescribedInstance DescribeInstance(ElementSave element, InstanceSave instance)
    {
        string? parent = element.GetDefaultStateOrThrow().GetValueRecursive(instance.Name + ".Parent") as string;
        return new DescribedInstance(instance.Name, instance.BaseType, string.IsNullOrEmpty(parent) ? null : parent,
            instance.DefinedByBase, instance.Locked);
    }

    private static List<DescribedVariableReferences> DescribeReferences(ElementSave element) =>
        element.States.SelectMany(state => DescribeReferences(state, null))
            .Concat(element.Categories.SelectMany(category => category.States.SelectMany(state => DescribeReferences(state, category.Name))))
            .ToList();

    private static IEnumerable<DescribedVariableReferences> DescribeReferences(StateSave state, string? category)
    {
        foreach (VariableListSave list in state.VariableLists.Where(list => list.Name.EndsWith("VariableReferences", StringComparison.Ordinal)))
        {
            string? instanceName = list.Name == "VariableReferences" ? null : list.Name.Substring(0, list.Name.Length - ".VariableReferences".Length);
            List<string> lines = list.ValueAsIList.OfType<string>().ToList();
            if (lines.Count > 0)
            {
                yield return new DescribedVariableReferences(instanceName, state.Name, category, lines);
            }
        }
    }

    private IReadOnlyList<string>? GetValues(DefinedVariable variable, ElementSave typeElement)
    {
        if (variable.Category != null)
        {
            return variable.Category.States.Select(state => state.Name).ToList();
        }
        if (variable.Name == "State")
        {
            return new[] { typeElement }.Concat(ObjectFinder.Self.GetBaseElements(typeElement))
                .SelectMany(inChain => inChain.States)
                .Select(state => state.Name)
                .Distinct()
                .ToList();
        }

        Type? type = GetEnumType(variable);
        if (type == typeof(PositionUnitType))
        {
            return Enum.GetValues<PositionUnitType>()
                .Where(unit => UnitAxis.CanSet(typeElement, variable.Name, unit))
                .Select(unit => unit.ToString())
                .ToList();
        }
        return type == null ? null : EnumNames.GetAll(type).ToList();
    }

    private Type? GetEnumType(DefinedVariable variable)
    {
        // A category can share its name with an enum, and its state variable has the category's name as its type.
        if (variable.Category != null || string.IsNullOrEmpty(variable.Type))
        {
            return null;
        }
        Type? type = _typeResolver.GetTypeFromString(variable.Type);
        type = type == null ? null : Nullable.GetUnderlyingType(type) ?? type;
        return type is { IsEnum: true } ? type : null;
    }
}
