using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// Finds an element's own class in its custom code file, which can also hold other partial classes. Everything that
/// reads or edits the element's class goes through here, so all of it works on the same declarations.
/// </summary>
internal static class CustomCodeClassLocator
{
    /// <summary>The result of <see cref="Find"/>.</summary>
    /// <param name="Declarations">The position of every declaration of the class; empty when it was not found.</param>
    /// <param name="IsAmbiguous">Whether the file has classes, but none that is clearly the element's.</param>
    public sealed record Location(IReadOnlyList<int> Declarations, bool IsAmbiguous);

    /// <summary>
    /// Finds the top-level class with the first of <paramref name="names"/> that the file has. If classes in several
    /// namespaces have that name, the first of <paramref name="namespaces"/> decides, then not being generic. If none has
    /// any of the names, the file's only class is used, since the user may have renamed it.
    /// </summary>
    public static Location Find(string contents, IEnumerable<string> names, IReadOnlyList<string> namespaces)
    {
        List<Candidate> classes = CustomCodeNamespace.GetPartialClasses(contents)
            .Select((item, position) => (item, position))
            .Where(pair => pair.item.IsTopLevel)
            .GroupBy(pair => (pair.item.Name, pair.item.Namespace, CustomCodeClassHeader.At(contents, pair.position).IsGeneric),
                pair => pair.position)
            .Select(group => new Candidate(group.Key.Name, group.Key.Namespace, group.Key.IsGeneric, group.ToList()))
            .ToList();

        List<Candidate> matches = names.Select(name => classes.Where(item => item.Name == name.TrimStart('@')).ToList())
            .FirstOrDefault(found => found.Count > 0) ?? classes;
        if (matches.Count > 1 && matches != classes)
        {
            matches = namespaces.Select(name => matches.Where(item => item.Namespace == name).ToList())
                .FirstOrDefault(found => found.Count > 0) ?? matches;
            if (matches.Count(item => !item.IsGeneric) == 1 && matches.All(item => item.Namespace == matches[0].Namespace))
            {
                matches = matches.Where(item => !item.IsGeneric).ToList();
            }
        }

        return matches.Count == 1
            ? new Location(matches[0].Positions, IsAmbiguous: false)
            : new Location(new List<int>(), IsAmbiguous: matches.Count > 1);
    }

    private sealed record Candidate(string Name, string Namespace, bool IsGeneric, IReadOnlyList<int> Positions);
}
