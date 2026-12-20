using System;
using Gum.DataTypes;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>
/// Launches the GumPreview runtime host against the current project and selected element (issue
/// #4697), and keeps it in sync as the tool's selection changes.
/// </summary>
public interface IPreviewLauncher
{
    /// <summary>
    /// Launches the preview host for the currently selected element, or - if a preview is already
    /// running - pushes the current selection to it instead of starting a second instance. Reports
    /// a friendly error via the output manager when the project isn't saved, nothing is selected, or
    /// the preview executable can't be found.
    /// </summary>
    void Launch();

    /// <summary>
    /// Pushes <paramref name="element"/> to the running preview host so it swaps its root element.
    /// Does nothing if no preview is currently running, or if the preview is pinned to a different
    /// element. Set <paramref name="activate"/> only for an
    /// explicit user action (re-clicking Preview) that should also raise the preview window; leave
    /// it false for passive updates driven by tool selection changes, so picking a different
    /// screen/component in the tool doesn't yank focus away from it (issue #4717).
    /// </summary>
    void PushSelection(ElementSave? element, bool activate = false);

    /// <summary>
    /// Re-sends <paramref name="element"/> after the tool renamed it (a rename, a folder rename, a
    /// move into a folder, or an undo of those), since the selection file still names the old
    /// path and no selection event follows. Does nothing for an element the preview is not showing.
    /// A pinned preview stays pinned to the renamed element.
    /// </summary>
    void ReactToElementRenamed(ElementSave element);

    /// <summary>
    /// Closes the running preview when the loaded project is not the file it was launched against
    /// (another project opened, or a new one created), since a preview cannot switch projects
    /// (#7541). When the same file was reloaded, re-points the pin and the shown element at the
    /// same-named elements of the new project, since the loaded objects are new. Unpins when the
    /// pinned element is not in it.
    /// </summary>
    void ReactToProjectLoaded(GumProjectSave project);

    /// <summary>
    /// Refreshes the running preview's JSON projection after a save (issue #4748). Does nothing
    /// unless a preview is currently running AND it was launched against a temporary JSON copy of a
    /// .gumx project (the Native AOT build can't load .gumx directly) - re-converts the current
    /// in-memory project into that same temp copy so the preview's own hot-reload watcher, which is
    /// watching that directory, picks up the change exactly as it would for a real .gumj project.
    /// </summary>
    void RefreshIfRunning();

    /// <summary>
    /// The element the running preview is pinned to (issue #3078), or null when it follows the
    /// tool's selection or no preview is running.
    /// </summary>
    ElementSave? PinnedElement { get; }

    /// <summary>Whether a preview process is currently running.</summary>
    bool IsRunning { get; }

    /// <summary>
    /// Raised on the UI thread when <see cref="IsRunning"/> turns true after <see cref="Launch"/> returned,
    /// because the process starts off the UI thread.
    /// </summary>
    event Action? RunningChanged;

    /// <summary>Raised when the preview becomes pinned or unpinned, including when it unpins itself.</summary>
    event Action? PinnedChanged;

    /// <summary>
    /// Pins the running preview to the element it is showing, so it stops following the tool's
    /// selection. This is not a window pin: pinning and unpinning both bring the preview's window to
    /// the front, as <see cref="Launch"/> does for a running preview. Returns false (and pins
    /// nothing) when no preview is running.
    /// </summary>
    bool Pin();

    /// <summary>
    /// Closes the running preview and removes its selection file, so the preview doesn't outlive the
    /// tool. Does nothing when no preview is running.
    /// </summary>
    void Close();

    /// <summary>
    /// Releases the pin, sends the tool's current selection to the preview and brings its window to
    /// the front. Does nothing when the preview isn't pinned.
    /// </summary>
    void Unpin();
}
