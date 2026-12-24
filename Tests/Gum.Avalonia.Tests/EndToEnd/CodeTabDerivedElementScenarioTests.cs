using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Undo;
using Gum.Logic;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Generating a component also generates the ones deriving from it (#9498). A generated derived class is compared with
/// what <c>gumcli codegen</c> writes for the whole project, so nothing it depends on in its base may be left stale.
/// </summary>
[Trait("Category", "EndToEnd")]
public class CodeTabDerivedElementScenarioTests
{
    private const string Automatic = "GenerateAutomaticallyOnPropertyChange";
    private static readonly string[] DerivedNames = { "MidCard", "LeafCard", "DeepCard" };

    public static TheoryData<string, string> Edits
    {
        get
        {
            TheoryData<string, string> data = new TheoryData<string, string>();
            foreach (string library in new[] { "Gum Forms (recommended)", "MonoGame (deprecated)" })
            {
                foreach (string edit in new[] { "Add", "Delete", "RenameInstance", "Retype", "Reorder", "Expose", "RenameBase" })
                {
                    data.Add(library, edit);
                }
            }
            return data;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Edits))]
    public void EditingTheBase_ThenUndoAndRedo_WithAutomaticGeneration_KeepsDerivedClassesUpToDate(string library, string edit)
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
        AssertMatchesGumcli(code, "edit");

        code.Undo();
        Read(code).ShouldBe(before);
        AssertMatchesGumcli(code, "undo");

        code.Redo();
        Read(code).ShouldBe(after);
        AssertMatchesGumcli(code, "redo");
    }

    // A derived class's state does not write a variable its base hides and a behavior sets; once shown again it does.
    [AvaloniaTheory]
    [InlineData("Gum Forms (recommended)")]
    [InlineData("MonoGame (deprecated)")]
    public void ShowingAHiddenVariableOnInstances_ThenUndoAndRedo_UpdatesTheDerivedClassThatSetsIt(string library)
    {
        using CodeTabHarness code = new CodeTabHarness();
        BehaviorSave behavior = new BehaviorSave { Name = "LookBehavior" };
        behavior.ToolOnlyVariableReferences.Add("LookState = Visible ? \"On\" : \"Off\"");
        code.Project.Project.Behaviors.Add(behavior);
        code.Project.Project.BehaviorReferences.Add(new BehaviorReference { Name = "LookBehavior" });
        ComponentSave card = SetUp(code, library, derivedBehavior: Automatic, edit: (card, mid) =>
        {
            StateSaveCategory look = code.Project.AddCategory(card, "Look");
            code.Project.AddState(card, look, "On");
            code.Project.AddState(card, look, "Off");
            card.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "LookBehavior" });
            card.VariablesHiddenFromInstances.Add("LookState");
            card.DefaultState!.SetValue("LookState", "On", "Look");
            StateSaveCategory size = code.Project.AddCategory(mid, "Size");
            code.Project.AddState(mid, size, "Big").SetValue("LookState", "Off", "Look");
        });
        code.Select(card);
        code.PickComboItem("Generation Behavior", Automatic);
        code.ClickGenerate();
        string[] hidden = Read(code);
        AssertMatchesGumcli(code, "setup");

        code.Tree.Grid.PickRowMenuItem("LookState", "Show on Instances");

        string[] shown = Read(code);
        shown.ShouldNotBe(hidden);
        AssertMatchesGumcli(code, "show");

        code.Undo();
        Read(code).ShouldBe(hidden);
        AssertMatchesGumcli(code, "undo");

        code.Redo();
        Read(code).ShouldBe(shown);

        code.Tree.Grid.PickRowMenuItem("LookState", "Hide from Instances");
        Read(code).ShouldBe(hidden);
        AssertMatchesGumcli(code, "hide");
    }

    // The step also restores the value an instance in another component has for the renamed state.
    [AvaloniaTheory]
    [InlineData("Gum Forms (recommended)")]
    [InlineData("MonoGame (deprecated)")]
    public void RenamingAState_ThenUndoAndRedo_UpdatesTheComponentWhoseInstanceUsesIt(string library)
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        ComponentSave host = code.Project.AddComponent("Host");
        StateSaveCategory look = code.Project.AddCategory(card, "Look");
        code.Project.AddState(card, look, "On");
        code.Project.AddInstance(host, "CardInstance", "Card");
        host.DefaultState!.SetValue("CardInstance.LookState", "On", "Look");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration(library, "Fully in Code");
        foreach (ComponentSave component in new[] { card, host })
        {
            code.Select(component);
            code.PickComboItem("Generation Behavior", Automatic);
            code.ClickGenerate();
        }

        code.Select(card);
        code.Tree.States.Click(code.Tree.States.ItemFor("Look", "On"));
        code.Project.Dialogs.AnswerNextUserString("Active");
        code.Tree.States.Press(Key.F2, PhysicalKey.F2);
        look.States.Single().Name.ShouldBe("Active");
        code.Select(host);
        code.ClickGenerate();
        AssertMatchesGumcli(code, "rename");

        code.Select(card);
        code.Undo();
        host.DefaultState!.GetValue("CardInstance.LookState").ShouldBe("On");
        AssertMatchesGumcli(code, "undo");

        code.Redo();
        host.DefaultState!.GetValue("CardInstance.LookState").ShouldBe("Active");
        AssertMatchesGumcli(code, "redo");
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

    // They name the base class, so they would not compile with its old name.
    [AvaloniaFact]
    public void RenamingTheBase_ThenUndo_UpdatesManualDerivedClassesToo()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = SetUp(code, "Gum Forms (recommended)", derivedBehavior: "GenerateManually");
        code.Select(card);
        code.PickComboItem("Generation Behavior", Automatic);
        code.ClickGenerate();

        Edit(code, card, "RenameBase");
        AssertMatchesGumcli(code, "rename");

        code.Undo();
        AssertMatchesGumcli(code, "undo");
    }

    [AvaloniaFact]
    public void RenamingTheBase_ThenUndoAndRedo_UpdatesTheBaseInTheDerivedCustomFile()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = SetUp(code, "Gum Forms (recommended)", derivedBehavior: "GenerateManually");
        code.ViewModel.InheritanceLocation = InheritanceLocation.InCustomCode;
        code.Select(card);
        code.ClickGenerate();
        string midFile = code.CodeFile("Components/MidCard.cs");
        string leafFile = code.CodeFile("Components/LeafCard.cs");
        string mid = File.ReadAllText(midFile) + "// my Card code";
        File.WriteAllText(midFile, mid);
        mid.ShouldContain("partial class MidCard : global::Card\r\n");
        string leaf = File.ReadAllText(leafFile);
        string baseCode = File.ReadAllText(code.CodeFile("Components/Card.cs"));

        Edit(code, card, "RenameBase");
        string renamed = mid.Replace(": global::Card", ": global::Panel");
        File.ReadAllText(midFile).ShouldBe(renamed);
        File.ReadAllText(leafFile).ShouldBe(leaf);

        code.Undo();
        File.ReadAllText(midFile).ShouldBe(mid);
        File.ReadAllText(code.CodeFile("Components/Card.cs")).ShouldBe(baseCode);

        code.Redo();
        File.ReadAllText(midFile).ShouldBe(renamed);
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

    // Card holds A and B; MidCard adds Bg behind them, LeafCard adds nothing and DeepCard adds Own behind them all.
    private static ComponentSave SetUp(CodeTabHarness code, string library, string derivedBehavior,
        Action<ComponentSave, ComponentSave>? edit = null)
    {
        ComponentSave card = code.Project.AddComponent("Card");
        ComponentSave mid = code.Project.AddComponent("MidCard", "Card");
        ComponentSave leaf = code.Project.AddComponent("LeafCard", "MidCard");
        ComponentSave deep = code.Project.AddComponent("DeepCard", "LeafCard");
        // Adding to the base gives each derived component its inherited copy.
        code.Project.AddInstance(card, "A", "Rectangle");
        code.Project.AddInstance(card, "B", "Rectangle");
        leaf.GetInstance("A").ShouldNotBeNull();
        AddBehind(code, mid, "Bg");
        AddBehind(code, deep, "Own");
        // Overriding an inherited value makes the derived class name the inherited instance.
        leaf.DefaultState!.SetValue("A.X", 5f, "float");
        // Written only while A is a type that has it.
        leaf.DefaultState!.SetValue("A.StrokeWidth", 3f, "float");
        // Written only once Card exposes AWidth.
        leaf.DefaultState!.SetValue("AWidth", 7f, "float");
        edit?.Invoke(card, mid);
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration(library, "Fully in Code");
        foreach (ComponentSave derived in new[] { mid, leaf, deep })
        {
            code.Select(derived);
            code.PickComboItem("Generation Behavior", derivedBehavior);
        }
        return card;
    }

    private static void AddBehind(CodeTabHarness code, ComponentSave component, string name)
    {
        code.Project.AddInstance(component, name, "Rectangle");
        code.Project.SelectedState.SelectedInstance = component.GetInstance(name);
        Service<IReorderLogic>().MoveSelectedInstanceToBack();
    }

    private static void ClickInTree(CodeTabHarness code, ComponentSave component, InstanceSave instance)
    {
        code.Tree.TreeManager.RefreshUi();
        code.Tree.NodeFor(component).IsExpanded = true;
        code.Tree.Click(code.Tree.NodeFor(instance));
    }

    private static void Edit(CodeTabHarness code, ComponentSave card, string edit)
    {
        InstanceSave a = card.GetInstance("A")!;
        switch (edit)
        {
            case "Add":
                code.Tree.DropChipOn(ProjectTreeHarness.StandardChipData("Rectangle"), code.Tree.NodeFor(card), 0.5);
                card.Instances.Count.ShouldBe(3);
                break;
            case "Delete":
                ClickInTree(code, card, a);
                code.Project.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
                code.Tree.Press(Key.Delete, PhysicalKey.Delete);
                card.GetInstance("A").ShouldBeNull();
                break;
            case "RenameInstance":
                ClickInTree(code, card, a);
                code.Project.Dialogs.AnswerNextUserString("Renamed");
                code.Tree.Press(Key.F2, PhysicalKey.F2);
                a.Name.ShouldBe("Renamed");
                break;
            case "Retype":
                ClickInTree(code, card, a);
                code.Tree.Grid.PickComboItem("BaseType", "Text");
                a.BaseType.ShouldBe("Text");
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

    // Generates a copy of the project from nothing, so a stale file here stays stale for the next step.
    private static void AssertMatchesGumcli(CodeTabHarness code, string step)
    {
        code.Tree.SaveAll();
        string copy = Path.Combine(Path.GetTempPath(), "GumCodegenCopy_" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (string file in Directory.GetFiles(code.Project.ProjectFolder, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(copy, Path.GetRelativePath(code.Project.ProjectFolder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (!file.EndsWith(".Generated.cs", StringComparison.Ordinal))
                {
                    File.Copy(file, target);
                }
            }
            StringWriter error = new StringWriter();
            string project = Path.Combine(copy, Path.GetFileName(code.Project.ProjectFilePath));
            new HeadlessCodegenRunner().Run(project, elementNames: null, prune: false, new StringWriter(), error)
                .ShouldBe(0, error.ToString());

            SortedDictionary<string, string> actual = GeneratedFiles(code.CodeFolder);
            SortedDictionary<string, string> expected = GeneratedFiles(Path.Combine(copy, CodeTabHarness.CodeFolderName));
            actual.Keys.ShouldBe(expected.Keys, $"files after {step}");
            foreach ((string name, string text) in expected)
            {
                actual[name].ShouldBe(text, $"{name} after {step}");
            }
        }
        finally
        {
            Directory.Delete(copy, recursive: true);
        }
    }

    // Without the whole-project fallback file, which generating a single element does not write.
    private static SortedDictionary<string, string> GeneratedFiles(string folder) => new SortedDictionary<string, string>(
        Directory.GetFiles(folder, "*.Generated.cs", SearchOption.AllDirectories)
            .Where(file => Path.GetFileName(file) != "StandardElements.Generated.cs")
            .ToDictionary(file => Path.GetRelativePath(folder, file), File.ReadAllText), StringComparer.Ordinal);

    private static string[] Read(CodeTabHarness code) => DerivedNames
        .Select(name => File.ReadAllText(Directory.GetFiles(code.CodeFolder, name + "*.Generated.cs", SearchOption.AllDirectories).Single()))
        .ToArray();

    private static T Service<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();
}
