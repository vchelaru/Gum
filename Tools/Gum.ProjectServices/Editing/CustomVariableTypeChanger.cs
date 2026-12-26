using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Changes a custom variable's type and converts every value stored for it, on the element, inheriting elements and
/// instances, and where it is exposed again.
/// </summary>
internal class CustomVariableTypeChanger
{
    private readonly LostVariableRemover _storedValues;

    public CustomVariableTypeChanger(IReferenceFinder referenceFinder)
    {
        _storedValues = new LostVariableRemover(referenceFinder, new VariableOverrideRemover(), new VariableDefinedByTypeLogic());
    }

    /// <summary>
    /// Changes the type. Changes nothing when a reference line uses the variable or a value has no exact counterpart.
    /// </summary>
    /// <exception cref="EditException">The type cannot change; the message says what to do first.</exception>
    public void ChangeType(ElementSave element, VariableSave variable, string type)
    {
        VariableChangeResponse stored = _storedValues.Find(element, variable.Name, variable.Name, variable);
        if (stored.VariableReferenceChanges.Count > 0)
        {
            IEnumerable<string> lines = stored.VariableReferenceChanges
                .Select(item => $"{item.VariableReferenceList.ValueAsIList[item.LineIndex]} in {item.VariableReferenceList.Name} ({item.Container})");
            throw new EditException($"\"{variable.Name}\" is used by a variable reference, so its type cannot change. "
                + $"Remove the line with setVariableReferences first:\n{string.Join("\n", lines)}");
        }

        List<(IStateContainer Container, StateSaveCategory? Category, StateSave State, VariableSave Variable)> entries =
            element.AllStates.SelectMany(state => state.Variables
                    .Where(item => item.Name == variable.Name)
                    .Select(item => ((IStateContainer)element, element.Categories.FirstOrDefault(category => category.States.Contains(state)), state, item)))
                .Concat(stored.VariableChanges.Select(change => (change.Container, change.Category, change.State, change.Variable)))
                .ToList();

        List<object?> converted = entries.Select(entry => entry.Variable.Value == null
            ? null
            : Convert(entry.Variable.Value, type) ?? throw new EditException(
                $"{(entry.Container as ElementSave)?.Name} [{(entry.Category == null ? "" : entry.Category.Name + "/")}{entry.State.Name}] sets "
                + $"\"{entry.Variable.ExposedAsName ?? entry.Variable.Name}\" to {FormatValue(entry.Variable.Value)}, which is not a valid {type}. "
                + "Change it with setVariable or remove it with clearVariable first.")).ToList();

        for (int i = 0; i < entries.Count; i++)
        {
            entries[i].Variable.Type = type;
            entries[i].Variable.Value = converted[i];
        }
    }

    private static string FormatValue(object value) =>
        value is string text ? $"\"{text}\"" : System.Convert.ToString(value, CultureInfo.InvariantCulture)!;

    /// <summary>The same value as another custom variable type, or null when that type cannot hold it exactly.</summary>
    private static object? Convert(object value, string type)
    {
        CultureInfo culture = CultureInfo.InvariantCulture;
        if (type == "string")
        {
            return System.Convert.ToString(value, culture);
        }
        return (value, type) switch
        {
            (float number, "int") => number == Math.Truncate(number) && number >= int.MinValue && number < -(float)int.MinValue ? (int)number : null,
            (int number, "float") => ((double)(float)number).Equals((double)number) ? (float)number : null,
            (string text, "int") => int.TryParse(text, NumberStyles.Integer, culture, out int number) ? number : null,
            (string text, "float") => float.TryParse(text, NumberStyles.Float, culture, out float number) && float.IsFinite(number) ? number : null,
            (string text, "bool") => bool.TryParse(text, out bool flag) ? flag : null,
            _ => null
        };
    }
}
