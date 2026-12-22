using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// A plugin the tool disables because it threw is named in the Output tab with its exception, whichever call failed (#9518).
/// </summary>
public class PluginFailureReportTests
{
    [AvaloniaFact]
    public void ShouldExclude_PluginThrows_IsReportedInOutput()
    {
        ToolStartup.EnsureInitialized();
        PluginManager manager = TestAppBuilder.Services.GetRequiredService<PluginManager>();
        PluginBase plugin = manager.InitializedPlugins.Single(candidate => candidate.GetType().Name == "ExclusionsPlugin");
        Func<VariableSave, RecursiveVariableFinder, bool> throwing = (_, _) => throw new InvalidOperationException("exclusion broke");
        plugin.VariableExcluded += throwing;
        try
        {
            StateSave state = new StateSave { Name = "Default", ParentContainer = new ComponentSave { Name = "Card" } };
            string output = OutputWrittenBy(() =>
                manager.ShouldExclude(new VariableSave { Name = "X" }, new RecursiveVariableFinder(state)));

            manager.PluginContainers[plugin].IsEnabled.ShouldBeFalse();
            output.ShouldContain("ExclusionsPlugin");
            output.ShouldContain("exclusion broke");
        }
        finally
        {
            plugin.VariableExcluded -= throwing;
        }
    }

    [AvaloniaFact]
    public void StartupPlugin_PluginThrows_IsReportedInOutput()
    {
        ToolStartup.EnsureInitialized();
        PluginManager manager = TestAppBuilder.Services.GetRequiredService<PluginManager>();
        ThrowingPlugin plugin = new ThrowingPlugin();
        try
        {
            string output = OutputWrittenBy(() => PluginManager.StartupPlugin(plugin, manager));

            manager.PluginContainers[plugin].IsEnabled.ShouldBeFalse();
            output.ShouldContain("Throws On StartUp");
            output.ShouldContain("start up broke");
        }
        finally
        {
            manager.PluginContainers.Remove(plugin);
        }
    }

    private static string OutputWrittenBy(Action action)
    {
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        string before = output.OutputText;
        action();
        return output.OutputText.StartsWith(before, StringComparison.Ordinal) ? output.OutputText.Substring(before.Length) : output.OutputText;
    }

    private sealed class ThrowingPlugin : PluginBase
    {
        public override string FriendlyName => "Throws On StartUp";

        public override void StartUp() => throw new InvalidOperationException("start up broke");

        public override bool ShutDown(PluginShutDownReason shutDownReason) => true;
    }
}
