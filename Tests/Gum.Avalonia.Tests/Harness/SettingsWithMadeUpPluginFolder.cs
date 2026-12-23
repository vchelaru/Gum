using Gum.Dialogs;
using Gum.Plugins;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.SettingsWindow;
using Gum.ToolStates;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// The Settings window's view model with the real plugins, found in a made-up folder, because the Plugins page
/// shows where they were looked for (<see cref="UserPathGuard"/>).
/// </summary>
internal static class SettingsWithMadeUpPluginFolder
{
    /// <summary>Builds the view model over <paramref name="projectState"/>, or over the head's own when null.</summary>
    public static SettingsDialogViewModel Create(IProjectState? projectState = null)
    {
        IServiceProvider services = TestAppBuilder.Services;
        return new SettingsDialogViewModel(
            services.GetRequiredService<ISettingsPageRegistry>(),
            projectState ?? services.GetRequiredService<IProjectState>(),
            services.GetRequiredService<GeneralSettingsViewModel>(),
            services.GetRequiredService<ThemingDialogViewModel>(),
            CreatePluginsPage());
    }

    /// <summary>Only the Plugins page's view model.</summary>
    public static PluginsDialogViewModel CreatePluginsPage()
    {
        IPluginManager realPlugins = TestAppBuilder.Services.GetRequiredService<IPluginManager>();
        Mock<IPluginManager> plugins = new Mock<IPluginManager>();
        plugins.Setup(x => x.GetAllPluginSummaries()).Returns(realPlugins.GetAllPluginSummaries());
        plugins.Setup(x => x.GetPluginScanReport())
            .Returns(realPlugins.GetPluginScanReport()! with { FolderPath = @"C:\Gum\Plugins", ExecutablePath = @"C:\Gum\Gum.exe" });
        return new PluginsDialogViewModel(Mock.Of<IDialogService>(), plugins.Object, Mock.Of<IClipboardService>());
    }
}
