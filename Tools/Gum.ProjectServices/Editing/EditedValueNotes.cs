using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// What <c>gumcli edit</c> prints about the values it set: the result of each relative change, the units of each size
/// that is probably not what was meant, a polygon outline left open, and what a texture's values
/// also set.
/// </summary>
internal sealed class EditedValueNotes
{
    private sealed record EditedValue(ElementSave Element, StateSave State, InstanceSave? Instance, string RootName)
    {
        // A later operation can rename the instance.
        public string Name => Qualify(RootName);

        public string Qualify(string rootName) => Instance == null ? rootName : $"{Instance.Name}.{rootName}";
    }

    // In the order they were first set. The value is what a relative change started from, or null for a plain one.
    private readonly List<EditedValue> _values = new List<EditedValue>();
    private readonly Dictionary<EditedValue, object> _valuesBefore = new Dictionary<EditedValue, object>();

    private readonly Dictionary<EditedValue, IReadOnlyList<FollowingValue>> _followingValues = new Dictionary<EditedValue, IReadOnlyList<FollowingValue>>();

    // Which of a size's two halves the operations gave. Someone who gave both chose what the number means.
    private readonly HashSet<EditedValue> _numbersSet = new HashSet<EditedValue>();
    private readonly HashSet<EditedValue> _unitsSet = new HashSet<EditedValue>();

    private readonly List<string> _cleared = new List<string>();

    /// <summary>Forgets the values of an earlier operations file.</summary>
    public void Clear()
    {
        _values.Clear();
        _valuesBefore.Clear();
        _followingValues.Clear();
        _numbersSet.Clear();
        _unitsSet.Clear();
        _cleared.Clear();
    }

    /// <summary>Records a variable that was set. New units change what the size means, so they record the size.</summary>
    /// <param name="valueBefore">The value a relative change added to, or null when the value was set outright.</param>
    public void Add(ElementSave element, StateSave state, InstanceSave? instance, string variableName, object? valueBefore)
    {
        string rootName = VariableSave.GetRootName(variableName);
        bool isUnits = rootName is "WidthUnits" or "HeightUnits";
        EditedValue edited = new EditedValue(element, state, instance, isUnits ? rootName.Substring(0, rootName.Length - "Units".Length) : rootName);
        (isUnits ? _unitsSet : _numbersSet).Add(edited);
        if (!_values.Contains(edited))
        {
            _values.Add(edited);
        }
        if (valueBefore != null)
        {
            _valuesBefore.TryAdd(edited, valueBefore);
        }
    }

    /// <summary>Records what setting a variable also set, after <see cref="Add"/> recorded the variable.</summary>
    public void AddFollowing(ElementSave element, StateSave state, InstanceSave? instance, string variableName,
        IReadOnlyList<FollowingValue> values) =>
        _followingValues[new EditedValue(element, state, instance, VariableSave.GetRootName(variableName))] = values;

    /// <summary>Records a value that was cleared because its variable changed to <paramref name="type"/>.</summary>
    public void AddCleared(ClearedValue cleared, string type) =>
        _cleared.Add($"{DescribeOwner(cleared.Container, cleared.State)}: {cleared.Name} was cleared, because {Format(cleared.Value)} is not a valid {type}.");

    /// <summary>One line per value worth showing, as the project is after every operation.</summary>
    public IEnumerable<string> GetLines(GumProjectSave project)
    {
        foreach (string line in _cleared)
        {
            yield return line;
        }
        foreach (EditedValue edited in _values.Where(item => StillExists(project, item)))
        {
            object? value = edited.State.GetValueRecursive(edited.Name);
            if (value is List<Vector2> points && !PolygonPoints.IsClosed(points))
            {
                yield return $"{DescribeOwner(edited)}: {edited.Name} is an open outline. To close it, end with the first point.";
                continue;
            }
            if (value != null && _followingValues.TryGetValue(edited, out IReadOnlyList<FollowingValue>? following))
            {
                // A later operation can have changed them.
                List<string> kept = following
                    .Where(item => Equals(edited.State.GetValueRecursive(edited.Qualify(item.Name)), item.Value))
                    .Select(item => $"{item.Name} = {Format(item.Value)}").ToList();
                if (kept.Count > 0)
                {
                    yield return $"{DescribeOwner(edited)}: {edited.Name} = {Format(value)} also set {string.Join(", ", kept)}";
                }
                continue;
            }
            SizeUnits? units = DimensionUnits.Find(edited.Element, edited.State, edited.Name);
            bool isRelativeChange = _valuesBefore.TryGetValue(edited, out object? before);
            bool showsUnits = units != null && (isRelativeChange
                ? units.Units != DimensionUnitType.Absolute
                : value is float number && IsLikelyMistake(number, units.Units, _numbersSet.Contains(edited), _unitsSet.Contains(edited)));
            if (value == null || (!isRelativeChange && !showsUnits))
            {
                continue;
            }

            string change = isRelativeChange ? $"{Format(before!)} -> {Format(value)}" : $"= {Format(value)}";
            string meaning = showsUnits && UnitMeanings.Dimensions.TryGetValue(units!.Units, out string? found) ? $": {found}" : "";
            string measuredIn = showsUnits ? $" ({units!.VariableName} = {units.UnitsName}{meaning})" : "";
            yield return $"{DescribeOwner(edited)}: {edited.Name} {change}{measuredIn}";
        }
    }

    // The mistake is a number meant as pixels in units that are not, or new units on an old number.
    private static bool IsLikelyMistake(float value, DimensionUnitType units, bool gaveNumber, bool gaveUnits) => units switch
    {
        DimensionUnitType.Absolute or DimensionUnitType.ScreenPixel or DimensionUnitType.AbsoluteMultipliedByFontScale => false,
        // 0 fits or fills, and less leaves a margin.
        DimensionUnitType.RelativeToParent or DimensionUnitType.RelativeToChildren or DimensionUnitType.RelativeToMaxParentOrChildren => value > 0,
        // The others are a share or a percentage. A 100 that was pixels fills the parent under new units.
        _ when !gaveNumber => true,
        DimensionUnitType.Ratio => !gaveUnits && value != 1,
        _ => !gaveUnits && value != 100,
    };

    private static bool StillExists(GumProjectSave project, EditedValue edited) =>
        project.AllElements.Contains(edited.Element)
        && edited.Element.AllStates.Contains(edited.State)
        && (edited.Instance == null || edited.Element.Instances.Contains(edited.Instance));

    private static string DescribeOwner(EditedValue edited) => DescribeOwner(edited.Element, edited.State);

    private static string DescribeOwner(ElementSave element, StateSave state)
    {
        if (state == element.DefaultState)
        {
            return element.Name;
        }
        StateSaveCategory? category = element.Categories.FirstOrDefault(item => item.States.Contains(state));
        return $"{element.Name} [{(category == null ? "" : category.Name + "/")}{state.Name}]";
    }

    private static string Format(object value) => Convert.ToString(value, CultureInfo.InvariantCulture)!;
}
