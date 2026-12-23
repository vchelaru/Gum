using System;
using System.Collections.Generic;
using System.Linq;
using System.ComponentModel;
using Gum.DataTypes.Variables;
using Gum.DataTypes;
using Gum.ToolStates;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.PropertyGridHelpers.Converters;
using Gum.Plugins;
using Gum.Logic;
using Gum.Wireframe;
using GumRuntime;
using Gum.DataTypes.Behaviors;
using Gum.Undo;
using Gum.Services;
using System.Collections;
using Gum.Commands;
using Gum.Reflection;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Plugins.InternalPlugins.StatePlugin;
using WpfDataUi.DataTypes;

namespace Gum.PropertyGridHelpers;

#region AmountToDisplay Enum

public enum AmountToDisplay
{
    AllVariables,
    ElementAndExposedOnly
}
#endregion

/// <summary>
/// Relocated from Gum.csproj into headless Gum.Presentation (ADR-0005 Phase 3, part of #3860):
/// the category/row factory for the Variables tab. Returns <see cref="VariableCategoryDescriptor"/>
/// (wrapping <see cref="VariableGridEntry"/>) instead of WpfDataUi's <c>MemberCategory</c>/
/// <c>StateReferencingInstanceMember</c> - a WPF-side mapper (<c>PropertyGridManager.ToWpf</c>)
/// materializes the real WPF types from these descriptors.
/// </summary>
public class ElementSaveDisplayer
{
    #region Fields

    // EditorAttribute's string constructor (rather than the Type-based one) avoids a compile-time
    // reference to System.Windows.Forms.Design/System.Drawing.Design - both WinForms-only assemblies
    // this headless project must never reference. VariableGridEntry.IsFile only ever compares
    // EditorTypeName as a string (StartsWith), so the assembly-qualification isn't needed.
    static EditorAttribute mFileWindowAttribute = new EditorAttribute(
        "System.Windows.Forms.Design.FileNameEditor",
        "System.Drawing.Design.UITypeEditor");

    private readonly SubtextLogic _subtextLogic;
    private readonly IVariableReferenceLinkLogic _referenceLinkLogic;
    private readonly IVariableReferenceStatusLogic _referenceStatusLogic;
    private readonly ISelectedState _selectedState;
    private readonly IUndoManager _undoManager;
    private readonly TypeManager _typeManager;
    private readonly IVariableSaveLogic _variableSaveLogic;
    private readonly CategorySortAndColorLogic _categorySortAndColorLogic;
    private readonly IPluginManager _pluginManager;
    private readonly StandardElementsManager _standardElementsManager;
    private readonly IEditVariableService _editVariableService;
    private readonly IExposeVariableService _exposeVariableService;
    private readonly IHotkeyManager _hotkeyManager;
    private readonly IDeleteVariableService _deleteVariableService;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IClipboardService _clipboardService;
    private readonly IProjectState _projectState;
    private readonly ShapeVariableVersionGate _shapeVariableVersionGate;
    private readonly IProjectRestrictions _projectRestrictions;

    #endregion

    #region PropertyData record

    private record PropertyData(
        string OriginalName,
        Type? ComponentType,
        Attribute[] Attributes,
        TypeConverter? Converter,
        string? Category,
        bool IsReadOnly,
        bool IsAssignedByReference,
        string? Subtext,
        string? DisplayName = null,
        string? ToolTipText = null,
        Dictionary<string, object>? PropertiesToSetOnDisplayer = null,
        string? ReferenceSource = null,
        string? CategoryColorName = null,
        IReadOnlyList<CategorySetting>? SetBy = null);

    #endregion

    public ElementSaveDisplayer(SubtextLogic subtextLogic,
        TypeManager typeManager,
        ISelectedState selectedState,
        IUndoManager undoManager,
        IPluginManager pluginManager,
        IVariableSaveLogic variableSaveLogic,
        IEditVariableService editVariableService,
        IExposeVariableService exposeVariableService,
        IHotkeyManager hotkeyManager,
        IDeleteVariableService deleteVariableService,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ISetVariableLogic setVariableLogic,
        IWireframeObjectManager wireframeObjectManager,
        IClipboardService clipboardService,
        IProjectState projectState,
        IVariableReferenceLinkLogic referenceLinkLogic,
        IVariableReferenceStatusLogic referenceStatusLogic,
        IProjectRestrictions projectRestrictions)
    {
        _projectRestrictions = projectRestrictions;
        _referenceStatusLogic = referenceStatusLogic;
        _subtextLogic = subtextLogic;
        _referenceLinkLogic = referenceLinkLogic;
        _selectedState = selectedState;
        _undoManager = undoManager;
        _typeManager = typeManager;
        _variableSaveLogic = variableSaveLogic;
        _categorySortAndColorLogic = new CategorySortAndColorLogic();
        _pluginManager = pluginManager;
        _standardElementsManager = StandardElementsManager.Self;
        _editVariableService = editVariableService;
        _exposeVariableService = exposeVariableService;
        _hotkeyManager = hotkeyManager;
        _deleteVariableService = deleteVariableService;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _setVariableLogic = setVariableLogic;
        _wireframeObjectManager = wireframeObjectManager;
        _clipboardService = clipboardService;
        _projectState = projectState;
        _shapeVariableVersionGate = new ShapeVariableVersionGate(_standardElementsManager);
    }

    private List<PropertyData> GetProperties(ElementSave? instanceOwner, InstanceSave? instanceSave, StateSave? stateSave)
    {
        // search terms: display properties, display variables, show variables, variable display, variable displayer
        List<PropertyData> propertyList = new List<PropertyData>();

        if (instanceSave != null && stateSave != null)
        {
            FillPropertyList(propertyList, instanceSave, instanceOwner, stateSave);

        }
        else if (instanceOwner != null && stateSave != null)
        {
            StateSave defaultState = GetRecursiveStateFor(instanceOwner);

            FillPropertyList(propertyList, instanceOwner, null, instanceOwner, defaultState, stateSave);


        }

        return propertyList;
    }

    /// <param name="effectiveElementSave">The element whose variables are listed: <paramref name="instanceOwner"/>
    /// when no instance is given, else the instance's base element.</param>
    /// <param name="currentState">The state of <paramref name="instanceOwner"/> the rows show.</param>
    private void FillPropertyList(List<PropertyData> propertyList, ElementSave? instanceOwner,
        InstanceSave? instanceSave, ElementSave effectiveElementSave, StateSave defaultState, StateSave currentState, AmountToDisplay amountToDisplay = AmountToDisplay.AllVariables)
    {
        bool isDefault = currentState == instanceOwner?.DefaultState;

        bool isDefinedByBase = instanceSave?.DefinedByBase == true;

        bool isCustomType = (effectiveElementSave is StandardElementSave) == false;
        if (isCustomType || instanceSave != null)
        {
            AddNameAndBaseTypeProperties(propertyList, instanceOwner, instanceSave, isReadOnly: isDefault == false || isDefinedByBase);
        }

        if (instanceSave != null)
        {
            propertyList.Add(new PropertyData("Locked", typeof(bool), new Attribute[0], null, "", false, false, null,
                ToolTipText: "When locked, the instance cannot be selected in the editor by clicking on it, and variable editing is disabled."));

            if (instanceOwner is ComponentSave)
            {
                propertyList.Add(new PropertyData("IsSlot", typeof(bool), new Attribute[0], null, "", false, false, null, DisplayName: "Is Slot",
                    ToolTipText: "Marks this instance as a slot — a designated area that can hold child instances when this component is placed inside another component or screen."));
            }
        }

        var shouldShowChildContainer = effectiveElementSave is ComponentSave && instanceSave == null;
        if (shouldShowChildContainer)
        {
            AddDefaultChildContainerProperty(propertyList, isDefault);
        }
        // we can't remove it here, because it might be added as a regular variable below...


        var variableListName = "VariableReferences";
        if (instanceSave != null)
        {
            variableListName = instanceSave.Name + "." + variableListName;
        }

        Dictionary<string, string> variablesSetThroughReference = GetVariablesSetThroughReferences(effectiveElementSave, currentState, variableListName);
        if (instanceSave != null)
        {
            AddInstanceTypeReferences(variablesSetThroughReference, effectiveElementSave, currentState, variableListName);
        }

        HashSet<string> addedNames = new HashSet<string>(propertyList.Select(p => p.OriginalName));

        // if component
        if (instanceSave == null && effectiveElementSave as ComponentSave != null)
        {
            // Built-in types always have a default state; GetDefaultStateFor throws otherwise.
            var defaultElementState = _standardElementsManager.GetDefaultStateFor("Component")!;
            var variables = defaultElementState.Variables;
            foreach (var item in variables)
            {
                // Don't add states here, because they're handled below from this object's Default:
                if (item.IsState(effectiveElementSave) == false)
                {
                    string variableName = item.Name;
                    var isReadonly = false;
                    string? subtext = null;
                    var isSetByReference = variablesSetThroughReference.ContainsKey(variableName);
                    if (variablesSetThroughReference.ContainsKey(variableName))
                    {
                        isReadonly = true;
                        subtext = SetByCaption(variablesSetThroughReference[variableName]);
                    }
                    var property = CreatePropertyData(effectiveElementSave, instanceSave, currentState, amountToDisplay, item, isReadonly, isSetByReference, subtext, addedNames, variablesSetThroughReference.GetValueOrDefault(variableName));

                    if(property != null)
                    {
                        propertyList.Add(property);
                        addedNames.Add(property.OriginalName);
                    }
                }
            }
        }
        // else if screen
        else if (instanceSave == null && effectiveElementSave as ScreenSave != null)
        {
            var defaultElementState = _standardElementsManager.GetDefaultStateFor("Screen")!;
            var variables = defaultElementState.Variables;

            foreach (var item in variables)
            {
                // Shouldn't we check state?
                string variableName = item.Name;
                var isReadonly = false;
                string? subtext = null;
                var isSetByReference = variablesSetThroughReference.ContainsKey(variableName);
                if (isSetByReference)
                {
                    isReadonly = true;
                    subtext = SetByCaption(variablesSetThroughReference[variableName]);
                }
                var property = CreatePropertyData(effectiveElementSave, instanceSave, currentState, amountToDisplay, item, isReadonly, isSetByReference, subtext, addedNames, variablesSetThroughReference.GetValueOrDefault(variableName));

                if (property != null)
                {
                    propertyList.Add(property);
                    addedNames.Add(property.OriginalName);
                }
            }
        }


        // DefaultChildContainer (a.k.a. "Default Slot") should only appear on the component
        // itself, never on instances or screens. Add it to addedNames so the per-variable
        // loop below dedups it instead of re-adding it from the component's default state.
        if(!shouldShowChildContainer)
        {
            string variableName = "DefaultChildContainer";
            propertyList.RemoveAll(item => item.OriginalName == variableName);
            addedNames.Add(variableName);
        }

        #region Loop through all variables

        Dictionary<string, string> exposedVariables = new Dictionary<string, string>();
        if (instanceSave != null)
        {
            if (instanceOwner != null)
            {
                // Includes exposures declared on the owner's base types, most derived first (#7650).
                foreach (var variable in ExposedVariableLookup.GetExposures(instanceOwner, instanceSave))
                {
                    var definingVariable = GetVariableFromThisOrBase(effectiveElementSave, variable.GetRootName()) ??
                        ObjectFinder.Self.GetRootVariable(variable.Name, instanceOwner);
                    if (definingVariable != null)
                    {
                        // GetExposures keeps only variables with an ExposedAsName; derived comes first and wins.
                        exposedVariables.TryAdd(definingVariable.Name, variable.ExposedAsName!);
                    }
                }
            }
        }

        // We want to use the default state to get all possible
        // variables because the default state will always set all
        // variables.  We then look at the current state to get the
        // actual value
        for (int i = 0; i < defaultState.Variables.Count; i++)
        {
            VariableSave defaultVariable = defaultState.Variables[i];

            string variableName = defaultVariable.Name;
            var isReadonly = false;
            string? subtext = null;
            var isSetByReference = variablesSetThroughReference.ContainsKey(variableName);
            if (isSetByReference)
            {
                isReadonly = true;
                subtext = SetByCaption(variablesSetThroughReference[variableName]);
            }

            if (instanceSave != null)
            {

                if (exposedVariables.ContainsKey(defaultVariable.Name))
                {
                    if (!string.IsNullOrEmpty(subtext))
                    {
                        subtext += "\n";
                    }
                    subtext += "Exposed as " + exposedVariables[defaultVariable.Name];
                }
            }

            var shouldSkip = false;

            if(currentState != effectiveElementSave.DefaultState &&
                defaultVariable.IsState(effectiveElementSave, out ElementSave? categoryContainer, out StateSaveCategory? category))
            {
                if(category?.States.Contains(currentState) == true)
                {
                    shouldSkip = true;
                }
            }

            if(!shouldSkip)
            {
                var property = CreatePropertyData(effectiveElementSave, instanceSave, currentState, amountToDisplay, defaultVariable, isReadonly, isSetByReference, subtext, addedNames, variablesSetThroughReference.GetValueOrDefault(variableName));
                if(property != null)
                {
                    propertyList.Add(property);
                    addedNames.Add(property.OriginalName);
                }
            }
        }

        #endregion

        DisableRowsSetByForcedCategories(propertyList, instanceOwner ?? effectiveElementSave, instanceSave, currentState);
    }

    /// <summary>
    /// Makes read-only each row whose variable a category state the canvas always layers on top sets (Enabled,
    /// picked by a Forms behavior's <c>ButtonCategoryState = IsEnabled ? ...</c>), since a value set here never shows.
    /// </summary>
    private static void DisableRowsSetByForcedCategories(List<PropertyData> propertyList, ElementSave element,
        InstanceSave? instanceSave, StateSave? currentState)
    {
        IReadOnlyDictionary<string, StateSaveCategory> forced =
            BehaviorToolOnlyReferencesApplier.GetVariablesSetByForcedCategories(element, currentState);
        if (forced.Count == 0)
        {
            return;
        }

        for (int i = 0; i < propertyList.Count; i++)
        {
            PropertyData property = propertyList[i];
            string qualifiedName = instanceSave != null ? $"{instanceSave.Name}.{property.OriginalName}" : property.OriginalName;
            if (!property.IsReadOnly && forced.TryGetValue(qualifiedName, out StateSaveCategory? category))
            {
                propertyList[i] = property with
                {
                    IsReadOnly = true,
                    ToolTipText = $"A \"{category.Name}\" state is always applied on top of this state and sets this variable, " +
                        $"so a value here never shows. Edit it in the \"{category.Name}\" states."
                };
            }
        }
    }

    /// <summary>
    /// Maps variable name to the right side of the reference assigning it, for every variable the
    /// grid should show as reference-driven (read-only, with the assignment as subtext). Composite
    /// lines are expanded first: <c>Color = Other.FillColor</c> is stored collapsed but applied as
    /// Red/Green/Blue, and only the channel rows exist in the grid - without expanding here the
    /// swatch stays editable and silently loses its value on the next apply (issue #4942).
    /// </summary>
    // A row bound to a design token shows the token as a pill in its field (#8996), so it gets no "Set by" line.
    internal static string? SetByCaption(string rightSide) =>
        DesignTokenReferences.IsSingleToken(rightSide) ? null : "Set by " + rightSide;

    // The right side a row's caption shows. A composite token line (Color = {Brand:c}) expands to channel reads of the
    // token ({Brand:c}.Alpha) that only the resolver understands, so its rows show the token the user wrote.
    private static string CaptionRightSide(string line, string expanded, int expandedEquals)
    {
        string written = line.Substring(line.IndexOf('=') + 1).Trim();
        return DesignTokenReferences.IsSingleToken(written) ? written : expanded.Substring(expandedEquals + 1).Trim();
    }

    // The instance type's own list applies inside the instance even when the shown element has a list for the instance,
    // which hides it from the recursive walk; its lines fill in the variables that list does not set (#9073).
    private static void AddInstanceTypeReferences(Dictionary<string, string> variablesSetThroughReference, ElementSave instanceType,
        StateSave? currentState, string variableListName)
    {
        VariableListSave? typeList = ReferenceListDeclaration.GetInstanceTypeList(instanceType);
        if (typeList == null || currentState?.GetVariableListRecursive(variableListName) == typeList)
        {
            return;
        }
        foreach (KeyValuePair<string, string> pair in GetVariablesSetThroughReferences(instanceType, instanceType.DefaultState, "VariableReferences"))
        {
            if (!pair.Key.Contains('.'))
            {
                variablesSetThroughReference.TryAdd(pair.Key, pair.Value);
            }
        }
    }

    public static Dictionary<string, string> GetVariablesSetThroughReferences(ElementSave elementSave, StateSave? currentState, string variableListName)
    {
        Dictionary<string, string> variablesSetThroughReference = new Dictionary<string, string>();

        var value = currentState?.GetValueRecursive(variableListName) as IList;
        if (value != null)
        {
            foreach (var item in value)
            {
                var assignment = item as string;
                if (assignment?.Contains("=") == true)
                {
                    foreach (var expanded in ElementSaveExtensions.ExpandCompositeReferenceLine(assignment, elementSave, value))
                    {
                        var indexOfEquals = expanded.IndexOf("=");
                        if (indexOfEquals == -1)
                        {
                            continue;
                        }
                        var variableName = expanded.Substring(0, indexOfEquals).Trim();
                        variablesSetThroughReference[variableName] = CaptionRightSide(assignment, expanded, indexOfEquals);
                    }
                }
            }
        }

        HashSet<InstanceSave> instancesWithExposedVariables = new HashSet<InstanceSave>();
        // Exposures declared on base types count too (#7650).
        foreach (var variable in ExposedVariableLookup.GetExposures(elementSave))
        {
            if (!string.IsNullOrEmpty(variable.SourceObject))
            {
                var instance = elementSave.GetInstance(variable.SourceObject);
                if (instance != null)
                {
                    instancesWithExposedVariables.Add(instance);
                }
            }
        }

        foreach (var instanceWithExposedVariables in instancesWithExposedVariables)
        {
            var instanceVariableListName = "VariableReferences";

            var instanceRfv = new RecursiveVariableFinder(instanceWithExposedVariables, elementSave);

            var variable = instanceRfv.GetVariableList(instanceVariableListName);

            if (variable?.ValueAsIList != null)
            {
                var channelOwner = ObjectFinder.Self.GetElementSave(instanceWithExposedVariables);

                foreach (string? item in variable.ValueAsIList)
                {
                    if(item == null || item.StartsWith("//"))
                    {
                        continue;
                    }

                    foreach (var expanded in ElementSaveExtensions.ExpandCompositeReferenceLine(item, channelOwner, variable.ValueAsIList))
                    {
                        var indexOfEquals = expanded.IndexOf("=");

                        if(indexOfEquals == -1)
                        {
                            continue;
                        }

                        try
                        {
                            var variableName = instanceWithExposedVariables.Name + "." + expanded.Substring(0, indexOfEquals).Trim();
                            variablesSetThroughReference[variableName] = CaptionRightSide(item, expanded, indexOfEquals);
                        }
                        // swallow this exception, anything could be typed in this text box, and we don't
                        // want to crash here because of it.
                        catch { }
                    }
                }
            }
        }

        return variablesSetThroughReference;
    }

    public List<VariableCategoryDescriptor> GetCategories(BehaviorSave behavior, InstanceSave? instance)
    {
        var categories = new List<VariableCategoryDescriptor>();

        if (instance != null)
        {
            var propertyList = new List<PropertyData>();
            AddNameAndBaseTypeProperties(propertyList, null, instance, isReadOnly: false);

            foreach(var item in propertyList)
            {
                var entry = CreateEntryFromPropertyData(null, instance, null, null, item);

                if (entry == null)
                {
                    continue;
                }
                string category = item.Category?.Trim() ?? "";

                var categoryToAddTo = categories.FirstOrDefault(c => c.Name == category);

                if (categoryToAddTo == null)
                {
                    categoryToAddTo = new VariableCategoryDescriptor(category);
                    categories.Add(categoryToAddTo);
                }

                categoryToAddTo.Members.Add(entry);
            }

        }

        return categories;
    }


    public List<VariableCategoryDescriptor> GetCategories(ElementSave instanceOwner, InstanceSave? instance, StateSave stateSave, StateSaveCategory? stateSaveCategory)
    {
        var categories = new List<VariableCategoryDescriptor>();

        var properties = GetProperties(instanceOwner, instance, stateSave);

        StateSave defaultState;
        ElementSave? instanceElementSave = null;
        if(instance == null)
        {
            defaultState = GetRecursiveStateFor(instanceOwner);
        }
        else
        {
            GetDefaultState(instance, out instanceElementSave, out defaultState);
        }



        foreach (var propertyData in properties)
        {
            var entry = CreateEntryFromPropertyData(instanceOwner, instance, stateSave, stateSaveCategory, propertyData);

            if(entry == null)
            {
                continue;
            }
            string? category = propertyData.Category?.Trim();

            if(string.IsNullOrEmpty(category))
            {
                category = "General";
            }


            var categoryToAddTo = categories.FirstOrDefault(item => item.Name == category);

            if (categoryToAddTo == null)
            {
                categoryToAddTo = new VariableCategoryDescriptor(category);
                categories.Add(categoryToAddTo);
            }

            categoryToAddTo.Members.Add(entry);

        }

        AddBehaviorFormsPropertyMembers(
            instanceElementSave ?? instanceOwner,
            instanceOwner, instance, stateSave, stateSaveCategory, categories);

        // do variable lists last:
        for (int i = 0; i < defaultState.VariableLists.Count; i++)
        {
            VariableListSave variableList = defaultState.VariableLists[i];

            bool shouldInclude = GetIfShouldInclude(variableList, instanceOwner, instance)
                && !variableList.IsHiddenInPropertyGrid;

            if (shouldInclude)
            {
                string listRootName = variableList.Name.Contains('.')
                    ? variableList.Name.Substring(variableList.Name.LastIndexOf('.') + 1)
                    : variableList.Name;
                shouldInclude = instance != null
                    ? !_projectRestrictions.IsVariableHidden(instance, listRootName)
                    : !_projectRestrictions.IsVariableHidden(instanceOwner, listRootName);
            }

            if (shouldInclude && instance != null && instanceElementSave != null)
            {
                if (ObjectFinder.Self.IsVariableHiddenRecursively(instanceElementSave, variableList.Name))
                {
                    var qualifiedName = instance.Name + "." + variableList.Name;
                    var isExplicitlySet = stateSave.VariableLists.Any(vl => vl.Name == qualifiedName);
                    if (!isExplicitlySet)
                    {
                        shouldInclude = false;
                    }
                }
            }

            if (shouldInclude)
            {
                VariableGridEntry entry;

                Type? type = null;

                if(variableList.Type == "string")
                {
                    type = typeof(List<string>);
                }

                string variableName = instance != null
                    ? instance.Name + "." + variableList.Name
                    : variableList.Name;

                entry = new VariableGridEntry(
                    null,
                    null,
                    type,
                    false,
                    false,
                    false,
                    stateSave,
                    stateSaveCategory,
                    variableName,
                    instance,
                    instanceOwner,
                    _selectedState,
                    _undoManager,
                    _guiCommands,
                    _fileCommands,
                    _setVariableLogic,
                    _wireframeObjectManager,
                    _pluginManager,
                    _hotkeyManager,
                    _deleteVariableService,
                    _exposeVariableService,
                    _editVariableService,
                    _typeManager,
                    _clipboardService);

                // moved to internal
                //srim.SetToDefault += (memberName) => ResetVariableToDefault(srim);
                // Only if nothing else (a raw Type override, or the ComboBox/File classification)
                // already implies a displayer:
                if(entry.PreferredDisplayerKind == VariableDisplayerKind.Default)
                {
                    entry.PreferredDisplayerKindOverride = VariableDisplayerKind.ListBox;
                }

                List<CategorySetting> settings = _subtextLogic.GetCategorySettings(variableList, variableList.Name, instanceOwner, instance);
                List<StateSaveCategory> settingCategories = settings.Select(setting => setting.Category).ToList();
                entry.DetailText = SubtextLogic.AppendSetBy(entry.DetailText, settingCategories);
                entry.CategoryColorName = CategoryColors.GetFirstName(settingCategories);

                if (instance == null && instanceOwner.VariablesHiddenFromInstances?.Contains(variableList.Name) == true)
                {
                    var hiddenText = "Hidden from instances";
                    entry.DetailText = string.IsNullOrEmpty(entry.DetailText)
                        ? hiddenText
                        : entry.DetailText + "\n" + hiddenText;
                }
                entry.MoreDetailLinks = _referenceLinkLogic.GetCategoryLinks(settings, variableName, entry.DetailText);

                string? category = variableList.Category;

                var categoryToAddTo = categories.FirstOrDefault(item => item.Name == category);

                if (categoryToAddTo == null)
                {
                    categoryToAddTo = new VariableCategoryDescriptor(category);
                    categories.Add(categoryToAddTo);
                }

                categoryToAddTo.Members.Add(entry);
            }
        }

        categories = _categorySortAndColorLogic.SortAndColorCategories(categories);

        return categories;
    }



    internal void AddBehaviorFormsPropertyMembers(
        ElementSave? elementWithBehaviors,
        ElementSave instanceOwner,
        InstanceSave? instance,
        StateSave stateSave,
        StateSaveCategory? stateSaveCategory,
        List<VariableCategoryDescriptor> categories)
    {
        if (elementWithBehaviors == null)
        {
            return;
        }

        const string categoryName = "Behavior";
        VariableCategoryDescriptor? behaviorCategory = null;

        // The behaviors of the element's whole base chain: a component derived from a Forms control
        // shows the control's rows (the nearest declaration of a name wins).
        HashSet<string> seenProperties = new HashSet<string>(StringComparer.Ordinal);

        foreach (BehaviorSave behavior in FormsBehaviorChain.GetBehaviors(elementWithBehaviors))
        {
            foreach (var formsProperty in behavior.FormsProperties)
            {
                if (string.IsNullOrEmpty(formsProperty.Name) || !seenProperties.Add(formsProperty.Name))
                {
                    // Can occur when a project is at the legacy (v1) gumx format and the
                    // .behx uses the v2 compact attribute form for FormsProperty entries —
                    // VariableSave properties stay null because the legacy serializer
                    // expects element-form children, not attributes. Skip rather than
                    // crash; the project needs to be saved at v2 for FormsProperty to work.
                    continue;
                }

                string variableName = instance != null
                    ? instance.Name + "." + formsProperty.Name
                    : formsProperty.Name;

                // If a member with this name already exists in another category — typically
                // because the standard properties pass picked up a value the user authored
                // on the component's default state — relocate it. The behavior owns the
                // categorization for FormsProperties; preserving the existing member also
                // keeps any DetailText, displayer hints, and converter wiring it accumulated.
                VariableGridEntry? existing = null;
                VariableCategoryDescriptor? sourceCategory = null;
                foreach (var candidate in categories)
                {
                    var match = candidate.Members.FirstOrDefault(m => m.Name == variableName);
                    if (match != null)
                    {
                        existing = match;
                        sourceCategory = candidate;
                        break;
                    }
                }

                if (behaviorCategory == null)
                {
                    behaviorCategory = categories.FirstOrDefault(c => c.Name == categoryName);
                    if (behaviorCategory == null)
                    {
                        behaviorCategory = new VariableCategoryDescriptor(categoryName);
                        categories.Add(behaviorCategory);
                    }
                }

                string? exposedAsName = instance == null
                    ? null
                    : ExposedVariableLookup.GetExposure(instanceOwner, instance, formsProperty.Name)?.ExposedAsName;

                if (existing != null)
                {
                    AppendExposedAsText(existing, exposedAsName);
                    if (sourceCategory == behaviorCategory)
                    {
                        continue;
                    }
                    sourceCategory!.Members.Remove(existing);
                    behaviorCategory.Members.Add(existing);
                    continue;
                }

                // A Component value is a component name, picked from the project's components.
                bool isComponent = formsProperty.Type == ComponentVariableType.Name;
                Type? type = isComponent ? typeof(string) : _typeManager.GetTypeFromString(formsProperty.Type);

                var entry = new VariableGridEntry(
                    attributes: null,
                    converter: isComponent ? new AvailableComponentsConverter(() => _projectState.GumProjectSave) : null,
                    componentType: type,
                    isReadOnly: false,
                    isAssignedByReference: false,
                    isVariable: true,
                    stateSave,
                    stateSaveCategory,
                    variableName,
                    instance,
                    instanceOwner,
                    _selectedState,
                    _undoManager,
                    _guiCommands,
                    _fileCommands,
                    _setVariableLogic,
                    _wireframeObjectManager,
                    _pluginManager,
                    _hotkeyManager,
                    _deleteVariableService,
                    _exposeVariableService,
                    _editVariableService,
                    _typeManager,
                    _clipboardService);

                // Surface the behavior's declared default (FormsProperty.Value) so the grid
                // reflects e.g. IsEnabled = true even before the user authors anything. The
                // closure captures the FormsProperty so a future .behx edit (after reload)
                // is picked up; the captured reference doesn't go stale because the entry
                // is rebuilt whenever the variable grid recomputes.
                VariableSave declaration = formsProperty;
                Type? enumType = type != null ? (Nullable.GetUnderlyingType(type) ?? type) : null;
                entry.DefaultValueFallback = () =>
                    // The .behx always authors an enum default as a raw XML string (e.g.
                    // <Value xsi:type="xsd:string">Vertical</Value> - XML has no native enum
                    // representation). The combo box displayer selects by matching a boxed
                    // enum instance against its Enum.GetValues item list, so a raw string never
                    // matches and the row renders unselected instead of showing the grayed
                    // default. Mirrors the equivalent runtime-side coercion in
                    // BehaviorFormsPropertyApplier.Apply.
                    enumType?.IsEnum == true && declaration.Value is string enumValueName
                        ? Enum.Parse(enumType, enumValueName, ignoreCase: true)
                        : declaration.Value;

                // Seed the row's display text from the FormsProperty's authored Description
                // (persisted in the .behx). Later state-dependent hints set elsewhere via
                // entry.DetailText can still overwrite or append to this seed.
                if (!string.IsNullOrEmpty(formsProperty.Description))
                {
                    entry.DetailText = formsProperty.Description;
                }

                AppendExposedAsText(entry, exposedAsName);

                behaviorCategory.Members.Add(entry);
            }
        }
    }

    /// <summary>
    /// A Forms property row is not built from a default-state variable, so the exposed-variable pass in
    /// FillPropertyList never reaches it; this adds the same "Exposed as X" line to it (#7641).
    /// </summary>
    private static void AppendExposedAsText(VariableGridEntry entry, string? exposedAsName)
    {
        if (string.IsNullOrEmpty(exposedAsName))
        {
            return;
        }

        string text = "Exposed as " + exposedAsName;
        if (entry.DetailText?.Contains(text) == true)
        {
            return;
        }

        entry.DetailText = string.IsNullOrEmpty(entry.DetailText) ? text : entry.DetailText + "\n" + text;
    }

    private VariableGridEntry? CreateEntryFromPropertyData(ElementSave? instanceOwner, InstanceSave? instance,
        StateSave? stateSave, StateSaveCategory? stateSaveCategory, PropertyData propertyData)
    {
        // early continue
        var browsableAttribute = propertyData.Attributes?.FirstOrDefault(item => item is BrowsableAttribute);

        var isMarkedAsNotBrowsable = browsableAttribute != null && (browsableAttribute as BrowsableAttribute)?.Browsable == false;
        if (isMarkedAsNotBrowsable)
        {
            return null;
        }

        string variableName = instance != null
            ? instance.Name + "." + propertyData.OriginalName
            : propertyData.OriginalName;

        var entry = new VariableGridEntry(
            propertyData.Attributes,
            propertyData.Converter,
            propertyData.ComponentType,
            propertyData.IsReadOnly,
            propertyData.IsAssignedByReference,
            true,
            stateSave,
            stateSaveCategory,
            variableName,
            instance,
            instanceOwner,
            _selectedState,
            _undoManager,
            _guiCommands,
            _fileCommands,
            _setVariableLogic,
            _wireframeObjectManager,
            _pluginManager,
            _hotkeyManager,
            _deleteVariableService,
            _exposeVariableService,
            _editVariableService,
            _typeManager,
            _clipboardService
            );

        // Override the display name if specified in PropertyData
        if (!string.IsNullOrEmpty(propertyData.DisplayName))
        {
            entry.DisplayName = propertyData.DisplayName;
        }

        entry.ToolTipText = propertyData.ToolTipText;
        entry.CategoryColorName = propertyData.CategoryColorName;

        if (propertyData.PropertiesToSetOnDisplayer != null)
        {
            foreach (var kvp in propertyData.PropertiesToSetOnDisplayer)
            {
                entry.PropertiesToSetOnDisplayer[kvp.Key] = kvp.Value;
            }
        }

        // moved to internal
        //srim.SetToDefault += (memberName) => ResetVariableToDefault(srim);
        SetDetail(stateSave, propertyData, entry, variableName, instance, instanceOwner);

        if(stateSave != null)
        {
            if (_subtextLogic.HasSubtextFunctionFor(stateSave, variableName))
            {
                // The grid rebuilds when the underlying Value changes, so a headless caller can't
                // subscribe directly the way the old WPF-only InstanceMember.PropertyChanged did.
                // The WPF adapter (StateReferencingInstanceMember) generically invokes this hook and
                // re-reads the detail text and links whenever its own "Value" PropertyChanged fires.
                entry.RecomputeDetailTextOnValueChanged = () => SetDetail(stateSave, propertyData, entry, variableName, instance, instanceOwner);
            }
        }

        return entry;
    }

    // The detail text and its links, built in one place so a recompute after a value change gives the same lines and links.
    private void SetDetail(StateSave? stateSave, PropertyData propertyData, VariableGridEntry entry, string variableName,
        InstanceSave? instance, ElementSave? instanceOwner)
    {
        SetSubtext(stateSave, propertyData.Subtext, entry, variableName);
        entry.DetailLink = null;
        entry.DetailAction = null;
        entry.MoreDetailLinks = null;

        if (propertyData.ReferenceSource != null && instanceOwner != null)
        {
            // A token row has no "Set by" line to link or unlink from; its pill's x removes the token.
            bool isToken = DesignTokenReferences.IsSingleToken(propertyData.ReferenceSource);
            if (!isToken)
            {
                // A line the instance's type declares names that type's instances (#9073).
                ElementSave linkScope = stateSave == null ? instanceOwner
                    : ReferenceListDeclaration.FindInInstanceType(instance, instanceOwner, stateSave, propertyData.OriginalName, ObjectFinder.Self)?.Element ?? instanceOwner;
                entry.DetailLink = _referenceLinkLogic.GetLink(propertyData.ReferenceSource, linkScope);
            }
            if (stateSave != null)
            {
                if (!isToken)
                {
                    entry.DetailAction = _referenceLinkLogic.GetUnlinkAction(propertyData.OriginalName, instance, instanceOwner, stateSave);
                }

                // A reference declared in another state or a base element is unlinked there, so the row says where (#9070).
                ReferenceDeclaration? declaration = !isToken && entry.DetailAction == null
                    ? _referenceLinkLogic.GetDeclaration(propertyData.OriginalName, instance, instanceOwner, stateSave)
                    : null;
                if (declaration != null)
                {
                    (entry.DetailText, DetailTextLink link) = declaration.AppendTo(entry.DetailText);
                    entry.MoreDetailLinks = new[] { link };
                }

                // The note is a second line under "Set by ...": the row keeps its last value (#7512).
                string? note = _referenceStatusLogic.GetNote(propertyData.OriginalName, instance, instanceOwner, stateSave);
                if (!string.IsNullOrEmpty(note))
                {
                    entry.DetailText = string.IsNullOrEmpty(entry.DetailText) ? note : entry.DetailText + "\n" + note;
                }
            }
        }

        if (propertyData.SetBy != null)
        {
            // Placed on the finished text: lines added later only follow the "Set by" line, so its position holds.
            IReadOnlyList<DetailTextLink>? categoryLinks = _referenceLinkLogic.GetCategoryLinks(propertyData.SetBy, variableName, entry.DetailText);
            if (categoryLinks != null)
            {
                entry.MoreDetailLinks = entry.MoreDetailLinks == null ? categoryLinks : entry.MoreDetailLinks.Concat(categoryLinks).ToList();
            }
        }
    }

    private void SetSubtext(StateSave? stateSave, string? subtext, VariableGridEntry entry, string variableName)
    {
        entry.DetailText = subtext;
        string? extraDetail = null;
        if (stateSave != null)
        {
            extraDetail = _subtextLogic.GetSubtextForCurrentState(stateSave, variableName);


        }
        if (!string.IsNullOrEmpty(extraDetail))
        {
            if (!string.IsNullOrEmpty(entry.DetailText))
            {
                entry.DetailText += "\n";
            }
            entry.DetailText += extraDetail;
        }
    }

    private StateSave GetRecursiveStateFor(ElementSave elementSave, StateSave? stateToAddTo = null)
    {
        // go bottom up
        var baseElement = ObjectFinder.Self.GetBaseElement(elementSave);
        if (baseElement != null)
        {
            stateToAddTo = GetRecursiveStateFor(baseElement, stateToAddTo);
        }
        if(stateToAddTo == null)
        {
            stateToAddTo = new StateSave();
        }


        var existingVariableNames = stateToAddTo.Variables.Select(item => item.Name);
        var existingVariableListNames = stateToAddTo.VariableLists.Select(item => item.Name);

        if (elementSave is StandardElementSave)
        {
            // A standard element's name is always a registered type; GetDefaultStateFor throws otherwise.
            var defaultStates = _standardElementsManager.GetDefaultStateFor(elementSave.Name)!;
            var variablesToAdd = defaultStates.Variables
                .Select(item => item.Clone())
                .Where(item => existingVariableNames.Contains(item.Name) == false);

            stateToAddTo.Variables.AddRange(variablesToAdd);

            var variableListsToAdd = defaultStates.VariableLists
                .Select(item => item.Clone())
                .Where(item => existingVariableListNames.Contains(item.Name) == false);

            stateToAddTo.VariableLists.AddRange(variableListsToAdd);
        }
        else
        {
            var variablesToAdd = elementSave.GetDefaultStateOrThrow().Variables
                .Select(item => item.Clone())
                .Where(item => existingVariableNames.Contains(item.Name) == false);

            stateToAddTo.Variables.AddRange(variablesToAdd);

            var variableListsToAdd = elementSave.GetDefaultStateOrThrow().VariableLists
                .Select(item => item.Clone())
                .Where(item => existingVariableListNames.Contains(item.Name) == false);

            stateToAddTo.VariableLists.AddRange(variableListsToAdd);
        }

        // https://github.com/vchelaru/Gum/issues/1023
        foreach (var category in elementSave.Categories)
        {
            var expectedName = category.Name + "State";

            var variable = GetVariableFromThisOrBase(elementSave, expectedName);
            if (variable != null)
            {
                stateToAddTo.Variables.Add(variable);
            }
        }

        return stateToAddTo;
    }

    /// <summary>
    /// Headless replacement for <c>ElementSaveExtensionMethodsGumTool.GetVariableFromThisOrBase</c>
    /// (which resolves <see cref="ISelectedState"/> via <c>Locator</c> instead of injection): uses the
    /// selected state when this element is the one currently selected, else its default state. Mirrors
    /// <see cref="VariableGridEntry"/>'s identically-named private helper.
    /// </summary>
    private VariableSave? GetVariableFromThisOrBase(ElementSave element, string variable)
    {
        var stateToPullFrom = element == _selectedState.SelectedElement && _selectedState.SelectedStateSave != null
            ? _selectedState.SelectedStateSave
            : element.GetDefaultStateOrThrow();

        return stateToPullFrom.GetVariableRecursive(variable);
    }

    private void FillPropertyList(List<PropertyData> properties, InstanceSave instanceSave, ElementSave? instanceOwner, StateSave currentState)
    {
        GetDefaultState(instanceSave, out ElementSave? instanceBaseType, out StateSave defaultStateForInstanceBaseTypeElement);

        if(instanceBaseType != null)
        {
            FillPropertyList(properties, instanceOwner, instanceSave, instanceBaseType, defaultStateForInstanceBaseTypeElement, currentState, AmountToDisplay.ElementAndExposedOnly);
        }
        else
        {
            // We have an instance that has been selected that does not have a base type.
            // This can happen if the instance references a component type that doesn't exist.
            // We still want to let the user make edits to this object to fix the problem:
            bool isDefault = currentState == instanceOwner?.DefaultState;
            if (instanceSave.DefinedByBase)
            {
                isDefault = false;
            }

            AddNameAndBaseTypeProperties(properties, instanceOwner, instanceSave, isReadOnly: isDefault == false);
        }
    }

    /// <summary>
    /// Retrieves the base element type and its default state for the specified instance.
    /// </summary>
    private void GetDefaultState(InstanceSave instanceSave, out ElementSave? instanceBaseType, out StateSave defaultState)
    {
        instanceBaseType = instanceSave.GetBaseElementSave();
        if (instanceBaseType != null)
        {
            if (instanceBaseType is StandardElementSave)
            {
                // if we use the standard elements manager, we don't get any custom categories, so we need to add those:
                // A standard element's name is always a registered type; GetDefaultStateFor throws otherwise.
                defaultState = _standardElementsManager.GetDefaultStateFor(instanceBaseType.Name)!.Clone();
                foreach (var category in instanceBaseType.Categories)
                {
                    var expectedName = category.Name + "State";

                    var variable = GetVariableFromThisOrBase(instanceBaseType, expectedName);
                    if (variable != null)
                    {
                        defaultState.Variables.Add(variable);
                    }
                }
            }
            else
            {
                defaultState = GetRecursiveStateFor(instanceBaseType);
            }
        }
        else
        {
            defaultState = new StateSave();
        }
    }

    private bool GetIfHiddenByProjectRules(ElementSave elementSave, InstanceSave? instanceSave, VariableSave defaultVariable) =>
        _projectRestrictions.IsVariableHidden(elementSave, instanceSave, defaultVariable);

    private PropertyData? CreatePropertyData(ElementSave elementSave, InstanceSave? instanceSave, StateSave currentState,
        AmountToDisplay amountToDisplay, VariableSave defaultVariable, bool forceReadOnly, bool isAssignedByReference, string? subtext, HashSet<string> addedNames, string? referenceSource = null)
    {
        ElementSave? container = elementSave;
        if (instanceSave != null)
        {
            container = instanceSave.ParentContainer;
        }

        // Not sure why we were passing elementSave to this function:
        // I added a container object
        //bool shouldInclude = GetIfShouldInclude(defaultVariable, elementSave, instanceSave, ses);
        bool shouldInclude = _variableSaveLogic.GetIfVariableIsActive(defaultVariable, container, instanceSave);

        shouldInclude &= (
            string.IsNullOrEmpty(defaultVariable.SourceObject) ||
            amountToDisplay == AmountToDisplay.AllVariables ||
            !string.IsNullOrEmpty(defaultVariable.ExposedAsName));

        shouldInclude &= !addedNames.Contains(defaultVariable.Name);

        if (shouldInclude)
        {
            // Hide variables newer than the loaded project's version (v3 fill/dropshadow/gradient,
            // LocalizeText, ColorOperation, ...) so the grid doesn't surface variables the project's
            // runtime won't honor. See ShapeVariableVersionGate.
            var projectVersion = ObjectFinder.Self.GumProjectSave?.Version ?? 0;
            if (projectVersion < GumProjectSave.NativeVersion)
            {
                var rootStandardTypeName = (instanceSave != null
                    ? ObjectFinder.Self.GetRootStandardElementSave(instanceSave)
                    : ObjectFinder.Self.GetRootStandardElementSave(elementSave))?.Name;
                if (_shapeVariableVersionGate.GetIfHiddenForProjectVersion(
                        defaultVariable.GetRootName(), rootStandardTypeName, projectVersion))
                {
                    shouldInclude = false;
                }
            }
        }

        if (shouldInclude && GetIfHiddenByProjectRules(elementSave, instanceSave, defaultVariable))
        {
            shouldInclude = false;
        }

        if (shouldInclude && instanceSave != null)
        {
            var hiddenCheckName = !string.IsNullOrEmpty(defaultVariable.ExposedAsName)
                ? defaultVariable.ExposedAsName
                : defaultVariable.Name;
            if (ObjectFinder.Self.IsVariableHiddenRecursively(elementSave, hiddenCheckName))
            {
                var qualifiedName = instanceSave.Name + "." + defaultVariable.Name;
                var authored = currentState.Variables.FirstOrDefault(v => v.Name == qualifiedName);
                // A value materialized by a behavior tool-only reference (e.g.
                // ButtonCategoryState = IsEnabled ? "Enabled" : "Disabled") is not user-authored,
                // so the "explicitly set" escape hatch must not un-hide it - otherwise it surfaces
                // as an editable combo that fights the FormsProperty driving it (issue #3028).
                // A value no driving line can produce (a ScrollViewer instance authoring Focused) was
                // authored by hand, so it stays visible.
                if (authored == null || IsProducibleByToolOnlyReference(elementSave, hiddenCheckName, authored.Value))
                {
                    shouldInclude = false;
                }
            }
        }

        var isState = defaultVariable.IsState(elementSave, out ElementSave? categoryContainer, out StateSaveCategory? categorySave);

        if(isState && shouldInclude)
        {
            // uncategorized states are only default, so don't show it:
            shouldInclude = categorySave != null;
        }

        if (shouldInclude)
        {
            TypeConverter typeConverter = _variableSaveLogic.GetTypeConverter(defaultVariable, elementSave);
            if (typeConverter is AvailableAnimationNamesConverter animationNamesConverter)
            {
                // The selection can hold instances of several elements, so the row names its own instance and state.
                animationNamesConverter.InstanceSave = instanceSave;
                animationNamesConverter.StateSave = currentState;
                string prefix = instanceSave != null || string.IsNullOrEmpty(defaultVariable.SourceObject) ? "" : defaultVariable.SourceObject + ".";
                animationNamesConverter.SourceFileName =
                    prefix + VariableBehindName.ForRow(defaultVariable, instanceSave, elementSave).GetReadableName("SourceFile");
            }
            else if (typeConverter is IPerRowTypeConverter perRowConverter)
            {
                VariableBehindName behind = VariableBehindName.ForRow(defaultVariable, instanceSave, elementSave);
                typeConverter = perRowConverter.ForRow(behind.Owner ?? instanceSave?.ParentContainer ?? elementSave, behind.Instance);
            }

            Attribute[] customAttributes = GetAttributesForVariable(defaultVariable);

            string? category = null;
            if (!string.IsNullOrEmpty(defaultVariable.Category))
            {
                category = defaultVariable.Category;
            }
            else if (!string.IsNullOrEmpty(defaultVariable.ExposedAsName))
            {
                var baseVariable = ObjectFinder.Self.GetRootVariable(defaultVariable.Name, elementSave);
                if(baseVariable != null)
                {
                    category = baseVariable.Category;
                }
                else
                {
                    category = "Exposed";
                }
            }

            if (string.IsNullOrEmpty(category) && isState)
            {
                category = "States and Visibility";
            }

            if(defaultVariable.Type == null)
            {
                throw new Exception($"Could not find type for {defaultVariable}");
            }

            // An unknown type name gives no type; the grid shows a text box for it.
            Type? type;

            if(!string.IsNullOrEmpty(defaultVariable.Type))
            {
                type = _typeManager.GetTypeFromString(defaultVariable.Type);
            }
            else
            {
                var rootVariable = ObjectFinder.Self.GetRootVariable(defaultVariable.Name, elementSave)
                    ?? throw new Exception($"Could not find type for {defaultVariable}");

                type = _typeManager.GetTypeFromString(rootVariable.Type);
            }

            string name = defaultVariable.Name;

            if (!string.IsNullOrEmpty(defaultVariable.ExposedAsName))
            {
                name = defaultVariable.ExposedAsName;
            }



            var propertySubtext = _subtextLogic.GetDefaultSubtext(defaultVariable, subtext, name, elementSave, instanceSave);

            var hiddenIndicatorName = !string.IsNullOrEmpty(defaultVariable.ExposedAsName)
                ? defaultVariable.ExposedAsName
                : defaultVariable.Name;
            if (instanceSave == null && elementSave.VariablesHiddenFromInstances?.Contains(hiddenIndicatorName) == true)
            {
                var hiddenText = "Hidden from instances";
                propertySubtext = string.IsNullOrEmpty(propertySubtext)
                    ? hiddenText
                    : propertySubtext + "\n" + hiddenText;
            }

            return new PropertyData(name, type, customAttributes, typeConverter, category, forceReadOnly, isAssignedByReference, propertySubtext,
                ToolTipText: defaultVariable.ToolTipText, ReferenceSource: referenceSource,
                CategoryColorName: _subtextLogic.GetCategoryColorName(defaultVariable, name, elementSave, instanceSave),
                SetBy: _subtextLogic.GetCategorySettings(defaultVariable, name, elementSave, instanceSave));
        }
        return null;
    }

    // Whether a behavior tool-only line drives variableName and could have written value: a string the line names
    // as a literal, or any value of a line that is not a category-state choice between literals.
    private static bool IsProducibleByToolOnlyReference(ElementSave elementSave, string variableName, object? value)
    {
        if (!ObjectFinder.Self.IsVariableDrivenByToolOnlyReference(elementSave, variableName))
        {
            return false;
        }
        if (value is not string text)
        {
            return true;
        }

        for (ElementSave? current = elementSave; current != null; current = ObjectFinder.Self.GetBaseElement(current))
        {
            foreach (BehaviorSave behavior in current.Behaviors.Select(ObjectFinder.Self.GetBehavior).OfType<BehaviorSave>())
            {
                foreach (string line in behavior.ToolOnlyVariableReferences)
                {
                    string[] sides = line.Split('=', 2);
                    if (sides.Length == 2 && sides[0].Trim() == variableName &&
                        (!sides[1].Contains('"') || sides[1].Contains($"\"{text}\"")))
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private void AddDefaultChildContainerProperty(List<PropertyData> propertyList, bool isDefault)
    {
        propertyList.Add(new PropertyData(
            "DefaultChildContainer",
            typeof(string),
            new Attribute[0],
            new AvailableInstancesConverter(_selectedState),
            "",
            !isDefault,
            false,
            null,
            DisplayName: "Default Slot",
            ToolTipText: "The slot instance that receives child objects by default when this component is placed inside another component or screen."));
    }

    private void AddNameAndBaseTypeProperties(List<PropertyData> pdc, ElementSave? instanceOwner, InstanceSave? instance, bool isReadOnly)
    {
        pdc.Add(new PropertyData("Name", typeof(string), new Attribute[0], TypeDescriptor.GetConverter(typeof(string)), "", isReadOnly, false, null));

        var isExcluded = false;

        if(instanceOwner != null)
        {
            RecursiveVariableFinder rfv;
            if (instance != null)
            {
                rfv = new RecursiveVariableFinder(instance, instanceOwner);
            }
            else
            {
                rfv = new RecursiveVariableFinder(instanceOwner.GetDefaultStateOrThrow());
            }
            // create a fake variable here to see if it's excluded:
            var fakeBaseTypeVariable = new VariableSave
            {
                Name = "BaseType",
            };

            isExcluded = _pluginManager.ShouldExclude(
                fakeBaseTypeVariable, rfv);
        }


        if (!isExcluded)
        {
            var baseTypeConverter = new AvailableBaseTypeConverter(instanceOwner, instance, _projectState, _projectRestrictions);
            // We may want to support Screens inheriting from other Screens in the future, but for now we won't allow it
            // "IsEditable" is a literal (rather than nameof(WpfDataUi.Controls.ComboBoxDisplay.IsEditable))
            // since this headless project must never reference WpfDataUi; the WPF ComboBoxDisplay
            // control reflectively reads this same key by name.
            pdc.Add(new PropertyData("BaseType", typeof(string), new Attribute[0], baseTypeConverter, "", isReadOnly, false, null,
                PropertiesToSetOnDisplayer: new Dictionary<string, object> { ["IsEditable"] = true }));
        }
    }

    private bool GetIfShouldInclude(VariableListSave variableList, ElementSave container, InstanceSave? currentInstance)
    {
        bool toReturn = (string.IsNullOrEmpty(variableList.SourceObject));

        if (toReturn)
        {
            StandardElementSave? rootElementSave = null;

            if (currentInstance != null)
            {
                rootElementSave = ObjectFinder.Self.GetRootStandardElementSave(currentInstance);
            }
            else if ((container is ScreenSave) == false)
            {
                rootElementSave = ObjectFinder.Self.GetRootStandardElementSave(container);
            }

            toReturn = _variableSaveLogic.GetShouldIncludeBasedOnBaseType(variableList, container, rootElementSave);
        }

        return toReturn;
    }

    private Attribute[] GetAttributesForVariable(VariableSave defaultVariable)
    {
        List<Attribute> attributes = new List<Attribute>();

        if (defaultVariable.IsFile)
        {
            attributes.Add(mFileWindowAttribute);
        }

        if (defaultVariable.IsHiddenInPropertyGrid)
        {
            attributes.Add(new BrowsableAttribute(false));
        }

        List<Attribute> attributesFromPlugins = _pluginManager.GetAttributesFor(defaultVariable);

        if(attributesFromPlugins.Count != 0)
        {
            attributes.AddRange(attributesFromPlugins);
        }

        return attributes.ToArray();
    }

}
