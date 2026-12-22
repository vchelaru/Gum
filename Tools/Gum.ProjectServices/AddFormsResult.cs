using System.Collections.Generic;

namespace Gum.ProjectServices;

/// <summary>
/// Result of <see cref="IAddFormsToProjectService.AddFormsTo"/>.
/// </summary>
public class AddFormsResult
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }

    public List<string> AddedComponents { get; } = new();
    public List<string> AddedStandards { get; } = new();
    public List<string> AddedBehaviors { get; } = new();
    public List<string> ReplacedBehaviors { get; } = new();

    /// <summary>
    /// Elements implementing a replaced behavior that gained the categories or states it added.
    /// </summary>
    public List<string> ElementsGainingStates { get; } = new();

    /// <summary>
    /// Behaviors that <see cref="AddFormsOptions.OverwriteBehaviors"/> left alone because their reference
    /// links a file through SourcePath.
    /// </summary>
    public List<string> SkippedLinkedBehaviors { get; } = new();
}
