using System;
using Gum.Services.Dialogs;

namespace Gum.Avalonia.Diagnostics.CrashReporting;

/// <summary>The "Gum Error" window that asks whether to send a report, for a user who chose Ask each time.</summary>
public static class CrashReportPrompt
{
    /// <summary>The window's title, shared with the plain error message.</summary>
    public const string Title = "Gum Error";

    /// <summary>The button that sends the report.</summary>
    public const string SendReportText = "Send report";

    /// <summary>Shows <paramref name="message"/> and runs <paramref name="send"/> only when the user picks Send report.</summary>
    public static void AskToSend(IDialogService dialogService, string message, Action send)
    {
        MessageDialogResult result = dialogService.ShowMessage(message, Title,
            new MessageDialogStyle { AffirmativeText = SendReportText, NegativeText = CrashReportingConsent.DontSendText });
        if (result == MessageDialogResult.Affirmative)
        {
            send();
        }
    }
}
