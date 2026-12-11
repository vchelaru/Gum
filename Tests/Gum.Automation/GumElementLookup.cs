#nullable enable
using System.Collections.Generic;
using Gum.Wireframe;
using RenderingLibrary;

namespace Gum.Automation;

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
    public static GraphicalUiElement? Find(IEnumerable<GraphicalUiElement?> roots, string path)
    {
        string[] segments = path.Split('.');
        foreach (GraphicalUiElement? root in roots)
        {
            if (root == null)
            {
                continue;
            }
            GraphicalUiElement? current = root.Name == segments[0] ? root : root.FindByName(segments[0]);
            for (int i = 1; i < segments.Length && current != null; i++)
            {
                current = current.FindByName(segments[i]);
            }
            if (current != null)
            {
                return current;
            }
        }
        return null;
    }
}
