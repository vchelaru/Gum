using System.Collections.Generic;
using Gum.ProjectServices.CodeGeneration;
using Gum.DataTypes;
using System.Runtime.CompilerServices;
using Gum.Commands;
using Gum.Services;
using Gum.Services.Dialogs;

namespace CodeOutputPlugin.Manager;

public class CodeGenerationService
{
    private readonly ElementCodeFileGenerator _elementFileGenerator;
    private readonly ToolElementCodeFileHost _popupHost;
    private readonly ToolElementCodeFileHost _quietHost;
    private readonly HeadlessCodeGenerationService _headlessCodeGenerationService;
    private readonly CodeOutputElementSettingsManager _elementSettingsManager;
    // What each element's derived classes were last generated from.
    private readonly ConditionalWeakTable<ElementSave, string> _lastDerivedInputs;

    public CodeGenerationService(IGuiCommands guiCommands, CodeGenerator codeGenerator,
        IDialogService dialogService,
        CustomCodeGenerator customCodeGenerator,
        CodeGenerationNameVerifier nameVerifier,
        IProjectDirectoryProvider projectDirectoryProvider,
        IRetryService retryService)
    {
        CodeGenerationFileLocationsService fileLocationsService = new CodeGenerationFileLocationsService(codeGenerator, nameVerifier, projectDirectoryProvider);
        CodeOutputElementSettingsManager elementSettingsManager = new CodeOutputElementSettingsManager(projectDirectoryProvider);
        _elementSettingsManager = elementSettingsManager;
        _lastDerivedInputs = new ConditionalWeakTable<ElementSave, string>();

        // The batch loop, the fallback file and the per-element step are the ones gumcli uses; the tool only
        // supplies its popups, Output tab messages and retried writes.
        ICodeGenLogger logger = new GuiCommandsCodeGenLogger(guiCommands);
        ICodeFileWriter fileWriter = new RetryingCodeFileWriter(retryService, logger);
        _headlessCodeGenerationService = new HeadlessCodeGenerationService(
            codeGenerator, customCodeGenerator, fileLocationsService, elementSettingsManager,
            logger, fileWriter);
        _elementFileGenerator = new ElementCodeFileGenerator(codeGenerator, customCodeGenerator, fileLocationsService, elementSettingsManager);
        _popupHost = new ToolElementCodeFileHost(codeGenerator, guiCommands, dialogService, fileWriter, EditorConfig, showPopups: true);
        _quietHost = new ToolElementCodeFileHost(codeGenerator, guiCommands, dialogService, fileWriter, EditorConfig, showPopups: false);
    }

    /// <summary>Writes and removes the generated folder's <c>.editorconfig</c>.</summary>
    public GeneratedFolderEditorConfig EditorConfig => _headlessCodeGenerationService.EditorConfig;

    private class GuiCommandsCodeGenLogger : ICodeGenLogger
    {
        private readonly IGuiCommands _guiCommands;

        public GuiCommandsCodeGenLogger(IGuiCommands guiCommands)
        {
            _guiCommands = guiCommands;
        }

        public void PrintOutput(string message) => _guiCommands.PrintOutput(message);

        public void PrintError(string message) => _guiCommands.PrintOutput(message);
    }


    /// <summary>
    /// Generates every Screen and Component through the headless orchestrator, the same one
    /// <c>gumcli codegen</c> uses, so elements set to never generate are skipped and the per-project
    /// Standard Elements fallback file (issue #3505) is written. Each element still goes through
    /// <see cref="GenerateCodeForElement"/> for the tool's output and error handling.
    /// </summary>
    /// <returns>The number of elements generated.</returns>
    public int GenerateCodeForAllElements(GumProjectSave project, CodeOutputProjectSettings codeOutputProjectSettings)
    {
        CodeGenerationRunResult result = _headlessCodeGenerationService.GenerateCodeForElements(
            project, codeOutputProjectSettings, new CodeGenerationRunOptions
            {
                ElementGenerator = (element, elementSettings, checkForMissing) =>
                    GenerateCodeForElement(element, elementSettings, codeOutputProjectSettings,
                        showPopups: false, checkForMissing: checkForMissing)
            });

        return result.GeneratedCount;
    }

    /// <summary>
    /// Generates <paramref name="element"/> and every element that derives from it. Problems with a derived element
    /// go to the Output tab, never a popup.
    /// </summary>
    /// <param name="onlyAutomatic">True when an edit triggered this, so derived elements set to generate manually are
    /// left alone and none are generated when the edit changed nothing they are written from.</param>
    public void GenerateCodeForElementAndDerived(ElementSave element, CodeOutputElementSettings elementSettings,
        CodeOutputProjectSettings codeOutputProjectSettings, bool showPopups, bool checkForMissing, bool onlyAutomatic)
    {
        if (!GenerateCodeForElement(element, elementSettings, codeOutputProjectSettings, showPopups, checkForMissing))
        {
            return;
        }

        string inputs = DerivedCodeInputs.Describe(element, codeOutputProjectSettings.OutputLibrary);
        if (onlyAutomatic && _lastDerivedInputs.TryGetValue(element, out string? last) && last == inputs)
        {
            return;
        }

        _headlessCodeGenerationService.GenerateCodeForDerivedElements(new[] { element }, codeOutputProjectSettings,
            new CodeGenerationRunOptions
            {
                OnlyAutomatic = onlyAutomatic,
                ElementGenerator = (derived, settings, check) =>
                    GenerateCodeForElement(derived, settings, codeOutputProjectSettings, showPopups: false, checkForMissing: check)
            });
        _lastDerivedInputs.AddOrUpdate(element, inputs);
    }

    /// <summary>
    /// Generates the automatic elements among <paramref name="elements"/>, which an undo or redo restored, and the
    /// automatic elements deriving from them. Undo restores derived elements separately from their base, so an
    /// unchanged base does not mean its derived classes are up to date.
    /// </summary>
    public void GenerateCodeAfterUndo(GumProjectSave project, IReadOnlyList<ElementSave> elements,
        CodeOutputProjectSettings codeOutputProjectSettings)
    {
        foreach (ElementSave element in elements)
        {
            _lastDerivedInputs.Remove(element);
        }

        _headlessCodeGenerationService.GenerateCodeForElements(project, codeOutputProjectSettings,
            new CodeGenerationRunOptions
            {
                Elements = elements,
                OnlyAutomatic = true,
                ElementGenerator = (element, settings, check) =>
                    GenerateCodeForElement(element, settings, codeOutputProjectSettings, showPopups: false, checkForMissing: check)
            });
    }

    /// <summary>
    /// The settings to generate <paramref name="element"/> with, or null after saying in the Output tab that its
    /// settings file cannot be read.
    /// </summary>
    public CodeOutputElementSettings? LoadSettingsToGenerate(ElementSave element)
    {
        CodeOutputElementSettings? settings = _elementSettingsManager.TryLoadSettingsFor(element, out UnreadableCodeSettings? unreadable);
        if (settings == null)
        {
            _quietHost.ReportUnreadableSettings(element, unreadable!);
        }
        return settings;
    }

    /// <returns>True if the element's code is in its file, written now or already there.</returns>
    public bool GenerateCodeForElement(ElementSave selectedElement, CodeOutputElementSettings elementSettings, CodeOutputProjectSettings codeOutputProjectSettings, bool showPopups,
        bool checkForMissing = true) =>
        _elementFileGenerator.Generate(selectedElement, elementSettings, codeOutputProjectSettings, checkForMissing,
            showPopups ? _popupHost : _quietHost);
}
