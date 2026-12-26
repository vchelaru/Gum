using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// What <c>gumcli edit</c> prints about the values it set: the result of each relative change, a polygon outline left
/// open, and what a texture's values also set.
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

    // The names a set variable had until the reaction to a later edit changed or removed it.
    private readonly Dictionary<EditedValue, string> _namesReplaced = new Dictionary<EditedValue, string>();

    private readonly List<string> _cleared = new List<string>();

    /// <summary>Forgets the values of an earlier operations file.</summary>
    public void Clear()
    {
        _values.Clear();
        _valuesBefore.Clear();
        _followingValues.Clear();
        _namesReplaced.Clear();
        _cleared.Clear();
    }

    /// <summary>Records a variable that was set.</summary>
    /// <param name="valueBefore">The value a relative change added to, or null when the value was set outright.</param>
    public void Add(ElementSave element, StateSave state, InstanceSave? instance, string variableName, object? valueBefore)
    {
        EditedValue edited = new EditedValue(element, state, instance, VariableSave.GetRootName(variableName));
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

    /// <summary>
    /// Records which set variables the reaction to <paramref name="edits"/> changed or removed. An edit of the variable
    /// itself starts it over.
    /// </summary>
    /// <param name="valuesBefore">The values of <paramref name="state"/> after the edits and before the reaction.</param>
    public void AddReaction(ElementSave element, StateSave state, IReadOnlyDictionary<string, object?> valuesBefore,
        IReadOnlyList<EditedMember> edits)
    {
        foreach (EditedValue edited in _values.Where(item => item.Element == element && item.State == state))
        {
            if (edits.Any(item => item.QualifiedName == edited.Name))
            {
                _namesReplaced.Remove(edited);
            }
            else if (valuesBefore.TryGetValue(edited.Name, out object? before) && before is string name
                && !Equals(state.GetVariableSave(edited.Name)?.Value, name))
            {
                _namesReplaced.TryAdd(edited, name);
            }
        }
    }

    /// <summary>The category states that were set, with the value each was given.</summary>
    public IReadOnlyList<StoredState> GetStoredStates(GumProjectSave project)
    {
        List<StoredState> states = new List<StoredState>();
        foreach (EditedValue edited in _values.Where(item => StillExists(project, item)))
        {
            VariableBehindName behind = new VariableBehindName(edited.RootName, edited.Instance);
            ElementSave? typeElement = behind.Instance == null ? edited.Element : ObjectFinder.Self.GetElementSave(behind.Instance);
            object? given = _namesReplaced.TryGetValue(edited, out string? replaced) ? replaced : edited.State.GetVariableSave(edited.Name)?.Value;
            if (typeElement == null || given is not string value
                || !new VariableSave { Name = behind.RootName }.IsState(typeElement, out _, out StateSaveCategory? category) || category == null)
            {
                continue;
            }
            List<string> path = new List<string>();
            if (edited.Instance != null)
            {
                path.AddRange(behind.GetOwnerPath(edited.Instance));
                path.Add(behind.Instance!.Name);
            }
            states.Add(new StoredState(edited.Element, edited.State, edited.Name, value, path, category.Name));
        }
        return states;
    }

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
            if (value == null || !_valuesBefore.TryGetValue(edited, out object? before))
            {
                continue;
            }

            SizeUnits? units = DimensionUnits.Find(edited.Element, edited.State, edited.Name);
            string measuredIn = "";
            if (units != null && units.Units != DimensionUnitType.Absolute)
            {
                string meaning = UnitMeanings.Dimensions.TryGetValue(units.Units, out string? found) ? $": {found}" : "";
                measuredIn = $" ({units.VariableName} = {units.UnitsName}{meaning})";
            }
            yield return $"{DescribeOwner(edited)}: {edited.Name} {Format(before)} -> {Format(value)}{measuredIn}";
        }
    }

    private static bool StillExists(GumProjectSave project, EditedValue edited) =>
        project.AllElements.Contains(edited.Element)
        && edited.Element.AllStates.Contains(edited.State)
        && (edited.Instance == null || edited.Element.Instances.Contains(edited.Instance));

    private static string DescribeOwner(EditedValue edited) => DescribeOwner(edited.Element, edited.State);

    /// <summary>The name of <paramref name="element"/>, with the state when it is not the default one.</summary>
    public static string DescribeOwner(ElementSave element, StateSave state)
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
