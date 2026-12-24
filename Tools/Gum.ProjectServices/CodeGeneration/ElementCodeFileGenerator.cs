using Gum.DataTypes;
using Gum.Managers;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// The one place an element's generated file and custom stub are produced, for both the tool and gumcli. Everything
/// they do differently goes through <see cref="IElementCodeFileHost"/>.
/// </summary>
internal class ElementCodeFileGenerator
{
    private readonly CodeGenerator _codeGenerator;
    private readonly CustomCodeGenerator _customCodeGenerator;
    private readonly CodeGenerationFileLocationsService _fileLocationsService;
    private readonly CodeOutputElementSettingsManager _elementSettingsManager;

    public ElementCodeFileGenerator(
        CodeGenerator codeGenerator,
        CustomCodeGenerator customCodeGenerator,
        CodeGenerationFileLocationsService fileLocationsService,
        CodeOutputElementSettingsManager elementSettingsManager)
    {
        _codeGenerator = codeGenerator;
        _customCodeGenerator = customCodeGenerator;
        _fileLocationsService = fileLocationsService;
        _elementSettingsManager = elementSettingsManager;
    }

    /// <summary>What is shown when <paramref name="element"/> was skipped because of <paramref name="unreadable"/>.</summary>
    internal static string GetUnreadableSettingsMessage(ElementSave element, UnreadableCodeSettings unreadable) =>
        $"Did not generate code for \"{element.Name}\". {unreadable.Message}";

    /// <param name="checkForMissing">True to also generate referenced elements that have no code file yet.</param>
    /// <returns>True if the element's code is in its files, written now or already there.</returns>
    public bool Generate(ElementSave element, CodeOutputElementSettings elementSettings,
        CodeOutputProjectSettings projectSettings, bool checkForMissing, IElementCodeFileHost host)
    {
        try
        {
            return GenerateFiles(element, elementSettings, projectSettings, checkForMissing, host);
        }
        catch (UnreadableCodeSettingsException exception)
        {
            host.ReportUnreadableSettings(element, exception.Settings);
            return false;
        }
    }

    // The generated text reads the settings of every element it uses, so an unreadable one stops this before any file is written.
    private bool GenerateFiles(ElementSave element, CodeOutputElementSettings elementSettings,
        CodeOutputProjectSettings projectSettings, bool checkForMissing, IElementCodeFileHost host)
    {
        // An element the engine profile does not support is dormant: it gets no code and needs no message.
        if (_codeGenerator.IsElementBlockedByEngineProfile(element))
        {
            return false;
        }

        VisualApi visualApi = _codeGenerator.GetVisualApiForElement(element);
        FilePath? generatedFile = _fileLocationsService.GetGeneratedFileName(element, elementSettings, projectSettings, visualApi);
        bool hasCodeProjectRoot = !string.IsNullOrEmpty(projectSettings.CodeProjectRoot);
        if (generatedFile == null || !hasCodeProjectRoot)
        {
            host.ReportNoFileLocation(element, hasFileName: generatedFile != null, hasCodeProjectRoot);
            return false;
        }

        if (!host.CanGenerate(element, projectSettings))
        {
            return false;
        }

        if (checkForMissing)
        {
            GenerateMissingReferencedElements(element, projectSettings, visualApi, host);
        }

        string contents = _codeGenerator.GetGeneratedFileText(element, elementSettings, projectSettings);
        bool isUnchanged = GeneratedCodeText.IsAlreadyIn(generatedFile.FullPath, contents);
        if (!isUnchanged && !host.TryWriteGeneratedFile(generatedFile, contents))
        {
            return false;
        }
        host.OnGeneratedFileReady(generatedFile, isUnchanged);

        // The custom file is the user's once it exists.
        FilePath customFile = _fileLocationsService.GetCustomCodeFileName(element, elementSettings, projectSettings, visualApi)!;
        if (!System.IO.File.Exists(customFile.FullPath) &&
            !host.TryWriteCustomFile(customFile, _customCodeGenerator.GetCustomCodeForElement(element, elementSettings, projectSettings)))
        {
            return false;
        }

        host.OnCompleted(generatedFile, isUnchanged, projectSettings);
        return true;
    }

    private void GenerateMissingReferencedElements(ElementSave element, CodeOutputProjectSettings projectSettings,
        VisualApi visualApi, IElementCodeFileHost host)
    {
        List<ElementSave> missing = ObjectFinder.Self.GetElementsReferencedByThis(element)
            .OfType<ElementSave>()
            .Where(item => item is not StandardElementSave &&
                !_codeGenerator.IsElementBlockedByEngineProfile(item) &&
                IsMissing(item, projectSettings, visualApi))
            .ToList();

        if (missing.Count == 0 || !host.ShouldGenerateMissing(missing))
        {
            return;
        }

        foreach (ElementSave item in missing)
        {
            Generate(item, _elementSettingsManager.LoadOrCreateSettingsFor(item), projectSettings,
                checkForMissing: false, host.MissingElementHost);
        }
    }

    // An element set to never generate has code written by hand, so no file of Gum's is missing. With unreadable
    // settings it is unknown where its file belongs.
    private bool IsMissing(ElementSave element, CodeOutputProjectSettings projectSettings, VisualApi visualApi)
    {
        CodeOutputElementSettings? settings = _elementSettingsManager.TryLoadSettingsFor(element, out _);
        return settings != null && settings.GenerationBehavior != GenerationBehavior.NeverGenerate &&
            _fileLocationsService.GetGeneratedFileName(element, settings, projectSettings, visualApi)?.Exists() == false;
    }
}
