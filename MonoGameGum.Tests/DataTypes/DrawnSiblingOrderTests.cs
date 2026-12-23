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
/// The sibling order the tree, the reorder commands and <c>gumcli edit</c> share is the drawn order once an element gives
/// an instance it inherits another parent, and the element's list order until then (#9615).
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

        Siblings(page, "InHost").ShouldBe("InHost InOther");
        Siblings(derived, "InHost").ShouldBe("InUnder InOther InHost");
    }

    // Own children, own reordering, an own copy of a value the base gives and a Parent that names nothing are not moves.
    [Fact]
    public void Siblings_WhenNoInheritedInstanceMoves_KeepTheListOrder()
    {
        ComponentSave page = Add(new ComponentSave { Name = "Page" });
        AddInstance(page, "Label", parent: "Box");
        AddInstance(page, "Box");
        AddInstance(page, "Tail");
        ComponentSave derived = Add(new ComponentSave { Name = "PageDerived" }, page);
        InstanceSave own = AddInstance(derived, "Own", parent: "Box");
        derived.Instances.Remove(own);
        derived.Instances.Insert(0, own);
        SetParent(derived, "Label", "Box");
        SetParent(derived, "Tail", "Nothing");

        Siblings(derived, "Label").ShouldBe("Own Label");
        Siblings(derived, "Tail").ShouldBe("Box Tail");
    }

    /// <summary>Random screens and components, three levels deep, against the order of the same instances once built.</summary>
    [Fact]
    public void Siblings_AreInTheOrderTheBuiltElementDrawsThem()
    {
        Random random = new Random(9615);
        List<string> differences = new List<string>();
        int movedCount = 0;
        for (int i = 0; i < SweepScale.Cases(400); i++)
        {
            foreach (ElementSave element in AddRandomElements(random, "P" + i))
            {
                InstanceSiblingGroups groups = new InstanceSiblingGroups(element);
                if (!groups.IsDrawnOrder)
                {
                    continue;
                }
                movedCount++;
                List<GraphicalUiElement> drawn = new List<GraphicalUiElement>();
                GraphicalUiElement built = element.ToGraphicalUiElement();
                AddInDrawnOrder(built, drawn);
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

        movedCount.ShouldBeGreaterThan(20);
        string.Join("\n", differences.Take(5)).ShouldBeEmpty($"{differences.Count} of {movedCount} elements differ");
    }

    private static void AddInDrawnOrder(GraphicalUiElement element, List<GraphicalUiElement> drawn)
    {
        drawn.Add(element);
        foreach (GraphicalUiElement child in element.Children)
        {
            AddInDrawnOrder(child, drawn);
        }
    }

    // Three levels over a Host with parts of its own. Each level moves some inherited instances, adds some and mixes its list.
    private List<ElementSave> AddRandomElements(Random random, string prefix)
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
                if (random.Next(4) == 0)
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
