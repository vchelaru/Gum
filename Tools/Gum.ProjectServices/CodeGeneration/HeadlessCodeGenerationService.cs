using Gum.DataTypes;
using Gum.Managers;
using System;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// Headless code generation service that writes generated .cs files to disk.
/// This is the CLI/headless equivalent of the tool's CodeGenerationService.
/// </summary>
public class HeadlessCodeGenerationService : IHeadlessCodeGenerationService
{
    private readonly CodeGenerator _codeGenerator;
    private readonly CustomCodeGenerator _customCodeGenerator;
    private readonly CodeGenerationFileLocationsService _fileLocationsService;
    private readonly CodeOutputElementSettingsManager _elementSettingsManager;
    private readonly ICodeGenLogger _logger;
    private readonly ICodeFileWriter _fileWriter;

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
        _customCodeGenerator = customCodeGenerator;
        _fileLocationsService = fileLocationsService;
        _elementSettingsManager = elementSettingsManager;
        _logger = logger;
        _fileWriter = fileWriter ?? new DirectCodeFileWriter(logger);
        EditorConfig = new GeneratedFolderEditorConfig(fileLocationsService, logger, _fileWriter);
    }

    /// <inheritdoc/>
    public bool GenerateCodeForElement(ElementSave element, CodeOutputElementSettings elementSettings,
        CodeOutputProjectSettings projectSettings, bool checkForMissing = true)
    {
        // An element the engine profile does not support is dormant: it gets no code.
        if (_codeGenerator.IsElementBlockedByEngineProfile(element))
        {
            return false;
        }

        var visualApi = _codeGenerator.GetVisualApiForElement(element);
        var generatedFileName = _fileLocationsService.GetGeneratedFileName(
            element, elementSettings, projectSettings, visualApi);

        if (generatedFileName == null)
        {
            _logger.PrintError($"Generated file name could not be determined for \"{element.Name}\"");
            return false;
        }

        if (string.IsNullOrEmpty(projectSettings.CodeProjectRoot))
        {
            _logger.PrintError("Code project root must be specified before generating code");
            return false;
        }

        // Check for missing referenced elements and generate them
        if (checkForMissing)
        {
            GenerateMissingReferencedElements(element, projectSettings, visualApi);
        }

        // Generate the main code
        string contents = _codeGenerator.GetGeneratedFileText(element, elementSettings, projectSettings);

        if (GeneratedCodeText.IsAlreadyIn(generatedFileName.FullPath, contents))
        {
            _logger.PrintOutput($"{FileManager.RemovePath(generatedFileName.FullPath)} is already up to date");
        }
        else if (_fileWriter.TryWrite(generatedFileName.FullPath, contents))
        {
            _logger.PrintOutput($"Generated code to {FileManager.RemovePath(generatedFileName.FullPath)}");
        }
        else
        {
            return false;
        }

        // Write custom code file if it doesn't exist
        string customCodeFileName = _fileLocationsService.GetCustomCodeFileName(
            element, elementSettings, projectSettings, visualApi)!.FullPath;
        if (!System.IO.File.Exists(customCodeFileName))
        {
            var customCodeContents = _customCodeGenerator.GetCustomCodeForElement(
                element, elementSettings, projectSettings);
            return _fileWriter.TryWrite(customCodeFileName, customCodeContents);
        }

        return true;
    }

    /// <inheritdoc/>
    public CodeGenerationRunResult GenerateCodeForElements(GumProjectSave project,
        CodeOutputProjectSettings projectSettings, CodeGenerationRunOptions? options = null)
    {
        IReadOnlyList<ElementSave>? subset = options?.Elements;
        IReadOnlyList<ElementSave> elements = subset ??
            project.Screens.Cast<ElementSave>().Concat(project.Components).ToList();

        CodeGenerationRunResult result;
        ObjectFinder.Self.EnableCache();
        try
        {
            List<ElementSave> generated = new List<ElementSave>();
            // A subset run generates referenced elements that have no code yet; a whole-project run
            // reaches them anyway.
            result = GenerateEach(elements, projectSettings, options, checkForMissing: subset != null, generated);

            if (subset == null)
            {
                GenerateStandardElementsFallbackFile(project, projectSettings);
            }
            else
            {
                CodeGenerationRunResult derived = GenerateDerived(generated, exclude: subset, projectSettings, options);
                result = new CodeGenerationRunResult
                {
                    GeneratedCount = result.GeneratedCount + derived.GeneratedCount,
                    BlockedCount = result.BlockedCount + derived.BlockedCount
                };
            }

            EditorConfig.Sync(projectSettings);
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }

        return result;
    }

    /// <inheritdoc/>
    public CodeGenerationRunResult GenerateCodeForDerivedElements(IReadOnlyCollection<ElementSave> elements,
        CodeOutputProjectSettings projectSettings, CodeGenerationRunOptions? options = null)
    {
        ObjectFinder.Self.EnableCache();
        try
        {
            return GenerateDerived(elements, exclude: elements, projectSettings, options);
        }
        finally
        {
            ObjectFinder.Self.DisableCache();
        }
    }

    // checkForMissing is off: it would write files for elements in between that are set to never generate.
    private CodeGenerationRunResult GenerateDerived(IEnumerable<ElementSave> elements, IEnumerable<ElementSave> exclude,
        CodeOutputProjectSettings projectSettings, CodeGenerationRunOptions? options) =>
        GenerateEach(elements.SelectMany(ObjectFinder.Self.GetElementsInheritingFrom).Distinct().Except(exclude).ToList(),
            projectSettings, options, checkForMissing: false, generated: new List<ElementSave>());

    // Adds the elements it generated to generated.
    private CodeGenerationRunResult GenerateEach(IEnumerable<ElementSave> elements, CodeOutputProjectSettings projectSettings,
        CodeGenerationRunOptions? options, bool checkForMissing, List<ElementSave> generated)
    {
        ElementCodeGenerator generateElement = options?.ElementGenerator ??
            ((element, settings, check) => GenerateCodeForElement(element, settings, projectSettings, check));

        int blockedCount = 0;

        foreach (ElementSave element in elements)
        {
            if (_codeGenerator.IsElementBlockedByEngineProfile(element))
            {
                continue;
            }

            CodeOutputElementSettings settings = _elementSettingsManager.LoadOrCreateSettingsFor(element);
            if (settings.GenerationBehavior == GenerationBehavior.NeverGenerate ||
                (options?.OnlyAutomatic == true && !settings.AutoGenerateOnChange))
            {
                continue;
            }

            if (options?.Gate != null && !options.Gate(element))
            {
                blockedCount++;
                continue;
            }

            if (generateElement(element, settings, checkForMissing))
            {
                generated.Add(element);
            }
        }

        return new CodeGenerationRunResult { GeneratedCount = generated.Count, BlockedCount = blockedCount };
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

    private void GenerateMissingReferencedElements(ElementSave element,
        CodeOutputProjectSettings projectSettings, VisualApi visualApi)
    {
        var elementReferences = ObjectFinder.Self.GetElementsReferencedByThis(element);
        var elementsWithMissingCodeGen = elementReferences
            .OfType<ElementSave>()
            .Where(item =>
            {
                if (item is StandardElementSave || _codeGenerator.IsElementBlockedByEngineProfile(item))
                {
                    return false;
                }
                else
                {
                    var settings = _elementSettingsManager.LoadOrCreateSettingsFor(item);
                    var genFileName = _fileLocationsService.GetGeneratedFileName(
                        item, settings, projectSettings, visualApi);
                    return genFileName?.Exists() == false;
                }
            })
            .ToList();

        if (elementsWithMissingCodeGen.Count > 0)
        {
            var missingNames = elementsWithMissingCodeGen.Select(item => item.Name).ToList();
            _logger.PrintOutput($"Generating missing referenced elements: {string.Join(", ", missingNames)}");

            foreach (var missingElement in elementsWithMissingCodeGen)
            {
                var settings = _elementSettingsManager.LoadOrCreateSettingsFor(missingElement);
                GenerateCodeForElement(missingElement, settings, projectSettings, checkForMissing: false);
            }
        }
    }
}
