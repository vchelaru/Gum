using System;
using System.Linq;
using System.Text.RegularExpressions;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Rewrites the right side of a reference line inside a component as the equivalent right side on an instance of it:
/// <c>Width</c> becomes <c>@Width</c>. A path into another element stays as it is.
/// </summary>
internal static class InstanceTypeLineTranslator
{
    // Literals, design tokens, element paths and numbers are matched first so nothing inside them is read as a name.
    private static readonly Regex TokenRegex = new Regex(
        @"(?<skip>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|\{[^{}]*\}|(?:global::)?(?:Components|Screens|Standards)/[\w/-]+(?:\.[A-Za-z_]\w*)*|global::[\w.]+|\d[\w.]*)" +
        @"|(?<owner>@?)(?<path>[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)(?!\w)(?!\s*\()", RegexOptions.Compiled);

    private static readonly Regex IdentifierRegex = new Regex(@"^[A-Za-z_]\w*$", RegexOptions.Compiled);

    /// <summary>Returns the right side for the instance's row, or null when it can't be written there.</summary>
    /// <param name="right">The right side as the component's line has it.</param>
    /// <param name="type">The component the line is evaluated in.</param>
    /// <param name="rowOwner">The instance inside <paramref name="type"/> whose line it is; empty for the component's own.</param>
    /// <param name="innerPath">The instances between the outer instance and <paramref name="type"/>, joined by dots; empty for none.</param>
    public static string? Translate(string right, ElementSave type, string rowOwner, string innerPath)
    {
        // A read of the component through its qualified name is a read of its own variable.
        right = Regex.Replace(right, $@"(?<![\w/:])(?:global::)?{Regex.Escape(ElementReference.GetQualifiedName(type, type.Name))}\.(?=[A-Za-z_])", "");
        string prefix = innerPath.Length == 0 ? "@" : "@" + innerPath + ".";
        bool canTranslate = true;
        string translated = TokenRegex.Replace(right, match =>
        {
            if (match.Groups["skip"].Success)
            {
                return match.Value;
            }
            string path = match.Groups["path"].Value;
            if (match.Groups["owner"].Length > 0)
            {
                path = rowOwner.Length == 0 ? path : rowOwner + "." + path;
            }
            else if (path is "true" or "false" or "null")
            {
                return path;
            }
            else if (!IsOwnName(path, type))
            {
                // An enum value or the canvas size reads the same everywhere. A bare name would read the outer element.
                canTranslate &= path.Contains('.');
                return path;
            }
            // Names such as gum-logo can't be written further down a path.
            canTranslate &= (prefix.Substring(1) + path).Split('.', StringSplitOptions.RemoveEmptyEntries).All(name => IdentifierRegex.IsMatch(name));
            return prefix + path;
        });
        return canTranslate ? translated : null;
    }

    private static bool IsOwnName(string path, ElementSave type)
    {
        string first = path.Split('.')[0];
        return first == LiveReferenceNames.ParentName || LiveReferenceNames.IsLiveLayoutName(first) ||
            ElementSaveExtensions.GetReferencableInstanceNames(type).Contains(first) ||
            ObjectFinder.Self.GetRootVariable(first, type) != null ||
            CategoryVariablePropagator.GetDefaultStates(type).Any(state => state.Variables.Any(variable =>
                variable.Name == first || variable.ExposedAsName == first));
    }
}
