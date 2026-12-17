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

    private PreviewAccuracy3World Boot(bool widgetIsButton, string shown = "MainScreen")
    {
        PreviewAccuracy3World world = new PreviewAccuracy3World();
        _worlds.Add(world);
        GumProjectSave project = Baseline();
        if (widgetIsButton)
        {
            AddButtonBehavior(project);
        }
        world.Boot(project, shown);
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
    public void ButtonBehaviorRemovedThenAddedBack_PreviewRebuildsBothTimes_AndTheInstanceIsAButtonAgain()
    {
        PreviewAccuracy3World world = Boot(widgetIsButton: true);
        world.Save(project => Component(project, "Widgets/Widget").Behaviors.Clear());
        FormsControlOf(world).ShouldBeNull("sanity: the removal rebuilt the screen");
        GraphicalUiElement afterRemoval = world.Screen;

        PreviewVerdict2 verdict = world.Save(AddButtonBehavior);

        verdict.Result!.MatchesRestart.ShouldBeFalse("the screen on display was built without the behavior");
        world.Screen.ShouldNotBeSameAs(afterRemoval);
        FormsControlOf(world).ShouldBeOfType<Button>();
    }

    [Fact]
    public void ButtonBehaviorRemovedThenAddedBack_ComponentShownDirectly_IsAButtonAgain()
    {
        PreviewAccuracy3World world = Boot(widgetIsButton: true, shown: "Widgets/Widget");
        world.Save(project => Component(project, "Widgets/Widget").Behaviors.Clear());
        (world.Screen as InteractiveGue)?.FormsControlAsObject.ShouldBeNull("sanity: the removal rebuilt the component");

        PreviewVerdict2 verdict = world.Save(AddButtonBehavior);

        verdict.Result!.MatchesRestart.ShouldBeFalse();
        (world.Screen as InteractiveGue)?.FormsControlAsObject.ShouldBeOfType<Button>();
    }

    [Fact]
    public void BaseTypeChangedThenChangedBack_PreviewRebuildsBothTimes()
    {
        PreviewAccuracy3World world = Boot(widgetIsButton: false);
        world.Save(project => Component(project, "Widgets/Widget").BaseType = "Container")
            .Result!.MatchesRestart.ShouldBeFalse("sanity: a base type change is reported");
        GraphicalUiElement afterChange = world.Screen;

        PreviewVerdict2 verdict = world.Save(project => Component(project, "Widgets/Widget").BaseType = "Widgets/Base");

        verdict.Result!.MatchesRestart.ShouldBeFalse("the screen on display was built with the Container base");
        world.Screen.ShouldNotBeSameAs(afterChange);
    }

    [Fact]
    public void ExposedVariableAddedThenRemoved_PreviewRebuildsBothTimes()
    {
        PreviewAccuracy3World world = Boot(widgetIsButton: false);
        world.Save(project => CaptionText(project).ExposedAsName = "CaptionText")
            .Result!.MatchesRestart.ShouldBeFalse("sanity: exposing a variable is reported");
        GraphicalUiElement afterExposing = world.Screen;

        PreviewVerdict2 verdict = world.Save(project => CaptionText(project).ExposedAsName = null);

        verdict.Result!.MatchesRestart.ShouldBeFalse("the screen on display was built with the variable exposed");
        world.Screen.ShouldNotBeSameAs(afterExposing);
    }

    private static Gum.DataTypes.Variables.VariableSave CaptionText(GumProjectSave project) =>
        Component(project, "Widgets/Widget").DefaultState.Variables.Find(variable => variable.Name == "Caption.Text")!;

    private class GameWidgetRuntime : Gum.GueDeriving.ContainerRuntime
    {
        public GameWidgetRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
            : base()
        {
        }
    }

    [Fact]
    public void ButtonBehaviorRemoved_ARuntimeTypeTheGameRegistered_IsKeptByTheRebuild()
    {
        PreviewAccuracy3World world = Boot(widgetIsButton: true);
        ElementSaveExtensions.RegisterGueInstantiationType("Widgets/Widget", typeof(GameWidgetRuntime), overwriteIfAlreadyExists: true);

        world.Save(project => Component(project, "Widgets/Widget").Behaviors.Clear());

        world.Find("Widget1").ShouldBeOfType<GameWidgetRuntime>();
    }

    [Fact]
    public void ReloadThatThrowsAfterTheProjectSwap_PutsThePreviousProjectsRegistrationsBack()
    {
        PreviewAccuracy3World world = Boot(widgetIsButton: true);
        GumProjectSave before = ObjectFinder.Self.GumProjectSave!;
        world.Manager = new GumHotReloadManager(
            GumService.ApplyProjectTextureFilter,
            (_, _) => throw new System.InvalidOperationException("animation boom"),
            _ => { },
            () => world.Now)
        {
            RegisterProjectRuntimeTypes = Gum.Forms.FormsUtilities.ReregisterFromFileFormRuntimeDefaults
        };
        world.Manager.Start(world.Gumx);
        world.Manager.Stop();

        world.Save(project => Component(project, "Widgets/Widget").Behaviors.Clear());
        world.Settle();

        ObjectFinder.Self.GumProjectSave.ShouldBeSameAs(before);
        (Component(before, "Widgets/Widget").ToGraphicalUiElement() as InteractiveGue)!.FormsControlAsObject
            .ShouldBeOfType<Button>("the project in the finder still has the behavior, so the registrations must match it");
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
