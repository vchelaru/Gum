using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>A saved project can hold Parents that form a loop. It has to load and lay out, so it can be repaired.</summary>
public class ParentLoopTests : BaseTestClass
{
    private static (ContainerRuntime Page, ContainerRuntime Box, ContainerRuntime Host) CreatePage()
    {
        ContainerRuntime page = new ContainerRuntime();
        ContainerRuntime box = new ContainerRuntime { Name = "Box", ElementGueContainingThis = page };
        ContainerRuntime host = new ContainerRuntime { Name = "Host", ElementGueContainingThis = page };
        page.AddChild(box);
        page.AddChild(host);
        return (page, box, host);
    }

    [Fact]
    public void ParentVariablesThatFormALoop_KeepBothInTheTree()
    {
        (ContainerRuntime page, ContainerRuntime box, ContainerRuntime host) = CreatePage();

        box.SetProperty("Parent", "Host");
        host.SetProperty("Parent", "Box");
        page.UpdateLayout();

        box.Parent.ShouldBe(host);
        host.Parent.ShouldBe(page);
    }

    [Fact]
    public void ParentVariableNamingTheObjectItself_IsIgnored()
    {
        (ContainerRuntime page, ContainerRuntime box, _) = CreatePage();

        box.SetProperty("Parent", "Box");

        box.Parent.ShouldBe(page);
    }

    // While it is applied, the state goes through a loop: Box moves into Host before Host has left Box.
    [Fact]
    public void ApplyState_ThatSwapsAParentAndItsChild_AppliesBoth()
    {
        (ContainerRuntime page, ContainerRuntime box, ContainerRuntime host) = CreatePage();
        ContainerRuntime other = new ContainerRuntime { Name = "Other", ElementGueContainingThis = page };
        page.AddChild(other);
        box.SetProperty("Parent", "Other");
        host.SetProperty("Parent", "Box");
        StateSave swap = new StateSave { Name = "Swap" };
        swap.SetValue("Box.Parent", "Host", "string");
        swap.SetValue("Host.Parent", "Other", "string");

        page.ApplyState(swap);

        host.Parent.ShouldBe(other);
        box.Parent.ShouldBe(host);
        other.Children.ShouldBe(new[] { host });
    }

    public enum Route
    {
        ApplyState,
        // Some of the Parents come from a category state that the applied state picks.
        NestedCategoryState,
        Interpolate
    }

    // Two to four instances, each with an inner slot, move from one random arrangement to another. A state that names
    // only some of them leaves the others where they were.
    [Theory]
    [InlineData(Route.ApplyState)]
    [InlineData(Route.NestedCategoryState)]
    [InlineData(Route.Interpolate)]
    public void ApplyState_ThatRearrangesParents_MatchesAFreshLoad(Route route)
    {
        Random random = new Random(9526);
        int casesThatMoved = 0;
        for (int i = 0; i < 400; i++)
        {
            string[] names = new[] { "A", "B", "C", "D" }.Take(random.Next(2, 5)).ToArray();
            Dictionary<string, string> before = RandomArrangement(random, names);
            Dictionary<string, string> after = RandomArrangement(random, names);
            if (random.Next(2) == 0)
            {
                Dictionary<string, string> partial = new Dictionary<string, string>(before);
                foreach (string name in names.Where(_ => random.Next(2) == 0))
                {
                    partial[name] = after[name];
                }
                if (HasLoop(partial))
                {
                    continue;
                }
                after = partial;
            }
            List<KeyValuePair<string, string>> changes = after.Where(item => before[item.Key] != item.Value).OrderBy(_ => random.Next()).ToList();
            casesThatMoved += changes.Count > 1 ? 1 : 0;
            ContainerRuntime page = CreatePageWithSlots(names);
            page.ApplyState(ToState("Before", before));

            switch (route)
            {
                case Route.ApplyState:
                    page.ApplyState(ToState("After", changes));
                    break;
                case Route.NestedCategoryState:
                    StateSaveCategory category = new StateSaveCategory { Name = "Cat" };
                    category.States.Add(ToState("Inner", changes.Take(changes.Count / 2)));
                    page.AddCategory(category);
                    StateSave outer = ToState("After", changes.Skip(changes.Count / 2));
                    outer.SetValue("CatState", "Inner", "string");
                    page.ApplyState(outer);
                    break;
                case Route.Interpolate:
                    StateSave state = ToState("After", changes);
                    page.InterpolateBetween(state, state, 1);
                    break;
            }

            ContainerRuntime fresh = CreatePageWithSlots(names);
            fresh.ApplyState(ToState("After", after));
            Describe(page).ShouldBe(Describe(fresh), $"case {i}: {string.Join(" ", before)} then {string.Join(" ", changes)}");
            Describe(fresh).ShouldBe(after.Select(item => item.Key + " in " + item.Value + ", Extra in " + item.Key));
        }
        casesThatMoved.ShouldBeGreaterThan(200);
    }

    // The next state would otherwise apply a Parent that an earlier one left waiting.
    [Fact]
    public void ApplyState_WithALoop_LeavesNothingWaitingForTheNextState()
    {
        (ContainerRuntime page, ContainerRuntime box, ContainerRuntime host) = CreatePage();
        StateSave loop = new StateSave { Name = "Loop" };
        loop.SetValue("Box.Parent", "Host", "string");
        loop.SetValue("Host.Parent", "Box", "string");
        page.ApplyState(loop);
        box.Parent = page;
        StateSave unrelated = new StateSave { Name = "Unrelated" };
        unrelated.SetValue("Box.X", 5f, "float");

        page.ApplyState(unrelated);

        host.Parent.ShouldBe(page);
    }

    private static ContainerRuntime CreatePageWithSlots(IEnumerable<string> names)
    {
        ContainerRuntime page = new ContainerRuntime { Name = "Page" };
        foreach (string name in names.Prepend("Root"))
        {
            ContainerRuntime instance = new ContainerRuntime { Name = name, ElementGueContainingThis = page };
            instance.AddChild(new ContainerRuntime { Name = "Extra", ElementGueContainingThis = instance });
            page.AddChild(instance);
        }
        return page;
    }

    private static Dictionary<string, string> RandomArrangement(Random random, string[] names)
    {
        Dictionary<string, string> parents = new Dictionary<string, string>();
        do
        {
            foreach (string name in names)
            {
                string parent = names.Append("Root").Where(other => other != name).OrderBy(_ => random.Next()).First();
                parents[name] = random.Next(2) == 0 ? parent : parent + ".Extra";
            }
        }
        while (HasLoop(parents));
        return parents;
    }

    private static bool HasLoop(Dictionary<string, string> parents) => parents.Keys.Any(name =>
    {
        string current = name;
        for (int i = 0; i <= parents.Count && current != "Root"; i++)
        {
            current = parents[current].Split('.')[0];
        }
        return current != "Root";
    });

    private static StateSave ToState(string name, IEnumerable<KeyValuePair<string, string>> parents)
    {
        StateSave state = new StateSave { Name = name };
        foreach (KeyValuePair<string, string> item in parents)
        {
            state.SetValue(item.Key + ".Parent", item.Value, "string");
        }
        return state;
    }

    private static List<string> Describe(ContainerRuntime page)
    {
        List<string> lines = new List<string>();
        foreach (GraphicalUiElement instance in page.ContainedElements.Where(item => item.Name != "Root"))
        {
            GraphicalUiElement slot = instance.ContainedElements.Single();
            GraphicalUiElement parent = (GraphicalUiElement)instance.Parent!;
            string? parentName = parent.Name == "Extra" ? parent.ElementGueContainingThis!.Name + ".Extra" : parent.Name;
            parent.Children.Count(child => child == instance).ShouldBe(1);
            lines.Add(instance.Name + " in " + parentName + ", Extra in " + slot.Parent!.Name);
        }
        return lines;
    }
}
