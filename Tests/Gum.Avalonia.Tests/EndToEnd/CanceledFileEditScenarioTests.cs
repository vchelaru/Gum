using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Services.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A canceled or rejected edit leaves the instance as it was: nothing stored, nothing saved and no undo step (#9539).
/// </summary>
[Trait("Category", "EndToEnd")]
public class CanceledFileEditScenarioTests
{
    public static TheoryData<string, string, bool, string> Edits
    {
        get
        {
            TheoryData<string, string, bool, string> edits = new TheoryData<string, string, bool, string>();
            foreach (bool isSet in new[] { false, true })
            {
                foreach (string variable in new[] { "SourceFile", "Font" })
                {
                    edits.Add(variable, "one", isSet, "type");
                    edits.Add(variable, "one", isSet, "pick");
                    edits.Add(variable, "one", isSet, "cancel overwrite");
                    edits.Add(variable, "two", isSet, "type");
                    edits.Add(variable, "two elements", isSet, "type");
                    edits.Add(variable, "category state", isSet, "type");
                }
                edits.Add("SourceFile", "one", isSet, "unsupported");
                edits.Add("SourceFile", "two", isSet, "unsupported");
            }
            return edits;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Edits))]
    public void CanceledOrRejectedFile_ChangesNothing(string variable, string selected, bool isSet, string gesture)
    {
        using OutsideFolder outside = new OutsideFolder();
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string fileName = variable == "Font" ? "Outside.ttf" : "Outside.png";
        string file = outside.Add(fileName);
        InstanceSave[] instances = Build(tree, variable, selected, isSet ? Path.ChangeExtension("Inside.png", Path.GetExtension(fileName)) : null);
        if (gesture == "cancel overwrite")
        {
            File.Copy(file, Path.Combine(tree.Project.ProjectFolder, fileName));
        }
        string shownBefore = tree.Grid.Member(variable).Value?.ToString() ?? "";
        bool markedBefore = tree.Grid.ShowsSetMarker(variable);
        string[] storedBefore = Describe(instances);
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        switch (gesture)
        {
            case "type":
                Answer(tree, null);
                tree.Grid.TypeAndEnter(variable, file);
                break;
            case "pick":
                Answer(tree, null);
                tree.Dialogs.AnswerNextOpenFile(file);
                if (variable == "Font" && !isSet)
                {
                    tree.Grid.PickComboItem("Font Source", "From File");
                }
                tree.Grid.Editor<FileSelectionDisplay>(variable).ShouldNotBeNull();
                tree.Grid.Input.Click(tree.Grid.Row(variable).GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "...")));
                break;
            case "cancel overwrite":
                Answer(tree, "copy-relative");
                Answer(tree, null);
                tree.Grid.TypeAndEnter(variable, file);
                break;
            case "unsupported":
                foreach (InstanceSave _ in instances)
                {
                    tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
                }
                tree.Grid.TypeAndEnter(variable, "bad.xyz");
                break;
        }
        tree.Grid.Settle();

        Describe(instances).ShouldBe(storedBefore);
        (tree.Grid.Member(variable).Value?.ToString() ?? "").ShouldBe(shownBefore);
        tree.Grid.TextField(variable).Text.ShouldBe(shownBefore);
        tree.Grid.ShowsSetMarker(variable).ShouldBe(markedBefore);
        tree.SnapshotFiles().ShouldMatch(filesBefore, "a canceled edit saves nothing");
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore);

        // Nor does the canceled edit ride along with the next one.
        tree.Grid.TypeAndEnter("X", "42");
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
        tree.UndoManager.History.Actions.Last().DisplayDescription.ShouldNotContain(variable);
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(filesBefore, "undoing the next edit restores the files");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void RejectedParent_StoresNothing()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave outer = tree.Project.AddInstance(card, "Outer", "Container");
        InstanceSave inner = tree.Project.AddInstance(card, "Inner", "Container");
        using (tree.UndoManager.RequestLock(card))
        {
            card.GetDefaultStateOrThrow().SetValue("Inner.Parent", "Outer", "string");
        }
        tree.SaveAll();
        _ = tree.Grid;
        tree.Click(tree.NodeFor(outer));
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        tree.Grid.PickComboItem("Parent", inner.Name);

        card.GetDefaultStateOrThrow().GetVariableSave("Outer.Parent").ShouldBeNull();
        tree.SnapshotFiles().ShouldMatch(filesBefore, "a rejected parent saves nothing");
    }

    [Theory]
    [NeedsDisplay]
    [InlineData("Outside.png")]
    [InlineData("Outside.achx")]
    public void CanceledFileDroppedOnAnInstance_StoresNothing(string fileName)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using OutsideFolder outside = new OutsideFolder();
            using CanvasHarness canvas = new CanvasHarness();
            string file = outside.Add(fileName);
            if (fileName.EndsWith(".achx"))
            {
                File.WriteAllText(file, "<AnimationChainArraySave><AnimationChain><Name>Walk</Name></AnimationChain></AnimationChainArraySave>");
            }
            ComponentSave card = canvas.Project.AddComponent("Card");
            InstanceSave front = canvas.AddInstance(card, "Front", "Sprite", x: 0, y: 0, width: 100, height: 100);
            canvas.Tree.SaveAll();
            canvas.Tree.Click(canvas.Tree.NodeFor(card));
            canvas.Frame();
            string[] storedBefore = Describe(new[] { front });
            ProjectFileSnapshot filesBefore = canvas.Tree.SnapshotFiles();
            int stepsBefore = canvas.Tree.UndoManager.History.Actions.Count;
            Answer(canvas.Tree, "set-source");
            Answer(canvas.Tree, null);

            canvas.DropOnCanvas(canvas.WindowPointOf(50, 50), DragDropScenarioTests.FileDrop(file));

            Describe(new[] { front }).ShouldBe(storedBefore);
            canvas.Tree.SnapshotFiles().ShouldMatch(filesBefore, "a canceled drop saves nothing");
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore);
        });
    }

    [AvaloniaTheory]
    [InlineData("SourceFile", "two")]
    [InlineData("SourceFile", "two elements")]
    [InlineData("Font", "two")]
    [InlineData("Font", "two elements")]
    public void OneFileForSeveralInstances_IsAskedAboutOnce_AndIsOneUndoStep(string variable, string selected)
    {
        using OutsideFolder outside = new OutsideFolder();
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string fileName = variable == "Font" ? "Outside.ttf" : "Outside.png";
        string file = outside.Add(fileName);
        InstanceSave[] instances = Build(tree, variable, selected, storedFile: null);
        string elementsBefore = SavedElements(tree);
        int stepsBefore = tree.UndoManager.History.Actions.Count;
        // An unanswered second question would throw.
        Answer(tree, "copy-relative");

        tree.Grid.TypeAndEnter(variable, file);
        tree.Grid.Settle();

        instances.Select(instance => VariableGridHarness.StoredValue(instance.ParentContainer!, $"{instance.Name}.{variable}"))
            .ShouldBe(new object?[] { fileName, fileName });
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
        string elementsAfter = SavedElements(tree);
        tree.Undo();
        SavedElements(tree).ShouldBe(elementsBefore);
        tree.Redo();
        SavedElements(tree).ShouldBe(elementsAfter);

        // The answer is for that edit only.
        Answer(tree, null);
        tree.Grid.TypeAndEnter(variable, outside.Add("Second" + Path.GetExtension(fileName)));
        SavedElements(tree).ShouldBe(elementsAfter);
    }

    [AvaloniaTheory]
    [InlineData("SourceFile", "type")]
    [InlineData("SourceFile", "pick")]
    [InlineData("SourceFile", "unsupported")]
    [InlineData("Font", "type")]
    public void AnExposedFileOnAnInstanceOfTheComponent_IsAskedAboutLikeTheFileItself(string variable, string gesture)
    {
        using OutsideFolder outside = new OutsideFolder();
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string fileName = variable == "Font" ? "Outside.ttf" : "Outside.png";
        string file = outside.Add(fileName);
        InstanceSave front = BuildExposed(tree, variable);
        string[] storedBefore = Describe(new[] { front });
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        void Edit()
        {
            if (gesture == "pick")
            {
                tree.Dialogs.AnswerNextOpenFile(file);
                tree.Grid.Input.Click(tree.Grid.Row("Exposed").GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "...")));
            }
            else
            {
                tree.Grid.TypeAndEnter("Exposed", gesture == "unsupported" ? "bad.xyz" : file);
            }
            tree.Grid.Settle();
        }

        if (gesture == "unsupported")
        {
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        }
        else
        {
            Answer(tree, null);
        }
        Edit();

        Describe(new[] { front }).ShouldBe(storedBefore);
        tree.SnapshotFiles().ShouldMatch(filesBefore, "a canceled edit saves nothing");
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore);

        if (gesture != "unsupported")
        {
            Answer(tree, "copy-relative");
            Edit();

            VariableGridHarness.StoredValue(front.ParentContainer!, "Front.Exposed").ShouldBe(fileName);
            File.Exists(Path.Combine(tree.Project.ProjectFolder, fileName)).ShouldBeTrue();
            tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
        }
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AnAnimationChainInAnExposedFile_StoresNoTextureAddress_ForAVariableTheComponentDoesNotExpose()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        InstanceSave front = BuildExposed(tree, "SourceFile");
        File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, "Walk.achx"),
            "<AnimationChainArraySave><AnimationChain><Name>Walk</Name></AnimationChain></AnimationChainArraySave>");

        tree.Grid.TypeAndEnter("Exposed", "Walk.achx");

        VariableGridHarness.StoredValue(front.ParentContainer!, "Front.Exposed").ShouldBe("Walk.achx");
        front.ParentContainer!.GetDefaultStateOrThrow().GetVariableSave("Front.TextureAddress").ShouldBeNull();
    }

    // Card holds Front, a Badge, which exposes the variable of the instance it holds as Exposed.
    private static InstanceSave BuildExposed(ProjectTreeHarness tree, string variable)
    {
        ComponentSave badge = tree.Project.AddComponent("Badge");
        InstanceSave content = tree.Project.AddInstance(badge, "Content", variable == "Font" ? "Text" : "Sprite");
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave front = tree.Project.AddInstance(card, "Front", "Badge");
        using (tree.UndoManager.RequestLock(badge))
        {
            StateSave state = badge.GetDefaultStateOrThrow();
            state.SetValue("Content." + variable, variable == "Font" ? "Arial" : "", content);
            state.GetVariableSave("Content." + variable)!.ExposedAsName = "Exposed";
        }
        tree.SaveAll();
        _ = tree.Grid;
        tree.Click(tree.NodeFor(card));
        tree.Click(tree.NodeFor(front));
        tree.Grid.Settle();
        return front;
    }

    [AvaloniaFact]
    public void AQuestionTheTestDidNotAnswer_FailsThatTest_AndLeavesTheNextOneAWorkingWindow()
    {
        using OutsideFolder outside = new OutsideFolder();
        string file = outside.Add("Outside.png");
        using (ProjectTreeHarness failed = new ProjectTreeHarness())
        {
            Build(failed, "SourceFile", "one", storedFile: null);
            // The field keeps the text, so closing its window applies it and asks again.
            failed.Grid.TypeAndEnter("SourceFile", file);
        }
        MethodInfo thisTest = (MethodInfo)MethodBase.GetCurrentMethod()!;
        Should.Throw<InvalidOperationException>(() => new UnansweredDialogGuardAttribute().After(thisTest, null!))
            .Message.ShouldContain("No answer was queued for the ChoiceDialogViewModel dialog.");

        using ProjectTreeHarness next = new ProjectTreeHarness();
        InstanceSave front = Build(next, "SourceFile", "one", storedFile: null).Single();
        next.Grid.TypeAndEnter("X", "42");

        VariableGridHarness.StoredValue(front.ParentContainer!, "Front.X").ShouldBe(42f);
    }

    // The copied file stays in the project folder after an undo, so only the elements are compared.
    private static string SavedElements(ProjectTreeHarness tree) =>
        string.Join("\n", Directory.GetFiles(Path.Combine(tree.Project.ProjectFolder, "Components")).Order().Select(File.ReadAllText));

    private static InstanceSave[] Build(ProjectTreeHarness tree, string variable, string selected, string? storedFile)
    {
        string type = variable == "Font" ? "Text" : "Sprite";
        ComponentSave card = tree.Project.AddComponent("Card");
        ComponentSave other = selected == "two elements" ? tree.Project.AddComponent("Panel") : card;
        List<InstanceSave> instances = new List<InstanceSave> { tree.Project.AddInstance(card, "Front", type) };
        if (selected.StartsWith("two"))
        {
            instances.Add(tree.Project.AddInstance(other, "Back", type));
        }
        StateSave? big = null;
        if (selected == "category state")
        {
            StateSaveCategory category = tree.Project.AddCategory(card, "Size");
            big = tree.Project.AddState(card, category, "Big");
            tree.Project.AddState(card, category, "Small");
        }
        if (storedFile != null)
        {
            File.WriteAllBytes(Path.Combine(tree.Project.ProjectFolder, storedFile), File.ReadAllBytes(ExampleImage));
            foreach (InstanceSave instance in instances)
            {
                using IDisposable undoLock = tree.UndoManager.RequestLock(instance.ParentContainer!);
                instance.ParentContainer!.GetDefaultStateOrThrow().SetValue($"{instance.Name}.{variable}", storedFile, instance);
            }
        }
        tree.SaveAll();
        _ = tree.Grid;
        tree.Click(tree.NodeFor(card));
        tree.Click(tree.NodeFor(instances[0]));
        foreach (InstanceSave instance in instances.Skip(1))
        {
            tree.Click(tree.NodeFor(instance), RawInputModifiers.Control);
        }
        if (big != null)
        {
            tree.Grid.Select(big);
        }
        tree.Grid.Settle();
        return instances.ToArray();
    }

    // Every variable of every state, in file order, with whether it sets its value.
    private static string[] Describe(InstanceSave[] instances) =>
        instances.Select(instance => instance.ParentContainer!).Distinct()
            .SelectMany(element => element.AllStates.SelectMany(state => state.Variables.Select(variable =>
                $"{element.Name}.{state.Name}.{variable.Name}={variable.Value} set={variable.SetsValue} file={variable.IsFile} type={variable.Type}")))
            .ToArray();

    private static string ExampleImage => Path.Combine(AppContext.BaseDirectory, "Content", "ExampleSpriteFrame.png");

    /// <summary>Queues the choice the user makes in the next file question, or Cancel for null.</summary>
    private static void Answer(ProjectTreeHarness tree, string? key) =>
        tree.Dialogs.AnswerNext<ChoiceDialogViewModel>(dialog =>
        {
            if (key == null)
            {
                return false;
            }
            dialog.SelectedValue = dialog.OptionValues.First(option =>
            {
                dialog.SelectedValue = option;
                return Equals(dialog.SelectedKey, key);
            });
            return true;
        });

    private sealed class OutsideFolder : IDisposable
    {
        private readonly string _path;

        public OutsideFolder()
        {
            _path = Path.Combine(Path.GetTempPath(), "Gum9539_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_path);
        }

        public string Add(string fileName)
        {
            string file = Path.Combine(_path, fileName);
            File.Copy(ExampleImage, file);
            return file;
        }

        public void Dispose() => Directory.Delete(_path, recursive: true);
    }
}
