using Gum.Commands;
using Gum.ViewModels;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Diagnostics;
using Gum.Input;
using Gum.Logic;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.PropertyGridHelpers;
using Gum.PropertyGridHelpers.Converters;
using Gum.Reflection;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using ToolsUtilities;
using WpfDataUi.DataTypes;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Headless heir to <c>StateReferencingInstanceMember</c>'s decision logic - decides how a single
/// variable row in the Variables tab reads, writes, resets to default, and offers context-menu
/// actions. Deliberately does NOT derive from WpfDataUi's <c>InstanceMember</c> (a WPF-only base
/// type); a WPF-side adapter (added in a follow-up PR) is expected to wrap an instance of this class
/// and forward to/from the real <c>InstanceMember</c> surface. See ADR-0005 and the
/// "ui-decoupling-plan.md" known-gotchas list.
/// </summary>
public class VariableGridEntry
{
    #region Fields

    private readonly ISelectedState _selectedState;
    private readonly IUndoManager _undoManager;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IPluginManager _pluginManager;
    private readonly IHotkeyManager _hotkeyManager;
    private readonly IDeleteVariableService _deleteVariableService;
    private readonly IExposeVariableService _exposeVariableService;
    private readonly IEditVariableService _editVariableService;
    private readonly ITypeManager _typeManager;
    private readonly IClipboardService _clipboardService;
    private readonly IStateVariableWriter _stateVariableWriter;
    private readonly IVariableClearLogic _variableClearLogic;

    private readonly IStateContainer? _stateListCategoryContainer;
    private readonly StateSave? _stateSave;
    private readonly string _variableName;
    private readonly bool _isVariable;
    private readonly bool _isReadOnlyFromDescriptor;
    private readonly Attribute[]? _attributes;
    private readonly TypeConverter? _converter;
    private readonly Type? _componentType;

    #endregion

    #region Properties

    /// <summary>The category this variable belongs to, if any (drives the "part of a category" reset/remove rules).</summary>
    public StateSaveCategory? StateSaveCategory { get; set; }

    /// <summary>
    /// The state this entry reads/writes non-recursively (see <see cref="GetValue"/>). Null for
    /// entries built from a behavior's required instance (Name/BaseType only - see
    /// <c>ElementSaveDisplayer.GetCategories(BehaviorSave, InstanceSave)</c>), which has no
    /// <see cref="Gum.DataTypes.Variables.StateSave"/> to read/write against.
    /// </summary>
    public StateSave? StateSave => _stateSave;

    /// <summary>The selected instance this entry belongs to, or null when it belongs to the element/behavior itself.</summary>
    public InstanceSave? InstanceSave { get; }

    /// <summary>The element this entry belongs to (directly, or via <see cref="InstanceSave"/>'s container).</summary>
    public ElementSave? ElementSave { get; }

    /// <summary>The (possibly dotted, instance-qualified) variable name, e.g. "SpriteInstance.X".</summary>
    public string Name => _variableName;

    /// <summary>The container this variable is currently read from/written to (an instance, element, or behavior).</summary>
    public object Instance { get; }

    /// <summary>The unqualified variable name - the portion of <see cref="Name"/> after the last dot, if any.</summary>
    public string RootVariableName
    {
        get
        {
            if (_variableName.Contains('.'))
            {
                return _variableName.Substring(_variableName.LastIndexOf('.') + 1);
            }
            return _variableName;
        }
    }

    /// <summary>The user-facing row label (defaults to a space-inserted <see cref="RootVariableName"/>).</summary>
    public string DisplayName { get; set; }

    /// <summary>Help text shown under the row in the Variables tab.</summary>
    public string? DetailText { get; set; }

    /// <summary>The part of <see cref="DetailText"/> that navigates to the variable's source when clicked, or null.</summary>
    public DetailTextLink? DetailLink { get; set; }

    /// <summary>A link-styled action (such as "Unlink") shown after the first line of <see cref="DetailText"/>, or null.</summary>
    public DetailTextLink? DetailAction { get; set; }

    /// <inheritdoc cref="InstanceMember.MoreDetailLinks"/>
    public IReadOnlyList<DetailTextLink>? MoreDetailLinks { get; set; }

    /// <summary>Tooltip text shown for the row.</summary>
    public string? ToolTipText { get; set; }

    /// <summary>The palette name of the first colored category that sets this variable, or null; the row draws a bar in its color.</summary>
    public string? CategoryColorName { get; set; }

    /// <summary>Desired sort order among sibling rows (lower sorts first). Defaults to <see cref="int.MaxValue"/> (unsorted/last).</summary>
    public int SortValue { get; set; } = int.MaxValue;

    /// <summary>
    /// True for the BaseType row of a component or an instance: both need a base type, so clearing it
    /// leaves a base-less element (an instance's row would also clear its owner's base type).
    /// Screens legitimately have none, so their row is not covered.
    /// </summary>
    private readonly bool _isBaseTypeThatMustKeepAValue;

    /// <summary>Whether the row's context menu should offer "Make Default" (false for the Name variable, rows whose value can't be cleared, and the BaseType row of a component or instance).</summary>
    public bool SupportsMakeDefault => _variableName != "Name" && !IsAssignedByReference && !_isBaseTypeThatMustKeepAValue && !IsClearLocked;

    /// <summary>What makes the row read-only, when that is a category state applied on top of the edited one; otherwise null.</summary>
    public VariableLock? Lock { get; init; }

    /// <summary>Whether this row's value comes from a <c>VariableReferences</c> assignment rather than being authored directly.</summary>
    public bool IsAssignedByReference { get; }

    /// <summary>
    /// Whether this row selects a state (the uncategorized "State" row or a <c>&lt;Category&gt;State</c>
    /// row). State names are only meaningful on the element that declares them, so automated writes
    /// (category paste) must validate the value against the row's available states first.
    /// </summary>
    public bool IsStateSelection => _converter is AvailableStatesConverter;

    /// <summary>
    /// Whether <see cref="SetValue"/>/<see cref="ResetToDefault"/> should rebuild the grid and record
    /// undo immediately. False when the row is wrapped in a multi-select edit, whose owner does both
    /// once for the whole batch (see <c>MultiSelectCommitLogic</c>).
    /// </summary>
    public bool IsCallingRefresh { get; set; } = true;

    /// <summary>The value prior to the most recent full (non-intermediate) commit, used when reacting to the change.</summary>
    public object? LastOldFullCommitValue { get; private set; }

    /// <summary>
    /// Optional fallback consulted by <see cref="GetValue"/> when neither the selected state nor any
    /// inherited state has a value for this variable. Used by the behavior-FormsProperty surfacing
    /// path so a declared default (e.g. <c>IsEnabled = true</c>) appears in the grid without writing
    /// into state.
    /// </summary>
    public Func<object?>? DefaultValueFallback { get; set; }

    /// <summary>
    /// Set when the row is a shader parameter variable (such as <c>Icon.Outline_Thickness</c>): the first write
    /// gives the variable its type and marker, and a value still in the legacy <c>ShaderParameters</c> text counts
    /// as this row's value until it is edited or made default. Null for every other row.
    /// </summary>
    public ShaderParameterVariableBinding? ShaderBinding { get; set; }

    /// <summary>
    /// The name the grid knows the row by when it is not <see cref="Name"/>: a shader parameter row keeps the
    /// plain parameter name its label shows, as the text backed rows did.
    /// </summary>
    public string? GridName { get; set; }

    /// <summary>Named property overrides a view-side displayer should reflectively apply after creating its control (e.g. "IsEditable").</summary>
    public Dictionary<string, object> PropertiesToSetOnDisplayer { get; } = new();

    /// <summary>Shows this variable's typed, unapplied value on the canvas; null when the row has no preview.</summary>
    public IValuePreview? ValuePreview { get; set; }

    /// <summary>
    /// Optional hook a headless caller can set so a live "Value changed" notification recomputes
    /// <see cref="DetailText"/> (e.g. the XUnits/YUnits parent-sizing hint, which depends on the
    /// current value rather than only on construction-time state). Consumed generically by the WPF
    /// adapter, which re-reads <see cref="DetailText"/> after invoking this.
    /// </summary>
    public Action? RecomputeDetailTextOnValueChanged { get; set; }

    /// <summary>Whether this row should reject edits (a locked instance's other variables, or a descriptor-read-only variable).</summary>
    public bool IsReadOnly
    {
        get
        {
            if (IsInstanceLocked)
            {
                return true;
            }
            if (_isVariable)
            {
                return _isReadOnlyFromDescriptor;
            }
            return false;
        }
    }

    private bool IsInstanceLocked => InstanceSave?.Locked == true && RootVariableName != "Locked";

    // A read-only row can still be cleared when its lock allows that.
    private bool IsClearLocked => IsReadOnly && (IsInstanceLocked || Lock?.AllowsClear != true);

    /// <summary>Whether the variable is absent from the selected state (i.e. inheriting its value rather than authoring one explicitly).</summary>
    public bool IsDefault
    {
        get
        {
            // StateSave.GetValue answers these from the element or instance itself, whatever the
            // state, so no non-default state ever sets them.
            if (IsNonDefaultState && StateSave.IsStoredOutsideState(RootVariableName))
            {
                return true;
            }
            if (RootVariableName == "Name")
            {
                // this can never be default, and if it is that causes all kinds of weirdness in variable displays.
                return false;
            }
            return GetValueStrictlyOnSelectedState() == null
                && !(_stateSave != null && ShaderBinding?.HasLegacyValue(_stateSave) == true);
        }
    }

    /// <summary>
    /// The raw <see cref="Type"/> override flowing from the variable's data-model
    /// <c>VariableSave.PreferredDisplayer</c> (a WPF control <see cref="Type"/> set by
    /// <c>StandardElementsManager</c>). Held opaquely here - see <see cref="PreferredDisplayerKind"/>
    /// for the neutral classification a headless caller should use instead.
    /// </summary>
    public Type? PreferredDisplayerOverride { get; set; }

    /// <summary>
    /// Explicit kind a headless caller can force when it wants a specific displayer but has no
    /// concrete WPF control <see cref="Type"/> to reference directly (e.g. <c>ElementSaveDisplayer</c>'s
    /// variable-list default of "ListBox"). Checked before the <see cref="PreferredDisplayerOverride"/>/
    /// <see cref="CustomOptions"/>-derived classification below.
    /// </summary>
    public VariableDisplayerKind? PreferredDisplayerKindOverride { get; set; }

    public VariableDisplayerKind PreferredDisplayerKind
    {
        get
        {
            if (PreferredDisplayerKindOverride != null)
            {
                return PreferredDisplayerKindOverride.Value;
            }

            bool shouldBeComboBox = false;
            // we want to still give priority to the base displayer since
            // we may want to replace combo boxes with something like toggles:
            if (CustomOptions != null && PreferredDisplayerOverride == null)
            {
                shouldBeComboBox =
                    CustomOptions.Count != 0 ||
                    // If this is a state, still show the combo box even if there are no
                    // available states to select from. Otherwise it's a confusing text box
                    _converter is AvailableStatesConverter;
            }

            if (shouldBeComboBox)
            {
                return VariableDisplayerKind.ComboBox;
            }
            if (IsFile && PreferredDisplayerOverride == null)
            {
                return VariableDisplayerKind.FileSelection;
            }
            return MapTypeToKind(PreferredDisplayerOverride);
        }
    }

    /// <summary>The converter's standard values list, when a non-boolean <see cref="TypeConverter"/> supplies one (drives the combo-box classification in <see cref="PreferredDisplayerKind"/>).</summary>
    public IList<object>? CustomOptions
    {
        get
        {
            if (_converter != null && _converter is not BooleanConverter)
            {
                var values = _converter.GetStandardValues(null);
                if (values != null)
                {
                    var toReturn = new List<object>();
                    foreach (var item in values)
                    {
                        toReturn.Add(item);
                    }
                    return toReturn;
                }
            }
            return null;
        }
    }

    private bool IsFile
    {
        get
        {
            if (_attributes != null)
            {
                foreach (var attribute in _attributes)
                {
                    if (attribute is EditorAttribute editorAttribute)
                    {
                        return editorAttribute.EditorTypeName.StartsWith("System.Windows.Forms.Design.FileNameEditor");
                    }
                }
            }
            return false;
        }
    }

    private VariableSave? VariableSave =>
        _stateSave?.Variables.FirstOrDefault(item => item.Name == _variableName || item.ExposedAsName == _variableName);

    #endregion

    #region Constructor

    /// <summary>
    /// Same constructor dependency closure as <c>StateReferencingInstanceMember</c>: the row's own
    /// data (variable name/state/instance/container) plus the services its decision logic delegates
    /// to (undo, save, plugin notification, expose/delete/edit variable, hotkeys, type resolution,
    /// clipboard).
    /// </summary>
    public VariableGridEntry(
        Attribute[]? attributes,
        TypeConverter? converter,
        Type? componentType,
        bool isReadOnly,
        bool isAssignedByReference,
        bool isVariable,
        StateSave? stateSave,
        StateSaveCategory? stateSaveCategory,
        string variableName,
        InstanceSave? instanceSave,
        IStateContainer? stateListCategoryContainer,
        ISelectedState selectedState,
        IUndoManager undoManager,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ISetVariableLogic setVariableLogic,
        IWireframeObjectManager wireframeObjectManager,
        IPluginManager pluginManager,
        IHotkeyManager hotkeyManager,
        IDeleteVariableService deleteVariableService,
        IExposeVariableService exposeVariableService,
        IEditVariableService editVariableService,
        ITypeManager typeManager,
        IClipboardService clipboardService)
    {
        _selectedState = selectedState;
        _undoManager = undoManager;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _setVariableLogic = setVariableLogic;
        _wireframeObjectManager = wireframeObjectManager;
        _pluginManager = pluginManager;
        _hotkeyManager = hotkeyManager;
        _deleteVariableService = deleteVariableService;
        _exposeVariableService = exposeVariableService;
        _editVariableService = editVariableService;
        _typeManager = typeManager;
        _clipboardService = clipboardService;
        // Pure data logic shared with gumcli; no tool state, so the entry owns these.
        _stateVariableWriter = new StateVariableWriter();
        _variableClearLogic = new VariableClearLogic();

        _stateListCategoryContainer = stateListCategoryContainer;
        _stateSave = stateSave;
        _variableName = variableName;
        _attributes = attributes;
        _converter = converter;
        _componentType = componentType;
        _isReadOnlyFromDescriptor = isReadOnly;
        _isVariable = isVariable;

        StateSaveCategory = stateSaveCategory;
        InstanceSave = instanceSave;
        ElementSave = stateListCategoryContainer as ElementSave;

        // Every row has one or the other: a behavior's instance rows have no container.
        Instance = (object?)instanceSave ?? stateListCategoryContainer
            ?? throw new ArgumentException("A variable row needs an instance or a container");

        IsAssignedByReference = isAssignedByReference;

        _isBaseTypeThatMustKeepAValue = RootVariableName == "BaseType"
            && (instanceSave != null || stateListCategoryContainer is ComponentSave);

        var alreadyHasSpaces = RootVariableName.Contains(' ');
        DisplayName = alreadyHasSpaces
            ? RootVariableName
            : StringFunctions.InsertSpacesInCamelCaseString(RootVariableName);

        VariableSave? standardVariable = null;
        var elementSave = stateListCategoryContainer as ElementSave;

        if (elementSave != null)
        {
            standardVariable = ObjectFinder.Self.GetRootVariable(_variableName, elementSave);
        }

        if (RootVariableName == "BaseType" && instanceSave != null && ObjectFinder.Self.GetElementSave(instanceSave) == null)
        {
            // special case - if it's a base type and we have an instance,
            // and if that instance references an invalid type, let's make
            // this editable so the user can see their current value:
            PropertiesToSetOnDisplayer["IsEditable"] = true;
        }

        // todo - this needs to go to the standard elements manager
        if (standardVariable != null)
        {
            var standardElement = ObjectFinder.Self.GetContainerOf(standardVariable);

            if (standardElement is StandardElementSave)
            {
                try
                {
                    var defaultState = StandardElementsManager.Self.GetDefaultStateFor(standardElement.Name);
                    var definingVariable = defaultState?.Variables.FirstOrDefault(item => item.Name == standardVariable.Name);

                    if (definingVariable != null)
                    {
                        if (definingVariable.PreferredDisplayer != null)
                        {
                            PreferredDisplayerOverride = definingVariable.PreferredDisplayer;
                        }
                        DetailText = definingVariable.DetailText;
                        ToolTipText = definingVariable.ToolTipText;

                        foreach (var kvp in definingVariable.PropertiesToSetOnDisplayer)
                        {
                            if (kvp.Value is { } value)
                            {
                                PropertiesToSetOnDisplayer[kvp.Key] = value;
                            }
                        }

                        SortValue = definingVariable.DesiredOrder;
                    }
                }
                catch (Exception e)
                {
                    // this could be a missing standard element save, print output but tolerate it:
                    _guiCommands.PrintOutput("Error getting standard element variable:\n" + e);
                }
            }
        }
        else
        {
            VariableListSave? standardVariableList = null;
            if (elementSave != null)
            {
                standardVariableList = ObjectFinder.Self.GetRootVariableList(_variableName, elementSave);
            }
            ElementSave? standardElement = null;

            if (standardVariableList != null)
            {
                standardElement = ObjectFinder.Self.GetElementContainerOf(standardVariableList);
            }

            VariableListSave? definingVariableList = null;
            if (standardElement is StandardElementSave)
            {
                var defaultState = StandardElementsManager.Self.GetDefaultStateFor(standardElement.Name);
                definingVariableList = defaultState?.VariableLists.FirstOrDefault(item => item.Name == standardVariableList!.Name);
            }

            // Fallback: when the container is a Screen or Component (not a StandardElementSave),
            // search all standard elements for a matching variable list definition (e.g. VariableReferences).
            if (definingVariableList == null && standardVariableList != null)
            {
                var rootName = standardVariableList.GetRootName();
                foreach (var se in ObjectFinder.Self.GumProjectSave?.StandardElements ?? Enumerable.Empty<StandardElementSave>())
                {
                    var defaultState = StandardElementsManager.Self.GetDefaultStateFor(se.Name);
                    var match = defaultState?.VariableLists.FirstOrDefault(vl => vl.GetRootName() == rootName);
                    if (match != null)
                    {
                        definingVariableList = match;
                        break;
                    }
                }
            }

            if (definingVariableList != null)
            {
                if (definingVariableList.PreferredDisplayer != null)
                {
                    PreferredDisplayerOverride = definingVariableList.PreferredDisplayer;
                }
                DetailText = definingVariableList.DetailText;
            }
        }
    }

    #endregion

    private static VariableDisplayerKind MapTypeToKind(Type? type)
    {
        if (type == null)
        {
            return VariableDisplayerKind.Default;
        }

        if (type == typeof(StandardDisplayers.ComboBox) || type == typeof(StandardDisplayers.EditableComboBox))
        {
            return VariableDisplayerKind.ComboBox;
        }
        if (type == typeof(StandardDisplayers.FileSelection))
        {
            return VariableDisplayerKind.FileSelection;
        }
        if (type == typeof(StandardDisplayers.ListBox))
        {
            return VariableDisplayerKind.ListBox;
        }
        if (type == typeof(StandardDisplayers.MultiLineTextBox))
        {
            return VariableDisplayerKind.MultiLineTextBox;
        }

        // A head control assigned directly (e.g. by a WPF plugin) is recognized by name.
        return type.FullName switch
        {
            "WpfDataUi.Controls.ComboBoxDisplay" => VariableDisplayerKind.ComboBox,
            "WpfDataUi.Controls.FileSelectionDisplay" => VariableDisplayerKind.FileSelection,
            "WpfDataUi.Controls.ListBoxDisplay" => VariableDisplayerKind.ListBox,
            "WpfDataUi.Controls.MultiLineTextBoxDisplay" => VariableDisplayerKind.MultiLineTextBox,
            _ => VariableDisplayerKind.Default
        };
    }

    private object? GetValueStrictlyOnSelectedState() => _stateSave?.GetValue(_variableName);

    private bool IsNonDefaultState => StateSaveCategory != null
        || (ElementSave != null && _stateSave != null && _stateSave != ElementSave.DefaultState);

    /// <summary>
    /// Headless replacement for <c>ElementSaveExtensionMethodsGumTool.GetVariableFromThisOrBase</c>
    /// (which resolves <c>ISelectedState</c> via <c>Locator</c> instead of injection): same
    /// "use the selected state when this element is the one currently selected, else its default
    /// state" rule, resolved from the already-injected <see cref="_selectedState"/>.
    /// </summary>
    private VariableSave? GetVariableFromThisOrBase(ElementSave element, string variable)
    {
        var stateToPullFrom = element == _selectedState.SelectedElement && _selectedState.SelectedStateSave != null
            ? _selectedState.SelectedStateSave
            : element.GetDefaultStateOrThrow();

        return stateToPullFrom.GetVariableRecursive(variable);
    }

    /// <summary>See <see cref="GetVariableFromThisOrBase(ElementSave, string)"/> - the VariableListSave equivalent.</summary>
    private VariableListSave? GetVariableListFromThisOrBase(ElementSave element, string variable)
    {
        var stateToPullFrom = element == _selectedState.SelectedElement && _selectedState.SelectedStateSave != null
            ? _selectedState.SelectedStateSave
            : element.GetDefaultStateOrThrow();

        return stateToPullFrom.GetVariableListRecursive(variable);
    }

    #region Get Value

    /// <summary>
    /// Reads the variable's current value, mirroring <c>StateReferencingInstanceMember.HandleCustomGet</c>:
    /// special-cases Name/BaseType, then falls back through the selected state, the recursive
    /// (inherited) state, and finally <see cref="DefaultValueFallback"/>.
    /// </summary>
    /// <param name="instance">The element/instance this value is being read for.</param>
    public object? GetValue(object instance)
    {
        if (RootVariableName == "Name")
        {
            if (instance is InstanceSave asInstanceSave)
            {
                return asInstanceSave.Name;
            }
            if (instance is ElementSave elementSave)
            {
                // strip off prefixed folder name
                if (elementSave.Name.Contains('/'))
                {
                    int slashIndex = elementSave.Name.LastIndexOf('/');
                    return elementSave.Name.Substring(slashIndex + 1);
                }
                return elementSave.Name;
            }
        }

        // don't else-if it, if name doesn't handle it, keep going:
        if (RootVariableName == "BaseType" && instance is InstanceSave asInstanceForBehavior)
        {
            return asInstanceForBehavior.BaseType;
        }

        // Read the element's own BaseType directly rather than through StateSave.GetValue, which
        // parses a base type name that also matches a StandardElementTypes enum member (e.g.
        // "Sprite") into a boxed enum instead of a string - that value then never equals any of the
        // combo box's string options, so the dropdown appears to not reflect a selection (#4808).
        if (RootVariableName == "BaseType" && instance is ElementSave asElementSaveForBaseType)
        {
            return asElementSaveForBaseType.BaseType;
        }

        if (_isVariable)
        {
            var toReturn = GetValueStrictlyOnSelectedState();

            if (toReturn == null)
            {
                var effectiveVariableName = VariableSave?.Name ?? _variableName;

                if (_stateSave != null)
                {
                    toReturn = _stateSave.GetValueRecursive(effectiveVariableName);
                }
            }

            // Final tier: behavior-promoted FormsProperty defaults. When neither the
            // selected state nor any inherited state authors a value, fall back to the
            // declared FormsProperty.Value so the grid reflects the implicit default
            // (e.g. IsEnabled = true) without polluting state. IsDefault remains true
            // because nothing is explicitly authored.
            if (toReturn == null)
            {
                toReturn = DefaultValueFallback?.Invoke();
            }

            return toReturn;
        }
        else if (RootVariableName == "VariableReferences")
        {
            // Inherited lines are not shown here, so an edit cannot store them (#9558). The row of each variable they
            // set says where they are.
            return OwnReferenceLines.Get(_stateSave, InstanceSave);
        }
        else
        {
            var effectiveVariableName = VariableSave?.Name ?? _variableName;
            return _stateSave?.GetValueRecursive(effectiveVariableName);
        }
    }

    /// <summary>
    /// <see cref="GetValue"/> as the row shows it: an empty Parent is the "&lt;NONE&gt;" choice, so it differs from one
    /// that is not set.
    /// </summary>
    public object? GetDisplayedValue()
    {
        object? value = GetValue(Instance);
        return value is "" && _converter is AvailableParentsTypeConverter ? "<NONE>" : value;
    }

    /// <summary>
    /// The value "Make Default" (#4893) would restore this variable to: what it would resolve to if
    /// the selected state stopped authoring it explicitly, even when (as with <see cref="IsDefault"/>
    /// already true) nothing is currently authored - in that case this walks past the currently-shown
    /// value to the next level (the default state, or the base type/inherited definition). Computed
    /// on demand rather than cached, since it requires a recursive inheritance walk.
    /// </summary>
    public object? GetMakeDefaultPreviewValue()
    {
        if (RootVariableName is "Name" or "BaseType")
        {
            return null;
        }

        // A category state can't drop the variable, so Make Default sets a value instead of removing
        // it; preview that value, not what removal would resolve to.
        if (StateSaveCategory != null && VariableSave is { } categoryVariable && ElementSave is { } element)
        {
            return _variableClearLogic.GetCategoryResetValue(element, categoryVariable).Value;
        }

        if (VariableSave is { } customVariable && _variableClearLogic.IsCustomVariableDefinition(customVariable, _stateSave))
        {
            return TypeZeroValue.For(customVariable.Type);
        }

        var effectiveVariableName = VariableSave?.Name ?? _variableName;
        var toReturn = _stateSave?.GetValueRecursive(effectiveVariableName, ignoreOwnValue: true);

        if (_isVariable && toReturn == null)
        {
            toReturn = DefaultValueFallback?.Invoke();
        }

        return toReturn;
    }

    #endregion

    #region Set Value

    /// <summary>
    /// Writes a new value for this variable, mirroring <c>StateReferencingInstanceMember.HandleCustomSet</c>:
    /// special-cases Name/BaseType, otherwise sets the value on the appropriate <see cref="Gum.DataTypes.Variables.StateSave"/>,
    /// then calls <see cref="NotifyVariableLogic"/> to react to the change.
    /// </summary>
    /// <param name="gumElementOrInstanceSaveAsObject">The element/instance the value is being set on.</param>
    /// <param name="newValue">The value to assign.</param>
    /// <param name="commitType">Whether this is a final commit or an in-progress edit.</param>
    /// <returns>A response whose <c>Succeeded</c> is false when the assignment was rejected/cancelled.</returns>
    public GeneralResponse SetValue(object gumElementOrInstanceSaveAsObject, object? newValue, VariablePropertyCommitType commitType)
    {
        ////////////////////Early Out/////////////////////////
        if (!CanSetValue(newValue))
        {
            return GeneralResponse.UnsuccessfulResponse;
        }
        if (ShaderBinding != null)
        {
            if (!ShaderBinding.TryCoerce(newValue, out object? coerced))
            {
                return GeneralResponse.UnsuccessfulResponse;
            }
            newValue = coerced;
        }
        /////////////////End Early Out////////////////////////

        var instanceSave = gumElementOrInstanceSaveAsObject as InstanceSave;
        var elementSave = instanceSave?.ParentContainer ?? gumElementOrInstanceSaveAsObject as ElementSave;
        var stateSave = GetStateToEdit(elementSave);

        if (_isVariable)
        {
            StateBeforeEdit? beforeEdit = null;
            StoreLastOldValue(gumElementOrInstanceSaveAsObject, commitType, instanceSave, elementSave);

            // <None> is a reserved value for when we want to allow the user to reset a value through a
            // combo box. If the value is "<None>" then let's set it to null:
            if (newValue is "<None>")
            {
                newValue = null;
            }

            // the stateSave.SetValue method handles Name and Base Type internally just fine,
            // but if we are on an instance in a behavior, that won't have a state save, so let's do that out here:
            // This is a variable on an instance
            if (instanceSave != null && RootVariableName == "Name")
            {
                if (newValue is string newValueAsString)
                {
                    instanceSave.Name = newValueAsString;
                }
            }
            else if (elementSave != null && RootVariableName == "Name")
            {
                if (newValue is string newValueAsString)
                {
                    if (elementSave.Name.Contains('/'))
                    {
                        var slash = elementSave.Name.LastIndexOf('/');
                        var folder = elementSave.Name.Substring(0, slash + 1);

                        elementSave.Name = folder + newValueAsString;

                        // so that later logic can use the qualified name:
                        newValue = elementSave.Name;
                    }
                    else
                    {
                        elementSave.Name = newValueAsString;
                    }
                }
            }
            else if (instanceSave != null && RootVariableName == "BaseType")
            {
                instanceSave.BaseType = newValue?.ToString() ?? string.Empty;
            }
            else if (stateSave != null && elementSave != null)
            {
                if (commitType == VariablePropertyCommitType.Full)
                {
                    beforeEdit = new StateBeforeEdit(stateSave, Name);
                }
                _stateVariableWriter.SetVariable(elementSave, stateSave, Name, newValue, instanceSave, ShaderBinding?.VariableType);
                if (ShaderBinding != null)
                {
                    // The runtime needs the whole vector, so the other components are saved too, and shown now.
                    foreach ((VariableSave pinned, object pinnedValue) in ShaderBinding.PinComponents(stateSave, instanceSave, includeThisComponent: false))
                    {
                        if (instanceSave != null)
                        {
                            _wireframeObjectManager.GetRepresentation(instanceSave)?.SetProperty(pinned.GetRootName(), pinnedValue);
                        }
                    }
                    ShaderBinding.AfterWrite(stateSave, Name);
                }
            }

            GeneralResponse response = NotifyVariableLogic(gumElementOrInstanceSaveAsObject, commitType, trySave: commitType == VariablePropertyCommitType.Full);
            if (beforeEdit != null && !response.Succeeded)
            {
                beforeEdit.Restore();
                _guiCommands.RefreshVariableValues();
            }
            return response;
        }
        else
        {
            StoreLastOldValue(gumElementOrInstanceSaveAsObject, commitType, instanceSave, elementSave);

            var existingVariableList = elementSave != null ? GetVariableListFromThisOrBase(elementSave, Name) : null;
            var type = existingVariableList?.Type ?? TryGetTypeFromVariableListSave()?.ToString();
            // _stateSave is null for entries built from a behavior's required instance (Name/BaseType
            // only), which never reach this VariableList write path - guard anyway rather than trust that.
            _stateSave?.SetValue(_variableName, newValue, instanceSave, type);

            return NotifyVariableLogic(gumElementOrInstanceSaveAsObject, commitType, trySave: commitType == VariablePropertyCommitType.Full);
        }
    }

    private void StoreLastOldValue(object gumElementOrInstanceSaveAsObject, VariablePropertyCommitType commitType, InstanceSave? instanceSave, ElementSave? elementSave)
    {
        object? oldValue = GetValue(gumElementOrInstanceSaveAsObject);

        if (elementSave != null && instanceSave == null && RootVariableName == "Name")
        {
            // We want to treat the old value as having folder because
            // we display without the folder, but the actual name includes it:
            oldValue = elementSave.Name;
        }

        if (commitType == VariablePropertyCommitType.Full)
        {
            _parentBeforeEdit = GetParentBeforeEdit(elementSave, instanceSave);
            LastOldFullCommitValue = oldValue;

            // if the value that changed was a list, we want to store off a copy of it or else the modified
            // list will simply add to the existing list and later checks for equality will always return true:
            if (oldValue is IList oldList)
            {
                var newList = (IList)Activator.CreateInstance(oldList.GetType())!;

                foreach (var item in oldList)
                {
                    newList.Add(item);
                }
                LastOldFullCommitValue = newList;
            }
        }
    }

    // Null for every row but an instance's Parent and an exposed one, on an instance or on the element.
    private ParentBeforeEdit? GetParentBeforeEdit(ElementSave? element, InstanceSave? instance)
    {
        if (element == null || GetStateToEdit(element) is not { } state)
        {
            return null;
        }
        string? name = instance != null
            ? Name
            : ExposedVariableLookup.GetExposures(element).FirstOrDefault(variable => variable.ExposedAsName == RootVariableName)?.Name;
        if (name == null)
        {
            return null;
        }
        InstanceSave? owner = instance ?? VariableBehindName.FindInstance(element, VariableSave.GetSourceObject(name));
        return new VariableBehindName(VariableSave.GetRootName(name), owner).RootName == "Parent"
            ? new ParentBeforeEdit(element, state, name)
            : null;
    }

    private ParentBeforeEdit? _parentBeforeEdit;

    // The selected state belongs to the selected element. A row of another element's instance, in a selection
    // spanning elements, edits its own state. Nothing is edited while an animation preview shows.
    private StateSave? GetStateToEdit(ElementSave? owner)
    {
        if (owner == null || owner == _selectedState.SelectedElement)
        {
            return _selectedState.SelectedStateSave;
        }
        return _selectedState.CustomCurrentStateSave == null ? _stateSave : null;
    }

    private bool CanSetValue(object? newValue)
    {
        // The BaseType combo is editable, so select-all + Delete commits an empty value. Refusing
        // it makes the cell revert to the previous value. Unknown names are still accepted.
        if (_isBaseTypeThatMustKeepAValue && (newValue is null || string.IsNullOrWhiteSpace(newValue.ToString()) || newValue is "<None>"))
        {
            return false;
        }

        if (RootVariableName == PolygonPoints.VariableName && newValue is List<System.Numerics.Vector2> points
            && !PolygonPoints.IsEnough(points.Count))
        {
            return false;
        }

        return true;
    }

    #endregion

    #region Set to default

    /// <summary>
    /// Resets the variable to its default (usually removing it so an inherited/base value takes
    /// over).
    /// </summary>
    public void ResetToDefault()
    {
        // Clearing saves, and so does the reaction to it: one write per file once both are done.
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();

        if (_isBaseTypeThatMustKeepAValue || IsClearLocked)
        {
            // Reached by a multi-select, where the wrapper does not read SupportsMakeDefault.
            return;
        }

        // What follows from the reset (a converted position) belongs to its undo step.
        using UndoLock undoLock = _undoManager.RequestLock();

        string variableName = Name;

        bool shouldReset = false;
        bool affectsTreeView = false;

        // An instance's row resets in its own element, which is not the selected one in a selection spanning elements.
        var selectedElement = InstanceSave != null ? ElementSave : _selectedState.SelectedElement;
        var selectedInstance = InstanceSave ?? _selectedState.SelectedInstance;

        if (selectedInstance != null)
        {
            affectsTreeView = variableName == "Parent";
            shouldReset = true;
        }
        else if (selectedElement != null)
        {
            shouldReset =
                // Don't let the user reset standard element variables, they have to have some actual value
                (selectedElement is StandardElementSave) == false ||
                // ... unless it's not the default
                _selectedState.SelectedStateSave != selectedElement.DefaultState;
        }

        // now we reset, but we don't remove the variable:
        StateSave? state = GetStateToEdit(selectedElement);
        VariableSave? variable = state?.GetVariableSave(variableName);
        var oldValue = variable?.Value;
        LastOldFullCommitValue = oldValue;

        bool wasChangeMade = false;
        if (shouldReset)
        {
            bool isPartOfCategory = StateSaveCategory != null;

            // A behavior's instance has no element; its grid only shows Name and BaseType, which
            // aren't state variables.
            if (variable != null && selectedElement != null)
            {
                VariableClearResult result = _variableClearLogic.ClearVariable(selectedElement, state!, variable, isPartOfCategory);
                if (result.Message != null)
                {
                    _guiCommands.PrintOutput(result.Message);
                }

                wasChangeMade = true;
                // We need to refresh the property grid and the wireframe display
            }
            else if ((DisplayName == "BaseType" || DisplayName == "Base Type") && ElementSave != null)
            {
                ElementSave.BaseType = null;
                wasChangeMade = true;
            }
            else
            {
                // Maybe this is a variable list?
                VariableListSave? variableList = state?.GetVariableListSave(variableName);
                if (variableList != null)
                {
                    state!.VariableLists.Remove(variableList);
                    // The reaction removes what the lines stored.
                    LastOldFullCommitValue = variableList.ValueAsIList;
                    wasChangeMade = true;
                }
            }
        }

        if (shouldReset && state != null && ShaderBinding != null)
        {
            // Make Default on one component of a vector resets the whole parameter.
            bool resetOthers = ShaderBinding.ResetOtherComponents(state);
            bool removedLegacy = ShaderBinding.RemoveLegacyValue(state);
            wasChangeMade |= resetOthers || removedLegacy;
        }

        if (wasChangeMade)
        {
            _guiCommands.RefreshVariables(force: true);
            _wireframeObjectManager.RefreshAll(true);

            // A change is only made when a state is selected, which means an element is selected.
            _pluginManager.VariableSet(selectedElement!, selectedInstance, variableName, oldValue);

            if (affectsTreeView)
            {
                _guiCommands.RefreshElementTreeView(selectedElement);
            }

            _fileCommands.TryAutoSaveElement(selectedElement);
        }

        _setVariableLogic.IsMakingDefault = true;
        try
        {
            NotifyVariableLogic(Instance, VariablePropertyCommitType.Full, trySave: true);
        }
        finally
        {
            _setVariableLogic.IsMakingDefault = false;
        }
    }

    #endregion

    /// <summary>
    /// Reacts to a variable value having changed - resolving exposed/tunneled variables, deciding
    /// which state to react against, and delegating to <see cref="ISetVariableLogic"/>. Called by
    /// <see cref="SetValue"/> and <see cref="ResetToDefault"/>.
    /// </summary>
    /// <param name="gumElementOrInstanceSaveAsObject">The element/instance the change applies to.</param>
    /// <param name="commitType">Whether this is a final commit or an in-progress edit.</param>
    /// <param name="trySave">Whether the change should attempt to auto-save/record undo.</param>
    public GeneralResponse NotifyVariableLogic(object gumElementOrInstanceSaveAsObject, VariablePropertyCommitType commitType, bool trySave = true)
    {
        ParentBeforeEdit? parentBeforeEdit = _parentBeforeEdit;
        _parentBeforeEdit = null;
        if (parentBeforeEdit == null || commitType != VariablePropertyCommitType.Full)
        {
            // A new base type changes the inheriting elements once per instance: one write per file.
            using IDisposable? baseTypeSaves = RootVariableName == "BaseType" ? _fileCommands.BeginAutoSaveBatch() : null;
            return ReactToWrittenValue(gumElementOrInstanceSaveAsObject, commitType, trySave);
        }

        // Held until a refused parent is taken out again, so it is neither an undo step nor written to the file.
        using UndoLock undoLock = _undoManager.RequestLock();
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();
        string? written = parentBeforeEdit.CurrentValue;

        GeneralResponse response = ReactToWrittenValue(gumElementOrInstanceSaveAsObject, commitType, trySave);

        bool isRefused = !response.Succeeded || parentBeforeEdit.CurrentValue != written;
        if (ToolLog.IsEnabled)
        {
            ToolLog.Write("edit.parent", detail: parentBeforeEdit.Describe(written, isRefused, response));
        }
        if (isRefused)
        {
            parentBeforeEdit.Restore();
            // The tree and the canvas were refreshed while the refused parent was in.
            _guiCommands.RefreshElementTreeView(parentBeforeEdit.Element);
            _wireframeObjectManager.RefreshAll(true);
            if (IsCallingRefresh)
            {
                _guiCommands.RefreshVariables(force: true);
            }
        }
        return response;
    }

    private GeneralResponse ReactToWrittenValue(object gumElementOrInstanceSaveAsObject, VariablePropertyCommitType commitType, bool trySave)
    {
        GeneralResponse response = GeneralResponse.SuccessfulResponse;

        string name = RootVariableName;

        bool handledByExposedVariable = false;

        // A multi-select owner (IsCallingRefresh == false) rebuilds the grid and records undo once
        // for the whole batch; the intermediate-commit gate on structural refreshes lives downstream.
        bool effectiveRefresh = IsCallingRefresh;

        bool effectiveRecordUndo = IsCallingRefresh && trySave;

        // This might be a tunneled variable, and we want to react to the
        // change using the underlying variable if so:
        if (gumElementOrInstanceSaveAsObject is ElementSave elementSave)
        {
            // The exposure can come from a base element.
            var variable = ExposedVariableLookup.GetExposures(elementSave)
                .FirstOrDefault(item => item.ExposedAsName == RootVariableName);
            if (variable != null)
            {
                var sourceObjectName = variable.SourceObject;

                name = variable.Name;
                var instanceInElement = elementSave.Instances
                    .FirstOrDefault(item => item.Name == sourceObjectName);

                // StateSave is null for entries built from a behavior's required instance, but those
                // are never ElementSave-typed, so this branch never actually sees that case - guard
                // anyway rather than assert it away with a null-forgiving StateSave!.
                if (instanceInElement != null && StateSave != null)
                {
                    handledByExposedVariable = true;

                    response = _setVariableLogic.ReactToPropertyValueChanged(variable.GetRootName(), LastOldFullCommitValue, elementSave, instanceInElement, StateSave, refresh: effectiveRefresh, recordUndo: effectiveRecordUndo, isFullCommit: commitType == VariablePropertyCommitType.Full);
                }
            }
        }

        if (!handledByExposedVariable)
        {
            var element = gumElementOrInstanceSaveAsObject as ElementSave ??
                (gumElementOrInstanceSaveAsObject as InstanceSave)?.ParentContainer;

            StateSave? stateToSet;

            // If we are viewing the current element, then use the selected state so we can set
            // values on categorized states...
            if (_selectedState.SelectedElement == element && _selectedState.SelectedStateSave != null)
            {
                stateToSet = _selectedState.SelectedStateSave;
            }
            // ... otherwise, we may not be viewing the current element, like if we are doing a drag+drop...
            else if (element != null)
            {
                stateToSet = element.DefaultState;
            }
            // ... otherwise, there is no valid state so don't do anything:
            else
            {
                stateToSet = null;
            }

            // A behavior's instance has no element, so its row has no state either.
            bool isBehaviorInstance = gumElementOrInstanceSaveAsObject is BehaviorInstanceSave;
            if (stateToSet != null || isBehaviorInstance)
            {
                response = _setVariableLogic.PropertyValueChanged(
                    name,
                    LastOldFullCommitValue,
                    gumElementOrInstanceSaveAsObject as InstanceSave,
                    isBehaviorInstance ? null : stateToSet,
                    refresh: effectiveRefresh,
                    recordUndo: effectiveRecordUndo,
                    trySave: trySave,
                    isFullCommit: commitType == VariablePropertyCommitType.Full);
            }
        }

        return response;
    }

    #region Type resolution

    /// <summary>
    /// Resolves the CLR type this variable should be edited/displayed as, mirroring
    /// <c>StateReferencingInstanceMember.HandleCustomGetType</c>.
    /// </summary>
    /// <param name="instance">Unused - kept for parity with the value-getter/setter signatures.</param>
    public Type? GetValueType(object instance)
    {
        if (_componentType != null)
        {
            return _componentType;
        }

        return GetTypeFromVariableRecursively();
    }

    private Type? GetTypeFromVariableRecursively()
    {
        VariableSave? variableSave = GetRootVariableSave();

        if (variableSave?.Type != null)
        {
            return _typeManager.GetTypeFromString(variableSave.Type);
        }

        return TryGetTypeFromVariableListSave() ?? typeof(string);
    }

    // Vic asks - why does this exist? Why aren't we using ObjectFinder?
    /// <summary>Finds the <see cref="VariableSave"/> that defines this row's type/metadata (walking to the instance's/element's base as needed).</summary>
    public VariableSave? GetRootVariableSave()
    {
        VariableSave? variableSave;

        if (InstanceSave != null)
        {
            if (InstanceSave.ParentContainer == null)
            {
                // this is an instance in a behavior
                var elementBaseType = ObjectFinder.Self.GetElementSave(InstanceSave);

                variableSave = elementBaseType != null ? GetVariableFromThisOrBase(elementBaseType, RootVariableName) : null;
            }
            else
            {
                variableSave = InstanceSave.GetVariableFromThisOrBase(
                    new ElementWithState(InstanceSave.ParentContainer), RootVariableName);
            }
        }
        else
        {
            variableSave = ElementSave != null ? GetVariableFromThisOrBase(ElementSave, RootVariableName) : null;
        }

        return variableSave;
    }

    /// <summary>Resolves this row's element type as a <c>List&lt;T&gt;</c>, when it's a variable list rather than a scalar variable.</summary>
    public Type? TryGetTypeFromVariableListSave()
    {
        string? typeName;

        if (InstanceSave != null)
        {
            var variableList = InstanceSave.GetVariableListFromThisOrBase(
                InstanceSave.ParentContainer, RootVariableName);

            typeName = variableList?.Type;
        }
        else
        {
            typeName = ElementSave != null ? GetVariableListFromThisOrBase(ElementSave, RootVariableName)?.Type : null;
        }

        if (!string.IsNullOrEmpty(typeName))
        {
            return _typeManager.GetTypeFromString($"List<{typeName}>");
        }

        return null;
    }

    #endregion

    #region Context Menu

    /// <summary>
    /// Builds the current set of right-click actions for this row, mirroring
    /// <c>StateReferencingInstanceMember.ModifyContextMenu</c>. Called on demand rather than cached,
    /// since the available actions can change as the underlying variable/expose state changes.
    /// </summary>
    public List<VariableContextMenuAction> BuildContextMenuActions()
    {
        var actions = new List<VariableContextMenuAction>();

        TryAddExposeVariableMenuOptions(actions, InstanceSave);
        TryAddHideFromInstancesMenuOptions(actions, InstanceSave, _stateListCategoryContainer);
        TryAddCopyVariableReferenceMenuOptions(actions);

        // Replaces StateReferencingInstanceMember's call into IEditVariableMenuService (which takes a
        // WPF-typed InstanceMember and can't be called from headless code) with the already-headless
        // IEditVariableService split-interface counterpart (see the ui-decoupling-plan.md
        // IEditVariableService/WpfDataUi split gotcha).
        // Behavior-instance rows have no container and nothing to edit.
        if (_stateListCategoryContainer is { } container &&
            VariableSave is { } variableToEdit &&
            _editVariableService.GetEditVariableMenuLabel(variableToEdit, container) is { } label)
        {
            actions.Add(new VariableContextMenuAction(label, () =>
                _editVariableService.ShowEditVariableWindow(variableToEdit, container), ContextMenuIconKeys.Rename));
        }

        return actions;
    }

    private void TryAddCopyVariableReferenceMenuOptions(List<VariableContextMenuAction> actions)
    {
        if (_variableName != "Name" && _variableName != "BaseType")
        {
            actions.Add(new VariableContextMenuAction("Copy Qualified Variable Name", () =>
            {
                if (ElementSave == null)
                {
                    return;
                }

                // No need to append the instance: mVariableName already contains the instance name when there
                // is an instance.
                var qualifiedName = ObjectFinder.Self.GetQualifiedElementName(ElementSave) + "." + _variableName;

                _clipboardService.SetText(qualifiedName);
            }, ContextMenuIconKeys.Copy));
        }

        if (VariableSave != null && _deleteVariableService.CanDeleteVariable(VariableSave))
        {
            var variableToDelete = VariableSave;
            actions.Add(new VariableContextMenuAction($"Delete Variable \"{variableToDelete.Name}\"", () =>
                _deleteVariableService.DeleteVariable(variableToDelete, ElementSave!), ContextMenuIconKeys.Delete));
        }
    }

    #region Expose/Unexpose

    private void ExposeVariable()
    {
        InstanceSave selectedInstance = _selectedState.SelectedInstance!;
        if (ShaderBinding == null || ElementSave == null)
        {
            _exposeVariableService.HandleExposeVariableClick(selectedInstance, RootVariableName);
            return;
        }

        // A shader parameter nobody has set is not saved, so exposing it is the first thing to name it: give it a
        // placeholder to expose, and take that back when the prompt is cancelled. One lock keeps the placeholder and
        // the exposure a single undo step. (A vector parameter is exposed whole by its row, see ShaderVectorRow.)
        StateSave defaultState = ElementSave.GetDefaultStateOrThrow();
        using var undoLock = _undoManager.RequestLock();
        VariableSave? placeholder = ShaderBinding.AddNamedPlaceholder(defaultState, Name);
        // The service reports success without an attempt when it refuses (for example no selected element).
        OptionallyAttemptedGeneralResponse<VariableSave> response = _exposeVariableService.HandleExposeVariableClick(selectedInstance, RootVariableName);
        bool exposed = response.Succeeded && response.DidAttempt;
        if (!exposed)
        {
            if (placeholder != null)
            {
                defaultState.Variables.Remove(placeholder);
            }
            return;
        }

        // The value the legacy text held belongs to the variable now that something names the parameter.
        if (ShaderBinding.HasLegacyValue(defaultState))
        {
            defaultState.SetValue(Name, ShaderBinding.GetFallbackValue(defaultState), selectedInstance, ShaderBinding.VariableType);
            ShaderBinding.AfterWrite(defaultState, Name);
        }
    }

    private void TryAddExposeVariableMenuOptions(List<VariableContextMenuAction> actions, InstanceSave? instance)
    {
        bool canExpose = false;
        bool canUnExpose = false;

        if (VariableSave != null)
        {
            if (string.IsNullOrEmpty(VariableSave.ExposedAsName))
            {
                if (instance != null)
                {
                    canExpose = true;
                }
            }
            else
            {
                canUnExpose = true;
            }
        }
        else
        {
            var rootName = Gum.DataTypes.Variables.VariableSave.GetRootName(_variableName);

            var isVariableList = false;
            if (instance?.ParentContainer != null)
            {
                var rootVariableList = ObjectFinder.Self.GetRootVariableList(_variableName, instance.ParentContainer);
                isVariableList = rootVariableList != null;
            }

            canExpose = !isVariableList && rootName != "Name" && rootName != "BaseType"
                && instance != null;
        }

        if (canExpose)
        {
            // Variable doesn't exist, so they can only expose it, not unexpose it.
            actions.Add(new VariableContextMenuAction("Expose Variable", ExposeVariable, ContextMenuIconKeys.Expose));
        }
        if (canUnExpose)
        {
            var variableToUnexpose = VariableSave!;
            actions.Add(new VariableContextMenuAction($"Un-expose Variable \"{variableToUnexpose.ExposedAsName}\" ({variableToUnexpose.Name})", () =>
                _exposeVariableService.HandleUnexposeVariableClick(variableToUnexpose, ElementSave!), ContextMenuIconKeys.Unexpose));
        }
    }

    #endregion

    #region Hide from Instances

    private void TryAddHideFromInstancesMenuOptions(List<VariableContextMenuAction> actions, InstanceSave? instanceSave, IStateContainer? stateListCategoryContainer)
    {
        if (instanceSave != null)
        {
            return;
        }

        if (stateListCategoryContainer is not ComponentSave and not ScreenSave)
        {
            return;
        }

        if (RootVariableName == "Name" || RootVariableName == "BaseType")
        {
            return;
        }

        var element = stateListCategoryContainer as ElementSave;
        var rootVariableName = RootVariableName;

        if (element!.VariablesHiddenFromInstances.Contains(rootVariableName))
        {
            actions.Add(new VariableContextMenuAction("Show on Instances", () =>
                ChangeHiddenVariables(element, hidden => hidden.Remove(rootVariableName)), ContextMenuIconKeys.Show));
        }
        else
        {
            actions.Add(new VariableContextMenuAction("Hide from Instances", () =>
                ChangeHiddenVariables(element, hidden => hidden.Add(rootVariableName)), ContextMenuIconKeys.Hide));
        }
    }

    private void ChangeHiddenVariables(ElementSave element, Action<List<string>> change)
    {
        using var undoLock = _undoManager.RequestLock();
        change(element.VariablesHiddenFromInstances);
        _fileCommands.TryAutoSaveCurrentElement();
        _guiCommands.RefreshVariables(force: true);
        _pluginManager.VariablesHiddenFromInstancesChanged(element);
    }

    #endregion

    #endregion

    #region Go To Definition (VariableReferences)

    /// <summary>
    /// Handles a key press inside the VariableReferences text editor, mirroring
    /// <c>StateReferencingInstanceMember.HandleUiCreated</c>'s go-to-definition wiring. Only
    /// meaningful for the VariableReferences row; navigates to the referenced element/instance when
    /// the "go to definition" hotkey is pressed on the current line's text. Takes the
    /// framework-neutral <see cref="GumKeyEventArgs"/> (rather than a WPF <c>KeyEventArgs</c>) so it
    /// can be called from a headless caller; a WPF-side adapter translates its own key event before
    /// calling this.
    /// </summary>
    public void HandleReferenceTextEditKeyDown(GumKeyEventArgs e, string currentLineText)
    {
        if (RootVariableName != "VariableReferences")
        {
            return;
        }

        if (_hotkeyManager.GoToDefinition.IsPressed(e))
        {
            TryGoToDefinition(currentLineText);
        }
    }

    private void TryGoToDefinition(string text)
    {
        if (text?.Contains("=") == true)
        {
            var rightSideOfEquals = text.Substring(text.IndexOf("=") + 1).Trim();

            if (rightSideOfEquals.Contains("."))
            {
                var beforeDot = rightSideOfEquals.Substring(0, rightSideOfEquals.IndexOf("."));

                if (beforeDot.Contains("/"))
                {
                    beforeDot = beforeDot.Substring(beforeDot.LastIndexOf("/") + 1);
                }

                var element = ObjectFinder.Self.GetElementSave(beforeDot);

                if (element != null)
                {
                    var afterDot = rightSideOfEquals.Substring(rightSideOfEquals.IndexOf(".") + 1);

                    var instanceName = afterDot;

                    if (afterDot.Contains("."))
                    {
                        instanceName = afterDot.Substring(0, afterDot.IndexOf("."));
                    }

                    InstanceSave? instance = null;
                    if (!string.IsNullOrEmpty(instanceName))
                    {
                        instance = element.GetInstance(instanceName);
                    }
                    if (instance != null)
                    {
                        _selectedState.SelectedInstance = instance;
                    }
                    else
                    {
                        _selectedState.SelectedElement = element;
                    }
                }
            }
        }
    }

    #endregion
}
