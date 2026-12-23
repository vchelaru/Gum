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
/// A screen sets a value next to a state it picks through an exposed variable that the instance's component inherits
/// (#9580). A reload shows what a restart shows: the value.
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

    // Icon's Big sets Height to 44, and Small to 11, over its own 30. Holder exposes the pick and the height of its Icon, and HolderDerived
    // inherits both.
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
        holder.DefaultState.Variables.Add(new VariableSave { Name = "Inner.Height", Type = "float", ExposedAsName = "InnerHeight", SetsValue = false });
        project.Components.Add(icon);
        project.Components.Add(holder);
        project.Components.Add(NewComponent("Widgets/HolderDerived", "Widgets/Holder"));
    }

    private static void SetIconHeight(GumProjectSave project, float height) =>
        Set(Component(project, "Widgets/Icon"), "Height", "float", height);

    private static Action<GumProjectSave> Screen(string type, float? height, bool picksState) => project =>
    {
        AddHolders(project);
        AddInstance(MainScreen(project), "Holder1", type);
        if (height != null)
        {
            Set(MainScreen(project), "Holder1.InnerHeight", "float", height);
        }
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

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    public void ValueAndStatePick_AddedTogetherOrOneAfterTheOther_ShowTheValue(string type)
    {
        _world.Boot("MainScreen");

        SaveShouldShow(Screen(type, height: 200f, picksState: true), 200f);
        SaveShouldShow(Screen(type, height: 201f, picksState: true), 201f);
        SaveShouldShow(Screen(type, height: null, picksState: true), 44f);
        SaveShouldShow(Screen(type, height: 202f, picksState: true), 202f);
    }

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    public void StatePick_AddedOverAnExistingValue_ShowsTheValue(string type)
    {
        _world.Boot("MainScreen");

        SaveShouldShow(Screen(type, height: 200f, picksState: false), 200f);
        SaveShouldShow(Screen(type, height: 200f, picksState: true), 200f);
    }

    // The edit is in the Icon, whose value the reload writes to the visual again.
    [Theory]
    [InlineData("Widgets/Holder", true)]
    [InlineData("Widgets/Holder", false)]
    [InlineData("Widgets/HolderDerived", true)]
    [InlineData("Widgets/HolderDerived", false)]
    public void IconsOwnHeight_EditedUnderAnExposedValue_ShowsTheExposedValue(string type, bool picksState)
    {
        _world.Boot("MainScreen");
        Action<GumProjectSave> screen = Screen(type, height: 200f, picksState);

        SaveShouldShow(screen, 200f);
        SaveShouldShow(p => { screen(p); SetIconHeight(p, 31f); }, 200f);
    }

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    public void StatePick_RemovedWhereTheComponentPicksAnotherState_ShowsTheComponentsPick(string type)
    {
        _world.Boot("MainScreen");
        Action<GumProjectSave> WithComponentPick(bool picksState) => project =>
        {
            Screen(type, height: null, picksState)(project);
            PickSmallInHolder(project);
        };

        SaveShouldShow(WithComponentPick(picksState: true), 44f);
        SaveShouldShow(WithComponentPick(picksState: false), 11f);
    }

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    public void ReferenceRowThatPicksAState_RemovedWhereTheComponentPicksAnotherState_ShowsTheComponentsPick(string type)
    {
        _world.Boot("MainScreen");
        Action<GumProjectSave> WithRow(bool hasRow) => project =>
        {
            Screen(type, height: null, picksState: false)(project);
            PickSmallInHolder(project);
            AddInstance(MainScreen(project), "Source", type);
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

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    public void StatePickInACategoryState_RemovedWhereTheDefaultPicksAnotherState_ShowsTheDefaultsPick(string type)
    {
        _world.Boot("MainScreen");
        Action<GumProjectSave> WithCard(bool modePicksState) => project =>
        {
            AddHolders(project);
            ComponentSave card = NewComponent("Widgets/Card");
            AddInstance(card, "Holder1", type);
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

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    public void StatePick_RemovedFromUnderAValue_ShowsTheValue(string type)
    {
        _world.Boot("MainScreen");

        SaveShouldShow(Screen(type, height: 200f, picksState: true), 200f);
        SaveShouldShow(Screen(type, height: 200f, picksState: false), 200f);
    }
}
