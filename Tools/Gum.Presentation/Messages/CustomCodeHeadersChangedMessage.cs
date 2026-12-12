using Gum.ProjectServices.CodeGeneration;
using System.Collections.Generic;

namespace Gum.Messages;

/// <summary>
/// Sent when a Code tab edit changed a setting that changes what custom code files must declare
/// (root namespace, append folder to namespace, inheritance location, or an element's own Namespace),
/// so their namespace and class header can be rewritten to match (#5855). Never sent for a settings
/// file reloaded from disk.
/// </summary>
public class CustomCodeHeadersChangedMessage
{
    /// <summary>The settings after the edit.</summary>
    public CodeOutputProjectSettings Current { get; }

    /// <summary>What changed, e.g. "Root Namespace from Game to MyGame".</summary>
    public string Description { get; }

    /// <summary>
    /// Filled by the handler with the elements it regenerated after rewriting their custom code, so the
    /// sender does not regenerate them a second time.
    /// </summary>
    public List<string> RegeneratedElementNames { get; } = new List<string>();

    public CustomCodeHeadersChangedMessage(CodeOutputProjectSettings current, string description)
    {
        Current = current;
        Description = description;
    }
}
