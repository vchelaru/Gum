using System;
using System.IO;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Logic;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using Shouldly;
using Xunit;

namespace Gum.Presentation.Tests;

/// <summary>Moving a folder of the project tree, and the undo step it records.</summary>
public class FolderMoverTests
{
    [Fact]
    public void Move_WhenTheOtherFilesCannotMove_StillRecordsAStepThatMovesTheElementsBack()
    {
        ComponentSave button = new ComponentSave { Name = "Widgets/Button" };
        ComponentSave label = new ComponentSave { Name = "Label" };
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(button);
        project.Components.Add(label);
        Mock<IProjectState> projectState = new Mock<IProjectState>();
        projectState.SetupGet(state => state.GumProjectSave).Returns(project);
        Mock<IFileCommands> fileCommands = new Mock<IFileCommands>();
        fileCommands.Setup(commands => commands.MoveDirectory(It.IsAny<string>(), It.IsAny<string>())).Throws(new IOException("locked"));
        Action? undo = null;
        Action? redo = null;
        Mock<IUndoManager> undoManager = new Mock<IUndoManager>();
        undoManager
            .Setup(manager => manager.RecordProjectChange(It.IsAny<Action>(), It.IsAny<Action>(), It.IsAny<string?>(), It.IsAny<Func<bool, string?>?>()))
            .Callback((Action undoChange, Action redoChange, string? _, Func<bool, string?>? _) => (undo, redo) = (undoChange, redoChange));
        FolderMover sut = new FolderMover(Mock.Of<IRenameLogic>(), fileCommands.Object, Mock.Of<IGuiCommands>(), projectState.Object,
            Mock.Of<ISelectedState>(), undoManager.Object, new PathCaseSensitivity());
        FolderMove folder = new FolderMove(false, "/gumtest/Components/", "/gumtest/Components/Widgets/", "/gumtest/Components/Controls/");

        Should.Throw<IOException>(() => sut.Move(folder, "rename", "Widgets", "Controls"));

        button.Name.ShouldBe("Controls/Button");
        undo.ShouldNotBeNull()();
        button.Name.ShouldBe("Widgets/Button");
        redo.ShouldNotBeNull()();
        button.Name.ShouldBe("Controls/Button");
        label.Name.ShouldBe("Label");
    }
}
