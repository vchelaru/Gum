#pragma warning disable CS0618
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.StateAnimation.Runtime;
using Gum.StateAnimation.SaveClasses;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;
using static MonoGameGum.Tests.Hot.PreviewAccuracyWorld;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// What a visual already on screen gets and keeps when its component changes its base type, and that the
/// <see cref="HotReloadIssueKind.ComponentBaseTypeChanged"/> message names what it keeps (#9719).
/// </summary>
public class HotReloadBaseTypeChangeTests : BaseTestClass
{
    private readonly PreviewAccuracy3World _world = new PreviewAccuracy3World();

    public override void Dispose()
    {
        _world.Dispose();
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private static void SetWidgetBase(GumProjectSave project, string baseType) =>
        Component(project, "Widgets/Widget").BaseType = baseType;

    // Kept is Widget1 as the reload left it, which a running game goes on showing. Rebuilt is Widget1 after
    // Preview rebuilt the screen from the reloaded project, which is what a restart shows.
    private (GraphicalUiElement Kept, GraphicalUiElement Rebuilt, string Message) ReloadWidget(GumProjectSave project, string newBase)
    {
        _world.Boot(project);
        GraphicalUiElement kept = _world.Find("Widget1")!;

        PreviewVerdict2 verdict = _world.Save(saved => SetWidgetBase(saved, newBase));

        GraphicalUiElement rebuilt = _world.Find("Widget1")!;
        rebuilt.ShouldNotBeSameAs(kept, "sanity: Preview rebuilt the screen");
        return (kept, rebuilt, BaseChangeMessage(verdict.Result!));
    }

    private static string BaseChangeMessage(HotReloadResult result) =>
        result.Issues.Single(issue => issue.Kind == HotReloadIssueKind.ComponentBaseTypeChanged).Message;

    [Fact]
    public void BaseTypeChanged_KeepsTheExposedVariablesTheVisualWasBuiltWith()
    {
        GumProjectSave project = Baseline();
        ComponentSave other = NewComponent("Widgets/Other");
        AddInstance(other, "Dot", "ColoredRectangle");
        Std(other, "Dot", "Red", 60);
        other.DefaultState!.Variables.Single(variable => variable.Name == "Dot.Red").ExposedAsName = "DotRed";
        project.Components.Add(other);

        (GraphicalUiElement kept, GraphicalUiElement rebuilt, string message) = ReloadWidget(project, "Widgets/Other");
        kept.SetProperty("DotRed", 99);
        rebuilt.SetProperty("DotRed", 99);

        ((ColoredRectangleRuntime)rebuilt.GetGraphicalUiElementByName("Dot")!).Red.ShouldBe(99);
        ((ColoredRectangleRuntime)kept.GetGraphicalUiElementByName("Dot")!).Red.ShouldBe(60, "the new base's instance is there, its exposed name is not");
        message.ShouldContain("exposed variables");
    }

    [Fact]
    public void BaseTypeChanged_KeepsTheFormsControlTheVisualWasBuiltWith()
    {
        GumProjectSave project = Baseline();
        project.Behaviors.Add(new BehaviorSave { Name = StandardFormsBehaviorNames.ButtonBehaviorName });
        ComponentSave other = NewComponent("Widgets/Other");
        other.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        project.Components.Add(other);

        (GraphicalUiElement kept, GraphicalUiElement rebuilt, string message) = ReloadWidget(project, "Widgets/Other");

        ((InteractiveGue)rebuilt).FormsControlAsObject.ShouldBeOfType<Button>("a component with no Forms behavior builds as its base does");
        ((InteractiveGue)kept).FormsControlAsObject.ShouldBeNull();
        message.ShouldContain("Forms control");
    }

    [Fact]
    public void BaseTypeChanged_KeepsTheVisualTypeTheVisualWasBuiltWith()
    {
        (GraphicalUiElement kept, GraphicalUiElement rebuilt, string message) = ReloadWidget(Baseline(), "Text");

        rebuilt.RenderableComponent.ShouldBeAssignableTo<IText>();
        kept.RenderableComponent.ShouldNotBeAssignableTo<IText>();
        message.ShouldContain("visual type");
    }

    [Fact]
    public void BaseTypeChanged_ToAnotherRootStandard_KeepsTheDefaultValuesOfTheOldVisualType()
    {
        (GraphicalUiElement kept, GraphicalUiElement rebuilt, string message) = ReloadWidget(Baseline(), "ColoredRectangle");

        rebuilt.Width.ShouldBe(50);
        kept.Width.ShouldBe(150);
        message.ShouldContain("default values");
    }

    [Fact]
    public void BaseTypeChanged_ToAStandardThatIgnoresTheCursor_KeepsReactingToIt()
    {
        (GraphicalUiElement kept, GraphicalUiElement rebuilt, string message) = ReloadWidget(Baseline(), "Text");

        ((InteractiveGue)rebuilt).HasEvents.ShouldBeFalse();
        ((InteractiveGue)kept).HasEvents.ShouldBeTrue();
        message.ShouldContain("default values");
    }

    [Fact]
    public void BaseTypeChanged_ToABaseWithNoAnimations_DropsTheOldBasesAnimations()
    {
        _world.Boot(Baseline(), assets: WriteSpin);
        GraphicalUiElement kept = _world.Find("Widget1")!;
        kept.GetAnimation("Spin").ShouldNotBeNull("sanity: inherited from the old base");

        _world.Save(project => SetWidgetBase(project, "Container"));

        _world.Find("Widget1")!.Animations.ShouldBeNull("sanity: a rebuilt visual has none");
        kept.Animations.ShouldBeNull();
    }

    [Fact]
    public void BaseTypeChanged_ToABaseWithNoAnimations_KeepsTheOldBasesAnimationOnAVisualGivenItInCode()
    {
        _world.Boot(Baseline(), assets: WriteSpin);
        GraphicalUiElement widget = _world.Find("Widget1")!;
        GraphicalUiElement screen = widget.ElementGueContainingThis!;
        AnimationRuntime spin = widget.GetAnimation("Spin")!;
        screen.Animations.ShouldBeNull("sanity: the project has none for the screen");
        screen.Animations = new List<AnimationRuntime> { spin };

        _world.Save(project => SetWidgetBase(project, "Container"));

        widget.Animations.ShouldBeNull("sanity: the reload reached the old screen");
        screen.Animations.ShouldBe(new[] { spin });
    }

    // Gives the component Widget1's component derives from a Spin animation.
    private static void WriteSpin(string directory)
    {
        ElementAnimationsSave animations = new ElementAnimationsSave { ElementName = "Widgets/Base" };
        animations.Animations.Add(new AnimationSave { Name = "Spin" });
        string path = Path.Combine(directory, "Components", "Widgets", "BaseAnimations.ganx");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        animations.Save(path);
    }

    [Fact]
    public void BaseTypeChanged_InheritedValuesAndLaterEditsOfThem_ReachTheVisual()
    {
        // No Preview here, so the same visual takes both reloads.
        using PreviewAccuracyWorld game = new PreviewAccuracyWorld();
        game.Boot();
        GraphicalUiElement widget = game.Find("Widget1")!;
        Action<GumProjectSave> OtherAt(float x) => project =>
        {
            ComponentSave other = NewComponent("Widgets/Other");
            Set(other, "X", "float", x);
            project.Components.Add(other);
            SetWidgetBase(project, "Widgets/Other");
        };

        game.Save(OtherAt(21f));
        widget.X.ShouldBe(21f);

        PreviewVerdict verdict = game.Save(OtherAt(33f));
        widget.X.ShouldBe(33f);
        game.Find("Widget1").ShouldBeSameAs(widget);
        BaseChangeMessage(verdict.Result).ShouldNotContain("inherits");
    }
}
