using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// Says which derived elements lose an instance order of their own when an instance moves in the element they
/// inherit from. A derived element may order inherited instances differently on purpose, and nothing in the
/// project records that, so the only evidence is that its order differs from the base's just before the move.
/// </summary>
public interface IInheritedOrderNotes
{
    /// <summary>
    /// Runs <paramref name="syncDerivedElements"/>, which makes the derived elements follow the move, and returns one
    /// line for each element it changed whose inherited instances were ordered differently from the base's.
    /// </summary>
    /// <param name="moved">The instance, already moved in its container.</param>
    /// <param name="orderBefore">The container's instances from just before the move.</param>
    /// <param name="syncDerivedElements">The change to the derived elements, such as <see cref="IInheritanceSync.ReorderInstance"/>.</param>
    IReadOnlyList<string> SyncAndDescribe(InstanceSave moved, IReadOnlyList<InstanceSave> orderBefore, Action syncDerivedElements);
}

/// <inheritdoc/>
public class InheritedOrderNotes : IInheritedOrderNotes
{
    /// <inheritdoc/>
    public IReadOnlyList<string> SyncAndDescribe(InstanceSave moved, IReadOnlyList<InstanceSave> orderBefore, Action syncDerivedElements)
    {
        List<(ElementSave Element, InstanceSave[] Order)> withOwnOrder = new List<(ElementSave, InstanceSave[])>();
        if (moved.ParentContainer is { } baseElement)
        {
            string[] baseNames = orderBefore.Select(item => item.Name).ToArray();
            foreach (ElementSave derived in ObjectFinder.Self.GetElementsInheritingFrom(baseElement))
            {
                if (HasOwnOrder(derived, baseNames))
                {
                    withOwnOrder.Add((derived, derived.Instances.ToArray()));
                }
            }
        }

        syncDerivedElements();

        return withOwnOrder
            .Where(item => !item.Element.Instances.SequenceEqual(item.Order))
            .Select(item => $"\"{item.Element.Name}\" had its own instance order. \"{moved.Name}\" was moved to follow \"{moved.ParentContainer!.Name}\".")
            .ToList();
    }

    // Only instances both elements have count, so the ones the derived element (or a base between the two) added do not.
    private static bool HasOwnOrder(ElementSave derived, string[] baseNames)
    {
        string[] derivedNames = derived.Instances.Select(item => item.Name).ToArray();
        return !derivedNames.Where(baseNames.Contains).SequenceEqual(baseNames.Where(derivedNames.Contains));
    }
}
