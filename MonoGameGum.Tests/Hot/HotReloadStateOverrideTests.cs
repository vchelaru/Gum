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
/// A categorized-state assignment and an explicit value for a variable that state sets. A restart applies
/// the state first and the explicit value after it, so the explicit value wins; a reload must show the same.
/// In the baseline, Widget's Look category has Highlighted, which sets Fill.Red to 40, and Widget sets Fill.Red to 30.
/// </summary>
public class HotReloadStateOverrideTests : BaseTestClass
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

    private PreviewAccuracyWorld Boot()
    {
        PreviewAccuracyWorld world = new PreviewAccuracyWorld();
        _worlds.Add(world);
        world.Boot("MainScreen");
        return world;
    }

    private static void ShouldMatchRestart(PreviewVerdict verdict) =>
        (verdict.Differs || !verdict.Result.MatchesRestart).ShouldBeFalse(verdict.Explain());

    // ---- Pins: behavior on main before #9305 ----

    [Fact]
    public void OverrideRemoved_WhileTheInstanceStaysInTheState_ShowsTheStatesValue()
    {
        PreviewAccuracyWorld world = Boot();
        world.Save(p =>
        {
            Set(MainScreen(p), "Widget1.LookState", "Look", "Highlighted");
            Set(MainScreen(p), "Widget1.Fill.Red", "int", 200);
        });

        ShouldMatchRestart(world.Save(p => Set(MainScreen(p), "Widget1.LookState", "Look", "Highlighted")));
    }

    [Fact]
    public void StateAppliedInCode_AfterAnUnrelatedEdit_StillBeatsTheScreensOverride()
    {
        PreviewAccuracyWorld world = Boot();
        Action<GumProjectSave> overrideRed = p => Set(MainScreen(p), "Widget1.Fill.Red", "int", 200);
        world.Save(overrideRed);
        GraphicalUiElement widget = world.Screen.GetGraphicalUiElementByName("Widget1")!;
        widget.SetProperty("LookState", "Highlighted");

        world.Save(p =>
        {
            overrideRed(p);
            Std(MainScreen(p), "Box", "X", 44f);
        });

        ((ColoredRectangleRuntime)widget.GetGraphicalUiElementByName("Fill")!).Red.ShouldBe(40);
    }

    // ---- #9305: a state the project assigns, under an explicit value for what it sets ----

    private static void AddHolder(GumProjectSave p)
    {
        ComponentSave holder = NewComponent("Widgets/Holder");
        AddInstance(holder, "W", "Widgets/Widget");
        p.Components.Add(holder);
        AddInstance(MainScreen(p), "Holder1", "Widgets/Holder");
    }

    [Fact]
    public void StateAssignedOnAnInstance_AfterItsOverrideWasSet_TheOverrideWins()
    {
        PreviewAccuracyWorld world = Boot();
        Action<GumProjectSave> overrideRed = p => Set(MainScreen(p), "Widget1.Fill.Red", "int", 200);
        world.Save(overrideRed);

        ShouldMatchRestart(world.Save(p =>
        {
            overrideRed(p);
            Set(MainScreen(p), "Widget1.LookState", "Look", "Highlighted");
        }));
    }

    [Fact]
    public void StateAssignedAndOverrideSet_InTheSameSave_TheOverrideWinsAcrossLaterReloads()
    {
        PreviewAccuracyWorld world = Boot();
        Action<GumProjectSave> inStateWithOverride = p =>
        {
            Set(MainScreen(p), "Widget1.LookState", "Look", "Highlighted");
            Set(MainScreen(p), "Widget1.Fill.Red", "int", 200);
        };

        ShouldMatchRestart(world.Save(inStateWithOverride));
        ShouldMatchRestart(world.Save(p =>
        {
            inStateWithOverride(p);
            Std(MainScreen(p), "Box", "X", 44f);
        }));
    }

    [Fact]
    public void ComponentAssignsItsOwnState_ItsOwnExplicitValueWins()
    {
        PreviewAccuracyWorld world = Boot();
        Action<GumProjectSave> ownState = p => Set(Component(p, "Widgets/Widget"), "LookState", "Look", "Highlighted");

        ShouldMatchRestart(world.Save(ownState));
        ShouldMatchRestart(world.Save(p =>
        {
            ownState(p);
            Std(MainScreen(p), "Box", "X", 44f);
        }));
    }

    [Fact]
    public void NestedInstanceStateAssignedByTheScreen_AfterTheScreensOverride_MatchesTheBuildsListOrder()
    {
        PreviewAccuracyWorld world = Boot();
        Action<GumProjectSave> overrideRed = p =>
        {
            AddHolder(p);
            Set(MainScreen(p), "Holder1.W.Fill.Red", "int", 200);
        };
        world.Save(overrideRed);

        ShouldMatchRestart(world.Save(p =>
        {
            overrideRed(p);
            Set(MainScreen(p), "Holder1.W.LookState", "Look", "Highlighted");
        }));
    }

    [Fact]
    public void NestedInstanceStateAssignedByItsComponent_UnderTheScreensOverride_TheOverrideWins()
    {
        PreviewAccuracyWorld world = Boot();
        Action<GumProjectSave> overrideRed = p =>
        {
            AddHolder(p);
            Set(MainScreen(p), "Holder1.W.Fill.Red", "int", 200);
        };
        world.Save(overrideRed);

        ShouldMatchRestart(world.Save(p =>
        {
            overrideRed(p);
            Set(Component(p, "Widgets/Holder"), "W.LookState", "Look", "Highlighted");
        }));
    }

    [Fact]
    public void NestedInstanceStateAssigned_WithNoOverride_ShowsTheStatesValue()
    {
        PreviewAccuracyWorld world = Boot();
        world.Save(AddHolder);

        ShouldMatchRestart(world.Save(p =>
        {
            AddHolder(p);
            Set(MainScreen(p), "Holder1.W.LookState", "Look", "Highlighted");
        }));
    }
}
