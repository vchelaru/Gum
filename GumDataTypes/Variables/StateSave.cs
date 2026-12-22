using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Xml.Serialization;

namespace Gum.DataTypes.Variables;

public class StateSave
{
    #region Properties

    public string Name
    {
        get;
        set;
    } = string.Empty;

    /// <summary>
    /// The variables this state sets, one entry per name. When a file sets one more than once, the entry in use is here
    /// and carries the others in <see cref="VariableSave.ConflictingEntries"/>.
    /// </summary>
    [XmlIgnore]
    public List<VariableSave> Variables
    {
        get;
        set;
    } = new List<VariableSave>();

    /// <summary>The variable lists this state sets, one per name as in <see cref="Variables"/>.</summary>
    [XmlIgnore]
    public List<VariableListSave> VariableLists
    {
        get;
        set;
    } = new List<VariableListSave>();

    /// <summary>
    /// The variables as a file holds them, conflicting entries included, for serialization. An array, because
    /// XmlSerializer assigns an array once it is complete but adds to a list one item at a time.
    /// </summary>
    [XmlElement("Variable")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public VariableSave[] VariablesInFile
    {
        get => Variables.SelectMany(variable => variable.GetEntriesInFile()).ToArray();
        set
        {
            Variables = value?.ToList() ?? new List<VariableSave>();
            KeepOneVariablePerName();
        }
    }

    /// <summary>The variable lists as a file holds them, as <see cref="VariablesInFile"/>.</summary>
    [XmlElement("VariableList")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public VariableListSave[] VariableListsInFile
    {
        get => VariableLists.SelectMany(list => list.GetEntriesInFile()).ToArray();
        set
        {
            VariableLists = value?.ToList() ?? new List<VariableListSave>();
            KeepOneListPerName();
        }
    }

    [XmlIgnore]
    public ElementSave? ParentContainer
    {
        get;
        set;
    }

    // If adding here, modify Clone

    #endregion


    [XmlIgnore]
    public Action? Apply;


    public void Clear()
    {
        Apply = null;
        Variables.Clear();
        VariableLists.Clear();
    }

    /// <summary>
    /// Leaves one entry per name in <see cref="Variables"/> and <see cref="VariableLists"/>: the last that applies.
    /// Entries that differ from it move to its ConflictingEntries, and the rows of VariableReferences lists, which all
    /// apply, are combined. Returns whether any name had more than one entry.
    /// </summary>
    public bool KeepOneEntryPerName()
    {
        bool didChange = KeepOneVariablePerName();
        return KeepOneListPerName() || didChange;
    }

    private bool KeepOneVariablePerName()
    {
        List<string>? duplicateNames = GetDuplicateNames(Variables, variable => variable.Name);
        if (duplicateNames == null)
        {
            return false;
        }
        KeepOneVariableOf(duplicateNames);
        return true;
    }

    // Separate, so the closures here are allocated only for a state that has duplicates.
    private void KeepOneVariableOf(List<string> duplicateNames)
    {
        foreach (string name in duplicateNames)
        {
            List<VariableSave> entries = Variables.Where(variable => variable.Name == name).ToList();
            // An entry that sets no value is skipped when the state is applied, so it is not the one in use.
            VariableSave kept = entries.LastOrDefault(entry => entry.SetsValue
                    && (entry.Value != null || !VariableSave.IsNonNullableValueType(entry.Type, null)))
                ?? entries[entries.Count - 1];
            entries.Remove(kept);
            Variables.RemoveAll(entries.Contains);
            if (string.IsNullOrEmpty(kept.ExposedAsName))
            {
                // The runtime exposes the variable when any entry does.
                kept.ExposedAsName = entries.LastOrDefault(entry => !string.IsNullOrEmpty(entry.ExposedAsName))?.ExposedAsName;
            }
            kept.AddConflictingEntries(entries);
        }
    }

    private bool KeepOneListPerName()
    {
        List<string>? duplicateNames = GetDuplicateNames(VariableLists, list => list.Name);
        if (duplicateNames == null)
        {
            return false;
        }
        KeepOneListOf(duplicateNames);
        return true;
    }

    private void KeepOneListOf(List<string> duplicateNames)
    {
        foreach (string name in duplicateNames)
        {
            List<VariableListSave> entries = VariableLists.Where(list => list.Name == name).ToList();
            VariableListSave kept = entries[entries.Count - 1];
            if (kept.GetRootName() == "VariableReferences")
            {
                kept.ValueAsIList = entries.SelectMany(list => list.ValueAsIList.OfType<string>()).Distinct().ToList();
            }
            entries.Remove(kept);
            VariableLists.RemoveAll(entries.Contains);
            if (kept.GetRootName() != "VariableReferences")
            {
                kept.AddConflictingEntries(entries);
            }
        }
    }

    // Reused, because this runs for every state a game loads.
    [ThreadStatic]
    private static HashSet<string>? _namesSeen;

    // Null when each name is used once.
    private static List<string>? GetDuplicateNames<T>(List<T> items, Func<T, string?> getName)
    {
        List<string>? duplicateNames = null;
        HashSet<string> namesSeen = _namesSeen ??= new HashSet<string>();
        foreach (T item in items)
        {
            string? name = getName(item);
            if (!string.IsNullOrEmpty(name) && !namesSeen.Add(name!))
            {
                duplicateNames ??= new List<string>();
                if (!duplicateNames.Contains(name!))
                {
                    duplicateNames.Add(name!);
                }
            }
        }
        namesSeen.Clear();
        return duplicateNames;
    }

    public StateSave Clone()
    {
        StateSave toReturn = new StateSave();

        toReturn.Name = this.Name;
        for (int i = 0; i < Variables.Count; i++ )
        {
            var variable = this.Variables[i];

            toReturn.Variables.Add(variable.Clone());
        }

        for (int i = 0; i < this.VariableLists.Count; i++ )
        {
            toReturn.VariableLists.Add(VariableLists[i].Clone());
        }
        toReturn.Apply = this.Apply;
        toReturn.ParentContainer = this.ParentContainer;

        return toReturn;
    }

    /// <summary>
    /// Performs a non-recursive search for the variable with the given name. 
    /// This will return the first variable found with the given name or null if 
    /// not found.
    /// </summary>
    /// <param name="variableName">The variable name</param>
    /// <returns>The found variable, or null if not found.</returns>
    public VariableSave? GetVariableSave(string variableName)
    {
        for(int i = Variables.Count-1; i > -1; i--)
        {
            var variable = Variables[i];
            if(variable.Name == variableName || variable.ExposedAsName == variableName)
            {
                return variable;
            }
        }
        return null;
    }

    public VariableListSave? GetVariableListSave(string variableName)
    {
        var count = VariableLists.Count;
        for (int i = 0; i < count; i++)
        {
            var variableList = VariableLists[i];
            if (variableList.Name == variableName)
            {
                return variableList;
            }
        }
        return null;
    }

    public bool TryGetValue<T>(string variableName, out T? result)
    {
        object? value = GetValue(variableName);
        bool toReturn = false;

        if (value != null && value is T)
        {
            result = (T)value;
            toReturn = true;
        }
        else
        {
            result = default(T);
        }
        return toReturn;
    }

    public T? GetValueOrDefault<T>(string variableName)
    {
        object? toReturn = GetValue(variableName);

        if (toReturn == null || (toReturn is T) == false)
        {
            return default(T);
        }
        else
        {
            return (T)toReturn;
        }
    }

    // Properties of the element or instance itself; GetValue answers them whatever the state.
    private static readonly string[] RootNamesStoredOutsideState = { "Name", "BaseType", "Base Type", "Locked", "IsSlot" };

    /// <summary>
    /// Whether <paramref name="rootName"/> (the unqualified variable name) is a property of the element or
    /// instance itself (Name, BaseType, Locked, IsSlot), which <see cref="GetValue"/> returns whatever the
    /// state, so no state other than the default one ever sets it.
    /// </summary>
    public static bool IsStoredOutsideState(string rootName) =>
        Array.IndexOf(RootNamesStoredOutsideState, rootName) >= 0;

    // The root name of a qualified variable ("Instance.Locked") when it is stored outside state, else null. Does not allocate.
    private static string? GetRootStoredOutsideState(string variableName)
    {
        foreach (string rootName in RootNamesStoredOutsideState)
        {
            int start = variableName.Length - rootName.Length;
            if (start > 0 && variableName[start - 1] == '.'
                && string.CompareOrdinal(variableName, start, rootName, 0, rootName.Length) == 0)
            {
                return rootName;
            }
        }
        return null;
    }

    /// <summary>
    /// Attempts to get the value for the argument variableName, or null if not found.
    /// </summary>
    /// <param name="variableName">The qualified variable name</param>
    /// <returns>The value found, or null</returns>
    public object? GetValue(string variableName)
    {
        // Check for reserved stuff
        if (variableName == "Name" && ParentContainer != null)
        {
            return ParentContainer.Name;
        }
        else if ((variableName == "BaseType" || variableName == "Base Type") && ParentContainer != null)
        {
            if (string.IsNullOrEmpty(ParentContainer.BaseType))
            {
                return null;
            }
            else
            {
                return ParentContainer.BaseType!;
            }
        }

        if (ToolsUtilities.StringFunctions.ContainsNoAlloc(variableName, '.') && ParentContainer != null)
        {
            string instanceName = variableName.Substring(0, variableName.IndexOf('.'));

            ElementSave elementSave = ParentContainer;
            InstanceSave? instanceSave = null;

            if (elementSave != null)
            {
                instanceSave = elementSave.GetInstance(instanceName);
            }

            string? rootStoredOutsideState = instanceSave == null ? null : GetRootStoredOutsideState(variableName);
            if (instanceSave != null && rootStoredOutsideState != null)
            {
                // This is a property of the instance itself, not of any state
                switch (rootStoredOutsideState)
                {
                    case "Name": return instanceSave.Name;
                    case "BaseType":
                    case "Base Type": return instanceSave.BaseType;
                    case "Locked": return instanceSave.Locked;
                    case "IsSlot": return instanceSave.IsSlot;
                }
            }
        }

        VariableSave? variableState = GetVariableSave(variableName);


        // If the user hasn't set this variable on this state, it'll be null. So let's just display null
        // for now.  Eventually we'll display a variable plus some kind of indication that it's an unset variable.
        if(variableState == null || variableState.SetsValue == false)
        {
            VariableListSave? variableListSave = GetVariableListSave(variableName);
            if (variableListSave != null)
            {
                return variableListSave.ValueAsIList;
            }
            else
            {
                return null;
            }
        }
        else
        {
            return variableState.Value;
        }
    }

    public VariableSave SetValue(string variableName, object? valueToSet, string? variableType = null)
    {
        VariableSave? variableSave = GetVariableSave(variableName);

        if (variableSave == null)
        {
            variableSave = new VariableSave();
            variableSave.Name = variableName;
            // Type is left null when the caller passes none; tool code (ElementSaveDisplayer) checks for that.
            variableSave.Type = variableType!;
            Variables.Add(variableSave);
        }

        variableSave.AssignValue(valueToSet, variableType);

        return variableSave;
    }

    public override string ToString()
    {
        return this.Name + " in " + ParentContainer;
    }



}
