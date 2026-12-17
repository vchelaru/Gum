#pragma warning disable CS0618
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;
using static MonoGameGum.Tests.Hot.PreviewAccuracyWorld;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// A value set in code on a variable a categorized state sets is kept across a reload unless the project
/// changed something that feeds it: the state's value, an explicit value over it, or a default under it (#6980, #9308).
/// In the baseline, Widget's Look category has Highlighted, which sets Fill.Red to 40, and Widget sets Fill.Red to 30.
/// </summary>
public class HotReloadStateCodeValueTests : BaseTestClass
{
    private readonly List<PreviewAccuracyWorld> _worlds = new List<PreviewAccuracyWorld>();

    public override void Dispose()
    {
        foreach (PreviewAccuracyWorld world in _worlds)
        {
            world.Manager?.Stop();
            world.Dispose();
        }
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private PreviewAccuracyWorld Boot(Action<GumProjectSave> setup)
    {
        PreviewAccuracyWorld world = new PreviewAccuracyWorld();
        _worlds.Add(world);
        world.Boot("MainScreen");
        world.Save(setup);
        return world;
    }

    private static ColoredRectangleRuntime Fill(PreviewAccuracyWorld world, string path) =>
        (ColoredRectangleRuntime)world.Find(path)!.GetGraphicalUiElementByName("Fill")!;

    private static Action<GumProjectSave> With(Action<GumProjectSave> setup, Action<GumProjectSave> edit) => p =>
    {
        setup(p);
        edit(p);
    };

    private static void UnrelatedEdit(GumProjectSave p) => Std(MainScreen(p), "Box", "X", 44f);

    private static void AddHolder(GumProjectSave p)
    {
        ComponentSave holder = NewComponent("Widgets/Holder");
        AddInstance(holder, "W", "Widgets/Widget");
        p.Components.Add(holder);
        AddInstance(MainScreen(p), "Holder1", "Widgets/Holder");
    }

    private static readonly Action<GumProjectSave> StateWithOverride = p =>
    {
        Set(MainScreen(p), "Widget1.LookState", "Look", "Highlighted");
        Set(MainScreen(p), "Widget1.Fill.Red", "int", 200);
    };

    private static readonly Action<GumProjectSave> StateOnly = p =>
        Set(MainScreen(p), "Widget1.LookState", "Look", "Highlighted");

    // ---- The reload changed nothing that feeds the variable: the code value stays ----

    [Fact]
    public void ScreenAssignsStateAndOverride_CodeValue_SurvivesAnUnrelatedEdit()
    {
        PreviewAccuracyWorld world = Boot(StateWithOverride);
        Fill(world, "Widget1").Red = 99;

        world.Save(With(StateWithOverride, UnrelatedEdit));

        Fill(world, "Widget1").Red.ShouldBe(99);
    }

    [Fact]
    public void ScreenAssignsState_CodeValue_SurvivesAnUnrelatedEdit()
    {
        PreviewAccuracyWorld world = Boot(StateOnly);
        Fill(world, "Widget1").Red = 99;

        world.Save(With(StateOnly, UnrelatedEdit));

        Fill(world, "Widget1").Red.ShouldBe(99);
    }

    [Fact]
    public void ComponentAssignsItsOwnState_CodeValue_SurvivesAnUnrelatedEdit()
    {
        Action<GumProjectSave> ownState = p => Set(Component(p, "Widgets/Widget"), "LookState", "Look", "Highlighted");
        PreviewAccuracyWorld world = Boot(ownState);
        Fill(world, "Widget1").Red = 99;

        world.Save(With(ownState, UnrelatedEdit));

        Fill(world, "Widget1").Red.ShouldBe(99);
    }

    [Fact]
    public void NestedInstanceStateAssignedByTheScreen_CodeValue_SurvivesAnUnrelatedEdit()
    {
        Action<GumProjectSave> nested = p =>
        {
            AddHolder(p);
            Set(MainScreen(p), "Holder1.W.LookState", "Look", "Highlighted");
            Set(MainScreen(p), "Holder1.W.Fill.Red", "int", 200);
        };
        PreviewAccuracyWorld world = Boot(nested);
        ColoredRectangleRuntime fill = (ColoredRectangleRuntime)world.Find("Holder1")!.GetGraphicalUiElementByName("W")!.GetGraphicalUiElementByName("Fill")!;
        fill.Red = 99;

        world.Save(With(nested, UnrelatedEdit));

        fill.Red.ShouldBe(99);
    }

    [Fact]
    public void StateAppliedInCode_CodeValueSetAfterIt_SurvivesAnUnrelatedEdit()
    {
        PreviewAccuracyWorld world = Boot(_ => { });
        world.Find("Widget1")!.SetProperty("LookState", "Highlighted");
        Fill(world, "Widget1").Red = 99;

        world.Save(UnrelatedEdit);

        Fill(world, "Widget1").Red.ShouldBe(99);
    }

    // ---- The reload changed something that feeds the variable: the project wins ----

    [Fact]
    public void StatesValueEdited_ReplacesTheCodeValue()
    {
        PreviewAccuracyWorld world = Boot(StateOnly);
        Fill(world, "Widget1").Red = 99;

        world.Save(With(StateOnly, p =>
            Set(Component(p, "Widgets/Widget").Categories[0].States.Find(state => state.Name == "Highlighted")!, "Fill.Red", "int", 50)));

        Fill(world, "Widget1").Red.ShouldBe(50);
    }

    [Fact]
    public void OverrideEdited_ReplacesTheCodeValue()
    {
        PreviewAccuracyWorld world = Boot(StateWithOverride);
        Fill(world, "Widget1").Red = 99;

        world.Save(With(StateWithOverride, p => Set(MainScreen(p), "Widget1.Fill.Red", "int", 210)));

        Fill(world, "Widget1").Red.ShouldBe(210);
    }

    [Fact]
    public void DefaultUnderTheStateEdited_TheStatesValueStillWins()
    {
        PreviewAccuracyWorld world = Boot(StateOnly);
        Fill(world, "Widget1").Red = 99;

        world.Save(With(StateOnly, p => Std(Component(p, "Widgets/Widget"), "Fill", "Red", 35)));

        Fill(world, "Widget1").Red.ShouldBe(40);
    }

    [Fact]
    public void StateAssignmentChanged_ReplacesTheCodeValue()
    {
        PreviewAccuracyWorld world = Boot(p => Set(MainScreen(p), "Widget1.LookState", "Look", "Normal"));
        Fill(world, "Widget1").Red = 99;

        world.Save(StateOnly);

        Fill(world, "Widget1").Red.ShouldBe(40);
    }
}
