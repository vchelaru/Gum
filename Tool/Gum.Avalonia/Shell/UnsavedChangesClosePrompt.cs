using Avalonia.Controls;
using Gum.Commands;

namespace Gum.Avalonia.Shell;

/// <summary>
/// Asks Save / Don't Save / Cancel when the user closes the main window (the close button, Alt+F4,
/// Cmd+Q) while the project holds unsaved changes. A close the tool starts itself (an unattended run's
/// exit, the command line's code generation) never asks.
/// </summary>
/// <remarks>
/// A quit the OS asks for (Cmd+Q, the app menu's or the Dock's Quit) reaches Avalonia's
/// ClassicDesktopStyleApplicationLifetime.OnShutdownRequested, which closes each window with IsProgrammatic false,
/// so it asks; the head's own desktop.Shutdown() closes them with IsProgrammatic true.
/// </remarks>
internal static class UnsavedChangesClosePrompt
{
    /// <summary>Asks before <paramref name="window"/> closes, and keeps it open on Cancel.</summary>
    public static void Attach(Window window, IFileCommands fileCommands) =>
        window.Closing += (_, e) =>
        {
            if (ShouldCancelClose(e.IsProgrammatic, fileCommands))
            {
                e.Cancel = true;
            }
        };

    /// <summary>Whether a close should be canceled: the user closed the window and did not let the unsaved changes go.</summary>
    internal static bool ShouldCancelClose(bool isProgrammatic, IFileCommands fileCommands) =>
        !isProgrammatic && !fileCommands.ConfirmDiscardUnsavedChanges();
}
