#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Gum.Wireframe;
using RenderingLibrary;

namespace Gum.Automation;

/// <summary>Thrown when a driver call or script line cannot do what it was asked.</summary>
public sealed class GumAutomationException : Exception
{
    /// <summary>Creates the exception.</summary>
    public GumAutomationException(string message) : base(message) { }
}

/// <summary>
/// Finds an element by name for automation. The desktop driver (<c>GumDriver</c>) and the web
/// bridge (GumAutomationBridge.cs in the KniGumInCode sample) both use this file, so a name resolves
/// the same way in both.
/// </summary>
public static class GumElementLookup
{
    /// <summary>The modal, popup and main roots of <paramref name="service"/>, topmost first.</summary>
    public static IEnumerable<GraphicalUiElement?> RootsOf(IGumService service) =>
        new GraphicalUiElement?[] { service.ModalRoot, service.PopupRoot, service.Root };

    /// <summary>Resolves <paramref name="path"/> in the roots of <paramref name="service"/>, topmost first.</summary>
    public static GraphicalUiElement? Find(IGumService service, string path) => Find(RootsOf(service), path);

    /// <summary>
    /// Resolves "Name" or a dotted path such as "OptionsComboBox.TextInstance". Each segment is the
    /// shallowest descendant with that name under the previous one, so a name that repeats inside many
    /// components (TextInstance, Background) is reached through its named parent. The first segment
    /// also matches a root by its own name. Returns null when no root has a match.
    /// </summary>
    /// <exception cref="GumAutomationException">
    /// A segment matches several elements at the same shallowest depth.
    /// </exception>
    public static GraphicalUiElement? Find(IEnumerable<GraphicalUiElement?> roots, string path)
    {
        string[] segments = path.Split('.');
        foreach (GraphicalUiElement? root in roots)
        {
            if (root == null)
            {
                continue;
            }
            GraphicalUiElement? current = root.Name == segments[0] ? root : FindShallowest(root, segments[0], path);
            for (int i = 1; i < segments.Length && current != null; i++)
            {
                current = FindShallowest(current, segments[i], path);
            }
            if (current != null)
            {
                return current;
            }
        }
        return null;
    }

    // Breadth-first one depth at a time, so every match at the first depth that has one is seen.
    private static GraphicalUiElement? FindShallowest(GraphicalUiElement parent, string name, string path)
    {
        List<GraphicalUiElement> level = new List<GraphicalUiElement> { parent };
        while (level.Count > 0)
        {
            List<GraphicalUiElement> next = new List<GraphicalUiElement>();
            foreach (GraphicalUiElement element in level)
            {
                foreach (GraphicalUiElement child in element.Children)
                {
                    next.Add(child);
                }
            }
            List<GraphicalUiElement> matches = next.Where(element => element.Name == name).ToList();
            if (matches.Count == 1)
            {
                return matches[0];
            }
            if (matches.Count > 1)
            {
                throw new GumAutomationException(
                    $"'{path}' matches {matches.Count} elements: {string.Join(", ", matches.Select(Describe))}. Use a dotted path.");
            }
            level = next;
        }
        return null;
    }

    private static string Describe(GraphicalUiElement element)
    {
        string fullPath = string.Join(".", element.AncestorsAndSelf().Reverse()
            .Where(ancestor => !string.IsNullOrEmpty(ancestor.Name)).Select(ancestor => ancestor.Name));
        return string.Format(CultureInfo.InvariantCulture, "{0} at ({1}, {2}, {3}x{4})",
            fullPath, element.AbsoluteLeft, element.AbsoluteTop, element.AbsoluteWidth, element.AbsoluteHeight);
    }
}
