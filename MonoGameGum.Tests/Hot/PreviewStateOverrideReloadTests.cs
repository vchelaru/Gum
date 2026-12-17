#pragma warning disable CS0618
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using static MonoGameGum.Tests.Hot.PreviewAccuracyWorld;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// #9305 through Preview's own path: the tool saves a screen that sets <c>Widget1.Width</c> and assigns
/// <c>Widget1.&lt;Category&gt;State</c> to a state that sets Width; the hot reload runs, then <see cref="GumPreview.PreviewReloadPolicy"/>
/// rebuilds (and applies the tool's selected state) when it asks to. The running tree must equal a fresh restart of the
/// saved folder, where the explicit Width wins over the state. Covers the incremental path (default state selected) and
/// the rebuild path (a screen state selected), with and without a Forms Button behavior.
/// </summary>
public class PreviewStateOverrideReloadTests : BaseTestClass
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

    private PreviewAccuracy3World Boot(bool screenStateSelected, bool widgetIsButton = false, string categoryName = "Look")
    {
        PreviewAccuracy3World world = new PreviewAccuracy3World();
        if (screenStateSelected)
        {
            world.Selection = new PreviewSelectionMessage("MainScreen") { CategoryName = "Mode", StateName = "Alt" };
        }
        _worlds.Add(world);

        GumProjectSave project = Baseline();
        ComponentSave widget = Component(project, "Widgets/Widget");
        StdOwn(widget, "Container", "Width", 100f);
        StateSaveCategory look = widget.Categories.Single(category => category.Name == "Look");
        look.Name = categoryName;
        look.States.Single(state => state.Name == "Normal").Name = "Enabled";
        Set(look.States.Single(state => state.Name == "Highlighted"), "Width", "float", 300f);

        ScreenSave screen = MainScreen(project);
        Set(screen, "Widget1.Width", "float", 50f);
        StateSaveCategory mode = new StateSaveCategory { Name = "Mode" };
        StateSave alt = new StateSave { Name = "Alt", ParentContainer = screen };
        Set(alt, "Box.X", "float", 9f);
        mode.States.Add(alt);
        screen.Categories.Add(mode);

        if (widgetIsButton)
        {
            project.Behaviors.Add(new BehaviorSave { Name = StandardFormsBehaviorNames.ButtonBehaviorName });
            widget.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        }
        project.Initialize();

        world.Boot(project, "MainScreen");
        return world;
    }

    private static void AssignHighlighted(GumProjectSave project) => Set(MainScreen(project), "Widget1.LookState", "Look", "Highlighted");

    private static void ShouldMatchRestart(PreviewAccuracy3World world, PreviewVerdict2 verdict)
    {
        verdict.Differs.ShouldBeFalse(verdict.Explain());
        world.Find("Widget1")!.Width.ShouldBe(50f);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void StateAssigned_OverAnExplicitWidth_KeepsTheExplicitWidth(bool screenStateSelected, bool widgetIsButton)
    {
        PreviewAccuracy3World world = Boot(screenStateSelected, widgetIsButton);
        world.Find("Widget1")!.Width.ShouldBe(50f, "sanity: the explicit width at boot");

        PreviewVerdict2 verdict = world.Save(AssignHighlighted);

        ShouldMatchRestart(world, verdict);
    }

    // A Forms control's "*Category" states are put back after the reload writes its Forms properties
    // (BehaviorFormsPropertyApplier.ReapplyAuthoredCategoryStates); that pass must keep the explicit values too.
    [Theory]
    [InlineData("ButtonCategory", false)]
    [InlineData("ButtonCategory", true)]
    [InlineData("SizeCategory", false)]
    public void FormsCategoryStateAssigned_OnAButton_OverAnExplicitWidth_KeepsTheExplicitWidth(string categoryName, bool screenStateSelected)
    {
        PreviewAccuracy3World world = Boot(screenStateSelected, widgetIsButton: true, categoryName: categoryName);
        world.Find("Widget1")!.Width.ShouldBe(50f, "sanity: the explicit width at boot");

        PreviewVerdict2 verdict = world.Save(project => Set(MainScreen(project), "Widget1." + categoryName + "State", categoryName, "Highlighted"));

        ShouldMatchRestart(world, verdict);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StateAssigned_ThenAnUnrelatedSave_KeepsTheExplicitWidth(bool screenStateSelected)
    {
        PreviewAccuracy3World world = Boot(screenStateSelected);
        world.Save(AssignHighlighted);

        PreviewVerdict2 verdict = world.Save(project => Std(MainScreen(project), "Box", "X", 44f));

        ShouldMatchRestart(world, verdict);
    }
}
