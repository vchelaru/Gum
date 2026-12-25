using System.ComponentModel;
using System.Text;
using Gum.Managers;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Collects what is written to the Output tab from its creation on. The tab's text is shared by the whole test run
/// and drops its older half once it grows long, so a position remembered in it does not stay valid.
/// </summary>
internal sealed class OutputRecorder : IDisposable
{
    private readonly MainOutputViewModel _output;
    private readonly StringBuilder _written;
    private string _text;

    public OutputRecorder(MainOutputViewModel output)
    {
        _output = output;
        _written = new StringBuilder();
        _text = output.OutputText;
        LastEntry = string.Empty;
        _output.PropertyChanged += HandleOutputChanged;
    }

    /// <summary>Everything written since this was created.</summary>
    public string Written => _written.ToString();

    /// <summary>The entry written last, or an empty string when nothing was written yet.</summary>
    public string LastEntry { get; private set; }

    public void Dispose() => _output.PropertyChanged -= HandleOutputChanged;

    private void HandleOutputChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainOutputViewModel.OutputText))
        {
            return;
        }
        string text = _output.OutputText;
        if (text.StartsWith(_text, StringComparison.Ordinal))
        {
            LastEntry = text.Substring(_text.Length);
        }
        else
        {
            // Trimmed or cleared: the newest entry starts at the last timestamp.
            int lastEntry = text.LastIndexOf("\n[", StringComparison.Ordinal);
            LastEntry = lastEntry >= 0 ? text.Substring(lastEntry) : text;
        }
        _written.Append(LastEntry);
        _text = text;
    }
}
