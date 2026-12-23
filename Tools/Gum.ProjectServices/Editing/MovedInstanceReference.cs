using System.Collections.Generic;
using System.Linq;

namespace Gum.Logic;

/// <summary>
/// A reference to or from <see cref="MovedInstanceName"/> that was dropped because Create Component moved that
/// instance. <see cref="KeptValue"/> is the stored value the dropped line leaves in place, such as
/// <c>Caption.X = 5</c>, or null when nothing takes its place.
/// </summary>
public record MovedInstanceReference(string MovedInstanceName, string Description, string? KeptValue = null)
{
    /// <summary>
    /// What to tell the user about the references dropped when their instances moved into
    /// <paramref name="componentName"/>, one string per line of text. Empty when none were.
    /// </summary>
    public static IReadOnlyList<string> Describe(IReadOnlyCollection<MovedInstanceReference> dropped, string componentName)
    {
        List<string> lines = new List<string>();
        if (dropped.Count > 0)
        {
            string movedNames = string.Join(", ", dropped.Select(item => item.MovedInstanceName).Distinct());
            lines.Add($"{movedNames} moved into \"{componentName}\", so these references were dropped:");
            lines.AddRange(dropped.Select(item => $"  {item.Description}{(item.KeptValue == null ? "" : $", kept {item.KeptValue}")}"));
        }
        return lines;
    }
}
