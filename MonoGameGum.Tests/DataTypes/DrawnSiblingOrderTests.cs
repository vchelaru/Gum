using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.DataTypes;

/// <summary>
/// The sibling order the tree, the reorder commands and <c>gumcli edit</c> share is the drawn order in every
/// element (#9615).
/// </summary>
public class DrawnSiblingOrderTests : BaseTestClass
{
    private readonly GumProjectSave _project;

    public DrawnSiblingOrderTests()
    {
        _project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(_project);
        ObjectFinder.Self.GumProjectSave = _project;
    }

    private T Add<T>(T element, ElementSave? baseElement = null) where T : ElementSave
    {
        element.States.Add(new StateSave { Name = "Default", ParentContainer = element });
        element.BaseType = baseElement?.Name ?? (element is ScreenSave ? "" : "Container");
        foreach (InstanceSave inherited in baseElement?.Instances ?? new List<InstanceSave>())
        {
            AddInstance(element, inherited.Name, inherited.BaseType).DefinedByBase = true;
        }
        if (element is ScreenSave screen)
        {
            _project.Screens.Add(screen);
        }
        else
        {
            _project.Components.Add((element as ComponentSave)!);
        }
        return element;
    }

    private static InstanceSave AddInstance(ElementSave owner, string name, string type = "Container", string? parent = null)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = type, ParentContainer = owner };
        owner.Instances.Add(instance);
        if (parent != null)
        {
            SetParent(owner, name, parent);
        }
        return instance;
    }

    private static void SetParent(ElementSave owner, string name, string parent) =>
        owner.DefaultState!.SetValue(name + ".Parent", parent, "string");

    private static string Siblings(ElementSave element, string name) =>
        string.Join(" ", element.GetInstance(name)!.GetSiblingsIncludingThis().Select(item => item.Name));

    [Fact]
    public void Siblings_InheritedInstanceMovedToTheRoot_IsLast_AtEveryLevelBelow()
    {
        ComponentSave page = Add(new ComponentSave { Name = "Page" });
        AddInstance(page, "Box");
        AddInstance(page, "Label", "Sprite", "Box");
        AddInstance(page, "Tail", "Sprite");
        ComponentSave derived = Add(new ComponentSave { Name = "PageDerived" }, page);
        SetParent(derived, "Label", "");
        ComponentSave below = Add(new ComponentSave { Name = "PageBelow" }, derived);

        Siblings(page, "Tail").ShouldBe("Box Tail");
        Siblings(derived, "Label").ShouldBe("Box Tail Label");
        Siblings(below, "Label").ShouldBe("Box Tail Label");
    }

    [Fact]
    public void Siblings_InANamedPartOfTheirParent_AreWhereThatPartIsDrawn()
    {
        ComponentSave holder = Add(new ComponentSave { Name = "Holder" });
        AddInstance(holder, "Under");
        AddInstance(holder, "Other");
        ComponentSave page = Add(new ComponentSave { Name = "Page" });
        AddInstance(page, "Host", "Holder");
        AddInstance(page, "InHost", parent: "Host");
        AddInstance(page, "InOther", parent: "Host.Other");
        AddInstance(page, "InUnder");
        ComponentSave derived = Add(new ComponentSave { Name = "PageDerived" }, page);
        SetParent(derived, "InUnder", "Host.Under");

        Siblings(page, "InHost").ShouldBe("InOther InHost");
        Siblings(derived, "InHost").ShouldBe("InUnder InOther InHost");
    }

    [Fact]
    public void Siblings_OfAnInstanceTheDerivedComponentAdds_AreDrawnBeforeIt_ThoughNoInheritedInstanceMoves()
    {
        ComponentSave page = Add(new ComponentSave { Name = "Page" });
        AddInstance(page, "Box");
        AddInstance(page, "Label", parent: "Box");
        AddInstance(page, "Tail");
        ComponentSave derived = Add(new ComponentSave { Name = "PageDerived" }, page);
        MoveToStart(derived, AddInstance(derived, "Own", parent: "Box"));
        MoveToStart(derived, AddInstance(derived, "OwnAtRoot"));

        Siblings(derived, "Own").ShouldBe("Label Own");
        Siblings(derived, "Tail").ShouldBe("OwnAtRoot Box Tail");
    }

    [Fact]
    public void Siblings_InAnElementThatInheritsNone_AreInDrawnOrder_WhichIsTheListOrderWithinOnePart()
    {
        ComponentSave holder = Add(new ComponentSave { Name = "Holder" });
        AddInstance(holder, "Other");
        ComponentSave page = Add(new ComponentSave { Name = "Page" });
        AddInstance(page, "Second", parent: "Host");
        AddInstance(page, "Host", "Holder");
        AddInstance(page, "InOther", parent: "Host.Other");
        AddInstance(page, "Third", parent: "Host");
        AddInstance(page, "Tail");
        AddInstance(page, "Lost", parent: "Nothing");

        Siblings(page, "Second").ShouldBe("InOther Second Third");
        Siblings(page, "Tail").ShouldBe("Host Tail Lost");
    }

    private static void MoveToStart(ElementSave element, InstanceSave instance)
    {
        element.Instances.Remove(instance);
        element.Instances.Insert(0, instance);
    }

    /// <summary>Random screens and components, three levels deep, against the order of the same instances once built.</summary>
    [Fact]
    public void Siblings_AreInTheOrderTheBuiltElementDrawsThem()
    {
        Random random = new Random(9615);
        List<string> differences = new List<string>();
        int comparedCount = 0;
        int unlikeTheListCount = 0;
        for (int i = 0; i < SweepScale.Cases(400); i++)
        {
            foreach (ElementSave element in AddRandomElements(random, "P" + i, movesInherited: i % 2 == 0))
            {
                comparedCount++;
                List<GraphicalUiElement> drawn = new List<GraphicalUiElement>();
                GraphicalUiElement built = element.ToGraphicalUiElement();
                AddInDrawnOrder(built, drawn);
                if (element.Instances.Any(item => !IsInListOrder(item.GetSiblingsIncludingThis())))
                {
                    unlikeTheListCount++;
                }
                foreach (InstanceSave instance in element.Instances)
                {
                    List<string> siblings = instance.GetSiblingsIncludingThis().Select(item => item.Name).ToList();
                    List<string> expected = siblings.OrderBy(name => drawn.IndexOf(built.GetGraphicalUiElementByName(name)!)).ToList();
                    if (!siblings.SequenceEqual(expected))
                    {
                        string parents = string.Join(" | ", InstancePlaces.GetChainBaseFirst(element).Select(level =>
                            string.Join(" ", level.DefaultState!.Variables.Select(item => $"{item.Name}={item.Value}"))));
                        differences.Add($"{element} {string.Join(" ", element.Instances.Select(item => item.Name))}\n  shared {string.Join(" ", siblings)}\n  drawn  {string.Join(" ", expected)}\n  {parents}");
                        break;
                    }
                }
            }
        }

        unlikeTheListCount.ShouldBeInRange(comparedCount / 20, comparedCount * 19 / 20);
        string.Join("\n", differences.Take(5)).ShouldBeEmpty($"{differences.Count} of {comparedCount} elements differ");
    }

    private static bool IsInListOrder(List<InstanceSave> siblings) =>
        siblings.SequenceEqual(siblings.OrderBy(item => item.ParentContainer!.Instances.IndexOf(item)));

    private static void AddInDrawnOrder(GraphicalUiElement element, List<GraphicalUiElement> drawn)
    {
        drawn.Add(element);
        foreach (GraphicalUiElement child in element.Children)
        {
            AddInDrawnOrder(child, drawn);
        }
    }

    // Three levels over a Host with parts of its own. Each level can move some inherited instances, adds some and mixes its list.
    private List<ElementSave> AddRandomElements(Random random, string prefix, bool movesInherited)
    {
        ComponentSave holder = Add(new ComponentSave { Name = prefix + "Holder" });
        AddInstance(holder, "First");
        AddInstance(holder, "Inner", parent: random.Next(2) == 0 ? "First" : null);
        AddInstance(holder, "Other");

        bool isScreen = random.Next(3) == 0;
        List<ElementSave> levels = new List<ElementSave>();
        for (int level = 0; level < 3; level++)
        {
            string name = $"{prefix}Level{level}";
            ElementSave? baseElement = level == 0 ? null : levels[level - 1];
            ElementSave element = isScreen ? Add(new ScreenSave { Name = name }, baseElement) : Add(new ComponentSave { Name = name }, baseElement);
            if (level == 0)
            {
                AddInstance(element, "Host", holder.Name);
                AddInstance(element, "Box");
            }
            foreach (InstanceSave inherited in element.Instances.Where(item => item.Name.StartsWith("Item")).ToList())
            {
                if (movesInherited && random.Next(4) == 0)
                {
                    SetParent(element, inherited.Name, PickParent(random));
                }
            }
            for (int i = random.Next(1, 4); i > 0; i--)
            {
                AddInstance(element, $"Item{level}{i}", parent: PickParent(random));
            }
            if (random.Next(2) == 0)
            {
                InstanceSave shuffled = element.Instances[random.Next(element.Instances.Count)];
                element.Instances.Remove(shuffled);
                element.Instances.Insert(random.Next(element.Instances.Count + 1), shuffled);
            }
            levels.Add(element);
        }
        return levels;
    }

    private static string PickParent(Random random)
    {
        string[] parents = { "", "", "Box", "Box", "Host", "Host", "Host.Other", "Host.Inner", "Host.First" };
        return parents[random.Next(parents.Length)];
    }
}
