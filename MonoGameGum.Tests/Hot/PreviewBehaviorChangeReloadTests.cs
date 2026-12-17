#pragma warning disable CS0618
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using Xunit;
using static MonoGameGum.Tests.Hot.PreviewAccuracyWorld;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// Adding or removing a component's Forms behavior in the tool reaches a running Preview (#9325): the reload
/// reports it, <see cref="GumPreview.PreviewReloadPolicy"/> rebuilds the shown screen, and the rebuild wraps the
/// instance in the control the saved behaviors pick, as a restart would.
/// </summary>
public class PreviewBehaviorChangeReloadTests : BaseTestClass
{
    private readonly List<PreviewAccuracy3World> _worlds = new List<PreviewAccuracy3World>();

    public override void Dispose()
    {
        foreach (PreviewAccuracy3World world in _worlds)
        {
            world.Dispose();
        }
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private PreviewAccuracy3World Boot(bool widgetIsButton)
    {
        PreviewAccuracy3World world = new PreviewAccuracy3World();
        _worlds.Add(world);
        GumProjectSave project = Baseline();
        if (widgetIsButton)
        {
            AddButtonBehavior(project);
        }
        world.Boot(project, "MainScreen");
        return world;
    }

    private static void AddButtonBehavior(GumProjectSave project)
    {
        if (!project.Behaviors.Exists(behavior => behavior.Name == StandardFormsBehaviorNames.ButtonBehaviorName))
        {
            project.Behaviors.Add(new BehaviorSave { Name = StandardFormsBehaviorNames.ButtonBehaviorName });
        }
        Component(project, "Widgets/Widget").Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
    }

    private static object? FormsControlOf(PreviewAccuracy3World world) =>
        (world.Find("Widget1") as InteractiveGue)?.FormsControlAsObject;

    [Fact]
    public void ButtonBehaviorRemoved_PreviewRebuilds_AndTheInstanceIsNoLongerAButton()
    {
        PreviewAccuracy3World world = Boot(widgetIsButton: true);
        FormsControlOf(world).ShouldBeOfType<Button>("sanity: built as a button");
        GraphicalUiElement before = world.Screen;

        PreviewVerdict2 verdict = world.Save(project =>
            Component(project, "Widgets/Widget").Behaviors.Clear());

        verdict.Result!.MatchesRestart.ShouldBeFalse();
        world.Screen.ShouldNotBeSameAs(before, "Preview rebuilds the shown screen");
        FormsControlOf(world).ShouldBeNull();
    }

    [Fact]
    public void ButtonBehaviorAdded_PreviewRebuilds_AndTheInstanceIsAButton()
    {
        PreviewAccuracy3World world = Boot(widgetIsButton: false);
        FormsControlOf(world).ShouldBeNull("sanity: built with no Forms control");

        PreviewVerdict2 verdict = world.Save(AddButtonBehavior);

        verdict.Result!.MatchesRestart.ShouldBeFalse();
        FormsControlOf(world).ShouldBeOfType<Button>();
    }

    [Fact]
    public void UnrelatedEdit_OfAButtonComponent_DoesNotRebuild()
    {
        PreviewAccuracy3World world = Boot(widgetIsButton: true);
        GraphicalUiElement before = world.Screen;

        PreviewVerdict2 verdict = world.Save(project => Std(MainScreen(project), "Box", "X", 10f));

        verdict.Result!.MatchesRestart.ShouldBeTrue();
        world.Screen.ShouldBeSameAs(before);
        FormsControlOf(world).ShouldBeOfType<Button>();
    }
}
