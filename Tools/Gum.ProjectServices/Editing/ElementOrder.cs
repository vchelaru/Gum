using System.Collections.Generic;
using Gum.DataTypes;
using Gum.Managers;

namespace Gum.ProjectServices.Editing;

/// <summary>Orders elements so that one is handled after those it takes values from.</summary>
public static class ElementOrder
{
    /// <summary>
    /// <paramref name="elements"/> with each one after its base and the elements its instances are of, at any depth. In a
    /// cycle, the element reached first goes last.
    /// </summary>
    public static List<ElementSave> SourcesFirst(IEnumerable<ElementSave> elements)
    {
        List<ElementSave> items = new List<ElementSave>(elements);
        HashSet<ElementSave> wanted = new HashSet<ElementSave>(items);
        HashSet<ElementSave> visited = new HashSet<ElementSave>();
        List<ElementSave> ordered = new List<ElementSave>();

        void Visit(ElementSave? element)
        {
            if (element == null || !visited.Add(element))
            {
                return;
            }
            Visit(ObjectFinder.Self.GetBaseElement(element));
            foreach (InstanceSave instance in element.Instances)
            {
                Visit(ObjectFinder.Self.GetElementSave(instance));
            }
            if (wanted.Contains(element))
            {
                ordered.Add(element);
            }
        }

        foreach (ElementSave element in items)
        {
            Visit(element);
        }
        return ordered;
    }
}
