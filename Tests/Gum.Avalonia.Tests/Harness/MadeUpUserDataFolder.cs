using ToolsUtilities;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Until disposed, the tool reports a made-up settings folder, which the General settings page shows, so
/// a screenshot names no real user (<see cref="UserPathGuard"/>). Create it after any
/// <see cref="ToolProjectFixture"/>, which sets its own folder, and save no settings while it is active.
/// </summary>
internal sealed class MadeUpUserDataFolder : IDisposable
{
    private readonly string? _originalFolder;

    public MadeUpUserDataFolder()
    {
        _originalFolder = FileManager.UserApplicationDataFolderOverride;
        FileManager.UserApplicationDataFolderOverride = @"C:\Users\someone\AppData\Roaming\Gum";
    }

    public void Dispose() => FileManager.UserApplicationDataFolderOverride = _originalFolder;
}
