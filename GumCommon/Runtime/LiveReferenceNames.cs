using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.Wireframe;
using System;
using System.Collections.Generic;

namespace GumRuntime;

/// <summary>
/// Resolves the names a variable reference reads from the running game rather than from authored data:
/// the Absolute* values of a laid-out element, <c>Index</c>, the canvas size and the current language.
/// Both the plain lookup (no Gum.Expressions) and Gum.Expressions' evaluator read them through here.
/// </summary>
internal static class LiveReferenceNames
{
    internal const string SiblingIndexName = "Index";

    internal const string LocalizationCurrentLanguagePath = "global::Localization.CurrentLanguage";

    /// <summary>
    /// Whether <paramref name="name"/> is read from the live layout rather than authored data: <c>Index</c>,
    /// one of the Absolute* names, or <c>CanvasWidth</c>/<c>CanvasHeight</c>.
    /// </summary>
    internal static bool IsLiveLayoutName(string name) =>
        name == SiblingIndexName || TryGetAbsoluteSelector(name, 0, out _)
        || name == "CanvasWidth" || name == "CanvasHeight";

    /// <summary>
    /// Whether <paramref name="path"/> is a name this class resolves: an Absolute* or <c>Index</c> path, the canvas
    /// size or the current language. Such a name is not a variable, so a reference reading one that has no value
    /// writes nothing.
    /// </summary>
    internal static bool IsLiveName(string path)
    {
        int nameStart = path.LastIndexOf('.') + 1;
        return TryGetAbsoluteSelector(path, nameStart, out _)
            || IsSiblingIndexPath(path)
            || path == VariableReferenceGraph.CanvasWidthReadName || path == VariableReferenceGraph.CanvasHeightReadName
            || path == LocalizationCurrentLanguagePath
            || IsTexturePath(path, out _, out _);
    }

    // Whether path is Index or ends in .Index, compared in place.
    internal static bool IsSiblingIndexPath(string path)
    {
        int nameStart = path.LastIndexOf('.') + 1;
        return path.Length - nameStart == SiblingIndexName.Length
            && string.CompareOrdinal(path, nameStart, SiblingIndexName, 0, SiblingIndexName.Length) == 0;
    }

    /// <summary>
    /// Resolves <paramref name="path"/> (<c>AbsoluteWidth</c> or <c>Source.AbsoluteWidth</c>) against
    /// <paramref name="liveRoot"/> when its last segment is an Absolute* name. Everything before the last dot is
    /// an instance of <paramref name="liveRoot"/>'s own element; no dot means <paramref name="liveRoot"/> itself.
    /// False when the path is not an Absolute* name or its instance cannot be found.
    /// </summary>
    internal static bool TryResolveAbsoluteValue(GraphicalUiElement? liveRoot, string path, out object? value)
    {
        value = null;
        if (liveRoot == null || !TryGetAbsoluteSelector(path, path.LastIndexOf('.') + 1, out var selector))
        {
            return false;
        }

        var target = FindLiveTarget(liveRoot, path);
        if (target == null)
        {
            return false;
        }

        value = selector(target);
        return true;
    }

    internal const string TextureName = "Texture";

    /// <summary>
    /// Whether <paramref name="path"/> is <c>Texture.Member</c> or <c>Instance.Texture.Member</c>, the object path
    /// <see cref="TryResolveTextureValue"/> reads. <paramref name="ownerLength"/> is the length of the instance part
    /// (0 for none) and <paramref name="memberStart"/> where the member begins.
    /// </summary>
    internal static bool IsTexturePath(string path, out int ownerLength, out int memberStart)
    {
        ownerLength = 0;
        memberStart = 0;
        int memberDot = path.LastIndexOf('.');
        if (memberDot <= 0 || memberDot == path.Length - 1)
        {
            return false;
        }
        int textureStart = path.LastIndexOf('.', memberDot - 1) + 1;
        if (memberDot - textureStart != TextureName.Length
            || string.CompareOrdinal(path, textureStart, TextureName, 0, TextureName.Length) != 0)
        {
            return false;
        }
        ownerLength = textureStart == 0 ? 0 : textureStart - 1;
        memberStart = memberDot + 1;
        return true;
    }

    /// <summary>
    /// Whether <paramref name="path"/> reads the texture of a Sprite or NineSlice in <paramref name="element"/>'s saved
    /// data (<c>Spr.Texture.Width</c>, or <c>Texture.Width</c> when <paramref name="element"/> is one), without a live tree.
    /// </summary>
    internal static bool IsSavedTextureRead(ElementSave element, string path)
    {
        if (!IsTexturePath(path, out int ownerLength, out int memberStart))
        {
            return false;
        }
        string member = path.Substring(memberStart);
        if (member != "Width" && member != "Height" && member != "Name")
        {
            return false;
        }
        StandardElementSave? standard;
        if (ownerLength == 0)
        {
            standard = ObjectFinder.Self.GetRootStandardElementSave(element);
        }
        else
        {
            string instanceName = path.Substring(0, ownerLength);
            InstanceSave? instance = null;
            for (ElementSave? inChain = element; inChain != null && instance == null;
                inChain = string.IsNullOrEmpty(inChain.BaseType) ? null : ObjectFinder.Self.GetElementSave(inChain.BaseType))
            {
                instance = inChain.GetInstance(instanceName);
                if (inChain is StandardElementSave)
                {
                    break;
                }
            }
            standard = instance == null ? null : ObjectFinder.Self.GetRootStandardElementSave(instance);
        }
        return standard?.Name is "Sprite" or "NineSlice";
    }

    /// <summary>
    /// Resolves <c>Texture.Width</c>, <c>Texture.Height</c> and <c>Texture.Name</c> (optionally after an instance name)
    /// to the texture a Sprite or NineSlice shows, read from <paramref name="liveRoot"/>'s live tree. False for any other
    /// path and for an owner that is not a Sprite or NineSlice (a component's own <c>Texture</c> variable is a
    /// variable). With no texture loaded it is true with a null value.
    /// </summary>
    internal static bool TryResolveTextureValue(GraphicalUiElement? liveRoot, StateSave state, string path, out object? value)
    {
        if (TryResolveTextureValue(liveRoot, path, out value))
        {
            return true;
        }
        // Nothing displayed: a texture read of a saved Sprite or NineSlice has no value, and is never read as anything else.
        return state.ParentContainer is { } element && IsSavedTextureRead(element, path);
    }

    internal static bool TryResolveTextureValue(GraphicalUiElement? liveRoot, string path, out object? value)
    {
        value = null;
        if (liveRoot == null || !IsTexturePath(path, out int ownerLength, out int memberStart))
        {
            return false;
        }
        GraphicalUiElement? owner = ownerLength == 0 ? liveRoot : liveRoot.GetGraphicalUiElementByName(path.Substring(0, ownerLength));
        if (owner?.RenderableComponent is not RenderingLibrary.Graphics.ITextureCoordinate)
        {
            return false;
        }
        // True with no value when nothing is loaded, so the path is never read as an instance name (Texture.Name).
#if !FRB
        // The FlatRedBall build does not compile the texture reader.
        owner.TryReadTextureMember(path.Substring(memberStart), out value);
#endif
        return true;
    }

    internal const string ParentName = "Parent";

    /// <summary>
    /// Resolves a bare <c>Parent.Member</c>: <paramref name="liveRoot"/>'s own parent, which is the element that lays it
    /// out (<see cref="GraphicalUiElement.EffectiveParentGue"/>). With no parent, or no live element, the parent is the
    /// canvas, as layout treats it: its size is the canvas size, its position 0 and its name empty. False for any other
    /// path, and for a member the parent does not have.
    /// </summary>
    internal static bool TryResolveParentValue(GraphicalUiElement? liveRoot, string path, out object? value)
    {
        value = null;
        if (path.Length <= ParentName.Length + 1 || path[ParentName.Length] != '.'
            || string.CompareOrdinal(path, 0, ParentName, 0, ParentName.Length) != 0
            || path.IndexOf('.', ParentName.Length + 1) >= 0)
        {
            return false;
        }

        string member = path.Substring(ParentName.Length + 1);
        GraphicalUiElement? parent = liveRoot?.EffectiveParentGue;
        if (member == "Name")
        {
            value = parent?.Name ?? string.Empty;
            return true;
        }
        if (parent == null)
        {
            return TryGetCanvasMember(member, out value);
        }
        if (TryGetAbsoluteSelector(member, 0, out var selector))
        {
            value = selector(parent);
            return true;
        }
#if FRB
        // The FlatRedBall build does not compile the property reader.
        return false;
#else
        return parent.TryGetPropertyExact(member, out value) && value != null;
#endif
    }

    // The canvas read as a parent: the size layout gives a parentless element, at the origin.
    private static bool TryGetCanvasMember(string member, out object? value)
    {
        switch (member)
        {
            case "Width":
            case "AbsoluteWidth":
            case "AbsoluteRight":
                value = GraphicalUiElement.CanvasWidth;
                return true;
            case "Height":
            case "AbsoluteHeight":
            case "AbsoluteBottom":
                value = GraphicalUiElement.CanvasHeight;
                return true;
            case "X":
            case "Y":
            case "AbsoluteX":
            case "AbsoluteY":
            case "AbsoluteLeft":
            case "AbsoluteTop":
                value = 0f;
                return true;
            default:
                value = null;
                return false;
        }
    }

    /// <summary>
    /// Resolves <c>Instance.Name</c> to the instance's name when the path before <c>.Name</c> names an instance of the
    /// element that owns <paramref name="state"/> (or a part inside one, such as <c>Slot.InnerPanel</c>).
    /// </summary>
    internal static bool TryResolveInstanceName(StateSave state, string path, out object? value)
    {
        value = null;
        const string suffix = ".Name";
        if (!path.EndsWith(suffix, StringComparison.Ordinal) || state.ParentContainer is not { } element)
        {
            return false;
        }

        string instancePath = path.Substring(0, path.Length - suffix.Length);
        int firstDot = instancePath.IndexOf('.');
        string first = firstDot < 0 ? instancePath : instancePath.Substring(0, firstDot);
        foreach (string name in ElementSaveExtensions.GetReferencableInstanceNames(element))
        {
            if (name == first)
            {
                value = instancePath.Substring(instancePath.LastIndexOf('.') + 1);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Resolves <c>GraphicalUiElement.CanvasWidth</c> and <c>GraphicalUiElement.CanvasHeight</c>, the canvas size
    /// game code reads by the same names. It needs no displayed element.
    /// </summary>
    internal static bool TryResolveCanvasValue(string path, out object? value)
    {
        if (path == VariableReferenceGraph.CanvasWidthReadName)
        {
            value = GraphicalUiElement.CanvasWidth;
            return true;
        }
        if (path == VariableReferenceGraph.CanvasHeightReadName)
        {
            value = GraphicalUiElement.CanvasHeight;
            return true;
        }
        value = null;
        return false;
    }

    /// <summary>
    /// Resolves <c>global::Localization.CurrentLanguage</c> to the current language index of
    /// <see cref="LocalizationRuntimeState.Current"/>. False for any other path, or when no localization is set.
    /// </summary>
    internal static bool TryResolveLocalizationValue(string path, out object? value)
    {
        value = null;
#if FRB
        // The FlatRedBall build compiles an older ILocalizationService that has no CurrentLanguage.
        return false;
#else
        if (path != LocalizationCurrentLanguagePath || LocalizationRuntimeState.Current is not { } localizationService)
        {
            return false;
        }

        value = localizationService.CurrentLanguage;
        return true;
#endif
    }

    /// <summary>
    /// Resolves <c>Index</c> (or <c>Instance.Index</c>): the position of the instance among the instances that
    /// share its <c>Parent</c>, counted from zero. It is read from the live tree when one is available and otherwise
    /// from <paramref name="state"/>'s element, so it also resolves when nothing is displayed. Callers try authored
    /// variables first, so a component that defines its own <c>Index</c> variable keeps it.
    /// </summary>
    internal static bool TryResolveSiblingIndex(GraphicalUiElement? liveRoot, StateSave state, string path, out object? value)
    {
        value = null;
        if (!IsSiblingIndexPath(path))
        {
            return false;
        }

        var index = liveRoot != null ? GetLiveSiblingIndex(liveRoot, path) : -1;
        if (index < 0)
        {
            index = GetSiblingIndexFromData(state, path);
        }

        if (index < 0)
        {
            return false;
        }

        value = index;
        return true;
    }

    // The selector for the Absolute* name that starts at nameStart in path, compared in place so a lookup allocates
    // nothing.
    private static bool TryGetAbsoluteSelector(string path, int nameStart, out Func<GraphicalUiElement, float> selector)
    {
        selector = null!;
        int length = path.Length - nameStart;
        if (length < 9 || string.CompareOrdinal(path, nameStart, "Absolute", 0, 8) != 0)
        {
            return false;
        }

        for (int i = 0; i < AbsoluteSelectors.Length; i++)
        {
            string name = AbsoluteSelectors[i].Name;
            if (name.Length == length && string.CompareOrdinal(path, nameStart, name, 0, length) == 0)
            {
                selector = AbsoluteSelectors[i].Selector;
                return true;
            }
        }
        return false;
    }

    private static readonly (string Name, Func<GraphicalUiElement, float> Selector)[] AbsoluteSelectors =
    {
        ("AbsoluteX", gue => gue.AbsoluteX),
        ("AbsoluteY", gue => gue.AbsoluteY),
        ("AbsoluteLeft", gue => gue.AbsoluteLeft),
        ("AbsoluteTop", gue => gue.AbsoluteTop),
        ("AbsoluteRight", gue => gue.AbsoluteRight),
        ("AbsoluteBottom", gue => gue.AbsoluteBottom),
        ("AbsoluteWidth", gue => gue.AbsoluteWidth),
        ("AbsoluteHeight", gue => gue.AbsoluteHeight),
    };

    private static int GetLiveSiblingIndex(GraphicalUiElement liveRoot, string path)
    {
        var target = FindLiveTarget(liveRoot, path);
        if (target == null)
        {
            return -1;
        }

        if (target.Parent is GraphicalUiElement parentGue)
        {
            return parentGue.Children.IndexOf(target);
        }

        if (target.Parent == null && target.ElementGueContainingThis is { } container)
        {
            // No Parent variable: the instance sits directly in its containing element. That element's list is flat
            // (it also holds nested instances), so count only the instances that likewise have no Parent.
            var index = 0;
            foreach (var item in container.ContainedElements)
            {
                if (item == target)
                {
                    return index;
                }
                if (item.Parent == null)
                {
                    index++;
                }
            }
        }

        return -1;
    }

    // The sibling index of the instance named by path (Item.Index) computed from the element that owns state: its
    // instances in order, base element instances first, grouped by each instance's Parent value. -1 when the path
    // names no instance of that element (a bare Index is the element itself, which has no siblings).
    private static int GetSiblingIndexFromData(StateSave state, string path)
    {
        var lastDot = path.LastIndexOf('.');
        if (lastDot < 0 || state.ParentContainer is not { } element)
        {
            return -1;
        }

        var instanceName = path.Substring(0, lastDot);

        // Most base first, matching the order the instances are created in.
        var chain = new List<ElementSave>(ObjectFinder.Self.GetBaseElements(element));
        chain.Remove(element);
        chain.Reverse();
        chain.Add(element);
        var instances = new List<InstanceSave>();
        foreach (var item in chain)
        {
            foreach (var instance in item.Instances)
            {
                if (!instances.Contains(instance))
                {
                    instances.Add(instance);
                }
            }
        }

        InstanceSave? target = null;
        foreach (var instance in instances)
        {
            if (instance.Name == instanceName)
            {
                target = instance;
                break;
            }
        }
        if (target == null)
        {
            return -1;
        }

        var finder = new RecursiveVariableFinder(state);
        var targetParent = GetParentValue(finder, target.Name);
        var index = 0;
        foreach (var instance in instances)
        {
            if (instance == target)
            {
                return index;
            }
            if (GetParentValue(finder, instance.Name) == targetParent)
            {
                index++;
            }
        }

        return -1;
    }

    private static string? GetParentValue(RecursiveVariableFinder finder, string instanceName)
    {
        var parent = finder.GetValue(instanceName + ".Parent") as string;
        return string.IsNullOrEmpty(parent) ? null : parent;
    }

    // The live element a path like Source.AbsoluteWidth reads from: everything before the last dot is the instance
    // name within liveRoot's own element, and no dot means liveRoot itself. Null when no such instance exists.
    private static GraphicalUiElement? FindLiveTarget(GraphicalUiElement liveRoot, string path)
    {
        var lastDot = path.LastIndexOf('.');
        return lastDot < 0 ? liveRoot : liveRoot.GetGraphicalUiElementByName(path.Substring(0, lastDot));
    }
}
