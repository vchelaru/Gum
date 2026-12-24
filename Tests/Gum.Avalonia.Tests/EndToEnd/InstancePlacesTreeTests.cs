using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ToolStates;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// <c>Index</c> read from saved data has to be the index the built tree gives, in the tool and in a game, because the tool
/// saves values computed either way.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class InstancePlacesTreeTests
{
    private const int ProjectCount = 100;

    [Fact]
    public void IndexFromData_IsTheIndexInTheToolsTreeAndInABuiltGame_InTheBaseAndTwoDerivedLevels()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            Random random = new Random(9527);
            List<string> differences = new List<string>();
            for (int i = 0; i < ProjectCount; i++)
            {
                List<ComponentSave> cards = AddRandomTabComponents(canvas.Project.Project, random, "P" + i);
                foreach (ComponentSave card in cards)
                {
                    TestAppBuilder.Services.GetRequiredService<ISelectedState>().SelectedElement = card;
                    canvas.Wireframe.RefreshAll(forceLayout: true);
                    string data = DescribeIndexes(card, liveRoot: null);
                    string tool = DescribeIndexes(card, canvas.Wireframe.GetRepresentation(card).ShouldNotBeNull());
                    string game = DescribeIndexes(card, card.ToGraphicalUiElement(systemManagers: null!, addToManagers: false));
                    if (data != tool || data != game)
                    {
                        string parents = string.Join(" ", card.DefaultState!.Variables
                            .Where(item => item.GetRootName() == "Parent").Select(item => $"{item.Name}={item.Value}"));
                        differences.Add($"{card.Name}\n  data {data}\n  tool {tool}\n  game {game}\n  {parents}");
                    }
                }
            }
            string.Join("\n", differences.Take(5)).ShouldBeEmpty($"{differences.Count} of {ProjectCount * 3} components differ");
        });
    }

    private static string DescribeIndexes(ComponentSave component, GraphicalUiElement? liveRoot) =>
        string.Join(" ", component.Instances.Select(instance =>
            $"{instance.Name}:{(LiveReferenceNames.TryResolveSiblingIndex(liveRoot, component.DefaultState!, instance.Name + ".Index", out object? index) ? index : "none")}"));

    // A tab control with its own parts, and a chain of three components with tabs on it, in its strip, elsewhere or nowhere.
    private static List<ComponentSave> AddRandomTabComponents(GumProjectSave project, Random random, string prefix)
    {
        ComponentSave tabControl = AddComponent(project, prefix + "Tabs", "Container");
        AddInstance(tabControl, "Strip", "Container");
        for (int i = random.Next(3); i > 0; i--)
        {
            AddInstance(tabControl, "Part" + i, "Container", Pick(random, "", "Strip"));
        }

        List<ComponentSave> cards = new List<ComponentSave>();
        string baseType = "Container";
        for (int level = 0; level < 3; level++)
        {
            ComponentSave card = AddComponent(project, $"{prefix}Level{level}", baseType);
            if (level == 0)
            {
                AddInstance(card, "Tabs", tabControl.Name);
                AddInstance(card, "Box", "Container");
            }
            else
            {
                foreach (InstanceSave inherited in cards[level - 1].Instances)
                {
                    AddInstance(card, inherited.Name, inherited.BaseType).DefinedByBase = true;
                    if (inherited.Name.StartsWith("Tab_") && random.Next(4) == 0)
                    {
                        card.DefaultState!.SetValue(inherited.Name + ".Parent", PickParent(random), "string");
                    }
                }
            }
            for (int i = level == 0 ? 2 + random.Next(4) : random.Next(3); i > 0; i--)
            {
                AddInstance(card, $"Tab_{level}_{i}", "Container", PickParent(random));
            }
            cards.Add(card);
            baseType = card.Name;
        }
        return cards;
    }

    private static string PickParent(Random random) => Pick(random, "Tabs", "Tabs", "Tabs.Strip", "Tabs.Strip", "Box", "", "Missing", "Tabs.Missing");

    private static string Pick(Random random, params string[] choices) => choices[random.Next(choices.Length)];

    private static ComponentSave AddComponent(GumProjectSave project, string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        return component;
    }

    private static InstanceSave AddInstance(ComponentSave owner, string name, string type, string parent = "")
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = type, ParentContainer = owner };
        owner.Instances.Add(instance);
        if (parent != "")
        {
            owner.DefaultState!.SetValue(name + ".Parent", parent, "string");
        }
        return instance;
    }
}
