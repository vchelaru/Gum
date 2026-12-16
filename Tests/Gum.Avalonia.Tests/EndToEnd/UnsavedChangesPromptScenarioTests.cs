using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Services;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Menus;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Unsaved changes while Auto Save is off: Ctrl+S saves everything from any panel, and closing or replacing the
/// project (Load, Load Recent, New, Close, the main window) asks Save / Don't Save / Cancel first.
/// </summary>
[Trait("Category", "EndToEnd")]
public class UnsavedChangesPromptScenarioTests
{
    private static readonly TimeSpan AsyncWork = TimeSpan.FromSeconds(60);

    private static IServiceProvider Services => TestAppBuilder.Services;

    private static IProjectManager ProjectManager => Services.GetRequiredService<IProjectManager>();

    private static IUnsavedChangesTracker Tracker => Services.GetRequiredService<IUnsavedChangesTracker>();

    private static bool HasUnsaved() => Tracker.HasAnyUnsavedChanges(ProjectManager.GumProjectSave!);

    // Turns Auto Save off for one scenario and puts the user's setting back afterwards.
    private sealed class AutoSaveOff : IDisposable
    {
        private readonly bool _was;

        public AutoSaveOff()
        {
            _was = ProjectManager.AutoSave;
            ProjectManager.AutoSave = false;
        }

        public void Dispose() => ProjectManager.AutoSave = _was;
    }

    // A saved project with Card, then Card's Width edited while Auto Save is off.
    private static ComponentSave EditCardWithAutoSaveOff(ProjectTreeHarness tree)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.SaveAll();
        ProjectManager.AutoSave = false;
        tree.Click(tree.NodeFor(card));
        tree.Grid.TypeAndEnter("Width", "175");
        tree.Grid.Settle();
        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(card), "Width").ShouldBeNull("auto-save is off");
        HasUnsaved().ShouldBeTrue("the edit is marked unsaved");
        return card;
    }

    private static string OtherProject(ProjectTreeHarness tree)
    {
        string folder = Path.Combine(Path.GetTempPath(), "GumUnsavedPrompt", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "Other.gumx");
        GumProjectSave project = ProjectManager.CreateBlankProject();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        project.Save(path, saveElements: true);
        return path;
    }

    private static bool IsLoaded(string projectFile) =>
        ProjectManager.GumProjectSave?.FullFileName is { } loaded && new FilePath(loaded) == new FilePath(projectFile);

    private static void AssertPromptShown(ProjectTreeHarness tree)
    {
        MessageDialogViewModel prompt = tree.Dialogs.LastMessage.ShouldNotBeNull();
        prompt.Title.ShouldBe(FileCommands.UnsavedChangesTitle);
        prompt.AffirmativeText.ShouldBe("Save");
        prompt.AlternativeText.ShouldBe("Don't Save");
        prompt.NegativeText.ShouldBe("Cancel");
    }

    #region Ctrl+S

    [AvaloniaFact]
    [Trait("Feature", "FILE-006")]
    public void CtrlS_InTheProjectTree_SavesEveryUnsavedEdit()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        ComponentSave card = EditCardWithAutoSaveOff(tree);
        tree.Click(tree.NodeFor(card));

        tree.Press(Key.S, PhysicalKey.S, RawInputModifiers.Control);

        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(card), "Width").ShouldBe(175f);
        HasUnsaved().ShouldBeFalse();
        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "FILE-006")]
    public void CtrlS_WhileTypingInAVariablesTabField_SavesTheTypedValue()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.SaveAll();
        tree.Click(tree.NodeFor(card));
        tree.Grid.Settle();
        AppWideWindowInput.RouteHotkeys(tree.Grid.Input.Window, Services.GetRequiredService<IHotkeyManager>(),
            Services.GetRequiredService<AvaloniaModifierKeyState>());
        tree.Grid.Input.TypeInto(tree.Grid.TextField("Width"), "222");

        tree.Grid.Input.Press(Key.S, PhysicalKey.S, RawInputModifiers.Control);
        tree.Grid.Settle();

        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(card), "Width").ShouldBe(222f);
        HasUnsaved().ShouldBeFalse();
        tree.Grid.FieldText("Width").ShouldBe("222");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void FileMenu_SaveAll_ShowsCtrlS_AndCmdSOnMacOS()
    {
        MenuItemModel saveAll = Services.GetRequiredService<MenuModel>().GetItem("File")!.Items.Single(item => item.Header == "Save All");
        saveAll.Gesture.ShouldNotBeNull();

        Menu windows = AvaloniaMenuBuilder.Build(Services.GetRequiredService<MenuModel>(), KeyModifiers.Control);
        Menu mac = AvaloniaMenuBuilder.Build(Services.GetRequiredService<MenuModel>(), KeyModifiers.Meta);

        SaveAllItem(windows).InputGesture.ShouldBe(new KeyGesture(Key.S, KeyModifiers.Control));
        SaveAllItem(mac).InputGesture.ShouldBe(new KeyGesture(Key.S, KeyModifiers.Meta));

        static MenuItem SaveAllItem(Menu menu) =>
            menu.Items.OfType<MenuItem>().Single(item => (string?)item.Header == "File")
                .Items.OfType<MenuItem>().Single(item => (string?)item.Header == "Save All");
    }

    #endregion

    #region Prompt before replacing the project

    [AvaloniaFact]
    [Trait("Feature", "FILE-002")]
    public void LoadProject_WithUnsavedChanges_Save_WritesThemThenOpensTheOtherProject()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        ComponentSave card = EditCardWithAutoSaveOff(tree);
        string other = OtherProject(tree);

        tree.Dialogs.AnswerNextOpenFile(other);
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.PickMainMenu("File", "Load Project...");
        tree.WaitUntil(() => IsLoaded(other), AsyncWork, "the other project to load");

        AssertPromptShown(tree);
        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(card), "Width").ShouldBe(175f, "Save wrote the edit first");
    }

    [AvaloniaFact]
    [Trait("Feature", "FILE-002")]
    public void LoadProject_WithUnsavedChanges_DontSave_OpensTheOtherProjectWithoutWriting()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        ComponentSave card = EditCardWithAutoSaveOff(tree);
        string other = OtherProject(tree);

        tree.Dialogs.AnswerNextOpenFile(other);
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Alternative);
        tree.PickMainMenu("File", "Load Project...");
        tree.WaitUntil(() => IsLoaded(other), AsyncWork, "the other project to load");

        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(card), "Width").ShouldBeNull("Don't Save writes nothing");
    }

    [AvaloniaTheory]
    [InlineData(MessageDialogResult.Negative)]
    [InlineData(MessageDialogResult.Canceled)]
    [Trait("Feature", "FILE-002")]
    public void LoadProject_WithUnsavedChanges_Cancel_KeepsTheProjectAndItsEdits(MessageDialogResult answer)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        ComponentSave card = EditCardWithAutoSaveOff(tree);
        GumProjectSave before = ProjectManager.GumProjectSave!;
        string other = OtherProject(tree);

        tree.Dialogs.AnswerNextOpenFile(other);
        tree.Dialogs.AnswerNextMessage(answer);
        tree.PickMainMenu("File", "Load Project...");
        tree.Input.Layout();

        ProjectManager.GumProjectSave.ShouldBeSameAs(before);
        HasUnsaved().ShouldBeTrue();
        card.DefaultState!.GetValue("Width").ShouldBe(175f);
        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(card), "Width").ShouldBeNull();
        tree.SelectedState.SelectedElement.ShouldBeSameAs(card, "Cancel must leave the selection as it was");
    }

    [AvaloniaFact]
    [Trait("Feature", "FILE-003")]
    public void LoadRecent_WithUnsavedChanges_Cancel_KeepsTheProject()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        ComponentSave card = EditCardWithAutoSaveOff(tree);
        GumProjectSave before = ProjectManager.GumProjectSave!;

        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);
        Services.GetRequiredService<IFileCommands>().LoadProjectAsync(tree.Project.ProjectFilePath).IsCompleted.ShouldBeTrue();

        AssertPromptShown(tree);
        ProjectManager.GumProjectSave.ShouldBeSameAs(before, "reopening the same file from Load Recent would also lose the edits");
        HasUnsaved().ShouldBeTrue();
        tree.SelectedState.SelectedElement.ShouldBeSameAs(card, "Cancel must leave the selection as it was");
    }

    [AvaloniaFact]
    public void TurningAutoSaveOnWhileEditsAreUnsaved_KeepsThemMarked_SoClosingStillAsks()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        ComponentSave card = EditCardWithAutoSaveOff(tree);

        ProjectManager.AutoSave = true;

        HasUnsaved().ShouldBeTrue("turning Auto Save on writes nothing by itself");
        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(card), "Width").ShouldBeNull();
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);
        UnsavedChangesClosePrompt.ShouldCancelClose(isProgrammatic: false, Services.GetRequiredService<IFileCommands>()).ShouldBeTrue();
        AssertPromptShown(tree);
    }

    [AvaloniaTheory]
    [InlineData("New Project")]
    [InlineData("Close Project")]
    [Trait("Feature", "FILE-001")]
    public void NewAndCloseProject_WithUnsavedChanges_Cancel_KeepTheProjectAndSelection(string menuItem)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        ComponentSave card = EditCardWithAutoSaveOff(tree);
        GumProjectSave before = ProjectManager.GumProjectSave!;

        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);
        tree.PickMainMenu("File", menuItem);

        AssertPromptShown(tree);
        ProjectManager.GumProjectSave.ShouldBeSameAs(before);
        HasUnsaved().ShouldBeTrue();
        tree.SelectedState.SelectedElement.ShouldBeSameAs(card, "Cancel must leave the selection as it was");
    }

    [AvaloniaFact]
    [Trait("Feature", "FILE-001")]
    public void NewProject_WithNothingUnsaved_AsksNothing()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Card");
        tree.SaveAll();
        HasUnsaved().ShouldBeFalse("auto-save on writes every edit");

        tree.Dialogs.AnswerNext<Gum.Dialogs.NewProjectDialogViewModel>(_ => false);
        tree.PickMainMenu("File", "New Project");

        tree.Dialogs.Messages.ShouldBeEmpty();
    }

    [AvaloniaTheory]
    [InlineData(MessageDialogResult.Negative, false)]
    [InlineData(MessageDialogResult.Affirmative, true)]
    public void Save_OnANeverSavedProject_WhenTheLocationPickerIsCanceled_SaysWhatIsUnsaved_AndOffersToGoOnWithoutIt(
        MessageDialogResult followUpAnswer, bool expectGoOn)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.SaveAll();
        string fullFileName = ProjectManager.GumProjectSave!.FullFileName!;
        IFileCommands fileCommands = Services.GetRequiredService<IFileCommands>();
        try
        {
            ProjectManager.GumProjectSave.FullFileName = null;
            Tracker.MarkUnsaved(ProjectManager.GumProjectSave);
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            tree.Dialogs.AnswerNextSaveFile(null);
            tree.Dialogs.AnswerNextMessage(followUpAnswer);

            fileCommands.ConfirmDiscardUnsavedChanges().ShouldBe(expectGoOn, "Cancel keeps the project; Don't Save goes on without it");

            MessageDialogViewModel followUp = tree.Dialogs.LastMessage.ShouldNotBeNull();
            followUp.Message.ShouldStartWith(FileCommands.SaveFailedHeading);
            followUp.Message.ShouldContain("the project file");
            (followUp.AffirmativeText, followUp.NegativeText).ShouldBe(("Don't Save", "Cancel"));
        }
        finally
        {
            ProjectManager.GumProjectSave.FullFileName = fullFileName;
            tree.SaveAll();
        }
    }

    [AvaloniaFact]
    public void Save_WhenAnElementsSourceFileIsMissing_NamesIt_AndCancelKeepsTheProject()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        ComponentSave card = EditCardWithAutoSaveOff(tree);
        try
        {
            card.IsSourceFileMissing = true;
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);

            Services.GetRequiredService<IFileCommands>().ConfirmDiscardUnsavedChanges().ShouldBeFalse();

            MessageDialogViewModel followUp = tree.Dialogs.LastMessage.ShouldNotBeNull();
            followUp.Message.ShouldStartWith(FileCommands.SaveFailedHeading);
            followUp.Message.ShouldContain("Card");
            HasUnsaved().ShouldBeTrue();
        }
        finally
        {
            card.IsSourceFileMissing = false;
            tree.SaveAll();
        }
    }

    #endregion

    #region Main window close

    [AvaloniaTheory]
    [InlineData(MessageDialogResult.Negative, true)]
    [InlineData(MessageDialogResult.Canceled, true)]
    [InlineData(MessageDialogResult.Alternative, false)]
    [InlineData(MessageDialogResult.Affirmative, false)]
    public void ClosingTheWindow_WithUnsavedChanges_AsksAndCancelsOnlyOnCancel(MessageDialogResult answer, bool expectCanceled)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        ComponentSave card = EditCardWithAutoSaveOff(tree);

        tree.Dialogs.AnswerNextMessage(answer);
        UnsavedChangesClosePrompt.ShouldCancelClose(isProgrammatic: false, Services.GetRequiredService<IFileCommands>())
            .ShouldBe(expectCanceled);

        AssertPromptShown(tree);
        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(card), "Width")
            .ShouldBe(answer == MessageDialogResult.Affirmative ? 175f : null);
    }

    [AvaloniaFact]
    public void ClosingTheWindow_FromTheTool_OrWithNothingUnsaved_NeverAsks()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        IFileCommands fileCommands = Services.GetRequiredService<IFileCommands>();
        tree.SaveAll();

        UnsavedChangesClosePrompt.ShouldCancelClose(isProgrammatic: false, fileCommands).ShouldBeFalse();

        using AutoSaveOff autoSaveOff = new AutoSaveOff();
        EditCardWithAutoSaveOff(tree);
        UnsavedChangesClosePrompt.ShouldCancelClose(isProgrammatic: true, fileCommands).ShouldBeFalse("an unattended exit must not wait on a prompt");
        Window window = new Window();
        UnsavedChangesClosePrompt.Attach(window, fileCommands);
        window.Show();
        window.Close();

        tree.Dialogs.Messages.ShouldBeEmpty();
        HasUnsaved().ShouldBeTrue();
    }

    #endregion
}
