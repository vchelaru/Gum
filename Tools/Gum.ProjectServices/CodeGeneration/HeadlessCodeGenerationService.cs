using Gum.DataTypes;
using Gum.Managers;
using System;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// Headless code generation service that writes generated .cs files to disk.
/// The tool's CodeGenerationService runs its batches through this and shares the per-element step.
/// </summary>
public class HeadlessCodeGenerationService : IHeadlessCodeGenerationService
{
    private readonly CodeGenerator _codeGenerator;
    private readonly CodeGenerationFileLocationsService _fileLocationsService;
    private readonly CodeOutputElementSettingsManager _elementSettingsManager;
    private readonly ICodeGenLogger _logger;
    private readonly ICodeFileWriter _fileWriter;
    private readonly ElementCodeFileGenerator _elementFileGenerator;
    private readonly LoggingElementCodeFileHost _elementFileHost;

    /// <summary>Keeps the generated folder's <c>.editorconfig</c> in step with the settings; run at the end of every batch.</summary>
    public GeneratedFolderEditorConfig EditorConfig { get; }

    // fileWriter writes the generated files; null writes each once through DirectCodeFileWriter.
    public HeadlessCodeGenerationService(
        CodeGenerator codeGenerator,
        CustomCodeGenerator customCodeGenerator,
        CodeGenerationFileLocationsService fileLocationsService,
        CodeOutputElementSettingsManager elementSettingsManager,
        ICodeGenLogger logger,
        ICodeFileWriter? fileWriter = null)
    {
        _codeGenerator = codeGenerator;
        _fileLocationsService = fileLocationsService;
        _elementSettingsManager = elementSettingsManager;
        _logger = logger;
        _fileWriter = fileWriter ?? new DirectCodeFileWriter(logger);
        _elementFileGenerator = new ElementCodeFileGenerator(codeGenerator, customCodeGenerator, fileLocationsService, elementSettingsManager);
        _elementFileHost = new LoggingElementCodeFileHost(logger, _fileWriter);
        EditorConfig = new GeneratedFolderEditorConfig(fileLocationsService, logger, _fileWriter);
    }

    /// <inheritdoc/>
    public bool GenerateCodeForElement(ElementSave element, CodeOutputElementSettings elementSettings,
        CodeOutputProjectSettings projectSettings, bool checkForMissing = true) =>
        _elementFileGenerator.Generate(element, elementSettings, projectSettings, checkForMissing, _elementFileHost);

    /// <inheritdoc/>
    public CodeGenerationRunResult GenerateCodeForElements(GumProjectSave project,
        CodeOutputProjectSettings projectSettings, CodeGenerationRunOptions? options = null)
    {
        IReadOnlyList<ElementSave>? subset = options?.Elements;
        IReadOnlyList<ElementSave> elements = subset ??
            project.Screens.Cast<ElementSave>().Concat(project.Components).ToList();

        ElementRunGate gate = new ElementRunGate(options?.Gate);
        List<ElementSave> generated = new List<ElementSave>();
        ObjectFinder.Self.EnableCache();
        try
        {
            // A subset run generates referenced elements that have no code yet; a whole-project run
            // reaches them anyway.
            generated.AddRange(GenerateEach(elements, projectSettings, options, gate, checkForMissing: subset != null));

            if (subset == null)
            {
                GenerateStandardElementsFallbackFile(project, projectSettings);
            }
            else
            {
                generated.AddRange(GenerateDerived(generated, exclude: subset, projectSettings, options, gate));
            }

            EditorConfig.Sync(projectSettings);
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }

        return new CodeGenerationRunResult { GeneratedCount = generated.Count, BlockedCount = gate.BlockedCount };
    }

    /// <inheritdoc/>
    public CodeGenerationRunResult GenerateCodeForDerivedElements(IReadOnlyCollection<ElementSave> elements,
        CodeOutputProjectSettings projectSettings, CodeGenerationRunOptions? options = null)
    {
        ElementRunGate gate = new ElementRunGate(options?.Gate);
        ObjectFinder.Self.EnableCache();
        try
        {
            List<ElementSave> generated = GenerateDerived(elements, exclude: elements, projectSettings, options, gate);
            return new CodeGenerationRunResult { GeneratedCount = generated.Count, BlockedCount = gate.BlockedCount };
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    // checkForMissing is off: only the elements that were asked for bring in what they reference.
    private List<ElementSave> GenerateDerived(IEnumerable<ElementSave> elements, IEnumerable<ElementSave> exclude,
        CodeOutputProjectSettings projectSettings, CodeGenerationRunOptions? options, ElementRunGate gate) =>
        GenerateEach(elements.SelectMany(ObjectFinder.Self.GetElementsInheritingFrom).Distinct().Except(exclude).ToList(),
            projectSettings, options, gate, checkForMissing: false);

    // Returns the elements it generated.
    private List<ElementSave> GenerateEach(IEnumerable<ElementSave> elements, CodeOutputProjectSettings projectSettings,
        CodeGenerationRunOptions? options, ElementRunGate gate, bool checkForMissing)
    {
        LoggingElementCodeFileHost host = new LoggingElementCodeFileHost(_logger, _fileWriter, gate);
        ElementCodeGenerator generateElement = options?.ElementGenerator ??
            ((element, settings, check) => _elementFileGenerator.Generate(element, settings, projectSettings, check, host));
        List<ElementSave> generated = new List<ElementSave>();

        foreach (ElementSave element in elements)
        {
            if (_codeGenerator.IsElementBlockedByEngineProfile(element))
            {
                continue;
            }

            CodeOutputElementSettings? settings = _elementSettingsManager.TryLoadSettingsFor(element, out UnreadableCodeSettings? unreadable);
            if (settings == null)
            {
                host.ReportUnreadableSettings(element, unreadable!);
                continue;
            }
            if (settings.GenerationBehavior == GenerationBehavior.NeverGenerate ||
                (options?.OnlyAutomatic == true && !settings.AutoGenerateOnChange))
            {
                continue;
            }

            if (!gate.Passes(element))
            {
                continue;
            }

            if (generateElement(element, settings, checkForMissing))
            {
                generated.Add(element);
            }
        }

        return generated;
    }

    private bool GenerateStandardElementsFallbackFile(GumProjectSave project, CodeOutputProjectSettings projectSettings)
    {
        string? contents = _codeGenerator.GenerateStandardElementsFallbackCode(project, projectSettings);
        if (contents == null)
        {
            return false;
        }

        var generatedFileName = _fileLocationsService.GetStandardElementsFallbackFileName(projectSettings);
        if (generatedFileName == null)
        {
            return false;
        }

        if (!_fileWriter.TryWrite(generatedFileName.FullPath, contents))
        {
            return false;
        }
        _logger.PrintOutput($"Generated code to {FileManager.RemovePath(generatedFileName.FullPath)}");

        return true;
    }
}
