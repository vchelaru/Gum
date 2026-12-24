using CodeOutputPlugin.Manager;
using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;

namespace OrphanCodeFilePlugin;

/// <summary>Regenerates one element's code files.</summary>
public interface IElementCodeRegenerator
{
    /// <summary>Regenerates <paramref name="elementName"/>'s code without prompting; does nothing if the project has no such element.</summary>
    void Regenerate(string elementName, CodeOutputProjectSettings projectSettings);
}

/// <inheritdoc cref="IElementCodeRegenerator"/>
public class ElementCodeRegenerator : IElementCodeRegenerator
{
    private readonly CodeGenerationService _codeGenerationService;

    public ElementCodeRegenerator(CodeGenerationService codeGenerationService)
    {
        _codeGenerationService = codeGenerationService;
    }

    /// <inheritdoc/>
    public void Regenerate(string elementName, CodeOutputProjectSettings projectSettings)
    {
        ElementSave? element = ObjectFinder.Self.GetElementSave(elementName);
        if (element != null && _codeGenerationService.LoadSettingsToGenerate(element) is { } settings)
        {
            _codeGenerationService.GenerateCodeForElement(element, settings, projectSettings, showPopups: false);
        }
    }
}
