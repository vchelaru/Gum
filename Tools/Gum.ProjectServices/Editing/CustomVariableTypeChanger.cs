using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;

namespace Gum.ProjectServices.Editing;

/// <summary>A value that was cleared because the variable's new type cannot hold it.</summary>
/// <param name="Container">The element that stored the value.</param>
/// <param name="State">The state it was in.</param>
/// <param name="Name">The variable's name there, such as <c>Hud1.Score</c>.</param>
/// <param name="Value">The value it had.</param>
public record ClearedValue(ElementSave Container, StateSave State, string Name, object Value);

/// <summary>
/// Changes a custom variable's type and converts the values stored for it: the data change behind the tool's Edit
/// Variable, without the undo or saving.
/// </summary>
public interface ICustomVariableTypeChanger
{
    /// <summary>
    /// Why the type of <paramref name="variable"/> cannot change, or null when it can. A variable reference that uses
    /// it, or a name it is exposed again under, blocks.
    /// </summary>
    string? GetWhyCannotChangeType(ElementSave element, VariableSave variable);

    /// <summary>
    /// Gives <paramref name="variable"/> a new type and name everywhere it is stored: the element, inheriting elements,
    /// instances, and, for the type, where it is exposed again. Each value is converted, or cleared when the new type
    /// cannot hold it; the cleared ones are returned. Call it only when <see cref="GetWhyCannotChangeType"/> is null.
    /// </summary>
    /// <param name="element">The element that has the custom variable.</param>
    /// <param name="variable">The variable, in the element's default state.</param>
    /// <param name="newName">The new name, or the current one to keep it.</param>
    /// <param name="type">The new type.</param>
    /// <param name="changedElements">Receives the elements that changed.</param>
    /// <param name="observer">Told about each variable changed on another element.</param>
    IReadOnlyList<ClearedValue> ChangeType(ElementSave element, VariableSave variable, string newName, string type,
        HashSet<ElementSave> changedElements, IRenameChangeObserver? observer = null);
}

/// <inheritdoc/>
public class CustomVariableTypeChanger : ICustomVariableTypeChanger
{
    private readonly LostVariableRemover _storedValues;
    private readonly IRenameReferenceApplier _renames = new RenameReferenceApplier();

    public CustomVariableTypeChanger(IReferenceFinder referenceFinder)
    {
        _storedValues = new LostVariableRemover(referenceFinder, new VariableOverrideRemover(), new VariableDefinedByTypeLogic());
    }

    /// <inheritdoc/>
    public string? GetWhyCannotChangeType(ElementSave element, VariableSave variable)
    {
        List<VariableReferenceChange> lines = FindStored(element, variable).VariableReferenceChanges;
        return lines.Count == 0
            ? null
            : $"The type of \"{variable.Name}\" cannot change because it is used by:\n\n" + string.Join("\n", lines
                .Select(item => $"{item.VariableReferenceList.ValueAsIList[item.LineIndex]} in {item.VariableReferenceList.Name} ({item.Container})"));
    }

    /// <inheritdoc/>
    public IReadOnlyList<ClearedValue> ChangeType(ElementSave element, VariableSave variable, string newName, string type,
        HashSet<ElementSave> changedElements, IRenameChangeObserver? observer = null)
    {
        string oldName = variable.Name;
        VariableChangeResponse stored = FindStored(element, variable);
        List<(ElementSave Container, StateSave State, VariableSave Variable)> entries = element.AllStates
            .SelectMany(state => state.Variables.Where(item => item.Name == oldName).Select(item => (element, state, item)))
            .Concat(stored.VariableChanges
                .Where(change => change.Container is ElementSave)
                .Select(change => ((ElementSave)change.Container, change.State, change.Variable)))
            .ToList();

        List<ClearedValue> cleared = new List<ClearedValue>();
        List<(object? Token, VariableSave Variable)> captured = new List<(object?, VariableSave)>();
        foreach ((ElementSave container, StateSave state, VariableSave entry) in entries)
        {
            if (container != element)
            {
                captured.Add((observer?.BeforeChange(container, state, entry), entry));
            }
            object? converted = Convert(entry.Value, type);
            if (entry.Value != null && converted == null)
            {
                cleared.Add(new ClearedValue(container, state, entry.Name, entry.Value));
            }
            entry.Type = type;
            entry.Value = converted;
            changedElements.Add(container);
        }

        if (newName != oldName)
        {
            _renames.RenameVariable(element, oldName, newName, type, renameExposedName: false, stored, changedElements);
        }
        foreach ((object? token, VariableSave entry) in captured)
        {
            observer?.AfterChange(token, entry);
        }
        return cleared;
    }

    /// <summary>
    /// <paramref name="value"/> as <paramref name="type"/>, or null when that type cannot hold it. A value that already
    /// has the type is returned as it is: a stored value can have another type than its variable declares.
    /// </summary>
    public static object? Convert(object? value, string type)
    {
        if (value != null && HasType(value, type))
        {
            return value;
        }

        CultureInfo culture = CultureInfo.InvariantCulture;
        return (value, type) switch
        {
            (null, _) => null,
            (_, "string") => System.Convert.ToString(value, culture),
            (float number, "int") => number == Math.Truncate(number) && number >= int.MinValue && number < -(float)int.MinValue ? (int)number : null,
            (int number, "float") => (float)number,
            (string text, "int") => int.TryParse(text, NumberStyles.Integer, culture, out int number) ? number : null,
            (string text, "float") => float.TryParse(text, NumberStyles.Float, culture, out float number) && float.IsFinite(number) ? number : null,
            (string text, "bool") => bool.TryParse(text, out bool flag) ? flag : null,
            _ => null
        };
    }

    private static bool HasType(object value, string type)
    {
        string name = value switch
        {
            float => "float",
            int => "int",
            bool => "bool",
            string => "string",
            _ => value.GetType().Name
        };
        return type == name || type == value.GetType().FullName;
    }

    private VariableChangeResponse FindStored(ElementSave element, VariableSave variable) =>
        _storedValues.Find(element, variable.Name, variable.Name, variable);
}
