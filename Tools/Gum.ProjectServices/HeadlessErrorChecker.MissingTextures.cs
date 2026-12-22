using Gum.DataTypes;
using Gum.Managers;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices;

// A visible Sprite or NineSlice with no texture draws nothing (#8957).
public partial class HeadlessErrorChecker
{
    #region GUM0050 — Visible Sprite or NineSlice with no texture

    /// <summary>
    /// Whether GUM0050 is reported. Off by default: assigning a texture in code is a normal pattern, so the tool's
    /// Errors tab and <c>gumcli edit</c> never report it. <c>gumcli check --warn-missing-textures</c> turns it on.
    /// </summary>
    public bool ReportsMissingTextures { get; init; }

    // Values resolve through the default state, base elements and the instance's type, so a texture set on a
    // component that derives from Sprite counts. Standards are never reported: they are not components and have no instances.
    private List<ErrorResult> GetMissingTextureErrorsFor(ElementSave element)
    {
        List<ErrorResult> errors = new List<ErrorResult>();
        if (!ReportsMissingTextures || element.DefaultState == null)
        {
            return errors;
        }

        if (element is ComponentSave && GetTypeDrawnWithoutTexture(element, new List<InstanceSave>()) is { } ownType)
        {
            errors.Add(Error(element, "GUM0050",
                $"{element.Name} is a visible {ownType} with no Source File, so it draws nothing.",
                new MissingTextureDetails { StandardType = ownType },
                ErrorSeverity.Warning));
        }

        AddMissingTextureErrorsForInstances(element, element, new List<InstanceSave>(), errors);

        return errors;
    }

    // Walks the instances of container, which path leads to from element, and the instances inside their components.
    private static void AddMissingTextureErrorsForInstances(ElementSave element, ElementSave container,
        List<InstanceSave> path, List<ErrorResult> errors)
    {
        foreach (InstanceSave instance in container.Instances)
        {
            path.Add(instance);

            if (GetTypeDrawnWithoutTexture(element, path) is { } standardType && !IsReportedOnInnerOrBaseElement(element, path))
            {
                string instanceName = string.Join(".", path.Select(item => item.Name));
                errors.Add(Error(element, "GUM0050",
                    $"\"{element.Name}\"'s \"{instanceName}\" is a visible {standardType} with no Source File, so it draws nothing.",
                    new MissingTextureDetails { InstanceName = instanceName, StandardType = standardType },
                    ErrorSeverity.Warning));
            }

            // A component that contains itself is GUM0018; stopping at a type already on the path ends the walk.
            ElementSave? type = ObjectFinder.Self.GetElementSave(instance);
            if (type != null && type != element
                && !path.Take(path.Count - 1).Any(item => ObjectFinder.Self.GetElementSave(item) == type))
            {
                AddMissingTextureErrorsForInstances(element, type, path, errors);
            }

            path.RemoveAt(path.Count - 1);
        }
    }

    // One missing texture is reported once, on the element that causes it: not again on each element that
    // contains or derives from that one.
    private static bool IsReportedOnInnerOrBaseElement(ElementSave element, List<InstanceSave> path)
    {
        if (path.Count > 1 && ObjectFinder.Self.GetElementSave(path[0]) is { } type
            && GetTypeDrawnWithoutTexture(type, path.Skip(1).ToList()) != null)
        {
            return true;
        }

        return path[0].DefinedByBase
            && ObjectFinder.Self.GetBaseElement(element) is { } baseElement
            && GetTypeDrawnWithoutTexture(baseElement, path) != null;
    }

    /// <summary>
    /// <c>Sprite</c> or <c>NineSlice</c> when the instance <paramref name="path"/> leads to from
    /// <paramref name="element"/> (the element itself for an empty path) is one, is visible, as is every
    /// instance it sits in, and has no texture. Otherwise null.
    /// </summary>
    private static string? GetTypeDrawnWithoutTexture(ElementSave element, List<InstanceSave> path)
    {
        string? standardType = GetTexturedStandardType(path.Count == 0
            ? ObjectFinder.Self.GetRootStandardElementSave(element)
            : ObjectFinder.Self.GetRootStandardElementSave(path[^1]));
        if (standardType == null || NestedInstanceValueResolver.Create(element, path) is not { } values)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(values.GetValue("SourceFile") as string))
        {
            return null;
        }
        // A Sprite showing another element's render target ignores Source File.
        if (standardType == "Sprite" && !string.IsNullOrEmpty(values.GetValue("RenderTargetTextureSource") as string))
        {
            return null;
        }
        if (values.GetValue("Visible") is false)
        {
            return null;
        }
        for (int length = 1; length < path.Count; length++)
        {
            if (NestedInstanceValueResolver.Create(element, path.Take(length).ToList())?.GetValue("Visible") is false)
            {
                return null;
            }
        }
        return standardType;
    }

    private static string? GetTexturedStandardType(StandardElementSave? standard) =>
        standard?.Name is "Sprite" or "NineSlice" ? standard.Name : null;

    #endregion
}
