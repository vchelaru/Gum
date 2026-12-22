using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Tells whether an edit set something in a category: it added a state, or gave a state a value it did not have.
/// A removal, an emptied list, a reset, a rename and a different order of the variables do not count.
/// </summary>
internal class CategoryEditDetector
{
    private readonly ElementSave _before;
    private readonly Func<StateSave, string, object?> _getFillValue;
    private readonly List<(string Old, string New)> _renames = new List<(string Old, string New)>();

    /// <param name="element">The edited element.</param>
    /// <param name="before">A copy of the element from before the edit.</param>
    /// <param name="getFillValue">The value a state of the category would be given for a variable or list if it lacked it.</param>
    public CategoryEditDetector(ElementSave element, ElementSave before, Func<StateSave, string, object?> getFillValue)
    {
        _getFillValue = getFillValue;
        _before = before;
        AddRename(new[] { before.Name }, new[] { element.Name });
        AddRename(before.Instances.Select(item => item.Name), element.Instances.Select(item => item.Name));
        AddRename(before.Categories.Select(item => item.Name), element.Categories.Select(item => item.Name));
        // The variable that selects a state of the category is named after it.
        AddRename(before.Categories.Select(item => item.Name + "State"), element.Categories.Select(item => item.Name + "State"));
        foreach (StateSaveCategory category in element.Categories)
        {
            AddRename(FindBefore(category)?.States.Select(item => item.Name) ?? Array.Empty<string>(),
                category.States.Select(item => item.Name));
        }
        AddRename(GetOwnVariableNames(before), GetOwnVariableNames(element));
    }

    /// <summary>
    /// Whether the edit added <paramref name="category"/> or a state to it, or set a value in one of its states.
    /// Setting what the state would be given anyway is what a reset does, so it does not count.
    /// </summary>
    public bool HasNewStateOrValue(StateSaveCategory category) =>
        FindBefore(category) is not { } categoryBefore ||
        category.States.Any(state => FindBefore(state, categoryBefore) is not { } stateBefore || HasNewValue(state, stateBefore));

    /// <summary>The variables and lists the edit removed from a state of <paramref name="category"/>.</summary>
    public HashSet<string> GetRemovedNames(StateSaveCategory category)
    {
        HashSet<string> removed = new HashSet<string>();
        if (FindBefore(category) is { } categoryBefore)
        {
            foreach (StateSave state in category.States)
            {
                if (FindBefore(state, categoryBefore) is { } stateBefore)
                {
                    HashSet<string> namesNow = GetSetNames(state).ToHashSet();
                    removed.UnionWith(GetSetNames(stateBefore).Where(name => !namesNow.Contains(name)).Select(Rename)
                        .Where(name => !namesNow.Contains(name)));
                }
            }
        }
        return removed;
    }

    /// <summary>
    /// The variables the edit added to <paramref name="state"/> with the value a fill gives: the edit spread them to it
    /// from another state, so the state never stored them.
    /// </summary>
    public IEnumerable<string> GetNamesSpreadByEdit(StateSaveCategory category, StateSave state)
    {
        StateSave? stateBefore = FindBefore(category) is { } categoryBefore ? FindBefore(state, categoryBefore) : null;
        HashSet<string> namesBefore = stateBefore == null
            ? new HashSet<string>()
            : GetSetNames(stateBefore).SelectMany(name => new[] { name, Rename(name) }).ToHashSet();
        return state.Variables.Where(variable => variable.SetsValue && !namesBefore.Contains(variable.Name) &&
            IsSame(_getFillValue(state, variable.Name), variable.Value)).Select(variable => variable.Name);
    }

    private static IEnumerable<string> GetSetNames(StateSave state) =>
        state.Variables.Where(item => item.SetsValue).Select(item => item.Name).Concat(state.VariableLists.Select(item => item.Name));

    private StateSaveCategory? FindBefore(StateSaveCategory category) =>
        _before.Categories.FirstOrDefault(item => item.Name == category.Name) ??
        _before.Categories.FirstOrDefault(item => Rename(item.Name) == category.Name);

    private StateSave? FindBefore(StateSave state, StateSaveCategory categoryBefore) =>
        categoryBefore.States.FirstOrDefault(item => item.Name == state.Name) ??
        categoryBefore.States.FirstOrDefault(item => Rename(item.Name) == state.Name);

    private bool HasNewValue(StateSave state, StateSave before)
    {
        // The first of two entries with one name is the one that counts, as in GetVariableSave.
        Dictionary<string, object?> valuesBefore = new Dictionary<string, object?>();
        Dictionary<string, List<object?>> listsBefore = new Dictionary<string, List<object?>>();
        foreach (Func<string, string> getName in new Func<string, string>[] { name => name, Rename })
        {
            foreach (VariableSave variable in before.Variables.Where(item => item.SetsValue))
            {
                valuesBefore.TryAdd(getName(variable.Name), variable.Value);
            }
            foreach (VariableListSave variableList in before.VariableLists)
            {
                listsBefore.TryAdd(getName(variableList.Name), GetItems(variableList.ValueAsIList));
            }
        }

        // The fill value is looked up last: only a changed value needs it.
        return state.Variables.Any(variable => variable.SetsValue && variable.Value != null &&
                !(valuesBefore.TryGetValue(variable.Name, out object? value) && IsSame(value, variable.Value)) &&
                !IsSame(_getFillValue(state, variable.Name), variable.Value)) ||
            state.VariableLists.Any(variableList => variableList.ValueAsIList is { Count: > 0 } &&
                !(listsBefore.TryGetValue(variableList.Name, out List<object?>? items) && IsSameList(items, GetItems(variableList.ValueAsIList))) &&
                !IsWhatAResetGives(state, variableList));
    }

    // A state is given only the reference lines of the default state that write nothing it stores.
    private bool IsWhatAResetGives(StateSave state, VariableListSave variableList)
    {
        if (_getFillValue(state, variableList.Name) is not IList defaultList)
        {
            return false;
        }
        List<object?> defaultItems = GetItems(defaultList);
        List<object?> items = GetItems(variableList.ValueAsIList);
        return variableList.GetRootName() == "VariableReferences"
            ? items.All(item => defaultItems.Any(defaultItem => IsSame(defaultItem, item)))
            : IsSameList(defaultItems, items);
    }

    private bool IsSameList(List<object?> before, List<object?> now) =>
        before.Count == now.Count && before.Zip(now, IsSame).All(isSame => isSame);

    // A name inside text (a Parent, a reference line) follows a rename too.
    private bool IsSame(object? before, object? now) =>
        Equals(before, now) ||
        (before is string textBefore && now is string && Rename(textBefore).Equals(now)) ||
        // An enum is held as its number or as the enum, depending on where the copy came from.
        (before is not (null or string) && now is not (null or string) && before.GetType() != now.GetType() && (before is Enum || now is Enum) &&
            Convert.ToInt64(before) == Convert.ToInt64(now));

    private string Rename(string text)
    {
        foreach ((string oldName, string newName) in _renames)
        {
            text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(oldName)}(?!\w)", _ => newName);
        }
        return text;
    }

    // One name gone and one new among otherwise equal names is a rename.
    private void AddRename(IEnumerable<string?> before, IEnumerable<string?> now)
    {
        List<string> namesBefore = before.OfType<string>().ToList();
        List<string> namesNow = now.OfType<string>().ToList();
        List<string> gone = namesBefore.Except(namesNow).ToList();
        List<string> added = namesNow.Except(namesBefore).ToList();
        if (gone.Count == 1 && added.Count == 1 && !_renames.Contains((gone[0], added[0])))
        {
            _renames.Add((gone[0], added[0]));
        }
    }

    // Custom variables, and the names instance variables are exposed as.
    private static IEnumerable<string?> GetOwnVariableNames(ElementSave element) =>
        element.DefaultState?.Variables.Where(item => item.IsCustomVariable || !string.IsNullOrEmpty(item.ExposedAsName))
            .Select(item => string.IsNullOrEmpty(item.ExposedAsName) ? item.Name : item.ExposedAsName) ?? Array.Empty<string?>();

    private static List<object?> GetItems(IList? list) => list?.Cast<object?>().ToList() ?? new List<object?>();
}
