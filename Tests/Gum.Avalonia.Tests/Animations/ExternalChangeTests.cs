using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services.Dialogs;
using Gum.StateAnimation.SaveClasses;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using StateAnimationPlugin.ViewModels;
using ToolsUtilities;
using System.Runtime.Versioning;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>
/// The tab under changes it did not make: sidecars edited or deleted on disk, undo after moving
/// between elements, and fast switching between animated elements.
/// </summary>
public class ExternalChangeTests
{
    private const string Category = "AnimationCategory";

    [AvaloniaFact]
    public void DeletingTheSidecarOnDisk_EmptiesTheTab_WhichKeepsWorking()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        string path = editor.AnimationFilePath(button);
        File.Delete(path);

        editor.Plugin.CallReactToFileChanged(new FilePath(path));
        editor.Layout();

        editor.ThrowIfPluginFailed();
        editor.ViewModel.Animations.ShouldBeEmpty();
        editor.ViewModel.AnimationColumnTitle.ShouldBe("Button Animations");

        editor.AddAnimation("Run");

        File.Exists(path).ShouldBeTrue();
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single().Name.ShouldBe("Run");
    }

    [AvaloniaFact]
    public void AnExternalEdit_IsReadByTheTab_ButNotRewrittenByIt()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        string path = editor.AnimationFilePath(button);
        // An editor of the user's saves the file its own way; the tab only reads it.
        string external = File.ReadAllText(path).Replace("\r\n", "\n").Replace("\n", "\r\n").Replace("<Name>Walk</Name>", "<Name>Run</Name>");
        File.WriteAllText(path, external);
        DateTime writtenAt = File.GetLastWriteTimeUtc(path);

        editor.Plugin.CallReactToFileChanged(new FilePath(path));
        editor.Layout();

        editor.ViewModel.Animations.Single().Name.ShouldBe("Run");
        File.ReadAllText(path).ShouldBe(external, "reading an edited file should not rewrite it");
        File.GetLastWriteTimeUtc(path).ShouldBe(writtenAt);
    }

    [AvaloniaFact]
    public void AnEditToAnotherElementsSidecar_LeavesTheTabAlone()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave icon = editor.AddComponent("Icon", Category, "Dim");
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed");
        editor.Select(icon);
        editor.AddAnimation("Blink");
        editor.Select(button);
        AnimationViewModel walk = editor.AddAnimation("Walk");
        ElementAnimationsViewModel tab = editor.ViewModel;
        string iconPath = editor.AnimationFilePath(icon);
        ElementAnimationsSave iconAnimations = ElementAnimationsSave.Load(iconPath);
        iconAnimations.Animations[0].Name = "Wink";
        iconAnimations.Save(iconPath);

        editor.Plugin.CallReactToFileChanged(new FilePath(iconPath));
        editor.Layout();

        editor.ViewModel.ShouldBeSameAs(tab);
        editor.ViewModel.SelectedAnimation.ShouldBeSameAs(walk);
    }

    [AvaloniaFact]
    public void AnExternalEdit_ThatRemovesTheSelectedKeyframe_ReloadsWithoutCrashing()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        AnimatedKeyframeViewModel second = editor.AddStateKeyframe($"{Category}/Released");
        editor.Click(editor.RowFor(editor.KeyframeList, second));
        string path = editor.AnimationFilePath(button);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        onDisk.Animations[0].States.RemoveAt(1);
        onDisk.Save(path);

        editor.Plugin.CallReactToFileChanged(new FilePath(path));
        editor.Layout();

        editor.ThrowIfPluginFailed();
        AnimationViewModel walk = editor.ViewModel.Animations.Single();
        walk.Keyframes.Select(keyframe => keyframe.StateName).ShouldBe(new[] { $"{Category}/Pressed" });
        editor.ViewModel.SelectedAnimation.ShouldBeSameAs(walk);
        editor.KeyframeList.Items.Count.ShouldBe(1);
        editor.Timeline.Rows[0].Items.Count.ShouldBe(1);
    }

    [AvaloniaTheory]
    [InlineData("Add Animation")]
    [InlineData("Rename Animation")]
    [InlineData("Duplicate Animation")]
    [InlineData("Delete Animation")]
    [InlineData("Squash/Stretch Frame Times")]
    [InlineData("DeleteSelectedAnimation")]
    [InlineData("MoveSelectedAnimationDown")]
    [InlineData("PasteAnimation")]
    [InlineData("AddStateKeyframe")]
    [InlineData("AddSubAnimation")]
    [InlineData("AddNamedEvent")]
    [InlineData("PasteKeyframe")]
    [InlineData("DeleteSelectedKeyframe")]
    [InlineData("KeyframeTime")]
    [InlineData("Loops")]
    [InlineData("RenameState")]
    [InlineData("RenameCategory")]
    [InlineData("RenameInstance")]
    public void AnEditOverAnUnreadableFile_IsRefusedOnce_UntilTheFileIsRepaired(string edit)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowAnimationsToEdit(editor);
        string path = editor.AnimationFilePath(button);
        byte[] readable = File.ReadAllBytes(path);
        string shown = Describe(editor.ViewModel.ToSave());
        int steps = editor.UndoManager.History.Actions.Count();
        File.WriteAllText(path, Unreadable);
        LoadFromDisk(editor, button);
        Describe(editor.ViewModel.ToSave()).ShouldBe(shown, "the tab keeps what it had");
        SelectWalkAndItsKeyframe(editor);
        int messages = editor.Dialogs.Messages.Count;

        MakeEdit(editor, button, edit, isRefused: true);

        File.ReadAllText(path).ShouldBe(Unreadable);
        Describe(editor.ViewModel.ToSave()).ShouldBe(shown);
        editor.ViewModel.Animations.ShouldContain(editor.ViewModel.SelectedAnimation.ShouldNotBeNull());
        editor.Dialogs.Messages.Skip(messages).Count(message => message.Contains(path) && message.Contains("Repair or delete")).ShouldBe(1);
        // The element's own part of a state, category or instance rename is still made, and undoes alone.
        bool changesTheElement = edit is "RenameState" or "RenameCategory" or "RenameInstance";
        editor.UndoManager.History.Actions.Count().ShouldBe(steps + (changesTheElement ? 1 : 0));
        if (changesTheElement)
        {
            editor.UndoManager.History.Actions.Last().UndoState.ShouldNotBeNull().Animations.ShouldBeNull();
            editor.Undo();
            File.ReadAllText(path).ShouldBe(Unreadable);
        }

        File.WriteAllBytes(path, readable);
        LoadFromDisk(editor, button);
        SelectWalkAndItsKeyframe(editor);
        MakeEdit(editor, button, edit, isRefused: false);
        string edited = Describe(editor.ReadSavedAnimations(button).ShouldNotBeNull());
        edited.ShouldNotBe(shown);
        Describe(editor.ViewModel.ToSave()).ShouldBe(edited);
        editor.Undo();
        File.ReadAllBytes(path).ShouldBe(readable);
    }

    [AvaloniaTheory]
    [InlineData("Same", false)]
    [InlineData("Same", true)]
    [InlineData("Renamed", false)]
    [InlineData("Renamed", true)]
    [InlineData("Copied", false)]
    [InlineData("Copied", true)]
    public void AFileUnreadableAtFirst_AndRepairedLater_KeepsItsAnimations_ThroughUndoAndRedo(string meanwhile, bool editsTheElement)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave menu = editor.AddComponent("Menu", Category, "Open");
        editor.SaveAll();
        File.WriteAllText(editor.AnimationFilePath(menu), Unreadable);
        editor.Select(menu);
        editor.StartScenario();
        if (meanwhile == "Renamed")
        {
            menu.Name = "Primary";
            TestAppBuilder.Services.GetRequiredService<IRenameLogic>().HandleRename(menu, null, "Menu", NameChangeAction.Rename, askAboutRename: false);
        }
        else if (meanwhile == "Copied")
        {
            editor.Dialogs.AnswerNextUserString("MenuCopy");
            TestAppBuilder.Services.GetRequiredService<IEditCommands>().DuplicateSelectedElement();
            menu = editor.SelectedState.SelectedElement.ShouldBeOfType<ComponentSave>();
        }
        editor.Layout();
        string path = editor.AnimationFilePath(menu);
        File.ReadAllText(path).ShouldBe(Unreadable);
        new ElementAnimationsSave { Animations = { new AnimationSave { Name = "Walk" }, new AnimationSave { Name = "Jump" } } }.Save(path);
        LoadFromDisk(editor, menu);

        if (editsTheElement)
        {
            using (editor.UndoManager.RequestLock())
            {
                menu.GetDefaultStateOrThrow().SetValue("X", 5f, "float");
            }
        }
        else
        {
            editor.AddAnimation("Run");
        }
        string edited = Describe(editor.ReadSavedAnimations(menu).ShouldNotBeNull());
        edited.ShouldBe(editsTheElement ? "Walk:, Jump:" : "Walk:, Jump:, Run:");

        editor.Undo();
        Describe(editor.ReadSavedAnimations(menu).ShouldNotBeNull()).ShouldBe("Walk:, Jump:");
        editor.Redo();
        Describe(editor.ReadSavedAnimations(menu).ShouldNotBeNull()).ShouldBe(edited);
    }

    [AvaloniaFact]
    public void AnEditWhileAnotherProgramHoldsTheFile_IsRefused_AndSaysToTryAgain()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowAnimationsToEdit(editor);
        SelectWalkAndItsKeyframe(editor);
        string path = editor.AnimationFilePath(button);
        byte[] before = File.ReadAllBytes(path);
        int messages = editor.Dialogs.Messages.Count;

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            MakeEdit(editor, button, "KeyframeTime", isRefused: true);
        }

        string message = editor.Dialogs.Messages.Skip(messages).ShouldHaveSingleItem();
        message.ShouldContain(path);
        message.ShouldContain("in use by another program");
        message.ShouldContain("Try again");
        message.ShouldNotContain("delete");
        File.ReadAllBytes(path).ShouldBe(before);

        SelectWalkAndItsKeyframe(editor);
        MakeEdit(editor, button, "KeyframeTime", isRefused: false);
        File.ReadAllBytes(path).ShouldNotBe(before);
        editor.Undo();
        File.ReadAllBytes(path).ShouldBe(before);
    }

    [AvaloniaTheory]
    [InlineData("Add Animation")]
    [InlineData("Rename Animation")]
    [InlineData("Duplicate Animation")]
    [InlineData("Delete Animation")]
    [InlineData("Squash/Stretch Frame Times")]
    [InlineData("DeleteSelectedAnimation")]
    [InlineData("MoveSelectedAnimationDown")]
    [InlineData("PasteAnimation")]
    [InlineData("AddStateKeyframe")]
    [InlineData("AddSubAnimation")]
    [InlineData("AddNamedEvent")]
    [InlineData("PasteKeyframe")]
    [InlineData("DeleteSelectedKeyframe")]
    [InlineData("KeyframeTime")]
    [InlineData("Loops")]
    [InlineData("RenameState")]
    [InlineData("RenameCategory")]
    [InlineData("RenameInstance")]
    public void AnEditOnATabLoadedBeforeTheFileCouldBeRead_IsRefusedOnce_AndTheTabShowsTheFile(string edit)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowAnimationsToEdit(editor);
        ComponentSave menu = editor.AddComponent("Menu", Category, "Open");
        editor.AddInstance(menu, "ButtonInstance", button);
        editor.Select(menu);
        editor.AddAnimation("Show");
        ChangeOnDisk(editor, menu, animations => animations[0].Animations.Add(new AnimationReferenceSave { Name = "ButtonInstance.Walk" }));
        LoadFromDisk(editor, menu);
        editor.Select(button);
        string path = editor.AnimationFilePath(button);
        ElementAnimationsSave repaired = editor.ReadSavedAnimations(button).ShouldNotBeNull();
        repaired.Animations.Add(new AnimationSave { Name = "FromDisk" });
        File.WriteAllText(path, Unreadable);
        LoadFromDisk(editor, button);
        SelectWalkAndItsKeyframe(editor);
        // No file event.
        repaired.Save(path);
        byte[] onDisk = File.ReadAllBytes(path);
        byte[] menuOnDisk = File.ReadAllBytes(editor.AnimationFilePath(menu));
        int messages = editor.Dialogs.Messages.Count;

        MakeEdit(editor, button, edit, isRefused: true);

        File.ReadAllBytes(path).ShouldBe(onDisk);
        File.ReadAllBytes(editor.AnimationFilePath(menu)).ShouldBe(menuOnDisk);
        Describe(editor.ViewModel.ToSave()).ShouldBe(Describe(repaired));
        editor.Dialogs.Messages.Skip(messages).Count(message => message.Contains(path) && message.Contains("Make the change again")).ShouldBe(1);

        if (edit is "RenameState" or "RenameCategory" or "RenameInstance")
        {
            editor.Undo();
            File.ReadAllBytes(path).ShouldBe(onDisk);
        }
        SelectWalkAndItsKeyframe(editor);
        MakeEdit(editor, button, edit, isRefused: false);
        Describe(editor.ReadSavedAnimations(button).ShouldNotBeNull()).ShouldNotBe(Describe(repaired));
        editor.Undo();
        File.ReadAllBytes(path).ShouldBe(onDisk);
    }

    [AvaloniaFact]
    public void AFileHeldWhenTheTabFirstLoadedIt_AndFreedWithoutAChange_KeepsItsAnimations()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave menu = editor.AddComponent("Menu", Category, "Open");
        editor.Select(editor.AddComponent("Button", Category, "Pressed"));
        editor.StartScenario();
        string path = editor.AnimationFilePath(menu);
        new ElementAnimationsSave { Animations = { new AnimationSave { Name = "Walk" }, new AnimationSave { Name = "Jump" } } }.Save(path);
        byte[] onDisk = File.ReadAllBytes(path);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            editor.Select(menu);
            AddRunRefusedWith("Try again");
        }

        AddRunRefusedWith("Make the change again");
        Describe(editor.ViewModel.ToSave()).ShouldBe("Walk:, Jump:");
        File.ReadAllBytes(path).ShouldBe(onDisk);

        editor.AddAnimation("Run");
        Describe(editor.ReadSavedAnimations(menu).ShouldNotBeNull()).ShouldBe("Walk:, Jump:, Run:");
        editor.Undo();
        Describe(editor.ReadSavedAnimations(menu).ShouldNotBeNull()).ShouldBe("Walk:, Jump:");

        void AddRunRefusedWith(string advice)
        {
            editor.Dialogs.AnswerNext<AddAnimationDialogViewModel>(dialog =>
            {
                dialog.Name = "Run";
                return true;
            });
            editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            editor.ViewModel.AddAnimation();
            editor.Layout();
            editor.ThrowIfPluginFailed();
            editor.Dialogs.Messages.Last().ShouldContain(advice);
        }
    }

    [AvaloniaTheory]
    [InlineData("Add Animation")]
    [InlineData("Rename Animation")]
    [InlineData("Duplicate Animation")]
    [InlineData("Delete Animation")]
    [InlineData("Squash/Stretch Frame Times")]
    [InlineData("DeleteSelectedAnimation")]
    [InlineData("MoveSelectedAnimationDown")]
    [InlineData("PasteAnimation")]
    [InlineData("AddStateKeyframe")]
    [InlineData("AddSubAnimation")]
    [InlineData("AddNamedEvent")]
    [InlineData("PasteKeyframe")]
    [InlineData("DeleteSelectedKeyframe")]
    [InlineData("KeyframeTime")]
    [InlineData("Loops")]
    public void AnEditWhileTheFileCannotBeWritten_IsRefusedOnce_AndCanBeMadeAfterwards(string edit)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowAnimationsToEdit(editor);
        string path = editor.AnimationFilePath(button);
        byte[] before = File.ReadAllBytes(path);
        string shown = Describe(editor.ViewModel.ToSave());
        SelectWalkAndItsKeyframe(editor);
        int messages = editor.Dialogs.Messages.Count;
        int steps = editor.UndoManager.History.Actions.Count();

        using (BlockWrites(path))
        {
            MakeEdit(editor, button, edit, isRefused: true);
        }

        editor.Dialogs.Messages.Skip(messages).Count(message => message.Contains(path) && message.Contains("in use by another program")).ShouldBe(1);
        Describe(editor.ViewModel.ToSave()).ShouldBe(shown);
        File.ReadAllBytes(path).ShouldBe(before);
        editor.UndoManager.History.Actions.Count().ShouldBe(steps);

        SelectWalkAndItsKeyframe(editor);
        MakeEdit(editor, button, edit, isRefused: false);
        File.ReadAllBytes(path).ShouldNotBe(before);
        editor.Undo();
        File.ReadAllBytes(path).ShouldBe(before);
    }

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void UndoAndRedoWhileTheFileCannotBeWritten_SaySo_AndTheHistoryStillFitsTheFile(int undos)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        editor.AddAnimation("Jump");
        string path = editor.AnimationFilePath(button);
        byte[] before = File.ReadAllBytes(path);
        string shown = Describe(editor.ViewModel.ToSave());
        int undoIndex = editor.UndoManager.History.UndoIndex;
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        int outputBefore = output.OutputText.Length;

        using (BlockWrites(path))
        {
            for (int i = 0; i < undos; i++)
            {
                editor.Undo();
            }
            editor.UndoManager.History.UndoIndex.ShouldBe(undoIndex - undos);
            output.OutputText.Substring(outputBefore).Split("Undo left the animations of \"Button\" alone because their file cannot be written")
                .Length.ShouldBe(undos + 1);
            Describe(editor.ViewModel.ToSave()).ShouldBe(shown);
            editor.Redo();
        }
        File.ReadAllBytes(path).ShouldBe(before);

        while (editor.UndoManager.CanUndo())
        {
            editor.Undo();
        }
        File.Exists(path).ShouldBeFalse();
        while (editor.UndoManager.CanRedo())
        {
            editor.Redo();
        }
        File.ReadAllBytes(path).ShouldBe(before);
        Describe(editor.ViewModel.ToSave()).ShouldBe(shown);
    }

    // Lets the file be read but not written. Windows refuses the write because of the open file; elsewhere a lock stops
    // nobody from replacing a file, but a read-only folder does.
    private static IDisposable BlockWrites(string path) => OperatingSystem.IsWindows()
        ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
        : new ReadOnlyFolder(Path.GetDirectoryName(path)!);

    [UnsupportedOSPlatform("windows")]
    private sealed class ReadOnlyFolder : IDisposable
    {
        private readonly string _path;
        private readonly UnixFileMode _mode;

        public ReadOnlyFolder(string path)
        {
            _path = path;
            _mode = File.GetUnixFileMode(path);
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        public void Dispose() => File.SetUnixFileMode(_path, _mode);
    }

    [AvaloniaFact]
    public void DeletingAnUnreadableFile_LetsTheAnimationsBeEditedAgain()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        string path = editor.AnimationFilePath(button);
        File.WriteAllText(path, Unreadable);
        LoadFromDisk(editor, button);

        File.Delete(path);
        LoadFromDisk(editor, button);
        editor.ViewModel.Animations.ShouldBeEmpty();
        editor.AddAnimation("Run");

        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single().Name.ShouldBe("Run");
    }

    [AvaloniaFact]
    public void AnAnimationRenameOverAnUnreadableFile_LeavesTheElementsThatPlayItAlone()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowAnimationsToEdit(editor);
        ComponentSave menu = editor.AddComponent("Menu", Category, "Open");
        editor.AddInstance(menu, "ButtonInstance", button);
        editor.Select(menu);
        editor.AddAnimation("Show");
        ChangeOnDisk(editor, menu, animations => animations[0].Animations.Add(new AnimationReferenceSave { Name = "ButtonInstance.Walk" }));
        LoadFromDisk(editor, menu);
        editor.Select(button);
        File.WriteAllText(editor.AnimationFilePath(button), Unreadable);
        LoadFromDisk(editor, button);
        SelectWalkAndItsKeyframe(editor);
        ProjectFileSnapshot before = editor.SnapshotFiles();

        MakeEdit(editor, button, "Rename Animation", isRefused: true);

        editor.SnapshotFiles().ShouldMatch(before, "a refused rename");
    }

    [AvaloniaFact]
    public void AnElementRename_MovesItsUnreadableAnimationFile()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowAnimationsToEdit(editor);
        string shown = Describe(editor.ViewModel.ToSave());
        string oldPath = editor.AnimationFilePath(button);
        File.WriteAllText(oldPath, Unreadable);
        LoadFromDisk(editor, button);

        button.Name = "Primary";
        TestAppBuilder.Services.GetRequiredService<IRenameLogic>().HandleRename(button, null, "Button", NameChangeAction.Rename, askAboutRename: false);
        editor.Layout();
        editor.ThrowIfPluginFailed();

        File.Exists(oldPath).ShouldBeFalse();
        File.ReadAllText(editor.AnimationFilePath(button)).ShouldBe(Unreadable);
        editor.Select(editor.AddComponent("Other", Category, "Pressed"));
        editor.Select(button);
        Describe(editor.ViewModel.ToSave()).ShouldBe(shown);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnInstanceRename_InAnElementWithThreeStates_ReachesEveryReference_AsOneUndoStep(bool baseHasTheOldName)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowAnimationsToEdit(editor);
        ComponentSave icon = editor.Project.Components.Single(component => component.Name == "Icon");
        if (baseHasTheOldName)
        {
            ComponentSave parent = editor.AddComponent("Parent", "ParentCategory", "On");
            editor.AddInstance(parent, "IconInstance", icon);
            button.BaseType = "Parent";
        }
        ComponentSave derived = editor.AddComponent("Derived", "DerivedCategory", "On");
        derived.BaseType = "Button";
        editor.AddInstance(derived, "IconInstance", icon).DefinedByBase = true;
        editor.AddInstance(button, "Child", icon);
        foreach (StateSave state in button.AllStates.Concat(derived.AllStates))
        {
            state.SetValue("IconInstance.X", 5f, "float");
        }
        foreach (StateSave state in button.AllStates)
        {
            state.SetValue("Child.Parent", "IconInstance", "string");
        }
        button.AllStates.Count().ShouldBe(3);
        editor.Select(icon);
        editor.Select(button);
        ProjectFileSnapshot start = editor.StartScenario();
        int steps = editor.UndoManager.History.Actions.Count();

        Rename(editor, button, "instance");
        editor.Layout();
        ProjectFileSnapshot renamed = editor.SnapshotFiles();

        foreach (StateSave state in button.AllStates)
        {
            state.GetValue("Badge.X").ShouldBe(5f, state.Name);
            state.GetValue("Child.Parent").ShouldBe("Badge", state.Name);
            state.GetVariableSave("IconInstance.X").ShouldBeNull(state.Name);
        }
        derived.AllStates.ShouldAllBe(state => state.GetVariableSave("Badge.X") != null && state.GetVariableSave("IconInstance.X") == null);
        string[] inherited = baseHasTheOldName ? new[] { "Badge", "Child", "IconInstance" } : new[] { "Badge", "Child" };
        button.Instances.Select(instance => instance.Name).Order().ShouldBe(inherited);
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations[0].Animations.Single().Name.ShouldBe("Badge.Blink");
        editor.UndoManager.History.Actions.Count().ShouldBe(steps + 1);

        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(start, "undo");
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(renamed, "redo");
    }

    private const string Unreadable = "<ElementAnimationsSave><Animations><AnimationSave><Name>Walk";

    // Walk shows a state and plays the icon's animation; Jump is empty.
    private static ComponentSave ShowAnimationsToEdit(AnimationEditorHarness editor)
    {
        ComponentSave button = ShowButtonWithIcon(editor, new AnimationSave
        {
            Name = "Walk",
            States = { new AnimatedStateSave { StateName = $"{Category}/Pressed" } },
            Animations = { new AnimationReferenceSave { Name = "IconInstance.Blink", Time = 1 } },
        });
        editor.AddAnimation("Jump");
        return button;
    }

    private static void SelectWalkAndItsKeyframe(AnimationEditorHarness editor)
    {
        AnimationViewModel walk = editor.ViewModel.Animations.Single(animation => animation.Name == "Walk");
        editor.Click(editor.RowFor(editor.AnimationList, walk));
        editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[0]));
    }

    private static void MakeEdit(AnimationEditorHarness editor, ComponentSave button, string edit, bool isRefused)
    {
        ElementAnimationsViewModel tab = editor.ViewModel;
        AnimationViewModel walk = tab.SelectedAnimation.ShouldNotBeNull();
        if (edit.StartsWith("Delete", StringComparison.Ordinal))
        {
            editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        }
        if (isRefused)
        {
            editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        }
        switch (edit)
        {
            case "Add Animation":
                editor.Dialogs.AnswerNext<AddAnimationDialogViewModel>(dialog =>
                {
                    dialog.Name = "Run";
                    return true;
                });
                tab.AddAnimation();
                break;
            case "Rename Animation":
                editor.Dialogs.AnswerNextUserString("Stride");
                PickAnimationMenu();
                break;
            case "Squash/Stretch Frame Times":
                editor.Dialogs.AnswerNextUserString("4");
                PickAnimationMenu();
                break;
            case "Duplicate Animation":
            case "Delete Animation":
                PickAnimationMenu();
                break;
            case "DeleteSelectedAnimation":
                tab.DeleteSelectedAnimation();
                break;
            case "MoveSelectedAnimationDown":
                tab.MoveSelectedAnimationDown();
                break;
            case "PasteAnimation":
                tab.AddCopy(walk.Clone(), "Walk");
                break;
            case "AddStateKeyframe":
                editor.PickAddKeyframe("State", Category, "Released");
                break;
            case "AddSubAnimation":
                editor.Dialogs.AnswerNext<SubAnimationSelectionDialogViewModel>(dialog =>
                {
                    dialog.SelectedAnimation = tab.Animations.Single(animation => animation.Name == "Jump");
                    return true;
                });
                tab.AddSubAnimation();
                break;
            case "AddNamedEvent":
                editor.Dialogs.AnswerNextUserString("Step");
                tab.AddNamedEvent();
                break;
            case "PasteKeyframe":
                tab.CopySelectedKeyframe();
                tab.PasteKeyframe();
                break;
            case "DeleteSelectedKeyframe":
                tab.DeleteSelectedKeyframe();
                break;
            case "KeyframeTime":
                walk.Keyframes[0].Time = 0.5f;
                break;
            case "Loops":
                walk.ToggleLoop();
                break;
            default:
                Rename(editor, button, edit.Substring("Rename".Length).ToLowerInvariant());
                break;
        }
        editor.Layout();
        editor.ThrowIfPluginFailed();

        void PickAnimationMenu() => tab.AnimationRightClickItems.Single(item => item.Text == edit).Action!();
    }

    private static string Describe(ElementAnimationsSave save) => string.Join(", ", save.Animations.Select(animation =>
        $"{animation.Name}{(animation.Loops ? " loops" : "")}:" +
        string.Join(" ", animation.States.Select(state => $"{state.StateName}@{state.Time}")
            .Concat(animation.Animations.Select(played => $"{played.Name}@{played.Time}"))
            .Concat(animation.Events.Select(named => $"{named.Name}@{named.Time}")))));

    [AvaloniaFact]
    public void Undo_AfterVisitingAnotherElement_RevertsTheFirstElementsAnimationEdit()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        ComponentSave icon = editor.AddComponent("Icon", Category, "Dim");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        editor.AddStateKeyframe($"{Category}/Released");
        editor.Select(icon);
        editor.Select(button);
        editor.ViewModel.Animations.Single().Keyframes.Count.ShouldBe(2);

        editor.UndoManager.PerformUndo();
        editor.Layout();

        editor.ViewModel.Animations.Single().Keyframes.Select(keyframe => keyframe.StateName).ShouldBe(new[] { $"{Category}/Pressed" });
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single().States.Count.ShouldBe(1);
    }

    [AvaloniaFact]
    public void SwitchingBetweenAnimatedElementsRepeatedly_AlwaysShowsTheRightOne()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed");
        ComponentSave icon = editor.AddComponent("Icon", Category, "Dim");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        editor.Select(icon);
        editor.AddAnimation("Blink");
        editor.AddStateKeyframe($"{Category}/Dim");

        for (int i = 0; i < 10; i++)
        {
            editor.Select(button);
            editor.ViewModel.Animations.Single().Name.ShouldBe("Walk");
            editor.AnimationList.Items.Count.ShouldBe(1);
            editor.Select(icon);
            AnimationViewModel blink = editor.ViewModel.Animations.Single();
            blink.Name.ShouldBe("Blink");
            // A reloaded element starts with no animation selected, so the timeline is empty.
            editor.Timeline.Rows.ShouldBeEmpty();
            editor.Click(editor.RowFor(editor.AnimationList, blink));
            editor.Timeline.Rows.Single().Items.Single().StateName.ShouldBe($"{Category}/Dim");
        }
    }

    [AvaloniaFact]
    public void UndoingAnEditMadeAfterAnExternalEdit_RevertsOnlyTheEdit()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        AddRunOnDisk(editor, button);
        LoadFromDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();
        editor.AddStateKeyframe($"{Category}/Released");
        ProjectFileSnapshot edited = editor.SnapshotFiles();

        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(external, "undo");
        editor.ViewModel.Animations.Select(animation => animation.Name).ShouldBe(new[] { "Walk", "Run" });
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(edited, "redo");
    }

    [AvaloniaFact]
    public void UndoingAnEditOfAnInstanceInAnotherElement_KeepsAnExternalEditOfThatElementsAnimations()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        ComponentSave menu = editor.AddComponent("Menu", Category, "Open");
        InstanceSave inButton = editor.AddInstance(button, "IconInstance", editor.AddComponent("Icon", Category, "Dim"));
        InstanceSave inMenu = editor.AddInstance(menu, "ButtonInstance", button);
        editor.Select(menu);
        editor.SelectedState.SelectedInstances = new[] { inMenu, inButton };
        AddRunOnDisk(editor, button);
        LoadFromDisk(editor, button);
        using (editor.UndoManager.RequestLock())
        {
            button.GetDefaultStateOrThrow().SetValue("IconInstance.X", 5f, "float");
        }
        editor.UndoManager.History.Actions.Last().SelfAndParts.ShouldContain(part => part.Element == button);

        editor.UndoManager.PerformUndo();

        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Select(animation => animation.Name).ShouldBe(new[] { "Walk", "Run" });
    }

    [AvaloniaFact]
    public void UndoingAnEditOfAnAnimation_KeepsAnotherOneAddedOnDisk()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        editor.AddStateKeyframe($"{Category}/Released");
        AddRunOnDisk(editor, button);
        LoadFromDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();

        editor.Undo();
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Select(animation => (animation.Name, animation.States.Count))
            .ShouldBe(new[] { ("Walk", 1), ("Run", 1) });
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(external, "redo");
        editor.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoingAnEditOfAnAnimationThatChangedOnDisk_LeavesTheFileAlone()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        editor.AddStateKeyframe($"{Category}/Released");
        ProjectFileSnapshot beforeExternal = editor.SnapshotFiles();
        string path = editor.AnimationFilePath(button);
        byte[] original = File.ReadAllBytes(path);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        onDisk.Animations.Single().States[0].Time = 0.25f;
        onDisk.Save(path);
        LoadFromDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();

        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(external, "undo");
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(external, "redo");

        // With the file put back, the step applies again.
        File.WriteAllBytes(path, original);
        LoadFromDisk(editor, button);
        editor.Undo();
        editor.ViewModel.Animations.Single().Keyframes.Count.ShouldBe(1);
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(beforeExternal, "redo with the file put back");
    }

    // The older step names what the rename renamed, so it can only be undone once the rename is.
    [AvaloniaTheory]
    [InlineData("state", false)]
    [InlineData("state", true)]
    [InlineData("category", false)]
    [InlineData("category", true)]
    [InlineData("instance", false)]
    [InlineData("instance", true)]
    public void UndoingPastARename_AfterAnExternalEdit_KeepsTheElementAndItsKeyframesTogether(string renamed, bool changesWalkOnDisk)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave icon = editor.AddComponent("Icon", Category, "Dim");
        editor.Select(icon);
        editor.AddAnimation("Blink");
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        InstanceSave instance = editor.AddInstance(button, "IconInstance", icon);
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        string path = editor.AnimationFilePath(button);
        ElementAnimationsSave withBlink = ElementAnimationsSave.Load(path);
        withBlink.Animations.Single().Animations.Add(new AnimationReferenceSave { Name = "IconInstance.Blink", Time = 1 });
        withBlink.Save(path);
        LoadFromDisk(editor, button);
        editor.StartScenario();
        StateSave pressed = button.Categories.Single().States[0];
        using (editor.UndoManager.RequestLock())
        {
            pressed.SetValue("X", 5f, "float");
            button.GetDefaultStateOrThrow().SetValue("IconInstance.X", 5f, instance);
        }
        string[] before = NamesIn(editor, button);
        Rename(editor, button, renamed);
        string[] after = NamesIn(editor, button);
        after.ShouldNotBe(before);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        AnimationSave run = FileManager.CloneSaveObject(onDisk.Animations.Single());
        run.Name = "Run";
        onDisk.Animations.Add(run);
        if (changesWalkOnDisk)
        {
            onDisk.Animations[0].States[0].Time = 0.25f;
        }
        onDisk.Save(path);
        LoadFromDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();

        for (int round = 0; round < 2; round++)
        {
            editor.Undo();
            NamesIn(editor, button).ShouldBe(before);
            button.GetDefaultStateOrThrow().GetValue("IconInstance.X").ShouldBe(5f);
            editor.Undo();
            NamesIn(editor, button).ShouldBe(before);
            button.GetDefaultStateOrThrow().Variables.ShouldNotContain(item => item.Name.EndsWith("Instance.X", StringComparison.Ordinal));
            editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations[0].States[0].Time.ShouldBe(changesWalkOnDisk ? 0.25f : 0f);
            editor.Redo();
            editor.Redo();
            NamesIn(editor, button).ShouldBe(after);
            editor.SnapshotFiles().ShouldMatch(external, "undo twice, redo twice");
        }
        editor.Undo();
        editor.Undo();
        editor.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoingAnAnimationRename_AfterItChangedOnDisk_TakesTheNameBackAndKeepsTheChange()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        editor.Dialogs.AnswerNextUserString("Stroll");
        editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == "Rename Animation").Action!();
        string path = editor.AnimationFilePath(button);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        onDisk.Animations.Single().States[0].Time = 0.25f;
        onDisk.Animations.Add(new AnimationSave { Name = "Run", Animations = { new AnimationReferenceSave { Name = "Stroll" } } });
        onDisk.Save(path);
        LoadFromDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();

        editor.Undo();
        ElementAnimationsSave undone = editor.ReadSavedAnimations(button).ShouldNotBeNull();
        undone.Animations.Select(animation => animation.Name).ShouldBe(new[] { "Walk", "Run" });
        undone.Animations[0].States.Single().Time.ShouldBe(0.25f);
        undone.Animations[1].Animations.Single().Name.ShouldBe("Walk");
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(external, "redo");
        editor.AssertOracles();
    }

    // The keyframes name what the rename gives, so a rename can repair one without rewriting it.
    [AvaloniaTheory]
    [InlineData("state")]
    [InlineData("instance")]
    public void UndoingARename_WithNoChangeOnDisk_LeavesAKeyframeTheRenameRepaired(string renamed)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithIcon(editor, new AnimationSave
        {
            Name = "Walk",
            States = { new AnimatedStateSave { StateName = $"{Category}/Down" } },
            Animations = { new AnimationReferenceSave { Name = "Badge.Blink", Time = 1 } },
        });

        AssertRenameUndoesByteForByte(editor, button, renamed);
    }

    [AvaloniaFact]
    public void RedoingAnInstanceRename_WithNoChangeOnDisk_LeavesADerivedElementsAnimationsAsTheEditDid()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithIcon(editor, new AnimationSave { Name = "Walk" });
        ComponentSave derived = editor.AddComponent("Derived", "Own", "A");
        derived.BaseType = "Button";
        derived.Instances.Add(new InstanceSave { Name = "IconInstance", BaseType = "Icon", ParentContainer = derived, DefinedByBase = true });
        editor.Select(derived);
        editor.AddAnimation("Glow");
        ChangeOnDisk(editor, derived, animations => animations[0].Animations.Add(new AnimationReferenceSave { Name = "IconInstance.Blink" }));
        LoadFromDisk(editor, derived);
        editor.SaveAll();
        editor.Select(button);

        AssertRenameUndoesByteForByte(editor, button, "instance");
    }

    private static void AssertRenameUndoesByteForByte(AnimationEditorHarness editor, ComponentSave button, string renamed)
    {
        ProjectFileSnapshot start = editor.SnapshotFiles();
        Rename(editor, button, renamed);
        ProjectFileSnapshot edited = editor.SnapshotFiles();
        for (int round = 0; round < 2; round++)
        {
            editor.Undo();
            editor.SnapshotFiles().ShouldMatch(start, "undo");
            editor.Redo();
            editor.SnapshotFiles().ShouldMatch(edited, "redo");
        }
    }

    [AvaloniaFact]
    public void UndoingAnAnimationDelete_WhenTheFileCannotBeRead_LeavesTheFileAloneAndSaysSo()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        editor.AddAnimation("Jump");
        editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        editor.ViewModel.DeleteSelectedAnimation();
        string path = editor.AnimationFilePath(button);
        File.WriteAllText(path, "<ElementAnimationsSave><Animations>");
        LoadFromDisk(editor, button);

        AssertLeavesTheFileAlone(editor, path);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndoingAnEditOfOneOfTwoAnimationsWithTheSameName_AfterAnExternalEdit_LeavesTheFileAloneAndSaysSo(bool isRename)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        ChangeOnDisk(editor, button, animations =>
            animations.Add(new AnimationSave { Name = "Walk", States = { new AnimatedStateSave { StateName = $"{Category}/Released", Time = 2 } } }));
        LoadFromDisk(editor, button);
        editor.Click(editor.RowFor(editor.AnimationList, editor.ViewModel.Animations[1]));
        if (isRename)
        {
            editor.Dialogs.AnswerNextUserString("Stride");
            editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == "Rename Animation").Action!();
        }
        else
        {
            editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            editor.ViewModel.DeleteSelectedAnimation();
        }
        AddRunOnDisk(editor, button);
        LoadFromDisk(editor, button);

        AssertLeavesTheFileAlone(editor, editor.AnimationFilePath(button));
    }

    private static void AssertLeavesTheFileAlone(AnimationEditorHarness editor, string path)
    {
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        string external = File.ReadAllText(path);
        int undoIndex = editor.UndoManager.History.UndoIndex;
        int before = output.OutputText.Length;

        editor.Undo();
        File.ReadAllText(path).ShouldBe(external);
        editor.UndoManager.History.UndoIndex.ShouldBe(undoIndex - 1);
        output.OutputText.Substring(before).Split("Undo left the animations of \"Button\" alone").Length.ShouldBe(2);
        editor.Redo();
        File.ReadAllText(path).ShouldBe(external);
        editor.UndoManager.History.UndoIndex.ShouldBe(undoIndex);
    }

    [AvaloniaFact]
    public void Undo_BeforeTheTabReadAnExternalEdit_KeepsIt()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        AddRunOnDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();

        editor.Undo();
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Select(animation => (animation.Name, animation.States.Count))
            .ShouldBe(new[] { ("Walk", 0), ("Run", 1) });
        editor.ViewModel.Animations.Select(animation => animation.Name).ShouldBe(new[] { "Walk", "Run" });
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(external, "redo");
    }

    [AvaloniaFact]
    public void AnExternalEditOfAnotherElement_DuringAnEdit_LeavesTheEditUndoable()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave other = editor.AddComponent("Other", Category, "Pressed");
        editor.Select(other);
        editor.AddAnimation("Blink");
        ComponentSave button = ShowButtonWithWalk(editor);
        int steps = editor.UndoManager.History.Actions.Count();

        using (editor.UndoManager.RequestLock())
        {
            editor.ViewModel.SelectedAnimation!.Keyframes[0].Time = 3;
            AddRunOnDisk(editor, other);
            LoadFromDisk(editor, other);
        }

        editor.UndoManager.History.Actions.Count().ShouldBe(steps + 1);
        editor.Undo();
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single().States.Single().Time.ShouldBe(0);
    }

    [AvaloniaTheory]
    [InlineData("Add Animation", "Walk:Pressed, Run:Pressed, Jump:")]
    [InlineData("Rename Animation", "Jump:Pressed, Run:Pressed")]
    [InlineData("Squash/Stretch Frame Times", "Walk:Pressed, Run:Pressed")]
    [InlineData("Delete Animation", "Run:Pressed")]
    [InlineData("DeleteSelectedAnimation", "Run:Pressed")]
    [InlineData("DeleteSelectedKeyframe", "Walk:, Run:Pressed")]
    [InlineData("AddSubAnimation", "Walk:Pressed>Run, Run:Pressed")]
    [InlineData("AddNamedEvent", "Walk:Pressed!Step, Run:Pressed")]
    public void AnEditFromADialog_WhenTheTabReloadedMeanwhile_IsMadeAndSaved(string edit, string expected)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        AnimatedKeyframeViewModel pressed = editor.ViewModel.SelectedAnimation!.Keyframes.Single();
        pressed.Time = 1;
        editor.ViewModel.SelectedAnimation.SelectedKeyframe = pressed;
        ElementAnimationsViewModel opened = editor.ViewModel;
        void Reload()
        {
            AddRunOnDisk(editor, button);
            LoadFromDisk(editor, button);
            editor.ViewModel.ShouldNotBeSameAs(opened);
        }

        switch (edit)
        {
            case "Add Animation":
                editor.Dialogs.AnswerNext<AddAnimationDialogViewModel>(dialog =>
                {
                    Reload();
                    dialog.Name = "Run";
                    dialog.Validator!("Run").ShouldNotBeNull("the reload brought a Run");
                    dialog.Name = "Jump";
                    return true;
                });
                opened.AddAnimation();
                editor.ViewModel.SelectedAnimation.ShouldNotBeNull().Name.ShouldBe("Jump");
                break;
            case "Rename Animation":
                editor.Dialogs.AnswerNextUserStringAfter(Reload, "Jump");
                opened.AnimationRightClickItems.Single(item => item.Text == edit).Action!();
                break;
            case "Squash/Stretch Frame Times":
                editor.Dialogs.AnswerNextUserStringAfter(Reload, "4");
                opened.AnimationRightClickItems.Single(item => item.Text == edit).Action!();
                editor.ViewModel.SelectedAnimation.ShouldNotBeNull().Keyframes.Single().Time.ShouldBe(4);
                break;
            case "AddNamedEvent":
                editor.Dialogs.AnswerNextUserStringAfter(Reload, "Step");
                opened.AddNamedEvent();
                break;
            case "AddSubAnimation":
                editor.Dialogs.AnswerNext<SubAnimationSelectionDialogViewModel>(dialog =>
                {
                    Reload();
                    dialog.SelectedAnimation = editor.ViewModel.Animations.Single(animation => animation.Name == "Run");
                    return true;
                });
                opened.AddSubAnimation();
                break;
            default:
                editor.Dialogs.AnswerNextMessageAfter(Reload, MessageDialogResult.Affirmative);
                if (edit == "Delete Animation")
                {
                    opened.AnimationRightClickItems.Single(item => item.Text == edit).Action!();
                }
                else if (edit == "DeleteSelectedAnimation")
                {
                    opened.DeleteSelectedAnimation();
                }
                else
                {
                    opened.DeleteSelectedKeyframe();
                }
                break;
        }
        editor.Layout();
        editor.ThrowIfPluginFailed();

        DescribeNames(editor.ReadSavedAnimations(button).ShouldNotBeNull()).ShouldBe(expected);
        DescribeNames(editor.ViewModel.ToSave()).ShouldBe(expected);
        editor.Undo();
        DescribeNames(editor.ReadSavedAnimations(button).ShouldNotBeNull()).ShouldBe("Walk:Pressed, Run:Pressed");
    }

    [AvaloniaTheory]
    [InlineData("Rename Animation", "Replaced")]
    [InlineData("Rename Animation", "Renamed")]
    [InlineData("Rename Animation", "Twin removed")]
    [InlineData("Squash/Stretch Frame Times", "Replaced")]
    [InlineData("Delete Animation", "Replaced")]
    [InlineData("DeleteSelectedAnimation", "Replaced")]
    [InlineData("AddSubAnimation", "Replaced")]
    [InlineData("AddSubAnimation", "Keyframe replaced")]
    [InlineData("AddNamedEvent", "Replaced")]
    [InlineData("AddNamedEvent", "Keyframe replaced")]
    [InlineData("DeleteSelectedKeyframe", "Replaced")]
    [InlineData("DeleteSelectedKeyframe", "Keyframe replaced")]
    public void AnEditFromADialog_WhoseAnimationOrKeyframeLeftTheFileMeanwhile_IsDroppedWithOneMessage(string edit, string onDisk)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowTwoWalks(editor, areTwins: onDisk == "Twin removed");
        string path = editor.AnimationFilePath(button);
        int steps = editor.UndoManager.History.Actions.Count();
        string changed = "";

        EditFromADialog(editor, edit, () =>
        {
            ChangeOnDisk(editor, button, animations =>
            {
                switch (onDisk)
                {
                    case "Replaced":
                        animations[1] = StateAnimation("Other", "Released", 3);
                        break;
                    case "Renamed":
                        animations[1].Name = "Swim";
                        break;
                    case "Twin removed":
                        animations.RemoveAt(1);
                        animations.Add(StateAnimation("Other", "Released", 3));
                        break;
                    default:
                        animations[1].States[0] = new AnimatedStateSave { StateName = $"{Category}/Pressed", Time = 9 };
                        break;
                }
            });
            LoadFromDisk(editor, button);
            changed = File.ReadAllText(path);
        });

        File.ReadAllText(path).ShouldBe(changed);
        Describe(editor.ViewModel.ToSave()).ShouldBe(Describe(ElementAnimationsSave.Load(path)));
        editor.UndoManager.History.Actions.Count().ShouldBe(steps);
        editor.Dialogs.Messages.Count(message => message.Contains("Nothing was changed")).ShouldBe(1);
    }

    [AvaloniaTheory]
    [InlineData("Rename Animation", "Jump:Pressed@1, Walk:Pressed@1, Jump2:Released@2")]
    [InlineData("Squash/Stretch Frame Times", "Jump:Pressed@1, Walk:Pressed@1, Walk:Released@4")]
    [InlineData("DeleteSelectedAnimation", "Jump:Pressed@1, Walk:Pressed@1")]
    [InlineData("AddNamedEvent", "Jump:Pressed@1, Walk:Pressed@1, Walk:Released@2 Step@3")]
    [InlineData("DeleteSelectedKeyframe", "Jump:Pressed@1, Walk:Pressed@1, Walk:")]
    public void AnEditFromADialog_OfTheSecondOfTwoAnimationsWithOneName_EditsThatOneAfterAReload(string edit, string expected)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowTwoWalks(editor, areTwins: true);

        EditFromADialog(editor, edit, () =>
        {
            ChangeOnDisk(editor, button, animations => animations.Insert(0, StateAnimation("Jump", "Pressed", 1)));
            LoadFromDisk(editor, button);
        });

        Describe(editor.ReadSavedAnimations(button).ShouldNotBeNull()).Replace($"{Category}/", "").ShouldBe(expected);
        editor.Undo();
        Describe(editor.ReadSavedAnimations(button).ShouldNotBeNull()).Replace($"{Category}/", "")
            .ShouldBe("Jump:Pressed@1, Walk:Pressed@1, Walk:Released@2");
    }

    private static AnimationSave StateAnimation(string name, string state, float time) =>
        new AnimationSave { Name = name, States = { new AnimatedStateSave { StateName = $"{Category}/{state}", Time = time } } };

    // The second animation and its keyframe are selected; the first has the same name when they are twins.
    private static ComponentSave ShowTwoWalks(AnimationEditorHarness editor, bool areTwins)
    {
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        new ElementAnimationsSave
        {
            Animations = { StateAnimation(areTwins ? "Walk" : "Run", "Pressed", 1), StateAnimation("Walk", "Released", 2) },
        }.Save(editor.AnimationFilePath(button));
        editor.Select(button);
        editor.StartScenario();
        AnimationViewModel walk = editor.ViewModel.Animations[1];
        editor.Click(editor.RowFor(editor.AnimationList, walk));
        editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[0]));
        return button;
    }

    private static void EditFromADialog(AnimationEditorHarness editor, string edit, Action whileOpen)
    {
        ElementAnimationsViewModel opened = editor.ViewModel;
        string? text = edit switch { "Rename Animation" => "Jump2", "Squash/Stretch Frame Times" => "4", "AddNamedEvent" => "Step", _ => null };
        if (text != null)
        {
            editor.Dialogs.AnswerNextUserStringAfter(whileOpen, text);
        }
        else if (edit == "AddSubAnimation")
        {
            editor.Dialogs.AnswerNext<SubAnimationSelectionDialogViewModel>(dialog =>
            {
                dialog.SelectedAnimation = opened.Animations[0];
                whileOpen();
                return true;
            });
        }
        else
        {
            editor.Dialogs.AnswerNextMessageAfter(whileOpen, MessageDialogResult.Affirmative);
        }
        // For the message that nothing was changed.
        editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        switch (edit)
        {
            case "AddSubAnimation":
                opened.AddSubAnimation();
                break;
            case "AddNamedEvent":
                opened.AddNamedEvent();
                break;
            case "DeleteSelectedAnimation":
                opened.DeleteSelectedAnimation();
                break;
            case "DeleteSelectedKeyframe":
                opened.DeleteSelectedKeyframe();
                break;
            default:
                opened.AnimationRightClickItems.Single(item => item.Text == edit).Action!();
                break;
        }
        editor.Layout();
        editor.ThrowIfPluginFailed();
    }

    private static string DescribeNames(ElementAnimationsSave save) => string.Join(", ", save.Animations.Select(animation =>
        $"{animation.Name}:{string.Concat(animation.States.Select(state => state.StateName.Split('/').Last()))}" +
        string.Concat(animation.Animations.Select(played => $">{played.Name}")) + string.Concat(animation.Events.Select(named => $"!{named.Name}"))));

    private static ComponentSave ShowButtonWithIcon(AnimationEditorHarness editor, AnimationSave animation)
    {
        ComponentSave icon = editor.AddComponent("Icon", Category, "Dim");
        editor.Select(icon);
        editor.AddAnimation("Blink");
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.AddInstance(button, "IconInstance", icon);
        editor.Select(button);
        editor.AddAnimation("Setup");
        ChangeOnDisk(editor, button, animations =>
        {
            animations.Clear();
            animations.Add(animation);
        });
        LoadFromDisk(editor, button);
        // Selecting it again takes the undo baseline from the file.
        editor.Select(icon);
        editor.Select(button);
        editor.StartScenario();
        return button;
    }

    private static void ChangeOnDisk(AnimationEditorHarness editor, ComponentSave component, Action<List<AnimationSave>> change)
    {
        string path = editor.AnimationFilePath(component);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        change(onDisk.Animations);
        onDisk.Save(path);
    }

    // What each animation's keyframes name, checked against what the element has.
    private static string[] NamesIn(AnimationEditorHarness editor, ComponentSave button)
    {
        StateSaveCategory category = button.Categories.Single();
        ElementAnimationsSave saved = editor.ReadSavedAnimations(button).ShouldNotBeNull();
        foreach (AnimationSave animation in saved.Animations)
        {
            animation.States.Single().StateName.ShouldBe($"{category.Name}/{category.States[0].Name}", animation.Name);
            animation.Animations.Single().SourceObject.ShouldBe(button.Instances.Single().Name, animation.Name);
        }
        button.GetDefaultStateOrThrow().Variables.Where(item => item.SourceObject != null)
            .ShouldAllBe(item => item.SourceObject == button.Instances.Single().Name);
        button.GetDefaultStateOrThrow().Variables.Where(item => item.Name.EndsWith("State", StringComparison.Ordinal) && item.Name != "State" && item.SourceObject == null)
            .ShouldAllBe(item => item.Name == category.Name + "State");
        return new[] { category.Name, category.States[0].Name, button.Instances.Single().Name };
    }

    private static void Rename(AnimationEditorHarness editor, ComponentSave button, string what, string instanceName = "IconInstance")
    {
        IEditCommands edit = TestAppBuilder.Services.GetRequiredService<IEditCommands>();
        if (what == "instance")
        {
            InstanceSave instance = button.Instances.Single(item => item.Name == instanceName);
            editor.SelectedState.SelectedInstance = instance;
            instance.Name = "Badge";
            TestAppBuilder.Services.GetRequiredService<ISetVariableLogic>()
                .PropertyValueChanged("Name", instanceName, instance, button.GetDefaultStateOrThrow());
        }
        else
        {
            editor.Dialogs.AnswerNextUserString("Down");
            if (what == "state")
            {
                edit.AskToRenameState(button.Categories.Single().States[0], button);
            }
            else
            {
                edit.AskToRenameStateCategory(button.Categories.Single(), button);
            }
        }
        editor.Layout();
        editor.ThrowIfPluginFailed();
    }

    [AvaloniaFact]
    public void ABrokenAnimationFile_IsReportedOnce_HoweverManyNamesAreChecked()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        File.WriteAllText(editor.AnimationFilePath(button), "<ElementAnimationsSave><Animations>");
        INameVerifier names = TestAppBuilder.Services.GetRequiredService<INameVerifier>();
        int before = output.OutputText.Length;

        for (int i = 0; i < 5; i++)
        {
            names.IsNameValidTopLevel("Jump", button, null, out _).ShouldBeTrue();
        }

        string added = output.OutputText.Substring(before);
        added.Split("Could not read").Length.ShouldBe(2, added);
        added.ShouldNotContain("   at ");
    }

    [AvaloniaFact]
    public void AnAnimationAddedOnDisk_TakesItsName_BeforeTheTabLoadsIt()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        AddRunOnDisk(editor, button);
        editor.Dialogs.AnswerNextUserString(null);

        editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == "Rename Animation").Action!();

        Func<string?, string?> whyInvalid = editor.Dialogs.LastUserStringPrompt!.Value.Options!.Validator!;
        whyInvalid("Run").ShouldNotBeNull().ShouldContain("Run");
        whyInvalid("WALK").ShouldBeNull("the animation being renamed is in the file too");
        whyInvalid("Jump").ShouldBeNull();
        INameVerifier names = TestAppBuilder.Services.GetRequiredService<INameVerifier>();
        names.IsNameValidTopLevel("Run", button, null, out _).ShouldBeFalse();
    }

    private static ComponentSave ShowButtonWithWalk(AnimationEditorHarness editor)
    {
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.StartScenario();
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        return button;
    }

    private static void AddRunOnDisk(AnimationEditorHarness editor, ComponentSave component) => ChangeOnDisk(editor, component, animations =>
        animations.Add(new AnimationSave { Name = "Run", States = { new AnimatedStateSave { StateName = $"{Category}/Pressed" } } }));

    private static void LoadFromDisk(AnimationEditorHarness editor, ComponentSave component)
    {
        editor.Plugin.CallReactToFileChanged(new FilePath(editor.AnimationFilePath(component)));
        editor.Layout();
        editor.ThrowIfPluginFailed();
    }
}
