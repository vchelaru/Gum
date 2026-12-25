using Gum.DataTypes;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// gumcli's side of generating one element: every message goes to the logger, nothing is asked, and a file that
/// cannot be written is reported by the writer. Element errors are the run's gate to find and report.
/// </summary>
internal class LoggingElementCodeFileHost : IElementCodeFileHost
{
    private readonly ICodeGenLogger _logger;
    private readonly ICodeFileWriter _fileWriter;
    private readonly ElementRunGate? _gate;

    public LoggingElementCodeFileHost(ICodeGenLogger logger, ICodeFileWriter fileWriter, ElementRunGate? gate = null)
    {
        _logger = logger;
        _fileWriter = fileWriter;
        _gate = gate;
    }

    public IElementCodeFileHost MissingElementHost => this;

    public void ReportNoFileLocation(ElementSave element, bool hasFileName, bool hasCodeProjectRoot) => _logger.PrintError(hasFileName
        ? "Code project root must be specified before generating code"
        : $"Generated file name could not be determined for \"{element.Name}\"");

    public void ReportUnreadableSettings(ElementSave element, UnreadableCodeSettings unreadable) =>
        _logger.PrintError(ElementCodeFileGenerator.GetUnreadableSettingsMessage(element, unreadable));

    public bool CanGenerate(ElementSave element, CodeOutputProjectSettings projectSettings) => _gate?.Passes(element) ?? true;

    public bool ShouldGenerateMissing(IReadOnlyList<ElementSave> missing)
    {
        _logger.PrintOutput($"Generating missing referenced elements: {string.Join(", ", missing.Select(item => item.Name))}");
        return true;
    }

    public bool TryWriteGeneratedFile(FilePath file, string contents) => _fileWriter.TryWrite(file.FullPath, contents);

    public void OnGeneratedFileReady(FilePath file, bool wasUnchanged)
    {
        string name = FileManager.RemovePath(file.FullPath);
        _logger.PrintOutput(wasUnchanged ? $"{name} is already up to date" : $"Generated code to {name}");
    }

    public bool TryWriteCustomFile(FilePath file, string contents) => _fileWriter.TryWrite(file.FullPath, contents);

    // The run marks the generated folder once, at its end.
    public void OnCompleted(FilePath generatedFile, bool wasUnchanged, CodeOutputProjectSettings projectSettings)
    {
    }
}
