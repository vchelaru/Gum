using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Commands;
public interface IFileCommands
{
    FilePath ProjectDirectory { get; }

    void DeleteDirectory(FilePath filePath);

    /// <summary>
    /// Deletes everything inside <paramref name="directory"/> but leaves the directory itself in place.
    /// </summary>
    void ClearDirectoryContents(FilePath directory);

    /// <summary>
    /// Moves a file to the OS recycle bin/trash rather than permanently deleting it. A failure is
    /// reported to Output and thrown as <see cref="IOException"/>.
    /// </summary>
    void MoveToRecycleBin(FilePath filePath);

    /// <summary>
    /// Moves several files to the OS recycle bin/trash in as few OS calls as the platform allows,
    /// so a large batch doesn't play the trash sound or spawn a process once per file. A failure is
    /// reported to Output and thrown as <see cref="IOException"/>.
    /// </summary>
    void MoveToRecycleBin(IReadOnlyList<FilePath> filePaths);

    /// <summary>
    /// Until disposed, every file moved to the recycle bin is kept as bytes and recorded with
    /// <see cref="Gum.Undo.IUndoManager.RecordProjectChange"/>, so undoing the edit writes it back and redoing it
    /// recycles it again. Open it inside the undo lock of the edit (a confirmed delete).
    /// </summary>
    System.IDisposable RecordRecyclesForUndo();

    /// <summary>
    /// Until disposed, every file moved to the recycle bin is kept as bytes and added to <paramref name="recycled"/>
    /// as a change whose <see cref="Gum.Undo.ProjectUndoChange.Undo"/> writes it back and whose
    /// <see cref="Gum.Undo.ProjectUndoChange.Redo"/> recycles it again. For a recycle that an undo or redo makes
    /// (undoing an add), where no step can be recorded. A file <paramref name="leaveInPlace"/> returns true for is
    /// not recycled at all. The innermost open scope wins.
    /// </summary>
    System.IDisposable CollectRecycles(System.Collections.Generic.ICollection<Gum.Undo.ProjectUndoChange> recycled,
        System.Func<ToolsUtilities.FilePath, bool> leaveInPlace);

    string[] GetFiles(string path);

    string[] GetFiles(string path, string searchPattern, SearchOption searchOption);

    string ReadAllText(string path);

    void MoveDirectory(string source, string destination);

    void SaveEmbeddedResource(Assembly assembly, string resourceName, string targetFileName);

    /// <summary>
    /// Saves the current Screen, Component, Standard, or Behavior
    /// </summary>
    void TryAutoSaveCurrentObject();

    void TryAutoSaveCurrentElement();

    void TryAutoSaveElement(ElementSave? elementSave);

    /// <summary>
    /// Holds auto-saves until the returned scope is disposed, then saves each element and behavior that
    /// asked to be saved once. A batch edit (a multi-select commit) would otherwise write the same file once
    /// per instance.
    /// </summary>
    IDisposable BeginAutoSaveBatch();

    void TryAutoSaveBehavior(BehaviorSave behavior);

    void TryAutoSaveObject(object objectToSave);

    Task NewProjectAsync();

    /// <summary>
    /// Closes the loaded project and offers the New Project dialog. Cancelling it leaves an
    /// empty, unsaved project.
    /// </summary>
    Task CloseProjectAsync();

    /// <summary>Saves the project while Auto Save is on. Returns whether it was saved.</summary>
    bool TryAutoSaveProject(bool forceSaveContainedElements = false);

    /// <summary>
    /// Opens the project again from its saved files, dropping what is only in memory without asking. For an operation
    /// that rewrote those files, where saving what is in memory would undo it.
    /// </summary>
    Task ReloadSavedProjectAsync();

    void ForceSaveProject(bool forceSaveContainedElements = false);

    /// <summary>
    /// File > Save All and Ctrl+S: writes the project file, every element and every behavior, or says
    /// there is no project to save.
    /// </summary>
    void SaveAll();

    /// <summary>
    /// Asks Save / Don't Save / Cancel when the loaded project holds unsaved changes that closing or
    /// replacing it would lose. Returns true when the caller may go on: nothing was unsaved, the user
    /// chose Don't Save, or Save wrote everything. Cancel, or a save that left anything unsaved,
    /// returns false.
    /// </summary>
    bool ConfirmDiscardUnsavedChanges();

    /// <summary>
    /// For an action that reads the project from disk and then reopens it (Convert to JSON, the imports): asks
    /// Save / Cancel once, before the action starts, when the project holds unsaved changes. Returns true when
    /// nothing was unsaved or Save wrote everything; Cancel, or a save that left anything unsaved, returns false.
    /// </summary>
    bool SaveUnsavedChangesBefore(string actionName);

    void ForceSaveElement(ElementSave element);


    Task LoadProjectAsync(string fileName);

    FilePath? GetFullFileName(ElementSave element);

    /// <summary>
    /// Gets the full path to an element's XML file as though it were still named
    /// <paramref name="elementName"/> — used by rename to locate the file at its old name.
    /// </summary>
    FilePath? GetFullPathXmlFile(ElementSave element, string elementName);

    event Action? LocalizationLoaded;
    void LoadLocalizationFile();

    FilePath? GetFullPathXmlFile(BehaviorSave behaviorSave);

    void SaveGeneralSettings();

    void SaveIfDiffers(FilePath filePath, string contents);
}
