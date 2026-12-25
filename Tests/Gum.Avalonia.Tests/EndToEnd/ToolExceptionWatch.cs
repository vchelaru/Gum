using System.Text;
using Gum.Avalonia.Diagnostics;
using Gum.Avalonia.Tests.Harness;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Records every way an exception can surface in the running tool without failing the gesture that
/// caused it: an error line in the Output tab, an exception the head's UI-thread hook would write
/// to the crash log, and a plugin the plugin manager disabled after it threw. A scenario starts the
/// watch before its first gesture and calls <see cref="AssertClean"/> at its end.
/// </summary>
internal sealed class ToolExceptionWatch : IDisposable
{
    private readonly MainOutputViewModel _output;
    private readonly PluginManager _pluginManager;
    private readonly OutputRecorder _outputRecorder;
    private readonly List<string> _outputErrors;
    private readonly RecordingCrashReporter _crashReporter;
    private readonly IDisposable _dispatcherHook;
    private readonly HashSet<PluginContainer> _enabledAtStart;

    public ToolExceptionWatch()
    {
        IServiceProvider services = TestAppBuilder.Services;
        _output = services.GetRequiredService<MainOutputViewModel>();
        _pluginManager = services.GetRequiredService<PluginManager>();
        _outputRecorder = new OutputRecorder(_output);
        _outputErrors = new List<string>();
        _output.ErrorAdded += HandleErrorAdded;
        _crashReporter = new RecordingCrashReporter();
        // The head installs this hook at startup: an exception in a posted job (a menu action runs
        // as one) is logged and swallowed rather than ending the process.
        _dispatcherHook = UnhandledExceptionHooks.InstallDispatcherHook(_crashReporter);
        _enabledAtStart = _pluginManager.PluginContainers.Values.Where(container => container.IsEnabled).ToHashSet();
    }

    /// <summary>
    /// Throws at once when a gesture crashed (an exception the head would log, or a disabled
    /// plugin), so the failure names the gesture rather than a later assertion it broke.
    /// </summary>
    public void ThrowIfCrashed()
    {
        if (_crashReporter.Reports.Count > 0 || _enabledAtStart.Any(container => !container.IsEnabled))
        {
            AssertClean();
        }
    }

    /// <summary>Everything written to the Output tab since the watch started.</summary>
    public string OutputWritten => _outputRecorder.Written;

    /// <summary>Throws when anything since the watch started logged an error or an exception.</summary>
    public void AssertClean()
    {
        StringBuilder problems = new StringBuilder();
        foreach (string error in _outputErrors)
        {
            problems.AppendLine($"  Output error: {error}");
        }
        foreach (string line in OutputWritten.Split('\n').Where(line => line.Contains("Exception", StringComparison.Ordinal)))
        {
            problems.AppendLine($"  Output line naming an exception: {line.Trim()}");
        }
        foreach ((Exception exception, string source) in _crashReporter.Reports)
        {
            problems.AppendLine($"  Crash log ({source}): {exception}");
        }
        foreach (PluginContainer container in _enabledAtStart.Where(container => !container.IsEnabled))
        {
            problems.AppendLine($"  Plugin disabled: {container.Name}: {container.FailureDetails}");
        }
        if (problems.Length > 0)
        {
            throw new Shouldly.ShouldAssertException($"The tool reported problems:{Environment.NewLine}{problems}");
        }
    }

    public void Dispose()
    {
        _outputRecorder.Dispose();
        _output.ErrorAdded -= HandleErrorAdded;
        _dispatcherHook.Dispose();
    }

    // ErrorAdded carries no text; the error is the entry just written.
    private void HandleErrorAdded() => _outputErrors.Add(_outputRecorder.LastEntry.Trim());

    private sealed class RecordingCrashReporter : ICrashReporter
    {
        public RecordingCrashReporter()
        {
            Reports = new List<(Exception, string)>();
        }

        public List<(Exception Exception, string Source)> Reports { get; }

        public string DirectoryPath => Path.GetTempPath();

        public string? ReportRecoverable(Exception exception, string source)
        {
            Reports.Add((exception, source));
            return null;
        }

        public string? ReportRecoverable(Exception exception, string source, AutomaticReport automaticReport) =>
            ReportRecoverable(exception, source);

        public string? ReportRecoverableAskingToSend(Exception exception, string source, Action send) =>
            ReportRecoverable(exception, source);

        public string? LogRecoverable(Exception exception, string source)
        {
            Reports.Add((exception, source));
            return null;
        }

        public string? ReportRecoverableSilently(Exception exception, string source) =>
            LogRecoverable(exception, source);

        public AutomaticReport ReportFreeze(IReadOnlyList<string> diagnosticFiles) => AutomaticReport.NotSent;

        public string? ReportFatal(Exception exception, string source)
        {
            Reports.Add((exception, source));
            return null;
        }

        public void RecordFatalAutomaticReport(string logPath, AutomaticReport automaticReport)
        {
        }

        public void PromptForPreviousCrash()
        {
        }

        public void PromptForPreviousCrashAskingToSend(Action<string> sendCrashLog)
        {
        }
    }
}
