using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.ImportPlugin.Manager;
using Gum.ProjectServices.Editing;
using Gum.Undo;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9564, #9573: an edit in a base or a derived component undoes to exactly what every element of the chain was
/// before it, and redo repeats it exactly, also when a derived component has its own instance of the same name.
/// </summary>
[Trait("Category", "EndToEnd")]
public class BaseAndDerivedUndoScenarioTests
{
    // What the tool names the first Rectangle added to an element.
    private const string AddedName = "RectangleInstance";

    // Card <- BigCard <- HugeCard. BigCard has its own Own, Loose, Shared (which Card has too) and AddedName, HugeCard its own Deep.
    private sealed record Cards(ComponentSave Card, ComponentSave BigCard, ComponentSave HugeCard)
    {
        public ComponentSave[] All => new[] { Card, BigCard, HugeCard };
    }

    private static Cards Build(ProjectTreeHarness tree)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        foreach (string name in new[] { "Back", "Middle", "Front", "Shared" })
        {
            tree.Project.AddInstance(card, name, "Rectangle");
        }
        card.GetDefaultStateOrThrow().SetValue("Middle.X", 3f, "float");

        ComponentSave bigCard = AddDerived(tree, "BigCard", "Card");
        foreach (string name in new[] { "Own", AddedName })
        {
            tree.Project.AddInstance(bigCard, name, "Rectangle");
            bigCard.GetDefaultStateOrThrow().SetValue(name + ".X", 5f, "float");
        }
        // Loose sets no Parent, so it takes the one an instance of that name has in Card.
        tree.Project.AddInstance(bigCard, "Loose", "Rectangle");
        bigCard.GetInstance("Shared")!.DefinedByBase = false;
        bigCard.GetInstance("Shared")!.BaseType = "Text";
        bigCard.GetDefaultStateOrThrow().SetValue("Shared.X", 6f, "float");
        bigCard.GetDefaultStateOrThrow().SetValue("Own.Parent", "Front", "string");
        bigCard.GetDefaultStateOrThrow().SetValue("Middle.Y", 4f, "float");
        StateSaveCategory looks = tree.Project.AddCategory(bigCard, "Looks");
        tree.Project.AddState(bigCard, looks, "Wide").SetValue("Own.Width", 80f, "float");

        ComponentSave hugeCard = AddDerived(tree, "HugeCard", "BigCard");
        tree.Project.AddInstance(hugeCard, "Deep", "Rectangle");
        hugeCard.GetDefaultStateOrThrow().SetValue("Own.Y", 9f, "float");
        hugeCard.GetDefaultStateOrThrow().SetValue("Shared.Y", 9f, "float");
        hugeCard.GetDefaultStateOrThrow().SetValue(AddedName + ".Y", 9f, "float");
        hugeCard.Instances.Reverse();

        ComponentSave other = tree.Project.AddComponent("Other");
        tree.Project.AddInstance(other, "Own", "Rectangle");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(other));
        return new Cards(card, bigCard, hugeCard);
    }

    private static ComponentSave AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(derived);
        return derived;
    }

    private static void Select(ProjectTreeHarness tree, ComponentSave element, string name) =>
        tree.Click(tree.NodeFor(element.GetInstance(name)!));

    private static void Drag(ProjectTreeHarness tree, ComponentSave from, string name, ComponentSave to, string target)
    {
        Select(tree, from, name);
        tree.Drag(tree.NodeFor(from.GetInstance(name)!), tree.NodeFor(to.GetInstance(target)!));
    }

    private static void Copy(ProjectTreeHarness tree, ComponentSave from, string name, ComponentSave to, Key copyOrCut)
    {
        Select(tree, from, name);
        tree.Press(copyOrCut, copyOrCut == Key.C ? PhysicalKey.C : PhysicalKey.X, RawInputModifiers.Control);
        tree.Click(tree.NodeFor(to));
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
    }

    private static void SetInGrid(ProjectTreeHarness tree, ComponentSave element, string name, string member, string value)
    {
        Select(tree, element, name);
        if (member == "BaseType")
        {
            tree.Grid.PickComboItem(member, value);
        }
        else
        {
            tree.Grid.TypeAndEnter(member, value);
        }
    }

    private static void Delete(ProjectTreeHarness tree, ComponentSave element, string name)
    {
        Select(tree, element, name);
        tree.Dialogs.AnswerNext<Gum.Services.Dialogs.DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
    }

    private static void MoveUp(ProjectTreeHarness tree, ComponentSave element, string name)
    {
        Select(tree, element, name);
        tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
    }

    private static void Do(ProjectTreeHarness tree, Cards cards, string gesture)
    {
        (ComponentSave card, ComponentSave bigCard, ComponentSave hugeCard) = cards;
        switch (gesture)
        {
            case "add to the base": tree.DropChipOn(ProjectTreeHarness.StandardChipData("Rectangle"), tree.NodeFor(card), 0.5); break;
            case "add to the middle": tree.DropChipOn(ProjectTreeHarness.StandardChipData("Rectangle"), tree.NodeFor(bigCard), 0.5); break;
            case "drag derived into base": Drag(tree, bigCard, "Own", card, "Front"); break;
            case "drag deepest into base": Drag(tree, hugeCard, "Deep", card, "Front"); break;
            case "drag inherited into base": Drag(tree, hugeCard, "Own", card, "Front"); break;
            case "drag unset into base": Drag(tree, bigCard, "Loose", card, "Front"); break;
            case "drag within the base": Drag(tree, card, "Middle", card, "Front"); break;
            case "drag base into derived": Drag(tree, card, "Middle", bigCard, "Own"); break;
            case "paste derived into base": Copy(tree, bigCard, "Own", card, Key.C); break;
            case "paste base into derived": Copy(tree, card, "Middle", bigCard, Key.C); break;
            case "cut derived, paste into base": Copy(tree, bigCard, "Own", card, Key.X); break;
            case "cut base, paste into derived": Copy(tree, card, "Middle", bigCard, Key.X); break;
            case "add own to base":
                Select(tree, bigCard, "Own");
                tree.RightClick(tree.NodeFor(bigCard.GetInstance("Own")!));
                tree.PickMenu("Add \"Own\" to base");
                break;
            case "rename in the base": SetInGrid(tree, card, "Middle", "Name", "Renamed"); break;
            case "rename in the middle": SetInGrid(tree, bigCard, "Own", "Name", "Renamed"); break;
            case "rename in the base to a derived name": SetInGrid(tree, card, "Middle", "Name", "Own"); break;
            case "rename shared": SetInGrid(tree, card, "Shared", "Name", "Renamed"); break;
            case "delete in the base": Delete(tree, card, "Middle"); break;
            case "delete in the middle": Delete(tree, bigCard, "Own"); break;
            case "delete shared": Delete(tree, card, "Shared"); break;
            case "retype in the base": SetInGrid(tree, card, "Middle", "BaseType", "Container"); break;
            case "retype shared": SetInGrid(tree, card, "Shared", "BaseType", "Container"); break;
            case "reorder in the base": MoveUp(tree, card, "Middle"); break;
            case "reorder shared": MoveUp(tree, card, "Shared"); break;
            case "change the middle's base type":
                tree.Click(tree.NodeFor(bigCard));
                tree.Grid.PickComboItem("BaseType", "Other");
                break;
            default: throw new ArgumentException(gesture);
        }
    }

    // What the tool holds in memory, and what the tree shows, for each element.
    private static string Describe(ProjectTreeHarness tree, Cards cards) => string.Join("\n", cards.All.Select(element =>
        $"{element.Name} : {element.BaseType} [{string.Join(", ", element.Instances.Select(item => $"{item.Name} {item.BaseType}{(item.DefinedByBase ? " inherited" : "")}"))}]" +
        $" tree {Rows(tree.NodeFor(element))}"));

    private static void ShouldShowWhatWasSaved(ProjectTreeHarness tree) =>
        ProjectOracles.AssertTreeMatchesSavedProject(tree.TreeManager, tree.Project.ProjectFilePath);

    private static string Rows(GumTreeNode node) =>
        "(" + string.Join(", ", node.Nodes.Select(child => child.Text + (child.Nodes.Any() ? Rows(child) : ""))) + ")";

    [AvaloniaTheory]
    [InlineData("add to the base")]
    [InlineData("add to the middle")]
    [InlineData("drag derived into base")]
    [InlineData("drag deepest into base")]
    [InlineData("drag inherited into base")]
    [InlineData("drag unset into base")]
    [InlineData("drag within the base")]
    [InlineData("drag base into derived")]
    [InlineData("paste derived into base")]
    [InlineData("paste base into derived")]
    [InlineData("cut derived, paste into base", 2)]
    [InlineData("cut base, paste into derived", 2)]
    [InlineData("add own to base", 2)]
    [InlineData("rename in the base")]
    [InlineData("rename in the middle")]
    [InlineData("rename in the base to a derived name")]
    [InlineData("rename shared")]
    [InlineData("delete in the base")]
    [InlineData("delete in the middle")]
    [InlineData("delete shared")]
    [InlineData("retype in the base")]
    [InlineData("retype shared")]
    [InlineData("reorder in the base")]
    [InlineData("reorder shared")]
    [InlineData("change the middle's base type")]
    public void Undo_RestoresTheWholeChain_AndRedoRepeatsTheEdit(string gesture, int steps = 1)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        string before = Describe(tree, cards);
        int stepsBefore = tree.UndoManager.History.UndoIndex;

        Do(tree, cards, gesture);
        ShouldShowWhatWasSaved(tree);
        ProjectFileSnapshot filesAfter = tree.SnapshotFiles();
        string after = Describe(tree, cards);
        after.ShouldNotBe(before);
        (tree.UndoManager.History.UndoIndex - stepsBefore).ShouldBe(steps);

        // Twice: a redo that repeats the edit in another way shows in the undo after it.
        for (int round = 1; round <= 2; round++)
        {
            for (int i = 0; i < steps; i++)
            {
                tree.Undo();
            }
            Describe(tree, cards).ShouldBe(before, $"after undo {round}");
            tree.SnapshotFiles().ShouldMatch(filesBefore, $"after undo {round}");
            ShouldShowWhatWasSaved(tree);

            for (int i = 0; i < steps; i++)
            {
                tree.Redo();
            }
            Describe(tree, cards).ShouldBe(after, $"after redo {round}");
            tree.SnapshotFiles().ShouldMatch(filesAfter, $"after redo {round}");
            ShouldShowWhatWasSaved(tree);
        }
        for (int i = 0; i < steps; i++)
        {
            tree.Undo();
        }
        tree.AssertOracles();
    }

    private static string FileOf(ProjectTreeHarness tree, string name) =>
        Path.Combine(tree.Project.ProjectFolder, "Components", name + ".gucx");

    private static ComponentSave Live(ProjectTreeHarness tree, string name) =>
        tree.Project.Project.Components.Single(item => item.Name == name);

    // Changes X of BigCard's Own in its file, as another program would, and lets the tool pick it up.
    private static void ChangeOwnXOnDisk(ProjectTreeHarness tree, string element, string from, string to)
    {
        string text = File.ReadAllText(FileOf(tree, element));
        text.ShouldContain($">{from}</Value>");
        File.WriteAllText(FileOf(tree, element), text.Replace($">{from}</Value>", $">{to}</Value>"));
        TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>().ReactToFileChanged(new FilePath(FileOf(tree, element)));
    }

    private static void Import(ProjectTreeHarness tree, string copyOf, string name, string baseType)
    {
        ComponentSave source = Live(tree, copyOf);
        string text = File.ReadAllText(FileOf(tree, copyOf))
            .Replace($"<Name>{copyOf}</Name>", $"<Name>{name}</Name>")
            .Replace($"<BaseType>{source.BaseType}</BaseType>", $"<BaseType>{baseType}</BaseType>");
        File.WriteAllText(FileOf(tree, name), text);
        TestAppBuilder.Services.GetRequiredService<IImportLogic>().ImportComponent(new FilePath(FileOf(tree, name)));
    }

    private static string Instances(ElementSave element) => string.Join(", ", element.Instances
        .Select(item => $"{item.Name} {item.BaseType} {item.DefinedByBase}").OrderBy(text => text, StringComparer.Ordinal));

    [AvaloniaTheory]
    [InlineData("add to the base", false)]
    [InlineData("rename in the base", false)]
    [InlineData("delete in the base", false)]
    [InlineData("retype in the base", false)]
    [InlineData("add to the base", true)]
    [InlineData("rename in the base", true)]
    [InlineData("delete in the base", true)]
    [InlineData("retype in the base", true)]
    public void UndoAndRedo_AlsoReachDerivedComponentsTheStepDoesNotHold(string gesture, bool reloads)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        // Not in the way of the added instance, which these check in every component.
        if (gesture == "add to the base")
        {
            Delete(tree, cards.BigCard, AddedName);
        }
        Dictionary<string, string> before = cards.All.ToDictionary(item => item.Name, Instances);
        Do(tree, cards, gesture);
        Dictionary<string, string> after = cards.All.ToDictionary(item => item.Name, Instances);
        string? middle = gesture == "rename in the base" ? "Renamed" : gesture == "delete in the base" ? null : "Middle";

        List<string> copies = new List<string> { "BigCard", "HugeCard" };
        if (reloads)
        {
            ChangeOwnXOnDisk(tree, "BigCard", "5", "55");
            ChangeOwnXOnDisk(tree, "HugeCard", "9", "99");
            Live(tree, "BigCard").ShouldNotBeSameAs(cards.BigCard);
        }
        else
        {
            Import(tree, "BigCard", "NewBigCard", "Card");
            Import(tree, "HugeCard", "NewHugeCard", "NewBigCard");
            copies.AddRange(new[] { "NewBigCard", "NewHugeCard" });
        }

        void ShouldMatch(Dictionary<string, string> expected, string? middleName, string when)
        {
            foreach (string name in copies)
            {
                ComponentSave live = Live(tree, name);
                Instances(live).ShouldBe(expected[name.Replace("New", "")], $"{name} {when}");
                Instances(tree.Grid.ReadSaved(live)).ShouldBe(Instances(live), $"{name}'s file {when}");
                bool isBig = name.EndsWith("BigCard");
                string own = isBig ? "Own.X" : "Own.Y";
                float ownValue = (isBig, reloads) switch { (true, true) => 55f, (true, false) => 5f, (false, true) => 99f, _ => 9f };
                live.GetDefaultStateOrThrow().GetValue(own).ShouldBe(ownValue, $"{name} {when}");
                tree.Grid.ReadSaved(live).GetDefaultStateOrThrow().GetValue(own).ShouldBe(ownValue, $"{name}'s file {when}");
                if (middleName != null && isBig && gesture != "delete in the base")
                {
                    live.GetDefaultStateOrThrow().GetValue(middleName + ".Y").ShouldBe(4f, $"{name} {when}");
                }
            }
            ShouldShowWhatWasSaved(tree);
        }

        for (int round = 1; round <= 2; round++)
        {
            tree.Undo();
            Instances(cards.Card).ShouldBe(before["Card"]);
            ShouldMatch(before, "Middle", $"after undo {round}");
            tree.Redo();
            Instances(cards.Card).ShouldBe(after["Card"]);
            ShouldMatch(after, middle, $"after redo {round}");
        }
        tree.Undo();
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoAndRedo_OfAnElementReloadedFromDisk_KeepTheFileAndSayWhy()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        Do(tree, cards, "rename in the base");
        ChangeOwnXOnDisk(tree, "Card", "3", "33");
        ProjectFileSnapshot files = tree.SnapshotFiles();

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(files, "after undo");
        tree.OutputWritten.ShouldContain("Card changed on disk");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(files, "after redo");
        tree.AssertOracles();
    }

    private static void WriteFromOutside(ProjectTreeHarness tree, string element, string text)
    {
        File.WriteAllText(FileOf(tree, element), text);
        TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>().ReactToFileChanged(new FilePath(FileOf(tree, element)));
    }

    [AvaloniaTheory]
    [InlineData("rename in the base", "Card", "3", false)]
    [InlineData("rename in the base", "BigCard", "5", false)]
    [InlineData("rename in the base", "HugeCard", "9", false)]
    [InlineData("rename in the base", "Card", "3", true)]
    [InlineData("rename in the base", "BigCard", "5", true)]
    [InlineData("add to the base", "BigCard", "5", false)]
    [InlineData("add to the base", "BigCard", "5", true)]
    [InlineData("drag deepest into base", "HugeCard", "9", true)]
    public void UndoAndRedo_StillWork_AfterAFileIsWrittenWithTheSameContents(string gesture, string rewritten, string value, bool changesInBetween)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        Do(tree, cards, gesture);
        ProjectFileSnapshot filesAfter = tree.SnapshotFiles();
        ComponentSave replaced = Live(tree, rewritten);

        string text = File.ReadAllText(FileOf(tree, rewritten));
        if (changesInBetween)
        {
            ChangeOwnXOnDisk(tree, rewritten, value, value + "1");
        }
        WriteFromOutside(tree, rewritten, text);
        Live(tree, rewritten).ShouldNotBeSameAs(replaced);

        for (int round = 1; round <= 2; round++)
        {
            tree.Undo();
            tree.SnapshotFiles().ShouldMatch(filesBefore, $"after undo {round}");
            ShouldShowWhatWasSaved(tree);
            tree.Redo();
            tree.SnapshotFiles().ShouldMatch(filesAfter, $"after redo {round}");
            ShouldShowWhatWasSaved(tree);
        }
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("add to the base")]
    [InlineData("delete in the base")]
    public void UndoAndRedo_PastASkippedStepOfTheBase_KeepTheInstancesTheBaseHas(string gesture)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        Delete(tree, cards.BigCard, AddedName);
        Do(tree, cards, "delete in the middle");
        Do(tree, cards, gesture);
        cards.Card.GetDefaultStateOrThrow().SetValue("Front.X", 3f, "float");
        tree.SaveAll();
        ChangeOwnXOnDisk(tree, "Card", "3", "33");

        void ShouldHaveTheBasesInstances(string when)
        {
            foreach (string name in new[] { "BigCard", "HugeCard" })
            {
                ComponentSave derived = Live(tree, name);
                IEnumerable<string> names = derived.Instances.Select(item => item.Name);
                IEnumerable<string> namesInBase = Live(tree, derived.BaseType!).Instances.Select(item => item.Name);
                namesInBase.Except(names).ShouldBeEmpty($"{name} {when}");
                derived.Instances.Where(item => item.DefinedByBase).Select(item => item.Name).Except(namesInBase).ShouldBeEmpty($"{name} {when}");
                Instances(tree.Grid.ReadSaved(derived)).ShouldBe(Instances(derived), $"{name}'s file {when}");
            }
            ShouldShowWhatWasSaved(tree);
        }

        tree.Undo();
        ShouldHaveTheBasesInstances("after the skipped step");
        tree.Undo();
        Live(tree, "BigCard").GetInstance("Own").ShouldNotBeNull();
        ShouldHaveTheBasesInstances("after undo");
        tree.Redo();
        Live(tree, "BigCard").GetInstance("Own").ShouldBeNull();
        ShouldHaveTheBasesInstances("after redo");
        tree.Redo();
        ShouldHaveTheBasesInstances("after the skipped redo");
        tree.AssertOracles();
    }
}
