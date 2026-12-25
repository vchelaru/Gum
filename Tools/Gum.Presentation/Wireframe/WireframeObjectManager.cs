using Gum.Commands;
using Gum.ProjectServices.Editing;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.RenderingLibrary;
using Gum.Services.Dialogs;
using Gum.Services.Fonts;
using Gum.ToolStates;
using Gum.Diagnostics;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Wireframe;

public partial class WireframeObjectManager : IWireframeObjectManager
{
    private readonly ReDrivenReferenceRowTracker _reDrivenReferenceRowTracker;

    #region Properties

    public List<GraphicalUiElement> AllIpsos { get; private set; } = new List<GraphicalUiElement>();

    public ElementSave? ElementShowing
    {
        get;
        private set;
    }


    public GraphicalUiElement? RootGue
    {
        get;
        private set;
    }


    #endregion

    #region Constructor/Initialize


    private readonly IFontManager _fontManager;
    private readonly ISelectedState _selectedState;
    private readonly IDialogService _dialogService;
    private readonly IGuiCommands _guiCommands;
    GraphicalUiElementManager gueManager;
    private LocalizationService _localizationService;
    private readonly IPluginManager _pluginManager;
    private readonly IProjectState _projectState;
    private readonly IRestrictedVariableResetter? _restrictedVariableResetter;
    private FormsSetterStates _setterStates = new FormsSetterStates();

    public WireframeObjectManager(IFontManager fontManager,
        ISelectedState selectedState,
        IDialogService dialogService,
        IGuiCommands guiCommands,
        LocalizationService localizationService,
        IPluginManager pluginManager,
        IProjectState projectState,
        IRestrictedVariableResetter? restrictedVariableResetter = null)
    {
        _restrictedVariableResetter = restrictedVariableResetter;
        _fontManager = fontManager;
        _selectedState = selectedState;
        _dialogService = dialogService;
        _guiCommands = guiCommands;
        _localizationService = localizationService;
        _pluginManager = pluginManager;
        _projectState = projectState;

        gueManager = new GraphicalUiElementManager();
        _reDrivenReferenceRowTracker = new ReDrivenReferenceRowTracker(new SelectedStateReferenceMerger());
    }

    // This method will eventually move up to the constructor, but we can't do it yet until we get rid of all Self usages
    // Update - self usages are gone, but not sure if these can be moved up, need to run some tests
    public void Initialize()
    {

        GraphicalUiElement.AreUpdatesAppliedWhenInvisible= true;
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;

        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = HandleCreateGraphicalComponent;

    }

    private IRenderable? HandleCreateGraphicalComponent(string type, ISystemManagers systemManagers)
    {
        // Was previously guarded by "#if GUM" from when this class lived in Gum.csproj (which
        // always defines GUM), making the guard always-true and effectively dead. This class now
        // lives in Gum.Presentation (which does not define GUM), so the assignment is unconditional
        // to preserve the prior always-on behavior.
        // Null means no plugin makes this type; CreateGraphicalComponent then falls back to the base type.
        return _pluginManager.CreateRenderableForType(type);
    }

    #endregion

    #region Activity

    /// <inheritdoc/>
    public void ResetRestrictedVariables() => _restrictedVariableResetter?.Reset(RootGue);

    public void Activity()
    {
        gueManager.Activity();

    }

    #endregion


    private void ClearAll()
    {
        foreach (var element in AllIpsos)
        {
            gueManager.Remove(element);

            element.RemoveFromManagers();
        }

        AllIpsos.Clear();
    }

    private int _layoutWithoutSnappingDepth;

    /// <inheritdoc/>
    public IDisposable LayoutWithoutSnapping()
    {
        _layoutWithoutSnappingDepth++;
        SnappingRestorer restorer = new SnappingRestorer(this);
        try
        {
            ApplyWholePixelSnapping();
        }
        catch
        {
            // The caller gets nothing to dispose, so the canvas would stay unsnapped.
            restorer.Dispose();
            throw;
        }
        return restorer;
    }

    // Lays the canvas out again only when this changes whether it snaps.
    private void ApplyWholePixelSnapping()
    {
        if (RootGue != null)
        {
            RootGue.SnapLayoutToWholePixelsFromProject = _layoutWithoutSnappingDepth == 0 &&
                _projectState.GumProjectSave?.SnapLayoutToWholePixels == true;
        }
    }

    private sealed class SnappingRestorer : IDisposable
    {
        private WireframeObjectManager? _owner;

        public SnappingRestorer(WireframeObjectManager owner)
        {
            _owner = owner;
        }

        public void Dispose()
        {
            if (_owner is { } owner)
            {
                _owner = null;
                owner._layoutWithoutSnappingDepth--;
                owner.ApplyWholePixelSnapping();
            }
        }
    }

    public void RefreshAll(bool forceLayout, bool forceReloadTextures = false)
    {
        ElementSave? elementSave = null;

        // If mulitple elements are selected then we can't show them all, so act as if nothing is selected.
        if(_selectedState.SelectedElements.Count() == 1)
        {
            elementSave = _selectedState.SelectedElement;
        }


        RefreshAll(forceLayout, forceReloadTextures, elementSave);

        _pluginManager.WireframeRefreshed();
    }

    private void RefreshAll(bool forceLayout, bool forceReloadTextures, ElementSave? elementSave)
    {
        bool shouldRecreateIpso = forceLayout || elementSave != ElementShowing;

        if (elementSave != ElementShowing)
        {
            _reDrivenReferenceRowTracker.Clear();
        }

        if (elementSave == null || elementSave.IsSourceFileMissing)
        {
            ClearAll();
            RootGue = null;
            DisposeCachedContentIfReloading(forceReloadTextures);
        }
        else if(elementSave is ComponentSave && string.IsNullOrEmpty(elementSave.BaseType))
        {
            ClearAll();
            RootGue = null;
            DisposeCachedContentIfReloading(forceReloadTextures);
            _guiCommands.PrintOutput($"Error - cannot create representation for Component \"{elementSave.Name}\" because its BaseType is not set.");
        }
        else if (forceLayout || forceReloadTextures)
        {
            // A rebuild runs mid-scrub for variables that can't be pushed incrementally (e.g. FontScale),
            // while font regeneration is suppressed. The new Text objects must still resolve their fonts
            // or they render with the default font, so lift the suppression for the rebuild.
            bool wasFontRegenerationSuppressed = GraphicalUiElement.SuppressFontRegeneration;
            GraphicalUiElement.SuppressFontRegeneration = false;
            ObjectFinder.Self.EnableCache();
            try
            {
                ClearAll();

                if(forceReloadTextures)
                {
                    TextureDiagnostics.RecordDrop("RefreshAll rebuild");
                    LoaderManager.Self.DisposeAndClear();
                    LoaderManager.Self.CacheTextures = false;
                }

                LoaderManager.Self.CacheTextures = true;


                GraphicalUiElement.IsAllLayoutSuspended = true;
                try
                {
                    // The "Show Localization" project setting must gate translation everywhere it
                    // happens - not just this class's own ApplyLocalization sweep below, but every
                    // SetProperty("Text", ...) call made while building the tree (SetInitialState's
                    // ApplyState translates directly, with no knowledge of this tool-only setting).
                    GraphicalUiElement.SetLocalizationEnabled?.Invoke(_projectState.GumProjectSave?.ShowLocalizationInGum ?? true);

                    try
                    {
                        _setterStates = new FormsSetterStates();
                        _setterStates.Follow(() => RootGue = _pluginManager.CreateGraphicalUiElement(elementSave));
                        _setterStates.Remember(elementSave);

                        if(RootGue != null)
                        {
                            ApplyWholePixelSnapping();
                            ApplySelectedStateAfterCreation(RootGue, elementSave);
                            _restrictedVariableResetter?.Reset(RootGue);

                            AddAllIpsos(RootGue);
                        }

                    }
                    catch(Exception e)
                    {
                        RootGue = null;
                        ReportBuildError(elementSave, e);
                    }
                }
                finally
                {
                    GraphicalUiElement.IsAllLayoutSuspended = false;
                }

                if(RootGue != null)
                {
                    try
                    {
                        FinishBuild(RootGue, elementSave);
                        _lastReportedBuildError = null;
                    }
                    catch (Exception e)
                    {
                        // Layout rejects a value the build accepted (a Height of infinity, #9336).
                        ClearAll();
                        RootGue = null;
                        ReportBuildError(elementSave, e);
                    }
                }
            }
            finally
            {
                ObjectFinder.Self.DisableCache();
                GraphicalUiElement.SuppressFontRegeneration = wasFontRegenerationSuppressed;
            }
        }
        ElementShowing = elementSave;

    }

    // The last build error shown, so a rebuild that meets the same bad value does not show the dialog
    // again on every edit. Cleared by a build that succeeds. It holds the element itself, so a project
    // load (which makes new element objects) reports again.
    private (ElementSave Element, string Error)? _lastReportedBuildError;

    private void ReportBuildError(ElementSave elementSave, Exception exception)
    {
        string error = exception.GetType().FullName + ": " + exception.Message;
        if (_lastReportedBuildError is { } last && ReferenceEquals(last.Element, elementSave) && last.Error == error)
        {
            return;
        }
        _lastReportedBuildError = (elementSave, error);
        _guiCommands.PrintOutput(exception.ToString());
        _dialogService.ShowMessage($"Error loading \"{elementSave}\". See output window for more details");
    }

    private void FinishBuild(GraphicalUiElement root, ElementSave elementSave)
    {
        // Font properties are set via SetProperty strings during SetVariablesRecursively
        // above. While IsAllLayoutSuspended was true those calls deferred the actual
        // disk read and set IsFontDirty on each text element instead of loading fonts
        // N times per element. UpdateFontRecursive performs the single deferred load
        // now that all properties are at their final values.
        root.UpdateFontRecursive();
        root.UpdateLayout();

        // Variable references that read an Absolute* property (AbsoluteWidth, AbsoluteX,
        // AbsoluteRight, ...) were already resolved during construction above, while
        // IsAllLayoutSuspended was true. Those getters read the underlying renderable's
        // geometry, which only UpdateLayout syncs - so under suspension they saw stale
        // (pre-layout) values and baked the wrong result. Now that UpdateLayout has caught
        // up, re-resolve the references so Absolute* reads correct geometry (#4015).
        var stateForReferences = GetStateForReferences(elementSave);
        if (stateForReferences != null)
        {
            ApplyReferencesInDependencyOrder(elementSave, root, stateForReferences, GetStatesOnTopOfDefault(elementSave));
            _restrictedVariableResetter?.Reset(root);
        }

        gueManager.Add(root);

        if(_localizationService.HasDatabase)
        {
            ApplyLocalization();
        }
    }

    /// <summary>
    /// With nothing built there is nothing holding the cached textures, fonts and effects, so a content
    /// reload (a file changed on disk, #7027) still drops them; the next element shown loads from disk.
    /// </summary>
    private static void DisposeCachedContentIfReloading(bool forceReloadTextures)
    {
        if (forceReloadTextures)
        {
            TextureDiagnostics.RecordDrop("RefreshAll with nothing shown");
            LoaderManager.Self.DisposeAndClear();
        }
    }

    /// <summary>
    /// Evaluates the state's reference rows on the live <paramref name="root"/> in dependency order, so a
    /// row that reads another row's result sees it whatever order the rows are written in (#6856). Rows
    /// in a cycle are skipped and keep their stored values (#6871). Results are
    /// written to a copy of the state, where later rows read them; the project's data is not changed.
    /// </summary>
    private static void ApplyReferencesInDependencyOrder(ElementSave elementSave, GraphicalUiElement root, StateSave state, IReadOnlyList<StateSave> statesOnTop)
    {
        List<ReferenceRow> rows = SelectedStateReferenceMerger.GetRowsToEvaluate(elementSave, state, statesOnTop);
        if (rows.Count > 0)
        {
            VariableReferenceGraph.Evaluate(rows, state.Clone(), root);
        }
    }

    /// <summary>
    /// The state variable references are evaluated against. A state other than the default (such as a
    /// categorized state) inherits everything it doesn't set from the default state, references
    /// included, so those are evaluated against the default state with the selected state's values on top.
    /// The selected state wins for what it sets (#6851) unless the source of a row it overrides changed
    /// since the state was shown, as in a running game (#6861), see <see cref="ReDrivenReferenceRowTracker"/>.
    /// </summary>
    private StateSave? GetStateForReferences(ElementSave elementSave)
    {
        StateSave? defaultState = elementSave.DefaultState;
        if (defaultState == null)
        {
            return _selectedState.ShownStateSave;
        }

        return _reDrivenReferenceRowTracker.Merge(elementSave, defaultState, GetStatesOnTopOfDefault(elementSave));
    }

    /// <summary>
    /// The states layered on the default state: the clicked state, or with Default selected the category
    /// states a running game applies on top of it, chosen by the Forms values (#6857).
    /// </summary>
    private IReadOnlyList<StateSave> GetStatesOnTopOfDefault(ElementSave elementSave)
    {
        StateSave? selected = _selectedState.ShownStateSave;
        if (selected != null && selected != elementSave.DefaultState)
        {
            return new[] { selected };
        }

        return BehaviorToolOnlyReferencesApplier.GetActiveCategoryStates(elementSave);
    }

    /// <inheritdoc/>
    public bool IsShowing(ElementSave element, StateSave state) =>
        RootGue != null && _selectedState.SelectedElements.Count() == 1 && _selectedState.SelectedElement == element &&
        (_selectedState.ShownStateSave ?? element.DefaultState) == state;

    /// <inheritdoc/>
    public GraphicalUiElement? BuildOffCanvas(ElementSave element)
    {
        if (element.DefaultState is not { } defaultState || element.IsSourceFileMissing ||
            (element is ComponentSave && string.IsNullOrEmpty(element.BaseType)))
        {
            return null;
        }

        using ToolLog.Scope log = ToolLog.Begin("BuildOffCanvas", detail: element.Name);
        GraphicalUiElement? root = null;
        try
        {
            FormsSetterStates setterStates = new FormsSetterStates();
            setterStates.Follow(() => root = _pluginManager.CreateGraphicalUiElement(element));
            if (root != null)
            {
                ApplyLayersOnDefault(root, element, defaultState, setterStates);
                _restrictedVariableResetter?.Reset(root);
                root.UpdateLayout();
                IReadOnlyList<StateSave> statesOnTop = BehaviorToolOnlyReferencesApplier.GetActiveCategoryStates(element);
                StateSave merged = new ReDrivenReferenceRowTracker(new SelectedStateReferenceMerger()).Merge(element, defaultState, statesOnTop);
                ApplyReferencesInDependencyOrder(element, root, merged, statesOnTop);
                _restrictedVariableResetter?.Reset(root);
            }
            return root;
        }
        catch (Exception e)
        {
            // Nobody is looking at this element. The canvas reports the error when it is selected.
            ToolLog.WriteException($"BuildOffCanvas {element.Name}", e);
            root?.RemoveFromManagers();
            return null;
        }
    }

    public bool ReapplySelectedStateLayers()
    {
        if (RootGue != null && ElementShowing != null)
        {
            if (_setterStates.IsOutdated(ElementShowing))
            {
                return true;
            }
            ApplySelectedStateAfterCreation(RootGue, ElementShowing, isNewBuild: false);
        }
        return false;
    }

    /// <summary>
    /// Applies the selected state to a freshly created wireframe root. The default state was already applied
    /// by <c>ToGraphicalUiElement</c> (SetInitialState) inside CreateGraphicalUiElement, so it must not be
    /// applied a second time here.
    /// </summary>
    internal void ApplySelectedStateAfterCreation(GraphicalUiElement rootGue, ElementSave elementSave, bool isNewBuild = true)
    {
        // Re-applying the default state applied every default-state variable twice per rebuild (issue #3212).
        StateSave? selected = _selectedState.ShownStateSave;
        if (selected == null || selected == elementSave.DefaultState)
        {
            ApplyLayersOnDefault(rootGue, elementSave, selected, _setterStates);
            return;
        }

        if (isNewBuild)
        {
            _setterStates.Follow(() => rootGue.ApplyState(selected));
        }
        else
        {
            rootGue.ApplyState(selected);
        }
        rootGue.ApplyState(BehaviorToolOnlyReferencesApplier.GetFormsDefaultCategoryStates(elementSave, selected));
        // An instance's Forms value reaches the control nested inside it through the component's exposed
        // variable; the canvas object gets what that control's behavior derives, the saved data does not (#7641).
        rootGue.ApplyState(BehaviorToolOnlyReferencesApplier.GetValuesThroughExposedVariables(elementSave, selected));
        // The passes above don't know in which order a game sets a property and a stored state that only its setter applies (#9747).
        _setterStates.Reapply(rootGue);

        // An instance's Forms values win over visual state values: a state of this element that sets an
        // instance's category state (or the Forms property it derives from) must not beat them (#6860).
        // Viewed on its own, the clicked state wins, which is why only instances are reasserted.
        rootGue.ApplyState(BehaviorToolOnlyReferencesApplier.GetInstanceFormsDerivedValues(elementSave, selected, _setterStates));
    }


    // selected: the Default state, or null.
    private static void ApplyLayersOnDefault(GraphicalUiElement root, ElementSave element, StateSave? selected, FormsSetterStates setterStates)
    {
        // The Default state is never in effect alone: a control is always enabled or disabled, so the
        // category state its Forms values choose sits on top (#6857).
        foreach (StateSave categoryState in BehaviorToolOnlyReferencesApplier.GetActiveCategoryStates(element))
        {
            root.ApplyState(categoryState);
        }
        // The same holds for every Forms control instance, nested ones included; the passes after this one
        // override it where an instance's Forms values say otherwise.
        root.ApplyState(BehaviorToolOnlyReferencesApplier.GetFormsDefaultCategoryStates(element, selected));
        root.ApplyState(BehaviorToolOnlyReferencesApplier.GetValuesThroughExposedVariables(element, selected));
        setterStates.Reapply(root);
        // The saved data may lack what an instance's Forms values derive (a project saved before its behavior had the line, #8735).
        root.ApplyState(BehaviorToolOnlyReferencesApplier.GetInstanceFormsDerivedValues(element, selected, setterStates));
    }

    private void AddAllIpsos(GraphicalUiElement gue)
    {
        AllIpsos.Add(gue);

        var containedElements = gue.ContainedElements.ToHashSet();

        if (gue.Children != null)
        {
            AddChildrenRecursively(gue, containedElements);
        }
        else
        {
            foreach (var item in gue.ContainedElements)
            {
                if (item.Parent == null)
                {
                    AllIpsos.Add(item);
                    AddChildrenRecursively(item, containedElements);
                }
            }

        }
    }

    private void AddChildrenRecursively(GraphicalUiElement gue, HashSet<GraphicalUiElement> containedElements)
    {
        if (gue.Children == null) return;

        foreach(var childAsRenderable in gue.Children)
        {
            if(childAsRenderable is GraphicalUiElement child )
            {
                if(containedElements.Contains(childAsRenderable))
                {
                    AllIpsos.Add(child);
                }
                // don't put this in the if containedElements.Contains 
                // check because we can have children which are attached
                // to an item inside of component instnace using parent dot operator
                AddChildrenRecursively(child, containedElements);
            }

        }
        //AllIpsos.Add(rootGue);
        //foreach(var item in rootGue.ContainedElements)
        //{
        //    AllIpsos.Add(item);
        //}
    }

    public void ApplyLocalization()
    {
        if(_localizationService.HasDatabase == false)
        {
            throw new InvalidOperationException("Cannot apply localization - the LocalizationService doesn't have a localization database loaded");
        }

        if (RootGue is not { } rootGue)
        {
            return;
        }

        var texts = GetTextsRecurisve(rootGue);

        foreach (var textContainer in texts)
        {
            ApplyLocalization(textContainer);
        }
    }


    public void ApplyLocalization(GraphicalUiElement gue, string? forcedId = null)
    {
        var shouldLocalize = _projectState.GetLoadedProject().ShowLocalizationInGum;

        if(shouldLocalize)
        {
            var stringId = forcedId;
            if(string.IsNullOrWhiteSpace(stringId))
            {
                // Prefer the originally-assigned string ID (tracked whenever "Text" was set
                // through the localized path) over the live renderable text, which may already
                // be translated - reading RawText here would re-translate already-translated
                // text and compound the "(loc)" suffix on every repeated call.
                stringId = GraphicalUiElement.TryGetLocalizationKey?.Invoke(gue);
            }
            if(string.IsNullOrWhiteSpace(stringId) && gue.RenderableComponent is IText asText)
            {
                stringId = asText.StoredMarkupText;
                if(string.IsNullOrEmpty(stringId))
                {
                    stringId =  asText.RawText;
                }

            }

            // Go through the GraphicalUiElement so it translates (and kicks off a layout
            // adjustment if necessary) - SetProperty("Text", ...) already translates internally,
            // so translating here too would double-translate.
            gue.SetProperty("Text", stringId);
        }
    }

    public IEnumerable<GraphicalUiElement> GetTextsRecurisve(GraphicalUiElement parent)
    {
        if(parent.RenderableComponent is IText)
        {
            yield return parent;
        }
        if(parent.Tag is ScreenSave)
        {
            // it won't have children, so go to the toplevel objects
            foreach(var child in parent.ContainedElements)
            {
                if(child.Parent == null || 
                    // new as of February 2025 children can now have parents
                    child.Parent == parent)
                {
                    var textsInChild = GetTextsRecurisve(child);
                    foreach(var textInChild in textsInChild)
                    {
                        yield return textInChild;
                    }

                }
            }
        }
        else if(parent.Children != null)
        {
            foreach(var child in parent.Children)
            {
                var textsInChild = GetTextsRecurisve(child as GraphicalUiElement);
                foreach (var textInChild in textsInChild)
                {
                    yield return textInChild;
                }
            }
        }
    }


    public GraphicalUiElement? GetSelectedRepresentation()
    {
        if (_selectedState.SelectedIpso == null)
        {
            return null;
        }
        else if (_selectedState.SelectedInstance != null)
        {
            return GetRepresentation(_selectedState.SelectedInstance, _selectedState.GetTopLevelElementStack());
        }
        else if (_selectedState.SelectedElement != null)
        {
            return GetRepresentation(_selectedState.SelectedElement);
        }
        else
        {
            throw new Exception("The SelectionManager believes it has a selection, but there is no selected instance or element");
        }
    }

    public GraphicalUiElement?[]? GetSelectedRepresentations()
    {
        if (_selectedState.SelectedIpso == null)
        {
            return null;
        }
        else if(_selectedState.SelectedInstances.Count() > 0)
        {
            return _selectedState.SelectedInstances
                .Select(item => GetRepresentation(item, _selectedState.GetTopLevelElementStack()))
                .ToArray();
        }
        else if (_selectedState.SelectedElement != null)
        {
            return new GraphicalUiElement?[]
            {
                GetRepresentation(_selectedState.SelectedElement)
            };
        }
        else
        {
            throw new Exception("The SelectionManager believes it has a selection, but there is no selected instance or element");
        }
    }

    /// <summary>
    /// Returns any element that has the argument element as its tag. This will not return
    /// instances which use this element as their base type.
    /// </summary>
    /// <param name="elementSave">The element to search for.</param>
    /// <returns>The matching representation, or null if one isn't found.</returns>
    public GraphicalUiElement? GetRepresentation(ElementSave elementSave)
    {
#if DEBUG
        if (elementSave == null)
        {
            throw new NullReferenceException("The argument elementSave is null");
        }
#endif
        foreach (GraphicalUiElement ipso in AllIpsos)
        {
            if (ipso.Tag == elementSave)
            {
                return ipso;
            }
        }

        return null;
    }

    public GraphicalUiElement? GetRepresentation(InstanceSave instanceSave, List<ElementWithState>? elementStack = null)
    {
        if (instanceSave != null)
        {
            if (elementStack == null)
            {
                return AllIpsos.FirstOrDefault(item => item.Tag == instanceSave);
            }
            else
            {
                IEnumerable<IPositionedSizedObject> currentChildren = AllIpsos.Where(item => item.Parent == null);

                return AllIpsos.FirstOrDefault(item => item.Tag == instanceSave);
                        

            }
        }
        return null;
    }

    public bool IsRepresentation(IPositionedSizedObject ipso) => AllIpsos.Contains(ipso);

    public IEnumerable<GraphicalUiElement> GetAllVisibleElements()
    {
        // Return all IPSOs that are visible and valid for selection
        return AllIpsos.Where(ipso =>
        {
            // Skip null elements
            if (ipso == null)
                return false;

            // Skip screens - they can't be selected
            if (ipso.Tag is ScreenSave)
                return false;

            // Check if visible
            try
            {
                if (ipso is IVisible visibleIpso)
                {
                    return visibleIpso.AbsoluteVisible;
                }
            }
            catch
            {
                // If we can't determine visibility, include it
                return true;
            }

            return true;
        });
    }
}
