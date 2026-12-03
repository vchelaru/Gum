using System;
using System.Collections.Generic;
using Gum.SettingsWindow;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Diagnostics.CrashReporting;

/// <summary>
/// The rows of the Application > Crash reporting page of the Settings window. Each change goes through
/// <see cref="ICrashReportingConsent"/>, so the Help > Crash reporting check follows it.
/// </summary>
public sealed class CrashReportingRows : IRowsSettingsPage
{
    private readonly ICrashReportingConsent _consent;

    /// <summary>Creates the rows over <paramref name="consent"/>.</summary>
    public CrashReportingRows(ICrashReportingConsent consent)
    {
        _consent = consent;
    }

    /// <summary>The page never needs a rebuild: the Settings window is modal, so nothing else changes the setting while it shows.</summary>
    public event Action? Reloaded
    {
        add { }
        remove { }
    }

    /// <summary>The label and hint of every row, which the Settings window's search matches.</summary>
    public IEnumerable<string> SearchTerms() => SettingsRows.SearchTerms(BuildCategories());

    /// <inheritdoc/>
    public List<MemberCategory> BuildCategories()
    {
        List<MemberCategory> sections = new List<MemberCategory>
        {
            SettingsRows.Section("Crash reports", new[]
            {
                SettingsRows.Toggle("SendCrashReports", "Send crash reports",
                    "When Gum hits an error, send a report to the Gum developers. Reports include the error, " +
                    "the Gum version, OS and .NET version; never your project files.",
                    () => _consent.IsSendingAllowed, _consent.SetSendingAllowed, toggleText: "Send automatically"),
            }),
        };
        SettingsRows.Finish(sections);
        return sections;
    }
}
