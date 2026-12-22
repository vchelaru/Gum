using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Upgrading;

/// <summary>One thing an upgrade changes in a project, and the parts of the project it changes.</summary>
public sealed class ProjectUpgradeWarning
{
    private const int MaxShownNames = 5;

    private readonly string _message;
    private readonly IReadOnlyList<string> _names;

    /// <summary>Creates a warning. <paramref name="message"/> has no closing punctuation when names follow it.</summary>
    public ProjectUpgradeWarning(string message, IEnumerable<string>? names = null)
    {
        _message = message;
        _names = names?.Distinct().ToList() ?? new List<string>();
    }

    /// <summary>The message with the first few names and how many more there are.</summary>
    public string Text => IsShortened
        ? $"{_message}: {string.Join(", ", _names.Take(MaxShownNames))} and {_names.Count - MaxShownNames} more"
        : FullText;

    /// <summary>The message with every name.</summary>
    public string FullText => _names.Count == 0 ? _message : $"{_message}: {string.Join(", ", _names)}";

    /// <summary>Whether <see cref="Text"/> leaves names out.</summary>
    public bool IsShortened => _names.Count > MaxShownNames;
}
