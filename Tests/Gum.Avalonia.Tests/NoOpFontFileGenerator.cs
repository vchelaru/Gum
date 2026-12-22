using System.Threading.Tasks;
using Gum.ProjectServices.FontGeneration;
using RenderingLibrary.Graphics.Fonts;
using ToolsUtilities;

namespace Gum.Avalonia.Tests;

/// <summary>
/// Replaces the real font generator in the test container. The real one generates on a thread-pool
/// task that can outlive the test that started it and write to the Output panel after the headless
/// session is gone, which crashes the test host (#5097). This one completes immediately and writes nothing.
/// </summary>
public class NoOpFontFileGenerator : IFontFileGenerator
{
    /// <inheritdoc/>
    public bool RequiresSizeEstimation => Real?.RequiresSizeEstimation ?? false;

    /// <summary>Makes the fonts for a test that needs real ones. The test sets it back to null.</summary>
    public IFontFileGenerator? Real { get; set; }

    private readonly List<string> _requestedFntPaths = new List<string>();

    /// <summary>The .fnt paths the tool has asked for so far, so a test can see what would have been generated.</summary>
    public List<string> RequestedFntPaths()
    {
        lock (_requestedFntPaths)
        {
            return _requestedFntPaths.ToList();
        }
    }

    /// <inheritdoc/>
    public Task<GeneralResponse> GenerateFont(BmfcSave bmfcSave, string outputFntPath, bool createTask)
    {
        lock (_requestedFntPaths)
        {
            _requestedFntPaths.Add(outputFntPath);
        }
        // Never as a task, which could outlive the test.
        return Real?.GenerateFont(bmfcSave, outputFntPath, createTask: false) ?? Task.FromResult(GeneralResponse.SuccessfulResponse);
    }
}
