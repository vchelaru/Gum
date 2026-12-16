using System.Collections.Generic;

namespace StateAnimationPlugin.ViewModels;

/// <summary>One row of the keyframe State picker: a category header or a state to pick.</summary>
public sealed class StatePickerRow
{
    private StatePickerRow(string text, string? stateName)
    {
        Text = text;
        StateName = stateName;
    }

    /// <summary>The row text: the category name for a header, else the state name without its category.</summary>
    public string Text { get; }

    /// <summary>The keyframe state name the row picks ("Category/State" or uncategorized), or null for a header.</summary>
    public string? StateName { get; }

    /// <summary>True for a category header, which cannot be picked.</summary>
    public bool IsHeader => StateName == null;

    /// <summary>True for a state row, which can be picked.</summary>
    public bool IsPickable => StateName != null;

    /// <summary>The rows for state names in the order the tab lists them.</summary>
    /// <remarks>
    /// Uncategorized states come first with no header, as in the keyframe + menu's State submenu;
    /// each category follows under a header, in the order it first appears.
    /// </remarks>
    public static IReadOnlyList<StatePickerRow> Build(IEnumerable<string> stateNames)
    {
        List<StatePickerRow> rows = new List<StatePickerRow>();
        List<string> categoryOrder = new List<string>();
        Dictionary<string, List<StatePickerRow>> byCategory = new Dictionary<string, List<StatePickerRow>>();
        foreach (string stateName in stateNames)
        {
            int slash = stateName.IndexOf('/');
            if (slash < 0)
            {
                rows.Add(new StatePickerRow(stateName, stateName));
                continue;
            }
            string category = stateName.Substring(0, slash);
            if (!byCategory.TryGetValue(category, out List<StatePickerRow>? states))
            {
                states = new List<StatePickerRow>();
                byCategory[category] = states;
                categoryOrder.Add(category);
            }
            states.Add(new StatePickerRow(stateName.Substring(slash + 1), stateName));
        }
        foreach (string category in categoryOrder)
        {
            rows.Add(new StatePickerRow(category, null));
            rows.AddRange(byCategory[category]);
        }
        return rows;
    }

    /// <inheritdoc/>
    public override string ToString() => Text;
}
