using CodeOutputPlugin.Manager;
using CodeOutputPlugin.ViewModels;
using CommunityToolkit.Mvvm.Messaging;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Messages;
using Gum.Plugins;
using Gum.Services;
using Gum.ProjectServices.CodeGeneration;
using Gum.ToolStates;
using System.Collections.Generic;
using System.Linq;

namespace CodeOutputPlugin;

/// <summary>
/// Owns the Code tab's WPF-free decision logic that reads the WPF <c>Views.CodeWindow</c>/<c>PluginTab</c>
/// as a live input mid-method (a fallback settings read, a visibility/selection gate) rather than only
/// pushing a value at the end - the shape the design pass in issue #3917 called out as blocking a
/// drop-in <c>AnimationTabController</c>-style extraction until <see cref="ICodeOutputTabView"/> and
/// <see cref="ITabSelectionState"/> existed. Extracted from <c>MainCodeOutputPlugin</c> (issue #3917):
/// none of this touches a WPF type directly, it just used to be instance methods reading the plugin's
/// own private <c>control</c>/<c>pluginTab</c> fields.
///
/// <para>
/// <c>codeOutputProjectSettings</c> is not owned here - it is reassigned by the plugin whenever a
/// project loads, and read/written by several plugin methods this extraction deliberately leaves
/// alone - so every method below takes it as a parameter rather than caching it as a field.
/// </para>
/// </summary>
public class CodeOutputTabController
{
    private readonly ICodeOutputTabView _view;
    private readonly ITabVisibility _tabVisibility;
    private readonly ITabSelectionState _tabSelectionState;
    private readonly ISelectedState _selectedState;
    private readonly IProjectState _projectState;
    private readonly CodeGenerator _codeGenerator;
    private readonly CodeGenerationService _codeGenerationService;
    private readonly CodeOutputElementSettingsManager _elementSettingsManager;
    private readonly CodeOutputProjectSettingsManager _codeOutputProjectSettingsManager;
    private readonly CodeWindowViewModel _viewModel;
    private readonly IDispatcher _dispatcher;
    private readonly IMessenger _messenger;
    private readonly HashSet<ElementSave> _pendingElements;
    private CodeOutputProjectSettings _pendingProjectSettings;

    public CodeOutputTabController(
        ICodeOutputTabView view,
        ITabVisibility tabVisibility,
        ITabSelectionState tabSelectionState,
        ISelectedState selectedState,
        IProjectState projectState,
        CodeGenerator codeGenerator,
        CodeGenerationService codeGenerationService,
        CodeOutputElementSettingsManager elementSettingsManager,
        CodeOutputProjectSettingsManager codeOutputProjectSettingsManager,
        CodeWindowViewModel viewModel,
        IDispatcher dispatcher,
        IMessenger messenger)
    {
        _view = view;
        _tabVisibility = tabVisibility;
        _tabSelectionState = tabSelectionState;
        _selectedState = selectedState;
        _projectState = projectState;
        _codeGenerator = codeGenerator;
        _codeGenerationService = codeGenerationService;
        _elementSettingsManager = elementSettingsManager;
        _codeOutputProjectSettingsManager = codeOutputProjectSettingsManager;
        _viewModel = viewModel;
        _dispatcher = dispatcher;
        _messenger = messenger;
        _pendingElements = new HashSet<ElementSave>();
        _pendingProjectSettings = new CodeOutputProjectSettings();
    }

    /// <summary>
    /// Pushes the on-disk (or default) element settings for <paramref name="element"/> onto the view. For a file
    /// that can't be read the view gets settings that never generate, and the view model the error.
    /// </summary>
    public void LoadCodeSettingsFile(ElementSave? element)
    {
        if (element != null && _projectState.GumProjectSave?.FullFileName != null)
        {
            CodeOutputElementSettings? settings = _elementSettingsManager.TryLoadSettingsFor(element, out UnreadableCodeSettings? unreadable);
            _viewModel.ElementSettingsLoadError = unreadable?.Message;
            _view.CodeOutputElementSettings = settings ?? new CodeOutputElementSettings();
        }
        else
        {
            _viewModel.ElementSettingsLoadError = null;
            _view.CodeOutputElementSettings = new CodeOutputElementSettings();
        }
    }

    /// <summary>
    /// Recomputes the tab's visibility/selection-gated code display: shows/hides the tab based on
    /// whether a non-Standard element is selected, early-outs if the tab isn't the active one, then
    /// (re)generates the displayed code for whichever of Selected Element/Selected State the view
    /// model is currently showing.
    /// </summary>
    public void RefreshCodeDisplay(CodeOutputProjectSettings codeOutputProjectSettings)
    {
        var shouldShow = _selectedState.SelectedElement != null &&
            _selectedState.SelectedElement is not StandardElementSave;

        if (shouldShow)
        {
            _tabVisibility.Show();
        }
        else
        {
            _tabVisibility.Hide();
        }

        ///////////////////////early out////////////////////
        if (!_tabSelectionState.IsSelected)
        {
            return;
        }

        // SelectedElement can be null if the user has selected something other than
        // a Screen/Component (e.g. a behavior, a folder, nothing), or if a delete just
        // cleared the selection. Without an owning element, there is nothing to
        // generate code for - the .Element-dereferences below (and inside the
        // generator) would NRE.
        if (_selectedState.SelectedElement == null)
        {
            _viewModel.Code = "// Select a Screen, Component, or Standard to see generated code";
            return;
        }

        // The settings in hand are defaults standing in for an unreadable file, so code built from
        // them is not what the project would generate.
        if (_viewModel.HasProjectSettingsLoadError)
        {
            _viewModel.Code = "// " + _viewModel.ProjectSettingsLoadErrorText.Replace("\n", "\n// ");
            return;
        }

        if (_viewModel.ElementSettingsLoadError != null)
        {
            _viewModel.Code = "// " + _viewModel.ElementSettingsLoadError;
            return;
        }
        /////////////////////end early out/////////////////

        RefreshGameSetup(codeOutputProjectSettings, _selectedState.SelectedElement);

        if (_viewModel.WhatToView == WhatToView.GameSetup)
        {
            if (_viewModel.GameSetupCode != null)
            {
                _viewModel.Code = _viewModel.GameSetupCode;
                return;
            }

            // The Game tab is hidden for this output library, so show the element again.
            _viewModel.WhatToView = WhatToView.SelectedElement;
        }

        // Defensive: never feed the generator an unsupported combination (e.g. a Raylib project whose
        // .codsj still carries FullyInCode). CoerceToSupportedCombination keeps the display path safe
        // regardless of how the settings reached this state.
        CodeGenerator.CoerceToSupportedCombination(codeOutputProjectSettings);

        _view.CodeOutputProjectSettings = codeOutputProjectSettings;
        _view.CodeOutputElementSettings ??= new CodeOutputElementSettings();

        var instance = _selectedState.SelectedInstance;
        var selectedElement = _selectedState.SelectedElement;

        _viewModel.IsViewingStandardElement = selectedElement is StandardElementSave;

        var settings = _view.CodeOutputElementSettings;

        if (settings.GenerationBehavior != GenerationBehavior.NeverGenerate)
        {
            ObjectFinder.Self.EnableCache();
            try
            {
                switch (_viewModel.WhatToView)
                {
                    case WhatToView.SelectedElement:

                        if (instance != null)
                        {
                            string code = _codeGenerator.GetCodeForInstance(instance, selectedElement, codeOutputProjectSettings);
                            _viewModel.Code = code;
                        }
                        else if (selectedElement is not StandardElementSave && _codeGenerator.IsElementBlockedByEngineProfile(selectedElement))
                        {
                            _viewModel.Code = "// not generated: the project's engine profile does not support this element's type";
                        }
                        else if (selectedElement is not StandardElementSave)
                        {
                            string? baseTypeError = CodeGenerator.GetUnsupportedFormsBaseTypeError(selectedElement, codeOutputProjectSettings, _codeGenerator.AreBehaviorsDisabledByEngineProfile) ??
                                _codeGenerator.GetCategoryNameCollisionError(selectedElement, codeOutputProjectSettings);
                            if (baseTypeError != null)
                            {
                                _viewModel.Code = $"// {baseTypeError}";
                                break;
                            }

                            string gumCode = _codeGenerator.GetGeneratedCodeForElement(selectedElement, settings, codeOutputProjectSettings);
                            _viewModel.Code = $"//Code for {selectedElement}\r\n{gumCode}";
                        }
                        break;
                    case WhatToView.SelectedState:
                        var state = _selectedState.SelectedStateSave;

                        if (state != null)
                        {
                            string gumCode = _codeGenerator.GetCodeForState(selectedElement, state, codeOutputProjectSettings);
                            _viewModel.Code = $"//State Code for {state.Name ?? "Default"}:\r\n{gumCode}";
                        }
                        break;
                }
            }
            catch (UnreadableCodeSettingsException exception)
            {
                // The settings file of an element this code uses.
                _viewModel.Code = $"// {exception.Message}";
            }
            finally
            {
                ObjectFinder.Self.DisableCache();
            }
        }
        else
        {
            _viewModel.Code = "// code generation disabled for this object";
        }
    }


    /// Fills the Game tab's code (issue #7261): the code a game needs to load the project and
    /// enable what the Preview enables, or null when the output library has none to show.
    /// </summary>
    private void RefreshGameSetup(CodeOutputProjectSettings codeOutputProjectSettings, ElementSave? selectedElement)
    {
        // Code generation not set up yet means no output library has been chosen.
        OutputLibrary? library = string.IsNullOrEmpty(codeOutputProjectSettings.CodeProjectRoot)
            ? null
            : codeOutputProjectSettings.OutputLibrary;
        string projectFileName = System.IO.Path.GetFileName(_projectState.GumProjectSave?.FullFileName ?? "GumProject.gumx");
        string? screenName = selectedElement is ScreenSave ? selectedElement.Name : null;

        _viewModel.GameSetupCode = GameSetupCode.Generate(library, projectFileName, screenName);
    }
    /// <summary>
    /// Refreshes the display for the currently-selected element, then auto-regenerates its code file
    /// if the view's current element settings have <see cref="CodeOutputElementSettings.AutoGenerateOnChange"/> set.
    /// </summary>
    /// <param name="codeOutputProjectSettings">The project's code output settings.</param>
    /// <param name="isFullCommit">Whether the change that triggered this is a committed value. Generating
    /// an element's code is expensive, so an intermediate value produced while the user is still dragging
    /// is ignored - the commit that ends the drag refreshes and exports (issue #4946).</param>
    public void HandleRefreshAndExport(CodeOutputProjectSettings codeOutputProjectSettings, bool isFullCommit = true)
    {
        using Gum.Diagnostics.ToolLog.Scope log = Gum.Diagnostics.ToolLog.Begin("CodeOutput HandleRefreshAndExport");
        if (!isFullCommit)
        {
            return;
        }

        RefreshCodeDisplay(codeOutputProjectSettings);

        _view.CodeOutputElementSettings ??= new CodeOutputElementSettings();

        var elementSettings = _view.CodeOutputElementSettings;

        if (elementSettings.AutoGenerateOnChange)
        {
            GenerateCodeForElement(showPopups: false, _selectedState.SelectedElement, codeOutputProjectSettings);
        }
    }

    /// <summary>
    /// Reacts to a variable that a variable reference re-applied on <paramref name="element"/>. The
    /// selected element refreshes and exports as usual. Any other element (a Styles edit reaching the
    /// elements that reference it, once per reference line) is queued and generated once, with its own
    /// settings, after the current commit finishes (issue #5541).
    /// </summary>
    public void HandleVariableSetThroughReference(ElementSave? element, CodeOutputProjectSettings codeOutputProjectSettings, bool isFullCommit)
    {
        if (element == null || element == _selectedState.SelectedElement)
        {
            HandleRefreshAndExport(codeOutputProjectSettings, isFullCommit);
            return;
        }

        if (!isFullCommit)
        {
            return;
        }

        _pendingProjectSettings = codeOutputProjectSettings;
        if (_pendingElements.Add(element) && _pendingElements.Count == 1)
        {
            _dispatcher.Post(GeneratePendingElements);
        }
    }

    private void GeneratePendingElements()
    {
        ElementSave[] elements = _pendingElements.ToArray();
        _pendingElements.Clear();

        // Queued while the settings were readable; the file may have turned unreadable since.
        if (_viewModel.HasProjectSettingsLoadError)
        {
            return;
        }

        foreach (ElementSave element in elements)
        {
            CodeOutputElementSettings? elementSettings = _codeGenerationService.LoadSettingsToGenerate(element);
            if (elementSettings?.AutoGenerateOnChange == true)
            {
                GenerateCodeForElement(showPopups: false, element, _pendingProjectSettings, elementSettings);
            }
        }
    }

    /// <summary>
    /// Refreshes the display after an undo or redo and generates <paramref name="restored"/> and the selected element,
    /// with everything deriving from them. Only elements set to generate automatically are generated.
    /// </summary>
    public void EndUndoStep(IReadOnlyCollection<ElementSave> restored, CodeOutputProjectSettings codeOutputProjectSettings)
    {
        RefreshCodeDisplay(codeOutputProjectSettings);

        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null || _viewModel.HasProjectSettingsLoadError)
        {
            return;
        }

        HashSet<ElementSave> elements = new HashSet<ElementSave>(restored);
        if (_selectedState.SelectedElement is { } selected)
        {
            elements.Add(selected);
        }
        // A step can remove elements, such as undoing an add.
        _codeGenerationService.GenerateCodeAfterUndo(project,
            project.Screens.Cast<ElementSave>().Concat(project.Components).Where(elements.Contains).ToList(),
            codeOutputProjectSettings);
    }

    /// <summary>
    /// Refresh + auto-regenerate for an explicit owning element rather than the live
    /// SelectedElement. Used by instance add/delete events because the affected instance
    /// may live in an element that is not currently selected (e.g. delete fired from a
    /// tree-view selection that doesn't match what the codegen tab is viewing), in
    /// which case regenerating for SelectedElement writes the wrong file or NREs.
    /// </summary>
    public void HandleRefreshAndExportForElement(ElementSave? element, CodeOutputProjectSettings codeOutputProjectSettings)
    {
        RefreshCodeDisplay(codeOutputProjectSettings);

        CodeOutputElementSettings? elementSettings = element == null ? null : _codeGenerationService.LoadSettingsToGenerate(element);
        if (elementSettings?.AutoGenerateOnChange == true)
        {
            GenerateCodeForElement(showPopups: false, element, codeOutputProjectSettings, elementSettings);
        }
    }

    /// <summary>
    /// Persists the view's current element settings (if any) to disk, refreshes the display, and
    /// always persists the project-wide settings.
    /// </summary>
    public void HandleCodeOutputPropertyChanged(CodeOutputProjectSettings codeOutputProjectSettings)
    {
        // Switching OutputLibrary to Raylib while ObjectInstantiationType is still FullyInCode is an
        // unsupported combination that would throw during generation. Normalize before saving/regenerating
        // so the user can switch libraries in any order without ever hitting that crash.
        CodeGenerator.CoerceToSupportedCombination(codeOutputProjectSettings);

        var element = _selectedState.SelectedElement;
        string? namespaceChange = null;
        bool debugOnlyChanged = false;
        CodeOutputElementSettings? saved = null;
        if (element != null && _view.CodeOutputElementSettings != null)
        {
            saved = _elementSettingsManager.TryLoadSettingsFor(element, out _);
            if (saved == null || _viewModel.HasElementSettingsLoadError)
            {
                // The file can't be read, or the view still holds the settings that stood in for it. Either way the
                // view's settings must not be written over it.
                saved = null;
                LoadCodeSettingsFile(element);
                RefreshCodeDisplay(codeOutputProjectSettings);
            }
        }
        if (element != null && saved != null && _view.CodeOutputElementSettings != null)
        {
            debugOnlyChanged = saved.DebugOnly != _view.CodeOutputElementSettings.DebugOnly;
            namespaceChange = DescribeNamespaceChange(element, saved, _view.CodeOutputElementSettings, codeOutputProjectSettings);

            // A project-wide edit arrives here too, so only an element-level change writes the element's .codsj (#9442).
            if (!CodeOutputElementSettingsManager.HaveSameValues(saved, _view.CodeOutputElementSettings))
            {
                _elementSettingsManager.WriteSettingsForElement(element, _view.CodeOutputElementSettings);
            }

            RefreshCodeDisplay(codeOutputProjectSettings);
        }
        _codeOutputProjectSettingsManager.WriteSettingsForProject(codeOutputProjectSettings);

        // The custom code file declares the namespace too, so it goes through the same update prompt a
        // project-level namespace change uses (#9173). The prompt regenerates what it rewrote.
        IReadOnlyCollection<string> regeneratedByPrompt = System.Array.Empty<string>();
        if (namespaceChange != null)
        {
            CustomCodeHeadersChangedMessage message = new CustomCodeHeadersChangedMessage(codeOutputProjectSettings, namespaceChange);
            _messenger.Send(message);
            regeneratedByPrompt = message.RegeneratedElementNames;
        }

        // Both settings change the code of every element that names this one (#9174).
        if (element != null && (debugOnlyChanged || namespaceChange != null))
        {
            RegenerateElementsThatReference(element, codeOutputProjectSettings, regeneratedByPrompt);
        }
    }

    // Compares the namespace the element generates into, so clearing an override back to the default it
    // already matched changes nothing.
    private string? DescribeNamespaceChange(ElementSave element, CodeOutputElementSettings before,
        CodeOutputElementSettings after, CodeOutputProjectSettings projectSettings)
    {
        string oldNamespace = _codeGenerator.GetElementNamespace(element, before, projectSettings);
        string newNamespace = _codeGenerator.GetElementNamespace(element, after, projectSettings);
        if (oldNamespace == newNamespace)
        {
            return null;
        }
        return $"the Namespace of \"{element.Name}\" from {Shown(oldNamespace)} to {Shown(newNamespace)}";
    }

    private static string Shown(string namespaceName) => namespaceName.Length == 0 ? "(none)" : namespaceName;

    /// <summary>
    /// Debug Only and Namespace change the generated code of the element and of every element that references it,
    /// so each of those regenerates, under the same rule as any other codegen: only when its own setting is
    /// auto-generate. Elements in <paramref name="alreadyRegenerated"/> were just regenerated and are skipped.
    /// </summary>
    private void RegenerateElementsThatReference(ElementSave toggled, CodeOutputProjectSettings codeOutputProjectSettings,
        IReadOnlyCollection<string> alreadyRegenerated)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null || _viewModel.HasProjectSettingsLoadError)
        {
            return;
        }

        foreach (ElementSave affected in new DebugOnlyElementLogic(_elementSettingsManager).GetElementsToRegenerate(toggled, project))
        {
            CodeOutputElementSettings? settings = affected == toggled
                ? _view.CodeOutputElementSettings
                : _codeGenerationService.LoadSettingsToGenerate(affected);
            if (settings?.AutoGenerateOnChange == true && !alreadyRegenerated.Contains(affected.Name))
            {
                GenerateCodeForElement(showPopups: false, affected, codeOutputProjectSettings, settings);
            }
        }
    }

    /// <summary>
    /// Generates the code files for <paramref name="element"/> and the elements that derive from it, using <paramref name="settings"/> if
    /// provided, otherwise falling back to the view's current element settings. No-ops for a null or
    /// Standard element, or when no settings are available from either source.
    /// </summary>
    public void GenerateCodeForElement(bool showPopups, ElementSave? element, CodeOutputProjectSettings codeOutputProjectSettings, CodeOutputElementSettings? settings = null)
    {
        if (element != null && element is not StandardElementSave)
        {
            settings ??= _view.CodeOutputElementSettings;

            // If user is using automatic generation, generate everything
            // If it's manual, don't check for missing files

            if (settings != null)
            {
                var checkForMissing = settings.GenerationBehavior == GenerationBehavior.GenerateAutomaticallyOnPropertyChange;
                // Only the Generate button shows popups.
                _codeGenerationService.GenerateCodeForElementAndDerived(element, settings, codeOutputProjectSettings, showPopups,
                    checkForMissing: checkForMissing, onlyAutomatic: !showPopups);
            }
        }
    }
}
