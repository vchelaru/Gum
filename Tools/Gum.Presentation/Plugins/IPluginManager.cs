using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Responses;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using ToolsUtilities;

namespace Gum.Plugins;

public interface IPluginManager : Gum.ProjectServices.Editing.ITopLevelNameSource
{
    // todo - interface this...
    void BeforeSavingElementSave(ElementSave savedElement);

    void AfterSavingElementSave(ElementSave savedElement);

    void BeforeSavingProjectSave(GumProjectSave savedProject);

    void ProjectLoad(GumProjectSave newlyLoadedProject);

    /// <summary>
    /// Runs work a plugin deferred from one of its event handlers with the same protection the
    /// handler had: skipped while the plugin is disabled, and a throw disables the plugin and is
    /// reported in Output instead of escaping.
    /// </summary>
    void CallGuarded(Gum.Plugins.BaseClasses.PluginBase plugin, Action action, string methodName);

    void ProjectPropertySet(string propertyName);

    void ProjectSave(GumProjectSave savedProject);

    GraphicalUiElement? CreateGraphicalUiElement(ElementSave elementSave);

    void ProjectLocationSet(FilePath filePath);

    void Export(ElementSave elementToExport);

    void ModifyDefaultStandardState(string type, StateSave stateSave);

    bool TryHandleDelete();

    void ElementRename(ElementSave elementSave, string oldName);

    void ElementAdd(ElementSave element);

    void ElementDelete(ElementSave element);

    void ElementImported(ElementSave element);

    void ElementDuplicate(ElementSave oldElement, ElementSave newElement);

    void ElementReloaded(ElementSave element);

    void StateRename(StateSave stateSave, string oldName);
    void StateAdd(StateSave stateSave);

    void StateMovedToCategory(StateSave stateSave, StateSaveCategory newCategory, StateSaveCategory oldCategory);

    void StatesReordered(StateSaveCategory? category);

    void StateDelete(StateSave stateSave);

    void ReactToStateSaveSelected(StateSave? stateSave);

    void ReactToFileChanged(FilePath filePath);

    void ReactToCustomStateSaveSelected(StateSave? stateSave);
    void RefreshStateTreeView();
    void RefreshElementTreeView(IInstanceContainer? instanceContainer = null);
    void CategoryRename(StateSaveCategory category, string oldName);
    void CategoryAdd(StateSaveCategory category);
    void CategoryDelete(StateSaveCategory category);
    void CategoryColorChange(StateSaveCategory category);
    DeleteResponse GetDeleteStateCategoryResponse(StateSaveCategory stateSaveCategory, IStateContainer element);
    DeleteResponse GetDeleteStateResponse(StateSave stateSave, IStateContainer element);
    void ReactToStateSaveCategorySelected(StateSaveCategory? category);
    void VariableAdd(ElementSave? elementSave, string variableName);
    void VariableDelete(ElementSave? elementSave, string variableName);
    /// <summary>
    /// Raised when a variable is set.
    /// </summary>
    /// <param name="parentElement">The element that contains the variable, or which contains the instance that holds the variable.</param>
    /// <param name="instance">The optional instance that holds the variable</param>
    /// <param name="unqualifiedChangedMemberName">The unqualified name. If an instance's value is set, this would be unqualified, such as "X" instead of "SpriteInstance.X"</param>
    /// <param name="oldValue">The value prior to being set.</param>
    /// <param name="isFullCommit">Whether the value is committed, as opposed to an intermediate value
    /// produced while the user is still dragging. Plugins whose reaction is expensive should only react
    /// to a committed value.</param>
    void VariableSet(ElementSave? parentElement, InstanceSave? instance, string unqualifiedChangedMemberName, object? oldValue,
        bool isFullCommit = true);
    /// <summary>
    /// Notifies plugins that a variable changed because a variable reference re-applied it.
    /// Arguments as <see cref="VariableSet"/>.
    /// </summary>
    void VariableSetThroughReference(ElementSave? parentElement, InstanceSave? instance, string unqualifiedChangedMemberName,
        object? oldValue, bool isFullCommit = true);

    /// <summary>
    /// Opens a batch of <see cref="VariableSet"/> and <see cref="VariableSetThroughReference"/> calls, as an edit
    /// of several instances makes. Plugins still hear every call, but those whose reaction covers the whole element
    /// (the error check, code generation) wait for the scope's disposal, when each affected element
    /// is announced once through the plugin base's VariableSetBatchCompleted event.
    /// </summary>
    IDisposable BeginVariableSetBatch();

    /// <summary>True between <see cref="BeginVariableSetBatch"/> and the disposal of its scope.</summary>
    bool IsInVariableSetBatch { get; }
    void VariableSelected(IStateContainer? container, VariableSave? variable);
    void VariableRemovedFromCategory(string variableName, StateSaveCategory category);
    void InstanceRename(ElementSave? element, InstanceSave instanceSave, string oldName);
    void AfterUndo();
    List<Attribute> GetAttributesFor(VariableSave variableSave);
    void ElementSelected(ElementSave? elementSave);









    ITreeNode? GetTreeNodeOver();
    IEnumerable<ITreeNode> GetSelectedNodes();
    void BehaviorSelected(BehaviorSave? behaviorSave);
    void BehaviorReferenceSelected(ElementBehaviorReference? behaviorReference, ElementSave? elementSave);
    void BehaviorVariableSelected(VariableSave? variable);
    void BehaviorCreated(BehaviorSave behavior);
    void BehaviorDeleted(BehaviorSave behavior);
    void InstanceSelected(ElementSave? elementSave, InstanceSave? instance);
    void InstanceAdd(ElementSave elementSave, InstanceSave instance);
    void InstanceDelete(ElementSave? elementSave, InstanceSave instance);
    void BehaviorInstanceAdd(BehaviorSave behavior, BehaviorInstanceSave instance);
    void BehaviorInstanceDelete(BehaviorSave behavior, BehaviorInstanceSave instance);
    void BehaviorInstanceRename(BehaviorSave behavior, BehaviorInstanceSave instance);

    void InstancesDelete(ElementSave elementSave, InstanceSave[] instances);
    StateSave? GetDefaultStateFor(string type);
    void InstanceReordered(InstanceSave instance);
    bool GetIfExtensionIsValid(string extension, ElementSave parentElement, InstanceSave? instance, string changedMember);
    void RefreshBehaviorView(ElementSave elementSave);











    IEnumerable<IPositionedSizedObject>? GetSelectedIpsos();

    /// <summary>
    /// Looks up the world position under the current cursor via plugins that can answer it (the
    /// wireframe/editor host). Parameterless rather than taking the tool-only, WinForms/KNI-coupled
    /// <c>InputLibrary.Cursor</c> so this interface can live in the headless Gum.Presentation
    /// assembly; the implementation resolves the singleton <c>InputLibrary.Cursor.Self</c> itself.
    /// </summary>
    System.Numerics.Vector2? GetWorldCursorPosition();

    /// <summary>
    /// Fills <paramref name="errors"/> with plugin-contributed errors. Typed <see cref="object"/>
    /// rather than the tool-only <c>PluginBase</c> so this interface can live in the headless
    /// Gum.Presentation assembly; pass a plugin instance to scope the check to that plugin, or
    /// omit it to run every plugin's error check.
    /// </summary>
    void FillWithErrors(List<ErrorViewModel> errors, object? plugin = null);
    bool GetIfShouldSuppressRemoveEditorHighlight();
    void FocusSearch();
    void FocusVariableFilter();
    void ShowHotkeys();
    bool ShouldExclude(VariableSave defaultVariable, RecursiveVariableFinder rvf);

    // Widened for #3753: MainBehaviorsPlugin/MainEditorTabPlugin previously took the concrete
    // PluginManager as a ctor param because these six weren't on the interface yet.
    void HighlightTreeNode(IPositionedSizedObject? positionedSizedObject);
    void HandleWireframeResized();
    void CameraChanged();
    void BeforeRender();
    void AfterRender();
    void BehaviorReferencesChanged(ElementSave elementSave);
    /// <summary>
    /// Notifies plugins that <see cref="ElementSave.VariablesHiddenFromInstances"/> changed on <paramref name="elementSave"/>.
    /// </summary>
    void VariablesHiddenFromInstancesChanged(ElementSave elementSave);

    // Widened for #3753 (concrete-field cleanup pass): SelectedState, ElementCommands, EditCommands,
    // GuiCommands, WireframeCommands, WireframeObjectManager, and ElementTreeViewManager previously took
    // the concrete PluginManager as a ctor/field type because these weren't on the interface yet.
    void RefreshVariableView(bool force);
    void WireframePropertyChanged(string propertyName);
    IRenderableIpso? CreateRenderableForType(string type);

    /// <summary>
    /// The named regions every plugin reports for <paramref name="file"/> (concatenated in plugin order; a
    /// plugin that throws is disabled and contributes none). Empty when no plugin knows the file.
    /// </summary>
    IReadOnlyList<TextureRegion> GetTextureRegions(FilePath file);

    /// <summary>Tells every plugin that the user chose <paramref name="region"/> of <paramref name="file"/> in the Texture Coordinates tab, after it was applied.</summary>
    void TextureRegionChosen(FilePath file, TextureRegion region);
    void WireframeRefreshed();
    // Sealed to object (not System.Windows.Forms.TreeNode) per the WinForms/WPF interface-leak ratchet
    // (UiDecouplingRatchetTests) -- same pattern as ITabManager.AddControl.
    void TreeNodeSelected(object? treeNode);
    bool IsInitialized { get; }
    void SetHighlightedIpso(GraphicalUiElement? positionedSizedObject);

    // Widened for #3754: PluginsDialogViewModel (the "Manage Plugins" dialog) previously called
    // the concrete PluginManager's static AllPluginContainers/ShutDownPlugin/ReenablePlugin members
    // directly. IPlugin/PluginContainer live in the tool-only Gum.csproj (which this headless
    // Gum.Presentation assembly cannot reference), so plugin identity crosses this interface as the
    // opaque PluginSummary.PluginHandle token instead - see PluginSummary.

    /// <summary>
    /// Returns a snapshot of every loaded plugin, for the "Manage Plugins" dialog.
    /// </summary>
    IReadOnlyList<PluginSummary> GetAllPluginSummaries();

    /// <summary>
    /// Returns what the plugin-folder scan found at startup, or null if plugins were never loaded.
    /// Shown in the "Manage Plugins" dialog so a plugin that is missing from the list can be told
    /// apart from one that was never installed.
    /// </summary>
    PluginScanReport? GetPluginScanReport();

    /// <summary>
    /// Disables the plugin identified by <paramref name="pluginHandle"/> as user-initiated
    /// (persisting the disabled state) and returns its updated summary.
    /// </summary>
    PluginSummary DisableUserPlugin(object pluginHandle);

    /// <summary>
    /// Re-enables a previously-disabled plugin identified by <paramref name="pluginHandle"/>,
    /// retrying its <c>StartUp()</c>, and returns its updated summary.
    /// </summary>
    PluginSummary TryEnablePlugin(object pluginHandle);
}
