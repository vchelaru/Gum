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
/// A file drops a state pick made through an exposed variable that the instance's component inherits, where a lower layer
/// picks another state. The reload shows the lower layer's state, as a restart does (#9580). A pick through a name the
/// component exposes itself keeps the dropped state (#9609).
/// </summary>
public class HotReloadInheritedExposedStateTests : BaseTestClass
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

    // Icon's Big sets Height to 44, and Small to 11, over its own 30. Holder exposes the pick of its Icon, and HolderDerived inherits it.
    private static void AddHolders(GumProjectSave project)
    {
        ComponentSave icon = NewComponent("Widgets/Icon");
        Set(icon, "Height", "float", 30f);
        StateSave big = new StateSave { Name = "Big", ParentContainer = icon };
        Set(big, "Height", "float", 44f);
        StateSaveCategory style = new StateSaveCategory { Name = "Style" };
        style.States.Add(big);
        StateSave small = new StateSave { Name = "Small", ParentContainer = icon };
        Set(small, "Height", "float", 11f);
        style.States.Add(small);
        icon.Categories.Add(style);
        ComponentSave holder = NewComponent("Widgets/Holder");
        AddInstance(holder, "Inner", "Widgets/Icon");
        holder.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.StyleState", Type = "Style", ExposedAsName = "InnerStyle", SetsValue = false });
        project.Components.Add(icon);
        project.Components.Add(holder);
        project.Components.Add(NewComponent("Widgets/HolderDerived", "Widgets/Holder"));
    }

    private static Action<GumProjectSave> Screen(bool picksState) => project =>
    {
        AddHolders(project);
        AddInstance(MainScreen(project), "Holder1", "Widgets/HolderDerived");
        if (picksState)
        {
            Set(MainScreen(project), "Holder1.InnerStyle", "Style", "Big");
        }
    };

    private void SaveShouldShow(Action<GumProjectSave> edit, float expectedHeight, params string[] holderPath)
    {
        PreviewVerdict verdict = _world.Save(edit);

        (verdict.Differs || !verdict.Result.MatchesRestart).ShouldBeFalse(verdict.Explain());
        GraphicalUiElement holder = _world.Screen;
        foreach (string name in holderPath.Length == 0 ? new[] { "Holder1" } : holderPath)
        {
            holder = holder.GetGraphicalUiElementByName(name)!;
        }
        holder.GetGraphicalUiElementByName("Inner")!.Height.ShouldBe(expectedHeight);
    }

    [Fact]
    public void StatePick_RemovedWhereTheComponentPicksAnotherState_ShowsTheComponentsPick()
    {
        _world.Boot("MainScreen");
        Action<GumProjectSave> WithComponentPick(bool picksState) => project =>
        {
            Screen(picksState)(project);
            PickSmallInHolder(project);
        };

        SaveShouldShow(WithComponentPick(picksState: true), 44f);
        SaveShouldShow(WithComponentPick(picksState: false), 11f);
    }

    [Fact]
    public void ReferenceRowThatPicksAState_RemovedWhereTheComponentPicksAnotherState_ShowsTheComponentsPick()
    {
        _world.Boot("MainScreen");
        Action<GumProjectSave> WithRow(bool hasRow) => project =>
        {
            Screen(picksState: false)(project);
            PickSmallInHolder(project);
            AddInstance(MainScreen(project), "Source", "Widgets/HolderDerived");
            Set(MainScreen(project), "Source.InnerStyle", "Style", "Big");
            if (hasRow)
            {
                VariableListSave<string> rows = new VariableListSave<string> { Type = "string", Name = "Holder1.VariableReferences" };
                rows.Value.Add("InnerStyle = Source.InnerStyle");
                MainScreen(project).DefaultState!.VariableLists.Add(rows);
            }
        };

        SaveShouldShow(WithRow(hasRow: true), 44f);
        SaveShouldShow(WithRow(hasRow: false), 11f);
    }

    [Fact]
    public void StatePickInACategoryState_RemovedWhereTheDefaultPicksAnotherState_ShowsTheDefaultsPick()
    {
        _world.Boot("MainScreen");
        Action<GumProjectSave> WithCard(bool modePicksState) => project =>
        {
            AddHolders(project);
            ComponentSave card = NewComponent("Widgets/Card");
            AddInstance(card, "Holder1", "Widgets/HolderDerived");
            Set(card, "Holder1.InnerStyle", "Style", "Small");
            StateSave on = new StateSave { Name = "On", ParentContainer = card };
            Set(on, "X", "float", 3f);
            if (modePicksState)
            {
                Set(on, "Holder1.InnerStyle", "Style", "Big");
            }
            StateSaveCategory mode = new StateSaveCategory { Name = "Mode" };
            mode.States.Add(on);
            card.Categories.Add(mode);
            project.Components.Add(card);
            AddInstance(MainScreen(project), "Card1", "Widgets/Card");
            Set(MainScreen(project), "Card1.ModeState", "Mode", "On");
        };

        SaveShouldShow(WithCard(modePicksState: true), 44f, "Card1", "Holder1");
        SaveShouldShow(WithCard(modePicksState: false), 11f, "Card1", "Holder1");
    }

    private static void PickSmallInHolder(GumProjectSave project)
    {
        VariableSave pick = Component(project, "Widgets/Holder").DefaultState!.Variables.Find(item => item.Name == "Inner.StyleState")!;
        pick.SetsValue = true;
        pick.Value = "Small";
    }
}
