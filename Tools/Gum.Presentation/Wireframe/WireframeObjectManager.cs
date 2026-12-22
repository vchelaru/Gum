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
        ApplyWholePixelSnapping();
        return new SnappingRestorer(this);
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
                        RootGue = _pluginManager.CreateGraphicalUiElement(elementSave);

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
        List<StateSave> states = new List<StateSave>();
        List<ElementSave> baseElements = ObjectFinder.Self.GetBaseElements(elementSave);
        for (int i = baseElements.Count - 1; i >= 0; i--)
        {
            if (baseElements[i].DefaultState != null)
            {
                states.Add(baseElements[i].DefaultState!);
            }
        }
        states.Add(state);

        VariableReferenceGraph graph = VariableReferenceGraph.Create(elementSave, states);
        if (!graph.HasRows)
        {
            return;
        }

        // Rows a base component owns stay in the graph so a row reading their result is ordered after them,
        // as when the element was created. Unlike the element's own rows, the merger has not dropped the
        // ones the selected state overrides, so they are dropped here.
        HashSet<string> ownRows = new HashSet<string>();
        VariableReferenceGraph ownGraph = VariableReferenceGraph.GetForState(elementSave, state);
        foreach (ReferenceRow row in ownGraph.OrderedRows.Concat(ownGraph.CyclicRows))
        {
            ownRows.Add(SelectedStateReferenceMerger.GetRowKey(row.WrittenName, row.Line));
        }
        HashSet<string> setBySelected = new HashSet<string>();
        foreach (StateSave stateOnTop in statesOnTop)
        {
            setBySelected.UnionWith(SelectedStateReferenceMerger.GetVariablesSetBy(stateOnTop));
        }

        List<ReferenceRow> rows = graph.OrderedRows
            .Where(row => row.IsLiveEvaluable &&
                (ownRows.Contains(SelectedStateReferenceMerger.GetRowKey(row.WrittenName, row.Line)) || !setBySelected.Contains(row.WrittenName)))
            .ToList();
        VariableReferenceGraph.Evaluate(rows, state.Clone(), root);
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

    public void ReapplySelectedStateLayers()
    {
        if (RootGue != null && ElementShowing != null)
        {
            ApplySelectedStateAfterCreation(RootGue, ElementShowing);
        }
    }

    /// <summary>
    /// Applies the selected state to a freshly created wireframe root. The default state was already applied
    /// by <c>ToGraphicalUiElement</c> (SetInitialState) inside CreateGraphicalUiElement, so it must not be
    /// applied a second time here.
    /// </summary>
    internal void ApplySelectedStateAfterCreation(GraphicalUiElement rootGue, ElementSave elementSave)
    {
        // Re-applying the default state applied every default-state variable twice per rebuild (issue #3212).
        StateSave? selected = _selectedState.ShownStateSave;
        if (selected == null || selected == elementSave.DefaultState)
        {
            // The Default state is never in effect alone: a control is always enabled or disabled, so the
            // category state its Forms values choose sits on top (#6857).
            foreach (StateSave categoryState in BehaviorToolOnlyReferencesApplier.GetActiveCategoryStates(elementSave))
            {
                rootGue.ApplyState(categoryState);
            }
            // The same holds for every Forms control instance, nested ones included; the passes after this one
            // override it where an instance's Forms values say otherwise.
            rootGue.ApplyState(BehaviorToolOnlyReferencesApplier.GetFormsDefaultCategoryStates(elementSave, selected));
            rootGue.ApplyState(BehaviorToolOnlyReferencesApplier.GetValuesThroughExposedVariables(elementSave, selected));
            // The saved data may lack what an instance's Forms values derive (a project saved before its behavior had the line, #8735).
            rootGue.ApplyState(BehaviorToolOnlyReferencesApplier.GetInstanceFormsDerivedValues(elementSave, selected));
            return;
        }

        rootGue.ApplyState(selected);
        rootGue.ApplyState(BehaviorToolOnlyReferencesApplier.GetFormsDefaultCategoryStates(elementSave, selected));
        // An instance's Forms value reaches the control nested inside it through the component's exposed
        // variable; the canvas object gets what that control's behavior derives, the saved data does not (#7641).
        rootGue.ApplyState(BehaviorToolOnlyReferencesApplier.GetValuesThroughExposedVariables(elementSave, selected));

        // An instance's Forms values win over visual state values: a state of this element that sets an
        // instance's category state (or the Forms property it derives from) must not beat them (#6860).
        // Viewed on its own, the clicked state wins, which is why only instances are reasserted.
        rootGue.ApplyState(BehaviorToolOnlyReferencesApplier.GetInstanceFormsDerivedValues(elementSave, selected));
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

    /// <summary>
    /// Returns the InstanceSave that uses this representation or the
    /// instance that has a a contained instance that uses this representation.
    /// </summary>
    /// <param name="representation">The representation in question.</param>
    /// <returns>The InstanceSave or null if one isn't found.</returns>
    public InstanceSave? GetInstance(IRenderableIpso representation, InstanceFetchType fetchType, 
        List<ElementWithState> elementStack)
    {
        ElementSave? selectedElement = _selectedState.SelectedElement;
        if (selectedElement == null)
        {
            return null;
        }

        string prefix = selectedElement.Name + ".";
        // Screens now have parents, so we no longer need to strip prefixes:
        //if (selectedElement is ScreenSave)
        //{
        //    prefix = "";
        //}

        return GetInstance(representation, selectedElement, prefix, fetchType, elementStack);
    }

    public InstanceSave? GetInstance(IRenderableIpso representation, ElementSave? instanceContainer, 
        string prefix, InstanceFetchType fetchType, List<ElementWithState> elementStack)
    {
        if (instanceContainer == null)
        {
            return null;
        }

        InstanceSave? toReturn = null;


        string qualifiedName = representation.GetAttachmentQualifiedName(elementStack);

        // strip off the guide name if it starts with a guide
        qualifiedName = StripGuideOrParentNameIfNecessaryName(qualifiedName, representation);


        foreach (InstanceSave instanceSave in instanceContainer.Instances)
        {
            if (prefix + instanceSave.Name == qualifiedName)
            {
                toReturn = instanceSave;
                break;
            }
        }

        if (toReturn == null)
        {
            foreach (InstanceSave instanceSave in instanceContainer.Instances)
            {
                ElementSave? instanceElement = instanceSave.GetBaseElementSave();
                // An instance of a missing type has no instances to search.
                if (instanceElement == null)
                {
                    continue;
                }

                bool alreadyInStack = elementStack.Any(item => item.Element == instanceElement);

                if (!alreadyInStack)
                {
                    var elementWithState = new ElementWithState(instanceElement);

                    elementStack.Add(elementWithState);

                    toReturn = GetInstance(representation, instanceElement, prefix + instanceSave.Name + ".", fetchType, elementStack);

                    if (toReturn != null)
                    {
                        if (fetchType == InstanceFetchType.DeepInstance)
                        {
                            // toReturn will be toReturn, no need to do anything
                        }
                        else // fetchType == InstanceInCurrentElement
                        {
                            toReturn = instanceSave;
                        }
                        break;
                    }

                    elementStack.Remove(elementWithState);
                }
            }
        }

        return toReturn;
    }

    private string StripGuideOrParentNameIfNecessaryName(string qualifiedName, IRenderableIpso representation)
    {
        foreach (NamedRectangle rectangle in ObjectFinder.Self.GumProjectSave?.Guides ?? new List<GuideRectangle>())
        {
            if (qualifiedName.StartsWith(rectangle.Name + "."))
            {
                return qualifiedName.Substring(rectangle.Name.Length + 1);
            }
        }

        if (representation.Parent?.Tag is InstanceSave parentInstance && representation.Tag is InstanceSave instance)
        {
            // strip this off!
            if (parentInstance.ParentContainer == instance.ParentContainer)
            {
                string whatToTakeOff = parentInstance.Name + ".";

                int index = qualifiedName.IndexOf(whatToTakeOff);

                return qualifiedName.Replace(whatToTakeOff, "");

                //return qualifiedName.Substring((representation.Parent.Tag as InstanceSave).Name.Length + 1);
            }
        }

        return qualifiedName;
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
