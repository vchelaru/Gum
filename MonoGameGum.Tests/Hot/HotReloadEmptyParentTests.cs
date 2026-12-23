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
}
