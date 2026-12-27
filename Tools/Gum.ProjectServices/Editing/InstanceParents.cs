using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The <c>Parent</c> of each instance of a state's element, looked up once for a pass over all of its instances. Call
/// <see cref="Clear"/> when the state changed.
/// </summary>
internal sealed class InstanceParents
{
    private const string ParentSuffix = ".Parent";

    private readonly Dictionary<string, string?> _parents;
    private readonly StateSave _state;
    private bool _hasStoredParents;

    public InstanceParents(StateSave state)
    {
        _state = state;
        _parents = new Dictionary<string, string?>();
    }

    public void Clear()
    {
        _parents.Clear();
        _hasStoredParents = false;
    }

    /// <summary>Whether the instance or anything it is inside, by <c>Parent</c>, is in <paramref name="names"/>.</summary>
    public bool IsOrIsInside(string instanceName, ISet<string> names)
    {
        HashSet<string>? visited = null;
        string? current = instanceName;
        while (!string.IsNullOrEmpty(current))
        {
            if (names.Contains(current))
            {
                return true;
            }
            visited ??= new HashSet<string>();
            if (!visited.Add(current))
            {
                return false;
            }
            // A slot path (TabControl1.TabStripInstance) is inside the instance it starts with.
            current = Get(current)?.Split('.')[0];
        }
        return false;
    }

    private string? Get(string instanceName)
    {
        if (!_hasStoredParents)
        {
            AddStoredParents();
            _hasStoredParents = true;
        }
        if (!_parents.TryGetValue(instanceName, out string? parent))
        {
            parent = _state.GetValueRecursive(instanceName + ParentSuffix) as string;
            _parents.Add(instanceName, parent);
        }
        return parent;
    }

    // One pass over the variables instead of one for each instance. As in StateSave.GetVariableSave, the last entry of a
    // name counts. A name without a value here is left to GetValueRecursive.
    private void AddStoredParents()
    {
        HashSet<string> seen = new HashSet<string>();
        for (int i = _state.Variables.Count - 1; i >= 0; i--)
        {
            VariableSave variable = _state.Variables[i];
            if (variable.Name?.EndsWith(ParentSuffix, StringComparison.Ordinal) == true && seen.Add(variable.Name)
                && variable is { SetsValue: true, Value: { } value })
            {
                _parents[variable.Name.Substring(0, variable.Name.Length - ParentSuffix.Length)] = value as string;
            }
        }
    }
}
