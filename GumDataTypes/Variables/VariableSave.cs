using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Xml.Serialization;

namespace Gum.DataTypes.Variables;

/// <summary>
/// Struct representation of VariableSave which can be used in situations where
/// heap allocation should not occur
/// </summary>
public struct VariableSaveValues
{
    public object? Value;
    public string Name;
}

[System.Diagnostics.DebuggerDisplay("{Name} = {Value}")]
public class VariableSave
{
    object? mValue;

    public bool IsFile
    {
        get;
        set;
    }
    public bool ShouldSerializeIsFile()
    {
        return IsFile;
    }

    public bool IsFont
    {
        get;
        set;
    }
    public bool ShouldSerializeIsFont()
    {
        return IsFont;
    }

    public string Type
    {
        get;
        set;
    } = string.Empty;

    // rootName and sourceObject are used so frequently that storing them off 
    // should save in performance.
    string name = null!;
    string rootName = null!;
    string? sourceObject;
    public string Name
    {
        get => name;
        set
        {
            name = value;

            if(name != null)
            {
                int dotIndex = name.IndexOf('.');
                if (dotIndex == -1)
                {
                    rootName = name;
                }
                else
                {
                    rootName = name.Substring(1 + dotIndex);
                }

                if (dotIndex != -1)
                {
                    sourceObject = name.Substring(0, dotIndex);
                }
                else
                {
                    sourceObject = null;
                }
            }
        }
    }
    
    public string StandardizedName { get; set; } = string.Empty;
    public bool ShouldSerializeStandardizedName() => !string.IsNullOrEmpty(StandardizedName);

    public object? Value
    {
        get => mValue; 
        set => mValue = value;
    }

    /// <summary>
    /// The name of the object that this variable references. For example if the variable is "MyButton.Text", then the SourceObject is "MyButton"
    /// </summary>
    [XmlIgnore]
    public string? SourceObject => sourceObject;

    public static string? GetSourceObject(string variableName)
    {
        int dotIndex = variableName.IndexOf('.');
        if (dotIndex != -1)
        {
            return variableName.Substring(0, dotIndex);
        }
        else
        {
            return null;
        }
    }


    /// <summary>
    /// If a Component contains an instance then the variable
    /// of that instance is only editable inside that component.
    /// The user must explicitly expose that variable.  If the variable
    /// is exposed then this variable is set.
    /// </summary>
    public string? ExposedAsName
    {
        get => _exposedAsName;
        set
        {
            if (_exposedAsName != value)
            {
                _exposedAsName = value;
                Interlocked.Increment(ref _exposedNamesVersion);
            }
        }
    }
    private string? _exposedAsName;

    // Changes when any variable's ExposedAsName does, so data built from exposed names knows when to compare them again.
    internal static int ExposedNamesVersion => Volatile.Read(ref _exposedNamesVersion);
    private static int _exposedNamesVersion;

    // For a variable that is rewritten every animation tick and is never part of an element's states: no graph reads its
    // name, so the version stays.
    internal void SetExposedNameOfScratch(string? exposedAsName) => _exposedAsName = exposedAsName;

    public string Category
    {
        get;
        set;
    } = string.Empty;
    public bool ShouldSerializeCategory() => !string.IsNullOrEmpty(Category);

    /// <summary>
    /// Determines whether a null value should be set, or whether the variable is
    /// an ignored value.  If this value is true, then null values will be set on the underlying data.
    /// </summary>
    public bool SetsValue
    {
        get;
        set;
    }
    // Update June 16, 2024
    // Making this true because it 
    // is super inconvenient to have 
    // this be false when creating states
    // in code:
    = true;

    public bool IsHiddenInPropertyGrid
    {
        get;
        set;
    }
    public bool ShouldSerializeIsHiddenInPropertyGrid()
    {
        return IsHiddenInPropertyGrid == true;
    }

    public bool IsCustomVariable { get; set; }
    public bool ShouldSerializeIsCustomVariable() => IsCustomVariable;

    /// <summary>
    /// Set when this variable holds the saved value of a shader parameter (#7010): the text of a
    /// <c>ShaderParameterMarker</c>, <c>Param</c> for a scalar or <c>Param#index/count</c> for one
    /// component of a vector. Null for every other variable, and then not serialized, so a project
    /// that never uses shader variables saves the same bytes it always did. Build and read it with
    /// <c>ShaderParameterMarker</c>; the variable name comes from <c>ShaderVariableNaming</c>.
    /// </summary>
    public string? ShaderParameter { get; set; }
    public bool ShouldSerializeShaderParameter() => !string.IsNullOrEmpty(ShaderParameter);

    [XmlIgnore]
    public List<object> ExcludedValuesForEnum
    {
        get;
        set;
    } = new List<object>();

    [XmlIgnore]
    public TypeConverter? CustomTypeConverter
    {
        get;
        set;
    }

    [XmlIgnore]
    public bool CanOnlyBeSetInDefaultState { get; set; }

    [XmlIgnore]
    public bool ExcludeFromInstances { get; set; }

    [XmlIgnore]
    public int DesiredOrder
    {
        get;
        set;
    }

    /// <summary>
    /// The minimum <see cref="GumProjectSave.GumxVersions"/> a project must declare for the
    /// load-time standard-element back-fill to inject this variable. 0 (the default) means "always
    /// back-fill". Set on the canonical default-state definitions in <c>StandardElementsManager</c>
    /// for variables that postdate the v2 baseline (the v3 shape surface, plus
    /// RenderTargetTextureSource / SourceShaderFile / IsTilingMiddleSections);
    /// <c>GumProjectSaveExtensionMethods.Initialize</c> skips any whose value exceeds the project's
    /// version so older projects (e.g. an FRB1 project pinned to an older Gum runtime) stay
    /// byte-stable and their generated runtime code doesn't reference properties the runtime lacks.
    /// Transient authoring metadata on the in-memory defaults; never serialized. See FRB issue #1881.
    /// </summary>
    [XmlIgnore]
    public int MinimumGumxVersion { get; set; }

    [XmlIgnore]
    public Dictionary<string, object?> PropertiesToSetOnDisplayer { get; private set; } = new Dictionary<string, object?>();

    [XmlIgnore]
    public Type? PreferredDisplayer { get; set; }
    // If adding stuff here, make sure to add to the Clone method!

    /// <summary>
    /// Authored documentation for this variable, persisted alongside the declaration in the
    /// containing save file (typically a <c>FormsProperty</c> entry inside a <c>.behx</c>, or
    /// a standard variable declaration). This describes <i>what the variable is</i> and does
    /// not change at runtime.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="DetailText"/>: <see cref="Description"/> is invariant authoring
    /// data that ships with the project file, whereas <see cref="DetailText"/> is a transient,
    /// state-dependent hint set by tool/plugin code at runtime. The variable grid surfaces
    /// <see cref="Description"/> by seeding the row's display text from it; later runtime
    /// hints can still overwrite or append to that display text via <see cref="DetailText"/>.
    /// </remarks>
    public string? Description { get; set; }

    public bool ShouldSerializeDescription() => !string.IsNullOrEmpty(Description);

    /// <summary>
    /// Transient, runtime-only display hint shown in the variable grid for this variable's
    /// row. Populated by tool/plugin code based on the current project state — e.g.
    /// <c>"bmfont cannot generate from font files. Switch to KernSmith in Edit > Settings... > Fonts."</c>
    /// shown when the active font configuration is incompatible. Not serialized.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="Description"/>: <see cref="DetailText"/> describes
    /// <i>what's currently true given the project state</i>, while <see cref="Description"/>
    /// describes <i>what the variable is</i> and is persisted. The variable grid seeds this
    /// field from <see cref="Description"/> when surfacing FormsProperty declarations, so a
    /// row with no transient hints still shows the authored documentation.
    /// </remarks>
    [XmlIgnore]
    public string DetailText { get; set; } = string.Empty;

    [XmlIgnore]
    public string? ToolTipText { get; set; }


    // Never changed once assigned, so clones share it.
    private VariableSave[]? _conflictingEntries;

    /// <summary>
    /// Other entries the file holds for this variable in the same state, as a merge can leave them (GUM0022). They are
    /// not used, only saved again so no value is lost. An entry stops conflicting when this one takes its value or no
    /// longer sets one.
    /// </summary>
    [XmlIgnore]
    public IReadOnlyList<VariableSave> ConflictingEntries => _conflictingEntries == null
        ? Array.Empty<VariableSave>()
        : _conflictingEntries.Where(entry => (SetsValue || !entry.SetsValue) && !HoldsSameAs(entry)).ToArray();

    internal void AddConflictingEntries(IEnumerable<VariableSave> entries)
    {
        List<VariableSave> all = new List<VariableSave>();
        foreach (VariableSave entry in entries.SelectMany(entry => entry.GetEntriesInFile()).Concat(ConflictingEntries))
        {
            bool holdsNothing = !entry.SetsValue && entry.Value == null && string.IsNullOrEmpty(entry.ExposedAsName) && !entry.IsCustomVariable;
            if (!holdsNothing && !HoldsSameAs(entry) && !all.Any(entry.HoldsSameAs))
            {
                all.Add(entry);
            }
        }
        _conflictingEntries = all.Count == 0 ? null : all.ToArray();
    }

    // This entry goes last: the last one in a file is the one in use.
    internal IEnumerable<VariableSave> GetEntriesInFile()
    {
        foreach (VariableSave entry in ConflictingEntries)
        {
            VariableSave copy = entry.Clone();
            copy._conflictingEntries = null;
            // This variable may have been renamed since the load.
            copy.Name = Name;
            // Files store an enum as its number.
            copy.Value = entry.Value is Enum ? Convert.ToInt32(entry.Value) : entry.Value;
            yield return copy;
        }
        yield return this;
    }

    // Category is compared only for a custom variable; for any other the load fills it in on the entry in use alone.
    private bool HoldsSameAs(VariableSave other) =>
        IsSameValue(Value, other.Value) &&
        SetsValue == other.SetsValue &&
        IsSameText(Type, other.Type) &&
        IsSameText(ExposedAsName, other.ExposedAsName) &&
        IsCustomVariable == other.IsCustomVariable &&
        (!IsCustomVariable || IsSameText(Category, other.Category)) &&
        IsSameText(ShaderParameter, other.ShaderParameter) &&
        IsSameText(Description, other.Description);

    private static bool IsSameText(string? first, string? second) => (first ?? "") == (second ?? "");

    // The load converts the value of the entry in use alone, so 20 and 20f, or an enum and its number, are the same.
    private static bool IsSameValue(object? first, object? second) =>
        Equals(first, second) || (IsNumber(first) && IsNumber(second) && Convert.ToDouble(first) == Convert.ToDouble(second));

    private static bool IsNumber(object? value) => value is int or long or float or double or Enum;

    public VariableSave Clone()
    {
        VariableSave toReturn = (VariableSave)this.MemberwiseClone();
        toReturn.CustomTypeConverter = this.CustomTypeConverter;
        toReturn.ExcludedValuesForEnum = new List<object>();
        toReturn.ExcludedValuesForEnum.AddRange(this.ExcludedValuesForEnum);


        return toReturn;
    }

    /// <summary>
    /// Sets <see cref="Value"/> and marks the variable as setting it, except that null on a non-nullable value type
    /// (see <see cref="IsNonNullableValueType"/>) leaves <see cref="SetsValue"/> false, so the variable inherits.
    /// </summary>
    /// <param name="value">The value to assign.</param>
    /// <param name="typeIfUnset">The type to judge by when <see cref="Type"/> is empty.</param>
    /// <param name="knownValue">A value the variable defaults to, such as its root standard's, which recognizes an enum type.</param>
    public void AssignValue(object? value, string? typeIfUnset = null, object? knownValue = null)
    {
        string? type = string.IsNullOrEmpty(Type) ? typeIfUnset : Type;
        bool inherits = value == null &&
            (IsNonNullableValueType(type, Value) || IsNonNullableValueType(type, knownValue));
        Value = value;
        SetsValue = !inherits;
    }

    /// <summary>
    /// The name Gum writes for <paramref name="type"/>. Older tools stored a double as <c>System.Double</c>, which means
    /// the same as <c>double</c>. Any other name is returned as it is.
    /// </summary>
    public static string? GetSimpleTypeName(string? type) => type == "System.Double" ? "double" : type;

    /// <summary>
    /// Whether <paramref name="type"/> names a value type that cannot hold null: a primitive such as float or bool, or
    /// an enum, recognized when <paramref name="knownValue"/> is a value of that enum. A null written to such a variable
    /// means "inherit". Returns false for nullable, string, state and unrecognized types.
    /// </summary>
    public static bool IsNonNullableValueType(string? type, object? knownValue)
    {
        switch (GetSimpleTypeName(type))
        {
            case "float":
            case "int":
            case "double":
            case "decimal":
            case "long":
            case "bool":
            case "char":
            case "byte":
            case "short":
                return true;
            case null:
            case "":
                return false;
        }
        return knownValue is Enum && (knownValue.GetType().Name == type || knownValue.GetType().FullName == type);
    }

    /// <summary>
    /// Returns the name of the variable on the instance. For example "Rectangle.X" would return "X".
    /// If this does not have a SourceObect, then the Name is returned.
    /// </summary>
    /// <returns>The root name (name on the instance)</returns>
    public string GetRootName() => rootName;

    public static string GetRootName(string variableName)
    {
        if (variableName != null && ToolsUtilities.StringFunctions.ContainsNoAlloc(variableName, '.'))
        {
            return variableName.Substring(1 + variableName.IndexOf('.'));
        }
        else
        {
            return variableName!;
        }
    }


    public VariableSave()
    {
        DesiredOrder = int.MaxValue;
    }


    public override string ToString()
    {
        string returnValue = Name + " (" + Type + ")";

        if (Value != null)
        {
            returnValue = returnValue + " = " + Value;
        }

        if (!string.IsNullOrEmpty(ExposedAsName))
        {
            returnValue += "[exposed as " + ExposedAsName + "]";
        }

        return returnValue;
    }
}
