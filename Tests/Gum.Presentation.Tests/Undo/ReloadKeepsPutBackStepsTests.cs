using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Logic;
using Gum.Managers;
using Gum.Undo;
using Moq;
using MonoGameGum.Tests;
using Shouldly;
using ToolsUtilities;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// A component out of the project comes back through one step: the last applied delete's undo, else the first undone add's
/// redo. A reload that changed Main on disk drops every step that also changed Main; the component stays recoverable
/// exactly when that one step is kept.
/// </summary>
public class ReloadKeepsPutBackStepsTests : DeleteUndoTestBase
{
    private readonly ScreenSave _main;

    public ReloadKeepsPutBackStepsTests()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        _main = AddScreen("Main");
        // What a real rename does to the project's reference.
        Mocker.GetMock<IUndoRenameLogic>()
            .Setup(x => x.HandleRename(It.IsAny<IInstanceContainer>(), It.IsAny<InstanceSave?>(), It.IsAny<string>(), It.IsAny<NameChangeAction>(), It.IsAny<bool>()))
            .Callback<IInstanceContainer, InstanceSave?, string, NameChangeAction, bool>((element, _, oldName, _, _) => RenameReference(oldName, element.Name));
    }

    private static GumProjectSave Current => ObjectFinder.Self.GumProjectSave!;

    private static void RenameReference(string oldName, string newName) =>
        Current.ComponentReferences.Single(reference => reference.Name == oldName).Name = newName;

    private void AddStep(string name, bool changesMain)
    {
        ComponentSave card = new ComponentSave { Name = name, BaseType = "Container" };
        card.States.Add(new Gum.DataTypes.Variables.StateSave { Name = "Default", ParentContainer = card });
        using (UndoManager.RequestLock(_main))
        {
            Mocker.Get<IDeleteLogic>().RecordUndoableAdd(card, "Add");
            Current.Components.Add(card);
            Current.ComponentReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Component });
            if (changesMain)
            {
                _main.DefaultState!.SetValue("Y", 1f + StepCount, "float");
            }
        }
        Select(card);
    }

    // A delete that changes Main deletes an instance of it along with the components.
    private void DeleteStep(bool changesMain, params ComponentSave[] cards)
    {
        Select(cards);
        if (changesMain)
        {
            InstanceSave label = new InstanceSave { Name = "Label" + StepCount, BaseType = "Text", ParentContainer = _main };
            _main.Instances.Add(label);
            Select(_main);
            SelectTreeNodes(cards.Append<object>(label).ToArray());
        }
        EditCommands.DeleteSelection();
        SelectTreeNodes();
        cards.ShouldAllBe(card => !Current.Components.Contains(card));
    }

    private GumProjectSave ReloadWithMainChanged() =>
        ReloadProject(copy => copy.Screens.Single().DefaultState!.SetValue("Y", -9f, "float"));

    private void UndoAll(Action? afterEach = null) => Repeat(UndoManager.PerformUndo, afterEach);

    private void RedoAll(Action? afterEach = null) => Repeat(UndoManager.PerformRedo, afterEach);

    // Until the history stays where it is, at its end or at a refused step.
    private void Repeat(Action perform, Action? afterEach)
    {
        int index;
        do
        {
            index = UndoManager.History.UndoIndex;
            perform();
            afterEach?.Invoke();
        }
        while (UndoManager.History.UndoIndex != index);
    }

    [Theory]
    [InlineData(false, false, true, true)]
    [InlineData(false, true, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, true, false)]
    [InlineData(false, false, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, false, false)]
    public void AComponentOutOfTheProject_ComesBackWithItsEdit_WhenTheStepThatPutsItBackIsKept(
        bool addChangesMain, bool deleteChangesMain, bool undoEverythingFirst, bool comesBack)
    {
        AddStep("Card", addChangesMain);
        SetX(Current.Components[0], 1);
        AddStep("Panel", addChangesMain);
        SetX(Current.Components[1], 2);
        DeleteStep(deleteChangesMain, Current.Components.ToArray());
        if (undoEverythingFirst)
        {
            UndoAll();
        }
        Current.Components.ShouldBeEmpty();

        GumProjectSave reloaded = ReloadWithMainChanged();
        if (undoEverythingFirst)
        {
            // The delete's redo is dropped with Main or the last step; stop before it.
            for (int i = 0; i < 4; i++)
            {
                UndoManager.PerformRedo();
            }
        }
        else
        {
            UndoManager.PerformUndo();
        }

        reloaded.Components.Select(card => (card.Name, ValueOf(card, "X")))
            .ShouldBe(comesBack ? new (string, float?)[] { ("Card", 1f), ("Panel", 2f) } : Array.Empty<(string, float?)>());
        if (!comesBack)
        {
            StepCount.ShouldBe(0, "steps for components nothing can put back");
        }
        ValueOf(reloaded.Screens.Single(), "Y").ShouldBe(-9f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADeletedComponent_KeepsItsOlderEdit_WhenAnotherOfItsNameCameAndWentOnDisk(bool readsTheOthersFileAgain)
    {
        AddStep("Card", changesMain: false);
        ComponentSave card = Current.Components.Single();
        SetX(card, 1);
        DeleteStep(changesMain: false, card);
        ReloadProject(copy => copy.Components.Add(FileManager.CloneSaveObject(card)));
        if (readsTheOthersFileAgain)
        {
            ComponentSave readAgain = FileManager.CloneSaveObject(card);
            Current.Components[0] = readAgain;
            UndoManager.HandleElementReloaded(readAgain);
        }
        GumProjectSave reloaded = ReloadProject(copy => copy.Components.Clear());

        UndoManager.PerformUndo();
        ValueOf(reloaded.Components.ShouldHaveSingleItem(), "X").ShouldBe(1f);
        UndoManager.PerformUndo();

        ValueOf(reloaded.Components.ShouldHaveSingleItem(), "X").ShouldBeNull();
    }

    private static string IdOf(string name) => name.Split('_')[0];

    private static Dictionary<string, string> StateOfEach() => Current.Components.ToDictionary(card => IdOf(card.Name),
        card => $"{card.Name} X={ValueOf(card, "X")}");

    [Fact]
    public void RandomEdits_LeaveRecoverableAfterAReload_ExactlyWhatWasBefore_UnlessTheStepChangedMain()
    {
        for (int seed = 0; seed < SweepScale.Cases(300); seed++)
        {
            Random random = new Random(seed);
            // The helpers above edit the first project's Main, so each case starts from that project.
            Project.Screens.Clear();
            Project.Screens.Add(_main);
            Project.Components.Clear();
            Project.ComponentReferences.Clear();
            _main.Instances.Clear();
            ReturnToFirstProject();

            for (int i = 0, added = 0; i < 14; i++)
            {
                bool changesMain = random.Next(3) == 0;
                ComponentSave? card = Current.Components.Count == 0 ? null : Current.Components[random.Next(Current.Components.Count)];
                switch (random.Next(8))
                {
                    case 0 or 1:
                        AddStep("C" + added++ + "s" + i, changesMain);
                        break;
                    case 2 when card != null:
                        Select(card);
                        SetX(card, i + 1);
                        break;
                    case 3 when card != null:
                        Select(card);
                        using (UndoManager.RequestLock(card))
                        {
                            string oldName = card.Name;
                            card.Name = IdOf(oldName) + "_" + i;
                            RenameReference(oldName, card.Name);
                        }
                        break;
                    case 4 when card != null:
                        DeleteStep(changesMain, Current.Components.Where(item => item == card || random.Next(3) == 0).ToArray());
                        break;
                    case 5 or 6:
                        UndoManager.PerformUndo();
                        break;
                    case 7:
                        UndoManager.PerformRedo();
                        break;
                }
            }

            // Without the reload: what each step puts back first, in both directions from here.
            int position = UndoManager.History.UndoIndex;
            HashSet<string> here = StateOfEach().Keys.ToHashSet();
            Dictionary<string, string> expected = new Dictionary<string, string>();
            HashSet<string> seen = new HashSet<string>(here);
            void Look(bool isUndo)
            {
                int index = UndoManager.History.UndoIndex + (isUndo ? 1 : 0);
                foreach ((string id, string state) in StateOfEach().Where(item => seen.Add(item.Key)))
                {
                    if (!UndoManager.History.Actions[index].SelfAndParts.Any(part => part.Element == _main))
                    {
                        expected[id] = state;
                    }
                }
            }
            UndoAll(() => Look(isUndo: true));
            GoTo(position, seed);
            RedoAll(() => Look(isUndo: false));
            Dictionary<string, string> atTheEnd = StateOfEach();
            GoTo(position, seed);
            StateOfEach().Keys.ShouldBe(here, ignoreOrder: true, $"seed {seed}");

            ReloadWithMainChanged();
            Dictionary<string, string> actual = new Dictionary<string, string>();
            void Collect()
            {
                foreach ((string id, string state) in StateOfEach().Where(item => !here.Contains(item.Key)))
                {
                    actual.TryAdd(id, state);
                }
                ValueOf(Current.Screens.Single(), "Y").ShouldBe(-9f, $"seed {seed}");
            }
            UndoAll(Collect);
            RedoAll(Collect);

            actual.OrderBy(item => item.Key).ShouldBe(expected.OrderBy(item => item.Key), $"seed {seed}");
            foreach ((string id, string state) in StateOfEach().Where(item => atTheEnd.ContainsKey(item.Key)))
            {
                state.ShouldBe(atTheEnd[id], $"seed {seed}");
            }
        }
    }

    private void GoTo(int position, int seed)
    {
        for (int i = 0; i < StepCount && UndoManager.History.UndoIndex != position; i++)
        {
            (UndoManager.History.UndoIndex < position ? (Action)UndoManager.PerformRedo : UndoManager.PerformUndo)();
        }
        UndoManager.History.UndoIndex.ShouldBe(position, $"seed {seed}");
    }

    private void ReturnToFirstProject()
    {
        Mocker.GetMock<IDeleteProjectProvider>().Setup(x => x.GumProjectSave).Returns(Project);
        Mocker.GetMock<IReferenceFinderProjectProvider>().Setup(x => x.GumProjectSave).Returns(Project);
        ObjectFinder.Self.GumProjectSave = Project;
        UndoManager.HandleProjectLoaded(Project);
        UndoManager.ClearAll();
    }
}
