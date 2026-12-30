using System.Runtime.InteropServices;
using Shouldly;

namespace Gum.ProjectServices.MonoGame.Tests;

public class ScreenshotBackgroundWindowTests
{
    // SDL reads the native environment, which Environment.SetEnvironmentVariable changes only on Windows.
    [Fact]
    public void CreateInBackground_SetsTheSdlHintsNatively_BeforeTheGameIsCreated()
    {
        string[] hints = { "SDL_MAC_BACKGROUND_APP", "SDL_WINDOW_NO_ACTIVATION_WHEN_SHOWN" };
        foreach (string hint in hints)
        {
            ClearNative(hint);
        }

        string?[] valuesAtCreation = MonoGameScreenshotService.CreateInBackground(() => hints.Select(ReadNative).ToArray());

        valuesAtCreation.ShouldBe(new string?[] { "1", "1" });
    }

    private static string? ReadNative(string name) => OperatingSystem.IsWindows()
        ? Environment.GetEnvironmentVariable(name)
        : Marshal.PtrToStringUTF8(getenv(name));

    private static void ClearNative(string name)
    {
        if (OperatingSystem.IsWindows())
        {
            Environment.SetEnvironmentVariable(name, null);
        }
        else
        {
            unsetenv(name);
        }
    }

    [DllImport("libc")]
    private static extern IntPtr getenv(string name);

    [DllImport("libc")]
    private static extern int unsetenv(string name);
}
