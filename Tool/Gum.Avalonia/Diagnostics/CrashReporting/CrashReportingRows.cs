using System;
using System.Collections.Generic;
using System.Linq;
using Gum.SettingsWindow;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Diagnostics.CrashReporting;

/// <summary>
/// The rows of the Application > Crash reporting page of the Settings window. Each change goes through
/// <see cref="ICrashReportingConsent"/>, so the Help > Crash reporting checks follow it.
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
                SettingsRows.Choice("SendCrashReports", "Send crash reports",
                    "When Gum hits an error, send a report to the Gum developers, or ask each time. Reports include " +
                    "the error, the Gum version, OS and .NET version; never your project files.",
                    typeof(string), CrashReportingConsent.Labels.Select(x => (object)x.Label),
                    // Not asked yet sends nothing, so the row shows don't send.
                    () => LabelOf(_consent.Choice ?? CrashReportingChoice.DontSend),
                    value => _consent.SetChoice(CrashReportingConsent.Labels.Single(x => x.Label == (string?)value).Choice)),
            }),
        };
        SettingsRows.Finish(sections);
        return sections;
    }

    private static string LabelOf(CrashReportingChoice choice) => CrashReportingConsent.Labels.Single(x => x.Choice == choice).Label;
}
