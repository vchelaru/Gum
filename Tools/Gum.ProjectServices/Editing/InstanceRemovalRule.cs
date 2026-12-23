using Gum.DataTypes;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>Which instances Delete and Cut can take out: one that a base element defines is only removed there.</summary>
public class InstanceRemovalRule
{
    /// <summary>Why <paramref name="instance"/> cannot be removed, or null when it can.</summary>
    public string? GetWhyCannotRemove(InstanceSave instance) => instance.DefinedByBase
        ? $"The instance \"{instance.Name}\" cannot be deleted because it is defined in a base object."
        : null;

    /// <summary>
    /// Why none of <paramref name="instances"/> can be removed, or null when at least one can or there are none.
    /// </summary>
    public string? GetWhyCannotRemoveAny(IReadOnlyList<InstanceSave> instances)
    {
        if (instances.Count == 0 || instances.Any(item => GetWhyCannotRemove(item) == null))
        {
            return null;
        }
        return instances.Count == 1
            ? GetWhyCannotRemove(instances[0])
            : "All selected instances are defined in a base object, so cannot be deleted";
    }
}
