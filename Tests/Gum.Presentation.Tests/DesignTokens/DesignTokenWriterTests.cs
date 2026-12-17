using AmberIndex;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.ProjectServices;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using GumRuntime;
using Moq;
using Shouldly;
using ToolsUtilities;
using WpfDataUi.DataTypes;

namespace Gum.Presentation.Tests.DesignTokens;

/// <summary>
/// The token file writer the Tokens tab edits through (#9018): an edit validated on a copy, the re-bake of the rows that
/// read it with no element undo step, and one undo history per token file.
/// </summary>
public class DesignTokenWriterTests : BaseTestClass
{
    private readonly string _directory;
    private readonly string _tokenPath;
    private readonly GumProjectSave _project;
    private readonly ComponentSave _card;
    private readonly Mock<IFileCommands> _fileCommands = new();
    private readonly Mock<IUndoManager> _undoManager = new();
    private readonly Mock<IFileWatchIgnoreList> _ignoreList = new();
    private readonly Mock<IOutputManager> _outputManager = new();
    private readonly DesignTokenWriter _sut;

    private const string Tokens = """
        {
          "numbers": { "$type": "number", "padding": { "$value": 24 } }
        }
        """;

    public DesignTokenWriterTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum9018w_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _tokenPath = Path.Combine(_directory, "Design.tokens.json");
        File.WriteAllText(_tokenPath, Tokens);
        _project = new GumProjectSave { FullFileName = Path.Combine(_directory, "Project.gumx"), Version = GumProjectSave.NativeVersion };
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });

        _card = new ComponentSave { Name = "Card", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = _card };
        state.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 24f, SetsValue = true });
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = new List<string> { "Width = {Design:numbers.padding}" },
        });
        _card.States.Add(state);
        _project.Components.Add(_card);
        ObjectFinder.Self.GumProjectSave = _project;
        GumExpressionService.Initialize();
        DesignTokenResolution.Install();
        DesignTokenResolution.Invalidate();

        Mock<IProjectState> projectState = new();
        projectState.Setup(state => state.GumProjectSave).Returns(_project);
        _sut = new DesignTokenWriter(projectState.Object, _fileCommands.Object, Mock.Of<IGuiCommands>(), Mock.Of<IWireframeObjectManager>(),
            _undoManager.Object, _ignoreList.Object, _outputManager.Object);
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        try { File.SetAttributes(_tokenPath, FileAttributes.Normal); } catch { }
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private float CardWidth => (float)_card.DefaultState!.GetValue("Width")!;

    [Fact]
    public void TryEdit_ShouldAskForAProjectErrorRefresh_SoGUM0053RowsFollowTheFile()
    {
        CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger messenger = new CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger();
        List<Gum.Messages.RequestErrorRefreshMessage> requests = new List<Gum.Messages.RequestErrorRefreshMessage>();
        CommunityToolkit.Mvvm.Messaging.IMessengerExtensions.Register<Gum.Messages.RequestErrorRefreshMessage>(messenger, requests,
            (recipient, message) => ((List<Gum.Messages.RequestErrorRefreshMessage>)recipient).Add(message));
        DesignTokenWriter sut = new DesignTokenWriter(Mock.Of<IProjectState>(), _fileCommands.Object, Mock.Of<IGuiCommands>(),
            Mock.Of<IWireframeObjectManager>(), _undoManager.Object, _ignoreList.Object, _outputManager.Object, messenger);

        sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 32.0), out _).ShouldBeTrue();

        requests.ShouldHaveSingleItem().IncludesProject.ShouldBeTrue();
    }

    [Fact]
    public void TryEdit_ShouldWriteTheFile_RebakeTheRowsThatReadIt_AndRecordNoElementStep()
    {
        bool applied = _sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 32.0), out string? refusal);

        applied.ShouldBeTrue();
        refusal.ShouldBeNull();
        File.ReadAllText(_tokenPath).ShouldContain("\"$value\": 32");
        _ignoreList.Verify(list => list.RecordWrittenContent(It.Is<FilePath>(path => path == new FilePath(_tokenPath)), It.IsAny<byte[]>()), Times.Once);
        CardWidth.ShouldBe(32f);
        _fileCommands.Verify(commands => commands.TryAutoSaveElement(_card), Times.Once);
        // The re-bake is the token file's step, not the selected element's: its baseline is taken again, under no lock.
        _undoManager.Verify(undo => undo.RecordState(), Times.Once);
        _undoManager.Verify(undo => undo.RequestLock(), Times.Never);
        _sut.CanUndo(_tokenPath).ShouldBeTrue();
    }

    [Fact]
    public void TryEdit_Refused_ShouldLeaveTheFile_AndGiveTheMessage()
    {
        bool applied = _sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.missing", 1.0), out string? refusal);

        applied.ShouldBeFalse();
        refusal.ShouldNotBeNullOrEmpty();
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        _sut.CanUndo(_tokenPath).ShouldBeFalse();
        _undoManager.Verify(undo => undo.RecordState(), Times.Never);
    }

    [Fact]
    public void UndoAndRedo_ShouldRestoreEachFileOnItsOwn_AndRebake()
    {
        string otherPath = Path.Combine(_directory, "Other.tokens.json");
        File.WriteAllText(otherPath, Tokens);
        _sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 32.0), out _);
        _sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 40.0), out _);
        _sut.TryEdit(otherPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 99.0), out _);

        _sut.Undo(_tokenPath);

        File.ReadAllText(_tokenPath).ShouldContain("\"$value\": 32");
        File.ReadAllText(otherPath).ShouldContain("\"$value\": 99");
        CardWidth.ShouldBe(32f);

        _sut.Undo(_tokenPath);
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardWidth.ShouldBe(24f);
        _sut.CanUndo(_tokenPath).ShouldBeFalse();

        _sut.Redo(_tokenPath);
        File.ReadAllText(_tokenPath).ShouldContain("\"$value\": 32");
        CardWidth.ShouldBe(32f);
        _sut.CanRedo(_tokenPath).ShouldBeTrue();

        // A new edit drops what could be redone.
        _sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 50.0), out _);
        _sut.CanRedo(_tokenPath).ShouldBeFalse();
    }

    [Fact]
    public void Undo_AfterTheFileChangedOutsideGum_ShouldKeepTheFile_AndSaySo()
    {
        _sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 32.0), out _);
        string outside = Tokens.Replace("24", "60");
        File.WriteAllText(_tokenPath, outside);

        _sut.Undo(_tokenPath);

        File.ReadAllText(_tokenPath).ShouldBe(outside);
        _outputManager.Verify(output => output.AddOutput(It.Is<string>(text => text.Contains("Design.tokens.json"))), Times.Once);
    }

    [Fact]
    public void ClearHistory_ShouldForgetEveryFile()
    {
        _sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 32.0), out _);

        _sut.ClearHistory();

        _sut.CanUndo(_tokenPath).ShouldBeFalse();
    }

    [Fact]
    public void TryEdit_FileDeletedOutsideGum_ShouldRefuse_NotThrow()
    {
        File.Delete(_tokenPath);

        bool applied = _sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 32.0), out string? refusal);

        applied.ShouldBeFalse();
        refusal.ShouldBe("Design.tokens.json was not found.");
    }

    [Fact]
    public void TryEdit_ReadOnlyFile_ShouldRefuseWithTheReason_AndNotIgnoreTheNextOutsideChange()
    {
        FileWatchIgnoreList ignoreList = new FileWatchIgnoreList();
        DesignTokenWriter sut = new DesignTokenWriter(Mock.Of<IProjectState>(), _fileCommands.Object, Mock.Of<IGuiCommands>(),
            Mock.Of<IWireframeObjectManager>(), _undoManager.Object, ignoreList, _outputManager.Object);
        File.SetAttributes(_tokenPath, FileAttributes.ReadOnly);
        bool applied = true;
        string? refusal = null;

        Should.NotThrow(() => applied = sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 32.0), out refusal));

        applied.ShouldBeFalse();
        refusal.ShouldBe("Could not write \"Design.tokens.json\": it is read-only or Gum may not write it.");
        sut.CanUndo(_tokenPath).ShouldBeFalse();
        File.SetAttributes(_tokenPath, FileAttributes.Normal);
        File.WriteAllText(_tokenPath, Tokens.Replace("24", "60"));
        ignoreList.TryGetIgnoreFileChange(new FilePath(_tokenPath)).ShouldBeFalse("the failed write must not hide an outside edit");
    }

    [Fact]
    public void Undo_AfterAnOutsideEditThenANewEdit_ShouldNotRestoreBytesOlderThanTheOutsideEdit()
    {
        _sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 32.0), out _);
        File.WriteAllText(_tokenPath, Tokens.Replace("24", "99"));
        _sut.TryEdit(_tokenPath, "Set numbers.padding", document => document.SetValue("numbers.padding", 40.0), out _);

        _sut.Undo(_tokenPath);
        File.ReadAllText(_tokenPath).ShouldContain("99");
        _sut.Undo(_tokenPath);
        File.ReadAllText(_tokenPath).ShouldContain("99");
    }

    [Fact]
    public void GetHistory_ShouldListEachStepsDescription_WithTheUndoIndex()
    {
        _sut.TryEdit(_tokenPath, "Set numbers.padding to 32", document => document.SetValue("numbers.padding", 32.0), out _);
        _sut.TryEdit(_tokenPath, "Set numbers.padding to 40", document => document.SetValue("numbers.padding", 40.0), out _);
        _sut.Undo(_tokenPath);

        IReadOnlyList<string> history = _sut.GetHistory(_tokenPath, out int undoIndex);

        history.ShouldBe(new[] { "Set numbers.padding to 32", "Set numbers.padding to 40" });
        undoIndex.ShouldBe(0);
        _sut.GetHistory(Path.Combine(_directory, "Other.tokens.json"), out int none).ShouldBeEmpty();
        none.ShouldBe(-1);
    }

    private string ReferenceLine => (string)_card.DefaultState!.VariableLists.Single().ValueAsIList![0]!;

    [Fact]
    public void TryEdit_WithRowRewrites_ShouldRewriteTheRowsWithTheFile_AndUndoAndRedoShouldMoveBothAsOneStep()
    {
        DesignTokenReferenceRename rename = new DesignTokenReferenceRename("{Design:numbers.padding}", "{Design:numbers.gap}");

        _sut.TryEdit(_tokenPath, "Rename numbers.padding to gap", document => DesignTokenStructure.Rename(document, "numbers.padding", "gap"),
            out string? refusal, rename).ShouldBeTrue(refusal);

        File.ReadAllText(_tokenPath).ShouldContain("\"gap\": { \"$value\": 24 }");
        ReferenceLine.ShouldBe("Width = {Design:numbers.gap}");
        CardWidth.ShouldBe(24f);
        _fileCommands.Verify(commands => commands.TryAutoSaveElement(_card), Times.AtLeastOnce);
        _sut.GetHistory(_tokenPath, out _).ShouldBe(new[] { "Rename numbers.padding to gap" });
        // Older element undo steps take the new name too, and the token undo puts the old one back in them.
        _undoManager.Verify(manager => manager.RewriteTokenReferenceInSnapshots("{Design:numbers.padding}", "{Design:numbers.gap}"), Times.Once);

        _sut.Undo(_tokenPath);

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        ReferenceLine.ShouldBe("Width = {Design:numbers.padding}");
        CardWidth.ShouldBe(24f);
        _undoManager.Verify(manager => manager.RewriteTokenReferenceInSnapshots("{Design:numbers.gap}", "{Design:numbers.padding}"), Times.Once);

        _sut.Redo(_tokenPath);

        ReferenceLine.ShouldBe("Width = {Design:numbers.gap}");
        File.ReadAllText(_tokenPath).ShouldContain("\"gap\"");
    }

    [Fact]
    public void TryEdit_WithRowRewrites_WhenTheFileRefuses_ShouldLeaveTheRows()
    {
        DesignTokenReferenceRename rename = new DesignTokenReferenceRename("{Design:numbers.padding}", "{Design:numbers.gap}");

        _sut.TryEdit(_tokenPath, "Rename", document => DesignTokenStructure.Rename(document, "numbers.missing", "gap"), out _, rename)
            .ShouldBeFalse();

        ReferenceLine.ShouldBe("Width = {Design:numbers.padding}");
    }

    [Fact]
    public void TryEdit_WithRowRewrites_WhenAnElementFileIsReadOnly_ShouldRefuseBeforeWritingAnything()
    {
        string cardPath = Path.Combine(_directory, "Card.gucx");
        File.WriteAllText(cardPath, "<ComponentSave />");
        File.SetAttributes(cardPath, FileAttributes.ReadOnly);
        _fileCommands.Setup(commands => commands.GetFullPathXmlFile(_card, "Card")).Returns(new FilePath(cardPath));
        DesignTokenReferenceRename rename = new DesignTokenReferenceRename("{Design:numbers.padding}", "{Design:numbers.gap}");

        bool applied = _sut.TryEdit(_tokenPath, "Rename", document => DesignTokenStructure.Rename(document, "numbers.padding", "gap"), out string? refusal, rename);

        File.SetAttributes(cardPath, FileAttributes.Normal);
        applied.ShouldBeFalse();
        refusal.ShouldBe("Card.gucx is read-only, so its token rows can't be rewritten.");
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        ReferenceLine.ShouldBe("Width = {Design:numbers.padding}");
    }

    [Fact]
    public void TryEdit_IntermediateCommits_RebakeInMemoryOnly_AndTheFullCommitWritesSavesAndRecordsOneStep()
    {
        _sut.TryEdit(_tokenPath, "Set numbers.padding to 30", document => document.SetValue("numbers.padding", 30.0), out _,
            commitType: SetPropertyCommitType.Intermediate).ShouldBeTrue();
        _sut.TryEdit(_tokenPath, "Set numbers.padding to 40", document => document.SetValue("numbers.padding", 40.0), out _,
            commitType: SetPropertyCommitType.Intermediate).ShouldBeTrue();

        CardWidth.ShouldBe(40f);
        File.ReadAllText(_tokenPath).ShouldBe(Tokens, "a drag step is previewed in memory, not written");
        _ignoreList.Verify(list => list.IgnoreNextChangeUntil(It.IsAny<FilePath>(), It.IsAny<DateTime?>()), Times.Never);
        _fileCommands.Verify(commands => commands.TryAutoSaveElement(It.IsAny<ElementSave>()), Times.Never);
        _undoManager.Verify(manager => manager.RecordState(), Times.Never);
        _sut.CanUndo(_tokenPath).ShouldBeFalse();

        // The full value is the last previewed one, so the card already holds it; it is still saved.
        _sut.TryEdit(_tokenPath, "Set numbers.padding to 40", document => document.SetValue("numbers.padding", 40.0), out _).ShouldBeTrue();

        File.ReadAllText(_tokenPath).ShouldContain("40");
        _ignoreList.Verify(list => list.IgnoreNextChangeUntil(It.IsAny<FilePath>(), It.IsAny<DateTime?>()), Times.Once);
        _fileCommands.Verify(commands => commands.TryAutoSaveElement(_card), Times.Once);
        _sut.GetHistory(_tokenPath, out _).ShouldBe(new[] { "Set numbers.padding to 40" });

        _sut.Undo(_tokenPath);

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardWidth.ShouldBe(24f);
    }

    [Fact]
    public void TryEdit_IntermediateRefusedMidDrag_KeepsThePreview_AndTheFullCommitIsOneStepFromTheFile()
    {
        _sut.TryEdit(_tokenPath, "Set numbers.padding to 30", document => document.SetValue("numbers.padding", 30.0), out _,
            commitType: SetPropertyCommitType.Intermediate);

        _sut.TryEdit(_tokenPath, "Set numbers.missing to 35", document => document.SetValue("numbers.missing", 35.0), out _,
            commitType: SetPropertyCommitType.Intermediate).ShouldBeFalse();

        CardWidth.ShouldBe(30f, "the card keeps the last good preview");
        File.ReadAllText(_tokenPath).ShouldBe(Tokens, "the refused step writes nothing, and neither did the good one");
        System.Text.Encoding.UTF8.GetString(DesignTokenResolution.GetPreview(_tokenPath)!).ShouldContain("30");

        _sut.TryEdit(_tokenPath, "Set numbers.padding to 50", document => document.SetValue("numbers.padding", 50.0), out _).ShouldBeTrue();

        _sut.GetHistory(_tokenPath, out _).ShouldBe(new[] { "Set numbers.padding to 50" });
        CardWidth.ShouldBe(50f);
        _sut.Undo(_tokenPath);
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardWidth.ShouldBe(24f);
    }

    [Fact]
    public void TryEdit_FullCommitBackToTheValueBeforeTheIntermediates_RestoresTheFileWithNoStep()
    {
        _sut.TryEdit(_tokenPath, "Set numbers.padding to 30", document => document.SetValue("numbers.padding", 30.0), out _,
            commitType: SetPropertyCommitType.Intermediate);

        _sut.TryEdit(_tokenPath, "Set numbers.padding to 24", document => document.SetValue("numbers.padding", 24.0), out _).ShouldBeTrue();

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardWidth.ShouldBe(24f);
        _sut.CanUndo(_tokenPath).ShouldBeFalse();
    }

    [Fact]
    public void Undo_DuringAnOpenPreview_EndsThePreview_AndTheRowsTakeTheRestoredFile()
    {
        _sut.TryEdit(_tokenPath, "Set numbers.padding to 32", document => document.SetValue("numbers.padding", 32.0), out _);
        _sut.TryEdit(_tokenPath, "Set numbers.padding to 30", document => document.SetValue("numbers.padding", 30.0), out _,
            commitType: SetPropertyCommitType.Intermediate);
        CardWidth.ShouldBe(30f);

        _sut.Undo(_tokenPath);

        DesignTokenResolution.GetPreview(_tokenPath).ShouldBeNull();
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardWidth.ShouldBe(24f);
    }

    [Fact]
    public void ClearHistory_AsAProjectLoadDoes_DuringAnOpenPreview_EndsThePreview()
    {
        _sut.TryEdit(_tokenPath, "Set numbers.padding to 30", document => document.SetValue("numbers.padding", 30.0), out _,
            commitType: SetPropertyCommitType.Intermediate);

        _sut.ClearHistory();

        DesignTokenResolution.GetPreview(_tokenPath).ShouldBeNull();
        DesignTokenResolution.Resolve(_project, "{Design:numbers.padding}", out string resolved, out _).ShouldBeTrue();
        resolved.ShouldBe("(24)");
    }
}
