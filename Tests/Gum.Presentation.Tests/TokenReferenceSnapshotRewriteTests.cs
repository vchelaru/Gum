using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.ToolStates;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Undo;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// <see cref="IUndoManager.RewriteTokenReferenceInSnapshots"/> with the real UndoManager: after a token rename, undoing
/// or redoing an older element edit keeps the new name instead of bringing the old one back (#9018).
/// </summary>
public class TokenReferenceSnapshotRewriteTests : BaseTestClass
{
    private readonly UndoManager _undoManager;
    private readonly ComponentSave _card = new() { Name = "Card" };

    public TokenReferenceSnapshotRewriteTests()
    {
        _card.States.Add(new StateSave { Name = "Default", ParentContainer = _card });
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        category.States.Add(new StateSave { Name = "Highlighted", ParentContainer = _card });
        _card.Categories.Add(category);
        Mock<ISelectedState> selectedState = new();
        selectedState.Setup(x => x.SelectedElement).Returns(() => _card);
        selectedState.Setup(x => x.SelectedComponent).Returns(() => _card);
        selectedState.Setup(x => x.SelectedStateSave).Returns(() => _card.DefaultState);
        Mock<IReferenceFinderProjectProvider> projectProvider = new();
        projectProvider.Setup(x => x.GumProjectSave).Returns(new GumProjectSave());
        _undoManager = new UndoManager(selectedState.Object, new Mock<IUndoRenameLogic>().Object,
            new Mock<IGuiCommands>().Object, new Mock<IFileCommands>().Object, new Mock<IMessenger>().Object,
            new Mock<IUndoPluginNotifier>().Object, new Mock<IAnimationUndoProvider>().Object, projectProvider.Object,
            new Lazy<IVariableReferenceLogic>(() => new Mock<IVariableReferenceLogic>().Object), new Gum.ProjectServices.Editing.CategoryVariablePropagator());
    }

    private List<string> Lines => (List<string>)_card.DefaultState!.VariableLists.Single().ValueAsIList!;

    private VariableSave Title => _card.DefaultState!.Variables.Single(variable => variable.Name == "Title.Text");

    private object? Width => _card.DefaultState!.Variables.FirstOrDefault(variable => variable.Name == "Width")?.Value;

    [Fact]
    public void Rewrite_ShouldKeepTheNewName_WhenAnOlderEditIsUndoneOrRedone_AndTheBackwardRewriteRestoresTheOldName()
    {
        _card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string",
            Value = new List<string> { "Red = {Design:colors.primary}.Red", "Height = {Design:colors.primaryDark}.Red" },
        });
        _card.DefaultState!.Variables.Add(new VariableSave { Name = "Title.Text", Type = "string", SetsValue = true, Value = "[Color={Design:colors.primary}]Hi[/Color]" });
        _undoManager.RecordState();
        _card.DefaultState!.Variables.Add(new VariableSave { Name = "Width", Type = "float", SetsValue = true, Value = 80f });
        _undoManager.RecordUndo();

        // The rename writes the live rows, then the snapshots.
        Lines[0] = "Red = {Design:colors.base}.Red";
        Title.Value = "[Color={Design:colors.base}]Hi[/Color]";
        _undoManager.RewriteTokenReferenceInSnapshots("{Design:colors.primary}", "{Design:colors.base}");

        _undoManager.PerformUndo();

        Width.ShouldBeNull();
        Lines.ShouldBe(new[] { "Red = {Design:colors.base}.Red", "Height = {Design:colors.primaryDark}.Red" });
        Title.Value.ShouldBe("[Color={Design:colors.base}]Hi[/Color]");
        _undoManager.PerformRedo();
        Width.ShouldBe(80f);
        Lines[0].ShouldBe("Red = {Design:colors.base}.Red");

        // The token undo puts the old name back in the live rows and in the snapshots.
        Lines[0] = "Red = {Design:colors.primary}.Red";
        Title.Value = "[Color={Design:colors.primary}]Hi[/Color]";
        _undoManager.RewriteTokenReferenceInSnapshots("{Design:colors.base}", "{Design:colors.primary}");

        _undoManager.PerformUndo();

        Width.ShouldBeNull();
        Lines[0].ShouldBe("Red = {Design:colors.primary}.Red");
        Title.Value.ShouldBe("[Color={Design:colors.primary}]Hi[/Color]");
    }
}
