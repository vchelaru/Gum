using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Shouldly;
using System.Text.RegularExpressions;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// A move puts the instance past the sibling it is asked
/// to pass, or changes nothing and says what to do instead (#9615).
/// </summary>
public class InstanceMoverTests : BaseTestClass
{
    private readonly InstanceMover _mover = new InstanceMover();
    private readonly GumProjectSave _project;

    public InstanceMoverTests()
    {
        _project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = _project;
    }

    private ComponentSave Add(string name, ComponentSave? baseComponent, params string[] ownInstances)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseComponent?.Name ?? "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        foreach (InstanceSave inherited in baseComponent?.Instances ?? new List<InstanceSave>())
        {
            component.Instances.Add(new InstanceSave { Name = inherited.Name, BaseType = inherited.BaseType, DefinedByBase = true, ParentContainer = component });
        }
        foreach (string instance in ownInstances)
        {
            component.Instances.Add(new InstanceSave { Name = instance, BaseType = "Container", ParentContainer = component });
        }
        _project.Components.Add(component);
        return component;
    }

    private static void SetParent(ComponentSave component, string name, string? parent) =>
        component.DefaultState!.SetValue(name + ".Parent", parent, "string");

    private static string Siblings(ComponentSave component, string name) =>
        string.Join(" ", component.GetInstance(name)!.GetSiblingsIncludingThis().Select(item => item.Name));

    private static string List(ComponentSave component) => string.Join(" ", component.Instances.Select(item => item.Name));

    private string? Move(ComponentSave component, string name, ReorderPlacement placement, string? anchor = null) =>
        _mover.Move(component.GetInstance(name)!, placement, component.GetInstance(anchor));

    // Page: Box(Label Second) Tail Last. PageDerived takes Label and Second out of Box.
    private (ComponentSave Page, ComponentSave Derived) AddPages()
    {
        ComponentSave page = Add("Page", null, "Box", "Label", "Second", "Tail", "Last");
        SetParent(page, "Label", "Box");
        SetParent(page, "Second", "Box");
        ComponentSave derived = Add("PageDerived", page);
        SetParent(derived, "Label", "");
        SetParent(derived, "Second", "");
        return (page, derived);
    }

    [Theory]
    [InlineData("Label", ReorderPlacement.After, "Second", "Box Tail Last Second Label")]
    [InlineData("Second", ReorderPlacement.Before, "Label", "Box Tail Last Second Label")]
    [InlineData("Tail", ReorderPlacement.After, "Last", "Box Last Tail Label Second")]
    [InlineData("Box", ReorderPlacement.Before, "Label", "Tail Last Box Label Second")]
    [InlineData("Second", ReorderPlacement.After, "Last", "Box Tail Last Second Label")]
    [InlineData("Box", ReorderPlacement.ToEnd, null, "Tail Last Box Label Second")]
    [InlineData("Second", ReorderPlacement.ToStart, null, "Box Tail Last Second Label")]
    public void Move_WhereTheListDecidesTheOrder_PutsTheInstanceThere(string name, ReorderPlacement placement, string? anchor, string expected)
    {
        (_, ComponentSave derived) = AddPages();
        Siblings(derived, "Label").ShouldBe("Box Tail Last Label Second");

        Move(derived, name, placement, anchor).ShouldBeNull();

        Siblings(derived, "Label").ShouldBe(expected);
    }

    [Theory]
    [InlineData("Label", ReorderPlacement.Before, "Last", "\"Label\" cannot be moved behind \"Last\"")]
    [InlineData("Last", ReorderPlacement.After, "Label", "\"Last\" cannot be moved in front of \"Label\"")]
    [InlineData("Label", ReorderPlacement.ToStart, null, "\"Label\" cannot be moved behind \"Last\"")]
    public void Move_PastWhereTheListReaches_ChangesNothing_AndTheAdviceMakesItWork(
        string name, ReorderPlacement placement, string? anchor, string expectedStart)
    {
        (ComponentSave page, ComponentSave derived) = AddPages();
        string listBefore = List(derived);

        Move(derived, name, placement, anchor).ShouldBe(
            expectedStart + " in \"PageDerived\". \"PageDerived\" sets \"Label\"'s Parent, which draws it in front of the instances already there. "
            + "To order them, clear \"Label\"'s Parent in \"Page\".");
        List(derived).ShouldBe(listBefore);

        SetParent(page, "Label", null);
        Move(derived, "Label", ReorderPlacement.Before, "Last").ShouldBeNull();
        Siblings(derived, "Label").ShouldBe("Box Tail Label Last Second");
    }

    [Fact]
    public void Move_UnderTheParentAnInheritedInstanceMovedTo_IsRefused_AndTheAdviceMakesItWork()
    {
        ComponentSave page = Add("Page", null, "Host", "Label", "Inside");
        SetParent(page, "Inside", "Host");
        ComponentSave derived = Add("PageDerived", page);
        SetParent(derived, "Label", "Host");

        Move(derived, "Label", ReorderPlacement.Before, "Inside")!
            .ShouldEndWith("To order them, set \"Label\"'s Parent to \"Host\" in \"Page\".");

        SetParent(page, "Label", "Host");
        Move(derived, "Label", ReorderPlacement.After, "Inside").ShouldBeNull();
        Siblings(derived, "Label").ShouldBe("Inside Label");
    }

    [Fact]
    public void Move_OfAnInstanceTheDerivedComponentAdds_PastAnInheritedOne_IsRefused_AndSaysToDefineItInTheBase()
    {
        ComponentSave page = Add("Page", null, "Host", "Label", "Inside");
        SetParent(page, "Inside", "Host");
        ComponentSave derived = Add("PageDerived", page, "Own");
        SetParent(derived, "Label", "Host");
        SetParent(derived, "Own", "Host");

        Move(derived, "Own", ReorderPlacement.Before, "Label").ShouldBeNull();
        Siblings(derived, "Own").ShouldBe("Inside Own Label");
        Move(derived, "Own", ReorderPlacement.Before, "Inside")!
            .ShouldEndWith("To order them, define \"Own\" in \"Page\" with Parent \"Host\" instead.");
    }

    [Fact]
    public void Move_BetweenDifferentPartsOfTheParent_IsRefused_AndNamesBothParents()
    {
        ComponentSave holder = Add("Holder", null, "Other");
        ComponentSave page = Add("Page", null, "Host", "Label", "Inside");
        page.GetInstance("Host")!.BaseType = holder.Name;
        SetParent(page, "Inside", "Host.Other");
        ComponentSave derived = Add("PageDerived", page);
        derived.GetInstance("Host")!.BaseType = holder.Name;
        SetParent(derived, "Label", "Host");
        Siblings(derived, "Label").ShouldBe("Inside Label");

        Move(derived, "Label", ReorderPlacement.Before, "Inside").ShouldBe(
            "\"Label\" cannot be moved behind \"Inside\" in \"PageDerived\". Their Parents are \"Host\" and \"Host.Other\", "
            + "and only instances with the same Parent can be ordered.");
    }

    [Fact]
    public void Move_OfAnOwnInstancePastAnInheritedOne_WhenNoInheritedInstanceMoves_IsRefusedInTheSameParent_AndWorksAtTheRoot()
    {
        ComponentSave page = Add("Page", null, "Box", "Label", "Tail");
        SetParent(page, "Label", "Box");
        ComponentSave derived = Add("PageDerived", page, "Own", "Free");
        SetParent(derived, "Own", "Box");

        Move(derived, "Own", ReorderPlacement.Before, "Label").ShouldBe(
            "\"Own\" cannot be moved behind \"Label\" in \"PageDerived\". \"PageDerived\" sets \"Own\"'s Parent, which draws it in front of "
            + "the instances already there. To order them, define \"Own\" in \"Page\" with Parent \"Box\" instead.");
        List(derived).ShouldBe("Box Label Tail Own Free");
        Move(derived, "Free", ReorderPlacement.Before, "Tail").ShouldBeNull();
        List(derived).ShouldBe("Box Label Free Tail Own");
        Move(derived, "Tail", ReorderPlacement.ToEnd).ShouldBeNull();
        List(derived).ShouldBe("Box Label Free Own Tail");
    }

    // I12 is in the same part as I01, but I11 on the way is not, so nothing said about I01 can help.
    [Fact]
    public void Move_PastAnInstanceInAnotherPart_NamesThatOne_AndGivesNoAdvice()
    {
        ComponentSave holder = Add("Holder", null, "Other");
        ComponentSave page = Add("Page", null, "Host", "I01");
        page.GetInstance("Host")!.BaseType = holder.Name;
        SetParent(page, "I01", "Host");
        ComponentSave derived = Add("PageDerived", page, "I11", "I12");
        SetParent(derived, "I11", "Host.Other");
        SetParent(derived, "I12", "Host");
        Siblings(derived, "I12").ShouldBe("I11 I01 I12");

        Move(derived, "I12", ReorderPlacement.Before, "I11").ShouldBe(
            "\"I12\" cannot be moved behind \"I11\" in \"PageDerived\". Their Parents are \"Host\" and \"Host.Other\", "
            + "and only instances with the same Parent can be ordered.");
    }

    [Fact]
    public void Move_WhenAComponentBetweenSetTheParent_SaysToClearItThere()
    {
        ComponentSave page = Add("Page", null, "Box", "Label", "Tail");
        ComponentSave mid = Add("Mid", page);
        SetParent(mid, "Label", "Box");
        ComponentSave low = Add("Low", mid);
        SetParent(low, "Label", "");

        Move(low, "Label", ReorderPlacement.Before, "Tail").ShouldBe(
            "\"Label\" cannot be moved behind \"Tail\" in \"Low\". \"Low\" sets \"Label\"'s Parent, which draws it in front of "
            + "the instances already there. To order them, clear \"Label\"'s Parent in \"Mid\".");
    }

    // Label and Second are both in the way, and one change moves only one of them.
    [Fact]
    public void Move_PastTwoInstancesTheDerivedComponentMoved_GivesTheReasonAlone()
    {
        (_, ComponentSave derived) = AddPages();

        Move(derived, "Last", ReorderPlacement.ToEnd).ShouldBe(
            "\"Last\" cannot be moved in front of \"Label\" in \"PageDerived\". \"PageDerived\" sets \"Label\"'s Parent, which draws it "
            + "in front of the instances already there.");
    }

    // Clearing it in either component alone leaves the other one's Parent.
    [Fact]
    public void Move_WhenNoSingleChangeMakesItWork_GivesTheReasonAlone()
    {
        ComponentSave page = Add("Page", null, "Box", "Other", "Label", "Tail");
        SetParent(page, "Label", "Box");
        ComponentSave mid = Add("Mid", page);
        SetParent(mid, "Label", "Other");
        ComponentSave low = Add("Low", mid);
        SetParent(low, "Label", "");

        Move(low, "Label", ReorderPlacement.Before, "Tail").ShouldBe(
            "\"Label\" cannot be moved behind \"Tail\" in \"Low\". \"Low\" sets \"Label\"'s Parent, which draws it in front of "
            + "the instances already there.");
    }

    [Fact]
    public void Move_InAnElementThatInheritsNone_FollowsTheDrawnOrder()
    {
        ComponentSave holder = Add("Holder", null, "Other");
        ComponentSave page = Add("Page", null, "Host", "A", "B", "C");
        page.GetInstance("Host")!.BaseType = holder.Name;
        SetParent(page, "A", "Host");
        SetParent(page, "B", "Host.Other");
        SetParent(page, "C", "Host");
        Siblings(page, "A").ShouldBe("B A C");

        Move(page, "C", ReorderPlacement.Before, "A").ShouldBeNull();
        List(page).ShouldBe("Host C A B");
        Siblings(page, "A").ShouldBe("B C A");
        Move(page, "C", ReorderPlacement.Before, "B")!.ShouldEndWith("and only instances with the same Parent can be ordered.");
        List(page).ShouldBe("Host C A B");
    }

    /// <summary>Where nothing is inherited and no part of an instance is a parent, a move is the plain list change.</summary>
    [Fact]
    public void Move_InAnElementWhoseListIsTheDrawnOrder_ChangesTheListAsAsked()
    {
        Random random = new Random(9643);
        for (int i = 0; i < 40; i++)
        {
            ComponentSave page = Add("Flat" + i, null, "Box", "Host", "A", "B", "C", "D", "E");
            foreach (string name in new[] { "A", "B", "C", "D", "E" })
            {
                SetParent(page, name, new[] { "", "Box", "Host", "Missing" }[random.Next(4)]);
            }
            foreach (Request request in AllMoves(page))
            {
                InstanceSave[] before = page.Instances.ToArray();
                List<InstanceSave> expected = page.Instances.ToList();
                ListMover.Move(expected, request.Instance, request.Placement, request.Anchor);

                _mover.Move(request.Instance, request.Placement, request.Anchor).ShouldBeNull();

                page.Instances.ShouldBe(expected);
                page.Instances.Clear();
                page.Instances.AddRange(before);
            }
        }
    }

    private record Request(InstanceSave Instance, ReorderPlacement Placement, InstanceSave? Anchor);

    private static List<Request> AllMoves(ComponentSave component) => component.Instances.SelectMany(instance =>
        instance.GetSiblingsIncludingThis().Where(anchor => anchor != instance)
            .SelectMany(anchor => new[] { new Request(instance, ReorderPlacement.Before, anchor), new Request(instance, ReorderPlacement.After, anchor) })
            .Append(new Request(instance, ReorderPlacement.ToStart, null))
            .Append(new Request(instance, ReorderPlacement.ToEnd, null))).ToList();

    /// <summary>
    /// Every move in random three-level components: a refused one changes nothing, and one refused with advice works, in
    /// the exact order asked for, once the advice is followed in any way a user can follow it.
    /// </summary>
    [Fact]
    public void Move_RefusedWithAdvice_WorksOnceTheAdviceIsFollowed()
    {
        Random random = new Random(9643);
        int refused = 0;
        Dictionary<string, int> advised = new Dictionary<string, int> { ["clear"] = 0, ["set"] = 0, ["define"] = 0 };
        List<string> failures = new List<string>();
        for (int i = 0; i < 60; i++)
        {
            List<ComponentSave> levels = AddRandomLevels(random, "P" + i);
            foreach (ComponentSave component in levels)
            {
                foreach (Request request in AllMoves(component))
                {
                    string before = Describe(levels);
                    Action restore = Snapshot(levels);
                    string? refusal = _mover.Move(request.Instance, request.Placement, request.Anchor);
                    if (refusal == null)
                    {
                        restore();
                        continue;
                    }
                    refused++;
                    Describe(levels).ShouldBe(before, "a refused move changes nothing");
                    if (!refusal.Contains("To order them"))
                    {
                        continue;
                    }
                    string kind = "";
                    for (int way = 0; way < 2; way++)
                    {
                        kind = Follow(levels, refusal, way);
                        InstanceSave instance = component.GetInstance(request.Instance.Name)!;
                        InstanceSave? anchor = component.GetInstance(request.Anchor?.Name);
                        List<InstanceSave> wanted = instance.GetSiblingsIncludingThis();
                        ListMover.Move(wanted, instance, request.Placement, anchor);
                        string? again = _mover.Move(instance, request.Placement, anchor);
                        if (again != null || !instance.GetSiblingsIncludingThis().SequenceEqual(wanted))
                        {
                            failures.Add($"{before}\n  {request.Placement} {request.Anchor?.Name}\n  {refusal}\n  again: {again}");
                        }
                        restore();
                    }
                    advised[kind]++;
                }
            }
        }

        string.Join("\n", failures.Take(5)).ShouldBeEmpty($"{failures.Count} failures over {refused} refused moves");
        string counts = $"{refused} refused, advice {string.Join(" ", advised.Select(item => item.Key + "=" + item.Value))}";
        refused.ShouldBeGreaterThan(300, counts);
        advised.Values.ShouldAllBe(count => count > 5, counts);
    }

    // Two ways to follow each advice: Parent cleared to empty or removed, and a moved instance's old Parent removed or kept.
    private string Follow(List<ComponentSave> levels, string refusal, int way)
    {
        Match match = Regex.Match(refusal,
            "To order them, (clear|set|define) \"([^\"]+)\"(?:'s Parent)?(?: to \"([^\"]+)\")? in \"([^\"]+)\"(?: with Parent \"([^\"]+)\" instead)?\\.$");
        match.Success.ShouldBeTrue(refusal);
        string kind = match.Groups[1].Value;
        string name = match.Groups[2].Value;
        ComponentSave target = levels.Single(item => item.Name == match.Groups[4].Value);
        if (kind == "clear")
        {
            target.DefaultState!.Variables.Any(item => item.Name == name + ".Parent" && !string.IsNullOrEmpty(item.Value as string))
                .ShouldBeTrue("it is set there: " + refusal);
            target.DefaultState.Variables.RemoveAll(item => item.Name == name + ".Parent");
            if (way == 0)
            {
                SetParent(target, name, "");
            }
        }
        else if (kind == "set")
        {
            target.GetInstance(name).ShouldNotBeNull();
            SetParent(target, name, match.Groups[3].Value);
        }
        else
        {
            ComponentSave definer = levels.First(item => item.GetInstance(name) != null);
            foreach (ComponentSave level in levels)
            {
                level.Instances.RemoveAll(item => item.Name == name);
            }
            if (way == 0)
            {
                definer.DefaultState!.Variables.RemoveAll(item => item.Name == name + ".Parent");
            }
            InstanceSave added = new InstanceSave { Name = name, BaseType = "Container", ParentContainer = target };
            target.Instances.Add(added);
            SetParent(target, name, match.Groups[5].Value);
            new InheritanceSync().AddInstance(target, added);
        }
        return kind;
    }

    private static Action Snapshot(List<ComponentSave> levels)
    {
        List<(ComponentSave Level, InstanceSave[] Instances, VariableSave[] Variables, object?[] Values)> saved = levels.Select(level =>
            (level, level.Instances.ToArray(), level.DefaultState!.Variables.ToArray(), level.DefaultState.Variables.Select(item => item.Value).ToArray())).ToList();
        return () =>
        {
            foreach ((ComponentSave level, InstanceSave[] instances, VariableSave[] variables, object?[] values) in saved)
            {
                level.Instances.Clear();
                level.Instances.AddRange(instances);
                level.DefaultState!.Variables.Clear();
                level.DefaultState.Variables.AddRange(variables);
                for (int i = 0; i < variables.Length; i++)
                {
                    variables[i].Value = values[i];
                }
            }
        };
    }

    private static string Describe(List<ComponentSave> levels) => string.Join("\n", levels.Select(level =>
        $"{level.Name}: {List(level)} | {string.Join(" ", level.DefaultState!.Variables.Select(item => $"{item.Name}={item.Value}"))}"));

    private List<ComponentSave> AddRandomLevels(Random random, string prefix)
    {
        ComponentSave holder = Add(prefix + "Holder", null, "First", "Other");
        string[] parents = { "", "", "Box", "Box", "Host", "Host", "Host.Other" };
        List<ComponentSave> levels = new List<ComponentSave>();
        for (int level = 0; level < 3; level++)
        {
            string[] own = Enumerable.Range(1, random.Next(1, 4)).Select(item => $"I{level}{item}").ToArray();
            ComponentSave component = Add(prefix + "Level" + level, levels.LastOrDefault(), level == 0 ? own.Prepend("Host").Prepend("Box").ToArray() : own);
            component.GetInstance("Host")!.BaseType = holder.Name;
            foreach (InstanceSave instance in component.Instances.Where(item => item.Name.StartsWith("I")))
            {
                if (!instance.DefinedByBase || random.Next(3) == 0)
                {
                    SetParent(component, instance.Name, parents[random.Next(parents.Length)]);
                }
            }
            levels.Add(component);
        }
        return levels;
    }
}
