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

    // The name of the Icon's variable on an instance of the type: exposed ("Holder1.InnerHeight"), or its own on a direct Icon.
    private static string NameOn(string type, string exposedName, string iconName) =>
        "Holder1." + (type == "Widgets/Icon" ? iconName : exposedName);

    private static void SetHeight(StateSave state, string type, float height) =>
        Set(state, NameOn(type, "InnerHeight", "Height"), "float", height);

    private static void PickStyle(StateSave state, string type, string style) =>
        Set(state, NameOn(type, "InnerStyle", "StyleState"), "Style", style);

    // Card holds Holder1 and has a Mode/On state; the screen shows CardDerived. setCards gets the default states of both and On.
    // Big also sets Width and MaxHeight, and the category Other sets Height, all exposed by Holder.
    private static Action<GumProjectSave> Cards(string type, Action<StateSave, StateSave, StateSave> setCards, bool selectsOn = false) => project =>
    {
        AddHolders(project);
        ComponentSave icon = Component(project, "Widgets/Icon");
        Set(icon, "Width", "float", 31f);
        Set(icon.Categories[0].States.Find(state => state.Name == "Big")!, "Width", "float", 88f);
        Set(icon.Categories[0].States.Find(state => state.Name == "Big")!, "MaxHeight", "float?", 77f);
        StateSaveCategory other = new StateSaveCategory { Name = "Other" };
        StateSave tall = new StateSave { Name = "Tall", ParentContainer = icon };
        Set(tall, "Height", "float", 22f);
        other.States.Add(tall);
        icon.Categories.Add(other);
        StateSave holder = Component(project, "Widgets/Holder").DefaultState!;
        holder.Variables.Add(new VariableSave { Name = "Inner.OtherState", Type = "Other", ExposedAsName = "InnerOther", SetsValue = false });
        holder.Variables.Add(new VariableSave { Name = "Inner.Width", Type = "float", ExposedAsName = "InnerWidth", SetsValue = false });
        holder.Variables.Add(new VariableSave { Name = "Inner.MaxHeight", Type = "float?", ExposedAsName = "InnerMaxHeight", SetsValue = false });

        ComponentSave card = NewComponent("Widgets/Card");
        AddInstance(card, "Holder1", type);
        StateSave on = new StateSave { Name = "On", ParentContainer = card };
        Set(on, "X", "float", 3f);
        StateSaveCategory mode = new StateSaveCategory { Name = "Mode" };
        mode.States.Add(on);
        card.Categories.Add(mode);
        project.Components.Add(card);
        ComponentSave derived = NewComponent("Widgets/CardDerived", "Widgets/Card");
        project.Components.Add(derived);
        setCards(card.DefaultState!, derived.DefaultState!, on);

        AddInstance(MainScreen(project), "Card1", "Widgets/CardDerived");
        if (selectsOn)
        {
            Set(MainScreen(project), "Card1.ModeState", "Mode", "On");
        }
    };

    // Starts from a fresh load of the project, so the reload under test is the first one.
    private void BootWith(Action<GumProjectSave> edit)
    {
        _world.Boot("MainScreen");
        _world.Save(edit);
        _world.Manager.Stop();
        GumProjectSave project = GumProjectSave.Load(_world.Gumx)!;
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        _world.Screen = MainScreen(project).ToGraphicalUiElement(RenderingLibrary.SystemManagers.Default, addToManagers: false);
    }

    private GraphicalUiElement IconInCard()
    {
        GraphicalUiElement holder = _world.Screen.GetGraphicalUiElementByName("Card1")!.GetGraphicalUiElementByName("Holder1")!;
        return holder.GetGraphicalUiElementByName("Inner") ?? holder;
    }

    private GraphicalUiElement SaveAndGetIconInCard(Action<GumProjectSave> edit)
    {
        PreviewVerdict verdict = _world.Save(edit);
        (verdict.Differs || !verdict.Result.MatchesRestart).ShouldBeFalse(verdict.Explain());
        return IconInCard();
    }

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    [InlineData("Widgets/Icon")]
    public void StatePick_OverAValueOfTheBaseComponent_KeepsTheStatesValue(string type)
    {
        Action<GumProjectSave> With(bool picks, float iconHeight, float bigHeight) => project =>
        {
            Cards(type, (card, derived, on) =>
            {
                SetHeight(card, type, 5f);
                if (picks)
                {
                    PickStyle(derived, type, "Big");
                }
            })(project);
            SetIconHeight(project, iconHeight);
            Set(Component(project, "Widgets/Icon").Categories[0].States.Find(state => state.Name == "Big")!, "Height", "float", bigHeight);
        };
        BootWith(With(picks: false, iconHeight: 30f, bigHeight: 44f));
        IconInCard().Height.ShouldBe(5f);

        SaveAndGetIconInCard(With(picks: true, iconHeight: 30f, bigHeight: 44f)).Height.ShouldBe(44f);
        SaveAndGetIconInCard(With(picks: true, iconHeight: 31f, bigHeight: 44f)).Height.ShouldBe(44f);
        SaveAndGetIconInCard(With(picks: true, iconHeight: 31f, bigHeight: 45f)).Height.ShouldBe(45f);
    }

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    [InlineData("Widgets/Icon")]
    public void StatePickInACategoryState_OverTheDefaultsValueAndPick_KeepsTheStatesValue(string type)
    {
        Action<GumProjectSave> With(float iconHeight) => project =>
        {
            Cards(type, (card, derived, on) =>
            {
                SetHeight(derived, type, 5f);
                PickStyle(derived, type, "Big");
                PickStyle(on, type, "Big");
            }, selectsOn: true)(project);
            SetIconHeight(project, iconHeight);
        };
        BootWith(With(iconHeight: 30f));
        IconInCard().Height.ShouldBe(44f);

        SaveAndGetIconInCard(With(iconHeight: 31f)).Height.ShouldBe(44f);
    }

    [Theory]
    [InlineData("Widgets/Holder", false)]
    [InlineData("Widgets/HolderDerived", false)]
    [InlineData("Widgets/Icon", false)]
    [InlineData("Widgets/Holder", true)]
    [InlineData("Widgets/HolderDerived", true)]
    [InlineData("Widgets/Icon", true)]
    public void ValueAndStatePick_RemovedWhereTheBaseHasBoth_ShowsTheBasesValue(string type, bool inCategoryState)
    {
        Action<GumProjectSave> With(bool overrides) => Cards(type, (card, derived, on) =>
        {
            SetHeight(card, type, 5f);
            PickStyle(card, type, "Big");
            if (overrides)
            {
                SetHeight(inCategoryState ? on : derived, type, 6f);
                PickStyle(inCategoryState ? on : derived, type, "Big");
            }
        }, selectsOn: inCategoryState);
        BootWith(With(overrides: true));
        IconInCard().Height.ShouldBe(6f);

        SaveAndGetIconInCard(With(overrides: false)).Height.ShouldBe(5f);
    }

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    public void StatePick_RemovedNextToAPickOfAnotherCategory_KeepsTheOtherCategorysValue(string type)
    {
        Action<GumProjectSave> With(bool picksBig) => project =>
        {
            Cards(type, (card, derived, on) =>
            {
                if (picksBig)
                {
                    PickStyle(card, type, "Big");
                }
                Set(derived, "Holder1.InnerOther", "Other", "Tall");
            })(project);
            PickSmallInHolder(project);
            // What only the dropped state sets would stay, since a reload does not undo a state.
            StateSave small = Component(project, "Widgets/Icon").Categories[0].States.Find(state => state.Name == "Small")!;
            Set(small, "Width", "float", 40f);
            Set(small, "MaxHeight", "float?", 70f);
        };
        BootWith(With(picksBig: true));
        IconInCard().Height.ShouldBe(22f);

        SaveAndGetIconInCard(With(picksBig: false)).Height.ShouldBe(22f);
    }

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    [InlineData("Widgets/Icon")]
    public void StatePick_AddedUnderAnotherPickOfTheCategory_ShowsTheValueBetweenThem(string type)
    {
        Action<GumProjectSave> With(bool basePicks) => Cards(type, (card, derived, on) =>
        {
            if (basePicks)
            {
                PickStyle(card, type, "Big");
            }
            Set(derived, NameOn(type, "InnerWidth", "Width"), "float", 215f);
            PickStyle(on, type, "Small");
        }, selectsOn: true);
        BootWith(With(basePicks: false));

        GraphicalUiElement icon = SaveAndGetIconInCard(With(basePicks: true));

        icon.Width.ShouldBe(215f);
        icon.Height.ShouldBe(11f);
    }

    [Theory]
    [InlineData("Widgets/Holder")]
    [InlineData("Widgets/HolderDerived")]
    [InlineData("Widgets/Icon")]
    public void ExplicitNull_RemovedNextToAStatePick_ShowsTheStatesValue(string type)
    {
        Action<GumProjectSave> With(bool clearsMaxHeight) => Cards(type, (card, derived, on) =>
        {
            PickStyle(card, type, "Big");
            if (clearsMaxHeight)
            {
                Set(card, NameOn(type, "InnerMaxHeight", "MaxHeight"), "float?", null);
            }
        });
        BootWith(With(clearsMaxHeight: true));
        IconInCard().MaxHeight.ShouldBeNull();

        SaveAndGetIconInCard(With(clearsMaxHeight: false)).MaxHeight.ShouldBe(77f);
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
