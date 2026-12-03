using Gum.Menus;
using Gum.SettingsWindow;

namespace Gum.Avalonia.Diagnostics.CrashReporting;

/// <summary>Whether the user lets Gum send crash reports, asked once and changeable from Help > Crash reporting.</summary>
public interface ICrashReportingConsent
{
    /// <summary>True only when the user chose to send every report.</summary>
    bool IsSendingAllowed { get; }

    /// <summary>The user's saved answer, or null while they have not been asked.</summary>
    CrashReportingChoice? Choice { get; }

    /// <summary>
    /// Asks the user and saves the answer when they have not answered yet. Closing the prompt counts
    /// as don't send. Does nothing in an unattended run, which has nobody to answer.
    /// </summary>
    void PromptIfUnset(bool isUnattended);

    /// <summary>Saves the user's choice.</summary>
    void SetChoice(CrashReportingChoice choice);

    /// <summary>Adds the Help > Crash reporting submenu, one checkable item per answer.</summary>
    void AddHelpMenuItem(MenuModel menu);

    /// <summary>Adds the Application > Crash reporting page to the Settings window.</summary>
    void AddSettingsPage(ISettingsPageRegistry registry);
}
