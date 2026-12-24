using Gum.DataTypes;

namespace Gum.Commands;
public interface IGuiCommands
{
    void BroadcastRefreshBehaviorView();
    void RefreshStateTreeView();
    void RefreshVariables(bool force = false);
    void RefreshVariableValues();

    /// <summary>
    /// Refreshes only the Variables tab's rows whose variables changed in the selected state since the tab last
    /// refreshed. For an edit that writes nowhere else, such as a step of a canvas drag; after any other edit, call
    /// <see cref="RefreshVariableValues"/>.
    /// </summary>
    void RefreshChangedVariableValues();
    void RefreshElementTreeView();
    void RefreshElementTreeView(IInstanceContainer? instanceContainer);
    void PrintOutput(string output);
    void ToggleToolVisibility();
    void FocusSearch();

    /// <summary>
    /// Shows the Variables tab and puts the caret in its filter box.
    /// </summary>
    void FocusVariableFilter();

    /// <summary>
    /// Shows the Hotkeys tab and brings it to the foreground.
    /// </summary>
    void ShowHotkeys();

    /// <summary>
    /// Shows a progress spinner and returns it as a framework-neutral <see cref="ISpinner"/>.
    /// </summary>
    ISpinner ShowSpinner();

    /// <summary>
    /// Brings the tool's main window to the foreground. Used to reclaim focus after a transient
    /// top-level window (e.g. the font-generation spinner) closes without returning it.
    /// Safe to call from any thread.
    /// </summary>
    void ActivateMainWindow();
}
