#pragma warning disable CS0618
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using GumRuntime;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using static MonoGameGum.Tests.Hot.PreviewAccuracyWorld;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// Gaps named on #9342 (same class as #9308): a code-set value on a variable a categorized state sets must survive
/// a reload that did not change that variable. (a) the container writes the variable through an exposed alias;
/// (b) a Forms control's "*Category" state is re-set by BehaviorFormsPropertyApplier after a Forms property edit.
/// </summary>
public class HotReloadStateCodeValueGapTests : BaseTestClass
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

    private PreviewAccuracy3World Boot(Action<GumProjectSave> setup)
    {
        PreviewAccuracy3World world = new PreviewAccuracy3World();
        _worlds.Add(world);
        GumProjectSave project = Baseline();
        setup(project);
        project.Initialize();
        world.Boot(project, "MainScreen");
        return world;
    }

    private static ColoredRectangleRuntime Fill(PreviewAccuracy3World world) =>
        (ColoredRectangleRuntime)world.Find("Widget1")!.GetGraphicalUiElementByName("Fill")!;

    private static void UnrelatedEdit(GumProjectSave p) => Std(MainScreen(p), "Box", "X", 44f);

    // ---- (a) exposed alias: Widget exposes Fill.Red as FillRed; screen sets Widget1.FillRed and assigns Highlighted ----

    private static void AliasSetup(GumProjectSave p)
    {
        ComponentSave widget = Component(p, "Widgets/Widget");
        widget.DefaultState!.Variables.Single(v => v.Name == "Fill.Red").ExposedAsName = "FillRed";
        Set(MainScreen(p), "Widget1.LookState", "Look", "Highlighted");
        Set(MainScreen(p), "Widget1.FillRed", "int", 200);
    }

    [Fact]
    public void Alias_CodeValue_SurvivesAnUnrelatedEdit()
    {
        PreviewAccuracy3World world = Boot(AliasSetup);
        Fill(world).Red = 99;

        world.Save(UnrelatedEdit);

        Fill(world).Red.ShouldBe(99);
    }

    [Fact]
    public void Alias_Edited_MatchesRestart()
    {
        PreviewAccuracy3World world = Boot(AliasSetup);
        Fill(world).Red = 99;

        PreviewVerdict2 verdict = world.Save(p => Set(MainScreen(p), "Widget1.FillRed", "int", 210));

        verdict.Differs.ShouldBeFalse(verdict.Explain());
        Fill(world).Red.ShouldBe(210);
    }

    // ---- (b) Forms "*Category" state re-set after a Forms property edit ----

    private static void FormsSetup(GumProjectSave p)
    {
        BehaviorSave button = new BehaviorSave { Name = StandardFormsBehaviorNames.ButtonBehaviorName };
        button.FormsProperties.Add(new VariableSave { Name = "ToolTip", Type = "string" });
        p.Behaviors.Add(button);
        ComponentSave widget = Component(p, "Widgets/Widget");
        widget.Behaviors.Add(new ElementBehaviorReference { BehaviorName = button.Name });
        widget.Categories.Single(c => c.Name == "Look").Name = "SizeCategory";
        Set(MainScreen(p), "Widget1.SizeCategoryState", "SizeCategory", "Highlighted");
    }

    [Fact]
    public void FormsCategoryState_CodeValue_SurvivesAnUnrelatedEdit()
    {
        PreviewAccuracy3World world = Boot(FormsSetup);
        Fill(world).Red.ShouldBe(40, "sanity: the state's value at boot");
        Fill(world).Red = 99;

        world.Save(UnrelatedEdit);

        Fill(world).Red.ShouldBe(99);
    }

    [Fact]
    public void FormsCategoryState_CodeValue_SurvivesAFormsPropertyEdit()
    {
        PreviewAccuracy3World world = Boot(FormsSetup);
        Fill(world).Red.ShouldBe(40, "sanity: the state's value at boot");
        Fill(world).Red = 99;

        ColoredRectangleRuntime before = Fill(world);

        PreviewVerdict2 verdict = world.Save(p => Set(MainScreen(p), "Widget1.ToolTip", "string", "hi"));

        Fill(world).ShouldBeSameAs(before, "the reload diffed in place, no rebuild");
        verdict.Result!.MatchesRestart.ShouldBeTrue();
        Fill(world).Red.ShouldBe(99);
    }
}
