using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.Avalonia.Dialogs;
using Gum.Avalonia.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// Avalonia's Win32 picker throws ArgumentException ("Directory must exist") when the shell returns a
/// location with no directory on disk (Sentry GUM-6). The dialog service treats that as a cancel.
/// </summary>
public class FilePickerFailureTests
{
    [AvaloniaFact]
    public void OpenFolder_PickedFolder_ReturnsIt()
    {
        RecordingFilePickers pickers = new RecordingFilePickers { Answer = new List<string> { Path.GetTempPath() } };

        CreateService(pickers).OpenFolder().ShouldBe(Path.GetTempPath());
    }

    [AvaloniaFact]
    public void OpenFolder_Cancelled_ReturnsNull()
    {
        CreateService(new RecordingFilePickers()).OpenFolder().ShouldBeNull();
    }

    [AvaloniaFact]
    public void OpenFolder_SelectionAvaloniaCannotWrap_ReturnsNull()
    {
        RecordingFilePickers pickers = new RecordingFilePickers { Throw = new ArgumentException("Directory must exist") };

        CreateService(pickers).OpenFolder().ShouldBeNull();
    }

    [AvaloniaFact]
    public void OpenFile_SelectionAvaloniaCannotWrap_ReturnsNull()
    {
        RecordingFilePickers pickers = new RecordingFilePickers { Throw = new ArgumentException("Directory must exist") };

        CreateService(pickers).OpenFile().ShouldBeNull();
    }

    [AvaloniaFact]
    public void SaveFile_SelectionAvaloniaCannotWrap_ReturnsNull()
    {
        RecordingFilePickers pickers = new RecordingFilePickers { Throw = new ArgumentException("Directory must exist") };

        CreateService(pickers).SaveFile().ShouldBeNull();
    }

    [AvaloniaFact]
    public void OpenFolder_PickerFailsOtherwise_Throws()
    {
        RecordingFilePickers pickers = new RecordingFilePickers { Throw = new InvalidOperationException("Picker broke") };

        Should.Throw<InvalidOperationException>(() => CreateService(pickers).OpenFolder());
    }

    private static AvaloniaDialogService CreateService(RecordingFilePickers pickers)
    {
        Window mainWindow = new Window();
        return new AvaloniaDialogService(
            TestAppBuilder.Services,
            TestAppBuilder.Services.GetRequiredService<DialogViewRegistry>(),
            pickers,
            () => mainWindow);
    }
}
