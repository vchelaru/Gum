using System;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using Xunit;
using static MonoGameGum.Tests.Hot.PreviewAccuracyWorld;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// Saving an empty Parent (<c>&lt;NONE&gt;</c>), and taking it away again, shows what a restart shows (#9574).
/// </summary>
public class HotReloadEmptyParentTests : BaseTestClass
{
    private readonly PreviewAccuracyWorld _world = new PreviewAccuracyWorld();

    public override void Dispose()
    {
        _world.Manager?.Stop();
        _world.Dispose();
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    // Badge exposes the Parent of its Icon, which it can put in Box or Other.
    private static void AddBadges(GumProjectSave project, string? parentInBadge, string? parentInDerived)
    {
        ComponentSave badge = NewComponent("Widgets/Badge");
        foreach (string name in new[] { "Icon", "Box", "Other", "Last" })
        {
            AddInstance(badge, name, "Container");
        }
        badge.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "Icon.Parent", Type = "string", Value = parentInBadge, SetsValue = parentInBadge != null, ExposedAsName = "IconParent"
        });
        project.Components.Add(badge);
        ComponentSave derived = NewComponent("Widgets/BadgeDerived", "Widgets/Badge");
        if (parentInDerived != null)
        {
            Set(derived, "Icon.Parent", "string", parentInDerived);
        }
        project.Components.Add(derived);
        ComponentSave outer = NewComponent("Widgets/Outer");
        AddInstance(outer, "Mid", "Widgets/Badge");
        outer.DefaultState!.Variables.Add(new VariableSave { Name = "Mid.IconParent", Type = "string", ExposedAsName = "OuterParent" });
        project.Components.Add(outer);
    }

    private void SaveShouldShow(Action<GumProjectSave> edit, string type, string expectedParent)
    {
        PreviewVerdict verdict = _world.Save(edit);

        (verdict.Differs || !verdict.Result.MatchesRestart).ShouldBeFalse(verdict.Explain());
        GraphicalUiElement holder = _world.Find("Front")!;
        holder = type == "Widgets/Outer" ? holder.GetGraphicalUiElementByName("Mid")! : holder;
        holder.GetGraphicalUiElementByName("Icon")!.Parent!.Name.ShouldBe(expectedParent == "" ? holder.Name : expectedParent);
    }

    [Theory]
    [InlineData("Widgets/Badge", "IconParent", "Box")]
    [InlineData("Widgets/BadgeDerived", "IconParent", "Box")]
    [InlineData("Widgets/Outer", "OuterParent", "Box")]
    [InlineData("Widgets/Badge", "IconParent", null)]
    [InlineData("Widgets/Outer", "OuterParent", null)]
    public void ExposedParent_EmptiedSetAndRemoved_ShowsTheSavedParent(string type, string exposedName, string? parentInBadge)
    {
        Action<GumProjectSave> Front(string? parent) => project =>
        {
            AddBadges(project, parentInBadge, parentInDerived: null);
            AddInstance(MainScreen(project), "Front", type);
            if (parent != null)
            {
                Set(MainScreen(project), "Front." + exposedName, "string", parent);
            }
        };
        _world.Boot("MainScreen");

        SaveShouldShow(Front(null), type, parentInBadge ?? "");
        SaveShouldShow(Front(""), type, "");
        SaveShouldShow(Front(null), type, parentInBadge ?? "");
        SaveShouldShow(Front("Other"), type, "Other");
        SaveShouldShow(Front(""), type, "");
        SaveShouldShow(Front("Other"), type, "Other");
        SaveShouldShow(Front(null), type, parentInBadge ?? "");
    }

    [Theory]
    [InlineData("Box")]
    [InlineData(null)]
    public void ParentOfAnInheritedInstance_EmptiedSetAndRemoved_ShowsTheSavedParent(string? parentInBadge)
    {
        Action<GumProjectSave> Derived(string? parent) => project =>
        {
            AddBadges(project, parentInBadge, parent);
            AddInstance(MainScreen(project), "Front", "Widgets/BadgeDerived");
        };
        _world.Boot("MainScreen");

        SaveShouldShow(Derived(null), "Widgets/BadgeDerived", parentInBadge ?? "");
        SaveShouldShow(Derived(""), "Widgets/BadgeDerived", "");
        SaveShouldShow(Derived(null), "Widgets/BadgeDerived", parentInBadge ?? "");
        SaveShouldShow(Derived("Other"), "Widgets/BadgeDerived", "Other");
        SaveShouldShow(Derived(null), "Widgets/BadgeDerived", parentInBadge ?? "");
    }

    // The screen picks the state On of Front, which sets the Parent of the Icon inside it.
    [Theory]
    [InlineData("Box")]
    [InlineData(null)]
    public void CategoryState_ThatStartsAndStopsEmptyingTheParent_ShowsTheSavedParent(string? parentInBadge)
    {
        Action<GumProjectSave> Front(string? parentInState) => project =>
        {
            AddBadges(project, parentInBadge, parentInDerived: null);
            ComponentSave badge = Component(project, "Widgets/Badge");
            StateSaveCategory place = new StateSaveCategory { Name = "Place" };
            StateSave on = new StateSave { Name = "On", ParentContainer = badge };
            Set(on, "Last.X", "float", 3f);
            if (parentInState != null)
            {
                Set(on, "Icon.Parent", "string", parentInState);
            }
            place.States.Add(on);
            badge.Categories.Add(place);
            AddInstance(MainScreen(project), "Front", "Widgets/Badge");
            Set(MainScreen(project), "Front.PlaceState", "Place", "On");
        };
        _world.Boot("MainScreen");

        SaveShouldShow(Front(null), "Widgets/Badge", parentInBadge ?? "");
        SaveShouldShow(Front(""), "Widgets/Badge", "");
        SaveShouldShow(Front("Other"), "Widgets/Badge", "Other");
        SaveShouldShow(Front(""), "Widgets/Badge", "");
        SaveShouldShow(Front(null), "Widgets/Badge", parentInBadge ?? "");
    }

    // Every place that can set a Parent holds a random one, and each save changes one or two of them. The states the
    // screen picks stay the same: leaving a state undoes none of its values, Parent or not.
    [Fact]
    public void RandomParentEdits_ShowTheParentsAndOrderOfARestart()
    {
        Random random = new Random(9574);
        // Null here is no variable; "null" is one that sets no value.
        string?[] choices = { null, "null", "", "Box", "Other" };
        string?[] parents = new string?[11];
        string[] picks = { "On", "Off" };
        string Describe() => string.Join("|", Array.ConvertAll(parents, parent => parent ?? "-"));
        Action<GumProjectSave> edit = project =>
        {
            void Parent(StateSave state, string name, int slot)
            {
                if (parents[slot] != null)
                {
                    state.Variables.Add(new VariableSave { Name = name, Type = "string", Value = parents[slot] == "null" ? null : parents[slot], SetsValue = true });
                }
            }
            AddBadges(project, parentInBadge: null, parentInDerived: null);
            ComponentSave badge = Component(project, "Widgets/Badge");
            badge.DefaultState!.Variables.Clear();
            Parent(badge.DefaultState, "Icon.Parent", 0);
            VariableSave? exposed = badge.DefaultState.Variables.Find(item => item.Name == "Icon.Parent");
            if (exposed == null)
            {
                exposed = new VariableSave { Name = "Icon.Parent", Type = "string" };
                badge.DefaultState.Variables.Add(exposed);
            }
            exposed.ExposedAsName = "IconParent";
            Parent(badge.DefaultState, "Last.Parent", 1);
            StateSaveCategory place = new StateSaveCategory { Name = "Place" };
            foreach ((string name, int slot) in new[] { ("On", 2), ("Off", 4) })
            {
                StateSave state = new StateSave { Name = name, ParentContainer = badge };
                Parent(state, "Icon.Parent", slot);
                Parent(state, "Last.Parent", slot + 1);
                place.States.Add(state);
            }
            badge.Categories.Add(place);
            ComponentSave derived = Component(project, "Widgets/BadgeDerived");
            Parent(derived.DefaultState!, "Icon.Parent", 6);
            Parent(derived.DefaultState!, "Last.Parent", 7);
            ScreenSave screen = MainScreen(project);
            foreach ((string name, string type, string exposedName, int slot) in new[]
                { ("FrontB", "Widgets/Badge", "IconParent", 8), ("FrontD", "Widgets/BadgeDerived", "IconParent", 9), ("FrontO", "Widgets/Outer", "OuterParent", 10) })
            {
                AddInstance(screen, name, type);
                Parent(screen.DefaultState!, name + "." + exposedName, slot);
                if (name != "FrontO")
                {
                    Set(screen, name + ".PlaceState", "Place", picks[slot - 8]);
                }
            }
        };
        _world.Boot("MainScreen");
        System.Collections.Generic.List<string> differences = new System.Collections.Generic.List<string>();
        for (int i = 0; i < 200; i++)
        {
            string before = Describe();
            for (int edits = random.Next(1, 3); edits > 0; edits--)
            {
                parents[random.Next(parents.Length)] = choices[random.Next(choices.Length)];
            }
            PreviewVerdict verdict = _world.Save(edit);
            if (verdict.Differs || !verdict.Result.MatchesRestart)
            {
                differences.Add($"save {i}: {before} -> {Describe()}\n{verdict.Explain()}");
            }
        }

        string.Join("\n", differences.GetRange(0, Math.Min(3, differences.Count))).ShouldBeEmpty($"{differences.Count} of 200 saves differ");
    }
}
