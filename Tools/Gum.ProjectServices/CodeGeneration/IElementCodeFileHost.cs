using Gum.DataTypes;
using System.Collections.Generic;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// What differs between the tool and gumcli while <see cref="ElementCodeFileGenerator"/> writes one element's files:
/// how each reports, asks, and writes to disk.
/// </summary>
internal interface IElementCodeFileHost
{
    /// <summary>The host for referenced elements that are generated because they had no code file yet.</summary>
    IElementCodeFileHost MissingElementHost { get; }

    /// <summary>Reports that nothing can be generated because no Code Project Root, or no file name, is known.</summary>
    void ReportNoFileLocation(ElementSave element, bool hasFileName, bool hasCodeProjectRoot);

    /// <summary>
    /// Reports that <paramref name="element"/> was not generated because its own .codsj, or that of an element its
    /// code uses, cannot be read.
    /// </summary>
    void ReportUnreadableSettings(ElementSave element, UnreadableCodeSettings unreadable);

    /// <summary>False, after reporting why, when the element cannot become valid code.</summary>
    bool CanGenerate(ElementSave element, CodeOutputProjectSettings projectSettings);

    /// <summary>Whether to also generate <paramref name="missing"/>, the referenced elements that have no code file.</summary>
    bool ShouldGenerateMissing(IReadOnlyList<ElementSave> missing);

    /// <summary>Writes the generated file, creating its folder. False when it could not and the failure was reported.</summary>
    bool TryWriteGeneratedFile(FilePath file, string contents);

    /// <summary>Called once the generated file is up to date, before the custom file is looked at.</summary>
    void OnGeneratedFileReady(FilePath file, bool wasUnchanged);

    /// <summary>Writes the custom file's stub, creating its folder. False when it could not and the failure was reported.</summary>
    bool TryWriteCustomFile(FilePath file, string contents);

    /// <summary>Called when both files are in place.</summary>
    void OnCompleted(FilePath generatedFile, bool wasUnchanged, CodeOutputProjectSettings projectSettings);
}
