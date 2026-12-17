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

}
