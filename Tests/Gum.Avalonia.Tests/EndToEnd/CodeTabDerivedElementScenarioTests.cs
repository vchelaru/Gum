using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.Dialogs;
using Gum.Managers;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Undo;
using Gum.Logic;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Generating a component also generates the ones deriving from it (#9498). A generated derived class is compared with
/// what generating the whole project writes, so nothing it depends on in its base may be left stale.
/// </summary>
[Trait("Category", "EndToEnd")]
public class CodeTabDerivedElementScenarioTests
{
    private const string Automatic = "GenerateAutomaticallyOnPropertyChange";
    private static readonly string[] DerivedNames = { "MidCard", "LeafCard" };

    public static TheoryData<string, string> Edits
    {
        get
        {
            TheoryData<string, string> data = new TheoryData<string, string>();
            foreach (string library in new[] { "Gum Forms (recommended)", "MonoGame (deprecated)" })
            {
                foreach (string edit in new[] { "Add", "Delete", "RenameInstance", "Reorder", "Expose", "RenameBase" })
                {
                    data.Add(library, edit);
                }
            }
            return data;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Edits))]
    public void EditingTheBase_WithAutomaticGeneration_KeepsDerivedClassesUpToDate(string library, string edit)
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = SetUp(code, library, derivedBehavior: Automatic);
        code.Select(card);
        code.PickComboItem("Generation Behavior", Automatic);
        code.ClickGenerate();
        string[] before = Read(code);

        Edit(code, card, edit);

        string[] after = Read(code);
        after.ShouldNotBe(before);
        code.ClickButton("All");
        code.ClickGenerate();
        after.ShouldBe(Read(code));
    }

    [AvaloniaFact]
    public void GenerateButton_GeneratesManualDerivedClasses_ButAnAutomaticEditDoesNot()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = SetUp(code, "Gum Forms (recommended)", derivedBehavior: "GenerateManually");
        code.Select(card);
        code.PickComboItem("Generation Behavior", Automatic);
        code.ClickGenerate();
        string[] before = Read(code);
        // Sending an inherited instance to the back changes the order a derived class writes.
        code.Project.AddInstance(card, "C", "Rectangle");
        Edit(code, card, "Reorder");
        Read(code).ShouldBe(before);

        code.Select(card);
        code.ClickGenerate();

        Read(code).ShouldNotBe(before);
    }

    [AvaloniaFact]
    public void GenerateButton_LeavesAnUnchangedDerivedFileUnwritten()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = SetUp(code, "Gum Forms (recommended)", derivedBehavior: "GenerateManually");
        code.Select(card);
        code.ClickGenerate();
        string file = code.CodeFile("Components/MidCard.Generated.cs");
        DateTime old = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, old);

        code.ClickGenerate();

        File.GetLastWriteTimeUtc(file).ShouldBe(old);
    }

    // Card holds A and B; MidCard adds Bg behind them and LeafCard adds nothing.
    private static ComponentSave SetUp(CodeTabHarness code, string library, string derivedBehavior)
    {
        ComponentSave card = code.Project.AddComponent("Card");
        ComponentSave mid = code.Project.AddComponent("MidCard", "Card");
        ComponentSave leaf = code.Project.AddComponent("LeafCard", "MidCard");
        // Adding to the base gives each derived component its inherited copy.
        code.Project.AddInstance(card, "A", "Rectangle");
        code.Project.AddInstance(card, "B", "Rectangle");
        leaf.GetInstance("A").ShouldNotBeNull();
        code.Project.AddInstance(mid, "Bg", "Rectangle");
        code.Project.SelectedState.SelectedInstance = mid.GetInstance("Bg");
        Service<IReorderLogic>().MoveSelectedInstanceToBack();
        // Overriding an inherited value makes the derived class name the inherited instance.
        leaf.DefaultState!.SetValue("A.X", 5f, "float");
        // Written only once Card exposes AWidth.
        leaf.DefaultState!.SetValue("AWidth", 7f, "float");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration(library, "Fully in Code");
        foreach (ComponentSave derived in new[] { mid, leaf })
        {
            code.Select(derived);
            code.PickComboItem("Generation Behavior", derivedBehavior);
        }
        return card;
    }

    private static void Edit(CodeTabHarness code, ComponentSave card, string edit)
    {
        InstanceSave a = card.GetInstance("A")!;
        switch (edit)
        {
            case "Add":
                code.Project.AddInstance(card, "C", "Rectangle");
                break;
            case "Delete":
                Service<IDeleteLogic>().RemoveInstance(a, card);
                break;
            case "RenameInstance":
                code.Tree.TreeManager.RefreshUi();
                code.Tree.NodeFor(card).IsExpanded = true;
                code.Tree.Click(code.Tree.NodeFor(a));
                code.Project.Dialogs.AnswerNextUserString("Renamed");
                code.Tree.Press(Key.F2, PhysicalKey.F2);
                a.Name.ShouldBe("Renamed");
                break;
            case "Reorder":
                code.Project.SelectedState.SelectedInstance = card.Instances[^1];
                Service<IReorderLogic>().MoveSelectedInstanceToBack();
                break;
            case "Expose":
                code.Project.SelectedState.SelectedInstance = a;
                Service<IExposeVariableService>().ExposeVariable(a, "Width", "AWidth").Succeeded.ShouldBeTrue();
                break;
            case "RenameBase":
                code.Project.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = "Panel"; return true; });
                code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
                code.Select(card);
                code.Tree.Press(Key.F2, PhysicalKey.F2);
                card.Name.ShouldBe("Panel");
                break;
            default:
                throw new ArgumentException(edit);
        }
    }

    private static string[] Read(CodeTabHarness code) => DerivedNames
        .Select(name => File.ReadAllText(Directory.GetFiles(code.CodeFolder, name + "*.Generated.cs", SearchOption.AllDirectories).Single()))
        .ToArray();

    private static T Service<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();
}
