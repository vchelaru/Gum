using System.Collections.Generic;
using Gum.Services;
using Gum.Services.Dialogs;

namespace Gum.Diagnostics;

/// <summary>
/// The standard dirty-shutdown prompt: a dump alone is not enough (the watchdog also fires on a
/// stall the app recovered from), and a dirty exit alone is not enough (a debugger stop leaves the
/// sentinel behind too). Both together mean the user most likely killed a frozen Gum and has a dump
/// worth sending. The files are sent first when the user opted in to automatic reports. Whatever
/// they answer, the files move to the Reported folder so the same freeze never prompts or sends twice.
/// </summary>
public class FreezeDiagnosticsPromptService : IFreezeDiagnosticsPromptService
{
    private readonly IFreezeDiagnosticsInbox _inbox;
    private readonly IDialogService _dialogService;
    private readonly IFileSystemRevealService _revealService;
    private readonly ICrashReporter? _crashReporter;

    /// <param name="crashReporter">Sends the files when the user opted in to automatic reports; null when the host has none.</param>
    public FreezeDiagnosticsPromptService(IFreezeDiagnosticsInbox inbox, IDialogService dialogService, IFileSystemRevealService revealService,
        ICrashReporter? crashReporter)
    {
        _inbox = inbox;
        _dialogService = dialogService;
        _revealService = revealService;
        _crashReporter = crashReporter;
    }

    /// <inheritdoc/>
    public void PromptIfNeeded(bool previousSessionEndedDirty)
    {
        if (!previousSessionEndedDirty)
        {
            return;
        }

        IReadOnlyList<string> files = _inbox.GetUnreportedFiles();
        if (files.Count == 0)
        {
            return;
        }

        bool isSent = (_crashReporter?.ReportFreeze(files) ?? AutomaticReport.NotSent) == AutomaticReport.Sent;
        if (isSent)
        {
            // Moved before any prompt, so a Gum closed with the prompt open does not send them again.
            _inbox.MarkReported(files);
        }

        if (_inbox.ArePromptsSuppressed)
        {
            // Unsent files stay for a later prompt.
            return;
        }

        string whatToDo = isSent
            ? "A report with them was sent to the Gum developers automatically. They were moved to this folder:\n"
            : "Please attach them to a GitHub issue at github.com/vchelaru/Gum/issues, or share " +
              "them on the FlatRedBall Discord. They are moved to this folder when you close this prompt:\n";
        FreezeDiagnosticsPromptViewModel viewModel = new FreezeDiagnosticsPromptViewModel
        {
            Message =
                "Gum did not shut down cleanly last time, and its freeze watchdog captured " +
                $"{files.Count} diagnostic files that can help find the cause.\n\n" +
                whatToDo + _inbox.ReportedDirectoryPath,
        };

        bool openFolder = _dialogService.Show(viewModel);

        // Move first, so the folder the user is sent to already holds the files.
        if (!isSent)
        {
            _inbox.MarkReported(files);
        }

        if (openFolder)
        {
            _revealService.OpenFolder(_inbox.ReportedDirectoryPath);
        }

        if (viewModel.IsDoNotAskAgainChecked)
        {
            _inbox.SuppressPrompts();
        }
    }
}
