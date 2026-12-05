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
            || path == LocalizationCurrentLanguagePath;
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
