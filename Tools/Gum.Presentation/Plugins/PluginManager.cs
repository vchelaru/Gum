using System;
using System.Collections.Generic;
using System.Linq;
using System.ComponentModel.Composition;
using System.Reflection;
using System.ComponentModel.Composition.Hosting;
using System.ComponentModel.Composition.Primitives;
using System.IO;
using Gum.Diagnostics;
using Gum.Plugins.BaseClasses;
using Gum.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using ToolsUtilities;
using Gum.DataTypes.Behaviors;
using RenderingLibrary.Graphics;
using Gum.Responses;
using System.Runtime.CompilerServices;
using Gum.Wireframe;
using Gum.ToolStates;
using Gum.Managers;
using Gum.Menus;
using Gum.Services;
using Gum.Reflection;
using Gum.ToolCommands;
using RenderingLibrary;
using System.Numerics;
using Gum.Commands;
using CommunityToolkit.Mvvm.Messaging;
using GumFormsPlugin;
using Gum.Dialogs;
using Gum.Services.Dialogs;
using Gum.SelectionHistory;
using Gum.Undo;
using Gum.Localization;
using Gum.Services.Fonts;
using Gum.Plugins.ImportPlugin.Manager;
using Gum.Logic;
using Gum.Logic.FileWatch;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Plugins.InternalPlugins.Hotkey.ViewModels;
using Gum.Plugins.InternalPlugins.AlignmentButtons.ViewModels;
using Gum.PropertyGridHelpers;

namespace Gum.Plugins;

#region PluginCategories enum

internal enum PluginCategories
{
    Global = 1,
    ProjectSpecific = 2,
    All = Global | ProjectSpecific
}

#endregion

public class PluginManager : IPluginManager, IUndoPluginNotifier, IDeletePluginNotifier, ICopyPastePluginNotifier, IRenamePluginNotifier
{
    #region Fields

    private readonly IPluginEnablementStore _pluginEnablementStore;
    private readonly IPluginHostConfiguration _hostConfiguration;

    private Dictionary<IPlugin, PluginContainer> mPluginContainers = new Dictionary<IPlugin, PluginContainer>();

    // Set by Initialize; the static plugin-shutdown/export helpers only run after startup.
    static PluginManager mGlobalInstance = null!;
    static List<PluginManager> mInstances = new List<PluginManager>();

    // Resolved in Initialize rather than the ctor: these services depend on IPluginManager,
    // so injecting them would be a DI cycle.
    private IGuiCommands _guiCommands = null!;
    private IMessenger _messenger = null!;
    private IDialogService _dialogService = null!;
    private IOutputManager _outputManager = null!;

    public static string PluginFolder
    {
        get
        {
            return Path.Combine(AppContext.BaseDirectory, "Plugins") + Path.DirectorySeparatorChar;
        }
    }

    #endregion

    #region Interface Lists


    /// <summary>The plugins created by <see cref="PluginInstantiator"/>; null until plugins load.</summary>
    public IEnumerable<PluginBase>? Plugins { get; set; }

    /// <summary>The loaded plugins; throws if <see cref="Plugins"/> hasn't been set yet.</summary>
    public IEnumerable<PluginBase> InitializedPlugins =>
        Plugins ?? throw new InvalidOperationException("Plugins haven't yet been initialized");

    

    #endregion

    #region Properties

    internal static List<PluginContainer> AllPluginContainers
    {
        get
        {
            List<PluginContainer> returnList = new List<PluginContainer>();

            foreach (PluginManager pluginManager in mInstances)
            {
                returnList.AddRange(pluginManager.mPluginContainers.Values);
            }

            return returnList;
        }
    }

    public Dictionary<IPlugin, PluginContainer> PluginContainers
    {
        get { return mPluginContainers; }
    }

    public bool IsInitialized => this.Plugins != null;
    #endregion

    #region Exported objects


    public static List<PluginManager> GetInstances()
    {
        return mInstances;
    }

    #endregion

    #region >>>Methods called by Gum when certain events happen<<<

    /// <summary>
    /// Writes a plugin callback failure to the Output tab and disables the plugin for the rest of
    /// the session. Reporting is non-modal so a failure raised mid-refresh does not interrupt what
    /// the user is doing, and reaches release builds rather than only DEBUG ones.
    /// </summary>
    private void ReportPluginFailure(PluginContainer container, Exception exception, string details)
    {
        // Disable first. Reporting brings the Output tab forward, which runs arbitrary tab-selection
        // handlers, and a throw there must not leave the faulty plugin enabled or escape the caller's
        // catch as a second, unhandled exception.
        container.Fail(exception, details);

        try
        {
            _outputManager.AddError(
                $"{details} (plugin \"{container.Name}\"). This plugin is disabled for the rest of this session; " +
                $"restart Gum to re-enable it.\n{exception}");
        }
        catch (Exception reportingException)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to report plugin failure: {reportingException}");
        }
    }

    /// <inheritdoc/>
    public void CallGuarded(PluginBase plugin, Action action, string methodName)
    {
        if (!PluginContainers.TryGetValue(plugin, out PluginContainer? container) || !container.IsEnabled)
        {
            return;
        }

        try
        {
            action();
        }
        catch (Exception e)
        {
            ReportPluginFailure(container, e, "Failed in " + methodName);
        }
    }

    /// <summary>
    /// Notifications that only report selection, drawing or a query, so they never follow an edit of the
    /// project. Every other notification moves <see cref="IProjectChangeVersion"/>: a new notification
    /// counts as a change until it is listed here.
    /// </summary>
    internal static readonly IReadOnlySet<string> NotificationsThatChangeNothing = new HashSet<string>
    {
        nameof(AfterRender), nameof(BeforeRender), nameof(CameraChanged), nameof(HandleWireframeResized),
        nameof(XnaInitialized), nameof(WireframePropertyChanged),
        // A canvas refresh redraws the project; it follows every selection, and font generation asks for one.
        nameof(WireframeRefreshed),
        nameof(ElementSelected), nameof(InstanceSelected), nameof(TreeNodeSelected), nameof(VariableSelected),
        nameof(BehaviorSelected), nameof(BehaviorReferenceSelected), nameof(BehaviorVariableSelected),
        nameof(ReactToStateSaveSelected), nameof(ReactToCustomStateSaveSelected),
        nameof(ReactToStateSaveCategorySelected), nameof(IpsoSelected), nameof(SetHighlightedIpso),
        nameof(HighlightTreeNode),
        nameof(RefreshBehaviorView), nameof(RefreshElementTreeView), nameof(RefreshStateTreeView),
        nameof(RefreshVariableView),
        nameof(CreateGraphicalUiElement), nameof(CreateRenderableForType), nameof(FillTopLevelNames),
        nameof(FillWithErrors), nameof(GetAttributesFor), nameof(GetDefaultStateFor), nameof(GetIfExtensionIsValid),
        nameof(GetIfShouldSuppressRemoveEditorHighlight), nameof(GetSelectedIpsos), nameof(GetSelectedNodes),
        nameof(GetTextureRegions), nameof(GetTreeNodeOver), nameof(GetWorldCursorPosition),
        nameof(FocusSearch), nameof(FocusVariableFilter), nameof(ShowHotkeys), nameof(ShowDeleteDialog),
        nameof(ShowDeleteOptions), nameof(Export),
        // After the write: the save itself changes nothing (a Before* handler may, so those count).
        nameof(AfterSavingElementSave), nameof(ProjectSave),
    };

    private readonly IProjectChangeVersion _projectChangeVersion;

    void CallMethodOnPlugin(Action<PluginBase> methodToCall, [CallerMemberName]string methodName = "")
    {
        // Moved before the handlers, so a result computed before the edit isn't reused by them, and after,
        // so one computed by an early handler isn't reused once a later handler changed the project in
        // response.
        bool mayChangeProject = !NotificationsThatChangeNothing.Contains(methodName);
        if (mayChangeProject)
        {
            _projectChangeVersion.MarkChanged();
        }
        try
        {
            CallMethodOnEachPlugin(methodToCall, methodName);
        }
        finally
        {
            if (mayChangeProject)
            {
                _projectChangeVersion.MarkChanged();
            }
        }
    }

    private void CallMethodOnEachPlugin(Action<PluginBase> methodToCall, string methodName)
    {
        var plugins = InitializedPlugins;
#if !TEST
        // let internal plugins handle changes first before external plugins.
        var sortedPlugins = plugins.OrderBy(item => !(item is IPriorityPlugin)).ToArray();
        foreach (var plugin in sortedPlugins)
        {
            // No container means the plugin hasn't started yet: a broadcast can arrive while an earlier
            // plugin's StartUp pumps the UI message loop (the Avalonia canvas creates its graphics
            // device there, and a pointer move over the tree raises hover). It has nothing to handle.
            if (!this.PluginContainers.TryGetValue(plugin, out PluginContainer? container))
            {
                continue;
            }

            if (container.IsEnabled)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    methodToCall(plugin);
                }
                catch (Exception e)
                {
                    ReportPluginFailure(container, e, "Failed in " + methodName);
                }
                finally
                {
                    sw.Stop();
                    // Only callbacks that took time: most of the hundreds of broadcasts per edit are free.
                    if (ToolLog.IsEnabled && sw.ElapsedMilliseconds >= 1)
                    {
                        ToolLog.Write("plugin " + methodName, detail: plugin.FriendlyName + " " + sw.Elapsed.TotalMilliseconds.ToString("F1") + "ms");
                    }
                    // Surface slow plugin callbacks (>50ms) so startup/load
                    // hot spots are visible without flooding output.
                    if (sw.ElapsedMilliseconds > 50)
                    {
                        var line = $"[plugin] {methodName} on {plugin.FriendlyName} took {sw.ElapsedMilliseconds} ms";
                        System.Diagnostics.Debug.WriteLine(line);
                        Console.WriteLine(line);
                        StartupTiming.Log($"    {line}");
                    }
                }
            }
        }      

#endif
    }

    public void BeforeSavingElementSave(ElementSave savedElement) => 
        CallMethodOnPlugin(plugin => plugin.CallBeforeElementSave(savedElement));

    public void AfterSavingElementSave(ElementSave savedElement) =>
        CallMethodOnPlugin(plugin => plugin.CallAfterElementSave(savedElement));

    public void BeforeSavingProjectSave(GumProjectSave savedProject) =>
        CallMethodOnPlugin(plugin => plugin.CallBeforeProjectSave(savedProject));

    public void ProjectLoad(GumProjectSave newlyLoadedProject) =>
        CallMethodOnPlugin(plugin => plugin.CallProjectLoad(newlyLoadedProject));

    public void ProjectPropertySet(string propertyName) =>
        CallMethodOnPlugin(plugin => plugin.CallProjectPropertySet(propertyName));

    public void ProjectSave(GumProjectSave savedProject) =>
        CallMethodOnPlugin(plugin => plugin.CallProjectSave(savedProject));

    /// <summary>
    /// Builds the canvas object for an element. A throw here comes from the element's data (a value
    /// the runtime object cannot take), not from a broken plugin, so it is not caught: it reaches the
    /// caller, which reports it, and the plugin stays enabled to build the element again once the
    /// value is fixed (#9336).
    /// </summary>
    public GraphicalUiElement? CreateGraphicalUiElement(ElementSave elementSave)
    {
        GraphicalUiElement? toReturn = null;
#if !TEST
        foreach (PluginBase plugin in InitializedPlugins.OrderBy(item => !(item is IPriorityPlugin)).ToArray())
        {
            if (PluginContainers.TryGetValue(plugin, out PluginContainer? container) && container.IsEnabled)
            {
                toReturn = plugin.CallCreateGraphicalUiElement(elementSave) ?? toReturn;
            }
        }
#endif
        return toReturn;
    }

    public void ProjectLocationSet(FilePath filePath) =>
        CallMethodOnPlugin(plugin => plugin.CallProjectLocationSet(filePath));

    public void Export(ElementSave elementToExport) =>
        CallMethodOnPlugin(plugin => plugin.CallExport(elementToExport));

    public void ModifyDefaultStandardState(string type, StateSave stateSave) =>
        CallMethodOnPlugin(plugin => plugin.CallAddAndRemoveVariablesForType(type, stateSave));

    public bool TryHandleDelete()
    {
        bool toReturn = false;

#if !TEST
        // let internal plugins handle changes first before external plugins.
        var sortedPlugins = InitializedPlugins.OrderBy(item => !(item is IPriorityPlugin)).ToArray();
        foreach (var plugin in sortedPlugins)
        {
            // Not started yet; see CallMethodOnPlugin.
            if (!this.PluginContainers.TryGetValue(plugin, out PluginContainer? container))
            {
                continue;
            }

            if (container.IsEnabled)
            {
                try
                {
                    if(plugin.CallTryHandleDelete())
                    {
                        toReturn = true;
                        break;
                    }
                }
                catch (Exception e)
                {
                    ReportPluginFailure(container, e, "Failed in " + nameof(TryHandleDelete));
                }
            }
        }
#endif
        return toReturn;
    }

    /// <summary>
    /// Allows all plugins to adjust the DeleteOptionsWindow whenever any object is deleted, including
    /// elements, instances, and behaviors.
    /// </summary>
    /// <param name="window">The window to modify.</param>
    /// <param name="objectsToDelete">An array of objects that may be deleted, which could be any Gum type.</param>
    public void ShowDeleteDialog(object window, Array objectsToDelete) =>
        CallMethodOnPlugin(plugin => (plugin as IDeleteOptionsDialogPlugin)?.CallDeleteOptionsWindowShow(window, objectsToDelete));

    public void DeleteConfirmed(object window, Array objectsToDelete) =>
        CallMethodOnPlugin(plugin => (plugin as IDeleteOptionsDialogPlugin)?.CallDeleteConfirmed(window, objectsToDelete));

    /// <inheritdoc/>
    public void ShowDeleteOptions(DeleteOptionsDialogViewModel dialog, Array objectsToDelete) =>
        CallMethodOnPlugin(plugin => plugin.CallDeleteOptionsShow(dialog, objectsToDelete));

    /// <inheritdoc/>
    public void ConfirmDeleteOptions(DeleteOptionsDialogViewModel dialog, Array deletedObjects) =>
        CallMethodOnPlugin(plugin => plugin.CallDeleteOptionsConfirmed(dialog, deletedObjects));

    public void ElementRename(ElementSave elementSave, string oldName) =>
        CallMethodOnPlugin(plugin => plugin.CallElementRename(elementSave, oldName));

    public void ElementAdd(ElementSave element) =>
        CallMethodOnPlugin(plugin => plugin.CallElementAdd(element));

    public void ElementDelete(ElementSave element) =>
        CallMethodOnPlugin(plugin => plugin.CallElementDelete(element));

    public void ElementImported(ElementSave element) =>
        CallMethodOnPlugin(plugin => plugin.CallElementImported(element));

    public void ElementDuplicate(ElementSave oldElement, ElementSave newElement) =>
        CallMethodOnPlugin(plugin => plugin.CallElementDuplicate(oldElement, newElement));

    public void ElementReloaded(ElementSave element) =>
        CallMethodOnPlugin(plugin => plugin.CallElementReloaded(element));

    public void StateRename(StateSave stateSave, string oldName) => 
        CallMethodOnPlugin(plugin => plugin.CallStateRename(stateSave, oldName));

    public void StateAdd(StateSave stateSave) =>
        CallMethodOnPlugin((plugin) => plugin.CallStateAdd(stateSave));

    public void StateMovedToCategory(StateSave stateSave, StateSaveCategory newCategory, StateSaveCategory oldCategory) =>
        CallMethodOnPlugin(plugin => plugin.CallStateMovedToCategory(stateSave, newCategory, oldCategory));

    public void StatesReordered(StateSaveCategory? category) =>
        CallMethodOnPlugin(plugin => plugin.CallStatesReordered(category));

    public void StateDelete(StateSave stateSave) =>
        CallMethodOnPlugin((plugin) => plugin.CallStateDelete(stateSave));

    public virtual void ReactToStateSaveSelected(StateSave? stateSave) =>
        CallMethodOnPlugin((plugin) => plugin.CallReactToStateSaveSelected(stateSave));

    public virtual void ReactToCustomStateSaveSelected(StateSave? stateSave) =>
        CallMethodOnPlugin((plugin) => plugin.CallReactToCustomStateSaveSelected(stateSave));

    public void RefreshStateTreeView() =>
        CallMethodOnPlugin(plugin => plugin.CallRefreshStateTreeView());

    public void RefreshElementTreeView(IInstanceContainer? instanceContainer = null) =>
        CallMethodOnPlugin(plugin => plugin.CallRefreshElementTreeView(instanceContainer));


    public void CategoryRename(StateSaveCategory category, string oldName) =>
        CallMethodOnPlugin((plugin) => plugin.CallStateCategoryRename(category, oldName));

    public void CategoryAdd(StateSaveCategory category) =>
        CallMethodOnPlugin((plugin) => plugin.CallStateCategoryAdd(category));

    public void CategoryDelete(StateSaveCategory category) =>
        CallMethodOnPlugin((plugin) => plugin.CallStateCategoryDelete(category));

    public void CategoryColorChange(StateSaveCategory category) =>
        CallMethodOnPlugin((plugin) => plugin.CallStateCategoryColorChange(category));

    public virtual void ReactToStateSaveCategorySelected(StateSaveCategory? category) =>
        CallMethodOnPlugin((plugin) => plugin.CallReactToStateSaveCategorySelected(category));

    public void VariableAdd(ElementSave? elementSave, string variableName) =>
        CallMethodOnPlugin((plugin) => plugin.CallVariableAdd(elementSave, variableName));

    public void VariableDelete(ElementSave? elementSave, string variableName) =>
        CallMethodOnPlugin(plugin => plugin.CallVariableDelete(elementSave, variableName));

    private HashSet<ElementSave?>? _variableSetBatchElements;

    public bool IsInVariableSetBatch => _variableSetBatchElements != null;

    public IDisposable BeginVariableSetBatch()
    {
        if (_variableSetBatchElements != null)
        {
            // Nested: the outermost scope completes the batch.
            return new VariableSetBatchScope(() => { });
        }

        _variableSetBatchElements = new HashSet<ElementSave?>();
        SetVariableSetBatchOpen(true);
        return new VariableSetBatchScope(() =>
        {
            HashSet<ElementSave?> elements = _variableSetBatchElements!;
            _variableSetBatchElements = null;
            SetVariableSetBatchOpen(false);
            foreach (ElementSave? element in elements)
            {
                CallMethodOnPlugin(plugin => plugin.CallVariableSetBatchCompleted(element), "VariableSetBatchCompleted");
            }
        });
    }

    private void SetVariableSetBatchOpen(bool isOpen)
    {
        foreach (PluginBase plugin in Plugins ?? Enumerable.Empty<PluginBase>())
        {
            plugin.IsVariableSetBatchOpen = isOpen;
        }
    }

    private sealed class VariableSetBatchScope : IDisposable
    {
        private Action? _onDispose;

        public VariableSetBatchScope(Action onDispose) => _onDispose = onDispose;

        public void Dispose()
        {
            Action? onDispose = _onDispose;
            _onDispose = null;
            onDispose?.Invoke();
        }
    }

    public void VariableSet(ElementSave? parentElement, InstanceSave? instance, string unqualifiedChangedMemberName, object? oldValue,
        bool isFullCommit = true)
    {
        _variableSetBatchElements?.Add(parentElement);
        CallMethodOnPlugin(plugin => plugin.CallVariableSet(parentElement, instance, unqualifiedChangedMemberName, oldValue, isFullCommit));
        CallMethodOnPlugin(plugin => plugin.CallVariableSetLate(parentElement, instance, unqualifiedChangedMemberName, oldValue, isFullCommit), "VariableSet (Late)");
    }

    /// <summary>
    /// Notifies plugins that a variable changed because a variable reference re-applied it. Plugins
    /// see it as <see cref="PluginBase.VariableSetThroughReference"/> or, if they don't handle that,
    /// <see cref="PluginBase.VariableSet"/>.
    /// </summary>
    public void VariableSetThroughReference(ElementSave? parentElement, InstanceSave? instance, string unqualifiedChangedMemberName,
        object? oldValue, bool isFullCommit = true)
    {
        CallMethodOnPlugin(plugin => plugin.CallVariableSetThroughReference(parentElement, instance, unqualifiedChangedMemberName, oldValue, isFullCommit));
        CallMethodOnPlugin(plugin => plugin.CallVariableSetLate(parentElement, instance, unqualifiedChangedMemberName, oldValue, isFullCommit), "VariableSet (Late)");
    }

    public virtual void VariableSelected(IStateContainer? container, VariableSave? variable) =>
        CallMethodOnPlugin(plugin => plugin.CallVariableSelected(container, variable));

    public void VariableRemovedFromCategory(string variableName, StateSaveCategory category) =>
        CallMethodOnPlugin(plugin => plugin.CallVariableRemovedFromCategory(variableName, category));

    public void InstanceRename(ElementSave? element, InstanceSave instanceSave, string oldName) =>
        CallMethodOnPlugin(plugin => plugin.CallInstanceRename(element, instanceSave, oldName));
            
    public void AfterUndo() =>
        CallMethodOnPlugin(plugin => plugin.CallAfterUndo());

    public List<Attribute> GetAttributesFor(VariableSave variableSave)
    {
        var listToFill = new List<Attribute>();
        CallMethodOnPlugin(plugin => plugin.CallFillVariableAttributes(variableSave, listToFill));
        return listToFill;
    }


    public virtual void ElementSelected(ElementSave? elementSave) =>
        CallMethodOnPlugin(plugin => plugin.CallElementSelected(elementSave));

    public void TreeNodeSelected(object? treeNode) =>
        CallMethodOnPlugin(plugin => plugin.CallTreeNodeSelected(treeNode as ITreeNode));

    public ITreeNode? GetTreeNodeOver()
    {
        ITreeNode? treeNodeOver = null;

        CallMethodOnPlugin(plugin =>
        {
            var internalTreeNode = plugin.CallGetTreeNodeOver();

            if (internalTreeNode != null)
            {
                treeNodeOver = internalTreeNode;
            }
        });

        return treeNodeOver;
    }

    public IEnumerable<ITreeNode> GetSelectedNodes()
    {
        IEnumerable<ITreeNode>? toReturn = null;
        CallMethodOnPlugin(plugin =>
        {
            var internalResult = plugin.CallGetSelectedNodes();
            if (internalResult != null)
            {
                toReturn = internalResult;
            }
        });
        return toReturn ?? Enumerable.Empty<ITreeNode>();
    }

    public virtual void BehaviorSelected(BehaviorSave? behaviorSave) =>
        CallMethodOnPlugin(plugin => plugin.CallBehaviorSelected(behaviorSave));

    public virtual void BehaviorReferenceSelected(ElementBehaviorReference? behaviorReference, ElementSave? elementSave) =>
        CallMethodOnPlugin(plugin => plugin.CallBehaviorReferenceSelected(behaviorReference, elementSave));

    public virtual void BehaviorVariableSelected(VariableSave? variable) =>
        CallMethodOnPlugin(plugin => plugin.CallBehaviorVariableSelected(variable));
    public void BehaviorCreated(BehaviorSave behavior) =>
        CallMethodOnPlugin(plugin => plugin.CallBehaviorCreated(behavior));

    public void BehaviorDeleted(BehaviorSave behavior) =>
        CallMethodOnPlugin(plugin => plugin.CallBehaviorDeleted(behavior));

    public virtual void InstanceSelected(ElementSave? elementSave, InstanceSave? instance) =>
        CallMethodOnPlugin(plugin => plugin.CallInstanceSelected(elementSave, instance));

    public virtual void InstanceAdd(ElementSave elementSave, InstanceSave instance) =>
        CallMethodOnPlugin(plugin => plugin.CallInstanceAdd(elementSave, instance));


    public virtual void InstanceDelete(ElementSave? elementSave, InstanceSave instance) =>
        CallMethodOnPlugin(plugin => plugin.CallInstanceDelete(elementSave, instance));

    public virtual void InstancesDelete(ElementSave elementSave, InstanceSave[] instances) =>
        CallMethodOnPlugin(plugin => plugin.CallInstancesDelete(elementSave, instances));

    public void BehaviorInstanceAdd(BehaviorSave behavior, BehaviorInstanceSave instance) =>
        CallMethodOnPlugin(plugin => plugin.CallBehaviorInstanceAdd(behavior, instance));

    public void BehaviorInstanceDelete(BehaviorSave behavior, BehaviorInstanceSave instance) =>
        CallMethodOnPlugin(plugin => plugin.CallBehaviorInstanceDelete(behavior, instance));

    public void BehaviorInstanceRename(BehaviorSave behavior, BehaviorInstanceSave instance) =>
        CallMethodOnPlugin(plugin => plugin.CallBehaviorInstanceRename(behavior, instance));

    public StateSave? GetDefaultStateFor(string type)
    {
        StateSave? toReturn = null;
        CallMethodOnPlugin(plugin => toReturn = plugin.CallGetDefaultStateFor(type) ?? toReturn);
        return toReturn;
    }

    public void InstanceReordered(InstanceSave instance) =>
        CallMethodOnPlugin(plugin => plugin.CallInstanceReordered(instance));
    

    public bool GetIfExtensionIsValid(string extension, ElementSave parentElement, InstanceSave? instance, string changedMember)
    {
        bool toReturn = false;
        CallMethodOnPlugin(plugin =>
        {
            var result = plugin.CallIsExtensionValid(extension, parentElement, instance, changedMember);
            if(result)
            {
                toReturn = true;
            }
        });

        return toReturn;
    }

    public void RefreshBehaviorView(ElementSave elementSave) =>
        CallMethodOnPlugin(plugin => plugin.CallRefreshBehaviorUi());

    public void RefreshVariableView(bool force) =>
        CallMethodOnPlugin(plugin => plugin.CallRefreshVariableView(force));

    public void BehaviorReferencesChanged(ElementSave elementSave) =>
        CallMethodOnPlugin(plugin => plugin.CallBehaviorReferencesChanged(elementSave));

    /// <inheritdoc/>
    public void VariablesHiddenFromInstancesChanged(ElementSave elementSave) =>
        CallMethodOnPlugin(plugin => plugin.CallVariablesHiddenFromInstancesChanged(elementSave));

    public void WireframeRefreshed() =>
        CallMethodOnPlugin(
            plugin => plugin.CallWireframeRefreshed());

    public void WireframePropertyChanged(string propertyName) =>
        CallMethodOnPlugin(plugin => plugin.CallWireframePropertyChanged(propertyName));

    public IRenderableIpso? CreateRenderableForType(string type)
    {
        IRenderableIpso? toReturn = null;


        CallMethodOnPlugin(
            plugin =>
            {
                var innerToReturn = plugin.CallCreateRenderableForType(type);

                if (innerToReturn != null)
                {
                    toReturn = innerToReturn;
                }

            },
            nameof(CreateRenderableForType));

        return toReturn;
    }

    public IReadOnlyList<TextureRegion> GetTextureRegions(FilePath file)
    {
        List<TextureRegion> regions = new List<TextureRegion>();

        // A plugin that throws is reported and disabled by CallMethodOnPlugin; the others still answer.
        CallMethodOnPlugin(
            plugin =>
            {
                IReadOnlyList<TextureRegion>? pluginRegions = plugin.CallGetTextureRegionsForFile(file);
                if (pluginRegions != null)
                {
                    regions.AddRange(pluginRegions);
                }
            },
            nameof(GetTextureRegions));

        return regions;
    }

    public void TextureRegionChosen(FilePath file, TextureRegion region) =>
        CallMethodOnPlugin(plugin => plugin.CallTextureRegionChosen(file, region), nameof(TextureRegionChosen));

    public DeleteResponse GetDeleteStateResponse(StateSave stateSave, IStateContainer element)
    {
        DeleteResponse response = new DeleteResponse();
        response.ShouldDelete = true;
        response.ShouldShowMessage = false;

#if !TEST
        // let internal plugins handle changes first before external plugins.
        var sortedPlugins = InitializedPlugins.OrderBy(item => !(item is IPriorityPlugin)).ToArray();
        foreach (var plugin in sortedPlugins)
        {
            // Not started yet; see CallMethodOnPlugin.
            if (!this.PluginContainers.TryGetValue(plugin, out PluginContainer? container))
            {
                continue;
            }

            if (container.IsEnabled && plugin.GetDeleteStateResponse != null)
            {
                try
                {
                    var responseInternal = plugin.GetDeleteStateResponse(stateSave, element);

                    if(responseInternal.ShouldDelete == false)
                    {
                        response = responseInternal;
                        break;
                    }
                }
                catch (Exception e)
                {
                    ReportPluginFailure(container, e, $"Failed in {nameof(GetDeleteStateResponse)}");
                }
            }
        }

#endif
        return response;
    }

    public DeleteResponse GetDeleteStateCategoryResponse(StateSaveCategory stateSaveCategory, IStateContainer element)
    {
        DeleteResponse response = new DeleteResponse();
        response.ShouldDelete = true;
        response.ShouldShowMessage = false;

#if !TEST
        // let internal plugins handle changes first before external plugins.
        var sortedPlugins = InitializedPlugins.OrderBy(item => !(item is IPriorityPlugin)).ToArray();
        foreach (var plugin in sortedPlugins)
        {
            // Not started yet; see CallMethodOnPlugin.
            if (!this.PluginContainers.TryGetValue(plugin, out PluginContainer? container))
            {
                continue;
            }

            if (container.IsEnabled && plugin.GetDeleteStateCategoryResponse != null)
            {
                try
                {
                    var responseInternal = plugin.GetDeleteStateCategoryResponse(stateSaveCategory, element);

                    if (responseInternal.ShouldDelete == false)
                    {
                        response = responseInternal;
                        break;
                    }
                }
                catch (Exception e)
                {
                    ReportPluginFailure(container, e, $"Failed in {nameof(GetDeleteStateCategoryResponse)}");
                }
            }
        }

#endif
        return response;
    }

    public void XnaInitialized() =>
        CallMethodOnPlugin(plugin => plugin.CallXnaInitialized());

    public void HandleWireframeResized() =>
        CallMethodOnPlugin(plugin => plugin.CallWireframeResized());

    public void CameraChanged() =>
        CallMethodOnPlugin(plugin => plugin.CallCameraChanged());

    public void BeforeRender() =>
        CallMethodOnPlugin(plugin => plugin.CallBeforeRender());

    public void AfterRender() =>
        CallMethodOnPlugin(plugin => plugin.CallAfterRender());

    public void ReactToFileChanged(FilePath filePath) =>
        CallMethodOnPlugin(plugin => plugin.CallReactToFileChanged(filePath));
    

    public void SetHighlightedIpso(GraphicalUiElement? positionedSizedObject) =>
        CallMethodOnPlugin(plugin => plugin.CallSetHighlightedIpso(positionedSizedObject));

    public void HighlightTreeNode(IPositionedSizedObject? positionedSizedObject) =>
        CallMethodOnPlugin(plugin => plugin.CallHighlightTreeNode(positionedSizedObject));

    public void IpsoSelected(IPositionedSizedObject? positionedSizedObject) =>
        CallMethodOnPlugin(plugin => plugin.CallIpsoSelected(positionedSizedObject));

    public IEnumerable<IPositionedSizedObject>? GetSelectedIpsos()
    {
        IEnumerable<IPositionedSizedObject>? toReturn = null;
        CallMethodOnPlugin(plugin =>
        {
            var innerResult = plugin.CallGetSelectedIpsos();
            if (innerResult != null)
            {
                toReturn = innerResult;
            }
        });
        return toReturn;
    }

    // IPluginManager.GetWorldCursorPosition is parameterless rather than taking InputLibrary.Cursor
    // so the interface can live in the headless Gum.Presentation assembly (InputLibrary is
    // WinForms/KNI-coupled). PluginManager itself stays in the Gum tool project, so it's fine to
    // resolve the singleton here.
    public System.Numerics.Vector2? GetWorldCursorPosition()
    {
        IGumCursorState? cursor = _hostConfiguration.CursorState;
        Vector2? toReturn = null;
        if (cursor == null)
        {
            return null;
        }
        CallMethodOnPlugin(plugin =>
        {
            var innerResult = plugin.CallGetWorldCursorPosition(cursor);

            if(innerResult != null)
            {
                toReturn = innerResult;
            }
        });

        return toReturn;
    }

    // IPluginManager.FillWithErrors takes object rather than PluginBase so the interface can live
    // in the headless Gum.Presentation assembly (PluginBase is tool-only). PluginManager itself
    // stays in the Gum tool project, so it's fine to pattern-match back here.
    public void FillWithErrors(List<ErrorViewModel> errors, object? plugin = null)
    {
        if(plugin is PluginBase pluginBase)
        {
            var internalErrors = pluginBase.CallGetAllErrors();
            if(internalErrors != null)
            {
                errors.AddRange(internalErrors);
            }
        }
        else
        {
            CallMethodOnPlugin(plugin =>
            {
                var internalErrors = plugin.CallGetAllErrors();
                if (internalErrors != null)
                {
                    errors.AddRange(internalErrors);
                }
            });
        }

    }

    public void FillTopLevelNames(ElementSave element, List<TopLevelName> names) =>
        CallMethodOnPlugin(plugin => plugin.FillTopLevelNames(element, names));

    /// <summary>
    /// Returns whether any plugins are asking un-highlighting to be suppressed when moving over the editor.
    /// If true, then the editor will not un-highlight the currently-highlighted object. This allows other plugins
    /// to force a highlight such as the tree view on hover.
    /// </summary>
    /// <returns>Whether to suppress the unhighlighting.</returns>
    public bool GetIfShouldSuppressRemoveEditorHighlight()
    {
        bool toReturn = false;
        CallMethodOnPlugin(plugin =>
        {
            if (plugin.CallGetIfShouldSuppressRemoveEditorHighlight() == true)
            {
                toReturn = true;
            }
        });
        return toReturn;
    }

    public void FocusSearch() =>
        CallMethodOnPlugin(plugin => plugin.CallFocusSearch());

    public void FocusVariableFilter() =>
        CallMethodOnPlugin(plugin => plugin.CallFocusVariableFilter());

    public void ShowHotkeys() =>
        CallMethodOnPlugin(plugin => plugin.CallShowHotkeys());

    public bool ShouldExclude(VariableSave defaultVariable, RecursiveVariableFinder rvf)
    {
        bool shouldExclude = false;
        foreach (var plugin in InitializedPlugins.Where(item => this.PluginContainers.TryGetValue(item, out PluginContainer? c) && c.IsEnabled))
        {
            PluginContainer container = this.PluginContainers[plugin];

            if (container.Plugin is PluginBase pluginBase)
            {

                try
                {
                    shouldExclude |= pluginBase.GetIfVariableIsExcluded(defaultVariable, rvf);
                }
                catch (Exception e)
                {
                    container.Fail(e, "Failed in GetIfVariableIsExcluded");
                }
            }
        }
        return shouldExclude;
    }
    #endregion


    #region Additional Methods

    // Plain DI constructor - PluginManager's own assembly is added to LoadPlugins' AggregateCatalog
    // (see CreateCatalog), so historically an [Export] member on this class (a
    // [Export("LocalizationService")] property, since replaced by a constructor-injected
    // LocalizationService on the one plugin that used it) made MEF treat PluginManager itself as an
    // implicit, separately-activated part - a *second*, throwaway instance distinct from the
    // DI-built singleton bridged as IPluginManager below (#3880). PluginManager now has no [Export]
    // members of its own, so it's no longer catalog-discoverable and MEF never touches this ctor;
    // don't add an [Export] here (or reintroduce one on this class) without re-checking that.
    public PluginManager(IPluginEnablementStore pluginEnablementStore, IPluginHostConfiguration hostConfiguration)
        : this(pluginEnablementStore, hostConfiguration, new ProjectChangeVersion())
    {
    }

    public PluginManager(IPluginEnablementStore pluginEnablementStore, IPluginHostConfiguration hostConfiguration,
        IProjectChangeVersion projectChangeVersion)
    {
        _pluginEnablementStore = pluginEnablementStore;
        _hostConfiguration = hostConfiguration;
        _projectChangeVersion = projectChangeVersion;
    }

    /// <summary>
    /// What the startup scan of <see cref="PluginFolder"/> found, plus the plugins that then could
    /// not be created; null until plugins load. Settable so a test can show a scan of its own.
    /// </summary>
    internal PluginScanReport? PluginScanReport { get; set; }


    public void Initialize()
    {
        _guiCommands = Locator.GetRequiredService<IGuiCommands>();
        _messenger = Locator.GetRequiredService<IMessenger>();
        _dialogService = Locator.GetRequiredService<IDialogService>();
        _outputManager = Locator.GetRequiredService<IOutputManager>();

        _messenger.Register<AfterUndoMessage>(this, (_, _) => AfterUndo());
        using (StartupTiming.Time("  PluginEnablementStore.Load"))
        {
            _pluginEnablementStore.Load();
        }
        using (StartupTiming.Time("  LoadPlugins (MEF composition)"))
        {
            LoadPlugins(this);
        }
        mInstances.Add(this);
        mGlobalInstance = this;
    }

    public void SavePluginSettings()
    {
        _pluginEnablementStore.Save();
    }

    /// <summary>
    /// Bridges the core services plugins import (property imports on <see cref="PluginBase"/> and
    /// per-plugin <c>[ImportingConstructor]</c> parameters) into <paramref name="batch"/>. The
    /// head adds its own exports after this through <see cref="IPluginHostConfiguration.AddHeadExports"/>.
    /// </summary>
    public void AddCoreExports(CompositionBatch batch)
    {
        // PluginManager's own [ImportingConstructor] dep (#3880): MEF activates PluginManager itself
        // as an implicit part (see the ctor's comment), so its ctor param must be bridged like any
        // plugin dependency even though PluginManager is not a PluginBase.
        batch.AddExportedValue<IPluginEnablementStore>(Locator.GetRequiredService<IPluginEnablementStore>());
        batch.AddExportedValue<ISelectedState>(Locator.GetRequiredService<ISelectedState>());
        batch.AddExportedValue<IProjectRestrictions>(Locator.GetRequiredService<IProjectRestrictions>());
        batch.AddExportedValue<IElementCommands>(Locator.GetRequiredService<IElementCommands>());
        batch.AddExportedValue<IUndoManager>(Locator.GetRequiredService<IUndoManager>());
        batch.AddExportedValue<IUndoContext>(Locator.GetRequiredService<IUndoContext>());
        batch.AddExportedValue<ISelectionHistory>(Locator.GetRequiredService<ISelectionHistory>());
        batch.AddExportedValue<IProjectManager>(Locator.GetRequiredService<IProjectManager>());

        // Shared services consumed by PluginBase (via property imports) and by individual
        // plugins that need them at construction time (via [ImportingConstructor]).
        batch.AddExportedValue<IGuiCommands>(Locator.GetRequiredService<IGuiCommands>());
        batch.AddExportedValue<IFileCommands>(Locator.GetRequiredService<IFileCommands>());
        batch.AddExportedValue<ITabManager>(Locator.GetRequiredService<ITabManager>());
        batch.AddExportedValue<IDialogService>(Locator.GetRequiredService<IDialogService>());

        // Per-plugin services needed at construction time (via [ImportingConstructor]):
        // MainSkiaPlugin (IWireframeCommands), MainFontPlugin (IFontManager, IProjectState),
        // MainGumFormsPlugin (IImportLogic, IFileWatchManager, IProjectState). IProjectState and
        // IFileWatchManager are also stepping stones for later, heavier plugin drains.
        batch.AddExportedValue<IWireframeCommands>(Locator.GetRequiredService<IWireframeCommands>());
        batch.AddExportedValue<IFontManager>(Locator.GetRequiredService<IFontManager>());
        batch.AddExportedValue<IProjectState>(Locator.GetRequiredService<IProjectState>());
        // The editor tab's canvas visuals read the Variables tab's hovered and focused rows (#9050).
        batch.AddExportedValue<IVariableHighlightState>(Locator.GetRequiredService<IVariableHighlightState>());
        batch.AddExportedValue<IImportLogic>(Locator.GetRequiredService<IImportLogic>());
        batch.AddExportedValue<IFileWatchManager>(Locator.GetRequiredService<IFileWatchManager>());
        // MainConvertToJsonPlugin (#4219): mutes the file watcher for each JSON file it writes
        // during "Convert to JSON", the same way FileCommands/ProjectManager do for their saves.
        batch.AddExportedValue<IFileWatchIgnoreList>(Locator.GetRequiredService<IFileWatchIgnoreList>());

        // MainInheritancePlugin (InheritanceLogic) and MainFavoriteComponentPlugin
        // (IFavoriteComponentManager) construction-time deps:
        batch.AddExportedValue<InheritanceLogic>(Locator.GetRequiredService<InheritanceLogic>());
        batch.AddExportedValue<IFavoriteComponentManager>(Locator.GetRequiredService<IFavoriteComponentManager>());

        // Medium-tier plugin ctor drains (cheapest-first batch): MainHideShowToolsPlugin
        // (MainPanelViewModel), MainVariableGridPlugin (PropertyGridManager,
        // IVariableReferenceLogic), MainErrorsPlugin (IErrorChecker, IMessenger, IClipboardService),
        // MainFileWatchPlugin (FileWatchLogic, PeriodicUiTimer). PeriodicUiTimer is
        // transient; this bridges the single instance MainFileWatchPlugin consumes.
        batch.AddExportedValue<PropertyGridManager>(Locator.GetRequiredService<PropertyGridManager>());
        batch.AddExportedValue<IVariableReferenceLogic>(Locator.GetRequiredService<IVariableReferenceLogic>());
        batch.AddExportedValue<IErrorChecker>(Locator.GetRequiredService<IErrorChecker>());
        batch.AddExportedValue<IClipboardService>(Locator.GetRequiredService<IClipboardService>());
        batch.AddExportedValue<IFileSystemRevealService>(Locator.GetRequiredService<IFileSystemRevealService>());
        batch.AddExportedValue<IMessenger>(Locator.GetRequiredService<IMessenger>());
        batch.AddExportedValue<FileWatchLogic>(Locator.GetRequiredService<FileWatchLogic>());
        batch.AddExportedValue<PeriodicUiTimer>(Locator.GetRequiredService<PeriodicUiTimer>());

        // Cheap/medium-tier ctor drains: DeleteObjectPlugin (IDeleteLogic; its IWireframeCommands
        // dep is already bridged above), MainHotkeyPlugin (HotkeyViewModel),
        // MainOutputPlugin (MainOutputViewModel). HotkeyViewModel is a transient ViewModel
        // (auto-registered via the ViewModel scan in Builder.cs); this bridges the single instance the
        // plugin's tab consumes. MainOutputViewModel is the IOutputManager singleton.
        batch.AddExportedValue<IDeleteLogic>(Locator.GetRequiredService<IDeleteLogic>());
        batch.AddExportedValue<HotkeyViewModel>(Locator.GetRequiredService<HotkeyViewModel>());
        batch.AddExportedValue<AlignmentViewModel>(Locator.GetRequiredService<AlignmentViewModel>());
        batch.AddExportedValue<MainOutputViewModel>(Locator.GetRequiredService<MainOutputViewModel>());

        // Heavy-tier ctor drain: MainPropertiesWindowPlugin (IDispatcher, IWireframeObjectManager;
        // its IFontManager / IWireframeCommands / IDialogService / FileWatchLogic / IProjectState
        // deps are already bridged above).
        batch.AddExportedValue<IDispatcher>(Locator.GetRequiredService<IDispatcher>());
        // MainErrorsPlugin and MainFontPlugin queue their load-time passes behind the font collection.
        batch.AddExportedValue<IProjectFontWarmUp>(Locator.GetRequiredService<IProjectFontWarmUp>());
        // MainErrorsPlugin applies its off-thread project check only while the project is unchanged.
        batch.AddExportedValue<IProjectChangeVersion>(Locator.GetRequiredService<IProjectChangeVersion>());
        batch.AddExportedValue<IWireframeObjectManager>(Locator.GetRequiredService<IWireframeObjectManager>());

        // Heavy-tier ctor drains (combined PR): MainTextureCoordinatePlugin and MainStatePlugin,
        // which share IHotkeyManager. MainTextureCoordinatePlugin adds ISetVariableLogic;
        // MainStatePlugin adds IEditCommands, ICopyPasteLogic, IVariableInCategoryPropagationLogic.
        // Their remaining ctor-time deps (ISelectedState, IGuiCommands, IFileCommands, IElementCommands,
        // IDialogService, IWireframeCommands, IUndoManager, ITabManager, IProjectManager,
        // IFileWatchManager, IMessenger) are already bridged above.
        batch.AddExportedValue<ISetVariableLogic>(Locator.GetRequiredService<ISetVariableLogic>());
        batch.AddExportedValue<IHotkeyManager>(Locator.GetRequiredService<IHotkeyManager>());
        // The Settings window: plugins add pages to its registry and open it (PluginBase imports both).
        batch.AddExportedValue<Gum.SettingsWindow.ISettingsPageRegistry>(Locator.GetRequiredService<Gum.SettingsWindow.ISettingsPageRegistry>());
        batch.AddExportedValue<Gum.SettingsWindow.ISettingsWindowService>(Locator.GetRequiredService<Gum.SettingsWindow.ISettingsWindowService>());
        batch.AddExportedValue<IEditCommands>(Locator.GetRequiredService<IEditCommands>());
        batch.AddExportedValue<ICopyPasteLogic>(Locator.GetRequiredService<ICopyPasteLogic>());
        batch.AddExportedValue<IVariableInCategoryPropagationLogic>(Locator.GetRequiredService<IVariableInCategoryPropagationLogic>());

        // Heavy-tier ctor drain: MainTreeViewPlugin. ElementTreeViewManager is the ~3k-line WinForms
        // tree manager (host singleton, registered concrete — no interface, see Builder.cs). It takes
        // PluginManager in its own ctor, but that's not a construction cycle here: it's resolved from the
        // host container (already built before LoadPlugins) and the plugin is only a consumer of it, never
        // a dependency. IUserProjectSettingsManager and IOutputManager feed its TreeViewStateService.
        // Its other ctor-time deps (ISelectedState, IMessenger, IErrorChecker, IProjectState) are bridged above.
        batch.AddExportedValue<IUserProjectSettingsManager>(Locator.GetRequiredService<IUserProjectSettingsManager>());
        batch.AddExportedValue<IOutputManager>(Locator.GetRequiredService<IOutputManager>());

        // Heavy-tier ctor drain: MainCodeOutputPlugin. These feed the code-generation services it
        // builds in its ctor (CodeGenerator/CodeGenerationService/etc.): INameVerifier and ITypeManager
        // for name/type resolution, LocalizationService for generated-text handling, IRetryService for
        // the file-write retry path. Its other ctor-time deps (IGuiCommands, IDialogService, IProjectState,
        // IOutputManager, ISelectedState, IMessenger, IFileCommands) are bridged above.
        batch.AddExportedValue<INameVerifier>(Locator.GetRequiredService<INameVerifier>());
        batch.AddExportedValue<ITypeManager>(Locator.GetRequiredService<ITypeManager>());
        batch.AddExportedValue<LocalizationService>(Locator.GetRequiredService<LocalizationService>());
        batch.AddExportedValue<IRetryService>(Locator.GetRequiredService<IRetryService>());

        // Heavy-tier ctor drain: MainEditorTabPlugin (external Tool/EditorTabPlugin_XNA — the central
        // editor/wireframe plugin). IReorderLogic and INameVerifier feed the EditingManager it builds;
        // FileLocations is used for drag-drop file paths; IUiSettingsService feeds the SelectionManager;
        // IThemingService feeds the BackgroundManager and the theme apply; IDragDropManager handles wireframe
        // drops; WireframeCommands (concrete — passed to BackgroundManager, whose ctor takes the concrete) is
        // distinct from the already-bridged IWireframeCommands interface but resolves to the same singleton.
        // Its remaining ctor-time deps (ISelectedState, IProjectManager, IGuiCommands, IOutputManager,
        // LocalizationService, IVariableInCategoryPropagationLogic, IWireframeObjectManager, IUndoManager,
        // IDialogService, IHotkeyManager, IElementCommands, IFileCommands, ISetVariableLogic, IMessenger) are
        // bridged above. PluginManager stays a body Locator call (host-into-its-own-plugin cycle smell).
        batch.AddExportedValue<IReorderLogic>(Locator.GetRequiredService<IReorderLogic>());
        batch.AddExportedValue<IAddInstanceLogic>(Locator.GetRequiredService<IAddInstanceLogic>());
        batch.AddExportedValue<FileLocations>(Locator.GetRequiredService<FileLocations>());
        batch.AddExportedValue<IUiSettingsService>(Locator.GetRequiredService<IUiSettingsService>());
        batch.AddExportedValue<IThemingService>(Locator.GetRequiredService<IThemingService>());
        batch.AddExportedValue<IDragDropManager>(Locator.GetRequiredService<IDragDropManager>());
        batch.AddExportedValue<WireframeCommands>(Locator.GetRequiredService<WireframeCommands>());

        // EditingManager drain (#3338): MainEditorTabPlugin builds EditingManager, which now injects
        // ICircularReferenceManager (drained from a ctor-body Locator call). Its other drained dep,
        // IFavoriteComponentManager, is already bridged above.
        batch.AddExportedValue<ICircularReferenceManager>(Locator.GetRequiredService<ICircularReferenceManager>());

        // Animation undo (#3406): MainStateAnimationPlugin injects this to register itself as the
        // live IAnimationUndoProvider with the already-constructed UndoManager/ElementUndoStrategy.
        batch.AddExportedValue<IAnimationUndoProviderRegistrar>(Locator.GetRequiredService<IAnimationUndoProviderRegistrar>());

        // MainWindowPlugin ctor drain (#3753): updates the main window title on project load/save.

        // MainGumFormsPlugin ctor drain (#4404): the plugin used to assemble GumFormsLogic itself from
        // five bridged services plus a Locator call. The logic is DI-built now because new-project
        // creation imports the default theme through the same services, outside the plugin.
        batch.AddExportedValue<GumFormsLogic>(Locator.GetRequiredService<GumFormsLogic>());

        // PluginManager self-injection (#3753): re-investigated the long-standing "host-into-its-own-
        // plugin cycle smell" assumption and found no real construction cycle. PluginManager is
        // DI-constructed with an empty ctor (see Builder.cs) and is fully built *before* LoadPlugins
        // ever runs — `instance` here already IS that singleton, so bridging it is identical in effect
        // to a plugin fetching it via Locator, just relocated to the composition root like every other
        // bridge. The consuming ctors (MainEditorTabPlugin, MainBehaviorsPlugin, MainPropertiesWindowPlugin)
        // only store the reference and call methods on it later (StartUp/event handlers), long after this
        // composition finishes, so there is nothing time-sensitive about when the reference becomes
        // available. All three now take IPluginManager — the six methods that were concrete-only
        // (HighlightTreeNode, HandleWireframeResized, CameraChanged, BeforeRender, AfterRender,
        // BehaviorReferencesChanged) were widened onto the interface, so the concrete PluginManager bridge
        // is no longer needed here.
        batch.AddExportedValue<IPluginManager>(this);
        // The shared menu-refresh plugin syncs the standard menus' selection-dependent state.
        batch.AddExportedValue<StandardMenuModelBuilder>(Locator.GetRequiredService<StandardMenuModelBuilder>());
    }

    private void LoadPlugins(PluginManager instance)
    {
        #region Get the Catalog


        PluginAssemblyResolver.Install(message => instance._guiCommands.PrintOutput(message));

        try
        {
            AggregateCatalog catalog;
            using (StartupTiming.Time("    CreateCatalog (assembly scan)"))
            {
                catalog = instance.CreateCatalog();
            }

            var batch = new CompositionBatch();
            instance.AddCoreExports(batch);
            // The head's own exports: its shell view models, menu model, and whatever else its plugins take.
            instance._hostConfiguration.AddHeadExports(batch);

            var container = new CompositionContainer(catalog);

            using (StartupTiming.Time("    container.Compose(batch)"))
            {
                container.Compose(batch);
            }

            using (StartupTiming.Time("    create plugins (plugin ctors)"))
            {
                PluginInstantiator instantiator = new PluginInstantiator(instance._outputManager);
                instance.Plugins = instantiator.CreatePlugins(container, catalog);
                if (instance.PluginScanReport != null)
                {
                    instance.PluginScanReport = instance.PluginScanReport with { PluginsNotCreated = instantiator.NotCreated };
                }
            }
        }
        catch (Exception e)
        {
            string error = PluginLoadErrorMessage.Build(
                e,
                Environment.ProcessPath ?? "(unknown)",
                PluginFolder,
                typeof(PluginManager).Assembly.Location);
            _dialogService.ShowMessage(error);

            instance.Plugins = new List<PluginBase>();

            return;
        }

        #endregion

        #region Start all plugins

        // The same plugin type can reach the catalog twice (the same class compiled into two
        // assemblies). Starting it twice would double every side effect of its StartUp()
        // and can crash outright (a duplicate menu item under the same parent), so the second is
        // reported and skipped.
        var startedPluginTypes = new Dictionary<Type, PluginBase>();
        using (StartupTiming.Time("    StartupPlugin on all plugins (total)"))
        {
            foreach (PluginBase plugin in instance.InitializedPlugins)
            {
                Type pluginType = plugin.GetType();
                if (startedPluginTypes.ContainsKey(pluginType))
                {
                    instance._guiCommands.PrintOutput(
                        $"Warning: MEF composed {pluginType.FullName} more than once; only the first instance was started up.");
                    continue;
                }

                startedPluginTypes[pluginType] = plugin;
                var startupStopwatch = System.Diagnostics.Stopwatch.StartNew();
                StartupPlugin(plugin, instance);
                startupStopwatch.Stop();
                if (startupStopwatch.ElapsedMilliseconds > 50)
                {
                    StartupTiming.Log($"      [plugin] StartUp on {pluginType.Name} took {startupStopwatch.ElapsedMilliseconds} ms");
                }
            }
        }

        #endregion
    }



    //internal static void Initialize()
    //{
    //    if (mGlobalInstance == null)
    //    {
    //        mGlobalInstance = new PluginManager(true);
    //        LoadPlugins(mGlobalInstance);
    //    }

    //    if (mProjectInstance != null)
    //    {
    //        foreach (IPlugin plugin in mProjectInstance.mPluginContainers.Keys)
    //        {
    //            ShutDownPlugin(plugin, PluginShutDownReason.GlueShutDown);
    //        }
    //    }

    //    mProjectInstance = new PluginManager(false);

    //    mInstances.Clear();
    //    mInstances.Add(mGlobalInstance);
    //    mInstances.Add(mProjectInstance);


    //    LoadPlugins(mProjectInstance);
    //}

    internal static void StartupPlugin(IPlugin plugin, PluginManager instance)
    {

        // See if the plugin already exists - it may implement multiple interfaces
        if (!instance.mPluginContainers.ContainsKey(plugin))
        {
            PluginContainer pluginContainer = new PluginContainer(plugin);
            instance.mPluginContainers.Add(plugin, pluginContainer);

            try
            {
                plugin.UniqueId = plugin.GetType().FullName ?? plugin.GetType().Name;


                bool isDisabledInStore = instance._pluginEnablementStore.IsDisabled(plugin.UniqueId);
                if (isDisabledInStore && !CanUserDisable(plugin))
                {
                    // An entry the user could not have made through Manage Plugins; drop it rather
                    // than leave a plugin the tool needs switched off.
                    instance._pluginEnablementStore.Enable(plugin.UniqueId);
                    isDisabledInStore = false;
                }

                if (!isDisabledInStore)
                {
                    pluginContainer.StartUpIfNeeded();
                }
                else
                {
                    pluginContainer.IsEnabled = false;
                }
            }
            catch (Exception e)
            {
#if DEBUG
                Locator.GetRequiredService<IDialogService>().ShowMessage("Plugin failed to start up:\n\n" + e.ToString());
#endif
                pluginContainer.Fail(e, "Plugin failed in StartUp");
            }
        }
    }

    private AggregateCatalog CreateCatalog()
    {
        var returnValue = new AggregateCatalog();

        IOutputManager outputManager = Locator.GetRequiredService<IOutputManager>();
        PluginScanReport = ScanPluginFolder(PluginFolder, returnValue.Catalogs);

        // Every plugin shipping as its own DLL is missing when this happens, and nothing else says
        // so - Gum otherwise starts looking healthy. The dialog carries the same text.
        if (!PluginScanReport.PluginAssemblies.Any())
        {
            outputManager.AddError(PluginScanReport.Describe());
        }

        foreach (Assembly internalAssembly in _hostConfiguration.InternalPluginAssemblies)
        {
            returnValue.Catalogs.Add(new AssemblyCatalog(internalAssembly));
        }

        return returnValue;
    }

    private static void ExportFile(ElementSave elementSave)
    {
        PluginManager pluginManager = mGlobalInstance;

        foreach (PluginBase plugin in pluginManager.InitializedPlugins)
        {
            PluginContainer container = pluginManager.mPluginContainers[plugin];

            if (container.IsEnabled)
            {
                try
                {
                    plugin.CallExport(elementSave);
                }
                catch (Exception e)
                {
                    container.Fail(e, "Failed in ReactToRightClick");
                }
            }
        }
    }

    public static bool ShutDownPlugin(IPlugin pluginToShutDown)
    {
        return mGlobalInstance.ShutDownPlugin(pluginToShutDown, PluginShutDownReason.PluginInitiated);
    }

    private bool ShutDownPlugin(IPlugin pluginToShutDown,
        PluginShutDownReason shutDownReason)
    {
        bool doesPluginWantToShutDown = true;
        mPluginContainers.TryGetValue(pluginToShutDown, out PluginContainer? container);

        try
        {
            doesPluginWantToShutDown =
                container?.Plugin.ShutDown(shutDownReason) ?? false;
        }
        catch (Exception)
        {
            doesPluginWantToShutDown = true;
        }


        if (doesPluginWantToShutDown)
        {
            container!.IsEnabled = false;

            // Recorded only once the plugin is actually off, so the next launch starts what the
            // user saw running.
            if (shutDownReason == PluginShutDownReason.UserDisabled)
            {
                _pluginEnablementStore.Disable(pluginToShutDown.UniqueId);
            }
        }

        return doesPluginWantToShutDown;
    }

    private static bool CanUserDisable(IPlugin plugin) => (plugin as PluginBase)?.CanUserDisable ?? true;

    /// <inheritdoc/>
    public IReadOnlyList<PluginSummary> GetAllPluginSummaries() =>
        AllPluginContainers.Select(ToPluginSummary).ToList();

    /// <inheritdoc/>
    public PluginScanReport? GetPluginScanReport() => PluginScanReport;

    /// <summary>
    /// Loads every .dll under <paramref name="folder"/>, adds a catalog to <paramref name="catalogs"/>
    /// for each one this head can run, and reports what happened to each file. Internal so a test
    /// can scan a folder of its own; the real one is scanned once, at startup.
    /// </summary>
    internal PluginScanReport ScanPluginFolder(string folder, ICollection<ComposablePartCatalog> catalogs)
    {
        IOutputManager outputManager = Locator.GetRequiredService<IOutputManager>();
        PluginCatalogFactory catalogFactory = new(outputManager);
        bool folderExists = System.IO.Directory.Exists(folder);

        if (folderExists)
        {
            List<string> dllFiles = FindDllFiles(folder, outputManager).ToList();
            // Before loading: a stale same-named copy fails later, several frames from its cause.
            catalogFactory.ReportMismatchedDuplicates(dllFiles);

            foreach (string dll in dllFiles)
            {
                ComposablePartCatalog? catalog = catalogFactory.CreateCatalogForFile(dll, _hostConfiguration);
                if (catalog != null)
                {
                    catalogs.Add(catalog);
                }
            }
        }

        bool foundAnyPluginAssembly = catalogFactory.Scans
            .Any(x => x.Outcome == PluginFileOutcome.Loaded && x.CouldContainPlugins);

        return new PluginScanReport(
            folder,
            folderExists,
            catalogFactory.Scans.ToList(),
            Environment.ProcessPath ?? AppContext.BaseDirectory,
            // Only when the scan came up empty: otherwise this is a few hundred lines nobody reads.
            foundAnyPluginAssembly ? null : ListFolderEntries(folder));
    }

    /// <summary>
    /// Every .dll under <paramref name="folder"/>, at any depth.
    /// </summary>
    /// <remarks>
    /// Uses the framework's own recursive enumeration rather than
    /// <c>FileManager.GetAllFilesInDirectory</c>. A plugin search that quietly returns nothing looks
    /// exactly like a correct answer — Gum starts, and every external plugin is simply absent — so
    /// this one place is worth keeping on the platform API rather than on Gum's own file walk.
    /// </remarks>
    private static IEnumerable<string> FindDllFiles(string folder, IOutputManager outputManager)
    {
        try
        {
            return System.IO.Directory
                .EnumerateFiles(folder, "*.dll", System.IO.SearchOption.AllDirectories)
                // EnumerateFiles' "*.dll" also matches longer extensions and 8.3 short names.
                .Where(x => x.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        catch (Exception exception)
        {
            outputManager.AddError($"Could not search \"{folder}\" for plugins:\n{exception}");
            return [];
        }
    }

    /// <summary>
    /// Everything under <paramref name="folder"/>, as paths relative to it, so a scan that found no
    /// plugin can say whether the folder was empty or held files it didn't match. Deliberately does
    /// not reuse the extension-filtered walk the scan itself uses — the point is to see past it.
    /// </summary>
    private static List<string> ListFolderEntries(string folder)
    {
        const int maxEntries = 100;
        List<string> entries = new();

        try
        {
            foreach (string path in System.IO.Directory.EnumerateFileSystemEntries(
                         folder, "*", System.IO.SearchOption.AllDirectories))
            {
                if (entries.Count == maxEntries)
                {
                    entries.Add("...more not listed.");
                    break;
                }

                entries.Add(path.Substring(folder.Length).TrimStart('\\', '/'));
            }
        }
        catch (Exception exception)
        {
            entries.Add($"(could not be listed: {exception.Message})");
        }

        return entries;
    }

    /// <inheritdoc/>
    public PluginSummary DisableUserPlugin(object pluginHandle)
    {
        PluginContainer container = (PluginContainer)pluginHandle;
        if (CanUserDisable(container.Plugin))
        {
            ShutDownPlugin(container.Plugin, PluginShutDownReason.UserDisabled);
        }
        return ToPluginSummary(container);
    }

    /// <inheritdoc/>
    public PluginSummary TryEnablePlugin(object pluginHandle)
    {
        PluginContainer container = (PluginContainer)pluginHandle;
        container.IsEnabled = true;
        try
        {
            // A plugin that already started keeps what its StartUp added while it was off, so
            // turning it back on only flips IsEnabled; one disabled since load starts up now.
            container.StartUpIfNeeded();
            _pluginEnablementStore.Enable(container.Plugin.UniqueId);
        }
        catch (Exception exception)
        {
            container.Fail(exception, "Failed in StartUp");
        }
        return ToPluginSummary(container);
    }

    private static PluginSummary ToPluginSummary(PluginContainer container)
    {
        // A plugin shipped as its own .dll sits in the Plugins folder; the rest are part of Gum.
        string location = container.Plugin.GetType().Assembly.Location;
        bool isInPluginsFolder = !string.IsNullOrEmpty(location) &&
            string.Equals(System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(location)), "Plugins", StringComparison.OrdinalIgnoreCase);
        return new(container.Name, container.ToString(), container.IsEnabled, !string.IsNullOrEmpty(container.FailureDetails), container,
            CanBeDisabled: CanUserDisable(container.Plugin),
            SourceFile: string.IsNullOrEmpty(location) ? null : System.IO.Path.GetFileName(location),
            IsBuiltIn: !isInPluginsFolder);
    }

    internal static void AddInternalPlugins()
    {
    }


    #endregion

}
