using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The message shown when a state or category cannot be removed, renamed or moved because behaviors need it.
/// </summary>
public static class BehaviorNeedsMessage
{
    /// <summary>
    /// Builds the refusal message, such as <c>The state "Enabled" cannot be removed because it is needed by the
    /// behavior "SliderBehavior"</c>. Two or more behaviors are listed one per line.
    /// </summary>
    /// <param name="kind">What is refused, such as <c>state</c> or <c>category</c>.</param>
    /// <param name="name">The name of the state or category.</param>
    /// <param name="action">The refused change, such as <c>removed</c> or <c>moved to a different category</c>.</param>
    /// <param name="behaviorNames">The behaviors that need the subject.</param>
    public static string Build(string kind, string name, string action, IEnumerable<string> behaviorNames)
    {
        List<string> names = behaviorNames.ToList();
        string prefix = $"The {kind} \"{name}\" cannot be {action} because it is needed by ";
        return names.Count == 1
            ? prefix + $"the behavior \"{names[0]}\""
            : prefix + "the following behavior(s):" + string.Concat(names.Select(behaviorName => "\n" + behaviorName));
    }
}
