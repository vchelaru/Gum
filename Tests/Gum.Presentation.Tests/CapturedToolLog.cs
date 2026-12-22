using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Diagnostics;

namespace Gum.Presentation.Tests;

/// <summary>
/// Turns the tool log on for the current thread and keeps its lines, in a Debug or Release build. Create it before
/// what logs. A test that awaits real asynchronous work may leave the thread.
/// </summary>
internal sealed class CapturedToolLog : IDisposable
{
    private readonly List<string> _lines = new List<string>();

    public CapturedToolLog() => ToolLog.Capture(_lines.Add);

    /// <summary>The lines so far whose stage starts with <paramref name="stage"/>.</summary>
    public string[] Lines(string stage) => _lines.Where(line => line.StartsWith(stage, StringComparison.Ordinal)).ToArray();

    public void Dispose() => ToolLog.Capture(null);
}
