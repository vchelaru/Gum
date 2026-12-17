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
        Component(project, "Widgets/Widget").DefaultState!.Variables.Find(variable => variable.Name == "Caption.Text")!;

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

    // ---- Matrix: every control behavior, added, removed, swapped and mixed, against a restart ----

    private const string NonFormsBehavior = "SoundBehavior";

    // Each control the test Widget (a container with a ColoredRectangle and a Text) can be built as. Excluded:
    // the popup marker, which picks no control, and the controls that need named parts the Widget lacks
    // (ComboBox, PasswordBox, Slider, TextBox, Window), which a restart cannot build either.
    private static readonly string[] _controlBehaviors =
    {
        StandardFormsBehaviorNames.ButtonBehaviorName,
        StandardFormsBehaviorNames.CheckBoxBehaviorName,
        StandardFormsBehaviorNames.ColorPickerBehaviorName,
        StandardFormsBehaviorNames.DialogBoxBehaviorName,
        StandardFormsBehaviorNames.ExpanderBehaviorName,
        StandardFormsBehaviorNames.ItemsControlBehaviorName,
        StandardFormsBehaviorNames.LabelBehaviorName,
        StandardFormsBehaviorNames.ListBoxBehaviorName,
        StandardFormsBehaviorNames.ListBoxItemBehaviorName,
        StandardFormsBehaviorNames.MenuBehaviorName,
        StandardFormsBehaviorNames.MenuItemBehaviorName,
        StandardFormsBehaviorNames.PanelBehaviorName,
        StandardFormsBehaviorNames.ProgressBarBehaviorName,
        StandardFormsBehaviorNames.RadioButtonBehaviorName,
        StandardFormsBehaviorNames.ScrollBarBehaviorName,
        StandardFormsBehaviorNames.ScrollViewerBehaviorName,
        StandardFormsBehaviorNames.SplitterBehaviorName,
        StandardFormsBehaviorNames.StackPanelBehaviorName,
        StandardFormsBehaviorNames.TabControlBehaviorName,
        StandardFormsBehaviorNames.TabItemBehaviorName,
        StandardFormsBehaviorNames.TabPageBehaviorName,
        StandardFormsBehaviorNames.ToggleBehaviorName,
        StandardFormsBehaviorNames.TooltipBehaviorName,
        StandardFormsBehaviorNames.UserControlBehaviorName,
    };

    /// <summary>
    /// One row: the behaviors the Widget component starts with, then the behaviors of each save. Toggling runs
    /// with the Widget shown directly and as an instance on a screen; the rest runs on the screen.
    /// </summary>
    public static IEnumerable<object[]> BehaviorSequences()
    {
        List<(string Name, string Shown, string[] Start, string[][] Saves)> sequences = new List<(string, string, string[], string[][])>();
        string[] none = new string[0];
        for (int i = 0; i < _controlBehaviors.Length; i++)
        {
            string x = _controlBehaviors[i];
            string y = _controlBehaviors[(i + 1) % _controlBehaviors.Length];
            foreach (string shown in new[] { "MainScreen", "Widgets/Widget" })
            {
                sequences.Add(("remove, re-add, toggle " + x, shown, new[] { x }, new[] { none, new[] { x }, none, new[] { x } }));
            }
            sequences.Add(("swap " + x + " / " + y, "MainScreen", new[] { x }, new[] { new[] { y }, new[] { x } }));
            sequences.Add(("mix " + x + " + " + y, "MainScreen", new[] { x }, new[] { new[] { x, y }, new[] { y }, new[] { x, y }, new[] { x } }));
            sequences.Add(("non-Forms beside " + x, "MainScreen", new[] { x }, new[] { new[] { x, NonFormsBehavior }, new[] { NonFormsBehavior }, new[] { x, NonFormsBehavior }, new[] { x } }));
        }
        sequences.Add(("swap CheckBox / Toggle", "MainScreen", new[] { StandardFormsBehaviorNames.CheckBoxBehaviorName }, new[] { new[] { StandardFormsBehaviorNames.ToggleBehaviorName }, new[] { StandardFormsBehaviorNames.CheckBoxBehaviorName } }));
        sequences.Add(("swap ListBox / ItemsControl", "MainScreen", new[] { StandardFormsBehaviorNames.ListBoxBehaviorName }, new[] { new[] { StandardFormsBehaviorNames.ItemsControlBehaviorName }, new[] { StandardFormsBehaviorNames.ListBoxBehaviorName } }));

        // The full matrix takes about two minutes, so CI runs an evenly spaced sample (the stride steps through
        // every kind of sequence); set GUM_FULL_SWEEPS=1 to run every row.
        int cases = SweepScale.Cases(sequences.Count, runFull: System.Environment.GetEnvironmentVariable("GUM_FULL_SWEEPS") == "1");
        double stride = (double)sequences.Count / cases;
        for (int sample = 0; sample < cases; sample++)
        {
            (string name, string shown, string[] start, string[][] saves) = sequences[(int)(sample * stride)];
            yield return new object[] { name, shown, start, saves };
        }
    }

    /// <summary>
    /// After every save the shown element's Widget is wrapped in the control a restart builds (or in none), and a
    /// cursor over it hovers, and for a button clicks, what it does after a restart.
    /// </summary>
    [Theory]
    [MemberData(nameof(BehaviorSequences))]
    public void BehaviorSequence_EverySave_MatchesARestart(string sequence, string shown, string[] start, string[][] saves)
    {
        PreviewAccuracy3World world = new PreviewAccuracy3World();
        _worlds.Add(world);
        GumProjectSave project = Baseline();
        SetWidgetBehaviors(project, start);
        world.Boot(project, shown);
        List<string> steps = new List<string> { Describe("boot", start, world, shown) };

        foreach (string[] behaviors in saves)
        {
            world.Save(saved => SetWidgetBehaviors(saved, behaviors));
            steps.Add(Describe("save", behaviors, world, shown));
        }

        List<string> wrong = steps.FindAll(step => step.StartsWith("WRONG"));
        wrong.ShouldBeEmpty(sequence + " shown in " + shown + ":\n" + string.Join("\n", steps));
    }

    private static string Describe(string step, string[] behaviors, PreviewAccuracy3World world, string shown)
    {
        string running = Probe(world.Screen, shown);
        string restart = world.OnAFreshLoad(fresh => Probe(fresh, shown), whenGone: "<gone>");
        bool expectsControl = System.Array.Exists(behaviors, name => StandardFormsBehaviorNames.All.Contains(name));
        bool ok = running == restart && (!expectsControl || !restart.StartsWith("none"));
        return (ok ? "ok    " : "WRONG ") + step + " [" + string.Join(",", behaviors) + "]: running " + running + ", restart " + restart;
    }

    private static void SetWidgetBehaviors(GumProjectSave project, string[] behaviors)
    {
        ComponentSave widget = Component(project, "Widgets/Widget");
        widget.Behaviors.Clear();
        foreach (string name in behaviors)
        {
            if (!project.Behaviors.Exists(behavior => behavior.Name == name))
            {
                project.Behaviors.Add(new BehaviorSave { Name = name });
            }
            widget.Behaviors.Add(new ElementBehaviorReference { BehaviorName = name });
        }
    }

    // The control the Widget is wrapped in, what a cursor over its middle hovers, and for a button whether a
    // press there raises Click.
    private static string Probe(GraphicalUiElement root, string shown)
    {
        GraphicalUiElement target = shown == "MainScreen" ? root.GetGraphicalUiElementByName("Widget1")! : root;
        object? control = (target as InteractiveGue)?.FormsControlAsObject;
        float x = target.AbsoluteLeft + target.GetAbsoluteWidth() / 2;
        float y = target.AbsoluteTop + target.GetAbsoluteHeight() / 2;

        Moq.Mock<Gum.Wireframe.ICursor> hover = Cursor(x, y, press: false);
        Walk(root, hover);
        string description = (control?.GetType().Name ?? "none") + ", hovers " + (hover.Object.VisualOver?.Name ?? "nothing");

        if (control is Gum.Forms.Controls.Primitives.ButtonBase button)
        {
            int clicks = 0;
            System.EventHandler count = (_, _) => clicks++;
            button.Click += count;
            Walk(root, Cursor(x, y, press: true));
            button.Click -= count;
            description += ", clicks " + clicks;
        }
        return description;
    }

    private static Moq.Mock<Gum.Wireframe.ICursor> Cursor(float x, float y, bool press)
    {
        Moq.Mock<Gum.Wireframe.ICursor> cursor = new Moq.Mock<Gum.Wireframe.ICursor>();
        cursor.SetupProperty(c => c.VisualOver);
        cursor.SetupProperty(c => c.WindowPushed);
        cursor.SetupProperty(c => c.VisualRightPushed);
        cursor.Setup(c => c.LastInputDevice).Returns(Gum.Wireframe.InputDevice.Mouse);
        cursor.Setup(c => c.X).Returns((int)x);
        cursor.Setup(c => c.Y).Returns((int)y);
        cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
        cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
        cursor.Setup(c => c.PrimaryPush).Returns(press);
        cursor.Setup(c => c.PrimaryDown).Returns(press);
        cursor.Setup(c => c.PrimaryClick).Returns(press);
        return cursor;
    }

    private static void Walk(GraphicalUiElement root, Moq.Mock<Gum.Wireframe.ICursor> cursor) =>
        GueInteractiveExtensionMethods.DoUiActivityRecursively(
            new List<GraphicalUiElement> { root }, cursor.Object, new Moq.Mock<IInputReceiverKeyboard>().Object, 0);
}
