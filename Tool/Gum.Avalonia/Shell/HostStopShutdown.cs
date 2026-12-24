using System;
using System.Threading;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace Gum.Avalonia.Shell;

/// <summary>
/// Closes the app when its host is told to stop. The generic host catches SIGTERM, SIGINT (Ctrl+C) and SIGQUIT
/// and cancels their default exit, so the process stays up unless the app closes itself.
/// </summary>
/// <remarks>
/// Like every close the tool starts itself, it does not ask about unsaved changes: a signal comes from a
/// script, a terminal or a logout, where a prompt nobody answers would keep the process running.
/// </remarks>
internal static class HostStopShutdown
{
    // Nonzero, as for any process a signal ended.
    internal const int ExitCode = 1;

    /// <summary>Shuts <paramref name="lifetime"/> down once <paramref name="hostStopping"/> is canceled, until the result is disposed.</summary>
    public static IDisposable Install(CancellationToken hostStopping, IControlledApplicationLifetime lifetime) =>
        hostStopping.Register(() => Dispatcher.UIThread.Post(() => lifetime.Shutdown(ExitCode)));
}
